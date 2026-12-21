using System.Diagnostics;
using MotionAI.DotNet.UChat;

namespace MotionAI.DotNet.Avatar;

/// <summary>Optional renderer capability for transient gestures. All calls are on the frame thread.</summary>
public interface ISpeechAvatarMotion : IAvatarMotion
{
    bool IsBusy {get;}
    bool IsPlaying {get;}
    void SetSpeechReservation(bool reserved);
    Task GenerateSpeechAsync(string prompt,float duration,CancellationToken ct);
    void CancelSpeech();
}

/// <summary>Single frame-thread owner of local motion requests. Network workers return data only.</summary>
public sealed class AvatarMotionCoordinator : IDisposable
{
    readonly IAvatarMotion motion;
    readonly ISpeechAvatarMotion? speech;
    readonly ISpeechMotionAnalyzer? analyzer;
    readonly SpeechMotionSettings settings;
    readonly bool externalAnalysis;
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly CancellationTokenSource life=new();
    const double MaxGestureAge=10;
    long epoch=-1,analysisEpoch;
    bool submitted,suppressed,disposed,activeSpeech,activeCancelled,startedPlaying;
    double submittedAt;
    string pendingText="";
    SpeechMotionDecision? pendingSpeech;
    (string Prompt,float Duration,bool Repeat)? pendingExplicit;
    Task<SpeechMotionDecision?>? analysis;
    Task? generation;
    CancellationTokenSource? analysisToken,generationToken;
    public string LastError {get;private set;}="";
    public string Status=>LastError.Length!=0?LastError:pendingExplicit!=null?"explicit queued":generation!=null?activeCancelled?"cancelling":activeSpeech?"speech "+motion.Status:motion.Status:analysis!=null?"speech analyzing":pendingSpeech!=null?"speech waiting":motion.Status;
    public AvatarMotionCoordinator(IAvatarMotion motion,SpeechMotionSettings settings,ISpeechMotionAnalyzer? analyzer)
     :this(motion,settings,analyzer,false){}
    public AvatarMotionCoordinator(IAvatarMotion motion,SpeechMotionSettings settings,ISpeechMotionAnalyzer? analyzer,bool externalAnalysis)
    {this.motion=motion;this.settings=settings;this.analyzer=analyzer;this.externalAnalysis=externalAnalysis;speech=motion as ISpeechAvatarMotion;}
    public bool CanAcceptSpeech=>Enabled&&!suppressed&&pendingExplicit==null&&!(generation!=null&&!activeSpeech);
    public void OfferSpeech(long sourceEpoch,SpeechMotionDecision gesture,double age)
    {
        if(disposed||!externalAnalysis||sourceEpoch!=epoch||!CanAcceptSpeech||age<0||age>MaxGestureAge)return;
        submittedAt=clock.Elapsed.TotalSeconds-age;pendingSpeech=gesture;
    }
    public void InvalidateConversation(){InvalidateSpeech();}
    bool Enabled=>speech!=null&&(analyzer!=null||externalAnalysis)&&settings.Frequency!="off";
    bool Fresh=>clock.Elapsed.TotalSeconds-submittedAt<=MaxGestureAge;
    static bool MotionTool(string name)=>name is "generate_motion" or "stop_motion" or "set_motion_behavior";
    public void Observe(UChatResponseSnapshot snapshot)
    {
        if(disposed)return;
        if(snapshot.Epoch!=epoch){epoch=snapshot.Epoch;submitted=suppressed=false;InvalidateSpeech();}
        if(snapshot.Tools.Any(MotionTool)){suppressed=true;InvalidateSpeech();}
        if(!Enabled){InvalidateSpeech();return;}
        if(externalAnalysis||suppressed||submitted||snapshot.Text.Trim().Length==0)return;
        // One meaningful early sentence per user turn, or the completed unpunctuated response.
        int boundary=snapshot.Text.IndexOfAny(new[]{'。','！','？','．','!','?','\n','.'});
        if(boundary<0&&!snapshot.Completed)return;
        submitted=true;submittedAt=clock.Elapsed.TotalSeconds;
        pendingText=(boundary>=0?snapshot.Text.Substring(0,boundary+1):snapshot.Text).Trim();
    }
    public void Explicit(string prompt,float duration,bool repeat)
    {
        suppressed=true;InvalidateSpeech();pendingExplicit=(prompt,duration,repeat);LastError="";
        if(generation!=null&&!activeSpeech&&!activeCancelled){activeCancelled=true;generationToken?.Cancel();motion.Stop();}
    }
    public void StopAll(){suppressed=true;InvalidateSpeech();pendingExplicit=null;CancelGeneration();motion.Stop();LastError="";}
    public void SetBehavior(string mode,string policy){StopAll();motion.SetBehavior(mode,policy);}
    void InvalidateSpeech()
    {
        pendingText="";pendingSpeech=null;analysisToken?.Cancel();
        if(generation!=null&&activeSpeech&&!activeCancelled){CancelGeneration();speech!.CancelSpeech();}
    }
    void CancelGeneration(){if(generation!=null){activeCancelled=true;generationToken?.Cancel();}}
    void FinishGeneration()
    {
        speech?.SetSpeechReservation(false);
        generation=null;generationToken?.Dispose();generationToken=null;activeCancelled=activeSpeech=startedPlaying=false;
    }
    public void Tick()
    {
        if(disposed)return;
        if(!Enabled)InvalidateSpeech();
        if(analysis?.IsCompleted==true){try{var decision=analysis.GetAwaiter().GetResult();if(analysisEpoch==epoch&&!suppressed&&Enabled&&Fresh&&analysisToken?.IsCancellationRequested==false)pendingSpeech=decision;}
            catch(OperationCanceledException){}catch(Exception e){if(analysisEpoch==epoch&&!suppressed&&analysisToken?.IsCancellationRequested==false)LastError="解析LLM："+MotionAI.DotNet.LLM.LlmError.Describe(e);}
            analysis=null;analysisToken?.Dispose();analysisToken=null;}
        if(generation!=null){
            if(activeSpeech&&!activeCancelled){startedPlaying|=speech!.IsPlaying;if(!startedPlaying&&!Fresh){CancelGeneration();speech.CancelSpeech();}}
            if(generation.IsCompleted){
                bool failed=false;try{generation.GetAwaiter().GetResult();}catch(OperationCanceledException){failed=true;}catch(Exception e){failed=true;if(!activeCancelled)LastError="motion failed: "+e.GetType().Name;}
                // A completed generation is not completed playback. Reservation prevents Engine dispatch until the next frame.
                if(activeCancelled||failed||!(speech?.IsBusy??(motion.Status is "playing" or "generating"))){if(failed&&activeSpeech&&!activeCancelled)speech!.CancelSpeech();FinishGeneration();}
            }
        }
        if(pendingExplicit is {} explicitRequest){if(generation==null){pendingExplicit=null;Start(explicitRequest.Prompt,explicitRequest.Duration,explicitRequest.Repeat,false);}return;}
        if(suppressed||!Enabled)return;
        if(!externalAnalysis&&analysis==null&&pendingText.Length!=0){string text=pendingText;pendingText="";if(Fresh&&!(generation!=null&&!activeSpeech)){
            analysisEpoch=epoch;analysisToken=CancellationTokenSource.CreateLinkedTokenSource(life.Token);var ct=analysisToken.Token;string frequency=settings.Frequency;LastError="";
            analysis=Task.Run(()=>analyzer!.AnalyzeAsync(text,frequency,ct),ct);}}
        if(pendingSpeech!=null&&!Fresh)pendingSpeech=null;
        if(pendingSpeech is {} gesture&&generation==null&&!speech!.IsBusy){pendingSpeech=null;Start(gesture.Prompt,gesture.Duration,false,true);}
    }
    void Start(string prompt,float duration,bool repeat,bool transient)
    {
        LastError="";activeSpeech=transient;activeCancelled=startedPlaying=false;generationToken=CancellationTokenSource.CreateLinkedTokenSource(life.Token);
        try{speech?.SetSpeechReservation(true);generation=transient?speech!.GenerateSpeechAsync(prompt,duration,generationToken.Token):motion.GenerateAsync(prompt,duration,repeat,generationToken.Token);}
        catch(Exception e){LastError="motion failed: "+e.GetType().Name;if(transient)speech!.CancelSpeech();FinishGeneration();}
    }
    public void Dispose()
    {
        if(disposed)return;disposed=true;life.Cancel();InvalidateSpeech();CancelGeneration();pendingExplicit=null;
        var a=analysisToken;var g=generationToken;
        if(analysis!=null)_=analysis.ContinueWith(t=>{_=t.Exception;a?.Dispose();analyzer?.Dispose();},TaskScheduler.Default);else{a?.Dispose();analyzer?.Dispose();}
        if(generation!=null)_=generation.ContinueWith(t=>{_=t.Exception;g?.Dispose();},TaskScheduler.Default);else g?.Dispose();
        speech?.SetSpeechReservation(false);life.Dispose();
    }
}
