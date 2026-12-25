using System.Net;
using System.Net.Http;
using System.Text;
using MotionAI.Core.Avatar;
using MotionAI.Core.LLM;
using VoiceEngine.Core.Realtime;

static void Need(bool condition,string message){if(!condition)throw new Exception(message);}
static void Wait(AvatarMotionCoordinator c,Func<bool> condition,string message)
{
    for(int i=0;i<500;i++){c.Tick();if(condition())return;Thread.Sleep(5);}
    throw new Exception(message);
}
static RealtimeResponseSnapshot Snap(long turn,string text,bool done=false,params string[] tools)=>new(turn,"r"+turn,text,done,tools);
var handler=new FakeHttp();using(var llm=new LlmClient(new LlmSettings{Enabled=true,BaseUrl="https://example.invalid/v1",Model="test",ApiKey="fake-key"},handler)){
    string text=await llm.CompleteAsync("system","input",CancellationToken.None);Need(text=="{\"motion\":null}","LLM response");
    Need(handler.Uri=="https://example.invalid/v1/chat/completions"&&handler.Auth=="Bearer fake-key"&&!handler.Body.Contains("reasoning_effort"),"request contract");}
var decision=new GestureDecision("wave gently",2.5f);
double now=0;
var m=new FakeMotion();using(var c=new AvatarMotionCoordinator(m,true,()=>now)){
    c.Observe(Snap(1,"こんにちは！"));c.OfferSpeech(1,decision,0);c.Tick();
    Need(m.SpeechCalls==1&&m.Reserved,"gesture reserves Engine lane");
    c.Observe(Snap(1,"こんにちは！",true,"generate_motion"));c.Explicit("raise hand",3,false);c.Tick();
    Need(m.CancelCalls==1&&m.ExplicitCalls==0&&m.Reserved,"explicit waits for cancelled worker");
    m.CompleteGeneration();Wait(c,()=>m.ExplicitCalls==1,"explicit not started");
    m.Playing=true;m.CompleteGeneration();c.Tick();Need(m.Reserved,"generation completion must not release playback");
    c.Observe(Snap(2,"ありがとう．"));c.OfferSpeech(2,decision,0);c.Tick();Need(!c.CanAcceptSpeech&&m.SpeechCalls==1,"do not interrupt explicit playback");
    m.Busy=m.Playing=false;c.Tick();Need(!m.Reserved,"release after actual playback");
    c.Tick();Need(m.SpeechCalls==1,"no queued gesture after explicit playback");
}
m=new FakeMotion{Busy=true,Playing=true};using(var c=new AvatarMotionCoordinator(m,true,()=>now)){
    c.Observe(Snap(1,"ありがとう．"));c.OfferSpeech(1,decision,0);c.Tick();Need(m.SpeechCalls==0&&m.CancelCalls==0,"Engine playback preserved");
    now+=11;m.Busy=m.Playing=false;c.Tick();Need(m.SpeechCalls==0,"expired gesture discarded");
    c.Observe(Snap(2,"こんにちは．"));c.OfferSpeech(1,decision,0);c.Tick();Need(m.SpeechCalls==0,"stale epoch rejected");
    c.OfferSpeech(2,decision,0);c.Tick();Need(m.SpeechCalls==1&&m.Reserved,"current epoch accepted");
    c.Disconnect();c.Tick();Need(m.CancelCalls==1&&m.Reserved,"disconnect drains worker");
    m.CompleteGeneration();c.Tick();Need(!m.Reserved,"disconnect releases reservation");
}
m=new FakeMotion();using(var c=new AvatarMotionCoordinator(m,false)){
    c.Observe(Snap(1,"こんにちは．"));c.OfferSpeech(1,decision,0);c.Tick();Need(m.SpeechCalls==0,"Off ignores gestures");
    c.Explicit("wave",3,false);c.Disconnect();c.Tick();Need(m.ExplicitCalls==0,"disconnect discards queued commands");
}
PerformanceTests.Run();
Console.WriteLine("PerformanceSmoke PASS");

sealed class FakeMotion:ISpeechAvatarMotion
{
    TaskCompletionSource<bool>? worker;
    public bool Reserved,Busy,Playing;public int SpeechCalls,ExplicitCalls,CancelCalls;
    public bool IsBusy=>Busy;public bool IsPlaying=>Playing;public string Status=>Playing?"playing":Busy?"generating":"off";
    public void SetSpeechReservation(bool value)=>Reserved=value;
    Task Start(){Busy=true;worker=new(TaskCreationOptions.RunContinuationsAsynchronously);return worker.Task;}
    public Task GenerateSpeechAsync(string p,float d,CancellationToken ct){SpeechCalls++;return Start();}
    public Task GenerateAsync(string p,float d,bool repeat,CancellationToken ct){ExplicitCalls++;return Start();}
    public void CompleteGeneration()=>worker!.TrySetResult(true);
    public void CancelSpeech(){CancelCalls++;Busy=Playing=false;}
    public void Stop(){Busy=Playing=false;}
    public Task<string> RecognizePoseAsync(CancellationToken ct)=>Task.FromResult("standing");
    public void SetBehavior(string mode,string policy){}
}
sealed class FakeHttp:HttpMessageHandler
{
    public string? Uri,Auth;public string Body="";
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){Uri=request.RequestUri!.AbsoluteUri;Auth=request.Headers.Authorization?.ToString();Body=await request.Content!.ReadAsStringAsync(ct);return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("""{"choices":[{"message":{"content":"{\"motion\":null}"}}]}""",Encoding.UTF8,"application/json")};}
}
