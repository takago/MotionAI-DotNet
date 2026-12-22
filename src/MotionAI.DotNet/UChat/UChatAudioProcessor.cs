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
    long renderSegments,renderReanchors,captureReanchors,missingReferenceSamples,referenceHistorySamples;
    double maxCaptureJumpMs,maxRenderJumpMs;
    public AudioDiagnostic? Diagnostic {get;set;} // configure before device start; offline sessions only
    public bool CalibrationCaptureBlocked=>calibration?.CaptureBlocked==true;
    public AecCalibrationSnapshot CalibrationSnapshot=>calibration?.Snapshot??default;
    public string TimingSummary=>$"Timing: render segments {renderSegments}, render reanchors {renderReanchors}, capture reanchors {captureReanchors} | max jump render/capture {maxRenderJumpMs:F1}/{maxCaptureJumpMs:F1} ms | reference missing {missingReferenceSamples}/{referenceHistorySamples} samples (includes no playback)";
    public bool RetryFailedCalibration(){
        if(calibration?.FailedCalibration!=true)return false;
        onset!.Reset();appliedInputGain=1;captureNext=long.MinValue;
        lock(renderGate){Array.Fill(stamps!,long.MinValue);renderNext=long.MinValue;}
        if(recordTrace)calibrationTrace=new AecWaveTrace(traceDirectory,"calibration-retry");
        return calibration.RetryFailedStage();
    }
    double frameMs,meanFrameMs,peakFrameMs;
    volatile AecCalibration? calibration;
    AecWaveTrace? trace,calibrationTrace;
    bool traceConversationStarted, recordTrace, lastFar, lastDoubleTalk;
    string traceDirectory="";
    long runtimeFrames,farFrames,doubleFrames,echoFrames,uncertainFrames;
    float appliedInputGain=1;
    readonly AecSendGuard sendGuard=new AecSendGuard();
    long guardedFrames,blockedEchoFrames,allowedNearFrames,rejectedDtdFrames,independentVadFrames,strongVoiceFrames,gapVoiceFrames;
    public string SendGuardSummary=>$"送信保護: {guardedFrames} フレーム / エコー抑止 {blockedEchoFrames} / 発話許可 {allowedNearFrames} / DTDのみ拒否 {rejectedDtdFrames} / VAD {independentVadFrames} / 強発話 {strongVoiceFrames} / 無参照発話 {gapVoiceFrames}";
    // Only calibrated full-duplex audio is delayed. Fixed-rate output means no
    // replayed PCM or gaps in the existing 20 ms transport.
    public const int OnsetLookaheadMs=1000;
    int onsetLookaheadMs;
    OnsetBuffer? onset;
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
    public void LogEvent(string name,long? timestamp=null){if(EventLogging&&filter!=null)Console.WriteLine($"[AEC {(timestamp??NowSamples)/(double)Rate:F3}s] {name} | {RuntimeSummary} | {SendGuardSummary} | delay {Diagnostics.DelayMs:F1} ms / corr {filter.LastCorrelation:F2}");}
    public bool CalibrationActive=>calibration?.Active==true;
    public bool CalibrationFailed=>calibration?.FailedCalibration==true;
    public bool CalibrationNeedsRender=>calibration?.NeedsRender==true;
    public static string SetupProfilePath(string directory,string deviceKey){using var sha=SHA256.Create();string key=BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(deviceKey))).Replace("-","");return Path.Combine(directory,"profile-"+key+".json");}
    public void StartCalibration(string directory,string deviceKey,bool enabled,bool force=false,bool record=false,bool loadOnly=false,bool useTuning=true)
    {
        if(filter==null)return;
        if(CalibrationActive)return;
        lock(renderGate){renderSegments=renderReanchors=0;maxRenderJumpMs=0;}
        captureReanchors=missingReferenceSamples=referenceHistorySamples=0;maxCaptureJumpMs=0;
        FlushTrace();traceDirectory=Path.Combine(directory,"traces");recordTrace=record;traceConversationStarted=false;
        trace=null;calibrationTrace=record&&enabled&&!loadOnly?new AecWaveTrace(traceDirectory,"calibration"):null;
        sendGuard.Reset();guardedFrames=blockedEchoFrames=allowedNearFrames=rejectedDtdFrames=independentVadFrames=strongVoiceFrames=gapVoiceFrames=0;runtimeFrames=farFrames=doubleFrames=echoFrames=uncertainFrames=0;farInput=farOutput=0;lastFar=lastDoubleTalk=false;appliedInputGain=1;poorPathRun=0;profileWarning=false;onset!.Reset();
        if(!enabled){calibration=null;return;}
        filter.Reset();captureNext=long.MinValue;frameMs=meanFrameMs=peakFrameMs=0;
        lock(renderGate){Array.Fill(stamps!,long.MinValue);renderNext=long.MinValue;}
        calibration=new AecCalibration(filter,SetupProfilePath(directory,deviceKey),force,loadOnly);
        if(loadOnly&&useTuning&&calibration.Verified&&calibration.SetupSensitivity is float sens&&calibration.SetupLookahead is int ms){filter.NearEndVadSensitivity=sens;onsetLookaheadMs=ms;onset=new OnsetBuffer(ms);}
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
            if(renderNext==long.MinValue||newSegment){renderSegments++;renderNext=estimatedStart;}
            else if(Math.Abs(estimatedStart-renderNext)>Rate/10){
                long oldEnd=renderNext;renderReanchors++;maxRenderJumpMs=Math.Max(maxRenderJumpMs,Math.Abs(estimatedStart-oldEnd)*1000.0/Rate);
                // Overlapping timestamps must not leave stale scheduled PCM in the future.
                if(estimatedStart<oldEnd)for(int i=0;i<RingSize;i++)if(stamps![i]>=estimatedStart&&stamps[i]<oldEnd)stamps[i]=long.MinValue;
                renderNext=estimatedStart;
            }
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
            if(captureNext!=long.MinValue){
                double jump=(estimatedStart-captureNext)*1000.0/Rate;captureReanchors++;maxCaptureJumpMs=Math.Max(maxCaptureJumpMs,Math.Abs(jump));
                filter.RecheckTiming();onset!.Reset();sendGuard.Reset();
                calibration?.TimingDiscontinuity(jump);
                LogEvent($"Capture clock reanchor {jump:F1} ms");
            }captureNext=estimatedStart;
        }
    }
    /// <summary>Process PCM16 LE in-place, in 10 ms frames; preserve the existing wire chunk size.</summary>
    public void ProcessCapture(byte[] pcm)=>ProcessCapture(pcm,false);
    public void ProcessCapture(byte[] pcm,bool playbackActive)
    {
        if(filter==null)return;
        if(pcm==null||pcm.Length==0||pcm.Length%(Frame*2)!=0)throw new ArgumentException("AEC requires whole 10 ms PCM frames");
        if(captureNext==long.MinValue)throw new InvalidOperationException("BeginCapture must precede PCM");
        for(int offset=0;offset<pcm.Length;offset+=Frame*2){
            long begin=Stopwatch.GetTimestamp();
            if(Interlocked.Exchange(ref resetCaptureRequested,0)!=0){onset!.Reset();sendGuard.Reset();}
            long start=captureNext-(history!.Length-Frame);
            int missing=0;
            lock(renderGate){for(int i=0;i<history.Length;i++){long t=start+i;int slot=(int)(t&Mask);if(stamps![slot]==t)history[i]=reference![slot];else{history[i]=0;missing++;}}}
            missingReferenceSamples+=missing;referenceHistorySamples+=history.Length;
            for(int i=0;i<Frame;i++){int k=offset+i*2;microphone![i]=unchecked((short)(pcm[k]|pcm[k+1]<<8))/32768f;}
            if(Diagnostic is { } diagnostic){
                int absent=0;lock(renderGate){for(int i=0;i<Frame;i++){long t=captureNext+i;if(stamps![(int)(t&Mask)]!=t)absent++;}}
                diagnostic.Observe(microphone!,history,absent,captureNext);captureNext+=Frame;continue;
            }
            bool local=CalibrationActive, verified=calibration?.Verified==true;
            bool trial=calibration?.IsTrial==true;
            // Never train the room filter on countdown/end cues or the user's
            // calibration speech. The last end cue must not alter saved weights.
            if(!local||trial)filter.Process(history,microphone!,output!,trial,verified);
            else Array.Copy(microphone!,output!,Frame);
            var d=filter.Diagnostics;
            if(local){double totalReference=0,currentReference=0;
                for(int i=0;i<history.Length;i++){double power=history[i]*history[i];totalReference+=power;if(i>=history.Length-Frame)currentReference+=power;}
                calibration?.Observe(microphone!,output!,d,currentReference/Frame,totalReference/history.Length);
            }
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
                bool protectedSetup=verified&&filter.SetupProfileProtected;
                if(protectedSetup){
                    // Playback includes queued DAC samples. Aligned far-end history covers
                    // the acoustic tail and short underruns. Do not send ambiguous
                    // microphone frames to a server VAD during this interval.
                    // Strong fallback needs calibrated voice-level energy, a usable echo prediction
                    // and an independent speech-like residual. DTD alone is not sufficient.
                    double noise=calibration!.NoisePower,voice=calibration.VoicePower;
                    double micLevel=filter.LastMicPower,pred=filter.LastPredictedPower;
                    bool aligned=d.DelayLocked&&d.FarEndActive;
                    bool vad=aligned&&filter.LastVadCandidate;
                    bool strong=aligned&&filter.LastNearCandidate&&filter.LastCorrelation>=.55f&&
                        pred>=Math.Max(noise*2,1e-9)&&micLevel>=Math.Max(Math.Max(noise*16,voice*.25),pred*4)&&
                        filter.LastCoherence<.35f&&filter.LastDirectCorrelation<.35f&&
                        (filter.LastVadBandRatio>=.12f||filter.LastVadPeriodicity>=.30f);
                    // During a genuinely silent reference history there is no predicted echo.
                    // Permit ordinary near speech even if the server is still marked as playing.
                    bool quietReference=d.DelayLocked&&!d.FarEndActive&&filter.LastReferencePower<=1e-7;
                    bool gapVoice=quietReference&&micLevel>=Math.Max(Math.Max(noise*12,voice*.06),1e-9);
                    bool echoVeto=(!aligned&&!quietReference)||(filter.LastEchoDominant&&!gapVoice);
                    sendGuard.Step(playbackActive||d.FarEndActive||(!d.DelayLocked&&filter.LastReferencePower>1e-7),
                        aligned&&filter.LastNearCandidate,aligned&&filter.LastNearEvidence,
                        echoVeto,micLevel,noise,voice,desired,independentVoice:vad,strongVoice:strong||gapVoice);
                    if(sendGuard.Protected){if(vad)independentVadFrames++;if(strong)strongVoiceFrames++;if(gapVoice)gapVoiceFrames++;}
                    if(sendGuard.Protected&&d.DoubleTalk&&!vad&&!strong)rejectedDtdFrames++;
                    desired=sendGuard.Gain;
                    if(sendGuard.Protected){guardedFrames++;if(sendGuard.Allow){allowedNearFrames++;}else{blockedEchoFrames++;Array.Clear(output!,0,Frame);}}
                    if(uncertain)uncertainFrames++;
                }else{
                    if(verified&&((d.FarEndActive&&!filter.LastNearEvidence)||uncertain))desired=Math.Min(1,desired);
                    if(uncertain){uncertainFrames++;for(int i=0;i<Frame;i++)output![i]*=.35f;}
                }
                // Gain is restored immediately only with local speech evidence.
                appliedInputGain=(protectedSetup?sendGuard.Confirmed:filter.LastNearEvidence)||desired<appliedInputGain?desired:appliedInputGain+.5f*(desired-appliedInputGain);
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
                    bool candidate=protectedSetup?sendGuard.Candidate:filter.LastNearCandidate&&d.FarEndActive;
                    bool confirmed=protectedSetup?sendGuard.Confirmed:filter.LastNearEvidence;
                    if(candidate){
                        if(d.FarEndActive&&d.DelayLocked&&filter.LastPredictedPower>0)filter.CopyLinearResidual(linear!);
                        else Array.Copy(microphone!,linear!,Frame);
                    }
                    // Recovered onset audio must obey the same gain limit as live protected audio.
                    float recoveryGain=protectedSetup&&sendGuard.Protected?Math.Min(AecSendGuard.ProtectedGainLimit,calibration!.InputGain):calibration!.InputGain;
                    onset!.Push(output!,linear!,microphone!,history,history.Length-Frame,candidate,confirmed,recoveryGain,trace);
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
            return extra+$"AEC {state} | delay {delay} | corr {filter.LastCorrelation:F2}\nAEC {frameMs:F2} ms / 10 ms (avg {meanFrameMs:F2}, peak {peakFrameMs:F2})\nDSP {d.ProcessingMs:F2} ms\nERLE {erle} | SIMD {(System.Numerics.Vector.IsHardwareAccelerated?"on":"scalar")}\nEcho {filter.LastEchoDominant} | near {filter.LastNearEvidence} | coherence {filter.LastCoherence:F2} | gain {appliedInputGain:F2}x | candidate {filter.LastNearCandidate}\nNear VAD {(filter.NearEndVadEnabled?"on":"off")} | score {filter.LastVadConfidence:F2} | sensitivity {filter.NearEndVadSensitivity:F2} | band {filter.LastVadBandRatio:F2} | periodicity {filter.LastVadPeriodicity:F2}\nOnset buffer {CaptureLookaheadMs} ms | recovered {onset!.RecoveredFrames} frames\n{RuntimeSummary}\n{SendGuardSummary} | 学習済み係数 {(filter.SetupProfileProtected?"固定":"従来方式")}\n{TimingSummary}";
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
