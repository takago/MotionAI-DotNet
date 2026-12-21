using System.Text.Json;
using System.Text.Json.Nodes;
using MotionAI.DotNet;
using MotionAI.DotNet.UChat;

namespace MotionAI.StereoKit.Demo;

internal static class EngineSettings
{
    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy=JsonNamingPolicy.CamelCase, WriteIndented=true };
    static string? Key(JsonObject doc,string name)=>doc.Select(p=>p.Key).FirstOrDefault(k=>string.Equals(k,name,StringComparison.OrdinalIgnoreCase));
    static JsonObject ReadObject(string file)
    {
        if(new FileInfo(file).Length>EngineConnectionSettings.MaxBytes)throw new FormatException("Settings too large");
        return JsonNode.Parse(File.ReadAllText(file)) as JsonObject ?? throw new FormatException("Expected settings object");
    }
    public static void Save(EngineConnectionSettings settings,string? path)
    {
        string file=Path.GetFullPath(path??Environment.GetEnvironmentVariable("MOTIONAI_SETTINGS")??"settings.json");
        settings.Validate();
        JsonObject? doc=File.Exists(file)?ReadObject(file):null;
        var motionKey=doc==null?null:Key(doc,"motion");
        bool unified=motionKey!=null||string.Equals(Path.GetFileName(file),"settings.json",StringComparison.OrdinalIgnoreCase)||string.Equals(Path.GetFileName(file),"avatar.json",StringComparison.OrdinalIgnoreCase)||(!File.Exists(file)&&!string.Equals(Path.GetFileName(file),"engine.json",StringComparison.OrdinalIgnoreCase));
        byte[] bytes;
        if(unified)
        {
            if(doc==null)
            {
                var old=Path.Combine(Path.GetDirectoryName(file)!,"avatar.json");
                doc=File.Exists(old)&&old!=file?ReadObject(old):new JsonObject();
                motionKey=Key(doc,"motion");
            }
            if(motionKey==null && doc.Count!=0 && Key(doc,"baseUrl")!=null)throw new FormatException("Flat settings: migrate first");
            if(motionKey!=null&&doc[motionKey] is not JsonObject)throw new FormatException("Invalid motion section");
            var motion=motionKey!=null?(JsonObject)doc[motionKey]!:new JsonObject();
            var next=JsonSerializer.SerializeToNode(settings,Json)!.AsObject();
            foreach(var p in next)motion[Key(motion,p.Key)??p.Key]=p.Value?.DeepClone();
            if(motionKey==null)doc["motion"]=motion;
            if(Key(doc,"chat")==null)doc["chat"]=JsonSerializer.SerializeToNode(new UChatSettings(),Json);
            bytes=JsonSerializer.SerializeToUtf8Bytes(doc,Json);
        }
        else bytes=settings.Encode();
        if(bytes.Length>EngineConnectionSettings.MaxBytes){Array.Clear(bytes);throw new FormatException("Settings too large");}
        string tmp=file+"."+Guid.NewGuid().ToString("N")+".tmp";
        try
        {
            var options=new FileStreamOptions {Mode=FileMode.CreateNew,Access=FileAccess.Write};
            if(!OperatingSystem.IsWindows()&&!OperatingSystem.IsAndroid())options.UnixCreateMode=UnixFileMode.UserRead|UnixFileMode.UserWrite;
            using(var output=new FileStream(tmp,options)){output.Write(bytes);output.Flush(true);}
            File.Move(tmp,file,true);
        }
        finally{Array.Clear(bytes);if(File.Exists(tmp))File.Delete(tmp);}
    }
    public static EngineConnectionSettings Load(string? path)
    {
        var file=path??Environment.GetEnvironmentVariable("MOTIONAI_SETTINGS")??"settings.json";
        if(!File.Exists(file)&&(path==null||path=="settings.json")&&Environment.GetEnvironmentVariable("MOTIONAI_SETTINGS")==null&&File.Exists("engine.json"))file="engine.json";
        var settings=new EngineConnectionSettings();
        if(File.Exists(file)){using var input=File.OpenRead(file);settings=EngineConnectionSettings.Read(input,requireBaseUrl:false);}
        settings.BaseUrl=Environment.GetEnvironmentVariable("MOTION_API_BASE_URL")??settings.BaseUrl;
        settings.ApiKey=Environment.GetEnvironmentVariable("MOTION_API_KEY")??settings.ApiKey;
        settings.Validate();return settings;
    }
}
