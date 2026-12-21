namespace MotionAI.DotNet;

/// <summary>Pure playback clock math; hosts choose their own speed and end/loop policy.</summary>
public static class PlaybackTiming
{
    public static float AdvanceClamped(float time, float duration, float delta, float speed)
        => Math.Min(duration, time + delta * speed);

    public static bool AtEnd(float time, float duration, float tolerance = 0)
        => time >= duration - tolerance;

    public static float AdvanceLooping(float time, float duration, float advance, out int cycles)
    {
        float next = time + advance;
        cycles = 0;
        if (duration > 0 && next >= duration)
        { cycles = (int)(next / duration); next %= duration; }
        return next;
    }
}
