using System;
using System.Diagnostics;
using System.Numerics;

namespace MotionAI.DotNet;

/// <summary>Metrics for the most recent 10 ms capture frame. ERLE is only meaningful during far-end single talk.</summary>
public readonly struct AecDiagnostics
{
    public readonly long Frames;
    public readonly bool DelayLocked, FarEndActive, DoubleTalk, ErleValid;
    public readonly double DelayMs, ProcessingMs, MeanProcessingMs, PeakProcessingMs, ErleDb, LinearErleDb;
    internal AecDiagnostics(long frames, bool locked, bool far, bool doubleTalk, bool valid,
        double delay, double elapsed, double mean, double peak, double erle, double linear)
    {
        Frames=frames; DelayLocked=locked; FarEndActive=far; DoubleTalk=doubleTalk; ErleValid=valid;
        DelayMs=delay; ProcessingMs=elapsed; MeanProcessingMs=mean; PeakProcessingMs=peak; ErleDb=erle; LinearErleDb=linear;
    }
}

/// <summary>
/// Mono 24 kHz time-domain NLMS, with a bounded normalized cross-correlation delay search,
/// double-talk adaptation hold and conservative broadband residual suppression.
/// Single capture-thread ownership; no allocation in Process. ReferenceHistory is oldest first,
/// ending at the time of the last microphone sample (before acoustic delay compensation).
/// </summary>
public sealed class AecProfile
{
    public int Version {get;set;}=1;
    public int Taps {get;set;}
    public int MaxDelaySamples {get;set;}
    public int Delay {get;set;}
    public int PeakLag {get;set;}
    public double NoisePower {get;set;}
    public double VoicePower {get;set;}
    public float[] Weights {get;set;}=Array.Empty<float>();
    public int SetupVersion {get;set;}
    public float SetupVadSensitivity {get;set;}=.5f;
    public int SetupLookaheadMs {get;set;}=800;
    public string? SetupReport {get;set;}
}

public sealed class AcousticEchoCanceller
{
    public const int SampleRate=24000, FrameSamples=240, DefaultTaps=1024, DefaultMaxDelayMs=300;
    const float MinPower=1e-7f, Epsilon=1e-5f;
    const int SearchFrames=10, SearchSamples=SearchFrames*FrameSamples;
    const float MicFloor=1e-10f;
    readonly float[] searchMic=new float[SearchSamples], searchReference;
    int searchCount, farRun, nearRun;
    readonly NearEndVoiceDetector nearVad=new NearEndVoiceDetector();
    // Offline evaluator only: runtime still tracks delay and adapts normally.
    internal bool OfflineSetupFixed {get;set;}
    internal bool OfflineSetupFrozen {get;set;}
    // Saved setup coefficients are the trusted model. Runtime may align the
    // model, but must not learn near speech or destroy it on a timing jump.
    public bool SetupProfileProtected {get;private set;}
    int setupAnchorDelay,setupAnchorPeak;
    readonly float[] setupTemplate=new float[SearchSamples/4];
    internal void SeedSetupDelay(int lag){if(lag<0||lag>maxDelay)throw new ArgumentOutOfRangeException(nameof(lag));Reset();peakLag=lag;delay=Math.Max(0,lag-preRoll);locked=true;OfflineSetupFixed=true;}
    public bool NearEndVadEnabled {get;set;}=true;
    public float NearEndVadSensitivity {get;set;}=.70f;
    public float LastVadConfidence {get;private set;}
    public float LastVadBandRatio=>nearVad.BandRatio;
    public float LastVadPeriodicity=>nearVad.Periodicity;
    public float LastVadResidualFloor=>nearVad.ResidualFloor;
    public bool LastVadCandidate {get;private set;}
    public bool HoldAdaptationOnDoubleTalk {get;set;}=true;
    public float LastCoherence {get;private set;}
    public float LastDirectCorrelation {get;private set;}
    public float LastSuppressionGain {get;private set;}=1;
    public double LastPredictedPower {get;private set;}
    public bool LastEchoDominant {get;private set;}
    public bool LastNearEvidence {get;private set;}
    public bool LastNearCandidate {get;private set;}
    // Copy the linear residual, never raw microphone, for bounded onset recovery.
    internal void CopyLinearResidual(float[] destination){Array.Copy(residual,destination,FrameSamples);}
    public float LastCorrelation {get;private set;}
    public double LastMicPower {get;private set;}
    public double LastReferencePower {get;private set;}
    float MicThreshold=>Math.Max(MicFloor,noisePower*1.2f);
    readonly float[] weights, residual=new float[FrameSamples];
    readonly int maxDelay, taps, preRoll;
    readonly int[] candidates=new int[8];
    readonly float[] scores=new float[8];
    int delay, peakLag, pendingLag=-1, confirmations, hold, learnedFrames;
    long frames;
    bool locked, recheck;
    float gain=1;
    double meanMs, peakMs, smoothErle, smoothLinear;
    bool haveErle;
    float noisePower,voicePower;
    public void SetVoicePower(double power)=>voicePower=(float)(double.IsNaN(power)||double.IsInfinity(power)?0:Math.Max(0,Math.Min(1,power)));
    public void SetNoisePower(double power)=>noisePower=(float)(double.IsNaN(power)||double.IsInfinity(power)?0:Math.Max(0,Math.Min(.01,power)));
    public int Taps=>taps;
    public int MaxDelaySamples=>maxDelay;
    public int ReferenceHistorySamples=>maxDelay+taps+FrameSamples-1;
    public AecDiagnostics Diagnostics {get;private set;}

    public AcousticEchoCanceller(int taps=DefaultTaps,int maxDelayMs=DefaultMaxDelayMs)
    {
        if(taps<128||taps>4096)throw new ArgumentOutOfRangeException(nameof(taps));
        if(maxDelayMs<20||maxDelayMs>500)throw new ArgumentOutOfRangeException(nameof(maxDelayMs));
        this.taps=taps; maxDelay=maxDelayMs*SampleRate/1000; preRoll=Math.Min(120,taps/4);
        weights=new float[taps];searchReference=new float[ReferenceHistorySamples+SearchSamples-FrameSamples];
    }
    public void Reset()
    {
        SetupProfileProtected=false;setupAnchorDelay=setupAnchorPeak=0;
        nearVad.Reset(true);LastVadConfidence=0;LastVadCandidate=false;
        Array.Clear(weights,0,weights.Length); delay=peakLag=confirmations=hold=learnedFrames=0;
        pendingLag=-1; searchCount=farRun=nearRun=0;LastCorrelation=LastCoherence=LastDirectCorrelation=0;LastSuppressionGain=1;LastPredictedPower=0;LastEchoDominant=LastNearEvidence=LastNearCandidate=false;LastMicPower=LastReferencePower=0; noisePower=voicePower=0; locked=haveErle=recheck=false; gain=1; frames=0; meanMs=peakMs=smoothErle=smoothLinear=0; Diagnostics=default;
    }
    public AecProfile ExportProfile()=>new AecProfile{Taps=taps,MaxDelaySamples=maxDelay,Delay=delay,PeakLag=peakLag,Weights=(float[])weights.Clone(),NoisePower=noisePower,VoicePower=voicePower};
    public bool TryLoadProfile(AecProfile p)
    {
        if(p.Version!=1||p.Taps!=taps||p.MaxDelaySamples!=maxDelay||p.Delay<0||p.Delay>maxDelay||p.PeakLag<p.Delay||p.PeakLag>maxDelay||p.PeakLag-p.Delay>=taps||p.Weights==null||p.Weights.Length!=taps)return false;
        double norm=0;foreach(float v in p.Weights){if(float.IsNaN(v)||float.IsInfinity(v)||Math.Abs(v)>4)return false;norm+=v*v;}if(norm<1e-10||norm>16)return false;
        Reset();SetNoisePower(p.NoisePower);Array.Copy(p.Weights,weights,taps);delay=p.Delay;peakLag=p.PeakLag;SetupProfileProtected=p.SetupVersion==1;setupAnchorDelay=delay;setupAnchorPeak=peakLag;locked=true;learnedFrames=20;SetVoicePower(p.VoicePower);Diagnostics=new AecDiagnostics(0,true,false,false,false,peakLag*1000.0/SampleRate,0,0,0,0,0);return true;
    }
    public void RecheckTiming(){nearVad.Reset();LastVadConfidence=0;LastVadCandidate=false;searchCount=farRun=nearRun=0;pendingLag=-1;confirmations=hold=0;gain=1;haveErle=false;recheck=true;}
    static float Dot(float[] a,int offset,float[] b,int count)
    {
        int i=0;float sum=0;
        if(Vector.IsHardwareAccelerated){int width=Vector<float>.Count;Vector<float> acc=Vector<float>.Zero;
            for(;i<=count-width;i+=width)acc+=new Vector<float>(a,offset+i)*new Vector<float>(b,i);
            sum=Vector.Dot(acc,new Vector<float>(1f));}
        for(;i<count;i++)sum+=a[offset+i]*b[i];return sum;
    }
    void Adapt(float[] x,int start,float step)
    {
        int i=0;
        if(Vector.IsHardwareAccelerated){int width=Vector<float>.Count;var s=new Vector<float>(step);
            for(;i<=taps-width;i+=width)(new Vector<float>(weights,i)+s*new Vector<float>(x,start+i)).CopyTo(weights,i);}
        for(;i<taps;i++)weights[i]+=step*x[start+i];
    }
    // Normalized, DC-removed correlation. Search every integer lag with a sparse
    // microphone window, then verify the eight best candidates on all samples.
    float Correlation(float[] x,float[] mic,int lag,int stride)
    {
        int start=maxDelay+taps-1-lag,n=0;double sx=0,sd=0,xx=0,dd=0,xd=0;
        for(int i=0;i<FrameSamples;i+=stride){double a=x[start+i],b=mic[i];sx+=a;sd+=b;xx+=a*a;dd+=b*b;xd+=a*b;n++;}
        xx-=sx*sx/n;dd-=sd*sd/n;xd-=sx*sd/n;
        if(xx<n*MinPower||dd<n*MicThreshold)return 0;
        return (float)Math.Min(1,Math.Abs(xd)/Math.Sqrt(xx*dd));
    }
    // Keep 100 ms of real, contiguous capture/reference history for weak or
    // filtered echo during the controlled calibration trial. No new allocations.
    void CollectSearch(float[] x,float[] mic)
    {
        if(searchCount==0){Array.Copy(x,0,searchReference,SearchSamples-FrameSamples,x.Length);Array.Copy(mic,0,searchMic,SearchSamples-FrameSamples,FrameSamples);}
        else{
            Array.Copy(searchReference,FrameSamples,searchReference,0,searchReference.Length-FrameSamples);
            Array.Copy(x,x.Length-FrameSamples,searchReference,searchReference.Length-FrameSamples,FrameSamples);
            Array.Copy(searchMic,FrameSamples,searchMic,0,SearchSamples-FrameSamples);
            Array.Copy(mic,0,searchMic,SearchSamples-FrameSamples,FrameSamples);
        }
        searchCount=Math.Min(SearchFrames,searchCount+1);
    }
    float LongCorrelation(int lag,int stride)
    {
        int start=maxDelay+taps-1-lag,n=0;double sx=0,sd=0,xx=0,dd=0,xd=0;
        for(int i=0;i<SearchSamples;i+=stride){double a=searchReference[start+i],b=searchMic[i];sx+=a;sd+=b;xx+=a*a;dd+=b*b;xd+=a*b;n++;}
        xx-=sx*sx/n;dd-=sd*sd/n;xd-=sx*sd/n;
        if(xx<n*MinPower||dd<n*MicThreshold)return 0;
        return (float)Math.Min(1,Math.Abs(xd)/Math.Sqrt(xx*dd));
    }
    void Estimate(float[] x,float[] mic,bool longWindow=false)
    {
        Array.Clear(scores,0,scores.Length);
        for(int lag=0;lag<=maxDelay;lag++){
            float score=longWindow?LongCorrelation(lag,8):Correlation(x,mic,lag,4);
            if(score<=scores[scores.Length-1])continue;
            int k=scores.Length-1;while(k>0&&score>scores[k-1]){scores[k]=scores[k-1];candidates[k]=candidates[k-1];k--;}
            scores[k]=score;candidates[k]=lag;
        }
        float best=0;int chosen=0;
        for(int k=0;k<scores.Length&&scores[k]>0;k++){
            int lo=Math.Max(0,candidates[k]-2),hi=Math.Min(maxDelay,candidates[k]+2);
            for(int lag=lo;lag<=hi;lag++){float score=longWindow?LongCorrelation(lag,1):Correlation(x,mic,lag,1);if(score>best){best=score;chosen=lag;}}
        }
        LastCorrelation=best;
        if(best<(longWindow ? .28f : .48f)){pendingLag=-1;confirmations=0;return;}
        // Weak long-window matches must repeat before acquisition. Short-window
        // searching is disabled during an unlocked calibration after warmup.
        if(!locked&&longWindow&&best<.48f){
            if(pendingLag<0||Math.Abs(chosen-pendingLag)>24){pendingLag=chosen;confirmations=1;return;}
            if(++confirmations<2)return;
        }
        if(locked&&chosen>=delay&&chosen<delay+taps/2){peakLag=chosen;pendingLag=-1;confirmations=0;return;}
        if(locked){
            // Do not chase a periodic pitch peak or simultaneous speech. A new delay
            // needs two consistent searches outside the useful span of the filter.
            if(best<(longWindow ? .48f : .65f))return;
            if(pendingLag<0||Math.Abs(chosen-pendingLag)>48){pendingLag=chosen;confirmations=1;return;}
            if(++confirmations<2)return;
        }
        peakLag=chosen;delay=Math.Max(0,chosen-preRoll);locked=true;
        Array.Clear(weights,0,weights.Length);
        // Seed the dominant path only when correlation is strong. This reduces the
        // initial echo burst before NLMS has learned the rest of the room response.
        if(Correlation(x,mic,chosen,1)>=.65f){
            int start=maxDelay+taps-1-chosen;double sx=0,sd=0,xx=0,xd=0;
            for(int i=0;i<FrameSamples;i++){double a=x[start+i],b=mic[i];sx+=a;sd+=b;xx+=a*a;xd+=a*b;}
            xx-=sx*sx/FrameSamples;xd-=sx*sd/FrameSamples;
            if(xx>FrameSamples*MinPower)weights[taps-1-(chosen-delay)]=Clamp((float)(xd/xx),-2,2);
        }
        learnedFrames=hold=0;pendingLag=-1;confirmations=0;gain=1;haveErle=false;
    }
    // Track short timing shifts with a 100 ms window, rather than following
    // individual pitch periods. Keep the room filter when the whole path moves.
    bool TrackLocalDelay()
    {
        float current=LongCorrelation(peakLag,12),best=current;int chosen=peakLag;
        int lo=Math.Max(0,peakLag-240),hi=Math.Min(maxDelay,peakLag+240);
        for(int lag=lo;lag<=hi;lag++){
            float score=LongCorrelation(lag,12);
            if(score>best){best=score;chosen=lag;}
        }
        // Re-evaluate using the same dense window for both candidates.
        current=LongCorrelation(peakLag,1);best=LongCorrelation(chosen,1);LastCorrelation=Math.Max(current,best);
        if(best<.55f||best<current+.15f||Math.Abs(chosen-peakLag)<2){pendingLag=-1;confirmations=0;return current>=.35f;}
        if(pendingLag<0||Math.Abs(chosen-pendingLag)>12){pendingLag=chosen;confirmations=1;return true;}
        if(++confirmations<2)return true;
        int shifted=delay+chosen-peakLag;
        if(shifted>=0&&shifted<=maxDelay&&chosen-shifted<taps){delay=shifted;peakLag=chosen;hold=nearRun=0;haveErle=false;}
        pendingLag=-1;confirmations=0;return true;
    }
    // Compare against the *predicted acoustic echo*, not the raw reference.
    // The fitted impulse response can move the raw correlation peak and invert
    // phase. Shifting the whole saved FIR preserves its learned response.
    bool TrackSetupDelay()
    {
        const int stride=4, radius=480, trim=radius/stride;
        int baseIndex=maxDelay-delay;
        int lo=Math.Max(-radius,Math.Max(-delay,Math.Max(-peakLag,setupAnchorDelay-delay-960)));
        int hi=Math.Min(radius,Math.Min(maxDelay-delay,Math.Min(maxDelay-peakLag,setupAnchorDelay-delay+960)));
        if(lo>0||hi<0)return false;
        for(int j=0;j<setupTemplate.Length;j++)setupTemplate[j]=Dot(searchReference,baseIndex+j*stride,weights,taps);
        double sy=0,yy=0;int n=setupTemplate.Length-2*trim;
        for(int j=trim;j<setupTemplate.Length-trim;j++){double y=searchMic[j*stride];sy+=y;yy+=y*y;}
        yy-=sy*sy/n;if(yy<n*MicThreshold){pendingLag=-1;confirmations=0;return false;}
        float Score(int delta,bool coarse){
            double sx=0,xx=0,xy=0;
            for(int j=trim;j<setupTemplate.Length-trim;j++){
                double x=coarse?setupTemplate[j-delta/stride]:Dot(searchReference,baseIndex+j*stride-delta,weights,taps),y=searchMic[j*stride];
                sx+=x;xx+=x*x;xy+=x*y;
            }
            xx-=sx*sx/n;xy-=sx*sy/n;
            return xx>n*MicFloor?(float)Math.Max(0,Math.Min(1,xy/Math.Sqrt(xx*yy))):0;
        }
        float current=Score(0,true),best=current;int chosen=0;
        for(int delta=-radius;delta<=radius;delta+=stride){if(delta<lo||delta>hi)continue;float score=Score(delta,true);if(score>best){best=score;chosen=delta;}}
        if(chosen!=0&&best>.45f){int coarse=chosen;for(int delta=Math.Max(lo,coarse-3);delta<=Math.Min(hi,coarse+3);delta++){if(delta%stride==0)continue;float score=Score(delta,false);if(score>best){best=score;chosen=delta;}}}
        LastCorrelation=best;
        // Require a meaningful improvement twice in disjoint 100 ms windows.
        // Never shift beyond 40 ms from the calibration; report poor paths instead.
        float threshold=nearRun>0||hold>0?.75f:.60f,improvement=nearRun>0||hold>0?.20f:.12f;
        if(best<threshold||best<current+improvement||Math.Abs(chosen)<2){pendingLag=-1;confirmations=0;return current>=.45f;}
        int proposed=peakLag+chosen;
        if(Math.Abs(proposed-setupAnchorPeak)>960){pendingLag=-1;confirmations=0;return false;}
        if(pendingLag<0||Math.Abs(pendingLag-proposed)>8){pendingLag=proposed;confirmations=1;return true;}
        if(++confirmations<2)return true;
        delay+=chosen;peakLag=proposed;pendingLag=-1;confirmations=hold=nearRun=0;haveErle=false;nearVad.Reset();return true;
    }
    static float Power(float[] a,int start,int length)
    {float sum=0;for(int i=start;i<start+length;i++)sum+=a[i]*a[i];return sum/length;}
    static float Clamp(float v,float lo,float hi)=>Math.Max(lo,Math.Min(hi,v));
    static double Db(double a,double b)=>Math.Max(-40,Math.Min(60,10*Math.Log10((a+1e-12)/(b+1e-12))));

    /// <summary>Process exactly 240 samples. Input history, microphone and output arrays must not alias.</summary>
    public void Process(float[] referenceHistory,float[] microphone,float[] output,bool calibration=false,bool verifiedProfile=false)
    {
        if(referenceHistory==null||referenceHistory.Length!=ReferenceHistorySamples||microphone==null||microphone.Length!=FrameSamples||output==null||output.Length!=FrameSamples||ReferenceEquals(referenceHistory,microphone)||ReferenceEquals(referenceHistory,output)||ReferenceEquals(microphone,output))throw new ArgumentException("AEC buffer size or aliasing");
        long begin=Stopwatch.GetTimestamp();frames++;
        float micPower=Power(microphone,0,FrameSamples);
        float historyPower=Power(referenceHistory,0,referenceHistory.Length);
        LastMicPower=micPower;LastReferencePower=historyPower;
        bool referencePresent=historyPower>MinPower;
        if(calibration||verifiedProfile)CollectSearch(referenceHistory,microphone);else searchCount=0;
        LastVadConfidence=0;LastVadCandidate=false;
        LastCoherence=LastDirectCorrelation=0;LastPredictedPower=0;LastEchoDominant=LastNearEvidence=LastNearCandidate=false;LastSuppressionGain=1;
        if(!OfflineSetupFixed&&referencePresent&&micPower>MicThreshold){
            if(calibration&&!locked){
                if(searchCount==SearchFrames&&frames%10==0){recheck=false;Estimate(referenceHistory,microphone,true);}
            }else if(verifiedProfile&&locked){
                // Preserve the calibration delay through silence and speech onset.
                // Local search is inexpensive; wider reacquisition is occasional.
                // Do not move the echo path during confirmed/candidate near talk.
                // The previous frame's classification is retained in nearRun/hold.
                if(searchCount==SearchFrames&&(SetupProfileProtected?frames%10==0:nearRun==0&&hold==0&&(recheck||frames%10==0))){
                    if(SetupProfileProtected){TrackSetupDelay();recheck=false;}
                    else {bool needWide=!TrackLocalDelay();recheck=false;if(needWide&&frames%30==0)Estimate(referenceHistory,microphone,true);}
                }
            }else if(recheck||(!locked?(frames==1||frames%5==0):frames%15==0)){
                recheck=false;Estimate(referenceHistory,microphone);
            }
        }
        bool far=referencePresent,doubleTalk=false,valid=false;
        if(!locked||!referencePresent||micPower<MicThreshold){Array.Copy(microphone,output,FrameSamples);gain=1;hold=farRun=nearRun=0;}
        else{
            int start=maxDelay-delay;
            float farPower=Power(referenceHistory,start,taps+FrameSamples-1);
            far=farPower>MinPower;
            float predicted=0,err=0,cross=0;
            if(far){
                // Frozen-filter probe before updating: detect double talk independently of
                // the already-adapted residual. A hangover prevents adapting through speech gaps.
                for(int i=0;i<FrameSamples;i++){float y=Dot(referenceHistory,start+i,weights,taps),d=microphone[i],e=d-y;residual[i]=e;predicted+=y*y;err+=e*e;cross+=d*y;}
                predicted/=FrameSamples;err/=FrameSamples;cross/=FrameSamples;
                float coherence=Clamp(cross*cross/(micPower*predicted+1e-20f),0,1);
                LastCoherence=coherence;LastPredictedPower=predicted;
                farRun=Math.Min(1000,farRun+1);
                bool trained=learnedFrames>=20;
                bool near=trained&&err>Math.Max(Math.Max(2e-6f,3*noisePower),.045f*predicted)&&
                    (coherence<.96f||(coherence<.98f&&micPower>1.8f*predicted));
                // During acquisition, low correlation is not a license to learn near-end speech.
                float direct=trained?1:Correlation(referenceHistory,microphone,peakLag,1);
                if(verifiedProfile&&!calibration){
                    // An imperfect echo prediction is not sufficient evidence of near speech.
                    // Use calibrated echo strength, correlation and consecutive evidence.
                    direct=Correlation(referenceHistory,microphone,peakLag,1);LastDirectCorrelation=direct;
                    float weightPower=0;for(int j=0;j<taps;j++)weightPower+=weights[j]*weights[j];
                    float expected=Math.Max(predicted,farPower*weightPower);
                    bool echoLike=direct>=.42f||coherence>=.72f;
                    bool strongNear=err>Math.Max(Math.Max(8*noisePower,2e-9f),expected*.30f)&&
                        ((coherence<.70f&&direct<.42f&&micPower>expected*1.5f)||
                         (micPower>Math.Max(expected*3.0f,12*noisePower)&&coherence<.93f&&direct<.60f));
                    // Calibrated voice level supplies a second, more sensitive path.
                    // Independent residual energy must exceed noise and the echo model;
                    // keep both correlation guards, especially at playback onset.
                    float residualCross=cross-predicted;
                    float residualCoherence=Clamp(residualCross*residualCross/(err*predicted+1e-20f),0,1);
                    bool quietNear=voicePower>0&&trained&&farRun>5&&predicted>expected*.25f&&
                        err>Math.Max(Math.Max(8*noisePower,voicePower*.015f),expected*.18f)&&
                        coherence>.12f&&coherence<.86f&&direct<.90f&&micPower>expected*1.12f&&
                        residualCoherence<.20f&&Correlation(referenceHistory,residual,peakLag,1)<.35f;
                    if(NearEndVadEnabled&&trained){
                        float residualDirect=Correlation(referenceHistory,residual,peakLag,1);
                        float sensitivity=Clamp(NearEndVadSensitivity,0,1);
                        LastVadConfidence=nearVad.Analyze(residual,err,predicted,expected,noisePower,voicePower,
                            residualCoherence,residualDirect,coherence,farRun,sensitivity);
                        LastVadCandidate=LastVadConfidence>=.74f-.23f*sensitivity;
                    }
                    LastNearCandidate=strongNear||quietNear||LastVadCandidate;
                    nearRun=LastNearCandidate?Math.Min(100,nearRun+1):0;
                    LastNearEvidence=nearRun>=2;
                    LastEchoDominant=!LastNearEvidence&&(echoLike||micPower<=Math.Max(expected*2.5f,8*noisePower)||farRun<=10);
                    if(LastNearEvidence)hold=5;else if(LastEchoDominant)hold=0;
                }else if(calibration)hold=0;else if(near||(trained&&predicted<MicThreshold&&micPower>Math.Max(2e-6f,3*noisePower)))hold=5;
                doubleTalk=hold>0;if(hold>0)hold--;
                float mu=(doubleTalk||LastNearCandidate)&&HoldAdaptationOnDoubleTalk ? 0 : calibration ? .50f : trained ? (verifiedProfile&&!LastEchoDominant ? .10f : .35f) : direct>=.25f ? .45f : 0;
                // Reuse the frozen probe when adaptation is held; no second FIR pass.
                float linearPower=err;
                if(OfflineSetupFrozen||(SetupProfileProtected&&verifiedProfile&&!calibration))mu=0;
                if(mu>0){
                    float norm=0;for(int j=0;j<taps;j++){float v=referenceHistory[start+j];norm+=v*v;}
                    linearPower=0;
                    for(int i=0;i<FrameSamples;i++){
                        int pos=start+i;float y=Dot(referenceHistory,pos,weights,taps),e=microphone[i]-y;
                        residual[i]=e;linearPower+=e*e;
                        if(norm>taps*MinPower)Adapt(referenceHistory,pos,mu*e/(norm+Epsilon));
                        if(i+1<FrameSamples){float old=referenceHistory[pos],next=referenceHistory[pos+taps];norm=Math.Max(0,norm-old*old+next*next);}
                    }
                    linearPower/=FrameSamples;
                }
                if(!doubleTalk&&mu>0&&(linearPower<micPower*.65f||direct>=.48f))learnedFrames=Math.Min(1000,learnedFrames+1);
                // Broadband residual suppression, deliberately mild and disabled on double talk.
                // The linear canceller continues predicting echo, even when adaptation is frozen.
                float target=1;
                if(!doubleTalk&&learnedFrames>=20&&predicted>MicThreshold&&(calibration||coherence>.65f))
                    target=Clamp((float)Math.Sqrt((linearPower+MicThreshold)/(predicted+MicThreshold)),.22f,1);
                if(verifiedProfile&&!calibration&&LastEchoDominant&&!doubleTalk){
                    // Fast attack: a single 10 ms leak can trigger a remote VAD.
                    // Strong near evidence releases suppression; never mute all playback.
                    target=Math.Min(target,farRun<=10 ? .10f : .22f);
                    // Tentative independent speech may gently relax suppression,
                    // but full calibrated gain still requires confirmed near talk.
                    if(LastVadCandidate)target=Math.Max(target,.22f+.13f*LastVadConfidence);
                }
                float step=target<gain ? (verifiedProfile&&!calibration ? .90f : .25f) : .85f;gain+=step*(target-gain);
                if(doubleTalk)gain=1;LastSuppressionGain=gain;
                float outPower=0;for(int i=0;i<FrameSamples;i++){float value=Clamp(residual[i]*gain,-1,1);output[i]=value;outPower+=value*value;}
                outPower/=FrameSamples;
                valid=!doubleTalk&&learnedFrames>=20&&predicted>MicThreshold&&micPower>MicThreshold;
                if(valid){double total=Db(micPower,outPower),linear=Db(micPower,linearPower);smoothErle=haveErle ? .9*smoothErle+.1*total : total;smoothLinear=haveErle ? .9*smoothLinear+.1*linear : linear;haveErle=true;}
            }else{Array.Copy(microphone,output,FrameSamples);gain=1;hold=farRun=nearRun=0;}
        }
        if(!far||!locked||micPower<MicThreshold||!verifiedProfile||calibration||!NearEndVadEnabled)nearVad.Reset();
        double elapsed=(Stopwatch.GetTimestamp()-begin)*1000.0/Stopwatch.Frequency;
        meanMs=frames==1?elapsed:meanMs*.95+elapsed*.05;peakMs=Math.Max(peakMs,elapsed);
        Diagnostics=new AecDiagnostics(frames,locked,far,doubleTalk,valid,peakLag*1000.0/SampleRate,elapsed,meanMs,peakMs,smoothErle,smoothLinear);
    }
}
