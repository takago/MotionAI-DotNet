using System.Text.Json;
using MotionAI.DotNet.UChat;
using MotionAI.DotNet.LLM;

namespace MotionAI.DotNet.Avatar;

public sealed class AvatarSettings
{
    public EngineConnectionSettings Motion {get;set;}=new();
    public UChatSettings Chat {get;set;}=new();
    public LlmSettings Llm {get;set;}=new();
    public SpeechMotionSettings SpeechMotion {get;set;}=new();
    public PerformanceSettings Performance {get;set;}=new();
    public static AvatarSettings Read(Stream input)=>Read(input,true);
    public static AvatarSettings Read(Stream input,bool requireChat)
    {
        using var bytes=new MemoryStream();var buffer=new byte[4096];int n;
        while((n=input.Read(buffer,0,buffer.Length))>0){if(bytes.Length+n>65536)throw new FormatException("Avatar settings too large");bytes.Write(buffer,0,n);}
        var result=JsonSerializer.Deserialize<AvatarSettings>(bytes.ToArray(),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??throw new FormatException("Invalid avatar settings");
        if(result.Motion==null||result.Chat==null||result.Llm==null||result.SpeechMotion==null||result.Performance==null)throw new FormatException("Motion and chat settings required");
        result.Motion.ApiKey=Environment.GetEnvironmentVariable("MOTION_API_KEY")??result.Motion.ApiKey;
        result.Motion.BaseUrl=Environment.GetEnvironmentVariable("MOTION_API_BASE_URL")??result.Motion.BaseUrl;
        result.Chat.ApiKey=Environment.GetEnvironmentVariable("UCHAT_API_KEY")??result.Chat.ApiKey;
        result.Chat.Url=Environment.GetEnvironmentVariable("UCHAT_URL")??result.Chat.Url;
        result.Chat.Model=Environment.GetEnvironmentVariable("UCHAT_MODEL")??result.Chat.Model;
        result.Llm.ApiKey=Environment.GetEnvironmentVariable("MOTIONAI_LLM_API_KEY")??result.Llm.ApiKey;
        result.Llm.BaseUrl=Environment.GetEnvironmentVariable("MOTIONAI_LLM_BASE_URL")??result.Llm.BaseUrl;
        result.Llm.Model=Environment.GetEnvironmentVariable("MOTIONAI_LLM_MODEL")??result.Llm.Model;
        result.Motion.Validate();if(requireChat)result.Chat.Endpoint();result.SpeechMotion.Validate();result.Performance.Validate();result.Llm.Validate();return result;
    }
}
