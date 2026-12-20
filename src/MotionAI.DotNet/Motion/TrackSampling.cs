using System;
using System.Collections.Generic;

namespace MotionAI.DotNet;

/// <summary>Allocation-free sampling for immutable clips and growing live tracks.</summary>
public static class TrackSampling
{
    public static T Sample<T>(IReadOnlyList<float> times, IReadOnlyList<T> values,
                              bool step, float time, Func<T,T,float,T> interpolate)
    {
        int count = times.Count;
        if (count == 0 || count != values.Count) throw new InvalidOperationException("Invalid track");
        if (float.IsNaN(time)) throw new ArgumentException("Invalid sample time", nameof(time));
        if (time <= times[0]) return values[0];
        if (time >= times[count-1]) return values[count-1];
        int lo = 0, hi = count-1;
        while (hi-lo > 1)
        {
            int mid = lo+(hi-lo)/2;
            if (times[mid] <= time) lo = mid; else hi = mid;
        }
        if (step || time == times[lo]) return values[lo];
        return interpolate(values[lo], values[hi], (time-times[lo])/(times[hi]-times[lo]));
    }
}
