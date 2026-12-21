using System.Numerics;

namespace MotionAI.DotNet;

/// <summary>Rest-relative rotations in the right-handed VRM 1.0 basis, hip displacement normalized to 0.9m.</summary>
public sealed class HumanoidPose
{
    public Dictionary<string, Quaternion> Rotations { get; } = new(StringComparer.Ordinal);
    public Vector3 HipsOffset { get; set; }
    public Quaternion Rotation(string bone) => Rotations.GetValueOrDefault(bone, Quaternion.Identity);
    public static HumanoidPose Mix(HumanoidPose a, HumanoidPose b, float weight)
    {
        weight = Math.Clamp(weight,0,1);
        var pose = new HumanoidPose { HipsOffset = Vector3.Lerp(a.HipsOffset,b.HipsOffset,weight) };
        PoseInterpolation.MixRotations(a.Rotations,b.Rotations,pose.Rotations,Quaternion.Identity,weight,Quaternion.Slerp);
        return pose;
    }
}

public sealed class Track<T>(float[] times, T[] values, bool step)
{
    public float Duration => times[^1];
    public int KeyCount => times.Length;
    public bool IsStep => step;
    public float GetTime(int index) => times[index];
    public T GetValue(int index) => values[index];
    public T Sample(float time, Func<T,T,float,T> interpolate)
        => TrackSampling.Sample(times, values, step, time, interpolate);
}

public sealed class MotionClip
{
    public Dictionary<string, Track<Quaternion>> Rotations { get; } = new(StringComparer.Ordinal);
    public Track<Vector3>? Hips { get; private set; }
    public float Duration { get; private set; }
    public string Name { get; private set; } = "";
    internal Vector3 SampleHips(float time) => Hips?.Sample(time,Vector3.Lerp) ?? Vector3.Zero;
    public void SampleInto(float time, HumanoidPose pose)
    {
        pose.HipsOffset=SampleHips(time);
        pose.Rotations.Clear();
        foreach(var (name,track) in Rotations) pose.Rotations[name]=track.Sample(time,Quaternion.Slerp);
    }
    public HumanoidPose Sample(float time)
    {
        var pose=new HumanoidPose();SampleInto(time,pose);return pose;
    }
    public static MotionClip Read(string path)
    {
        using var glb=Glb.Read(path,32*1024*1024);
        return ReadGlb(glb,Path.GetFileName(path));
    }
    public static MotionClip Read(byte[] bytes, string name="generated.vrma")
    {
        using var glb=Glb.Read(bytes,32*1024*1024);
        return ReadGlb(glb,name);
    }
    static MotionClip ReadGlb(Glb glb,string nameOfClip)
    {
        var rig=Skeleton.Read(glb.Json,true);
        var mapping=rig.Bones.ToDictionary(x=>x.Value,x=>x.Key);
        var animation=glb.Json.GetProperty("animations")[0];
        var clip=new MotionClip { Name=nameOfClip };
        foreach(var channel in animation.GetProperty("channels").EnumerateArray())
        {
            var target=channel.GetProperty("target");
            if(!target.TryGetProperty("node",out var node) || !mapping.TryGetValue(node.GetInt32(),out var name)) continue;
            var kind=target.GetProperty("path").GetString();
            if(kind!="rotation" && !(kind=="translation" && name=="hips")) continue;
            var sampler=animation.GetProperty("samplers")[channel.GetProperty("sampler").GetInt32()];
            var interpolation=sampler.TryGetProperty("interpolation",out var ip)?ip.GetString():"LINEAR";
            if(interpolation!="LINEAR" && interpolation!="STEP") throw new NotSupportedException("Unsupported interpolation: "+interpolation);
            var t=glb.Accessor(sampler.GetProperty("input").GetInt32(),1);
            for(int k=0;k<t.Length;k++) if(t[k]<0 || (k>0 && t[k]<=t[k-1])) throw new FormatException("Invalid key times");
            var values=glb.Accessor(sampler.GetProperty("output").GetInt32(),kind=="rotation"?4:3);
            var rest=rig.Nodes[node.GetInt32()]; bool step=interpolation=="STEP";
            if(kind=="rotation")
            {
                if(values.Length!=4*t.Length) throw new FormatException("Rotation count mismatch");
                var keys=new Quaternion[t.Length];
                var w=rest.WorldRotation; var invL=Quaternion.Inverse(rest.LocalRotation); var invW=Quaternion.Inverse(w);
                for(int k=0;k<t.Length;k++)
                {
                    var q=JsonMath.Unit(new(values[k*4],values[k*4+1],values[k*4+2],values[k*4+3]));
                    keys[k]=JsonMath.Unit(w*invL*q*invW);
                }
                if(!clip.Rotations.TryAdd(name,new(t,keys,step))) throw new FormatException("Duplicate rotation track");
            }
            else
            {
                if(clip.Hips!=null || values.Length!=3*t.Length) throw new FormatException("Invalid hip track");
                var keys=new Vector3[t.Length]; var parent=rest.Parent<0?Matrix4x4.Identity:rig.Nodes[rest.Parent].World;
                for(int k=0;k<t.Length;k++) keys[k]=Vector3.TransformNormal(new Vector3(values[k*3],values[k*3+1],values[k*3+2])-rest.LocalPosition,parent)*(.9f/rig.HipHeight);
                clip.Hips=new(t,keys,step);
            }
            clip.Duration=Math.Max(clip.Duration,t[^1]);
        }
        if(clip.Rotations.Count==0 && clip.Hips==null) throw new FormatException("No supported body tracks");
        return clip;
    }
}

public static class HumanoidBones
{
    public static IReadOnlyDictionary<string,string> Parents { get; } = Build();
    static Dictionary<string,string> Build()
    {
        var p=new Dictionary<string,string>();
        void Chain(params string[] n){for(int i=1;i<n.Length;i++) p[n[i]]=n[i-1];}
        Chain("hips","spine","chest","upperChest","neck","head","jaw");
        foreach(var s in new[]{"left","right"})
        {
            Chain("upperChest",s+"Shoulder",s+"UpperArm",s+"LowerArm",s+"Hand");
            Chain("hips",s+"UpperLeg",s+"LowerLeg",s+"Foot",s+"Toes");
            Chain("head",s+"Eye"); Chain(s+"Hand",s+"ThumbMetacarpal",s+"ThumbProximal",s+"ThumbDistal");
            foreach(var f in new[]{"Index","Middle","Ring","Little"}) Chain(s+"Hand",s+f+"Proximal",s+f+"Intermediate",s+f+"Distal");
        }
        return p;
    }
    static readonly Func<Quaternion,Quaternion,Quaternion> Multiply=(a,b)=>a*b;
    /// <summary>Fold missing ancestors into a rotation, using the adapter's native quaternion operations.
    /// The presence flag distinguishes absent tracks from explicitly authored identity rotations.</summary>
    public static T Fold<T,TBinding>(IReadOnlyDictionary<string,T> rotations,string name,
        IReadOnlyDictionary<string,TBinding> available,IReadOnlyDictionary<string,string> parents,
        T identity,Func<T,T,T> multiply,out bool hasRotation)
    {
        hasRotation=rotations.TryGetValue(name,out var value);
        T q=hasRotation?value!:identity;
        while(parents.TryGetValue(name,out var parent)&&!available.ContainsKey(parent))
        {
            bool found=rotations.TryGetValue(parent,out var ancestor);
            hasRotation|=found;
            q=multiply(found?ancestor!:identity,q);
            name=parent;
        }
        return q;
    }
    public static Quaternion Fold(HumanoidPose p,string name,IReadOnlyDictionary<string,int> available)
    {
        return Quaternion.Normalize(Fold(p.Rotations,name,available,Parents,Quaternion.Identity,Multiply,out _));
    }
}

/// <summary>Local clip playback; all methods are called on the application thread.</summary>
public sealed class MotionPlayer
{
    public MotionClip? Clip { get; private set; }
    public float Time { get; private set; }
    public bool Playing { get; private set; }
    public bool CompletedNaturally { get; private set; }
    public bool Loop { get; set; } = true;
    public float Speed { get; set; } = 1;
    public bool RootMotion { get; set; }
    public HumanoidPose Current { get; private set; } = new();
    public Vector3 Travel { get; private set; }
    HumanoidPose from=new(); float fadeDuration,fadeTime;
    StreamingMotion? streaming;
    bool streamingComplete;
    public void PlayStreaming(StreamingMotion source,float fade=.3f)
    {
        if(source.Frames<2)throw new ArgumentException("Streaming motion needs at least two frames");
        streaming=source;streamingComplete=false;Clip=null;Time=0;from=Current;fadeTime=0;fadeDuration=Math.Max(0,fade);CompletedNaturally=false;Playing=true;Loop=false;
        if(fadeDuration==0)Current=source.Sample(0);
    }
    public void CompleteStreaming(){if(streaming==null)throw new InvalidOperationException("No streaming motion");streamingComplete=true;}
    void UpdateStreaming(float dt)
    {
        var source=streaming!;
        float next=PlaybackTiming.AdvanceClamped(Time,source.Duration,dt,Math.Clamp(Speed,0,4));
        var target=source.Sample(next);
        if(RootMotion){var delta=target.HipsOffset-source.SampleHips(Time);Travel+=new Vector3(delta.X,0,delta.Z);}
        Time=next;fadeTime+=dt;Current=fadeDuration>0&&fadeTime<fadeDuration?HumanoidPose.Mix(from,target,fadeTime/fadeDuration):target;
        if(streamingComplete&&PlaybackTiming.AtEnd(Time,source.Duration)){Playing=false;CompletedNaturally=true;}
    }
    public void Play(MotionClip clip,float fade=.3f)
    {
        streaming=null;streamingComplete=false;Clip=clip; Time=0; from=Current; fadeTime=0; fadeDuration=Math.Max(0,fade); CompletedNaturally=false; Playing=true;
        if(fadeDuration==0) Current=clip.Sample(0);
    }
    public void Pause(){if(Playing)CompletedNaturally=false;Playing=false;}
    public void Resume(){if(streaming!=null){if(!streamingComplete||Time<streaming.Duration)Playing=true;return;}if(Clip!=null){if(Time>=Clip.Duration) Play(Clip,0);else Playing=true;}}
    public void Stop(){streaming=null;streamingComplete=false;Playing=false;CompletedNaturally=false;Clip=null;Time=0;Current=new();Travel=Vector3.Zero;}
    public void Seek(float time){if(Clip==null)return; CompletedNaturally=false; Time=Math.Clamp(time,0,Clip.Duration);fadeTime=fadeDuration;Current=Clip.Sample(Time);}
    public void Update(float dt)
    {
        if(!Playing || !PortableMath.IsFinite(dt) || dt<=0)return;
        if(streaming!=null){UpdateStreaming(dt);return;}
        if(Clip==null)return;
        var clip=Clip; float advance=dt*Math.Clamp(Speed,0,4); float next=Time+advance; int cycles=0;
        if(Loop && clip.Duration>0) next=PlaybackTiming.AdvanceLooping(Time,clip.Duration,advance,out cycles);
        else if(PlaybackTiming.AtEnd(next,clip.Duration)){next=clip.Duration;Playing=false;CompletedNaturally=Time<clip.Duration||clip.Duration<=0;}
        var target=clip.Sample(next);
        if(RootMotion)
        {
            var delta=target.HipsOffset-clip.SampleHips(Time);
            if(cycles>0)delta+=cycles*(clip.SampleHips(clip.Duration)-clip.SampleHips(0));
            Travel+=new Vector3(delta.X,0,delta.Z);
        }
        Time=next;fadeTime+=dt;
        Current=fadeDuration>0 && fadeTime<fadeDuration?HumanoidPose.Mix(from,target,fadeTime/fadeDuration):target;
    }
}
