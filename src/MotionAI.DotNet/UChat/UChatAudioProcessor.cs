using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Security.Cryptography;
using System.Threading;

namespace MotionAI.DotNet.UChat;

public enum UChatAudioMode { AecFullDuplex, HalfDuplex, FullDuplex }

/// <summary>Common capture/render bridge. Render callbacks publish timestamped PCM into a bounded ring;
/// only the capture thread runs DSP. Time is in 24 kHz samples on a shared monotonic clock.</summary>
public sealed class UChatAudioProcessor
{
    const int Rate=AcousticEchoCanceller.SampleRate, Frame=AcousticEchoCanceller.FrameSamples;
    const int RingSize=65536, Mask=RingSize-1;
    readonly AcousticEchoCanceller? filter;
    readonly float[]? reference, history, microphone, output;
    readonly long[]? stamps;
    readonly object renderGate=new();
    long renderNext=long.MinValue,captureNext=long.MinValue;
    double frameMs,meanFrameMs,peakFrameMs;
    volatile AecCalibration? calibration;
    AecWaveTrace? trace,calibrationTrace;
    bool traceConversationStarted, recordTrace, lastFar, lastDoubleTalk;
    string traceDirectory="";
    long runtimeFrames,farFrames,doubleFrames,echoFrames,uncertainFrames;
    float appliedInputGain=1;
    // Only calibrated full-duplex audio is delayed. Fixed-rate output means no
    // replayed PCM or gaps in the existing 20 ms transport.
    public const int OnsetLookaheadMs=1000;
    readonly int onsetLookaheadMs;
    readonly OnsetBuffer? onset;
    readonly float[]? linear;
    int resetCaptureRequested,poorPathRun;
    bool profileWarning;
    public int CaptureLookaheadMs=>calibration?.Verified==true?onsetLookaheadMs:0;
    public long RecoveredOnsetFrames=>onset?.RecoveredFrames??0;
    public void RequestCaptureReset()=>Interlocked.Exchange(ref resetCaptureRequested,1);
    double farInput,farOutput;
    public bool EventLogging {get;set;}
    public string RuntimeSummary=>$"far {farFrames}/{runtimeFrames} | double {doubleFrames} | echo {echoFrames} | uncertain {uncertainFrames} | far in/out {Level(farInput,farFrames):F1}/{Level(farOutput,farFrames):F1} dBFS";
    static double Level(double sum,long n)=>10*Math.Log10(Math.Max(1e-12,n>0?sum/n:0));
    public void LogEvent(string name,long? timestamp=null){if(EventLogging&&filter!=null)Console.WriteLine($"[AEC {(timestamp??NowSamples)/(double)Rate:F3}s] {name} | {RuntimeSummary}");}
    public bool CalibrationActive=>calibration?.Active==true;
    public bool CalibrationFailed=>calibration?.FailedCalibration==true;
    public bool CalibrationNeedsRender=>calibration?.NeedsRender==true;
    public void StartCalibration(string directory,string deviceKey,bool enabled,bool force=false,bool record=false)
    {
        if(filter==null)return;
        if(CalibrationActive)return;
        FlushTrace();traceDirectory=Path.Combine(directory,"traces");recordTrace=record;traceConversationStarted=false;
        trace=null;calibrationTrace=record&&enabled?new AecWaveTrace(traceDirectory,"calibration"):null;
        runtimeFrames=farFrames=doubleFrames=echoFrames=uncertainFrames=0;farInput=farOutput=0;lastFar=lastDoubleTalk=false;appliedInputGain=1;poorPathRun=0;profileWarning=false;onset!.Reset();
        if(!enabled){calibration=null;return;}
        filter.Reset();captureNext=long.MinValue;frameMs=meanFrameMs=peakFrameMs=0;
        lock(renderGate){Array.Fill(stamps!,long.MinValue);renderNext=long.MinValue;}
        using var sha=SHA256.Create();string key=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(deviceKey))).Replace("-","");
        calibration=new AecCalibration(filter,Path.Combine(directory,"profile-"+key+".json"),force);
        if(!CalibrationActive)calibrationTrace=null;
    }
    public int ReadCalibrationRender(float[] samples)=>calibration?.Read(samples)??0;
    public void TickCalibration(){calibration?.CheckTimeout();calibrationTrace?.Flush(!CalibrationActive);trace?.Flush();}
    public void FlushTrace(){calibrationTrace?.Flush(true);trace?.Flush(true);}
    public UChatAudioMode Mode {get;}
    public AecDiagnostics Diagnostics=>filter?.Diagnostics??default;
    public static long NowSamples=>(long)(Stopwatch.GetTimestamp()*(double)Rate/Stopwatch.Frequency);
    public UChatAudioProcessor(UChatAudioMode mode,int taps=AcousticEchoCanceller.DefaultTaps,int maxDelayMs=AcousticEchoCanceller.DefaultMaxDelayMs,bool holdAdaptationOnDoubleTalk=true,int onsetLookaheadMs=OnsetLookaheadMs,bool nearEndVadEnabled=true,float nearEndVadSensitivity=.70f)
    {
        if(onsetLookaheadMs<0||onsetLookaheadMs>1000||onsetLookaheadMs%10!=0)throw new ArgumentOutOfRangeException(nameof(onsetLookaheadMs));
        if(!(nearEndVadSensitivity>=0&&nearEndVadSensitivity<=1))throw new ArgumentOutOfRangeException(nameof(nearEndVadSensitivity));
        this.onsetLookaheadMs=onsetLookaheadMs;Mode=mode;if(mode!=UChatAudioMode.AecFullDuplex)return;
        filter=new AcousticEchoCanceller(taps,maxDelayMs){HoldAdaptationOnDoubleTalk=holdAdaptationOnDoubleTalk,NearEndVadEnabled=nearEndVadEnabled,NearEndVadSensitivity=nearEndVadSensitivity};
        reference=new float[RingSize];stamps=new long[RingSize];Array.Fill(stamps,long.MinValue);
        history=new float[filter.ReferenceHistorySamples];microphone=new float[Frame];output=new float[Frame];
        linear=new float[Frame];onset=new OnsetBuffer(onsetLookaheadMs);
    }
    // Unity callbacks can arrive in bursts; StereoKit passes the estimated start of
    // the queued stream chunk. Keep a continuous sample clock across ordinary jitter.
    public void WriteRender(float[] samples,int count,long estimatedStart,bool newSegment=false)
    {
        if(filter==null)return;
        if(samples==null||count<0||count>samples.Length)throw new ArgumentException("AEC render buffer");
        lock(renderGate){
            if(newSegment||renderNext==long.MinValue||Math.Abs(estimatedStart-renderNext)>Rate/10)renderNext=estimatedStart;
            for(int i=0;i<count;i++){long t=renderNext+i;int slot=(int)(t&Mask);float v=samples[i];reference![slot]=float.IsNaN(v)||float.IsInfinity(v)?0:Math.Max(-1,Math.Min(1,v));stamps![slot]=t;}
            renderNext+=count;
        }
    }
    // On interrupted playback invalidate scheduled-but-not-yet-played reference.
    // Keep the past (acoustic tail) and the learned room response.
    public void DiscardFutureRender(long now)
    {
        if(filter==null)return;
        lock(renderGate){for(int i=0;i<RingSize;i++)if(stamps![i]>=now)stamps[i]=long.MinValue;renderNext=long.MinValue;}
    }
    // The estimate is the first sample of the next complete encoded chunk, including
    // any encoder carry. Maintain sample continuity rather than following frame jitter.
    public void BeginCapture(long estimatedStart)
    {
        if(filter==null)return;
        if(captureNext==long.MinValue||Math.Abs(estimatedStart-captureNext)>Rate*60/1000){
            if(captureNext!=long.MinValue){filter.RecheckTiming();}captureNext=estimatedStart;
        }
    }
    /// <summary>Process PCM16 LE in-place, in 10 ms frames; preserve the existing wire chunk size.</summary>
    public void ProcessCapture(byte[] pcm)
    {
        if(filter==null)return;
        if(pcm==null||pcm.Length==0||pcm.Length%(Frame*2)!=0)throw new ArgumentException("AEC requires whole 10 ms PCM frames");
        if(captureNext==long.MinValue)throw new InvalidOperationException("BeginCapture must precede PCM");
        for(int offset=0;offset<pcm.Length;offset+=Frame*2){
            long begin=Stopwatch.GetTimestamp();
            if(Interlocked.Exchange(ref resetCaptureRequested,0)!=0)onset!.Reset();
            long start=captureNext-(history!.Length-Frame);
            lock(renderGate){for(int i=0;i<history.Length;i++){long t=start+i;int slot=(int)(t&Mask);history[i]=stamps![slot]==t?reference![slot]:0;}}
            for(int i=0;i<Frame;i++){int k=offset+i*2;microphone![i]=unchecked((short)(pcm[k]|pcm[k+1]<<8))/32768f;}
            bool local=CalibrationActive, verified=calibration?.Verified==true;
            filter.Process(history,microphone!,output!,calibration?.IsTrial==true,verified);
            var d=filter.Diagnostics;
            calibration?.Observe(microphone!,output!,d);
            if(local)calibrationTrace?.Add(microphone!,history,history.Length-Frame,output!);
            else{
                runtimeFrames++;
                // Do not amplify residual echo by the quiet-room speech gain. Only
                // allow that gain during near speech or when no echo is predicted.
                float desired=calibration?.InputGain??1;
                // On a new render segment the calibrated delay can temporarily miss
                // the reference window. Attenuate weak ambiguous input, but do not
                // gate a normal-level voice just because reference history exists.
                bool uncertain=verified&&!d.FarEndActive&&filter.LastReferencePower>1e-7&&
                    filter.LastMicPower<Math.Max(1e-9,(calibration?.VoicePower??0)*.1);
                if(verified&&((d.FarEndActive&&!filter.LastNearEvidence)||uncertain))desired=Math.Min(1,desired);
                if(uncertain){uncertainFrames++;for(int i=0;i<Frame;i++)output![i]*=.35f;}
                // Fast restoration for confirmed speech; echo-only gain stays at
                // the proven dev4 bound. Candidate frames are recoverable below.
                appliedInputGain=filter.LastNearEvidence||desired<appliedInputGain?desired:appliedInputGain+.5f*(desired-appliedInputGain);
                for(int i=0;i<Frame;i++)output![i]=Math.Max(-1,Math.Min(1,output[i]*appliedInputGain));
                // A stale saved room response should be visible, not silently
                // trigger a loud calibration in the middle of a conversation.
                if(verified&&d.FarEndActive&&!d.DoubleTalk&&!filter.LastNearCandidate&&d.ErleValid){
                    poorPathRun=d.LinearErleDb<3?Math.Min(100,poorPathRun+1):Math.Max(0,poorPathRun-2);
                    if(poorPathRun>=100&&!profileWarning){profileWarning=true;LogEvent("AEC path changed or poor cancellation: recalibrate audio");}
                }
                if(d.FarEndActive){farFrames++;if(d.DoubleTalk)doubleFrames++;if(filter.LastEchoDominant)echoFrames++;farInput+=filter.LastMicPower;double power=0;for(int i=0;i<Frame;i++)power+=output![i]*output[i];farOutput+=power/Frame;}
                if(d.FarEndActive!=lastFar||d.DoubleTalk!=lastDoubleTalk){lastFar=d.FarEndActive;lastDoubleTalk=d.DoubleTalk;if(EventLogging)LogEvent($"far={lastFar} doubleTalk={lastDoubleTalk} echo={filter.LastEchoDominant} coherence={filter.LastCoherence:F2} direct={filter.LastDirectCorrelation:F2} nearVAD={filter.LastVadConfidence:F2} vadCandidate={filter.LastVadCandidate} gain={appliedInputGain:F2}");}
                // Start the conversation trace at actual playback, not at connection.
                if(recordTrace&&!traceConversationStarted&&filter.LastReferencePower>1e-7){traceConversationStarted=true;trace=new AecWaveTrace(traceDirectory,"conversation");}
                if(verified){
                    bool candidate=filter.LastNearCandidate&&d.FarEndActive;
                    if(candidate)filter.CopyLinearResidual(linear!);
                    onset!.Push(output!,linear!,microphone!,history,history.Length-Frame,candidate,filter.LastNearEvidence,calibration!.InputGain,trace);
                }else trace?.Add(microphone!,history,history.Length-Frame,output!);
            }
            for(int i=0;i<Frame;i++){float v=output![i];int value=(int)Math.Round(Math.Max(-1,Math.Min(32767f/32768,v))*32768);int k=offset+i*2;pcm[k]=(byte)(value&255);pcm[k+1]=(byte)((value>>8)&255);}
            captureNext+=Frame;
            frameMs=(Stopwatch.GetTimestamp()-begin)*1000.0/Stopwatch.Frequency;
            meanFrameMs=filter.Diagnostics.Frames==1?frameMs:.95*meanFrameMs+.05*frameMs;peakFrameMs=Math.Max(peakFrameMs,frameMs);
        }
    }
    public string Status
    {
        get{
            if(filter==null)return Mode==UChatAudioMode.HalfDuplex?"Half duplex (AEC off)":"Full duplex (AEC off)";
            var d=Diagnostics;
            string state=d.DelayLocked?(d.DoubleTalk?"double talk":d.FarEndActive?"tracking":"idle"):"searching";
            string delay=d.DelayLocked?$"{d.DelayMs:F1} ms":"--";
            string erle=d.ErleValid?$"{d.ErleDb:F1} dB (linear {d.LinearErleDb:F1})":"--";
            string extra=(calibration==null?"":calibration.Status+"\n")+(calibrationTrace==null?"":calibrationTrace.Status+"\n")+(trace==null?"":trace.Status+"\n")+(profileWarning?"AEC cancellation weak: consider Recalibrate audio\n":"");
            return extra+$"AEC {state} | delay {delay} | corr {filter.LastCorrelation:F2}\nAEC {frameMs:F2} ms / 10 ms (avg {meanFrameMs:F2}, peak {peakFrameMs:F2})\nDSP {d.ProcessingMs:F2} ms\nERLE {erle} | SIMD {(System.Numerics.Vector.IsHardwareAccelerated?"on":"scalar")}\nEcho {filter.LastEchoDominant} | near {filter.LastNearEvidence} | coherence {filter.LastCoherence:F2} | gain {appliedInputGain:F2}x | candidate {filter.LastNearCandidate}\nNear VAD {(filter.NearEndVadEnabled?"on":"off")} | score {filter.LastVadConfidence:F2} | sensitivity {filter.NearEndVadSensitivity:F2} | band {filter.LastVadBandRatio:F2} | periodicity {filter.LastVadPeriodicity:F2}\nOnset buffer {CaptureLookaheadMs} ms | recovered {onset!.RecoveredFrames} frames\n{RuntimeSummary}";
        }
    }
    // Fixed lookahead. Recover only candidate residuals, allowing short gaps
    // between candidates; never replay raw microphone or extra packets.
    sealed class OnsetBuffer
    {
        readonly int Delay, Slots;
        readonly float[] normal, recover, mic, reference;
        readonly bool[] pending;
        int next,count,run,gap;
        public OnsetBuffer(int ms){Delay=ms/10;Slots=Delay+1;normal=new float[Slots*Frame];recover=new float[Slots*Frame];mic=new float[Slots*Frame];reference=new float[Slots*Frame];pending=new bool[Slots];}
        public long RecoveredFrames {get;private set;}
        public void Reset(){next=count=run=gap=0;Array.Clear(pending,0,pending.Length);RecoveredFrames=0;}
        public void Push(float[] output,float[] linear,float[] input,float[] history,int refOffset,
            bool candidate,bool confirmed,float gain,AecWaveTrace? trace)
        {
            int offset=next*Frame;
            Array.Copy(output,0,normal,offset,Frame);
            pending[next]=candidate&&!confirmed;
            if(pending[next])for(int i=0;i<Frame;i++)recover[offset+i]=Math.Max(-1,Math.Min(1,linear[i]*gain));
            Array.Copy(input,0,mic,offset,Frame);Array.Copy(history,refOffset,reference,offset,Frame);
            if(candidate){
                if(confirmed){
                    for(int age=1;age<=Math.Min(run,Delay);age++){
                        int slot=(next-age+Slots)%Slots;
                        if(!pending[slot])continue;
                        Array.Copy(recover,slot*Frame,normal,slot*Frame,Frame);pending[slot]=false;RecoveredFrames++;
                    }
                }
                run=Math.Min(Delay,run+1);gap=0;
            }else if(run>0&&gap<10){gap++;run=Math.Min(Delay,run+1);}else{run=gap=0;}
            next=(next+1)%Slots;
            if(count<Delay){count++;Array.Clear(output,0,Frame);return;}
            int read=next*Frame;Array.Copy(normal,read,output,0,Frame);pending[next]=false;
            trace?.AddFrame(mic,read,reference,read,output);
        }
    }
}
