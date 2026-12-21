using System;
using System.IO;
using System.Text;
using System.Text.Json;

namespace MotionAI.DotNet.UChat;

// Capture thread owns the measurements. The render thread only reads the phase
// and consumes the precomputed local stimulus, under the stimulus lock.
internal sealed class AecCalibration
{
    const int Rate=AcousticEchoCanceller.SampleRate, Frame=AcousticEchoCanceller.FrameSamples;
    const int Quiet=1, Speech=2, Trial=3, Passed=4, Failed=5;
    readonly AcousticEchoCanceller filter;
    readonly object gate=new();
    readonly float[] stimulus=new float[6*Rate];
    readonly string path;
    volatile int phase;
    int frames,rendered,tail,measured,clipped,trialClipped,attempt=1;
    const int MaxAttempts=3;
    double trialMicPeak,trialRefPeak,trialCorrelation;
    float stimulusScale=1;
    string previous="";
    double noise,voice,raw,clean;
    bool reused;
    long started;
    string result="";
    public float InputGain {get;private set;}=1;
    public bool Active=>phase>=Quiet&&phase<=Trial;
    public bool IsTrial=>phase==Trial;
    public bool FailedCalibration=>phase==Failed;
    public bool Verified=>phase==Passed;
    public double VoicePower=>voice;
    public bool NeedsRender {get{lock(gate)return phase==Trial&&rendered<stimulus.Length;}}
    public AecCalibration(AcousticEchoCanceller filter,string profilePath,bool force)
    {
        this.filter=filter;path=profilePath;
        if(!force&&path.Length>0)try{
            var info=new FileInfo(path);if(info.Exists&&info.Length<=100000){var p=JsonSerializer.Deserialize<AecProfile>(File.ReadAllText(path));reused=p!=null&&filter.TryLoadProfile(p);if(reused){noise=SafePower(p!.NoisePower);voice=SafePower(p.VoicePower);if(!VoiceDetected){reused=false;filter.Reset();}else SetGain();}}
        }catch(Exception){/* A missing or incompatible profile always triggers a full calibration. */}
        if(reused){
            filter.SetVoicePower(voice);
            result=$"Calibration profile loaded (no test sound) | delay {filter.Diagnostics.DelayMs:F1} ms\nNoise {Db(noise):F1} dBFS | speech RMS max {Db(voice):F1} dBFS | gain {InputGain:F2}x\nRecalibrate audio if the device or room has changed";
            phase=Passed;return;
        }
        // Deterministic shaped wideband noise: soften high frequencies while
        // retaining broadband excitation. Digital peak <= .1 before retry scaling.
        var rng=new Random(93842);float low=0;
        for(int i=0;i<stimulus.Length;i++){
            float v=(float)(2*rng.NextDouble()-1);low=.65f*low+.35f*v;
            float env=Math.Min(1,Math.Min(i,stimulus.Length-1-i)/(Rate*.25f));
            stimulus[i]=.10f*(.45f*v+.55f*low)*env;
        }
        noise=voice=0;started=UChatAudioProcessor.NowSamples;phase=Quiet;
    }
    public int Read(float[] samples)
    {
        lock(gate){Array.Clear(samples,0,samples.Length);if(phase!=Trial)return 0;int n=Math.Min(samples.Length,stimulus.Length-rendered);for(int i=0;i<n;i++)samples[i]=stimulus[rendered+i]*stimulusScale;rendered+=n;return n;}
    }
    static double SafePower(double p)=>double.IsNaN(p)||double.IsInfinity(p)?0:Math.Max(0,Math.Min(1,p));
    bool VoiceDetected=>voice>Math.Max(1e-9,noise*4);
    void SetGain(){InputGain=VoiceDetected?(float)Math.Max(.5,Math.Min(8,.12/Math.Sqrt(voice))):1;}
    static double Db(double p)=>10*Math.Log10(Math.Max(1e-12,p));
    public void Observe(float[] mic,float[] output,AecDiagnostics d)
    {
        if(!Active)return;
        double a=0,b=0;foreach(float v in mic){a+=v*v;if(Math.Abs(v)>.98f){if(phase==Trial)trialClipped++;else clipped++;}}foreach(float v in output)b+=v*v;a/=Frame;b/=Frame;
        frames++;
        switch(phase){
            case Quiet:
                noise+=a;
                if(frames>=200){noise/=frames;filter.SetNoisePower(noise);frames=0;phase=Speech;}
                break;
            case Speech:
                voice=Math.Max(voice,a);
                if(frames>=400){SetGain();frames=0;phase=Trial;}
                break;
            case Trial:
                int emitted;lock(gate)emitted=rendered;
                trialMicPeak=Math.Max(trialMicPeak,a);trialRefPeak=Math.Max(trialRefPeak,filter.LastReferencePower);trialCorrelation=Math.Max(trialCorrelation,filter.LastCorrelation);
                // Evaluate the last part of the stimulus, not the initial convergence burst.
                if(emitted>=stimulus.Length/2&&emitted<stimulus.Length&&d.DelayLocked&&d.FarEndActive){raw+=a;clean+=b;measured++;}
                if(emitted>=stimulus.Length)tail++;
                // Keep local capture isolated through the queued audio and room tail.
                if(tail>=150)Finish();
                break;
        }
        if(Active&&UChatAudioProcessor.NowSamples-started>Rate*50L)Abort("Calibration timeout: check microphone and output device");
    }
    public void CheckTimeout(){if(Active&&UChatAudioProcessor.NowSamples-started>Rate*50L)Abort("Calibration timeout: check microphone and output device");}
    void Finish()
    {
        var d=filter.Diagnostics;
        double erle=10*Math.Log10((raw+1e-12)/(clean+1e-12));
        bool voiceDetected=VoiceDetected;
        bool ok=voiceDetected&&measured>=50&&d.DelayLocked&&erle>=10&&raw/measured>Math.Max(1e-8,noise*2)&&clipped<240&&trialClipped<240;
        if(!ok&&voiceDetected&&clipped<240&&trialClipped<240&&attempt<MaxAttempts){
            previous=$"Attempt {attempt}: {erle:F1} dB, corr {trialCorrelation:F2}, frames {measured}";
            // First retry at a higher, bounded stimulus level. A failed saved
            // profile must not contaminate a fresh delay search.
            if(reused&&path.Length>0)try{File.Delete(path);}catch(Exception){}
            reused=false;filter.Reset();filter.SetNoisePower(noise);
            lock(gate){attempt++;stimulusScale=attempt==2?2f:3f;rendered=0;}
            tail=measured=trialClipped=0;raw=clean=trialMicPeak=trialRefPeak=trialCorrelation=0;
            return;
        }
        result=$"Calibration {(ok?"passed":"failed")} | {(measured>0?erle.ToString("F1")+" dB":"ERLE --")} | delay {(d.DelayLocked?d.DelayMs.ToString("F1"):"--")} ms\nNoise {Db(noise):F1} dBFS | speech RMS max {Db(voice):F1} dBFS | clipped {clipped}";
        if(reused)result+=ok?" | saved profile verified":" | saved profile verification failed";
        result+=$" | gain {InputGain:F2}x\nTrial {attempt}/{MaxAttempts} | corr {trialCorrelation:F2} | frames {measured}\nTrial mic {Db(trialMicPeak):F1} dBFS | ref {Db(trialRefPeak):F1} dBFS";
        if(previous.Length>0)result+="\n"+previous;
        if(ok)filter.SetVoicePower(voice);
        if(ok&&path.Length>0)try{Directory.CreateDirectory(Path.GetDirectoryName(path)!);var p=filter.ExportProfile();p.NoisePower=noise;p.VoicePower=voice;File.WriteAllText(path+".tmp",JsonSerializer.Serialize(p));if(File.Exists(path))File.Replace(path+".tmp",path,null);else File.Move(path+".tmp",path);}catch(Exception e){result+=" | profile save: "+e.GetType().Name;}
        if(!ok&&reused)try{File.Delete(path);}catch(Exception){}
        if(!ok){
            if(!voiceDetected)result+=" | speech not detected";
            if(clipped>=240||trialClipped>=240)result+=" | clipping: lower input level";
            if(measured<50||!d.DelayLocked)result+=" | no reliable echo reference";
            result+="\nLocal half-duplex protection: recalibrate or check playback level";
        }
        phase=ok?Passed:Failed;
    }
    public void Abort(string reason){result=reason+"\nLocal half-duplex protection";phase=Failed;}
    public string Status=>phase switch{
        Quiet=>"Calibration: remain quiet (2 s)",
        Speech=>"Calibration: speak normally (4 s)",
        Trial=>$"Calibration {attempt}/{MaxAttempts}: stay quiet\nPlaying soft test noise (6 s + tail) | level {stimulusScale:F0}x\nCorr {trialCorrelation:F2} | mic {Db(trialMicPeak):F1} dBFS | ref {Db(trialRefPeak):F1} dBFS",
        _=>result};
}

// Opt-in bounded trace. Writes only on capture/main thread, never render callback.
internal sealed class AecWaveTrace
{
    const int Rate=AcousticEchoCanceller.SampleRate;
    readonly short[] mic=new short[Rate*30],reference=new short[Rate*30],output=new short[Rate*30];
    readonly string directory,label;
    int count;
    public string Status {get;private set;}="AEC WAV recording enabled (max 30 s)";
    bool saved;
    public AecWaveTrace(string directory,string label="capture"){this.directory=directory;this.label=label;}
    static short Pcm(float x)=>(short)Math.Round(Math.Max(-1,Math.Min(32767f/32768,x))*32768);
    public void Add(float[] m,float[] r,int start,float[] o)=>AddFrame(m,0,r,start,o);
    public void AddFrame(float[] m,int micStart,float[] r,int start,float[] o){if(saved)return;for(int i=0;i<o.Length&&count<mic.Length;i++,count++){mic[count]=Pcm(m[micStart+i]);reference[count]=Pcm(r[start+i]);output[count]=Pcm(o[i]);}}
    public void Flush(bool force=false){if(saved||count==0||(!force&&count<mic.Length))return;saved=true;try{Directory.CreateDirectory(directory);string stem=Path.Combine(directory,"aec-"+label+"-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff"));Write(stem+"-mic.wav",mic);Write(stem+"-ref.wav",reference);Write(stem+"-out.wav",output);Status="AEC WAV saved: "+stem;}catch(Exception e){Status="AEC WAV save failed: "+e.GetType().Name;}}
    void Write(string path,short[] data){using var w=new BinaryWriter(File.Create(path));w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(36+2*count);w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(Rate);w.Write(Rate*2);w.Write((short)2);w.Write((short)16);w.Write(Encoding.ASCII.GetBytes("data"));w.Write(2*count);for(int i=0;i<count;i++)w.Write(data[i]);}
}
