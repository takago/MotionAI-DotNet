namespace MotionAI.DotNet;

/// <summary>Shared sparse-rotation blending; the rendering adapter supplies its native quaternion interpolation.</summary>
public static class PoseInterpolation
{
    public static void MixRotations<T>(IReadOnlyDictionary<string,T> a,IReadOnlyDictionary<string,T> b,IDictionary<string,T> target,T identity,float weight,Func<T,T,float,T> interpolate)
    {
        weight=Math.Clamp(weight,0,1);
        foreach(var pair in a)target[pair.Key]=interpolate(pair.Value,b.TryGetValue(pair.Key,out var other)?other:identity,weight);
        foreach(var pair in b)if(!a.ContainsKey(pair.Key))target[pair.Key]=interpolate(identity,pair.Value,weight);
    }
}
