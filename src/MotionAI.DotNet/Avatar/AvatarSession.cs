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
    CancellationTokenSource? jobToken;
    Task? job;
    bool disposed;
    string lastError="";
    public string MotionStatus=>job!=null&&!job.IsCompleted?"generating":lastError.Length>0?lastError:motion.Status;
    public AvatarSession(UChatEngine chat,IAvatarMotion motion)
    {
        this.chat=chat;this.motion=motion;
        Register("generate_motion","Generate and play a new body motion. Returns queued, not completion.","""{"type":"object","properties":{"prompt":{"type":"string"},"duration":{"type":"number","minimum":1,"maximum":9},"repeat":{"type":"boolean"}},"required":["prompt"],"additionalProperties":false}""",(a,ct)=>{
            string prompt=Get(a,"prompt");if(prompt.Length==0||prompt.Length>2000)throw new ArgumentException("Invalid motion prompt");float duration=a.TryGetProperty("duration",out var d)?d.GetSingle():4; if(!(duration>=1&&duration<=9))throw new ArgumentException("Invalid duration");bool repeat=a.TryGetProperty("repeat",out var r)&&r.GetBoolean();
            CancelMotion();lastError="";jobToken=CancellationTokenSource.CreateLinkedTokenSource(life.Token);job=motion.GenerateAsync(prompt,duration,repeat,jobToken.Token);return Task.FromResult<object>(new{ok=true,status="queued"});});
        Register("stop_motion","Stop motion and autonomous behavior.","""{"type":"object","properties":{},"additionalProperties":false}""",(a,ct)=>{CancelMotion();motion.Stop();lastError="";return Task.FromResult<object>(new{ok=true,status="stopped"});});
        Register("get_current_pose","Recognize the avatar's current pose.","""{"type":"object","properties":{},"additionalProperties":false}""",async(a,ct)=>new{ok=true,pose=await motion.RecognizePoseAsync(ct)});
        Register("get_motion_status","Get the current motion state.","""{"type":"object","properties":{},"additionalProperties":false}""",(a,ct)=>Task.FromResult<object>(new{ok=true,status=MotionStatus}));
        Register("set_motion_behavior","Enable autonomous motion, pose recovery, or turn them off.","""{"type":"object","properties":{"mode":{"type":"string","enum":["off","recovery","autonomous"]},"policy":{"type":"string"}},"required":["mode"],"additionalProperties":false}""",(a,ct)=>{string mode=Get(a,"mode"),policy=Get(a,"policy");if(mode!="off"&&mode!="recovery"&&mode!="autonomous"||policy.Length>2000)throw new ArgumentException("Invalid behavior");CancelMotion();motion.SetBehavior(mode,policy);lastError="";return Task.FromResult<object>(new{ok=true,status="requested",mode});});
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
    public Task ConnectAsync()=>chat.ConnectAsync("For explicit body movement requests call generate_motion. For ongoing free activity use set_motion_behavior. For stopping use stop_motion. A queued or requested result is not proof of execution. Never retry uncertain actions automatically. For pose questions use get_current_pose. Reply naturally and briefly.");
    public void Tick()
    {
        if(disposed)return;
        if(job?.IsCompleted==true){try{job.GetAwaiter().GetResult();}catch(OperationCanceledException){}catch(Exception e){lastError="motion failed: "+e.GetType().Name;}job=null;jobToken?.Dispose();jobToken=null;}
        for(int i=0;i<8;i++){(Func<Task<object>> Call,CancellationToken Token,TaskCompletionSource<object> Result) entry;lock(gate){if(queue.Count==0)break;entry=queue.Dequeue();}if(entry.Token.IsCancellationRequested){entry.Result.TrySetCanceled();continue;}try{_=Complete(entry.Call(),entry.Result);}catch(Exception e){entry.Result.TrySetException(e);}}
    }
    static async Task Complete(Task<object> task,TaskCompletionSource<object> result){try{result.TrySetResult(await task.ConfigureAwait(false));}catch(OperationCanceledException){result.TrySetCanceled();}catch(Exception e){result.TrySetException(e);}}
    void CancelMotion(){var old=job;var c=jobToken;job=null;jobToken=null;c?.Cancel();if(old!=null){_=old.ContinueWith(t=>{_=t.Exception;c?.Dispose();},TaskScheduler.Default);}else c?.Dispose();}
    public void Dispose(){lock(gate){if(disposed)return;disposed=true;while(queue.Count>0)queue.Dequeue().Result.TrySetCanceled();}life.Cancel();CancelMotion();life.Dispose();}
}
