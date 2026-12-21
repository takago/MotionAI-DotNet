using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace MotionAI.DotNet.LLM;

/// <summary>Small OpenAI-compatible text client; no renderer or Realtime dependency.</summary>
public sealed class LlmClient : IDisposable
{
    readonly LlmSettings settings;
    readonly HttpClient http;
    public LlmClient(LlmSettings settings,HttpMessageHandler? handler=null)
    {
        this.settings=settings;settings.Validate();
        http=new HttpClient(handler??new HttpClientHandler{AllowAutoRedirect=false}){Timeout=System.Threading.Timeout.InfiniteTimeSpan};
    }
    public async Task<string> CompleteAsync(string system,string input,CancellationToken ct)
    {
        if(!settings.Enabled)throw new InvalidOperationException("Analysis LLM disabled");
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(settings.Timeout));var token=deadline.Token;
        var body=new Dictionary<string,object>{["model"]=settings.Model,["stream"]=false,["messages"]=new[]{new{role="system",content=system},new{role="user",content=input}}};
        if(settings.ReasoningEffort!="auto")body["reasoning_effort"]=settings.ReasoningEffort;
        using var req=new HttpRequestMessage(HttpMethod.Post,settings.Endpoint());
        if(settings.ApiKey.Length!=0)req.Headers.Authorization=new AuthenticationHeaderValue("Bearer",settings.ApiKey);
        req.Content=new StringContent(JsonSerializer.Serialize(body),Encoding.UTF8,"application/json");
        using var response=await http.SendAsync(req,HttpCompletionOption.ResponseHeadersRead,token).ConfigureAwait(false);
        if(!response.IsSuccessStatusCode)throw new HttpRequestException("Analysis HTTP "+(int)response.StatusCode);
        const int max=1024*1024;
        if(response.Content.Headers.ContentLength>max)throw new IOException("Analysis response too large");
        using var stream=await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
        using var bytes=new MemoryStream();var buffer=new byte[8192];int n;
        while((n=await stream.ReadAsync(buffer,0,buffer.Length,token).ConfigureAwait(false))>0){if(bytes.Length+n>max)throw new IOException("Analysis response too large");bytes.Write(buffer,0,n);}
        token.ThrowIfCancellationRequested();
        using var doc=JsonDocument.Parse(bytes.ToArray());
        return doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()??"";
    }
    public void Dispose()=>http.Dispose();
}
