using System.Numerics;
using System.Text.Json;

namespace MotionAI.DotNet;

/// <summary>Append-only canonical motion source for progressive playback; called on the host frame thread.</summary>
public sealed class StreamingMotion
{
    readonly MotionChunks decoder=new();
    readonly List<float> times=new();
    readonly List<Vector3> hips=new();
    readonly Dictionary<string,List<Quaternion>> rotations=new(StringComparer.Ordinal);
    public int Frames=>decoder.Frames;
    public float Duration=>times.Count==0?0:times[times.Count-1];
    public void Begin(JsonElement meta)=>decoder.Begin(meta);
    public void Append(JsonElement json)
    {
        var chunk=decoder.Append(json);
        times.AddRange(chunk.Times);hips.AddRange(chunk.Hips);
        foreach(var pair in chunk.Rotations)
        {
            if(!rotations.TryGetValue(pair.Key,out var values))rotations.Add(pair.Key,values=new List<Quaternion>());
            values.AddRange(pair.Value);
        }
    }
    public void Complete()=>decoder.Complete();
    public Vector3 SampleHips(float time) => TrackSampling.Sample(times,hips,false,time,Vector3.Lerp);
    public void SampleInto(float time, HumanoidPose pose)
    {
        if(times.Count==0)throw new InvalidOperationException("No motion frames");
        pose.HipsOffset=SampleHips(time);
        pose.Rotations.Clear();
        foreach(var pair in rotations)pose.Rotations[pair.Key]=TrackSampling.Sample(times,pair.Value,false,time,Quaternion.Slerp);
    }
    public HumanoidPose Sample(float time)
    {
        var pose=new HumanoidPose();SampleInto(time,pose);return pose;
    }
}
