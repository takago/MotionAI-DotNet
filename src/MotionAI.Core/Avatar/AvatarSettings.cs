using System.Text.Json;
using VoiceEngine.Core.Realtime;
using MotionAI.Core.LLM;

namespace MotionAI.Core.Avatar;

public sealed class AvatarSettings
{
    public EngineConnectionSettings Motion {get;set;}=new();
    public RealtimeSettings Chat {get;set;}=new();
    public LlmSettings Llm {get;set;}=new();
    public PerformanceSettings Performance {get;set;}=new();
    public static AvatarSettings Read(Stream input)=>Read(input,true);
    public static AvatarSettings Read(Stream input,bool requireChat)
    {
        var result = SettingsJson.Read(input, root =>
        {
            _ = SettingsJson.Section(root, "motion");
            if (requireChat) _ = SettingsJson.Section(root, "chat");
            return root.Deserialize<AvatarSettings>(SettingsJson.Options) ?? throw new FormatException("Invalid avatar settings");
        });
        if(result.Motion==null||result.Chat==null||result.Llm==null||result.Performance==null)throw new FormatException("Invalid avatar settings section");
        result.Motion.ApplyEnvironment();
        var chatUrl=Environment.GetEnvironmentVariable("UCHAT_URL");
        if(!string.IsNullOrWhiteSpace(chatUrl)&&chatUrl!=result.Chat.Url)
        {result.Chat.Url=chatUrl;result.Chat.ApiKey="";result.Chat.AllowInsecureRemoteWs=false;result.Chat.SkipTlsVerification=false;}
        result.Chat.ApiKey=Environment.GetEnvironmentVariable("UCHAT_API_KEY")??result.Chat.ApiKey;
        result.Chat.Model=Environment.GetEnvironmentVariable("UCHAT_MODEL")??result.Chat.Model;
        var llmUrl=Environment.GetEnvironmentVariable("MOTIONAI_LLM_BASE_URL");
        if(!string.IsNullOrWhiteSpace(llmUrl)&&llmUrl!=result.Llm.BaseUrl)
        {result.Llm.BaseUrl=llmUrl;result.Llm.ApiKey="";result.Llm.AllowInsecureRemoteHttp=false;}
        result.Llm.ApiKey=Environment.GetEnvironmentVariable("MOTIONAI_LLM_API_KEY")??result.Llm.ApiKey;
        result.Llm.Model=Environment.GetEnvironmentVariable("MOTIONAI_LLM_MODEL")??result.Llm.Model;
        if(requireChat)result.Chat.Endpoint();result.Performance.Validate();result.Llm.Validate();return result;
    }
}
