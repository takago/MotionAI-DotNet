using System.Net.WebSockets;
using System.Text.Json;
using System.Diagnostics;
using System.Collections.Concurrent;

namespace MotionAI.DotNet;

/// <summary>One sender and one receiver per WebSocket; stale pose snapshots are never queued.</summary>
public sealed class EngineSocket : IDisposable
{
    WebSocket socket=null!;
    readonly double ackTimeout;
    readonly bool behaviorV2Requested;
    readonly Func<Uri,string,bool,CancellationToken,Task<WebSocket>> connect;
    double capturedAt=-1; long sentCount;
    public long SentCount=>Interlocked.Read(ref sentCount);
    public long LastAcknowledgedSequence=>ackSeq;
    public double AckSampleAge=>ackSeq<0?double.PositiveInfinity:Now-ackSample;
    public double CaptureAge=>capturedAt<0?double.PositiveInfinity:Now-capturedAt;
    public double AckTransit=>ackSeq<0?double.PositiveInfinity:ackAt-ackSample;
    readonly CancellationTokenSource life=new();
    readonly ConcurrentQueue<(JsonElement Json,double At)> incoming=new();
    readonly ConcurrentQueue<byte[]> controls=new();
    // Session-scoped reliable controls. Only the transmitter sends WebSocket messages.
    readonly SortedDictionary<long,(byte[] Bytes,double SentAt)> reliable=new();
    long eventSequence;
    public int PendingBehaviorEvents {get {lock(gate)return reliable.Count;}}
    public long LastCapturedSequence {get {lock(gate)return frameSeq;}}
    readonly object gate=new();
    readonly Queue<double> sentTimes=new();
    int disposed;
    double readyAt=-1;
    public double ReadyAge=>readyAt<0?0:Now-readyAt;
    public double SentHz {get {lock(gate){PruneSent(Now);return sentTimes.Count/2.0;}}}
    void PruneSent(double now){while(sentTimes.Count>0&&now-sentTimes.Peek()>2)sentTimes.Dequeue();}
    byte[]? frame,state; double frameAt,stateAt,frameSample; long frameSeq;
    readonly Dictionary<long,double> transmitted=new();
    readonly Queue<(long Sequence,double Sample)> transmittedOrder=new();
    readonly Stopwatch clock=Stopwatch.StartNew();
    public double Now=>clock.Elapsed.TotalSeconds;
    public Task Completion {get;}
    public bool Ready {get;private set;}
    public string? SessionId {get;private set;}
    public bool SupportsBehavior {get;private set;}
    public bool SupportsBehaviorV2 {get;private set;}
    public bool SupportsPrefetch {get;private set;}
    public string Status {get;private set;}="Connecting";
    double ackAt=-100,ackSample=-100;long ackSeq=-1;
    public double AckAge=>ackSeq<0?double.PositiveInfinity:Now-ackAt;
    public bool Fresh=>Ready&&!Completion.IsCompleted&&PoseTiming.Fresh(Now,ackAt,ackSample,capturedAt,ackTimeout);
    public static Uri Address(string url,string path,bool allowHttp)
    {
        var u=new Uri(MotionApiClient.NormalizeBaseUrl(url)+path);
        if(u.Scheme=="http"&&!u.IsLoopback&&!allowHttp)throw new ArgumentException("Remote HTTP disabled");
        return new UriBuilder(u){Scheme=u.Scheme=="https"?"wss":"ws",Port=u.Port}.Uri;
    }
    public static ClientWebSocket Create(string key,bool skipTls)
    {
        var ws=new ClientWebSocket();if(!string.IsNullOrWhiteSpace(key))ws.Options.SetRequestHeader("Authorization","Bearer "+key.Trim());
        if(skipTls)ws.Options.RemoteCertificateValidationCallback=(_,_,_,_)=>true;
        return ws;
    }
    public static async Task<WebSocket> ConnectStandardAsync(Uri uri,string key,bool skipTls,CancellationToken ct)
    {
        var ws=Create(key,skipTls);
        try{await ws.ConnectAsync(uri,ct).ConfigureAwait(false);return ws;}
        catch{ws.Dispose();throw;}
    }
    // Preserve the v0.3 constructor for external hosts which still use the v1 lifecycle API.
    public EngineSocket(string url,string key,bool allowHttp,bool skipTls,bool recognize,string model,string output,double window=4,double hop=2,double ackTimeout=1.25,Func<Uri,string,bool,CancellationToken,Task<WebSocket>>? connect=null)
        :this(url,key,allowHttp,skipTls,recognize,model,output,false,window,hop,ackTimeout,connect){}
    public EngineSocket(string url,string key,bool allowHttp,bool skipTls,bool recognize,string model,string output,bool behaviorV2,double window=4,double hop=2,double ackTimeout=1.25,Func<Uri,string,bool,CancellationToken,Task<WebSocket>>? connect=null)
    {
        behaviorV2Requested=behaviorV2;
        this.ackTimeout=Math.Clamp(ackTimeout,.5,3);this.connect=connect??ConnectStandardAsync;
        var address=Address(url,"/v1/motions/poses/realtime",allowHttp);
        Completion=Task.Run(()=>Run(address,key,skipTls,behaviorV2Requested?(object)new {type="start",version=1,behavior_version=2,recognize,window,hop,model,output_language=output}:new {type="start",version=1,recognize,window,hop,model,output_language=output}));
    }
    static byte[] Encode(object value){var bytes=value is JsonElement element?System.Text.Encoding.UTF8.GetBytes(element.GetRawText()):JsonSerializer.SerializeToUtf8Bytes(value);if(bytes.Length>32768)throw new IOException("Pose message too large");return bytes;}
    public void Publish(object pose,long sequence,object? behavior)
    {
        var bytes=Encode(pose);var next=behavior==null?null:Encode(behavior);
        // The supervisor supplies the timestamp used to capture the pose.
        double sample;
        if(pose is PoseFrame typed){if(typed.seq!=sequence)throw new ArgumentException("Pose sequence mismatch");sample=typed.time;}
        else{using var doc=JsonDocument.Parse(bytes);if(doc.RootElement.GetProperty("seq").GetInt64()!=sequence)throw new ArgumentException("Pose sequence mismatch");sample=doc.RootElement.GetProperty("time").GetDouble();}
        if(double.IsNaN(sample)||double.IsInfinity(sample)||sample<0||sample>Now)throw new ArgumentException("Invalid pose sample time");
        lock(gate){frame=bytes;frameAt=Now;capturedAt=frameAt;frameSeq=sequence;frameSample=sample;state=next;stateAt=Now;}
    }
    public void Ack(string id,long revision,string status)=>Ack(id,revision,status,LastCapturedSequence,Now);
    public void Ack(string id,long revision,string status,long poseSeq,double poseTime)
    {
        if(Completion.IsCompleted)return;
        if(!SupportsBehaviorV2)
        {
            if(status=="started")return;
            if(controls.Count>=64)throw new IOException("Control queue full");
            controls.Enqueue(Encode(new {type="behavior_ack",id,revision,status}));return;
        }
        lock(gate)
        {
            if(reliable.Count>=64)throw new IOException("Behavior event receipt queue full");
            long seq=++eventSequence;
            reliable.Add(seq,(Encode(new {type="behavior_ack",id,revision,status,event_seq=seq,pose_seq=poseSeq,pose_time=poseTime}),-100));
        }
    }
    async Task TransmitReliable(CancellationToken ct)
    {
        List<byte[]> due=new();
        lock(gate)
        {
            if(reliable.Count==0)return;
            double now=Now;
            foreach(var seq in reliable.Keys.ToArray())
            {
                var item=reliable[seq];if(now-item.SentAt<.4)continue;
                reliable[seq]=(item.Bytes,now);due.Add(item.Bytes);
            }
        }
        foreach(var bytes in due)await Send(bytes,ct);
    }
    async Task Send(byte[] bytes,CancellationToken ct)=>await socket.SendAsync(new ArraySegment<byte>(bytes),WebSocketMessageType.Text,true,ct);
    async Task Run(Uri uri,string key,bool skipTls,object hello)
    {
        try
        {
            using(var timeout=CancellationTokenSource.CreateLinkedTokenSource(life.Token)){timeout.CancelAfter(TimeSpan.FromSeconds(15));socket=await connect(uri,(key??"").Trim(),skipTls,timeout.Token).ConfigureAwait(false);await Send(Encode(hello),timeout.Token);}
            var rx=Receive(life.Token);var tx=Transmit(life.Token);
            try{await await Task.WhenAny(rx,tx);}finally{life.Cancel();socket.Abort();try{await Task.WhenAll(rx,tx);}catch{}}
        }
        catch(OperationCanceledException)when(life.IsCancellationRequested){}
        finally{socket?.Dispose();}
    }
    async Task Transmit(CancellationToken ct)
    {
        double lastState=-100;byte[]? previous=null;
        while(!ct.IsCancellationRequested)
        {
            while(controls.TryDequeue(out var c))await Send(c,ct);
            byte[]? f,s;double fa,sa,sample;long seq;lock(gate){f=frame;fa=frameAt;seq=frameSeq;sample=frameSample;frame=null;s=state;sa=stateAt;}
            if(f!=null&&Now-fa<.5){lock(gate){while(transmittedOrder.Count>0&&(Now-transmittedOrder.Peek().Sample>10||transmittedOrder.Count>=1024))transmitted.Remove(transmittedOrder.Dequeue().Sequence);transmitted[seq]=sample;transmittedOrder.Enqueue((seq,sample));}await Send(f,ct);Interlocked.Increment(ref sentCount);lock(gate){var at=Now;sentTimes.Enqueue(at);PruneSent(at);}}
            await TransmitReliable(ct);
            if(s!=null&&Now-sa<.75&&(Now-lastState>=.4||previous==null||!previous.AsSpan().SequenceEqual(s))){await Send(s,ct);lastState=Now;previous=s;}
            await Task.Delay(10,ct);
        }
    }
    async Task Receive(CancellationToken ct)
    {
        var buffer=new byte[16384];while(true)
        {
            using var data=new MemoryStream();WebSocketReceiveResult r;
            do{r=await socket.ReceiveAsync(new ArraySegment<byte>(buffer),ct);if(r.MessageType!=WebSocketMessageType.Text)throw new IOException("Engine pose socket closed or invalid frame");if(data.Length+r.Count>12*1024*1024)throw new IOException("Pose event too large");data.Write(buffer,0,r.Count);}while(!r.EndOfMessage);
            using var doc=JsonDocument.Parse(data.ToArray());if(incoming.Count>=64)throw new IOException("Pose receive queue full");incoming.Enqueue((doc.RootElement.Clone(),Now));
        }
    }
    public static string Text(JsonElement j,string name)=>j.TryGetProperty(name,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??"":"";
    public IEnumerable<JsonElement> Drain()
    {
        if(!Ready&&!Completion.IsCompleted&&Now>20)throw new TimeoutException("Pose ready handshake timed out");
        if(Completion.IsCompleted){Ready=false;Status=Completion.Exception?.GetBaseException().Message??"Disconnected";}
        while(incoming.TryDequeue(out var item))
        {
            var j=item.Json;
            switch(Text(j,"type"))
            {
                case "ready":
                    if(j.GetProperty("version").GetInt32()!=1)throw new IOException("Unsupported pose protocol");
                    readyAt=Now;SessionId=Text(j,"session_id");if(SessionId.Length==0)throw new IOException("Missing session ID");Ready=!Completion.IsCompleted;Status="Connected";
                    if(j.TryGetProperty("features",out var a)){var features=a.EnumerateArray().Select(x=>x.GetString()).ToArray();SupportsBehaviorV2=behaviorV2Requested&&features.Contains("behavior-v2");SupportsBehavior=SupportsBehaviorV2||features.Contains("behavior-v1");SupportsPrefetch=features.Contains("behavior-prefetch-v1");}break;
                case "behavior_ack_received":
                    if(SupportsBehaviorV2&&j.TryGetProperty("event_seq",out var receipt)&&receipt.TryGetInt64(out long eventSeq)){lock(gate)reliable.Remove(eventSeq);}break;
                case "pose_ready":
                    if(Ready&&Text(j,"session_id")==SessionId){long seq=j.GetProperty("seq").GetInt64();double t=j.GetProperty("time").GetDouble();double sentAt;bool known;lock(gate)known=transmitted.TryGetValue(seq,out sentAt);if(known&&seq>ackSeq&&t>=0&&t<=item.At&&Math.Abs(t-sentAt)<.001){ackAt=item.At;ackSample=sentAt;ackSeq=seq;}}break;
                case "error":throw new IOException("Engine pose protocol error: "+Text(j,"detail"));
            }
            yield return j;
        }
    }
    public void Dispose(){if(Interlocked.Exchange(ref disposed,1)!=0)return;life.Cancel();_=Completion.ContinueWith(t=>{_=t.Exception;life.Dispose();},TaskScheduler.Default);}
}
