using System.Diagnostics;

namespace MotionAI.DotNet;

/// <summary>Application-thread supervisor. Each attempt owns a new socket, clock, revision and queues.
/// The host must pause an interrupted behavior clip when PlaybackInterrupted is true.</summary>
public sealed class RecoveringSession : IDisposable
{
    readonly Func<EngineSocket> create;
    readonly Stopwatch clock=Stopwatch.StartNew();
    readonly bool recognize;
    readonly double interval, ackWait;
    public BehaviorSession? Behavior=>inner;
    public long Sequence=>sequence;
    public event Action<System.Text.Json.JsonElement>? Message;
    BehaviorSession? inner;
    double retryAt, nextPose;
    int failures;
    long sequence;
    bool disposed;
    string desiredMode="off", desiredPolicy="";
    public int ReconnectCount {get;private set;}
    public string ConnectionStatus {get;private set;}="Connecting";
    public string LastFailure {get;private set;}="";
    public bool PlaybackInterrupted {get;private set;}
    public EngineSocket? Socket=>inner?.Socket;
    public BehaviorClip? Active=>inner?.Active;
    public string Mode=>desiredMode;
    public string Caption=>inner?.Caption??"";
    public string Status=>inner?.Status??"";
    public string NextPrompt=>inner?.NextPrompt??"";
    public double CaptionAge=>inner?.CaptionAge??double.PositiveInfinity;
    public string RecognitionStatus=>!recognize?"Disabled":Socket?.Ready!=true?"Waiting for connection":
        inner!.CaptionAge>12&&Socket.ReadyAge>12?"No recent caption (inference may be busy): "+inner.RecognitionStatus:inner.RecognitionStatus;
    public RecoveringSession(Func<EngineSocket> create,bool recognize,double sampleHz=20,double ackWait=.75)
    {this.create=create??throw new ArgumentNullException(nameof(create));this.recognize=recognize;interval=1/Math.Clamp(sampleHz,5,60);this.ackWait=Math.Clamp(ackWait,0,1);Start();}
    void Start()
    {
        try{inner=new BehaviorSession(create(),ackWait);inner.Message+=j=>Message?.Invoke(j);sequence=0;nextPose=0;ConnectionStatus="Connecting";}
        catch(Exception e){Fail(e.Message);}
    }
    void Fail(string reason)
    {
        PlaybackInterrupted|=inner?.Active!=null;
        inner?.Dispose();inner=null;LastFailure=reason;
        failures=Math.Min(failures+1,6);retryAt=clock.Elapsed.TotalSeconds+Math.Min(15,Math.Pow(2,failures-1));
        ConnectionStatus="Reconnecting: "+reason;
    }
    public void SetMode(string mode,string policy)
    {
        if(mode is not ("off" or "recovery" or "autonomous"))throw new ArgumentException("Invalid behavior mode");
        if(mode!="off"&&(!recognize||Socket?.SupportsBehavior!=true))throw new InvalidOperationException("Connect with behavior and recognition enabled first");
        inner?.SetMode(mode,policy);desiredMode=mode;desiredPolicy=policy;
    }
    public void Interrupt()
    {
        desiredMode="off";desiredPolicy="";
        try{inner?.Interrupt();}catch(Exception e){Fail(e.Message);}
    }
    /// <summary>Call once per application frame, before Publish. No network waits.</summary>
    public BehaviorClip? Poll(bool busy,bool completed)
    {
        if(disposed)return null;
        if(inner==null)
        {
            if(clock.Elapsed.TotalSeconds>=retryAt){ReconnectCount++;Start();}
            return null;
        }
        bool hadActive=inner.Active!=null;
        try
        {
            var socket=inner.Socket;
            if(socket.Completion.IsCompleted){Fail(socket.Completion.Exception?.GetBaseException().Message??"Socket closed");return null;}
            var clip=inner.Poll(busy,completed);
            if(socket.Completion.IsCompleted){PlaybackInterrupted|=hadActive&&!completed;Fail("Socket closed during poll");return null;}
            if(socket.Ready&&socket.ReadyAge>6&&socket.AckAge>6){Fail("No pose ACK for 6 seconds");return null;}
            ConnectionStatus=socket.Status;
            if(socket.Fresh)
            {
                failures=0;
                if(!busy&&desiredMode!="off"&&inner.Mode=="off")
                {
                    if(socket.SupportsBehavior)inner.SetMode(desiredMode,desiredPolicy);
                    else {desiredMode="off";LastFailure="Engine no longer advertises behavior support";}
                }
            }
            return clip;
        }
        catch(Exception e){PlaybackInterrupted|=hadActive&&!completed;Fail(e.Message);return null;}
    }
    public bool TakePlaybackInterrupted(){bool value=PlaybackInterrupted;PlaybackInterrupted=false;return value;}
    /// <summary>Captures the latest frame at up to 20 Hz; no old frames or ACKs are replayed across attempts.</summary>
    public void Publish(Func<long,double,object> capture,bool busy)
    {
        if(disposed||inner==null||!inner.Socket.Ready)return;
        var socket=inner.Socket;double t=socket.Now;if(t<nextPose)return;
        // Preserve phase where possible without sending a burst after a stall.
        nextPose=PoseTiming.NextSampleDeadline(nextPose,t,interval);
        try{long seq=++sequence;socket.Publish(capture(seq,t),seq,inner.State(busy));}
        catch(Exception e){Fail(e.Message);}
    }
    public bool ConfirmStarted(BehaviorClip clip)
    {try{return inner?.ConfirmStarted(clip)==true;}catch(Exception e){Fail(e.Message);return false;}}
    public bool ConfirmFinished(BehaviorClip clip)
    {try{return inner?.ConfirmFinished(clip)==true;}catch(Exception e){Fail(e.Message);return false;}}
    public bool StopActive(BehaviorClip clip)
    {try{return inner?.StopActive(clip)==true;}catch(Exception e){Fail(e.Message);return false;}}
    public void RejectActive(string reason){try{inner?.RejectActive(reason);}catch(Exception e){Fail(e.Message);}}
    public void Dispose(){if(disposed)return;disposed=true;desiredMode="off";inner?.Dispose();inner=null;ConnectionStatus="Disconnected";}
}
