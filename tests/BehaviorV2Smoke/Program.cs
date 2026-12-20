using System.Net.WebSockets;
using System.Numerics;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using MotionAI.DotNet;

if(args.Length!=1)throw new ArgumentException("Pass a known-good wave.vrma path");
var bytes=File.ReadAllBytes(args[0]);string encoded=Convert.ToBase64String(bytes);
int startCount=0,finishCount=0,snapshotCount=0,playingCount=0;
string? serverError=null;
var builder=WebApplication.CreateBuilder();builder.Logging.ClearProviders();builder.WebHost.UseUrls("http://127.0.0.1:0");
await using var app=builder.Build();app.UseWebSockets();
app.Map("/v1/motions/poses/realtime",async (HttpContext context)=>
{
    using var ws=await context.WebSockets.AcceptWebSocketAsync();
    async Task Send(object body,bool fragmented=false)
    {
        var payload=JsonSerializer.SerializeToUtf8Bytes(body);
        if(fragmented)
        {
            await ws.SendAsync(new ArraySegment<byte>(payload,0,1),WebSocketMessageType.Text,false,context.RequestAborted);
            await ws.SendAsync(new ArraySegment<byte>(payload,1,payload.Length-1),WebSocketMessageType.Text,true,context.RequestAborted);
        }
        else await ws.SendAsync(new ArraySegment<byte>(payload),WebSocketMessageType.Text,true,context.RequestAborted);
    }
    bool sent=false;long previous=-1,rev=0;string prior="";long startedEvent=-1,finishedEvent=-1;
    async Task Motion()=>await Send(new {type="behavior_motion",id="clip-1",revision=rev,prompt="wave",vrma=encoded},fragmented:true);
    try
    {
        var buffer=new byte[32768];
        while(ws.State==WebSocketState.Open)
        {
            using var msg=new MemoryStream();WebSocketReceiveResult part;
            do{part=await ws.ReceiveAsync(new ArraySegment<byte>(buffer),context.RequestAborted);if(part.MessageType==WebSocketMessageType.Close)return;msg.Write(buffer,0,part.Count);}while(!part.EndOfMessage);
            using var doc=JsonDocument.Parse(msg.ToArray());var j=doc.RootElement;string type=EngineSocket.Text(j,"type");
            if(type=="start")
            {
                if(j.GetProperty("behavior_version").GetInt32()!=2)throw new Exception("No v2 opt-in");
                await Send(new {type="ready",version=1,session_id="v2-test",features=new[]{"behavior-v2"}},fragmented:true);
            }
            if(type=="pose")await Send(new {type="pose_ready",session_id="v2-test",seq=j.GetProperty("seq").GetInt64(),time=j.GetProperty("time").GetDouble()});
            if(type=="behavior_state")
            {
                long seq=j.GetProperty("state_seq").GetInt64();string raw=j.GetRawText();
                if(seq<previous||seq==previous&&raw!=prior)throw new Exception("Invalid state sequence/heartbeat");previous=seq;prior=raw;
                if(EngineSocket.Text(j,"client_phase")=="playing")
                {if(EngineSocket.Text(j,"playing_id")!="clip-1")throw new Exception("Wrong playing ID");Interlocked.Increment(ref playingCount);}
                if(j.TryGetProperty("last_terminal",out var terminal)&&terminal.ValueKind==JsonValueKind.Object)
                {if(EngineSocket.Text(terminal,"session_id")!="v2-test"||EngineSocket.Text(terminal,"id")!="clip-1")throw new Exception("Invalid terminal snapshot");if(EngineSocket.Text(terminal,"status")=="finished")Interlocked.Increment(ref snapshotCount);}
                if(!sent&&EngineSocket.Text(j,"mode")=="autonomous"&&!j.GetProperty("busy").GetBoolean()){sent=true;rev=j.GetProperty("revision").GetInt64();await Motion();}
            }
            if(type=="behavior_ack")
            {
                long seq=j.GetProperty("event_seq").GetInt64();string status=EngineSocket.Text(j,"status");
                if(EngineSocket.Text(j,"id")!="clip-1"||j.GetProperty("revision").GetInt64()!=rev||j.GetProperty("pose_seq").GetInt64()<0||j.GetProperty("pose_time").GetDouble()<0)throw new Exception("Bad event identity/boundary");
                if(status=="started")
                {if(startedEvent<0)startedEvent=seq;else if(startedEvent!=seq)throw new Exception("Start retry changed ID");if(Interlocked.Increment(ref startCount)<2)continue;}
                else if(status=="finished")
                {if(finishedEvent<0)finishedEvent=seq;else if(finishedEvent!=seq)throw new Exception("Finish retry changed ID");if(seq<=startedEvent)throw new Exception("Event order");if(Interlocked.Increment(ref finishCount)==1){await Motion();continue;}}
                else throw new Exception("Unexpected ACK: "+status);
                await Send(new {type="behavior_ack_received",event_seq=seq});
            }
        }
    }
    catch(Exception e)when(!context.RequestAborted.IsCancellationRequested&&ws.State==WebSocketState.Open){Volatile.Write(ref serverError,e.Message);ws.Abort();}
    catch(Exception)when(context.RequestAborted.IsCancellationRequested||ws.State!=WebSocketState.Open){}
});
await app.StartAsync();string url=app.Urls.Single();
using var session=new RecoveringSession(()=>new EngineSocket(url,"",false,false,true,"mg-motionllm-m2t","en"),true);
var pose=new HumanoidPose();var points=PoseWire.Body.ToDictionary(x=>x,x=>new Vector3(0,.9f,0));
BehaviorClip? active=null;bool playing=false;int offers=0;
void Assert(bool ok,string label){if(!ok)throw new Exception("FAIL: "+label);}
void Tick()
{
    var result=session.Poll(playing);
    if(result!=null)
    {
        offers++;active=result;
        var state=JsonSerializer.SerializeToElement(session.Behavior!.State(false));
        Assert(EngineSocket.Text(state,"client_phase")=="loading"&&EngineSocket.Text(state,"loading_id")==result.Id&&state.GetProperty("playing_id").ValueKind==JsonValueKind.Null,"reservation is not playback");
        Assert(!session.ConfirmFinished(result),"cannot finish before start");
        playing=true;Assert(session.ConfirmStarted(result),"confirm start");Assert(session.ConfirmStarted(result),"idempotent start");
    }
    session.Publish((seq,t)=>PoseWire.Frame(pose,points,seq,t),playing);
}
async Task Until(Func<bool> done,string label)
{
    var watch=System.Diagnostics.Stopwatch.StartNew();while(!done())
    {if(Volatile.Read(ref serverError) is { } error)throw new Exception(error);if(watch.ElapsedMilliseconds>10000)throw new Exception("Timeout: "+label+" / "+session.Status);Tick();await Task.Delay(15);}
    Console.WriteLine("OK: "+label);
}
await Until(()=>session.Socket?.Fresh==true,"fresh pose ACK");Assert(session.Socket!.SupportsBehavior,"v2 negotiated");
session.SetMode("autonomous","wave");await Until(()=>active!=null,"clip offered");
await Until(()=>Volatile.Read(ref startCount)>=2&&Volatile.Read(ref playingCount)>0&&session.Socket!.PendingBehaviorEvents==0,"start retransmitted and acknowledged");
playing=false;Assert(session.ConfirmFinished(active!),"finish accepted");Assert(!session.ConfirmFinished(active!),"duplicate finish ignored");
await Until(()=>Volatile.Read(ref finishCount)>=2&&Volatile.Read(ref snapshotCount)>0&&session.Socket!.PendingBehaviorEvents==0,"terminal snapshot and reliable finish");
Assert(offers==1&&session.Behavior!.Finished==1,"duplicate motion not replayed");
var player=new MotionPlayer{Loop=false};var clip=active!.Clip;
player.Play(clip,0);player.Pause();Assert(!player.CompletedNaturally,"pause is not finish");
player.Play(clip,0);player.Seek(clip.Duration);player.Update(.1f);Assert(!player.CompletedNaturally,"seek to end is not natural finish");
player.Play(clip,0);player.Update(clip.Duration+1);Assert(player.CompletedNaturally,"natural finish");
player.Stop();Assert(!player.CompletedNaturally,"stop clears completion");
session.Dispose();await app.StopAsync();Console.WriteLine("Behavior v2 smoke passed.");
