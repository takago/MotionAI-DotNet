using System.Text.Json;

namespace MotionAI.DotNet.Avatar;

/// <summary>Local presentation only; never reads or writes service credentials.</summary>
public sealed class AvatarViewSettings
{
    public float KeyLight { get; set; } = .8f;
    public float Ambient { get; set; } = .35f;
    public float Distance { get; set; } = 3.2f;
    public float Height { get; set; } = 1.2f;
    public float Yaw { get; set; } = 0;
    public bool ShowGrid { get; set; } = true;
    // Full width in meters, not radius; keep choices consistent across renderers.
    public int GridSize { get; set; } = 20;
    public static AvatarViewSettings Defaults(bool stereoKit=false) => stereoKit
        ? new AvatarViewSettings { Distance=2.5f, Height=1.4f } : new AvatarViewSettings();
    static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy=JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive=true, WriteIndented=true };
    public static string PathFor(string config) => Path.ChangeExtension(Path.GetFullPath(config), ".view.json");
    static float Bound(float value,float min,float max,float fallback) => float.IsNaN(value)||float.IsInfinity(value)?fallback:Math.Clamp(value,min,max);
    public void Normalize()
    {
        KeyLight=Bound(KeyLight,0,2,.8f); Ambient=Bound(Ambient,0,1,.35f);
        Distance=Bound(Distance,.7f,6,3.2f); Height=Bound(Height,0,2.5f,1.2f); Yaw=Bound(Yaw,-180,180,0);
        GridSize=AvatarFloorGrid.NormalizeSize(GridSize);
    }
    public static AvatarViewSettings Load(string config,bool stereoKit,out string warning)
    {
        warning="";
        try {
            string path=PathFor(config);
            if(!File.Exists(path))return Defaults(stereoKit);
            using var f=File.OpenRead(path);
            if(f.Length>8192)throw new FormatException("View settings too large");
            var result=JsonSerializer.Deserialize<AvatarViewSettings>(f,Options)??throw new FormatException("Invalid view settings");
            result.Normalize();return result;
        } catch(Exception e) { warning="View settings: "+e.GetType().Name+"; defaults used";return Defaults(stereoKit); }
    }
    public void Save(string config)
    {
        Normalize();string path=PathFor(config);
        if(string.Equals(path,Path.GetFullPath(config),StringComparison.OrdinalIgnoreCase))throw new IOException("View path equals connection config");
        // Write a new temporary file, then atomically replace the old settings.
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) { JsonSerializer.Serialize(f,this,Options);f.Flush(); }
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        } finally { if(File.Exists(tmp))File.Delete(tmp); }
    }
}

/// <summary>Renderer-neutral, meter-scale XZ floor reference. Lines are stage-local, never pose-relative.</summary>
public static class AvatarFloorGrid
{
    public static int NormalizeSize(int size) => size<=10?10:size<=20?20:40;
    public static int NextSize(int size) => NormalizeSize(size) switch {10=>20,20=>40,_=>10};
    public readonly struct Line
    {
        public readonly float X1,Z1,X2,Z2;
        public readonly int Kind;
        public Line(float x1,float z1,float x2,float z2,int kind)
        {X1=x1;Z1=z1;X2=x2;Z2=z2;Kind=kind;}
    }
    public static byte Gray(int kind) => kind==2?(byte)150:kind==1?(byte)115:(byte)84;
    public static float Width(int kind) => kind==2?.014f:kind==1?.010f:.006f;
    public static Line[] Build(int size)
    {
        int half=NormalizeSize(size)/2;
        var lines=new Line[(2*half+1)*2];int n=0;
        for(int i=-half;i<=half;i++){
            int kind=i==0?2:i%5==0?1:0;
            lines[n++]=new Line(-half,i,half,i,kind);
            lines[n++]=new Line(i,-half,i,half,kind);
        }
        return lines;
    }
}
