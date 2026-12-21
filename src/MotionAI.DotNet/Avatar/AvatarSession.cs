using System.Text.Json;
using MotionAI.DotNet.UChat;

namespace MotionAI.DotNet.Avatar;

/// <summary>Host methods run on the application frame thread. Async implementations must marshal renderer updates back to it.</summary>
public interface IAvatarMotion
{
    Task GenerateAsync(string prompt,float duration,bool repeat,CancellationToken ct);
    void Stop();
    Task<string> RecognizePoseAsync(CancellationToken ct);
    void SetBehavior(string mode,string policy);
    string Status {get;}
}

public sealed class AvatarSession : IDisposable
{
    readonly UChatEngine chat;
    readonly IAvatarMotion motion;
    readonly object gate=new();
    readonly Queue<(Func<Task<object>> Call,CancellationToken Token,TaskCompletionSource<object> Result)> queue=new();
    readonly CancellationTokenSource life=new();
    readonly AvatarMotionCoordinator coordinator;
    readonly PerformanceCoordinator performance;
    bool disposed;
    public string MotionStatus=>performance.Status.Length>0?performance.Status:coordinator.Status;
    public IReadOnlyDictionary<string,float> ExpressionWeights=>performance.ExpressionWeights;
    public EmotionTextFrame? EmotionText=>performance.EmotionText;
    public AvatarSession(UChatEngine chat,IAvatarMotion motion):this(chat,motion,null){}
    public AvatarSession(UChatEngine chat,IAvatarMotion motion,AvatarSettings? settings):this(chat,motion,settings,null,false){}
    public AvatarSession(UChatEngine chat,IAvatarMotion motion,AvatarSettings? settings,IEnumerable<string>? expressions,bool supportsText)
    {
        this.chat=chat;this.motion=motion;
        var policy=(settings?.Performance??new PerformanceSettings()).Resolve(settings?.SpeechMotion??new SpeechMotionSettings());
        coordinator=new AvatarMotionCoordinator(motion,new SpeechMotionSettings{Frequency=policy.Motion},null,true);
        IPerformanceAnalyzer? analyzer=settings?.Llm.Enabled==true?new PerformanceAnalyzer(settings.Llm):null;
        performance=new PerformanceCoordinator(coordinator,analyzer,policy,expressions,supportsText);
        Register("generate_motion","Generate and play a new body motion. Returns queued, not completion.","""{"type":"object","properties":{"prompt":{"type":"string"},"duration":{"type":"number","minimum":1,"maximum":9},"repeat":{"type":"boolean"}},"required":["prompt"],"additionalProperties":false}""",(a,ct)=>{
            string prompt=Get(a,"prompt");if(prompt.Length==0||prompt.Length>2000)throw new ArgumentException("Invalid motion prompt");float duration=a.TryGetProperty("duration",out var d)?d.GetSingle():4; if(!(duration>=1&&duration<=9))throw new ArgumentException("Invalid duration");bool repeat=a.TryGetProperty("repeat",out var r)&&r.GetBoolean();
            coordinator.Explicit(prompt,duration,repeat);return Task.FromResult<object>(new{ok=true,status="queued"});});
        Register("stop_motion","Stop motion and autonomous behavior.","""{"type":"object","properties":{},"additionalProperties":false}""",(a,ct)=>{coordinator.StopAll();return Task.FromResult<object>(new{ok=true,status="stopped"});});
        Register("get_current_pose","Recognize the avatar's current pose.","""{"type":"object","properties":{},"additionalProperties":false}""",async(a,ct)=>new{ok=true,pose=await motion.RecognizePoseAsync(ct)});
        Register("get_motion_status","Get the current motion state.","""{"type":"object","properties":{},"additionalProperties":false}""",(a,ct)=>Task.FromResult<object>(new{ok=true,status=MotionStatus}));
        Register("set_motion_behavior","Enable autonomous motion, pose recovery, or turn them off.","""{"type":"object","properties":{"mode":{"type":"string","enum":["off","recovery","autonomous"]},"policy":{"type":"string"}},"required":["mode"],"additionalProperties":false}""",(a,ct)=>{string mode=Get(a,"mode"),policy=Get(a,"policy");if(mode!="off"&&mode!="recovery"&&mode!="autonomous"||policy.Length>2000)throw new ArgumentException("Invalid behavior");coordinator.SetBehavior(mode,policy);return Task.FromResult<object>(new{ok=true,status="requested",mode});});
    }
    static string Get(JsonElement j,string name)=>j.TryGetProperty(name,out var x)&&x.ValueKind==JsonValueKind.String?x.GetString()??"":"";
    void Register(string name,string description,string schema,Func<JsonElement,CancellationToken,Task<object>> handler)
    {using var doc=JsonDocument.Parse(schema);chat.Register(new UChatTool(name,description,doc.RootElement.Clone(),(a,ct)=>Dispatch(()=>handler(a,ct),ct)));}
    Task<object> Dispatch(Func<Task<object>> call,CancellationToken ct)
    {
        var result=new TaskCompletionSource<object>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock(gate){if(disposed||ct.IsCancellationRequested){result.TrySetCanceled();return result.Task;}if(queue.Count>=16)throw new IOException("Avatar command queue full");queue.Enqueue((call,ct,result));}
        return AwaitDispatch(result,ct);
    }
    static async Task<object> AwaitDispatch(TaskCompletionSource<object> result,CancellationToken ct)
    {using var registration=ct.Register(()=>result.TrySetCanceled());return await result.Task.ConfigureAwait(false);}
    public Task ConnectAsync()=>chat.ConnectAsync("For explicit body movement requests call generate_motion. Do not call motion tools merely for conversational gestures; these are handled separately. For ongoing free activity use set_motion_behavior. For stopping use stop_motion. A queued or requested result is not proof of execution. Never retry uncertain actions automatically. For pose questions use get_current_pose. Reply naturally and briefly.");
    public void Tick()
    {
        if(disposed)return;
        if(!chat.Connected){performance.Disconnect();coordinator.InvalidateConversation();performance.Tick();return;}
        var snapshot=chat.ResponseSnapshot;coordinator.Observe(snapshot);performance.Observe(snapshot);
        for(int i=0;i<8;i++){(Func<Task<object>> Call,CancellationToken Token,TaskCompletionSource<object> Result) entry;lock(gate){if(queue.Count==0)break;entry=queue.Dequeue();}if(entry.Token.IsCancellationRequested){entry.Result.TrySetCanceled();continue;}try{_=Complete(entry.Call(),entry.Result);}catch(Exception e){entry.Result.TrySetException(e);}}
        performance.Tick();coordinator.Tick();
    }
    static async Task Complete(Task<object> task,TaskCompletionSource<object> result){try{result.TrySetResult(await task.ConfigureAwait(false));}catch(OperationCanceledException){result.TrySetCanceled();}catch(Exception e){result.TrySetException(e);}}
    public void Dispose(){lock(gate){if(disposed)return;disposed=true;while(queue.Count>0)queue.Dequeue().Result.TrySetCanceled();}life.Cancel();performance.Dispose();coordinator.Dispose();life.Dispose();}
}
