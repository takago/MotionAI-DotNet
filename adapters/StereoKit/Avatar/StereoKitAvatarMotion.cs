using System.Collections.Concurrent;
using MotionAI.DotNet;
using MotionAI.DotNet.Avatar;
using StereoKit;

namespace MotionAI.StereoKit;

public sealed class StereoKitAvatarMotion : IAvatarMotion,IDisposable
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
        public readonly CancellationToken Token;
        public readonly bool Repeat;
        public Task<MotionClip> Worker=null!;
        public StreamingMotion? Stream;
        public bool Started,Invalid;
        public Generation(bool repeat,CancellationToken token){Repeat=repeat;Token=token;}
    }
    Generation? job;
    public string Status=>job!=null?"generating":player.Playing?"playing":pose.Mode;
    public StereoKitAvatarMotion(VrmAvatar avatar,EngineConnectionSettings settings)
    {
        this.settings=settings;this.avatar=avatar;
        client=new MotionApiClient(settings.BaseUrl,settings.ApiKey,settings.AllowInsecureRemoteHttp,requestTimeout:TimeSpan.FromSeconds(120),skipTlsVerification:settings.SkipTlsVerification);
        pose=new RecoveringSession(()=>new EngineSocket(settings.BaseUrl,settings.ApiKey,settings.AllowInsecureRemoteHttp,settings.SkipTlsVerification,true,settings.RecognitionModel,settings.OutputLanguage),true);
    }
    public Task GenerateAsync(string prompt,float duration,bool repeat,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();Stop();var g=new Generation(repeat,ct);job=g;
        var request=new GenerationRequest(prompt,Model:settings.GenerationModel,Duration:duration,Steps:4,Language:settings.Language,InitialPose:PoseWire.Initial(avatar.CapturePose()),OutputLanguage:settings.OutputLanguage);
        g.Worker=Task.Run(async()=>{
            byte[] bytes=settings.Stream?await client.GenerateStreamEventsAsync(request,e=>{ct.ThrowIfCancellationRequested();if(g.Events.Count>=256)throw new IOException("Motion event queue overflow");g.Events.Enqueue(e);return Task.CompletedTask;},ct):await client.GenerateAsync(request,ct);
            ct.ThrowIfCancellationRequested();return MotionClip.Read(bytes);
        });return g.Done.Task;
    }
    void Abandon(){var old=job;job=null;if(old!=null){old.Done.TrySetCanceled();_=old.Worker.ContinueWith(t=>{_=t.Exception;},TaskScheduler.Default);}}
    public void Stop(){Abandon();pose.Interrupt();player.Pause();}
    public void SetBehavior(string mode,string policy){if(mode!="off"&&(pose.Socket?.Fresh!=true||pose.Socket.SupportsBehavior!=true))throw new InvalidOperationException("Pose connection not ready");Stop();pose.SetMode(mode,policy);}
    public async Task<string> RecognizePoseAsync(CancellationToken ct){var bytes=VrmaWriter.WritePose(avatar.CapturePose());var result=await client.DescribeAsync(bytes,settings.RecognitionModel,settings.OutputLanguage,ct).ConfigureAwait(false);return result.Text;}
    void PollGeneration()
    {
        var g=job;if(g==null)return;
        if(g.Token.IsCancellationRequested){Abandon();player.Pause();return;}
        try{
            for(int n=0;n<64&&g.Events.TryDequeue(out var e);n++){
                if(g.Repeat||g.Invalid)continue;
                try{switch(e.Progress.Type){case "meta":g.Stream=new StreamingMotion();g.Stream.Begin(e.Json);break;case "chunk":if(g.Stream==null)throw new IOException("No stream metadata");g.Stream.Append(e.Json);if(!g.Started&&g.Stream.Duration>=.25f&&g.Stream.Frames>=2){player.PlayStreaming(g.Stream);g.Started=true;}break;case "final":g.Stream?.Complete();break;}}
                catch{if(g.Started)throw;g.Invalid=true;}
            }
            if(!g.Worker.IsCompleted||!g.Events.IsEmpty)return;
            var result=g.Worker.GetAwaiter().GetResult();if(g.Started)player.CompleteStreaming();else{player.Loop=g.Repeat;player.Play(result);}g.Done.TrySetResult(true);job=null;
        }catch(Exception e){if(g.Started)player.Pause();g.Done.TrySetException(e);job=null;_=g.Worker.ContinueWith(t=>{_=t.Exception;},TaskScheduler.Default);}
    }
    public void Tick(float dt,Vec3 origin)
    {
        PollGeneration();
        if(pose.Active is { } active&&(!ReferenceEquals(player.Clip,active.Clip)||!player.Playing)){if(ReferenceEquals(player.Clip,active.Clip)&&player.CompletedNaturally)pose.ConfirmFinished(active);else pose.StopActive(active);}
        var next=pose.Poll(job!=null||player.Playing);if(pose.TakePlaybackInterrupted())player.Pause();
        if(next!=null){player.Loop=false;player.Play(next.Clip);if(!pose.ConfirmStarted(next))player.Pause();}
        player.Update(dt);avatar.Apply(player.Current);avatar.Draw(origin,player.Travel);
        if(pose.Active is { } completed&&ReferenceEquals(player.Clip,completed.Clip)&&player.CompletedNaturally)pose.ConfirmFinished(completed);
        pose.Publish((seq,t)=>avatar.CaptureFrame(seq,t,player.Travel),job!=null||player.Playing);
    }
    public void Dispose(){Abandon();pose.Dispose();client.Dispose();}
}
