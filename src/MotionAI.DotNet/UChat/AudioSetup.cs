using System;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Diagnostics;
using System.Collections.Generic;
using System.Linq;

namespace MotionAI.DotNet.UChat;

// The only external dependency is a user-configured speech synthesis endpoint.
// Captured PCM never leaves this object. UI/capture are one owner; Read is a render callback.
public sealed class AudioSetup : IDisposable
{
    const int Rate=24000, Frame=240;
    public const string ConfigName="audio-setup-tts.json";
    public const string SpeechText="今日は音声対話のテストをしています．窓の外には明るい空が広がっています．";
    const string OverlapText="こんにちは，私の声が聞こえますか？";
    const string AfterText="ありがとうございます．今日も楽しくお話ししましょう．";
    static readonly string[] Guides={"これから周囲の音を測定します。画面の合図まで静かにしてください。", "画面に赤い文字が表示されたら、その文章を普段の声で読んでください。", "私の声を再生します。話さずに聞いてください。", "私が話している途中で、赤い文字が表示されたら、その文章を読んでください。", "私の声が終わって赤い文字が表示されたら、その文章を読んでください。"};
    const string TrialText="こんにちは。今日はどんな一日でしたか。窓の外には明るい空が広がっています。季節の移り変わりを感じながら、ゆっくり散歩するのもいいですね。好きな本や音楽についても、いろいろお話しできるとうれしいです。それでは、またお話ししましょう。";
    sealed class TtsConfig { public TtsConfig(){} public string Url {get;set;}=""; public string Model {get;set;}=""; public string Voice {get;set;}=""; public string ApiKey {get;set;}=""; }
    sealed class Take { public readonly float[] Mic=new float[Rate*48], Ref=new float[Rate*48]; public int Count; public int Clipped; public float[]? EvaluationOutput; public int EvaluationStart; public string EvaluationReport=""; public void Add(float[] m,float[] h){if(Count+m.Length>Mic.Length)throw new InvalidOperationException("録音時間が上限を超えました．");for(int i=0;i<m.Length;i++)if(Math.Abs(m[i])>=.98)Clipped++;Array.Copy(m,0,Mic,Count,m.Length);Array.Copy(h,h.Length-m.Length,Ref,Count,m.Length);Count+=m.Length;} }
    readonly object gate=new(); readonly CancellationTokenSource stop=new();
    readonly string path, config; readonly int taps,maxDelay; readonly bool nearVad, hold;
    readonly Take[] takes={new Take(),new Take(),new Take(),new Take(),new Take()};
    float[][]? prompts; float[] test=Array.Empty<float>(), sound=Array.Empty<float>(); int queued, stage, elapsed, target, quietTail, voiceRun, voiceFrames; long lastCapture=long.MinValue, phaseStart;
    string phase="準備中", message="試験音声を生成しています．\n準備ができたら自動で測定を開始します．", report=""; double rms,noise,voice; bool disposed,retryStage;
    Task<float[][]>? loading; Task<AecProfile>? evaluation;
    public AudioSetup(string configPath,string profilePath,UChatSettings settings){config=configPath;path=profilePath;taps=settings.AecTaps;maxDelay=settings.AecMaxDelayMs;nearVad=settings.AecNearEndVadEnabled;hold=settings.AecHoldAdaptationOnDoubleTalk;phaseStart=Stopwatch.GetTimestamp();loading=Task.Run(()=>Fetch(config,stop.Token));}
    public bool Busy {get{lock(gate)return phase!="完了"&&phase!="失敗"&&phase!="中止";}}
    public bool Succeeded {get{lock(gate)return phase=="完了";}}
    public bool CanRetryStage {get{lock(gate)return phase=="失敗"&&retryStage;}}
    public bool RetryStage(){lock(gate){if(!CanRetryStage)return false;var t=takes[stage];t.Count=t.Clipped=0;lastCapture=long.MinValue;retryStage=false;Enter("再試行準備","残響が収まるまで待ってください．",2*Rate);return true;}}
    public bool NeedsRender {get{lock(gate)return Busy&&queued<sound.Length;}}
    public string Heading {get{lock(gate)return !Busy?phase:phase=="準備中"?"試験音声の準備":phase=="評価"?"6 / 6 自動評価":$"{stage+1} / 6 "+new[]{"環境ノイズ","通常発話","エコー除去","同時発話","発話直後"}[stage];}}
    public string Instruction {get{lock(gate)return message;}}
    // The UI shows only this text in red, and only while speaking is permitted.
    public string ReadingText {get{lock(gate){
        if(phase=="発話待ち"||phase=="発話"){
            if(stage==1)return SpeechText;
            if(stage==4)return AfterText;
        }
        if(stage==3&&phase=="再生"&&elapsed>=3*Rate&&elapsed<Math.Min(test.Length-Rate,9*Rate))return OverlapText;
        return "";
    }}}
    public string Report {get{lock(gate)return report;}}
    public string Timer {get{lock(gate)return target>0?Math.Ceiling(Math.Max(0,target-elapsed)/(double)Rate)+" 秒":"";}}
    public string Progress {get{lock(gate){int n=target>0?(int)Math.Min(20,20.0*elapsed/target):0;return new string('#',n).PadRight(20,'-');}}}
    public string Meter {get{lock(gate){int n=(int)Math.Max(0,Math.Min(20,(Db(rms)+60)/3));return new string('#',n).PadRight(20,'-')+$" {Db(rms):F1} dBFS";}}}
    static double Db(double p)=>10*Math.Log10(Math.Max(1e-12,p));
    static double Power(float[] a,int start,int n){double p=0;for(int i=start;i<start+n;i++)p+=a[i]*a[i];return p/Math.Max(1,n);}
    static async Task<float[][]> Fetch(string file,CancellationToken ct){
        if(!File.Exists(file))throw new InvalidOperationException("TTS設定がありません．audio-setup-tts.json を設定してください．");
        if(new FileInfo(file).Length>16384)throw new InvalidOperationException("TTS設定ファイルが大きすぎます．");
        TtsConfig c;try{c=JsonSerializer.Deserialize<TtsConfig>(File.ReadAllText(file),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??throw new FormatException();}catch(JsonException){throw new InvalidOperationException("TTS設定のJSONを確認してください．");}
        if(!Uri.TryCreate(c.Url,UriKind.Absolute,out var url)||!(url.Scheme=="https"||(url.Scheme=="http"&&url.IsLoopback))||url.UserInfo.Length!=0||url.Fragment.Length!=0||string.IsNullOrWhiteSpace(c.Model))throw new InvalidOperationException("TTSのURLとモデルを設定してください．HTTPSまたはlocalhostのHTTPを使用します．");
        using var handler=new HttpClientHandler{AllowAutoRedirect=false};using var http=new HttpClient(handler){Timeout=TimeSpan.FromSeconds(60)};
        var result=new float[Guides.Length+1][];
        for(int i=0;i<result.Length;i++){
            ct.ThrowIfCancellationRequested();var body=new Dictionary<string,object>{{"model",c.Model},{"input",i<Guides.Length?Guides[i]:TrialText},{"response_format","wav"}};if(!string.IsNullOrWhiteSpace(c.Voice))body["voice"]=c.Voice;
            using var req=new HttpRequestMessage(HttpMethod.Post,url){Content=new StringContent(JsonSerializer.Serialize(body),Encoding.UTF8,"application/json")};if(!string.IsNullOrEmpty(c.ApiKey))req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",c.ApiKey);
            using var res=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,ct).ConfigureAwait(false);if(!res.IsSuccessStatusCode)throw new InvalidOperationException($"TTS音声生成に失敗しました（HTTP {(int)res.StatusCode}）．設定を確認してください．");
            using var stream=await res.Content.ReadAsStreamAsync().ConfigureAwait(false);using var data=new MemoryStream();var buf=new byte[16384];int n;while((n=await stream.ReadAsync(buf,0,buf.Length,ct).ConfigureAwait(false))>0){if(data.Length+n>12*1024*1024)throw new InvalidOperationException("TTS応答が大きすぎます．");data.Write(buf,0,n);}result[i]=DecodeWav(data.ToArray(),i==Guides.Length?28:12);
        }return result;
    }
    public static float[] DecodeWav(byte[] bytes,int maxSeconds=28){
        using var s=new MemoryStream(bytes);using var r=new BinaryReader(s);string Tag()=>Encoding.ASCII.GetString(r.ReadBytes(4));
        if(bytes.Length<44||Tag()!="RIFF")throw new InvalidOperationException("TTSのWAV形式に対応していません．PCM16 WAVを指定してください．");r.ReadUInt32();if(Tag()!="WAVE")throw new InvalidOperationException("WAV形式ではありません．");
        int fmt=0,ch=0,hz=0,bits=0,offset=-1,length=0;
        while(s.Position+8<=s.Length){string tag=Tag();uint size=r.ReadUInt32();long next=s.Position+size+(size&1);if(next>s.Length+1||s.Position+size>s.Length)throw new InvalidOperationException("WAVデータが壊れています．");if(tag=="fmt "&&size>=16){fmt=r.ReadUInt16();ch=r.ReadUInt16();hz=r.ReadInt32();r.ReadInt32();r.ReadUInt16();bits=r.ReadUInt16();}else if(tag=="data"){offset=(int)s.Position;length=(int)size;}s.Position=Math.Min(s.Length,next);}
        if(fmt!=1||bits!=16||ch<1||ch>2||hz<8000||hz>96000||offset<0||length%(2*ch)!=0)throw new InvalidOperationException("TTSはPCM16のモノラルまたはステレオWAVで出力してください．");
        int frames=length/(ch*2), count=(int)Math.Min(maxSeconds*Rate,(long)frames*Rate/hz);if(count<Rate/4)throw new InvalidOperationException("TTS音声が短すぎます．");var a=new float[count];
        float Sample(int i){i=Math.Max(0,Math.Min(frames-1,i));int at=offset+i*ch*2;double sum=0;for(int c=0;c<ch;c++){int p=at+c*2;sum+=unchecked((short)(bytes[p]|bytes[p+1]<<8))/32768.0;}return (float)(sum/ch);}
        double peak=0;for(int i=0;i<count;i++){double p=i*(double)hz/Rate;int j=(int)p;float v=(float)(Sample(j)*(1-(p-j))+Sample(j+1)*(p-j));a[i]=v;peak=Math.Max(peak,Math.Abs(v));}if(peak<.005)throw new InvalidOperationException("TTS音声が無音です．");float scale=(float)Math.Min(1,.65/peak);for(int i=0;i<count;i++)a[i]*=scale;return a;
    }
    void Enter(string p,string m,int samples=0,float[]? clip=null){phase=p;message=m;elapsed=quietTail=voiceRun=0;target=samples;phaseStart=Stopwatch.GetTimestamp();sound=clip??Array.Empty<float>();queued=0;}
    void Guide(){Enter("案内","音声案内を聞いてください．",prompts![stage].Length+2*Rate,prompts[stage]);}
    void Countdown(){Enter("カウントダウン",stage==1?"まだ話さないでください．赤い文字が出たら読み始めてください．":"静かにしてください．",3*Rate);}
    void Next(){stage++;if(stage<5)Guide();else{Enter("評価","自動評価中です．操作は不要です．");evaluation=Task.Run(()=>Evaluate(takes,taps,maxDelay,nearVad,hold,noise,voice,stop.Token));}}
    public int Read(float[] dst){lock(gate){Array.Clear(dst,0,dst.Length);if(!NeedsRender)return 0;int n=Math.Min(dst.Length,sound.Length-queued);Array.Copy(sound,queued,dst,0,n);queued+=n;return n;}}
    void Fail(string why){retryStage=prompts!=null&&stage<5&&phase!="準備中"&&!stop.IsCancellationRequested;Enter("失敗",why+" 以前の設定は変更していません．"+(retryStage?" この段階だけ再測定できます．":" 閉じて再調整するか，半二重で接続してください．"));}
    public void Tick(){lock(gate){if(!Busy)return;try{
        if(loading!=null&&loading.IsCompleted){var l=loading;loading=null;prompts=l.GetAwaiter().GetResult();test=prompts[5];if(test.Length<6*Rate)throw new InvalidOperationException("試験音声が短すぎます．6秒以上の音声が必要です．");Guide();}
        if(evaluation!=null&&evaluation.IsCompleted){var e=evaluation;evaluation=null;var profile=e.GetAwaiter().GetResult();if(disposed||stop.IsCancellationRequested)return;SaveProfile(profile);report=profile.SetupReport??"";Enter("完了","音声の調整が完了しました．閉じて音声対話に接続してください．");}
        double seconds=(Stopwatch.GetTimestamp()-phaseStart)/(double)Stopwatch.Frequency;if(seconds>(phase=="準備中"?420:phase=="評価"?180:Math.Max(25,target/(double)Rate+15))){stop.Cancel();Fail("処理が時間内に完了しませんでした．マイクまたはTTS接続を確認してください．");}
    }catch(Exception e){Fail(e is InvalidOperationException?e.Message:"音声調整に失敗しました（"+e.GetType().Name+"）．");}}}
    public void Observe(float[] m,float[] history,long start){lock(gate){rms=Power(m,0,m.Length);if(!Busy||phase=="準備中"||phase=="評価")return;
        if(lastCapture!=long.MinValue&&Math.Abs(start-lastCapture)>Rate/50&&(phase=="測定"||phase=="再生"||phase=="発話")){Fail("録音時刻が不連続です．音声デバイスを確認してください．");return;}lastCapture=start+m.Length;elapsed+=m.Length;
        bool refQuiet=Power(history,0,history.Length)<1e-8;quietTail=refQuiet?quietTail+m.Length:0;
        if(phase=="再試行準備"){if(elapsed>=target&&quietTail>=Rate/2)Guide();return;}
        if(phase=="案内"){if(queued>=sound.Length&&elapsed>=target&&quietTail>=Rate/2)Countdown();return;}
        if(phase=="カウントダウン"){if(elapsed<target)return;if(stage==0)Enter("測定","静かにしてください．",3*Rate);else if(stage==1)Enter("発話待ち","今から下の赤い文章を読んでください．",12*Rate);else Enter("再生",stage==2?"静かにAIの音声を聞いてください．":stage==3?"まだ話さずに待ってください．":"AIの音声が終わるまで待ってください．",test.Length+(stage==4?0:2*Rate),test);return;}
        if(phase=="発話待ち"){voiceRun=rms>Math.Max(noise*4,1e-9)?voiceRun+1:0;if(voiceRun>=4){takes[stage].Add(m,history);voiceFrames=0;Enter("発話","普段の声で下の赤い文章を読んでください．読み終わったら繰り返してください．",6*Rate);}else if(elapsed>=target)Fail("声を検出できませんでした．入力マイクを確認してください．");return;}
        var t=takes[stage];t.Add(m,history);
        if(stage==0&&elapsed>=target){noise=Power(t.Mic,0,t.Count);if(t.Clipped>24||noise>.01)Fail("周囲の音が大きすぎるか，マイク入力が過大です．");else Next();}
        else if(stage==1){if(rms>Math.Max(noise*4,1e-9))voiceFrames++;if(elapsed>=target){var powers=new List<double>();for(int i=0;i+Frame<=t.Count;i+=Frame){double p=Power(t.Mic,i,Frame);if(p>Math.Max(noise*4,1e-9))powers.Add(p);}powers.Sort();if(t.Clipped>24)Fail("マイク入力が大きすぎます．入力音量を下げてください．");else if(powers.Count<100&&target<10*Rate){target=10*Rate;message="発話量が不足しています．赤い文章をもう一度読んでください．";}else if(powers.Count<100)Fail("十分な発話が録音できませんでした．普段の声で再調整してください．");else{voice=powers[(int)((powers.Count-1)*.75)];Next();}}}
        else if(phase=="再生"){
            if(stage==3&&elapsed>=3*Rate&&elapsed<Math.Min(test.Length-Rate,9*Rate))message="今から下の赤い文章を読んでください．時間が残っていれば繰り返してください．";else if(stage==3&&elapsed>=Math.Min(test.Length-Rate,9*Rate))message="話すのを止め，静かに待ってください．";
            if(elapsed>=target&&queued>=sound.Length&&quietTail>=Rate/2){if(stage==4){Enter("発話待ち","今から下の赤い文章を読んでください．",12*Rate);}else Next();}
        }else if(stage==4&&phase=="発話"&&elapsed>=target)Next();
    }}
    public bool CanSaveEchoDiagnostic {get{lock(gate)return !Busy&&takes[2].Count>0&&(evaluation==null||evaluation.IsCompleted);}}
    public void SaveEchoDiagnostic(){lock(gate){if(!CanSaveEchoDiagnostic)return;try{
        var take=takes[2];string dir=Path.Combine(Path.GetDirectoryName(path)!,"setup-traces");Directory.CreateDirectory(dir);
        string stem=Path.Combine(dir,"echo-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff"));
        WriteDiagnosticWav(stem+"-mic.wav",take.Mic,0,take.Count);WriteDiagnosticWav(stem+"-ref.wav",take.Ref,0,take.Count);
        if(take.EvaluationOutput!=null)WriteDiagnosticWav(stem+"-out.wav",take.EvaluationOutput,0,take.EvaluationOutput.Length);
        File.WriteAllText(stem+".txt",$"Noise {Db(noise):F2} dBFS\nVoice {Db(voice):F2} dBFS\nMic {Db(Power(take.Mic,0,take.Count)):F2} dBFS\nRef {Db(Power(take.Ref,0,take.Count)):F2} dBFS\nSamples {take.Count}\nEvaluation start {take.EvaluationStart} samples\n"+take.EvaluationReport+"\n"+message+"\n"+report);
        report="診断データを保存しました．\n"+stem;Console.WriteLine("[AudioSetup] Diagnostic: "+stem+"\n"+take.EvaluationReport);
    }catch(Exception e){report="診断データを保存できませんでした（"+e.GetType().Name+"）．";}}}
    static void WriteDiagnosticWav(string file,float[] data,int start,int count){using var w=new BinaryWriter(File.Create(file));w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(36+count*2);w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(Rate);w.Write(Rate*2);w.Write((short)2);w.Write((short)16);w.Write(Encoding.ASCII.GetBytes("data"));w.Write(count*2);for(int i=start;i<start+count;i++)w.Write((short)Math.Round(Math.Max(-1,Math.Min(32767f/32768,data[i]))*32768));}
    void SaveProfile(AecProfile p){Directory.CreateDirectory(Path.GetDirectoryName(path)!);string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllText(tmp,JsonSerializer.Serialize(p));if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);}finally{if(File.Exists(tmp))File.Delete(tmp);}}
    static AecProfile Evaluate(Take[] t,int taps,int maxDelay,bool nearVad,bool hold,double noise,double voice,CancellationToken ct){
        // Actual echo-only acquisition. Estimate lag in several disjoint windows; reject inconsistent/negative lag.
        var echo=t[2];if(echo.Clipped>24)throw new InvalidOperationException("試験音でマイクが飽和しました．");int split=(echo.Count*2/3/Frame)*Frame;var lags=new List<int>();double bestCorr=0;var evalLog=new StringBuilder();echo.EvaluationOutput=null;echo.EvaluationStart=0;echo.EvaluationReport="";
        for(int i=Rate;i+2*Rate<=split;i+=2*Rate){ct.ThrowIfCancellationRequested();var e=AudioDiagnostic.Estimate(echo.Mic,echo.Ref,i,2*Rate);
            double local=AudioDiagnostic.SetupLocalCorrelation(echo.Mic,echo.Ref,i,2*Rate,e.lag);
            evalLog.AppendLine($"Window {i/(double)Rate:F1}s: lag {e.lag/24.0:F2} ms, corr {e.corr:F4}, local corr {local:F4}, PHAT {e.phat:F4}");echo.EvaluationReport=evalLog.ToString();
            if(e.lag>=0&&e.lag<=maxDelay*24&&e.phat>=.08&&local>=.18){lags.Add(e.lag);bestCorr=Math.Max(bestCorr,local);}}
        if(lags.Count<2)throw new InvalidOperationException("スピーカー音との対応を十分に確認できませんでした．音量やマイクを確認し，診断データを保存してください．");lags.Sort();int lag=lags[lags.Count/2];if(lags.Count(x=>Math.Abs(x-lag)<=240)<Math.Max(2,(lags.Count+1)/2))throw new InvalidOperationException("音声の遅延が安定しません．音声デバイスを確認してください．");
        evalLog.AppendLine($"Selected lag {lag/24.0:F2} ms; taps {taps}; max delay {maxDelay} ms");echo.EvaluationReport=evalLog.ToString();
        var filter=new AcousticEchoCanceller(taps,maxDelay){HoldAdaptationOnDoubleTalk=hold,NearEndVadEnabled=nearVad};filter.SeedSetupDelay(lag);filter.SetNoisePower(noise);filter.SetVoicePower(voice);
        float[] h=new float[filter.ReferenceHistorySamples],m=new float[Frame],o=new float[Frame];
        void Feed(Take take,int at,AcousticEchoCanceller f,bool training){Array.Clear(h,0,h.Length);int start=at+Frame-h.Length,from=Math.Max(0,start);Array.Copy(take.Ref,from,h,from-start,at+Frame-from);Array.Copy(take.Mic,at,m,0,Frame);f.Process(h,m,o,training,!training);}
        // Fit only the training prefix. The held-out suffix is never used to fit weights or select delay.
        var learned=filter.ExportProfile();learned.Weights=AudioDiagnostic.FitSetupWeights(echo.Mic,echo.Ref,split,learned.Delay,taps,ct);evalLog.AppendLine($"Learned weight power {learned.Weights.Sum(x=>(double)x*x):G6}; peak lag {learned.PeakLag/24.0:F2} ms");echo.EvaluationReport=evalLog.ToString();learned.NoisePower=noise;learned.VoicePower=voice;var verify=new AcousticEchoCanceller(taps,maxDelay){OfflineSetupFixed=true,OfflineSetupFrozen=true,NearEndVadEnabled=nearVad,HoldAdaptationOnDoubleTalk=hold};if(!verify.TryLoadProfile(learned))throw new InvalidOperationException("エコー経路の学習が不十分です．");
        double raw=0,clean=0;int frames=0;echo.EvaluationStart=split;echo.EvaluationOutput=new float[echo.Count-split];
        double winRaw=0,winClean=0;int winFrames=0;for(int i=split;i+Frame<=echo.Count;i+=Frame){ct.ThrowIfCancellationRequested();Feed(echo,i,verify,false);Array.Copy(o,0,echo.EvaluationOutput,i-split,Frame);if(verify.Diagnostics.FarEndActive&&verify.LastPredictedPower>noise*2){double a=Power(m,0,Frame),b=Power(o,0,Frame);raw+=a;clean+=b;frames++;winRaw+=a;winClean+=b;winFrames++;}
            if((i-split+Frame)%Rate==0||i+2*Frame>echo.Count){if(winFrames>0)evalLog.AppendLine($"Evaluation through {(i+Frame)/(double)Rate:F2}s: {winFrames} frames, raw {Db(winRaw/winFrames):F2}, output {Db(winClean/winFrames):F2} dBFS, ERLE {Db(winRaw)-Db(winClean):F2} dB");winRaw=winClean=0;winFrames=0;}}
        double erle=Db(raw)-Db(clean),corrected=Db(Math.Max(1e-12,raw-frames*noise))-Db(Math.Max(frames*noise*.1,clean-frames*noise));
        evalLog.AppendLine($"Evaluation frames {frames}, ERLE {erle:F2}, noise corrected {corrected:F2} dB");echo.EvaluationReport=evalLog.ToString();Console.WriteLine("[AudioSetup] "+echo.EvaluationReport);
        if(frames<50||raw<frames*noise*4)throw new InvalidOperationException("測定条件が不十分です．スピーカー音が周囲の雑音に埋もれています．");if(erle<10)throw new InvalidOperationException($"エコー除去が不足しています（ERLE {erle:F1} dB，雑音補正参考値 {corrected:F1} dB）．");
        // Exact labels from a local synthetic mixture of real quiet-talk and real echo recordings.
        // The actual simultaneous and after-speech recordings serve as additional checks, not exact onset labels.
        var mixed=new Take();mixed.Count=echo.Count;Array.Copy(echo.Ref,mixed.Ref,echo.Count);Array.Copy(echo.Mic,mixed.Mic,echo.Count);var speech=t[1];int onset=2*Rate;int n=Math.Min(speech.Count,Math.Min(3*Rate,mixed.Count-onset));for(int i=0;i<n;i++)mixed.Mic[onset+i]=Math.Max(-1,Math.Min(1,mixed.Mic[onset+i]+speech.Mic[i]*.5f));
        float chosen=.5f;int look=800;double score=-1e9;string details="";
        foreach(float sensitivity in new[]{.25f,.40f,.55f,.70f,.85f}){ct.ThrowIfCancellationRequested();var f=new AcousticEchoCanceller(taps,maxDelay){OfflineSetupFixed=true,OfflineSetupFrozen=true,NearEndVadEnabled=nearVad,NearEndVadSensitivity=sensitivity,HoldAdaptationOnDoubleTalk=hold};if(!f.TryLoadProfile(learned))continue;
            int fp=0,positive=0,hit=0,delay=-1,negative=0,candidate=-1;for(int i=0;i+Frame<=mixed.Count;i+=Frame){Feed(mixed,i,f,false);bool active=i>=onset&&i+Frame<=onset+n&&Power(speech.Mic,i-onset,Frame)>noise*4;bool far=f.Diagnostics.FarEndActive;if(active&&far){positive++;if(f.LastNearEvidence){hit++;if(delay<0)delay=i-onset;}if(candidate<0&&f.LastNearCandidate)candidate=i-onset;}else if((i<onset||i>=onset+n)&&far){negative++;if(f.LastNearEvidence)fp++;}}
            double recall=hit/(double)Math.Max(1,positive),falseRate=fp/(double)Math.Max(1,negative);if(positive<30||negative<50||delay<0||recall<.35||falseRate>.05)continue;int ms=candidate<0?720:(int)Math.Ceiling(Math.Max(0,delay-candidate)/24.0/10)*10;double value=recall-3*falseRate-ms*.0005;if(value>score){score=value;chosen=sensitivity;look=Math.Max(80,Math.Min(1000,ms+80));details=$"合成同時発話の検出率 {recall:P0} / 誤検出 {falseRate:P0}";}}
        if(score==-1e9)throw new InvalidOperationException("発話検出の安全な設定を見つけられませんでした．同時発話の測定条件を確認してください．");
        var actual=new AcousticEchoCanceller(taps,maxDelay){OfflineSetupFixed=true,OfflineSetupFrozen=true,NearEndVadEnabled=nearVad,NearEndVadSensitivity=chosen,HoldAdaptationOnDoubleTalk=hold};if(!actual.TryLoadProfile(learned))throw new InvalidOperationException("学習結果を読み込めません．");int actualHits=0;for(int i=0;i+Frame<=Math.Min(t[3].Count,9*Rate);i+=Frame){ct.ThrowIfCancellationRequested();Feed(t[3],i,actual,false);if(i>=3*Rate&&actual.Diagnostics.FarEndActive&&actual.LastNearEvidence)actualHits++;}if(actualHits<20)throw new InvalidOperationException("実際の同時発話を十分に検出できませんでした．");
        if(t[4].Count<Rate||Power(t[4].Mic,Math.Max(0,t[4].Count-4*Rate),Math.Min(t[4].Count,4*Rate))<noise*2)throw new InvalidOperationException("AI発話直後の声が十分に録音されませんでした．");
        learned.SetupVersion=1;learned.SetupVadSensitivity=chosen;learned.SetupLookaheadMs=look;learned.SetupReport=$"ERLE {erle:F1} dB（雑音補正参考 {corrected:F1} dB） / 遅延 {lag/24.0:F1} ms / 相関 {bestCorr:F2}\nVAD感度 {chosen:F2} / 先読み {look} ms / {details}\n同時発話検出 {actualHits*10} ms（実測，正解ラベルなし）";return learned;
    }
    public void Dispose(){lock(gate){if(disposed)return;disposed=true;stop.Cancel();if(loading!=null)_=loading.ContinueWith(t=>{_=t.Exception;},TaskScheduler.Default);if(evaluation!=null)_=evaluation.ContinueWith(t=>{_=t.Exception;},TaskScheduler.Default);Enter("中止","調整を中止しました．以前の設定は変更していません．");}}
}
