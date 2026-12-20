using System.Numerics;
using System.Text.Json;

namespace MotionAI.DotNet;

public sealed record MotionChunk(float[] Times, Vector3[] Hips, Dictionary<string,Quaternion[]> Rotations);
/// <summary>Validate an entire ARDY chunk before committing sequence state; canonical VRM right-handed basis.</summary>
public sealed class MotionChunks
{
    int total,index; float previous=-1;
    HashSet<string>? bones;
    public int Frames {get;private set;}
    public void Begin(JsonElement meta)
    {
        if(total!=0)throw new FormatException("Duplicate stream metadata");
        if(!meta.TryGetProperty("numFrames",out var count)||count.ValueKind!=JsonValueKind.Number||!count.TryGetInt32(out int n)||n<1||n>7200||!meta.TryGetProperty("fps",out var f)||f.ValueKind!=JsonValueKind.Number||!f.TryGetSingle(out float fps)||!(fps>=1&&fps<=120))throw new FormatException("Invalid stream metadata");
        total=n;
    }
    static Vector3 Vector(JsonElement token)
    {
        if(token.ValueKind!=JsonValueKind.Array||token.GetArrayLength()!=3)throw new FormatException("Invalid motion vector");
        static float Component(JsonElement value)
        {
            if(value.ValueKind!=JsonValueKind.Number||!value.TryGetSingle(out float x)||!(Math.Abs(x)<1e5f))throw new FormatException("Invalid motion vector");
            return x;
        }
        return new(Component(token[0]),Component(token[1]),Component(token[2]));
    }
    static Quaternion Euler(Vector3 v)
    {
        const float d=MathF.PI/180;
        return Quaternion.Normalize(Quaternion.CreateFromAxisAngle(Vector3.UnitX,v.X*d)*Quaternion.CreateFromAxisAngle(Vector3.UnitY,v.Y*d)*Quaternion.CreateFromAxisAngle(Vector3.UnitZ,v.Z*d));
    }
    public MotionChunk Append(JsonElement chunk)
    {
        try
        {
            if(total==0||chunk.GetProperty("index").GetInt32()!=index||chunk.GetProperty("startFrame").GetInt32()!=Frames)throw new FormatException("Unexpected chunk order");
            var hips=chunk.GetProperty("hips");var tracks=chunk.GetProperty("tracks");int n=hips.GetArrayLength();
            if(n<1||n>240||Frames+n>total||tracks.ValueKind!=JsonValueKind.Object)throw new FormatException("Invalid stream chunk size");
            var names=new HashSet<string>(StringComparer.Ordinal);foreach(var kv in tracks.EnumerateObject())if(!names.Add(kv.Name))throw new FormatException("Duplicate bone track");
            if(names.Count<1||names.Count>80||bones!=null&&!bones.SetEquals(names))throw new FormatException("Inconsistent motion skeleton");
            var ts=new float[n];var ps=new Vector3[n];float last=previous;
            for(int i=0;i<n;i++){var h=hips[i];ts[i]=h.GetProperty("t").GetSingle();if(!(ts[i]>=0&&ts[i]<=3600&&ts[i]>last))throw new FormatException("Non-increasing stream time");last=ts[i];ps[i]=Vector(h.GetProperty("p"));}
            var qs=new Dictionary<string,Quaternion[]>();foreach(var kv in tracks.EnumerateObject())
            {if(kv.Value.ValueKind!=JsonValueKind.Array||kv.Value.GetArrayLength()!=n)throw new FormatException("Inconsistent motion tracks");var q=new Quaternion[n];for(int i=0;i<n;i++)q[i]=Euler(Vector(kv.Value[i].GetProperty("r")));if(kv.Name=="hips"||HumanoidBones.Parents.ContainsKey(kv.Name))qs.Add(kv.Name,q);}
            if(qs.Count==0)throw new FormatException("No supported humanoid tracks");
            bones=names;Frames+=n;index++;previous=last;return new MotionChunk(ts,ps,qs);
        }
        catch(Exception e) when(e is InvalidOperationException or KeyNotFoundException or OverflowException){throw new FormatException("Invalid motion chunk",e);}
    }
    public void Complete(){if(total==0||Frames!=total)throw new FormatException("Incomplete motion stream");}
}
