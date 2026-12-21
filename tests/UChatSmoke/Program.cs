using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using MotionAI.DotNet;
using MotionAI.DotNet.UChat;

static void Need(bool ok,string msg){if(!ok)throw new Exception(msg);}
var fifo=new AudioBuffer(1);fifo.Append(new byte[]{0,0,0,64,0,128});var f=new float[4];Need(fifo.Read(f)==3&&f[1]==.5f&&f[2]==-1&&f[3]==0,"PCM playback");int epoch=fifo.Epoch;fifo.Clear();Need(fifo.Count==0&&fifo.Epoch==epoch+1,"Cancel playback");
var frames=new List<byte[]>();var encoder=new VoicePcmEncoder(48000,1,24000);encoder.Feed(new float[48000],frames.Add);Need(frames.Sum(a=>a.Length)==48000,"24k resample");
var ws=new FakeSocket();var s=new UChatSettings{Url="ws://localhost:1234/v1/realtime",Model="test"};using var chat=new UChatEngine(s,(_,_,_,_)=>Task.FromResult<WebSocket>(ws));
int invoked=0;using var schema=JsonDocument.Parse("{\"type\":\"object\"}");chat.Register(new UChatTool("test","test",schema.RootElement.Clone(),(a,c)=>{Interlocked.Increment(ref invoked);return Task.FromResult<object>(new{ok=true});}));
var connect=chat.ConnectAsync();await ws.Expect("session.update");ws.Push("{\"type\":\"session.updated\"}");await connect.WaitAsync(TimeSpan.FromSeconds(5));Need(chat.Connected,"connected");chat.SendPcm(new byte[960]);await ws.Expect("input_audio_buffer.append");Need(chat.SendText("hello"),"send text");await ws.Expect("input_audio_buffer.clear");await ws.Expect("conversation.item.create");await ws.Expect("response.create");
ws.Push("{\"type\":\"response.created\",\"response\":{\"id\":\"r1\"}}");ws.Push("{\"type\":\"response.output_audio.delta\",\"response_id\":\"r1\",\"delta\":\"AAAAQA==\"}");
ws.Push("""{"type":"response.output_audio_transcript.delta","response_id":"r1","delta":"こんにちは！"}""");
ws.Push("""{"type":"response.audio_transcript.delta","response_id":"r1","delta":"こんにちは！"}""");
ws.Push("""{"type":"response.output_item.added","response_id":"r1","item":{"type":"function_call","name":"test"}}""");
Need(SpinWait.SpinUntil(()=>chat.ResponseSnapshot.Tools.Contains("test"),TimeSpan.FromSeconds(5)),"tool observation");
var snapshot=chat.ResponseSnapshot;Need(snapshot.Text=="こんにちは！"&&snapshot.ResponseId=="r1"&&!snapshot.Completed,"speech snapshot / alias dedup");
const string done="{\"type\":\"response.done\",\"response\":{\"id\":\"r1\",\"status\":\"completed\",\"output\":[{\"type\":\"function_call\",\"status\":\"completed\",\"name\":\"test\",\"call_id\":\"c1\",\"arguments\":\"{}\"}]}}";
ws.Push(done);ws.Push(done);await ws.Expect("conversation.item.create");await ws.Expect("response.create");Need(invoked==1,"duplicate tool call");Need(chat.Audio.Count==2,"audio received");chat.Interrupt();Need(chat.Audio.Count==0,"interrupt cleared audio");Need(chat.ResponseSnapshot.Epoch>snapshot.Epoch&&chat.ResponseSnapshot.Text=="","speech epoch invalidation");Console.WriteLine("UChatSmoke PASS");

// Presentation settings round trip independently of credentials and renderer.
var viewDir=Path.Combine(Path.GetTempPath(),"motionai-view-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(viewDir);
try {
    string cfg=Path.Combine(viewDir,"avatar.json");File.WriteAllText(cfg,"private fixture");
    var view=MotionAI.DotNet.Avatar.AvatarViewSettings.Load(cfg,true,out string warning);
    Need(warning==""&&view.Distance==2.5f&&view.Height==1.4f,"StereoKit view defaults");
    Need(view.ShowGrid&&view.GridSize==20,"floor grid defaults");
    var grid=MotionAI.DotNet.Avatar.AvatarFloorGrid.Build(20);
    Need(grid.Length==42&&grid.Count(l=>l.Kind==2)==2&&grid.Count(l=>l.Kind==1)==8,"one-meter grid and axis emphasis");
    Need(grid.All(l=>(l.X1==l.X2&&Math.Abs(l.Z2-l.Z1)==20)||(l.Z1==l.Z2&&Math.Abs(l.X2-l.X1)==20)),"grid geometry");
    Need(MotionAI.DotNet.Avatar.AvatarFloorGrid.Build(10).Length==22&&MotionAI.DotNet.Avatar.AvatarFloorGrid.Build(40).Length==82,"grid sizes");
    File.WriteAllText(MotionAI.DotNet.Avatar.AvatarViewSettings.PathFor(cfg),"{\"distance\":2.1}");
    var legacy=MotionAI.DotNet.Avatar.AvatarViewSettings.Load(cfg,false,out warning);
    Need(warning==""&&legacy.ShowGrid&&legacy.GridSize==20,"old view file grid defaults");
    view.Distance=2.1f;view.Yaw=-45;view.KeyLight=.6f;view.ShowGrid=false;view.GridSize=40;view.Save(cfg);
    var loaded=MotionAI.DotNet.Avatar.AvatarViewSettings.Load(cfg,false,out warning);
    Need(warning==""&&loaded.Distance==2.1f&&loaded.Yaw==-45&&loaded.KeyLight==.6f&&!loaded.ShowGrid&&loaded.GridSize==40,"shared view settings");
    loaded.Ambient=3;loaded.GridSize=999;loaded.Save(cfg);
    Need(loaded.GridSize==40,"bounded grid size");
    Need(MotionAI.DotNet.Avatar.AvatarViewSettings.Load(cfg,true,out warning).Ambient==1,"view limits and replacement");
    Need(File.ReadAllText(cfg)=="private fixture","connection config unchanged");
    File.WriteAllText(MotionAI.DotNet.Avatar.AvatarViewSettings.PathFor(cfg),"invalid");
    Need(MotionAI.DotNet.Avatar.AvatarViewSettings.Load(cfg,false,out warning).Distance==3.2f&&warning.Length>0,"invalid view fallback");
} finally { Directory.Delete(viewDir,true); }
Console.WriteLine("AvatarViewSettings PASS");

sealed class FakeSocket:WebSocket
{
    readonly Channel<byte[]> rx=Channel.CreateUnbounded<byte[]>(),tx=Channel.CreateUnbounded<byte[]>();WebSocketState state=WebSocketState.Open;
    public void Push(string e)=>rx.Writer.TryWrite(Encoding.UTF8.GetBytes(e));
    public async Task Expect(string type){using var c=new CancellationTokenSource(TimeSpan.FromSeconds(5));var b=await tx.Reader.ReadAsync(c.Token);using var j=JsonDocument.Parse(b);if(j.RootElement.GetProperty("type").GetString()!=type)throw new Exception("Expected "+type+" got "+Encoding.UTF8.GetString(b));}
    public override WebSocketCloseStatus? CloseStatus=>null;public override string? CloseStatusDescription=>null;public override WebSocketState State=>state;public override string? SubProtocol=>null;
    public override void Abort(){state=WebSocketState.Aborted;rx.Writer.TryComplete();}public override void Dispose()=>Abort();
    public override Task CloseAsync(WebSocketCloseStatus s,string? d,CancellationToken c){Abort();return Task.CompletedTask;}public override Task CloseOutputAsync(WebSocketCloseStatus s,string? d,CancellationToken c)=>CloseAsync(s,d,c);
    public override async Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer,CancellationToken c){var b=await rx.Reader.ReadAsync(c);b.CopyTo(buffer.Array!,buffer.Offset);return new WebSocketReceiveResult(b.Length,WebSocketMessageType.Text,true);}
    public override Task SendAsync(ArraySegment<byte> buffer,WebSocketMessageType t,bool end,CancellationToken c){tx.Writer.TryWrite(buffer.ToArray());return Task.CompletedTask;}
}
