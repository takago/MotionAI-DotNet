using System.Numerics;
using System.Text.Json;

namespace MotionAI.DotNet;

/// <summary>Write normalized rest-relative motion to a self-contained VRMA 1.0 GLB.</summary>
public static class VrmaWriter
{
    public static IReadOnlyList<string> Body {get;}=Array.AsReadOnly("hips spine chest upperChest neck head leftShoulder leftUpperArm leftLowerArm leftHand rightShoulder rightUpperArm rightLowerArm rightHand leftUpperLeg leftLowerLeg leftFoot rightUpperLeg rightLowerLeg rightFoot".Split(' '));
    static Dictionary<string,object> Obj(params (string Key,object Value)[] fields)=>fields.ToDictionary(f=>f.Key,f=>f.Value,StringComparer.Ordinal);
    static Vector3 Offset(string name)
    {
        switch(name){case "hips":return new(0,.9f,0);case "spine":case "chest":case "upperChest":return new(0,.1f,0);case "neck":return new(0,.14f,0);case "head":return new(0,.12f,0);}
        float x=name.StartsWith("left",StringComparison.Ordinal)?1:-1;
        if(name.EndsWith("Shoulder",StringComparison.Ordinal))return new(.10f*x,.08f,0);
        if(name.EndsWith("UpperArm",StringComparison.Ordinal))return new(.12f*x,0,0);
        if(name.EndsWith("LowerArm",StringComparison.Ordinal))return new(.27f*x,0,0);
        if(name.EndsWith("Hand",StringComparison.Ordinal))return new(.24f*x,0,0);
        if(name.EndsWith("UpperLeg",StringComparison.Ordinal))return new(.09f*x,-.06f,0);
        return new(0,-.42f,0);
    }
    public static byte[] Write(IReadOnlyDictionary<string,Track<Quaternion>> rotations,Track<Vector3>? hips)
    {
        var nodes=new List<Dictionary<string,object>>();var map=new Dictionary<string,object>();var indexes=new Dictionary<string,int>();
        foreach(var name in Body){int i=nodes.Count;indexes[name]=i;nodes.Add(Obj(("name",name),("translation",PoseWire.Vec(Offset(name)))));map[name]=Obj(("node",i));}
        foreach(var name in Body)if(HumanoidBones.Parents.TryGetValue(name,out var parent)&&indexes.TryGetValue(parent,out int pi))
        {
            if(!nodes[pi].TryGetValue("children",out var children))nodes[pi]["children"]=children=new List<int>();
            ((List<int>)children).Add(indexes[name]);
        }
        var views=new List<object>();var access=new List<object>();var samplers=new List<object>();var channels=new List<object>();
        using var ms=new MemoryStream();using var bw=new BinaryWriter(ms);
        int Add(float[] values,int width)
        {
            if(values.Length==0||values.Length%width!=0||values.Length/width>500000||ms.Length+4L*values.Length>32*1024*1024)throw new FormatException("Invalid VRMA accessor size");
            int off=(int)ms.Position;
            foreach(float v in values){if(!PortableMath.IsFinite(v))throw new FormatException("Invalid accessor value");bw.Write(v);}
            int vi=views.Count;views.Add(Obj(("buffer",0),("byteOffset",off),("byteLength",values.Length*4)));
            int ai=access.Count;var a=Obj(("bufferView",vi),("componentType",5126),("count",values.Length/width),("type",width==1?"SCALAR":width==3?"VEC3":"VEC4"));
            if(width==1){a["min"]=new[]{values.Min()};a["max"]=new[]{values.Max()};}access.Add(a);return ai;
        }
        void Channel<T>(string name,string path,Track<T> track,int width,Func<T,float[]> flatten)
        {
            if(track.KeyCount==0)return;
            var t=new float[track.KeyCount];var values=new float[checked(t.Length*width)];
            for(int i=0;i<t.Length;i++)
            {
                t[i]=track.GetTime(i);if(!PortableMath.IsFinite(t[i])||t[i]<0||(i>0&&t[i]<=t[i-1]))throw new FormatException("Invalid key times");
                var row=flatten(track.GetValue(i));Array.Copy(row,0,values,i*width,width);
            }
            int si=samplers.Count;samplers.Add(Obj(("input",Add(t,1)),("output",Add(values,width)),("interpolation",track.IsStep?"STEP":"LINEAR")));
            channels.Add(Obj(("sampler",si),("target",Obj(("node",indexes[name]),("path",path)))));
        }
        foreach(var pair in rotations)if(indexes.ContainsKey(pair.Key))Channel(pair.Key,"rotation",pair.Value,4,q=>{q=JsonMath.Unit(q);return new[]{q.X,q.Y,q.Z,q.W};});
        if(hips!=null)Channel("hips","translation",hips,3,p=>PoseWire.Vec(p+new Vector3(0,.9f,0)));
        if(channels.Count==0)throw new FormatException("Empty motion");
        var g=Obj(("asset",Obj(("version","2.0"),("generator","MotionAI-DotNet"))),("extensionsUsed",new[]{"VRMC_vrm_animation"}),
            ("extensions",Obj(("VRMC_vrm_animation",Obj(("specVersion","1.0"),("humanoid",Obj(("humanBones",map))))))),
            ("scene",0),("scenes",new[]{Obj(("nodes",new[]{0}))}),("nodes",nodes),("buffers",new[]{Obj(("byteLength",(int)ms.Length))}),
            ("bufferViews",views),("accessors",access),("animations",new[]{Obj(("samplers",samplers),("channels",channels))}));
        var json=JsonSerializer.SerializeToUtf8Bytes(g);int pad=(4-json.Length%4)%4;var binary=ms.ToArray();
        int length=checked(28+json.Length+pad+binary.Length);if(length>32*1024*1024)throw new FormatException("VRMA too large");
        using var output=new MemoryStream();using var w=new BinaryWriter(output);w.Write(0x46546c67u);w.Write(2u);w.Write((uint)length);w.Write((uint)(json.Length+pad));w.Write(0x4e4f534au);w.Write(json);for(int i=0;i<pad;i++)w.Write((byte)32);w.Write((uint)binary.Length);w.Write(0x004e4942u);w.Write(binary);return output.ToArray();
    }
    public static byte[] WritePose(HumanoidPose pose,float duration=1)
    {
        if(!PortableMath.IsFinite(duration)||duration<=0)throw new ArgumentException("Invalid pose duration");
        var times=new[]{0f,duration};var rotations=Body.ToDictionary(n=>n,n=>new Track<Quaternion>(times,new[]{pose.Rotation(n),pose.Rotation(n)},false));
        return Write(rotations,new Track<Vector3>(times,new[]{pose.HipsOffset,pose.HipsOffset},false));
    }
}
