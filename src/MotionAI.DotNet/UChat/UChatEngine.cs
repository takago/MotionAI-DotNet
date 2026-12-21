using System.Net.WebSockets;
using System.Text.Json;
using System.Text;
using System.Diagnostics;

namespace MotionAI.DotNet.UChat;

public sealed record UChatResponseSnapshot(long Epoch,string ResponseId,string Text,bool Completed,string[] Tools);

public sealed record UChatTool(string Name,string Description,JsonElement Parameters,Func<JsonElement,CancellationToken,Task<object>> Execute);

/// <summary>One connection, one ordered sender, one receiver. Dispose and create a new session after disconnect.</summary>
public sealed class UChatEngine : IDisposable
{
    readonly UChatSettings settings;
    readonly Func<Uri,string,bool,CancellationToken,Task<WebSocket>> connect;
    readonly Dictionary<string,UChatTool> tools=new(StringComparer.Ordinal);
    readonly HashSet<string> seen=new(StringComparer.Ordinal), ignored=new(StringComparer.Ordinal);
    readonly object gate=new();
    readonly LinkedList<(object Event,bool Audio)> outgoing=new();
    readonly SemaphoreSlim wake=new(0,1);
    readonly CancellationTokenSource life=new();
    readonly TaskCompletionSource<bool> ready=new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly Stopwatch clock=Stopwatch.StartNew();
    string responseId="", status="Disconnected", assistant="", transcript="";
    bool busy,started,disposed,micMuted,awaitingResponse,toolRunning,inputActive,suppressNextResponse;
    int audioCount,rounds,turn;
    double deadline,playbackUntil,inputDeadline;
    Task? worker;
    CancellationTokenSource? toolCancellation;
    long speechEpoch;
    string observedResponse="", observedText="", observedChannel="";
    bool observedCompleted;
    readonly HashSet<string> observedTools=new(StringComparer.Ordinal);
    public UChatResponseSnapshot ResponseSnapshot {get{lock(gate)return new(speechEpoch,observedResponse,observedText,observedCompleted,observedTools.ToArray());}}
    void SpeechBoundary(){speechEpoch++;observedResponse=observedText=observedChannel="";observedCompleted=false;observedTools.Clear();}
    void ObserveTool(JsonElement item){if(Text(item,"type")=="function_call"){string name=Text(item,"name");if(name.Length!=0&&observedTools.Count<64)observedTools.Add(name);}}
    void ObserveText(string type,string value,bool final=false)
    {
        if(observedResponse.Length==0||value.Length==0)return;
        string channel=type.EndsWith(".done",StringComparison.Ordinal)?type.Substring(0,type.Length-5)+".delta":type;
        if(observedChannel.Length==0)observedChannel=channel;
        if(observedChannel!=channel)return;
        if(final){if(observedText.Length==0)observedText=value.Length>4000?value.Substring(0,4000):value;return;}
        int n=Math.Min(4000-observedText.Length,value.Length);if(n>0)observedText+=value.Substring(0,n);
    }
    public AudioBuffer Audio {get;}=new();
    public bool Connected=>ready.Task.Status==TaskStatus.RanToCompletion && !life.IsCancellationRequested;
    public string Status {get{lock(gate)return status;}}
    public string AssistantText {get{lock(gate)return assistant;}}
    public string UserText {get{lock(gate)return transcript;}}
    public bool Busy {get{lock(gate)return busy||toolRunning||awaitingResponse;}}
    public bool HalfDuplex=>settings.HalfDuplex;
    public bool MicMuted {get{lock(gate)return micMuted;}set{lock(gate){if(micMuted==value)return;micMuted=value;if(value){DropMic();if(Connected)QueueEvent(new {type="input_audio_buffer.clear"});}}}}
    public long DroppedMicFrames {get;private set;}
    public bool PlaybackActive {get{lock(gate)return Audio.Count>0||clock.Elapsed.TotalSeconds<playbackUntil;}}
    public UChatEngine(UChatSettings settings,Func<Uri,string,bool,CancellationToken,Task<WebSocket>>? connect=null)
    {this.settings=settings??throw new ArgumentNullException(nameof(settings));this.connect=connect??EngineSocket.ConnectStandardAsync;}
    public void Register(UChatTool tool){lock(gate){if(started)throw new InvalidOperationException("Register before connecting");tools.Add(tool.Name,tool);}}
    public Task ConnectAsync(string? extraInstructions=null)
    {
        lock(gate){if(disposed||started)throw new InvalidOperationException("Create a new UChatEngine for a new session");var uri=settings.Endpoint();started=true;status="Connecting";worker=Task.Run(()=>Run(uri,extraInstructions??""));return ready.Task;}
    }
    void Signal(){if(wake.CurrentCount==0)wake.Release();}
    void QueueEvent(object e,bool audio=false)
    {
        // Caller holds gate. Control order is never changed by dropping PCM.
        if(audio){if(audioCount>=64){var node=outgoing.First;while(node!=null&&!node.Value.Audio)node=node.Next;if(node!=null){outgoing.Remove(node);audioCount--;DroppedMicFrames++;}}audioCount++;}
        else if(outgoing.Count-audioCount>=128)throw new IOException("Realtime control queue overflow");
        outgoing.AddLast((e,audio));Signal();
    }
    void DropMic(){for(var n=outgoing.First;n!=null;){var next=n.Next;if(n.Value.Audio)outgoing.Remove(n);n=next;}audioCount=0;}
    public void SendPcm(byte[] pcm)
    {
        if(pcm.Length==0||pcm.Length%2!=0||pcm.Length>48000)throw new ArgumentException("Invalid 24 kHz PCM chunk");
        lock(gate){if(!Connected||micMuted||(settings.HalfDuplex&&(busy||awaitingResponse||toolRunning||PlaybackActive)))return;QueueEvent(new {type="input_audio_buffer.append",audio=Convert.ToBase64String(pcm)},true);}
    }
    public bool SendText(string text,bool audio=true)
    {
        if(string.IsNullOrWhiteSpace(text)||text.Length>16000)return false;
        lock(gate){if(!Connected||busy||awaitingResponse||toolRunning||inputActive||PlaybackActive)return false;DropMic();QueueEvent(new {type="input_audio_buffer.clear"});transcript=text;assistant="";rounds=0;turn++;SpeechBoundary();awaitingResponse=true;deadline=clock.Elapsed.TotalSeconds+settings.ResponseTimeoutSeconds;QueueEvent(new {type="conversation.item.create",item=new {type="message",role="user",content=new[]{new {type="input_text",text}}}});QueueEvent(new {type="response.create",response=new {output_modalities=new[]{audio?"audio":"text"}}});return true;}
    }
    // Called by audio adapters after delivering samples to their audio device.
    // Latency is a conservative playback guard for half duplex, not exact DAC time.
    public void MarkAudioDelivered(int samples,double deviceLatencySeconds=.15)
    {if(samples<=0)return;lock(gate)playbackUntil=Math.Max(playbackUntil,clock.Elapsed.TotalSeconds+Math.Max(0,deviceLatencySeconds)+samples/24000.0);}
    public void Interrupt()
    {
        lock(gate){if(!Connected)return;CancelLocal();DropMic();QueueEvent(new {type="input_audio_buffer.clear"});if(responseId.Length!=0&&busy)QueueEvent(new {type="response.cancel",response_id=responseId});else if(awaitingResponse){suppressNextResponse=true;QueueEvent(new {type="response.cancel"});}status="Interrupted";}
    }
    void CancelLocal(){SpeechBoundary();if(responseId.Length!=0)ignored.Add(responseId);Audio.Clear();playbackUntil=0;turn++;rounds=0;toolCancellation?.Cancel();}
    async Task Run(Uri uri,string extra)
    {
        try{
            using var timeout=CancellationTokenSource.CreateLinkedTokenSource(life.Token);timeout.CancelAfter(TimeSpan.FromSeconds(20));
            using var ws=await connect(uri,settings.ApiKey,settings.SkipTlsVerification,timeout.Token).ConfigureAwait(false);
            var defs=tools.Values.Select(t=>(object)new {type="function",name=t.Name,description=t.Description,parameters=t.Parameters});
            lock(gate)QueueEvent(settings.Session(defs,settings.Instructions+"\n"+extra));
            var sender=SendLoop(ws);var receiver=ReceiveLoop(ws);var watchdog=Watch();
            var first=await Task.WhenAny(sender,receiver,watchdog).ConfigureAwait(false);life.Cancel();
            try{ws.Abort();}catch{}
            try{await Task.WhenAll(sender,receiver,watchdog).ConfigureAwait(false);}catch{await first.ConfigureAwait(false);}
        }catch(OperationCanceledException)when(disposed){}catch(Exception e){lock(gate)status="Connection: "+e.GetType().Name;ready.TrySetException(e);}
        finally{life.Cancel();lock(gate){busy=awaitingResponse=toolRunning=false;Audio.Clear();toolCancellation?.Cancel();if(status=="Connecting"||status=="Ready"||status=="Responding")status="Disconnected";}ready.TrySetCanceled();}
    }
    async Task SendLoop(WebSocket ws)
    {
        while(!life.IsCancellationRequested){await wake.WaitAsync(life.Token).ConfigureAwait(false);while(true){object e;lock(gate){if(outgoing.First==null)break;var entry=outgoing.First.Value;outgoing.RemoveFirst();if(entry.Audio)audioCount--;e=entry.Event;}var bytes=JsonSerializer.SerializeToUtf8Bytes(e);await ws.SendAsync(new ArraySegment<byte>(bytes),WebSocketMessageType.Text,true,life.Token).ConfigureAwait(false);}}
    }
    async Task ReceiveLoop(WebSocket ws)
    {
        var buffer=new byte[16384];using var message=new MemoryStream();
        while(!life.IsCancellationRequested){var result=await ws.ReceiveAsync(new ArraySegment<byte>(buffer),life.Token).ConfigureAwait(false);if(result.MessageType==WebSocketMessageType.Close)throw new IOException("Realtime closed");if(result.MessageType!=WebSocketMessageType.Text||message.Length+result.Count>4*1024*1024)throw new IOException("Invalid Realtime event");message.Write(buffer,0,result.Count);if(!result.EndOfMessage)continue;using(var doc=JsonDocument.Parse(message.ToArray()))Handle(doc.RootElement);message.SetLength(0);}
    }
    async Task Watch()
    {
        double start=clock.Elapsed.TotalSeconds;
        while(!life.IsCancellationRequested){await Task.Delay(200,life.Token).ConfigureAwait(false);lock(gate){double now=clock.Elapsed.TotalSeconds;if(!Connected&&now-start>20)throw new TimeoutException("session.updated timeout");if(inputActive&&now>inputDeadline)throw new TimeoutException("Realtime input timeout");if((busy||awaitingResponse||toolRunning)&&now>deadline)throw new TimeoutException("Realtime response timeout");}}
    }
    static string Text(JsonElement j,string key)=>j.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()??"":"";
    void Handle(JsonElement e)
    {
        lock(gate){string type=Text(e,"type"),id=Text(e,"response_id");if(type=="session.updated"){status="Ready";ready.TrySetResult(true);return;}
            if(type=="error"){status="Realtime error";if(!Connected)throw new IOException("Realtime session rejected");return;}
            if(type=="input_audio_buffer.speech_started"){SpeechBoundary();inputActive=true;inputDeadline=clock.Elapsed.TotalSeconds+settings.ResponseTimeoutSeconds;if(!settings.HalfDuplex&&!settings.GatewayExtensions){CancelLocal();assistant="";}return;}
            if(type=="input_audio_buffer.speech_stopped"||type=="input_audio_buffer.committed"){inputActive=true;inputDeadline=clock.Elapsed.TotalSeconds+settings.ResponseTimeoutSeconds;return;}
            if(type=="input_audio_buffer.cleared"||type=="conversation.item.input_audio_transcription.failed"){inputActive=false;return;}
            if(type=="conversation.item.input_audio_transcription.completed"){inputActive=false;string t=Text(e,"transcript");if(t.Trim().Length>0){if(settings.GatewayExtensions&&!settings.HalfDuplex&&(busy||toolRunning||PlaybackActive))CancelLocal();transcript=t;rounds=0;}return;}
            if(type=="response.created"&&e.TryGetProperty("response",out var created)){responseId=Text(created,"id");busy=true;awaitingResponse=false;assistant="";status="Responding";deadline=clock.Elapsed.TotalSeconds+settings.ResponseTimeoutSeconds;if(suppressNextResponse){suppressNextResponse=false;ignored.Add(responseId);QueueEvent(new {type="response.cancel",response_id=responseId});}else{observedResponse=responseId;observedText=observedChannel="";observedCompleted=false;}return;}
            if(type=="response.done"&&e.TryGetProperty("response",out var response)){string rid=Text(response,"id");if(rid!=responseId)return;busy=false;awaitingResponse=false;responseId="";status="Ready";if(ignored.Remove(rid)||Text(response,"status")!="completed"){if(observedResponse==rid)SpeechBoundary();return;}if(observedResponse==rid){observedCompleted=true;if(response.TryGetProperty("output",out var observedItems)&&observedItems.ValueKind==JsonValueKind.Array)foreach(var item in observedItems.EnumerateArray())ObserveTool(item);}var calls=new List<JsonElement>();if(response.TryGetProperty("output",out var items)&&items.ValueKind==JsonValueKind.Array)foreach(var item in items.EnumerateArray()){string cid=Text(item,"call_id");if(Text(item,"type")=="function_call"&&Text(item,"status")=="completed"&&cid.Length>0&&seen.Add(cid))calls.Add(item.Clone());}if(seen.Count>4096||ignored.Count>4096)throw new IOException("Realtime ID history limit; reconnect");if(calls.Count>0){toolRunning=true;deadline=clock.Elapsed.TotalSeconds+settings.ResponseTimeoutSeconds;var c=CancellationTokenSource.CreateLinkedTokenSource(life.Token);toolCancellation=c;int generation=turn;int round=++rounds;_=Task.Run(()=>RunTools(calls,generation,round,c));}return;}
            if(id.Length>0&&(ignored.Contains(id)||id!=responseId))return;
            if(id.Length!=0&&id==observedResponse){
                if((type=="response.output_item.added"||type=="response.output_item.done")&&e.TryGetProperty("item",out var item))ObserveTool(item);
                if(type=="response.output_audio_transcript.done"||type=="response.audio_transcript.done")ObserveText(type,Text(e,"transcript"),true);
                if(type=="response.output_text.done"||type=="response.text.done")ObserveText(type,Text(e,"text"),true);
            }
            if(type=="response.output_audio.delta"||type=="response.audio.delta")Audio.Append(Convert.FromBase64String(Text(e,"delta")));
            else if(type=="response.output_audio_transcript.delta"||type=="response.audio_transcript.delta"||type=="response.output_text.delta"||type=="response.text.delta"){string delta=Text(e,"delta");if(id.Length!=0&&id==observedResponse)ObserveText(type,delta);assistant+=delta;if(assistant.Length>32000)assistant=assistant.Substring(assistant.Length-32000);}
        }
    }
    async Task RunTools(List<JsonElement> calls,int generation,int round,CancellationTokenSource c)
    {
        try{int i=0;foreach(var item in calls){object result;string name=Text(item,"name");try{c.Token.ThrowIfCancellationRequested();if(round>8||++i>16)result=new {ok=false,error="tool_limit"};else if(!tools.TryGetValue(name,out var tool))result=new {ok=false,error="unknown_tool"};else{using var args=JsonDocument.Parse(Text(item,"arguments"));result=await tool.Execute(args.RootElement.Clone(),c.Token).ConfigureAwait(false);}}catch(OperationCanceledException){result=new {ok=false,error="cancelled",retryable=false};}catch(Exception ex){result=new {ok=false,error=ex.GetType().Name,retryable=false};}
            lock(gate){if(life.IsCancellationRequested)return;QueueEvent(new {type="conversation.item.create",item=new {type="function_call_output",call_id=Text(item,"call_id"),output=JsonSerializer.Serialize(result)}});}}
            lock(gate){if(!life.IsCancellationRequested&&turn==generation&&!c.IsCancellationRequested&&round<=8){awaitingResponse=true;deadline=clock.Elapsed.TotalSeconds+settings.ResponseTimeoutSeconds;QueueEvent(new {type="response.create",response=new {output_modalities=new[]{"audio"}}});}}
        }catch(Exception){life.Cancel();}finally{lock(gate){if(ReferenceEquals(toolCancellation,c)){toolCancellation=null;toolRunning=false;}c.Dispose();}}
    }
    public void Dispose(){lock(gate){if(disposed)return;disposed=true;life.Cancel();toolCancellation?.Cancel();Audio.Clear();status="Disconnected";}}
}
