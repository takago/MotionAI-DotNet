using System.Text.Json;

namespace MotionAI.DotNet;

public sealed record BehaviorClip(string Id,long Revision,string Prompt,MotionClip Clip,byte[] Bytes);
/// <summary>Frame-thread coordinator. Only transport and VRMA decode run on workers.</summary>
public sealed class BehaviorSession : IDisposable
{
    public EngineSocket Socket {get;}
    public string Mode {get;private set;}="off";
    public string Policy {get;private set;}="";
    public long Revision {get;private set;}
    public string Caption {get;private set;}="";
    public double CaptionAge=>captionAt<0?double.PositiveInfinity:Socket.Now-captionAt;
    double captionAt=-1;
    public string RecognitionStatus {get;private set;}="Waiting for caption";
    public string Status {get;private set;}="";
    public string NextPrompt {get;private set;}="";
    public BehaviorClip? Active {get;private set;}
    Task<BehaviorClip>? pending;
    bool started;
    public bool ActiveStarted=>Active!=null&&started;
    public string Phase=>ActiveStarted?"playing":Active!=null||pending!=null?"loading":"idle";
    object? lastTerminal;
    long stateSequence;
    (long Revision,string Mode,string Policy,bool Busy,string? Loading,string? Playing,string Reason,object? Terminal)? previousState;
    readonly HashSet<(string Id,long Revision)> retired=new();
    readonly Queue<(string Id,long Revision)> retiredOrder=new();
    void Retire(string id,long rev)
    {
        if(!retired.Add((id,rev)))return;
        retiredOrder.Enqueue((id,rev));
        if(retiredOrder.Count>256)retired.Remove(retiredOrder.Dequeue());
    }
    string pendingId="";long pendingRevision;double pendingAt;
    readonly double ackWait;

    bool deferred;
    public int Accepted {get;private set;}
    public int Finished {get;private set;}
    public int Rejected {get;private set;}
    public int Deferred {get;private set;}
    public int Recovered {get;private set;}
    public bool WaitingForAck=>pending!=null&&!Socket.Fresh;
    public double PendingAge=>pending==null?0:Socket.Now-pendingAt;
    public string LastRejection {get;private set;}="";
    public string LastError {get;private set;}="";
    public double LastRejectedAckAge {get;private set;}=double.PositiveInfinity;
    public double LastRejectedPoseAge {get;private set;}=double.PositiveInfinity;
    public JsonElement? BehaviorStatus {get;private set;}
    double stageAt=-1;
    public double StageAge=>stageAt<0?0:Socket.Now-stageAt;
    public event Action<JsonElement>? Message;
    public BehaviorSession(EngineSocket socket,double ackWait=.75){Socket=socket;this.ackWait=Math.Clamp(ackWait,0,1);}
    void RecordRejection(string reason){Rejected++;LastRejection=reason;LastRejectedAckAge=Socket.AckAge;LastRejectedPoseAge=Socket.AckSampleAge;}
    void Reject(string id,long rev,string reason){RecordRejection(reason);Retire(id,rev);Socket.Ack(id,rev,"rejected");}
    void Terminal(BehaviorClip clip,string status)
    {
        long seq=Socket.LastCapturedSequence;double time=Socket.Now;
        lastTerminal=new {id=clip.Id,revision=clip.Revision,status,session_id=Socket.SessionId,pose_seq=seq,pose_time=time};
        Retire(clip.Id,clip.Revision);Active=null;started=false;
        Socket.Ack(clip.Id,clip.Revision,status,seq,time);
    }
    // A returned clip is only reserved. The host confirms after starting its actual player.
    public bool ConfirmStarted(BehaviorClip clip)
    {
        if(!ReferenceEquals(Active,clip)||clip.Revision!=Revision||Socket.Completion.IsCompleted)return false;
        if(started)return true;
        started=true;Socket.Ack(clip.Id,clip.Revision,"started");return true;
    }
    public bool ConfirmFinished(BehaviorClip clip)
    {
        if(!ReferenceEquals(Active,clip)||clip.Revision!=Revision||(!started&&Socket.SupportsBehaviorV2))return false;
        Terminal(clip,"finished");Finished++;return true;
    }
    public bool StopActive(BehaviorClip clip)
    {
        if(!ReferenceEquals(Active,clip))return false;
        Terminal(clip,"stopped");return true;
    }
    public void RejectActive(string reason){if(Active!=null){RecordRejection(reason);Terminal(Active,"rejected");}}

    public void SetMode(string mode,string policy)
    {
        if(mode is not ("off" or "recovery" or "autonomous"))throw new ArgumentException("Invalid behavior mode");
        if(mode!="off"&&!Socket.SupportsBehavior)throw new InvalidOperationException("Engine does not advertise behavior support");
        Interrupt();Mode=mode;Policy=policy;Status=mode;NextPrompt="";LastError="";
    }
    public void Interrupt()
    {
        if(Active!=null)Terminal(Active,"stopped");
        if(pending!=null){Reject(pendingId,pendingRevision,"mode_changed");Observe(pending);pending=null;}
        Revision++;Mode="off";BehaviorStatus=null;stageAt=-1;
        if(Socket.SupportsBehaviorV2){Caption="";captionAt=-1;RecognitionStatus="Waiting for caption";}
    }
    static void Observe(Task task)=>_=task.ContinueWith(t=>{_=t.Exception;},TaskScheduler.Default);
    public object? State(bool busy)
    {
        if(!Socket.SupportsBehavior)return null;
        bool occupied=busy||Active!=null||pending!=null;
        if(!Socket.SupportsBehaviorV2)return new {type="behavior_state",mode=Mode,policy=Policy,revision=Revision,busy=occupied,playing_id=Socket.SupportsPrefetch?Active?.Id:null};
        string? loading=Phase=="loading"?(Active?.Id??pendingId):null;
        string? playing=ActiveStarted?Active?.Id:null;
        string reason=loading!=null?"engine_loading":playing!=null?"engine_playback":busy?"other_motion":"";
        var key=(Revision,Mode,Policy,occupied,loading,playing,reason,lastTerminal);
        if(previousState==null||!previousState.Value.Equals(key)){stateSequence++;previousState=key;}
        return new {type="behavior_state",mode=Mode,policy=Policy,revision=Revision,busy=occupied,
            state_seq=stateSequence,client_phase=Phase,loading_id=loading,playing_id=playing,busy_reason=reason,last_terminal=lastTerminal};
    }
    public BehaviorClip? Poll(bool busy,bool completed)
    {
        if(Active!=null&&completed)
        {
            // Preserve the old Poll completion API for v1; v2 requires explicit start.
            if(!ConfirmFinished(Active))RejectActive("completion_without_start");
        }
        foreach(var j in Socket.Drain())
        {
            string type=EngineSocket.Text(j,"type");Message?.Invoke(j);
            if(type=="caption")
            {
                if(!Socket.SupportsBehaviorV2||!j.TryGetProperty("revision",out var captionRevision)||captionRevision.TryGetInt64(out long cr)&&cr==Revision)
                {Caption=EngineSocket.Text(j,"text");captionAt=Socket.Now;RecognitionStatus="Caption received";}
            }
            if(type=="recognition_error"){RecognitionStatus=EngineSocket.Text(j,"detail");LastError="recognition: "+RecognitionStatus;}
            if(type is "behavior_status" or "behavior_error")
            {
                if(j.TryGetProperty("revision",out var r)&&r.GetInt64()!=Revision)continue;
                Status=EngineSocket.Text(j,"stage")+" "+EngineSocket.Text(j,"detail");NextPrompt=EngineSocket.Text(j,"next_prompt");
                if(type=="behavior_status"){if(BehaviorStatus==null||EngineSocket.Text(BehaviorStatus.Value,"stage")!=EngineSocket.Text(j,"stage")||EngineSocket.Text(BehaviorStatus.Value,"detail")!=EngineSocket.Text(j,"detail"))stageAt=Socket.Now;BehaviorStatus=j;}
                else LastError=Status;
            }
            if(type!="behavior_motion")continue;
            string id=EngineSocket.Text(j,"id");long rev=j.GetProperty("revision").GetInt64();if(id.Length==0)throw new IOException("Missing behavior motion id");
            if(retired.Contains((id,rev))||Active?.Id==id&&Active.Revision==rev||pending!=null&&pendingId==id&&pendingRevision==rev)continue;
            if(!Socket.Ready||Mode=="off"||rev!=Revision||busy||Active!=null||pending!=null){Reject(id,rev,"mode_revision_or_player_busy");continue;}
            string encoded=EngineSocket.Text(j,"vrma"),prompt=EngineSocket.Text(j,"prompt");pendingId=id;pendingRevision=rev;pendingAt=Socket.Now;deferred=false;
            pending=Task.Run(()=>{if(encoded.Length>11184812)throw new IOException("Behavior motion too large");var bytes=Convert.FromBase64String(encoded);if(bytes.Length>8*1024*1024)throw new IOException("Behavior motion too large");return new BehaviorClip(id,rev,prompt,MotionClip.Read(bytes,"behavior.vrma"),bytes);});
        }
        if(Socket.Completion.IsCompleted){Interrupt();Status=Socket.Status;return null;}
        if(pending==null)return null;
        double now=Socket.Now;
        int decision=PoseTiming.PendingDecision(Socket.Fresh,now,pendingAt,pendingAt+ackWait,deferred);
        if(now-pendingAt>2.5){Reject(pendingId,pendingRevision,"motion_decode_timeout");Observe(pending);pending=null;return null;}
        if(Mode=="off"||pendingRevision!=Revision||busy||decision==2)
        {Reject(pendingId,pendingRevision,decision==2?"pose_ack_stale":"mode_revision_or_player_busy");Observe(pending);pending=null;return null;}
        if(decision==0){if(!deferred){Deferred++;deferred=true;}return null;}
        if(!pending.IsCompleted)return null;
        try{Active=pending.GetAwaiter().GetResult();started=false;Accepted++;if(deferred)Recovered++;return Active;}
        catch(Exception e){Status=e.Message;Reject(pendingId,pendingRevision,"invalid_motion: "+e.Message);return null;}
        finally{pending=null;}
    }
    public void Dispose(){if(pending!=null)Observe(pending);Socket.Dispose();}
}
