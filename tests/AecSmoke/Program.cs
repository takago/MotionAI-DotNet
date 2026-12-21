using MotionAI.DotNet;
using MotionAI.DotNet.UChat;
using System.Diagnostics;
using System.Text.Json;

static void Need(bool ok,string message){if(!ok)throw new Exception(message);}
static double Db(double a,double b)=>10*Math.Log10((a+1e-12)/(b+1e-12));
static float Noise(Random r)=>(float)(r.NextDouble()*2-1);
static byte[] Encode(float[] x,int offset,int count){var pcm=new byte[count*2];for(int i=0;i<count;i++){int v=(int)Math.Round(Math.Clamp(x[offset+i],-1,32767f/32768)*32768);pcm[2*i]=(byte)(v&255);pcm[2*i+1]=(byte)((v>>8)&255);}return pcm;}
static float Decode(byte[] pcm,int i)=>unchecked((short)(pcm[2*i]|pcm[2*i+1]<<8))/32768f;
const int frame=AcousticEchoCanceller.FrameSamples, rate=AcousticEchoCanceller.SampleRate;
// Replay a trace captured by the adapters, without a microphone, speaker or Gateway.
if(args.Length==2&&args[0]=="--replay"){
    static byte[] ReadTrace(string path){using var r=new BinaryReader(File.OpenRead(path));
        string Tag()=>new string(r.ReadChars(4));
        Need(Tag()=="RIFF","not RIFF");r.ReadInt32();Need(Tag()=="WAVE"&&Tag()=="fmt ","not trace WAV");
        Need(r.ReadInt32()==16&&r.ReadInt16()==1&&r.ReadInt16()==1&&r.ReadInt32()==24000,"expected mono PCM16/24kHz");
        Need(r.ReadInt32()==48000&&r.ReadInt16()==2&&r.ReadInt16()==16&&Tag()=="data","invalid WAV format");
        int n=r.ReadInt32();Need(n>0&&n<=24000*30*2&&n%2==0,"invalid trace length");var bytes=r.ReadBytes(n);Need(bytes.Length==n,"truncated WAV");return bytes;}
    var referencePcm=ReadTrace(args[1]+"-ref.wav");var micPcm=ReadTrace(args[1]+"-mic.wav");Need(referencePcm.Length==micPcm.Length,"trace length mismatch");
    var replay=new UChatAudioProcessor(UChatAudioMode.AecFullDuplex);var renderFrame=new float[frame];var pcmFrame=new byte[frame*2];double a=0,b=0;int valid=0;
    for(int offset=0;offset+frame*2<=micPcm.Length;offset+=frame*2){for(int j=0;j<frame;j++)renderFrame[j]=Decode(referencePcm,offset/2+j);Array.Copy(micPcm,offset,pcmFrame,0,pcmFrame.Length);
        replay.WriteRender(renderFrame,frame,offset/2,offset==0);replay.BeginCapture(offset/2);replay.ProcessCapture(pcmFrame);
        if(replay.Diagnostics.ErleValid){valid++;for(int j=0;j<frame;j++){float x=Decode(micPcm,offset/2+j),y=Decode(pcmFrame,j);a+=x*x;b+=y*y;}}}
    Console.WriteLine(replay.Status);Console.WriteLine($"Replay: {valid} estimated far-only frames; {(valid>0?Db(a,b).ToString("F1")+" dB":"ERLE unavailable")}");return;
}
var rng=new Random(13579);
// Test an unknown 73.5 ms bulk delay, three acoustic paths and unrelated near speech.
var aec=new AcousticEchoCanceller();
Need(aec.Taps==1024&&aec.ReferenceHistorySamples==7200+1024+240-1,"default AEC dimensions");
var history=new float[aec.ReferenceHistorySamples];var mic=new float[frame];var clean=new float[frame];
int lag=1764, nFrames=420, prefix=history.Length;
var far=new float[prefix+nFrames*frame];var near=new float[far.Length];
for(int i=0;i<far.Length;i++){far[i]=Noise(rng)*.45f;near[i]=Noise(rng)*.22f;}
// A deterministic speech-like envelope on the independent near-end signal.
for(int i=0;i<near.Length;i++)near[i]*=.55f+.45f*(float)Math.Sin(i*2*Math.PI/3100);
for(int i=prefix+320*frame;i<far.Length;i++)far[i]=0;
double echoIn=0,echoOut=0,nearPower=0,nearError=0,nearCross=0,nearOut=0,afterIn=0,afterOut=0;
int doubleTalkFrames=0,lockedFrames=0;double worst=0;
for(int f=0;f<nFrames;f++){
    int t=prefix+f*frame;
    Array.Copy(far,t-(history.Length-frame),history,0,history.Length);
    for(int i=0;i<frame;i++){
        int j=t+i;float echo=.62f*far[j-lag]-.21f*far[j-lag-91]+.13f*far[j-lag-487];
        mic[i]=echo+(f>=180&&f<270||f>=350?near[j]:0);
    }
    aec.Process(history,mic,clean);var d=aec.Diagnostics;worst=Math.Max(worst,d.ProcessingMs);
    if(d.DelayLocked)lockedFrames++;
    for(int i=0;i<frame;i++){
        float y=clean[i];Need(float.IsFinite(y)&&Math.Abs(y)<=1,"invalid output");
        if(f>=120&&f<180){echoIn+=mic[i]*mic[i];echoOut+=y*y;}
        if(f>=190&&f<270){float u=near[t+i];nearPower+=u*u;nearError+=(y-u)*(y-u);nearCross+=u*y;nearOut+=y*y;}
        if(f>=290&&f<320){afterIn+=mic[i]*mic[i];afterOut+=y*y;}
        if(f>=365)Need(Math.Abs(y-mic[i])<1e-6,"near-only pass through");
    }
    if(f>=190&&f<270&&d.DoubleTalk)doubleTalkFrames++;
}
Console.WriteLine($"Synthetic ERLE {Db(echoIn,echoOut):F1} dB; after double talk {Db(afterIn,afterOut):F1} dB; near SNR {Db(nearPower,nearError):F1} dB; near gain {nearCross/nearPower:F2}; double talk {doubleTalkFrames}/80; peak {worst:F3} ms");
Need(lockedFrames>360&&Math.Abs(aec.Diagnostics.DelayMs-lag*1000.0/rate)<3,"delay acquisition");
Need(Db(echoIn,echoOut)>15,"far-only cancellation");
Need(Db(afterIn,afterOut)>12,"recovery after double talk");
Need(nearCross/nearPower>.75&&nearCross/nearPower<1.25&&Db(nearPower,nearError)>7&&doubleTalkFrames>40,"double-talk speech preservation");
// A second path jumps by > the FIR window. Confirm reacquisition without a reset call.
var tracking=new AcousticEchoCanceller();var h=new float[tracking.ReferenceHistorySamples];
int newLag=3907;int count=340;var render=new float[h.Length+count*frame];for(int i=0;i<render.Length;i++)render[i]=Noise(rng)*.4f;
double jumpInput=0,jumpOutput=0;
for(int f=0;f<count;f++){int t=h.Length+f*frame;int l=f<150?lag:newLag;Array.Copy(render,t-(h.Length-frame),h,0,h.Length);for(int i=0;i<frame;i++)mic[i]=.55f*render[t+i-l]+.18f*render[t+i-l-190];tracking.Process(h,mic,clean);if(f>=300)for(int i=0;i<frame;i++){jumpInput+=mic[i]*mic[i];jumpOutput+=clean[i]*clean[i];}}
Need(Math.Abs(tracking.Diagnostics.DelayMs-newLag*1000.0/rate)<3&&Db(jumpInput,jumpOutput)>12,"delay change reacquisition");
Console.WriteLine($"Reacquisition: {tracking.Diagnostics.DelayMs:F2} ms; {Db(jumpInput,jumpOutput):F1} dB");
// Test the real PCM/timestamp bridge: fragmented render writes, 20 ms capture chunks,
// non-zero clock origin and callback jitter. No networking or audio devices.
var processor=new UChatAudioProcessor(UChatAudioMode.AecFullDuplex);
const long origin=1000000;int bridgeFrames=260, bridgeDelay=1399;var source=new float[(bridgeFrames+4)*frame];var captured=new float[source.Length];
for(int i=0;i<source.Length;i++)source[i]=Noise(rng)*.42f;
for(int i=bridgeDelay;i<source.Length;i++)captured[i]=source[i-bridgeDelay]*.6f;
var chunk=new float[frame];double raw=0,processed=0;
for(int f=0;f<bridgeFrames;f++){
    Array.Copy(source,f*frame,chunk,0,frame);
    processor.WriteRender(chunk,frame,origin+f*frame+(f%3-1)*24,f==0);
    if(f%2==0)continue;
    int first=(f-1)*frame;var pcm=Encode(captured,first,2*frame);
    processor.BeginCapture(origin+first+(f%5-2)*12);processor.ProcessCapture(pcm);
    if(f>200)for(int i=0;i<2*frame;i++){float d=captured[first+i],o=Decode(pcm,i);raw+=d*d;processed+=o*o;}
}
Need(processor.Diagnostics.Frames==bridgeFrames&&processor.Diagnostics.DelayLocked&&Db(raw,processed)>15,"timestamp/PCM bridge");
Console.WriteLine($"PCM bridge ERLE {Db(raw,processed):F1} dB; {processor.Status}");
// Zero reference and cancellation keep the microphone unchanged; no look-ahead.
var empty=new UChatAudioProcessor(UChatAudioMode.AecFullDuplex);empty.BeginCapture(origin);var input=Encode(near,0,2*frame);var clone=(byte[])input.Clone();empty.ProcessCapture(input);Need(input.SequenceEqual(clone),"silence reference transparency");
empty.WriteRender(chunk,frame,origin+2*frame,true);empty.DiscardFutureRender(origin+2*frame);input=(byte[])clone.Clone();empty.ProcessCapture(input);Need(input.SequenceEqual(clone),"future reference cancellation");
// Modes and legacy JSON compatibility.
var settings=new UChatSettings();Need(settings.AudioMode==UChatAudioMode.AecFullDuplex,"default AEC");
var legacy=JsonSerializer.Deserialize<UChatSettings>("{\"HalfDuplex\":true}")!;Need(legacy.AudioMode==UChatAudioMode.HalfDuplex,"legacy half duplex");
foreach(var mode in Enum.GetValues<UChatAudioMode>()){
    settings.AudioMode=mode;Need(settings.AudioMode==mode,"mode round trip");
    if(mode!=UChatAudioMode.AecFullDuplex){var off=new UChatAudioProcessor(mode);input=(byte[])clone.Clone();off.ProcessCapture(input);Need(input.SequenceEqual(clone),"AEC bypass");}
}
// Preallocated processing path: measure managed allocation after JIT warmup.
var alloc=new AcousticEchoCanceller();Array.Fill(h,.01f);Array.Clear(mic);for(int i=0;i<20;i++)alloc.Process(h,mic,clean);
long before=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<100;i++)alloc.Process(h,mic,clean);long bytes=GC.GetAllocatedBytesForCurrentThread()-before;
Need(bytes==0,"AEC allocated "+bytes+" managed bytes");
// Measure active filter cost and allocations (including delay search), with no CI timing gate.
for(int i=0;i<h.Length;i++)h[i]=Noise(rng)*.4f;for(int i=0;i<frame;i++)mic[i]=h[alloc.MaxDelaySamples+alloc.Taps-1-lag+i]*.6f;
for(int i=0;i<30;i++)alloc.Process(h,mic,clean);
var timer=Stopwatch.StartNew();before=GC.GetAllocatedBytesForCurrentThread();for(int i=0;i<100;i++)alloc.Process(h,mic,clean);bytes=GC.GetAllocatedBytesForCurrentThread()-before;timer.Stop();
Need(bytes==0,"active AEC allocated "+bytes+" managed bytes");
Console.WriteLine($"Active average {timer.Elapsed.TotalMilliseconds/100:F3} ms/frame, SIMD={System.Numerics.Vector.IsHardwareAccelerated}, allocations={bytes}");
// Calibrated near-end VAD: a weak voiced signal below the old relative-energy
// guard, a louder echo, and a correlated echo-only path perturbation. Compare
// the same input with the additional detector disabled, including allocations.
{
    const int total=180, weakStart=70, weakEnd=120, weakLag=1600;
    var enabled=new AcousticEchoCanceller();var disabled=new AcousticEchoCanceller{NearEndVadEnabled=false};
    var w=new float[enabled.Taps];w[enabled.Taps-1-120]=.1f;
    var profile=new AecProfile{Taps=enabled.Taps,MaxDelaySamples=enabled.MaxDelaySamples,Delay=1480,PeakLag=weakLag,NoisePower=1e-10,VoicePower=1e-4,Weights=w};
    Need(enabled.TryLoadProfile(profile)&&disabled.TryLoadProfile(profile),"near VAD profile");
    var vh=new float[enabled.ReferenceHistorySamples];var vm=new float[frame];var vo=new float[frame];var old=new float[frame];
    var vx=new float[vh.Length+total*frame];var voice=new float[frame];var random=new Random(761);
    for(int i=0;i<vx.Length;i++)vx[i]=Noise(random)*.08f;
    int falseVad=0, falseDouble=0, weakVad=0, weakNew=0, weakOld=0;double nc=0,oc=0,np=0,echoRaw=0,vadEchoOut=0;long vadAlloc=0;
    for(int f=0;f<total;f++){
        int t=vh.Length+f*frame;Array.Copy(vx,t-(vh.Length-frame),vh,0,vh.Length);
        for(int i=0;i<frame;i++){
            int j=t+i;double phase=2*Math.PI*173*j/rate;
            voice[i]=f>=weakStart&&f<weakEnd?(float)(.0018*Math.Sin(phase)+.0006*Math.Sin(2*phase)):0;
            vm[i]=(f>=35&&f<weakStart?.105f:.1f)*vx[j-weakLag]+voice[i];
        }
        long a=GC.GetAllocatedBytesForCurrentThread();enabled.Process(vh,vm,vo,verifiedProfile:true);
        if(f>=30)vadAlloc+=GC.GetAllocatedBytesForCurrentThread()-a;
        disabled.Process(vh,vm,old,verifiedProfile:true);
        if(f>=20&&f<weakStart){if(enabled.LastVadCandidate)falseVad++;if(enabled.Diagnostics.DoubleTalk)falseDouble++;for(int i=0;i<frame;i++){echoRaw+=vm[i]*vm[i];vadEchoOut+=vo[i]*vo[i];}}
        if(f>=weakStart+3&&f<weakEnd){if(enabled.LastVadCandidate)weakVad++;if(enabled.Diagnostics.DoubleTalk)weakNew++;if(disabled.Diagnostics.DoubleTalk)weakOld++;for(int i=0;i<frame;i++){np+=voice[i]*voice[i];nc+=voice[i]*vo[i];oc+=voice[i]*old[i];}}
    }
    Console.WriteLine($"Near VAD: false {falseVad}/{weakStart-20}, false double {falseDouble}; quiet {weakVad} candidates, double {weakNew} vs {weakOld}; voice gain {nc/np:F2} vs {oc/np:F2}; echo ERLE {Db(echoRaw,vadEchoOut):F1} dB; alloc {vadAlloc}");
    Need(falseVad<=2&&falseDouble<=2&&Db(echoRaw,vadEchoOut)>15,"near VAD false echo release");
    Need(weakVad>=30&&weakNew>=30&&weakNew>weakOld&&nc/np>.65&&nc>oc*1.5,"near VAD weak voice preservation");
    Need(vadAlloc==0,"near VAD allocated managed memory");
}
// Automatic local calibration, silent profile reuse, failed silent loopback,
// and aligned WAV trace output. Simulate the acoustic device at the PCM bridge.
string dir=Path.Combine(Path.GetTempPath(),"motionai-aec-"+Guid.NewGuid().ToString("N"));
try{
    UChatAudioProcessor Calibrate(bool force,bool echo,bool record,bool weak=false,bool retry=false){
        var p=new UChatAudioProcessor(UChatAudioMode.AecFullDuplex,onsetLookaheadMs:60);p.StartCalibration(dir,weak?"weak-device":retry?"retry-device":"test-device",true,force,record);
        var r=new float[frame];var x=new float[3200*frame];var m=new float[frame];var random=new Random(146);
        for(int f=0;f<3200&&p.CalibrationActive;f++){
            int t=f*frame;Array.Clear(r);if(p.CalibrationNeedsRender)p.ReadCalibrationRender(r);Array.Copy(r,0,x,t,frame);
            p.WriteRender(r,frame,origin+t,f==0);
            for(int i=0;i<frame;i++){int j=t+i;float ambient=Noise(random)*(weak ? .00002f : .0002f);float speech=force&&f>=200&&f<600?Noise(random)*(weak ? .006f : .15f):0;
                // A quiet path below the old -70 dBFS threshold; retry case
                // deliberately withholds the acoustic path during attempt one.
                bool audible=echo&&(!retry||f>=1350);float scale=weak ? .006f : 1f;
                m[i]=ambient+speech+scale*((audible&&j>=1600 ? .65f*x[j-1600] : 0)+(audible&&j>=1813 ? .13f*x[j-1813] : 0));}
            p.BeginCapture(origin+t);p.ProcessCapture(Encode(m,0,frame));
        }
        Need(!p.CalibrationActive,"calibration did not finish");p.FlushTrace();Console.WriteLine(p.Status);return p;
    }
    var calibrated=Calibrate(true,true,true);Need(!calibrated.CalibrationFailed,"calibration failed with synthetic echo");
    Need(Directory.GetFiles(dir,"profile-*.json").Length==1,"profile not saved");
    var wav=Directory.GetFiles(Path.Combine(dir,"traces"),"*.wav");Need(wav.Length==3&&wav.Select(f=>new FileInfo(f).Length).Distinct().Count()==1,"trace not aligned");
    var verified=Calibrate(false,true,false);Need(!verified.CalibrationFailed&&!verified.CalibrationActive&&!verified.CalibrationNeedsRender&&verified.Diagnostics.DelayLocked&&verified.Status.Contains("profile loaded (no test sound)"),"saved profile did not load silently");
    var noStimulus=new float[frame];Need(verified.ReadCalibrationRender(noStimulus)==0&&noStimulus.All(v=>v==0),"saved profile emitted test sound");
    var incompatible=new UChatAudioProcessor(UChatAudioMode.AecFullDuplex,taps:2048);incompatible.StartCalibration(dir,"test-device",true);
    Need(incompatible.CalibrationActive&&!incompatible.CalibrationNeedsRender,"incompatible profile did not start fresh quiet measurement");
    var failed=Calibrate(true,false,false);Need(failed.CalibrationFailed&&failed.Status.Contains("Trial 3/3"),"no echo should exhaust retries and fail safely");
    var quiet=Calibrate(true,true,false,weak:true);Need(!quiet.CalibrationFailed&&quiet.Diagnostics.DelayLocked,"weak echo calibration");
    // Verified profile, then a new segment after silence. Speech-like correlated
    // reference with a different amplitude from the calibration stimulus.
    const int liveFrames=180, liveLag=1600;
    var live=new float[liveFrames*frame];var liveMic=new float[frame];var liveRef=new float[frame];var liveRandom=new Random(980);
    float colored=0;for(int i=0;i<live.Length;i++){colored=.82f*colored+.18f*Noise(liveRandom);live[i]=.7f*colored*(.65f+.35f*(float)Math.Sin(i*.001));}
    double liveIn=0,liveOut=0,userIn=0,userOut=0;int liveDouble=0,userDouble=0;
    for(int f=0;f<liveFrames;f++){
        int t=f*frame;Array.Copy(live,t,liveRef,0,frame);
        quiet.WriteRender(liveRef,frame,origin+4000L*frame+t,f==0);
        for(int i=0;i<frame;i++){int j=t+i;float echo=.006f*((j>=liveLag ? .65f*live[j-liveLag]:0)+(j>=1813 ? .13f*live[j-1813]:0));
            float speech=f>=100&&f<150?Noise(liveRandom)*.012f:0;liveMic[i]=echo+speech;if(f>=100&&f<150)userIn+=speech*speech;}
        quiet.BeginCapture(origin+4000L*frame+t);var pcm=Encode(liveMic,0,frame);quiet.ProcessCapture(pcm);
        if(f>=8&&f<100){if(quiet.Diagnostics.DoubleTalk)liveDouble++;for(int i=0;i<frame;i++)liveIn+=liveMic[i]*liveMic[i];}
        if(f>=14&&f<106)for(int i=0;i<frame;i++){float v=Decode(pcm,i);liveOut+=v*v;}
        if(f>=103&&f<148&&quiet.Diagnostics.DoubleTalk)userDouble++;
        if(f>=109&&f<154)for(int i=0;i<frame;i++){float v=Decode(pcm,i);userOut+=v*v;}
    }
    Console.WriteLine($"Verified TTS-like weak echo: {Db(liveIn,liveOut):F1} dB; false double {liveDouble}; true double {userDouble}; near output/input RMS {Math.Sqrt(userOut/userIn):F2}");
    Need(Db(liveIn,liveOut)>15&&liveDouble<15,"verified profile leaked echo or false double talk");
    Need(userDouble>30&&userOut>userIn*.5,"verified profile suppressed near speech");
    // Known calibrated path: near speech is weaker than the calibration voice,
    // comparable to echo, and must retain its first candidate frame. Profile
    // loading is silent; verify both six- and 100-frame ordered lookahead.
    var known=new AcousticEchoCanceller();var coeff=new float[known.Taps];coeff[known.Taps-1-120]=.1f;
    string key=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("onset-device")));
    File.WriteAllText(Path.Combine(dir,"profile-"+key+".json"),JsonSerializer.Serialize(new AecProfile{
        Taps=known.Taps,MaxDelaySamples=known.MaxDelaySamples,Delay=1480,PeakLag=1600,NoisePower=1e-10,VoicePower=1e-4,Weights=coeff}));
    foreach(int lookahead in new[]{60,1000}){
    int delayFrames=lookahead/10;
    var onset=new UChatAudioProcessor(UChatAudioMode.AecFullDuplex,onsetLookaheadMs:lookahead);onset.StartCalibration(dir,"onset-device",true);
    Need(onset.CaptureLookaheadMs==lookahead&&!onset.CalibrationActive,"known profile failed to load");
    var onsetRandom=new Random(299);var onsetSource=new float[(100+delayFrames)*frame];var onsetSpeech=new float[onsetSource.Length];
    for(int i=0;i<onsetSource.Length;i++){onsetSource[i]=Noise(onsetRandom)*.06f;if(i>=40*frame&&i<60*frame)onsetSpeech[i]=Noise(onsetRandom)*.005f;}
    double onsetInput=0,onsetCross=0,echoOnlyOutput=0;int firstDouble=-1;
    for(int f=0;f<100+delayFrames;f++){
        int t=f*frame;Array.Copy(onsetSource,t,liveRef,0,frame);onset.WriteRender(liveRef,frame,origin+t,f==0);
        for(int i=0;i<frame;i++){int j=t+i;liveMic[i]=(j>=1600?.1f*onsetSource[j-1600]:0)+onsetSpeech[j];}
        onset.BeginCapture(origin+t);var pcm=Encode(liveMic,0,frame);onset.ProcessCapture(pcm);
        if(onset.Diagnostics.DoubleTalk&&firstDouble<0)firstDouble=f;
        if(f>=14+delayFrames&&f<40+delayFrames)for(int i=0;i<frame;i++){float v=Decode(pcm,i);echoOnlyOutput+=v*v;}
        if(f==40+delayFrames)for(int i=0;i<frame;i++){float v=onsetSpeech[40*frame+i];onsetInput+=v*v;onsetCross+=v*Decode(pcm,i);}
    }
    Console.WriteLine($"Quiet barge-in: first double talk frame {firstDouble}, recovered {onset.RecoveredOnsetFrames}, onset gain {onsetCross/onsetInput:F2}, echo-only output power {echoOnlyOutput/(26*frame):G3}");
    Need(firstDouble>=40&&firstDouble<=43&&onset.RecoveredOnsetFrames>0&&onsetCross/onsetInput>2,"quiet barge-in onset not recovered");
    Need(echoOnlyOutput/(26*frame)<1e-6,"silent profile echo-only output leaked");
    // Explicit capture reset discards old lookahead after mute or manual clear.
    onset.RequestCaptureReset();onset.BeginCapture(origin+(100+delayFrames)*frame);var resetPcm=Encode(liveMic,0,frame);onset.ProcessCapture(resetPcm);
    Need(resetPcm.All(v=>v==0),"capture reset retained buffered speech");
    }
    // The separate opt-in conversation trace starts with the first reference,
    // even when the calibration recording has already reached its file limit.
    for(int f=0;f<30;f++){
        Array.Copy(live,f*frame,liveRef,0,frame);calibrated.WriteRender(liveRef,frame,origin+4000L*frame+f*frame,f==0);
        calibrated.BeginCapture(origin+4000L*frame+f*frame);calibrated.ProcessCapture(new byte[frame*2]);
    }
    calibrated.FlushTrace();Need(Directory.GetFiles(Path.Combine(dir,"traces"),"aec-conversation-*.wav").Length==3,"separate conversation trace missing");
    var retried=Calibrate(true,true,false,retry:true);Need(!retried.CalibrationFailed&&retried.Status.Contains("Trial 2/3"),"automatic retry with restored echo");
}finally{if(Directory.Exists(dir))Directory.Delete(dir,true);}
Console.WriteLine("AecSmoke PASS");
