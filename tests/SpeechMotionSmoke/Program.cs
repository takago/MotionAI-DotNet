using System.Net;
using System.Net.Http;
using System.Text;
using MotionAI.DotNet.Avatar;
using MotionAI.DotNet.LLM;
using MotionAI.DotNet.UChat;

static void Need(bool condition,string message){if(!condition)throw new Exception(message);}
static void Wait(AvatarMotionCoordinator c,Func<bool> condition,string message)
{
    for(int i=0;i<500;i++){c.Tick();if(condition())return;Thread.Sleep(5);}
    throw new Exception(message);
}
static UChatResponseSnapshot Snap(long turn,string text,bool done=false,params string[] tools)=>new(turn,"r"+turn,text,done,tools);
var decision=SpeechMotionAnalyzer.Parse("""{"action":"motion","motionPrompt":"wave gently","duration":2.5}""");
Need(decision?.Duration==2.5f,"valid decision");
Need(SpeechMotionAnalyzer.Parse("""{"action":"none"}""")==null,"none");
try{SpeechMotionAnalyzer.Parse("""{"action":"motion","motionPrompt":"wave","duration":999}""");throw new Exception("accepted invalid duration");}catch(FormatException){}
var handler=new FakeHttp();using(var llm=new LlmClient(new LlmSettings{Enabled=true,BaseUrl="https://example.invalid/v1",Model="test",ApiKey="fake-key"},handler)){
    string text=await llm.CompleteAsync("system","input",CancellationToken.None);Need(text=="{\"action\":\"none\"}","LLM response");
    Need(handler.Uri=="https://example.invalid/v1/chat/completions"&&handler.Auth=="Bearer fake-key"&&!handler.Body.Contains("reasoning_effort"),"request contract");}
// Legacy settings remain valid, new fields are optional.
using(var input=new MemoryStream(Encoding.UTF8.GetBytes("""{"motion":{"baseUrl":"http://127.0.0.1:28003/v1"},"chat":{"model":"test"}}"""))){var cfg=AvatarSettings.Read(input);Need(!cfg.Llm.Enabled&&cfg.SpeechMotion.Frequency=="normal","legacy defaults");}
// One analysis per turn; explicit request cancels a speech generation and waits for its worker.
var m=new FakeMotion();var a=new FakeAnalyzer();using(var c=new AvatarMotionCoordinator(m,new(),a)){
    c.Observe(Snap(1,"こんにちは"));c.Tick();Need(a.Calls==0,"partial fragment");
    c.Observe(Snap(1,"こんにちは！"));Wait(c,()=>a.Calls==1,"analysis not started");
    a.Complete(decision);Wait(c,()=>m.SpeechCalls==1,"speech motion not started");Need(m.Reserved,"reserve Engine lane");
    c.Observe(Snap(1,"こんにちは！ ようこそ．",true,"generate_motion"));c.Explicit("raise hand",3,false);c.Tick();
    Need(m.CancelCalls==1&&m.ExplicitCalls==0&&m.Reserved,"explicit waits for cancelled worker");
    m.CompleteGeneration();Wait(c,()=>m.ExplicitCalls==1,"explicit not started");
    m.Playing=true;m.CompleteGeneration();c.Tick();Need(m.Reserved,"generation completion must not release playback");
    c.Observe(Snap(2,"ありがとう．"));c.Tick();Need(a.Calls==1,"do not analyze while explicit motion active");
    m.Busy=m.Playing=false;c.Tick();Need(!m.Reserved,"release after actual playback");
    c.Observe(Snap(2,"ありがとう．",true));c.Tick();Need(m.SpeechCalls==1,"no replay in same turn");
}
// A stale classifier that ignores cancellation cannot start a gesture in a new turn.
m=new FakeMotion();a=new FakeAnalyzer();using(var c=new AvatarMotionCoordinator(m,new(),a)){
    c.Observe(Snap(1,"さようなら．"));Wait(c,()=>a.Calls==1,"first classifier");
    c.Observe(Snap(2,"こんにちは",true));a.Complete(decision);Wait(c,()=>a.Calls==2,"replacement classifier");Need(m.SpeechCalls==0,"stale classifier adopted");
    a.Complete(null);for(int i=0;i<30;i++){c.Tick();Thread.Sleep(2);}Need(m.SpeechCalls==0,"none generated motion");
}
// Engine playback is not interrupted by a gesture; Off invalidates queued work.
m=new FakeMotion{Busy=true,Playing=true};a=new FakeAnalyzer();var settings=new SpeechMotionSettings();using(var c=new AvatarMotionCoordinator(m,settings,a)){
    c.Observe(Snap(1,"ありがとう．"));Wait(c,()=>a.Calls==1,"busy Engine classifier");a.Complete(decision);
    for(int i=0;i<30;i++){c.Tick();Thread.Sleep(2);}Need(m.SpeechCalls==0&&m.CancelCalls==0,"interrupted Engine motion");
    settings.Frequency="off";c.Observe(Snap(1,"ありがとう．",true));m.Busy=m.Playing=false;c.Tick();Need(m.SpeechCalls==0,"off played queued gesture");
    c.Observe(Snap(2,"こんにちは！",true));c.Tick();Need(a.Calls==1,"off contacted LLM");
}
PerformanceTests.Run();
Console.WriteLine("SpeechMotionSmoke PASS");

sealed class FakeAnalyzer:ISpeechMotionAnalyzer
{
    int calls;TaskCompletionSource<SpeechMotionDecision?>? current;
    public int Calls=>Volatile.Read(ref calls);
    public Task<SpeechMotionDecision?> AnalyzeAsync(string text,string frequency,CancellationToken ct){current=new(TaskCreationOptions.RunContinuationsAsynchronously);Interlocked.Increment(ref calls);return current.Task;}
    public void Complete(SpeechMotionDecision? decision)=>current!.TrySetResult(decision);
    public void Dispose(){}
}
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
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken ct){Uri=request.RequestUri!.AbsoluteUri;Auth=request.Headers.Authorization?.ToString();Body=await request.Content!.ReadAsStringAsync(ct);return new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent("""{"choices":[{"message":{"content":"{\"action\":\"none\"}"}}]}""",Encoding.UTF8,"application/json")};}
}
