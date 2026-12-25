using global::VoiceEngine.Unity;
using VoicePcmEncoder = global::VoiceEngine.Core.Audio.VoicePcmEncoder;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MotionAI
{
    public sealed class VoicePlan
    {
        public string Transcript, Prompt, DisplayPrompt;
        public float Duration;
        public bool IsMotion;
        public static VoicePlan Parse(JObject j)
        {
            if(j["is_motion"]?.Type!=JTokenType.Boolean)throw new IOException("Voice response missing is_motion");
            var p=new VoicePlan{Transcript=j.Value<string>("transcript")??"",Prompt=j.Value<string>("prompt")??"",DisplayPrompt=j.Value<string>("display_prompt")??"",Duration=j.Value<float?>("duration")??0,IsMotion=j.Value<bool>("is_motion")};
            if(p.IsMotion&&(string.IsNullOrWhiteSpace(p.Prompt)||p.Prompt.Length>4000||float.IsNaN(p.Duration)||float.IsInfinity(p.Duration)||p.Duration<=0||p.Duration>60))throw new IOException("Invalid motion plan from Engine");
            if(string.IsNullOrWhiteSpace(p.DisplayPrompt))p.DisplayPrompt=p.Prompt;
            return p;
        }
    }
    // A caller owns cancellation and the target. No audio files are persisted.
    public static class VoiceInput
    {
        const int MaxWav=16*1024*1024;
        public static async Task<byte[]> RecordAsync(string device,Func<bool> finish,Action<float> level,CancellationToken ct,Action onStarted=null,Action<VoiceCaptureStats> diagnostics=null,int captureRate=0)
        {
            using(var mic=new MicrophoneCapture(device,captureRate))using(var pcm=new MemoryStream()){
                await mic.StartAsync(ct);onStarted?.Invoke();diagnostics?.Invoke(mic.Snapshot());int max=VoicePcmEncoder.Rate*2*30;var clock=System.Diagnostics.Stopwatch.StartNew();
                while(!finish()&&pcm.Length<max&&clock.Elapsed.TotalSeconds<30){ct.ThrowIfCancellationRequested();mic.Poll(b=>{if(pcm.Length+b.Length<=max)pcm.Write(b,0,b.Length);});level?.Invoke(mic.Level);diagnostics?.Invoke(mic.Snapshot());if(pcm.Length+VoicePcmEncoder.FrameBytes>max)break;await Task.Delay(20,ct);}
                ct.ThrowIfCancellationRequested();if(pcm.Length<VoicePcmEncoder.Rate/2)throw new IOException("Recording is too short (minimum 0.25 seconds)");return VoicePcmEncoder.Wav(pcm.ToArray());
            }
        }
        static async Task<(WebSocketMessageType type,byte[] bytes)> Receive(WebSocket ws,CancellationToken ct)
        {
            var buffer=new byte[8192];using(var data=new MemoryStream()){
                WebSocketReceiveResult r;do{r=await ws.ReceiveAsync(new ArraySegment<byte>(buffer),ct);if(r.MessageType==WebSocketMessageType.Close)throw new IOException("Voice WebSocket closed: "+r.CloseStatus+" "+r.CloseStatusDescription);if(data.Length+r.Count>MaxWav)throw new IOException("Voice message too large");data.Write(buffer,0,r.Count);}while(!r.EndOfMessage);return (r.MessageType,data.ToArray());}
        }
        static async Task ReadLoop(WebSocket ws,Queue<byte[]> pending,Action<string> state,CancellationToken ct)
        {
            while(true){ct.ThrowIfCancellationRequested();var msg=await Receive(ws,ct);ct.ThrowIfCancellationRequested();if(msg.type==WebSocketMessageType.Binary){if(msg.bytes.Length<44||Encoding.ASCII.GetString(msg.bytes,0,4)!="RIFF"||Encoding.ASCII.GetString(msg.bytes,8,4)!="WAVE")throw new IOException("Invalid voice WAV from Engine");if(pending.Count>=3){state?.Invoke("queue_full");continue;}pending.Enqueue(msg.bytes);}else{var type=JObject.Parse(Encoding.UTF8.GetString(msg.bytes)).Value<string>("type");if(type=="speech"||type=="listening")state?.Invoke(type);else if(type=="error")throw new IOException("Engine voice stream error");}}
        }
        // A standalone microphone test does not open a socket, send audio or create a file.
        public static async Task MonitorAsync(string device,Action<VoiceCaptureStats> diagnostics,CancellationToken ct,Action onStarted=null,int captureRate=0)
        {
            using(var mic=new MicrophoneCapture(device,captureRate)){
                await mic.StartAsync(ct);onStarted?.Invoke();
                while(true){ct.ThrowIfCancellationRequested();mic.Poll(_=>{});diagnostics?.Invoke(mic.Snapshot());await Task.Delay(15,ct);}
            }
        }
        static async Task CaptureLoop(MicrophoneCapture mic,VoiceFrameBuffer frames,Action<float> level,Action<VoiceCaptureStats> diagnostics,CancellationToken ct)
        {
            while(true){ct.ThrowIfCancellationRequested();try{mic.Poll(frames.Enqueue);}finally{level?.Invoke(mic.Level);diagnostics?.Invoke(mic.Snapshot(frames));}await Task.Delay(15,ct);}
        }
        // No Unity APIs or callbacks on this worker. One WebSocket writer at a time.
        static async Task SendLoop(WebSocket ws,VoiceFrameBuffer frames,CancellationToken ct)
        {
            while(true){ct.ThrowIfCancellationRequested();var frame=await frames.TakeAsync(ct).ConfigureAwait(false);
                using(var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct)){
                    deadline.CancelAfter(3000);
                    using(deadline.Token.Register(()=>{try{ws.Abort();}catch{}})){
                        try{await ws.SendAsync(new ArraySegment<byte>(frame),WebSocketMessageType.Binary,true,deadline.Token).ConfigureAwait(false);deadline.Token.ThrowIfCancellationRequested();frames.MarkSent();}
                        catch(Exception e)when(deadline.IsCancellationRequested&&!ct.IsCancellationRequested){throw new TimeoutException("Voice WebSocket send timed out (3 s; sent "+frames.Sent+" frames, queued "+frames.Count+")",e);}
                    }
                }
            }
        }
        static async Task ProcessLoop(Queue<byte[]> pending,Func<byte[],CancellationToken,Task> utterance,CancellationToken ct)
        {while(true){ct.ThrowIfCancellationRequested();if(pending.Count>0)await utterance(pending.Dequeue(),ct);else await Task.Delay(25,ct);}}
        public static async Task ListenAsync(MotionApiClient api,string device,float threshold,Action<string> state,Action<float> level,Func<byte[],CancellationToken,Task> utterance,CancellationToken ct,Action<VoiceCaptureStats> diagnostics=null,int captureRate=0)
        {
            if(api==null||utterance==null||float.IsNaN(threshold)||threshold<.1f||threshold>.95f)throw new ArgumentException("Invalid voice settings");
            using(var mic=new MicrophoneCapture(device,captureRate))using(var session=CancellationTokenSource.CreateLinkedTokenSource(ct))using(var frames=new VoiceFrameBuffer()){
                var token=session.Token;var uri=api.VoiceSocketUri();state?.Invoke("connecting");WebSocket ws=null;
                try{
                using(var handshake=CancellationTokenSource.CreateLinkedTokenSource(token)){handshake.CancelAfter(15000);try{ws=await api.ConnectSocketAsync(true,handshake.Token);var hello=Encoding.UTF8.GetBytes(new JObject{["threshold"]=threshold}.ToString(Newtonsoft.Json.Formatting.None));await ws.SendAsync(new ArraySegment<byte>(hello),WebSocketMessageType.Text,true,handshake.Token);var ready=await Receive(ws,handshake.Token);if(ready.type!=WebSocketMessageType.Text||JObject.Parse(Encoding.UTF8.GetString(ready.bytes)).Value<string>("type")!="ready")throw new IOException("Engine voice ready not received");}catch(OperationCanceledException)when(!token.IsCancellationRequested){throw new TimeoutException("Voice WebSocket handshake timed out: "+uri);}}
                state?.Invoke("mic_start");await mic.StartAsync(token);state?.Invoke("listening");diagnostics?.Invoke(mic.Snapshot(frames));var pending=new Queue<byte[]>();
                var tasks=new[]{CaptureLoop(mic,frames,level,diagnostics,token),Task.Run(()=>SendLoop(ws,frames,token)),ReadLoop(ws,pending,state,token),ProcessLoop(pending,utterance,token)};
                try{var first=await Task.WhenAny(tasks);await first;ct.ThrowIfCancellationRequested();}
                finally{session.Cancel();ws.Abort();try{await Task.WhenAll(tasks);}catch(Exception){}mic.Dispose();pending.Clear();}
                }finally{ws?.Dispose();}
            }
        }
    }
}
