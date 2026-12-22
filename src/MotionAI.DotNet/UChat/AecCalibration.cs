using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace MotionAI.DotNet.UChat;

/// <summary>UI snapshot, derived from complete 10 ms capture frames. No audio device APIs.</summary>
public readonly struct AecCalibrationSnapshot
{
    public readonly bool Active, Failed;
    public readonly int Stage, Attempt;
    public readonly string Phase, Instruction;
    public readonly double RemainingSeconds, Progress, MicDbfs;
    internal AecCalibrationSnapshot(bool active,bool failed,int stage,int attempt,string phase,string instruction,double remaining,double progress,double micDbfs)
    {Active=active;Failed=failed;Stage=stage;Attempt=attempt;Phase=phase;Instruction=instruction;RemainingSeconds=remaining;Progress=progress;MicDbfs=micDbfs;}
    public string Timer=>Phase=="Countdown"?Math.Ceiling(RemainingSeconds).ToString("0"):Phase=="StartCue"?"START":RemainingSeconds.ToString("F1")+" s";
    public string JapaneseInstruction=>Phase switch{
        "Prepare"=>"待つ：音声経路の安定待ち",
        "Countdown"=>Stage==2?"話す準備をしてください":"静かにする準備をしてください",
        "StartCue"=>"待つ：開始音・残響待ち",
        "SpeechWait"=>"話す：普段の声で話し始めてください",
        "Measure"=>Stage==2?(Instruction.Contains("extended")?"話す：発話量が不足しています．続けてください":"話す：普段の声で話してください"):Stage==1?"静かにする：環境ノイズ測定":"静かにする：試験音の測定",
        "EndCue"=>"待つ：終了音・残響待ち",
        "Passed"=>"測定成功",
        "Failed"=>"測定失敗：この段階を再試行",
        _=>""};
    public string Bar=>new string('#',(int)(20*Math.Max(0,Math.Min(1,Progress)))).PadRight(20,'-');
    public double MicMeter=>Math.Max(0,Math.Min(1,(MicDbfs+60)/60));
    public string MicBar=>new string('#',(int)(20*MicMeter)).PadRight(20,'-');
}

// One capture/main-thread owner. Render callback only consumes precomputed PCM.
// All phase timers count capture frames, not queued samples or UI frames.
internal sealed class AecCalibration
{
    const int Rate=AcousticEchoCanceller.SampleRate, Frame=AcousticEchoCanceller.FrameSamples;
    const int QuietFrames=200, SpeechFrames=400, SpeechMaxFrames=1000, MinVoicedFrames=100;
    const int CountdownFrames=300, DrainFrames=75, MaxAttempts=3;
    const double ReferenceFloor=1e-7;
    enum Phase { Prepare, Countdown, StartCue, SpeechWait, Measure, EndCue, Passed, Failed }
    readonly AcousticEchoCanceller filter;
    readonly object gate=new();
    readonly float[] stimulus=new float[6*Rate], startCue=new float[Rate*12/100], endCue=new float[Rate*12/100];
    readonly string path;
    volatile Phase phase;
    int stage=1, frames, queued, quietTail, playedFrames, measured, clipped, trialClipped, attempt=1;
    int voiceRun, voicedFrames, voiceWindowFrames, nextStage;
    bool heardReference, pendingPass, pendingFail;
    double noise,voice,voiceWindow,raw,clean,trialMicPeak,trialRefPeak,trialCorrelation,micDb=-120;
    float stimulusScale=1;
    long started,phaseStarted;
    string result="",previous="";
    public float InputGain {get;private set;}=1;
    public bool Active=>phase!=Phase.Passed&&phase!=Phase.Failed;
    public bool IsTrial=>phase==Phase.Measure&&stage==3;
    public bool FailedCalibration=>phase==Phase.Failed;
    public bool CaptureBlocked=>Active||(FailedCalibration&&UChatAudioProcessor.NowSamples-phaseStarted<Rate*3L);
    public bool Verified=>phase==Phase.Passed;
    public double VoicePower=>voice;
    public double NoisePower=>noise;
    public float? SetupSensitivity {get;private set;}
    public int? SetupLookahead {get;private set;}
    float[]? Source=>phase==Phase.StartCue?startCue:phase==Phase.EndCue?endCue:IsTrial?stimulus:null;
    public bool NeedsRender {get{lock(gate){var s=Source;return s!=null&&queued<s.Length;}}}
    public AecCalibration(AcousticEchoCanceller filter,string profilePath,bool force,bool loadOnly=false)
    {
        this.filter=filter;path=profilePath;
        if(!force&&path.Length>0)try{
            var info=new FileInfo(path);
            if(info.Exists&&info.Length<=100000){var p=JsonSerializer.Deserialize<AecProfile>(File.ReadAllText(path));
                if(p!=null&&(!loadOnly||(p.SetupVersion==1&&p.SetupVadSensitivity>=0&&p.SetupVadSensitivity<=1&&p.SetupLookaheadMs>=0&&p.SetupLookaheadMs<=1000&&p.SetupLookaheadMs%10==0))&&filter.TryLoadProfile(p)){noise=SafePower(p.NoisePower);voice=SafePower(p.VoicePower);
                    if(VoiceDetected){SetGain();filter.SetVoicePower(voice);if(p.SetupVersion==1){SetupSensitivity=p.SetupVadSensitivity;SetupLookahead=p.SetupLookaheadMs;}result=$"Calibration profile loaded (no test sound) | delay {filter.Diagnostics.DelayMs:F1} ms\nNoise {Db(noise):F1} dBFS | speech {Db(voice):F1} dBFS | gain {InputGain:F2}x";if(loadOnly)result="音声調整結果を読み込みました．\n"+(p.SetupReport??"");phase=Phase.Passed;return;}
                    filter.Reset();noise=voice=0;}}
        }catch(Exception){filter.Reset();noise=voice=0;}
        if(loadOnly){result="有効な音声調整結果がありません．半二重保護を使用します．切断して音声自動調整を行えます．";phase=Phase.Failed;phaseStarted=0;return;}
        var rng=new Random(93842);float low=0;
        for(int i=0;i<stimulus.Length;i++){
            float v=(float)(2*rng.NextDouble()-1);low=.65f*low+.35f*v;
            float env=Math.Min(1,Math.Min(i,stimulus.Length-1-i)/(Rate*.25f));
            stimulus[i]=.10f*(.45f*v+.55f*low)*env;
        }
        Tone(startCue,880);Tone(endCue,520);
        started=UChatAudioProcessor.NowSamples;Enter(Phase.Prepare);
    }
    static void Tone(float[] dst,double hz){for(int i=0;i<dst.Length;i++){double env=Math.Min(1,Math.Min(i,dst.Length-1-i)/(Rate*.012));dst[i]=(float)(.045*env*Math.Sin(2*Math.PI*hz*i/Rate));}}
    void Enter(Phase value){frames=quietTail=0;heardReference=false;phaseStarted=UChatAudioProcessor.NowSamples;lock(gate){queued=0;phase=value;}}
    public int Read(float[] samples)
    {
        lock(gate){Array.Clear(samples,0,samples.Length);var s=Source;if(s==null)return 0;int n=Math.Min(samples.Length,s.Length-queued);float scale=IsTrial?stimulusScale:1;for(int i=0;i<n;i++)samples[i]=s[queued+i]*scale;queued+=n;return n;}
    }
    bool SourceExhausted{get{lock(gate){var s=Source;return s!=null&&queued>=s.Length;}}}
    static double SafePower(double p)=>double.IsNaN(p)||double.IsInfinity(p)?0:Math.Max(0,Math.Min(1,p));
    bool VoiceDetected=>voice>Math.Max(1e-9,noise*4);
    void SetGain(){InputGain=VoiceDetected?(float)Math.Max(.5,Math.Min(8,.12/Math.Sqrt(voice))):1;}
    static double Db(double p)=>10*Math.Log10(Math.Max(1e-12,p));
    bool Drained(double currentReference,double historyReference)
    {
        if(currentReference>ReferenceFloor){heardReference=true;quietTail=0;}
        else if(heardReference&&SourceExhausted&&historyReference<=ReferenceFloor)quietTail++;
        else quietTail=0;
        return heardReference&&SourceExhausted&&quietTail>=DrainFrames;
    }
    void StartStage(int value)
    {
        stage=value;pendingPass=pendingFail=false;nextStage=0;
        if(stage==1){noise=voice=0;clipped=0;filter.Reset();InputGain=1;}
        if(stage==2){voice=voiceWindow=0;voiceWindowFrames=voicedFrames=voiceRun=clipped=0;}
        if(stage==3){filter.Reset();filter.SetNoisePower(noise);trialClipped=playedFrames=measured=0;raw=clean=trialMicPeak=trialRefPeak=trialCorrelation=0;}
        Enter(Phase.Countdown);
    }
    void EndStage(int next,bool passed=false,bool failed=false)
    {nextStage=next;pendingPass=passed;pendingFail=failed;Enter(Phase.EndCue);}
    void FinishCue(){if(pendingFail){Enter(Phase.Failed);return;}if(pendingPass){SaveProfile();Enter(Phase.Passed);return;}StartStage(nextStage);}
    public bool RetryFailedStage()
    {
        if(!FailedCalibration)return false;
        started=UChatAudioProcessor.NowSamples;attempt=1;stimulusScale=1;previous=result="";
        // A failed speech measurement preserves measured noise. A failed echo
        // measurement preserves noise and voice; the room filter is relearned.
        StartStage(stage);return true;
    }
    public void Observe(float[] mic,float[] output,AecDiagnostics d,double currentReference,double historyReference)
    {
        double a=0,b=0;int clip=0;
        foreach(float v in mic){a+=v*v;if(Math.Abs(v)>.98f)clip++;}foreach(float v in output)b+=v*v;a/=Frame;b/=Frame;
        micDb=Db(a);if(!Active)return;frames++;
        switch(phase){
            case Phase.Prepare:
                if(historyReference<=ReferenceFloor)quietTail++;else quietTail=0;
                if(quietTail>=100)StartStage(1);
                break;
            case Phase.Countdown:
                if(frames>=CountdownFrames)Enter(Phase.StartCue);
                break;
            case Phase.StartCue:
                if(Drained(currentReference,historyReference))Enter(stage==2?Phase.SpeechWait:Phase.Measure);
                else if(frames>=1200)Abort("Start cue not observed or did not drain; check render reference/output device");
                break;
            case Phase.SpeechWait:
                voiceRun=a>Math.Max(1e-9,noise*4)?voiceRun+1:0;
                if(voiceRun>=5){Enter(Phase.Measure);voicedFrames=0;voice=0;voiceWindow=0;voiceWindowFrames=0;}
                else if(frames>=1200){result="Speech onset not detected within 12 s; check microphone or speak closer";EndStage(stage,failed:true);}
                break;
            case Phase.Measure:
                if(stage==1){
                    noise+=a;clipped+=clip;
                    if(frames>=QuietFrames){noise/=frames;filter.SetNoisePower(noise);
                        if(clipped>=240||noise>.01){result=$"Quiet measurement failed: noise {Db(noise):F1} dBFS, clipping {clipped}";EndStage(stage,failed:true);}else EndStage(2);}
                }else if(stage==2){
                    clipped+=clip;
                    if(a>Math.Max(1e-9,noise*4)){voicedFrames++;voiceWindow+=a;voiceWindowFrames++;if(voiceWindowFrames>=5){voice=Math.Max(voice,voiceWindow/voiceWindowFrames);voiceWindow=0;voiceWindowFrames=0;}}
                    else {voiceWindow=0;voiceWindowFrames=0;}
                    if(frames>=SpeechFrames&&voicedFrames>=MinVoicedFrames&&VoiceDetected&&clipped<240){SetGain();EndStage(3);}
                    else if(frames>=SpeechMaxFrames||clipped>=240){result=$"Speech measurement failed: voiced {voicedFrames*0.01:F2} s, speech {Db(voice):F1} dBFS, noise {Db(noise):F1} dBFS, clipping {clipped}";EndStage(stage,failed:true);}
                }else{
                    trialClipped+=clip;trialMicPeak=Math.Max(trialMicPeak,a);trialRefPeak=Math.Max(trialRefPeak,historyReference);trialCorrelation=Math.Max(trialCorrelation,filter.LastCorrelation);
                    // Count the aligned reference actually visible at the capture clock.
                    // Ignore convergence and measure only valid far-end frames.
                    if(currentReference>ReferenceFloor){playedFrames++;
                        if(playedFrames>=300&&d.DelayLocked&&d.FarEndActive&&d.ErleValid&&!d.DoubleTalk){raw+=a;clean+=b;measured++;}}
                    if(Drained(currentReference,historyReference))FinishTrial(d);
                    else if(frames>=1800)Abort("Test reference not observed or did not drain; check audio timing/output device");
                }
                break;
            case Phase.EndCue:
                if(Drained(currentReference,historyReference))FinishCue();
                else if(frames>=1200)Abort("End cue not observed or did not drain; check render reference/output device");
                break;
        }
        CheckTimeout();
    }
    public void TimingDiscontinuity(double milliseconds){if(Active)Abort($"Capture clock discontinuity: {milliseconds:F1} ms; retry this stage");}
    public void CheckTimeout(){if(Active&&(UChatAudioProcessor.NowSamples-started>Rate*150L||UChatAudioProcessor.NowSamples-phaseStarted>Rate*22L))Abort("Calibration timeout: check microphone, output device and capture progress");}
    void FinishTrial(AecDiagnostics d)
    {
        double erle=10*Math.Log10((raw+1e-12)/(clean+1e-12));
        bool ok=VoiceDetected&&measured>=50&&d.DelayLocked&&erle>=10&&raw/measured>Math.Max(1e-8,noise*2)&&clipped<240&&trialClipped<240;
        string summary=$"Trial {attempt}/{MaxAttempts} | ERLE {(measured>0?erle.ToString("F1")+" dB":"--")} | delay {(d.DelayLocked?d.DelayMs.ToString("F1"):"--")} ms\nCorr {trialCorrelation:F2} | valid {measured} / played {playedFrames} frames | mic {Db(trialMicPeak):F1} dBFS | ref {Db(trialRefPeak):F1} dBFS | clipped {trialClipped}";
        if(!ok&&VoiceDetected&&clipped<240&&trialClipped<240&&attempt<MaxAttempts){previous+=summary+"\n";attempt++;stimulusScale=attempt==2?2:3;EndStage(3);return;}
        result=$"Calibration {(ok?"passed":"failed")} | {summary}\nNoise {Db(noise):F1} dBFS | speech {Db(voice):F1} dBFS | gain {InputGain:F2}x";
        if(!ok){if(!d.DelayLocked)result+="\nDelay not locked";if(measured<50)result+="\nInsufficient valid echo frames";if(measured>0&&erle<10)result+="\nERLE below 10 dB";if(measured>0&&raw/measured<=Math.Max(1e-8,noise*2))result+="\nEcho too weak relative to noise";if(trialClipped>=240)result+="\nMicrophone clipping";result+="\nLocal half-duplex protection";}
        if(previous.Length>0)result+="\n"+previous;
        EndStage(3,passed:ok,failed:!ok);
    }
    void SaveProfile()
    {
        filter.SetVoicePower(voice);
        if(path.Length>0)try{Directory.CreateDirectory(Path.GetDirectoryName(path)!);var p=filter.ExportProfile();p.NoisePower=noise;p.VoicePower=voice;File.WriteAllText(path+".tmp",JsonSerializer.Serialize(p));if(File.Exists(path))File.Replace(path+".tmp",path,null);else File.Move(path+".tmp",path);}catch(Exception e){result+=" | profile save: "+e.GetType().Name;}
    }
    public void Abort(string reason){result=reason+"\nLocal half-duplex protection";Enter(Phase.Failed);}
    public AecCalibrationSnapshot Snapshot
    {
        get{
            string instruction=stage==2?"Speak normally":"Remain quiet";
            double remaining=0,progress=0;
            switch(phase){
                case Phase.Prepare:instruction="Wait: audio settling";remaining=Math.Max(0,100-quietTail)*.01;progress=quietTail/100.0;break;
                case Phase.Countdown:remaining=Math.Max(0,CountdownFrames-frames)*.01;progress=frames/(double)CountdownFrames;break;
                case Phase.StartCue:instruction="Wait: start sound / drain";break;
                case Phase.SpeechWait:instruction="Start speaking";remaining=Math.Max(0,1200-frames)*.01;break;
                case Phase.Measure:
                    if(stage==1){remaining=Math.Max(0,QuietFrames-frames)*.01;progress=frames/(double)QuietFrames;}
                    else if(stage==2){int target=frames<SpeechFrames?SpeechFrames:SpeechMaxFrames;remaining=Math.Max(0,target-frames)*.01;progress=Math.Min(1,Math.Min(frames/(double)SpeechFrames,voicedFrames/(double)MinVoicedFrames));if(frames>=SpeechFrames)instruction="Keep speaking (extended)";}
                    else{instruction="Remain quiet: test sound";remaining=Math.Max(0,600-playedFrames)*.01;progress=playedFrames/600.0;}break;
                case Phase.EndCue:instruction="Wait: end sound / drain";break;
                case Phase.Passed:instruction="Calibration passed";progress=1;break;
                case Phase.Failed:instruction="Calibration failed: retry stage "+stage;break;
            }
            return new AecCalibrationSnapshot(Active,FailedCalibration,stage,attempt,phase.ToString(),instruction,remaining,Math.Max(0,Math.Min(1,progress)),micDb);
        }
    }
    public string Status {get{var s=Snapshot;return Active?$"Calibration {s.Stage}/3 | {s.Instruction} | {s.Timer}\nMic {s.MicDbfs:F1} dBFS | trial {attempt}/{MaxAttempts} | played {playedFrames} | valid {measured}":result;}}
}

// Opt-in bounded trace. Writes only on capture/main thread, never render callback.
internal sealed class AecWaveTrace
{
    const int Rate=AcousticEchoCanceller.SampleRate;
    readonly short[] mic,reference,output;
    readonly string directory,label;
    int count;
    public string Status {get;private set;}="AEC WAV recording enabled (max 30 s)";
    bool saved;
    public AecWaveTrace(string directory,string label="capture"){this.directory=directory;this.label=label;int seconds=label.StartsWith("calibration",StringComparison.Ordinal)?150:30;mic=new short[Rate*seconds];reference=new short[Rate*seconds];output=new short[Rate*seconds];Status=$"AEC WAV recording enabled (max {seconds} s)";}
    static short Pcm(float x)=>(short)Math.Round(Math.Max(-1,Math.Min(32767f/32768,x))*32768);
    public void Add(float[] m,float[] r,int start,float[] o)=>AddFrame(m,0,r,start,o);
    public void AddFrame(float[] m,int micStart,float[] r,int start,float[] o){if(saved)return;for(int i=0;i<o.Length&&count<mic.Length;i++,count++){mic[count]=Pcm(m[micStart+i]);reference[count]=Pcm(r[start+i]);output[count]=Pcm(o[i]);}}
    public void Flush(bool force=false){if(saved||count==0||(!force&&count<mic.Length))return;saved=true;try{Directory.CreateDirectory(directory);string stem=Path.Combine(directory,"aec-"+label+"-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff"));Write(stem+"-mic.wav",mic);Write(stem+"-ref.wav",reference);Write(stem+"-out.wav",output);Status="AEC WAV saved: "+stem;}catch(Exception e){Status="AEC WAV save failed: "+e.GetType().Name;}}
    void Write(string path,short[] data){using var w=new BinaryWriter(File.Create(path));w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(36+2*count);w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(Rate);w.Write(Rate*2);w.Write((short)2);w.Write((short)16);w.Write(Encoding.ASCII.GetBytes("data"));w.Write(2*count);for(int i=0;i<count;i++)w.Write(data[i]);}
}
