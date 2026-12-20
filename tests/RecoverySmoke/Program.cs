using System.Net;
using System.Net.WebSockets;
using System.Numerics;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using MotionAI.DotNet;

// An in-process mock server; no AI server, API key or native XR runtime needed.
if(args.Length<1||args.Length>2||args.Length==2&&args[1]!="--v2-fallback")throw new ArgumentException("Pass a known-good wave.vrma path [--v2-fallback]");
bool v2Fallback=args.Length==2;
string encoded=Convert.ToBase64String(File.ReadAllBytes(args[0]));
int connections=0,drop=0,allowAck2=0,rearmed=0;
var builder=WebApplication.CreateBuilder();
builder.Logging.ClearProviders();builder.WebHost.UseUrls("http://127.0.0.1:0");
await using var app=builder.Build();app.UseWebSockets();
app.Map("/v1/motions/poses/realtime",async (HttpContext context)=>
{
    using var ws=await context.WebSockets.AcceptWebSocketAsync();
    int attempt=Interlocked.Increment(ref connections);string id="test-"+attempt;bool sentMotion=false;
    async Task Send(object body)=>await ws.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(body)),WebSocketMessageType.Text,true,context.RequestAborted);
    try
    {
        var buffer=new byte[32768];
        while(ws.State==WebSocketState.Open)
        {
            using var message=new MemoryStream();WebSocketReceiveResult part;
            do{part=await ws.ReceiveAsync(new ArraySegment<byte>(buffer),context.RequestAborted);if(part.MessageType==WebSocketMessageType.Close)return;message.Write(buffer,0,part.Count);}while(!part.EndOfMessage);
            using var doc=JsonDocument.Parse(message.ToArray());var j=doc.RootElement;string type=EngineSocket.Text(j,"type");
            if(attempt==1&&Volatile.Read(ref drop)==1){ws.Abort();return;}
            if(type=="start"){if(v2Fallback!= (j.TryGetProperty("behavior_version",out var requested)&&requested.GetInt32()==2))throw new Exception("Unexpected behavior opt-in");await Send(new {type="ready",version=1,session_id=id,features=v2Fallback?new[]{"behavior-v1","behavior-prefetch-v1"}:new[]{"behavior-v1","behavior-prefetch-v1","behavior-v2"}});}
            if(type=="pose")
            {
                long seq=j.GetProperty("seq").GetInt64();double time=j.GetProperty("time").GetDouble();
                if(attempt==1||Volatile.Read(ref allowAck2)==1)await Send(new {type="pose_ready",session_id=id,seq,time});
                else await Send(new {type="pose_ready",session_id=id,seq,time=time-.05}); // invalid echo must not re-arm behavior
            }
            if(type=="behavior_state"&&EngineSocket.Text(j,"mode")=="autonomous")
            {
                if(attempt>1)Interlocked.Exchange(ref rearmed,1);
                if(attempt==1&&!sentMotion){sentMotion=true;await Send(new{type="behavior_motion",id="old-clip",revision=j.GetProperty("revision").GetInt64(),prompt="wave",vrma=encoded});}
            }
        }
    }
    catch(Exception) when(context.RequestAborted.IsCancellationRequested||ws.State!=WebSocketState.Open){}
});
await app.StartAsync();string url=app.Urls.Single();
using var session=new RecoveringSession(()=>new EngineSocket(url,"",false,false,true,"mg-motionllm-m2t","en",v2Fallback),true);
var pose=new HumanoidPose();var points=PoseWire.Body.ToDictionary(x=>x,x=>new Vector3(0,.9f,0));
bool playing=false,interrupted=false;
void Tick(){var result=session.Poll(playing,false);if(session.TakePlaybackInterrupted()){playing=false;interrupted=true;}if(result!=null){playing=true;if(!session.ConfirmStarted(result))throw new Exception("FAIL: start confirmation");}session.Publish((seq,t)=>PoseWire.Frame(pose,points,seq,t),playing);}
async Task Until(Func<bool> condition,string label,int timeout=10000)
{
    var watch=System.Diagnostics.Stopwatch.StartNew();while(!condition()){if(watch.ElapsedMilliseconds>timeout)throw new Exception("FAIL: "+label+" / "+session.ConnectionStatus+" / "+session.Status);Tick();await Task.Delay(15);}Console.WriteLine("OK: "+label);
}
await Until(()=>session.Socket?.Fresh==true,"initial fresh ACK");
if(session.Socket!.SupportsBehaviorV2)throw new Exception("FAIL: v1 compatibility");
session.SetMode("autonomous","wave");await Until(()=>playing,"initial behavior clip accepted");
Interlocked.Exchange(ref drop,1);await Until(()=>interrupted,"interrupted playback on disconnect");
await Until(()=>session.Socket?.SessionId=="test-2","new session handshake");
for(int i=0;i<25;i++){Tick();await Task.Delay(15);}
if(session.Socket?.Fresh==true||Volatile.Read(ref rearmed)!=0||session.Active!=null)throw new Exception("FAIL: stale ACK or old clip survived reconnect");
Console.WriteLine("OK: old session invalidated; behavior waits for new ACK");
Interlocked.Exchange(ref allowAck2,1);await Until(()=>Volatile.Read(ref rearmed)==1,"autonomous resumes after fresh ACK");
await Until(()=>session.Socket?.SentHz>5,"successful pose send rate");
// A quiet inference path is not treated as a transport failure. ACKs continue.
await Until(()=>session.RecognitionStatus.StartsWith("No recent caption"),"caption warning without reconnect",15000);
if(session.Mode!="autonomous"||session.ReconnectCount!=1)throw new Exception("FAIL: desired mode lost or caption alone forced reconnect");
Interlocked.Exchange(ref allowAck2,0);
await Until(()=>session.ReconnectCount>=2,"ACK watchdog reconnect",12000);
session.Interrupt();if(session.Mode!="off")throw new Exception("FAIL: manual interrupt");
session.Dispose();await app.StopAsync();Console.WriteLine("Recovery smoke passed.");
