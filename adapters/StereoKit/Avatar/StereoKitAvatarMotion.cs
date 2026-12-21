using System.Collections.Concurrent;
using MotionAI.DotNet;
using MotionAI.DotNet.Avatar;
using StereoKit;

namespace MotionAI.StereoKit;

public sealed class StereoKitAvatarMotion : ISpeechAvatarMotion,IDisposable
{
    readonly EngineConnectionSettings settings;
    readonly VrmAvatar avatar;
    readonly MotionPlayer player=new(){Loop=false,RootMotion=true};
    readonly MotionApiClient client;
    readonly RecoveringSession pose;
    sealed class Generation
    {
        public readonly ConcurrentQueue<GenerationEvent> Events=new();
        public readonly TaskCompletionSource<bool> Done=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly CancellationTokenSource Life;
        public readonly bool Repeat;
        public readonly string Prompt;
        public readonly float Duration;
        public Task<MotionClip>? Worker;
        public StreamingMotion? Stream;
        public HumanoidPose Initial=new();
        public bool Started,Invalid;
        public int Cycle;
        public Generation(string prompt,float duration,bool repeat,CancellationToken token){Prompt=prompt;Duration=duration;Repeat=repeat;Life=CancellationTokenSource.CreateLinkedTokenSource(token);}
    }
    Generation? job;
    bool localMotionReserved;
    public bool IsBusy=>job!=null||player.Playing;
    public bool IsPlaying=>player.Playing;
    public System.Numerics.Vector3 Travel=>player.Travel;
    public void SetSpeechReservation(bool reserved)=>localMotionReserved=reserved;
    public Task GenerateSpeechAsync(string prompt,float duration,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();if(IsBusy)throw new InvalidOperationException("Player busy");var g=new Generation(prompt,duration,false,ct);job=g;
        try{BeginCycle(g);return g.Done.Task;}catch{Abandon();throw;}
    }
    public void CancelSpeech(){Abandon();player.Pause();}
    public string Status=>job?.Worker!=null?"generating":player.Playing?"playing":pose.Mode;
    public StereoKitAvatarMotion(VrmAvatar avatar,EngineConnectionSettings settings)
    {
        this.settings=settings;this.avatar=avatar;
        client=new MotionApiClient(settings.BaseUrl,settings.ApiKey,settings.AllowInsecureRemoteHttp,requestTimeout:TimeSpan.FromSeconds(120),skipTlsVerification:settings.SkipTlsVerification);
        pose=new RecoveringSession(()=>new EngineSocket(settings.BaseUrl,settings.ApiKey,settings.AllowInsecureRemoteHttp,settings.SkipTlsVerification,true,settings.RecognitionModel,settings.OutputLanguage),true);
    }
    public Task GenerateAsync(string prompt,float duration,bool repeat,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();Stop();var g=new Generation(prompt,duration,repeat,ct);job=g;
        try{BeginCycle(g);return g.Done.Task;}catch{Abandon();throw;}
    }
    // Capture on the renderer thread, including the last applied pose after each cycle.
    // Never use the previous clip's first frame as the new initial pose.
    void BeginCycle(Generation g)
    {
        var ct=g.Life.Token;ct.ThrowIfCancellationRequested();
        g.Initial=avatar.CapturePose();g.Stream=null;g.Started=false;g.Invalid=false;g.Cycle++;
        while(g.Events.TryDequeue(out _)){}
        var request=new GenerationRequest(g.Prompt,Model:settings.GenerationModel,Duration:g.Duration,Steps:4,Language:settings.Language,InitialPose:PoseWire.Initial(g.Initial),OutputLanguage:settings.OutputLanguage);
        Console.WriteLine($"[VoiceAvatar motion] cycle={g.Cycle}, repeat={g.Repeat}, conditioned bones={g.Initial.Rotations.Count}, hipY={g.Initial.HipsOffset.Y:F3}, SSE={settings.Stream}");
        g.Worker=Task.Run(async()=>{
            byte[] bytes=settings.Stream?await client.GenerateStreamEventsAsync(request,e=>{ct.ThrowIfCancellationRequested();if(g.Events.Count>=256)throw new IOException("Motion event queue overflow");g.Events.Enqueue(e);return Task.CompletedTask;},ct):await client.GenerateAsync(request,ct);
            ct.ThrowIfCancellationRequested();return MotionClip.Read(bytes);
        });
    }
    static float Transition(Generation g,HumanoidPose first)
    {
        // The model may only approximately satisfy initialPose. Report its start-pose
        // mismatch and use a longer fade for large differences (not a reset to rest).
        double total=0;int count=0;
        foreach(string bone in PoseWire.Body){if(!g.Initial.Rotations.ContainsKey(bone)||!first.Rotations.ContainsKey(bone))continue;double dot=Math.Clamp(Math.Abs(System.Numerics.Quaternion.Dot(g.Initial.Rotation(bone),first.Rotation(bone))),0.0,1.0);total+=2*Math.Acos(dot)*180/Math.PI;count++;}
        double mean=count==0?0:total/count;
        double hip=Math.Abs(first.HipsOffset.Y-g.Initial.HipsOffset.Y);
        float fade=mean>25||hip>.15?.8f:.4f;
        Console.WriteLine($"[VoiceAvatar motion] cycle={g.Cycle}, first-frame mean rotation delta={mean:F1} deg ({count} joints), hipY delta={hip:F3} m, fade={fade:F1}s");
        return fade;
    }
    static void Release(Generation g,bool cancel)
    {
        if(cancel)g.Life.Cancel();
        var worker=g.Worker;
        if(worker==null){g.Life.Dispose();return;}
        _=worker.ContinueWith(t=>{_=t.Exception;g.Life.Dispose();},TaskScheduler.Default);
    }
    static void FinishAbandoned(Generation g,Exception? error=null)
    {
        g.Life.Cancel();void Finish(){if(error==null)g.Done.TrySetCanceled();else g.Done.TrySetException(error);g.Life.Dispose();}
        if(g.Worker is {} worker)_=worker.ContinueWith(t=>{_=t.Exception;Finish();},TaskScheduler.Default);else Finish();
    }
    void Abandon(){var old=job;job=null;if(old!=null)FinishAbandoned(old);}
    public void Stop(){Abandon();pose.Interrupt();pose.TakePlaybackInterrupted();player.Pause();}
    public void SetBehavior(string mode,string policy){if(mode!="off"&&(pose.Socket?.Fresh!=true||pose.Socket.SupportsBehavior!=true))throw new InvalidOperationException("Pose connection not ready");Stop();pose.SetMode(mode,policy);}
    public async Task<string> RecognizePoseAsync(CancellationToken ct){var bytes=VrmaWriter.WritePose(avatar.CapturePose());var result=await client.DescribeAsync(bytes,settings.RecognitionModel,settings.OutputLanguage,ct).ConfigureAwait(false);return result.Text;}
    void PollGeneration()
    {
        var g=job;if(g==null)return;
        if(g.Life.IsCancellationRequested){Abandon();player.Pause();return;}
        try{
            if(g.Worker==null){
                if(player.Playing)return;
                if(!player.CompletedNaturally){Abandon();return;}
                BeginCycle(g);return;
            }
            for(int n=0;n<64&&g.Events.TryDequeue(out var e);n++){
                if(g.Invalid)continue;
                try{switch(e.Progress.Type){case "meta":g.Stream=new StreamingMotion();g.Stream.Begin(e.Json);break;case "chunk":if(g.Stream==null)throw new IOException("No stream metadata");g.Stream.Append(e.Json);if(!g.Started&&g.Stream.Duration>=.25f&&g.Stream.Frames>=2){player.PlayStreaming(g.Stream,Transition(g,g.Stream.Sample(0)));g.Started=true;}break;case "final":g.Stream?.Complete();break;}}
                catch{if(g.Started)throw;g.Invalid=true;}
            }
            if(!g.Worker.IsCompleted||!g.Events.IsEmpty)return;
            var result=g.Worker.GetAwaiter().GetResult();
            if(g.Started)player.CompleteStreaming();else{player.Loop=false;player.Play(result,Transition(g,result.Sample(0)));}
            g.Worker=null;
            if(!g.Repeat){job=null;g.Done.TrySetResult(true);Release(g,false);}
            // For repeat, wait for natural completion and regenerate from the rendered
            // endpoint. A short generation gap is preferable to jumping to frame zero.
        }catch(Exception e){if(g.Started)player.Pause();job=null;FinishAbandoned(g,e);}
    }
    public void Tick(float dt,Vec3 origin)=>Tick(dt,origin,null);
    public void Tick(float dt,Vec3 origin,Action? beforeDraw)
    {
        PollGeneration();
        if(pose.Active is { } active&&(!ReferenceEquals(player.Clip,active.Clip)||!player.Playing)){if(ReferenceEquals(player.Clip,active.Clip)&&player.CompletedNaturally)pose.ConfirmFinished(active);else pose.StopActive(active);}
        var next=pose.Poll(localMotionReserved||job!=null||player.Playing);if(pose.TakePlaybackInterrupted())player.Pause();
        if(next!=null){player.Loop=false;player.Play(next.Clip);if(!pose.ConfirmStarted(next))player.Pause();}
        player.Update(dt);avatar.Apply(player.Current);beforeDraw?.Invoke();avatar.Draw(origin,player.Travel);
        if(pose.Active is { } completed&&ReferenceEquals(player.Clip,completed.Clip)&&player.CompletedNaturally)pose.ConfirmFinished(completed);
        pose.Publish((seq,t)=>avatar.CaptureFrame(seq,t,player.Travel),localMotionReserved||job!=null||player.Playing);
    }
    public void Dispose(){Abandon();pose.Dispose();client.Dispose();}
}
