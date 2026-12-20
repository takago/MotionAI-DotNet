using System.Text.Json;
using MotionAI.DotNet.UChat;

namespace MotionAI.DotNet.Avatar;

public sealed class AvatarSettings
{
    public EngineConnectionSettings Motion {get;set;}=new();
    public UChatSettings Chat {get;set;}=new();
    public static AvatarSettings Read(Stream input)
    {
        using var bytes=new MemoryStream();var buffer=new byte[4096];int n;
        while((n=input.Read(buffer,0,buffer.Length))>0){if(bytes.Length+n>65536)throw new FormatException("Avatar settings too large");bytes.Write(buffer,0,n);}
        var result=JsonSerializer.Deserialize<AvatarSettings>(bytes.ToArray(),new JsonSerializerOptions{PropertyNameCaseInsensitive=true})??throw new FormatException("Invalid avatar settings");
        if(result.Motion==null||result.Chat==null)throw new FormatException("Motion and chat settings required");
        result.Motion.ApiKey=Environment.GetEnvironmentVariable("MOTION_API_KEY")??result.Motion.ApiKey;
        result.Motion.BaseUrl=Environment.GetEnvironmentVariable("MOTION_API_BASE_URL")??result.Motion.BaseUrl;
        result.Chat.ApiKey=Environment.GetEnvironmentVariable("UCHAT_API_KEY")??result.Chat.ApiKey;
        result.Chat.Url=Environment.GetEnvironmentVariable("UCHAT_URL")??result.Chat.Url;
        result.Chat.Model=Environment.GetEnvironmentVariable("UCHAT_MODEL")??result.Chat.Model;
        result.Motion.Validate();result.Chat.Endpoint();return result;
    }
}
