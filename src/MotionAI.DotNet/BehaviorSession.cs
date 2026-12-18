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
    void Reject(string id,long rev,string reason){Rejected++;LastRejection=reason;LastRejectedAckAge=Socket.AckAge;LastRejectedPoseAge=Socket.AckSampleAge;Socket.Ack(id,rev,"rejected");}
    public void RejectActive(string reason){if(Active!=null){Reject(Active.Id,Active.Revision,reason);Active=null;}}

    public void SetMode(string mode,string policy)
    {
        if(mode is not ("off" or "recovery" or "autonomous"))throw new ArgumentException("Invalid behavior mode");
        if(mode!="off"&&!Socket.SupportsBehavior)throw new InvalidOperationException("Engine does not advertise behavior-v1");
        Interrupt();Mode=mode;Policy=policy;Status=mode;NextPrompt="";LastError="";
    }
    public void Interrupt()
    {
        if(Active!=null){Socket.Ack(Active.Id,Active.Revision,"stopped");Active=null;}
        if(pending!=null){Reject(pendingId,pendingRevision,"mode_changed");Observe(pending);pending=null;}
        Revision++;Mode="off";BehaviorStatus=null;stageAt=-1;
    }
    static void Observe(Task task)=>_=task.ContinueWith(t=>{_=t.Exception;},TaskScheduler.Default);
    public object? State(bool busy)=>Socket.SupportsBehavior?new {type="behavior_state",mode=Mode,policy=Policy,revision=Revision,busy=busy||Active!=null||pending!=null,playing_id=Socket.SupportsPrefetch?Active?.Id:null}:null;
    public BehaviorClip? Poll(bool busy,bool completed)
    {
        if(Active!=null&&completed){Socket.Ack(Active.Id,Active.Revision,"finished");Active=null;Finished++;}
        foreach(var j in Socket.Drain())
        {
            string type=EngineSocket.Text(j,"type");Message?.Invoke(j);
            if(type=="caption"){Caption=EngineSocket.Text(j,"text");captionAt=Socket.Now;RecognitionStatus="Caption received";}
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
            if(Active?.Id==id||pending!=null&&pendingId==id)continue;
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
        try{Active=pending.GetAwaiter().GetResult();Accepted++;if(deferred)Recovered++;return Active;}
        catch(Exception e){Status=e.Message;Reject(pendingId,pendingRevision,"invalid_motion: "+e.Message);return null;}
        finally{pending=null;}
    }
    public void Dispose(){if(pending!=null)Observe(pending);Socket.Dispose();}
}
