using System.Net;
using System.Net.Http.Headers;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace MotionAI.DotNet;

public sealed record GenerationRequest(string Input, string Model="ardy", float Duration=4, int Steps=4,
    long? Seed=null, string? Language=null, bool LowLatency=false, object? InitialPose=null, string? SessionId=null, string? OutputLanguage=null, object? TargetPose=null, object? Segments=null, object? Waypoints=null, bool Continuous=true, bool IncludeSessionWithInitialPose=false);
public sealed record MotionStreamProgress(string Type, int Chunks);
public sealed record MotionDescription(string Text, JsonElement Raw);
public sealed class MotionHttpException(HttpStatusCode status) : IOException($"Engine HTTP {(int)status} ({status})")
{
    public HttpStatusCode StatusCode { get; }=status;
}

/// <summary>REST/SSE client for VRM-Motion-Engine. Owns its HTTP transport. Never call blocking waits on an XR frame thread.</summary>
public sealed partial class MotionApiClient : IDisposable
{
    public const int MaxVrmaBytes=32*1024*1024;
    public const int MaxRecognitionBytes=16*1024*1024;
    const int MaxJsonBytes=4*1024*1024;
    readonly HttpClient http;
    readonly string? key;
    readonly TimeSpan timeout;
    public string BaseUrl { get; }

    public static string NormalizeBaseUrl(string value)
    {
        if(!Uri.TryCreate((value ?? "").Trim(),UriKind.Absolute,out var u) || (u.Scheme!="http" && u.Scheme!="https") ||
            string.IsNullOrEmpty(u.Host) || u.UserInfo.Length!=0 || u.Query.Length!=0 || u.Fragment.Length!=0)
            throw new ArgumentException("Use an HTTP(S) Engine URL without credentials, query or fragment.");
        string path=u.AbsolutePath.TrimEnd('/');
        foreach(var suffix in new[]{"/v1/motions/generations","/v1/motions/descriptions","/v1/motions/defaults","/v1/motions/voice/live","/v1/motions/voice/prepare","/v1/motions/voice/status","/v1/motions/voice","/v1/motions/poses/realtime","/v1/models","/health","/v1"})
            if(path.EndsWith(suffix,StringComparison.Ordinal)){path=path[..^suffix.Length];break;}
        return u.GetLeftPart(UriPartial.Authority)+path;
    }

    // A custom handler is for tests/embedding; its redirect and TLS policy is the caller's responsibility.
    public MotionApiClient(string baseUrl, string? apiKey, bool allowInsecureRemoteHttp=false,
        TimeSpan? requestTimeout=null, HttpMessageHandler? handler=null, bool skipTlsVerification=false)
    {
        BaseUrl=NormalizeBaseUrl(baseUrl);
        var uri=new Uri(BaseUrl);
        if(uri.Scheme=="http" && !uri.IsLoopback && !allowInsecureRemoteHttp)
            throw new ArgumentException("Remote HTTP disabled. Use HTTPS or explicitly opt in for a trusted LAN.");
        key=string.IsNullOrWhiteSpace(apiKey)?null:apiKey.Trim();
        timeout=requestTimeout??TimeSpan.FromMinutes(10);
        if(timeout<=TimeSpan.Zero || timeout>TimeSpan.FromHours(1))throw new ArgumentOutOfRangeException(nameof(requestTimeout));
        if(skipTlsVerification && handler!=null)
            throw new ArgumentException("TLS verification policy is owned by the custom handler; do not combine it with skipTlsVerification.",nameof(handler));
        if(handler==null)
        {
            var transport=new HttpClientHandler{AllowAutoRedirect=false};
            if(skipTlsVerification && uri.Scheme=="https")
                transport.ServerCertificateCustomValidationCallback=(_,_,_,_)=>true;
            handler=transport;
        }
        http=new HttpClient(handler){Timeout=Timeout.InfiniteTimeSpan};
    }
    HttpRequestMessage Request(HttpMethod method,string path)
    {
        var r=new HttpRequestMessage(method,BaseUrl+path);
        if(key!=null)r.Headers.Authorization=new AuthenticationHeaderValue("Bearer",key);
        return r;
    }
    CancellationTokenSource Deadline(CancellationToken ct)
    {var c=CancellationTokenSource.CreateLinkedTokenSource(ct);c.CancelAfter(timeout);return c;}
    static HttpContent JsonBody(object value)
    {
        var body=new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(value));
        body.Headers.ContentType=new MediaTypeHeaderValue("application/json"){CharSet="utf-8"};
        return body;
    }
    static async Task<Stream> OpenStream(HttpContent content,CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
#if NETSTANDARD2_1
        try { var stream=await content.ReadAsStreamAsync().ConfigureAwait(false); if(ct.IsCancellationRequested){stream.Dispose();ct.ThrowIfCancellationRequested();} return stream; }
        catch(Exception) when(ct.IsCancellationRequested){throw new OperationCanceledException(ct);}
#else
        return await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
#endif
    }
    internal static async Task<int> ReadChunk(Stream stream,byte[] buffer,CancellationToken ct)
    {
        try{return await stream.ReadAsync(buffer.AsMemory(),ct).ConfigureAwait(false);}
        catch(Exception) when(ct.IsCancellationRequested){throw new OperationCanceledException(ct);}
    }
    static void Check(HttpResponseMessage r)
    {if(!r.IsSuccessStatusCode)throw new MotionHttpException(r.StatusCode);}
    static async Task<byte[]> ReadBounded(HttpContent content,int max,CancellationToken ct)
    {
        if(content.Headers.ContentLength>max)throw new IOException("Engine response exceeds size limit.");
        using var cancelContent=ct.Register(()=>content.Dispose());
        using var stream=await OpenStream(content,ct).ConfigureAwait(false);
        using var cancelStream=ct.Register(()=>stream.Dispose());
        using var output=new MemoryStream();var buffer=new byte[81920];int n;
        while((n=await ReadChunk(stream,buffer,ct).ConfigureAwait(false))!=0)
        {if(output.Length+n>max)throw new IOException("Engine response exceeds size limit.");output.Write(buffer,0,n);}
        return output.ToArray();
    }
    static JsonElement ParseObject(byte[] bytes)
    {using var doc=JsonDocument.Parse(bytes);if(doc.RootElement.ValueKind!=JsonValueKind.Object)throw new IOException("Expected Engine JSON object.");return doc.RootElement.Clone();}
    static string? String(JsonElement e,string k)=>e.ValueKind==JsonValueKind.Object && e.TryGetProperty(k,out var v) && v.ValueKind==JsonValueKind.String?v.GetString():null;
    async Task<JsonElement> GetJsonAsync(string path,CancellationToken ct)
    {
        using var deadline=Deadline(ct);using var req=Request(HttpMethod.Get,path);
        using var r=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,deadline.Token).ConfigureAwait(false);Check(r);
        return ParseObject(await ReadBounded(r.Content,MaxJsonBytes,deadline.Token).ConfigureAwait(false));
    }
    public Task<JsonElement> HealthAsync(CancellationToken ct=default)=>GetJsonAsync("/health",ct);
    public Task<JsonElement> ModelsAsync(CancellationToken ct=default)=>GetJsonAsync("/v1/models",ct);
    public Task<JsonElement> DefaultsAsync(CancellationToken ct=default)=>GetJsonAsync("/v1/motions/defaults",ct);
    public static Dictionary<string,object> GenerationPayload(GenerationRequest request,bool stream)
    {
        if(string.IsNullOrWhiteSpace(request.Input)||request.Input.Length>4000||string.IsNullOrWhiteSpace(request.Model)||
           !PortableMath.IsFinite(request.Duration)||request.Duration<.2f||request.Duration>60||request.Steps<1||request.Steps>10||
           request.Seed is <0 or >4294967295L)throw new ArgumentException("Invalid generation options.");
        var data=new Dictionary<string,object>{{"input",request.Input},{"model",request.Model},{"duration",request.Duration},
            {"steps",request.Steps},{"stream",stream},{"response_format","vrma"},{"low_latency",request.LowLatency}};
        if(request.InitialPose!=null)data["initialPose"]=request.InitialPose;
        if(!string.IsNullOrEmpty(request.SessionId)&&(request.InitialPose==null||request.IncludeSessionWithInitialPose)){if(!System.Text.RegularExpressions.Regex.IsMatch(request.SessionId,"^[0-9a-f]{32}$"))throw new ArgumentException("Invalid Engine session ID");data["session_id"]=request.SessionId;}
        if(!string.IsNullOrWhiteSpace(request.OutputLanguage))data["output_language"]=request.OutputLanguage;
        if(request.TargetPose!=null)data["targetPose"]=request.TargetPose;
        if(request.Waypoints!=null)data["waypoints"]=request.Waypoints;
        if(request.Segments!=null){data["segments"]=request.Segments;data["continuous"]=request.Continuous;}
        if(request.Seed.HasValue)data["seed"]=request.Seed.Value;
        if(!string.IsNullOrWhiteSpace(request.Language))data["language"]=request.Language;
        return data;
    }
    internal static byte[] ValidateVrma(byte[] data)
    {if(data.Length<20 || data.Length>MaxVrmaBytes || !(data[0]==0x67 && data[1]==0x6c && data[2]==0x54 && data[3]==0x46))throw new IOException("Invalid VRMA binary response.");return data;}
    public async Task<byte[]> GenerateAsync(GenerationRequest request,CancellationToken ct=default)
    {
        using var deadline=Deadline(ct);using var req=Request(HttpMethod.Post,"/v1/motions/generations");
        req.Content=JsonBody(GenerationPayload(request,false));
        using var r=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,deadline.Token).ConfigureAwait(false);Check(r);
        return ValidateVrma(await ReadBounded(r.Content,MaxVrmaBytes,deadline.Token).ConfigureAwait(false));
    }
    /// <summary>Receives progress and optional raw events; the host owns playback and callback thread dispatch.</summary>
    public Task<byte[]> GenerateStreamAsync(GenerationRequest request,Action<MotionStreamProgress>? progress=null,CancellationToken ct=default)
        =>GenerateStreamEventsAsync(request,j=>{progress?.Invoke(j.Progress);return Task.CompletedTask;},ct);
    public async Task<byte[]> GenerateStreamEventsAsync(GenerationRequest request,Func<GenerationEvent,Task>? onEvent=null,CancellationToken ct=default)
    {
        using var deadline=Deadline(ct);using var req=Request(HttpMethod.Post,"/v1/motions/generations");
        req.Content=JsonBody(GenerationPayload(request,true));req.Headers.Accept.ParseAdd("text/event-stream");
        using var r=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,deadline.Token).ConfigureAwait(false);Check(r);
        if(!string.Equals(r.Content.Headers.ContentType?.MediaType,"text/event-stream",StringComparison.OrdinalIgnoreCase))throw new IOException("Expected Engine SSE response.");
        using var cancelContent=deadline.Token.Register(()=>r.Content.Dispose());
        using var stream=await OpenStream(r.Content,deadline.Token).ConfigureAwait(false);
        using var cancelStream=deadline.Token.Register(()=>stream.Dispose());
        var decoder=new GenerationStream();
        await foreach(var data in SseEvents.ReadAsync(stream,deadline.Token).ConfigureAwait(false))
        {
            deadline.Token.ThrowIfCancellationRequested();var evt=decoder.Accept(data);
            if(evt!=null&&onEvent!=null)await onEvent(evt).ConfigureAwait(false);
            if(decoder.Done)break;
        }
        return decoder.Complete();
    }
    public async Task<MotionDescription> DescribeAsync(byte[] vrma,string model="mg-motionllm-m2t",string? outputLanguage=null,CancellationToken ct=default)
    {
        ValidateVrma(vrma);if(vrma.Length>MaxRecognitionBytes)throw new ArgumentException("Recognition accepts at most 16 MiB.");
        if(model is not ("mg-motionllm-m2t" or "mg-motionllm-m2dt"))throw new ArgumentException("Unknown recognition model.");
        using var deadline=Deadline(ct);using var req=Request(HttpMethod.Post,"/v1/motions/descriptions");
        var form=new MultipartFormDataContent();req.Content=form;
        var file=new ByteArrayContent(vrma);file.Headers.ContentType=new MediaTypeHeaderValue("model/gltf-binary");
        form.Add(file,"file","motion.vrma");form.Add(new StringContent(model),"model");
        if(!string.IsNullOrWhiteSpace(outputLanguage))form.Add(new StringContent(outputLanguage),"output_language");
        using var r=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,deadline.Token).ConfigureAwait(false);Check(r);
        var j=ParseObject(await ReadBounded(r.Content,MaxJsonBytes,deadline.Token).ConfigureAwait(false));
        return new MotionDescription(String(j,"text")??throw new IOException("Missing recognition text."),j);
    }
    public void Dispose()=>http.Dispose();
}

/// <summary>Bounded SSE reader; handles split UTF-8, CRLF, comments and multiline data.</summary>
public static class SseEvents
{
    public static async IAsyncEnumerable<string> ReadAsync(Stream stream,[EnumeratorCancellation] CancellationToken ct=default)
    {
        var buffer=new byte[16384];var queue=new Queue<string>();var parser=new SseParser(queue.Enqueue);int n;
        while((n=await MotionApiClient.ReadChunk(stream,buffer,ct).ConfigureAwait(false))!=0)
        {
            parser.Feed(buffer,n);
            while(queue.Count>0)yield return queue.Dequeue();
        }
        parser.Finish();
    }
}
