namespace MotionAI.DotNet.LLM;

public sealed class LlmSettings
{
    public bool Enabled {get;set;}
    public string BaseUrl {get;set;}="https://localhost:18765/v1";
    public string ApiKey {get;set;}="";
    public string Model {get;set;}="";
    public string ReasoningEffort {get;set;}="auto";
    public int Timeout {get;set;}=10;
    public bool AllowInsecureRemoteHttp {get;set;}
    public void Validate(bool httpsOnly=false)
    {
        if(!Enabled)return;
        if(string.IsNullOrWhiteSpace(Model)||Model.Length>512||ApiKey==null||ApiKey.Length>8192||ApiKey.Any(char.IsControl))throw new FormatException("Invalid analysis model or key");
        if(Timeout<1||Timeout>120||ReasoningEffort is not ("auto" or "none" or "minimal" or "low" or "medium" or "high" or "xhigh"))throw new FormatException("Invalid analysis timeout or reasoning effort");
        _=Endpoint(httpsOnly);
    }
    public Uri Endpoint(bool httpsOnly=false)
    {
        if(!Uri.TryCreate(BaseUrl,UriKind.Absolute,out var uri)||string.IsNullOrEmpty(uri.Host)||uri.UserInfo.Length!=0||uri.Query.Length!=0||uri.Fragment.Length!=0||
            (uri.Scheme!="https"&&(uri.Scheme!="http"||httpsOnly||(!uri.IsLoopback&&!AllowInsecureRemoteHttp)))||
            (httpsOnly&&uri.IsLoopback))throw new FormatException("Invalid analysis API URL");
        return new Uri(uri.AbsoluteUri.TrimEnd('/')+"/chat/completions");
    }
}
