namespace MotionAI.DotNet;

/// <summary>Frame-thread progressive stream admission. Before playback starts, unsupported
/// chunks may fall back to the final VRMA; once adopted, the stream must finish without rewinding.</summary>
public sealed class ProgressivePlayback
{
    readonly float prebuffer;
    public StreamingMotion Source { get; } = new();
    public bool Started { get; private set; }
    public bool Rejected { get; private set; }
    public bool Complete { get; private set; }
    public ProgressivePlayback(float prebufferSeconds) => prebuffer = Math.Max(0, prebufferSeconds);

    /// <returns>True exactly once, when the host must start progressive playback.</returns>
    public bool Accept(GenerationEvent evt)
    {
        if (Rejected) return false;
        try
        {
            if (Complete) throw new FormatException("Event after final motion");
            switch (evt.Progress.Type)
            {
                case "meta": Source.Begin(evt.Json); break;
                case "chunk":
                    Source.Append(evt.Json);
                    if (!Started && Source.Frames >= 2 && Source.Duration >= prebuffer)
                    { Started = true; return true; }
                    break;
                case "final": Source.Complete(); Complete = true; break;
            }
        }
        catch (Exception e) when (e is FormatException or InvalidOperationException or ArgumentException or KeyNotFoundException or OverflowException)
        {
            if (Started) throw new IOException("Invalid stream after playback began; stopped without rewinding", e);
            Rejected = true;
        }
        return false;
    }

    /// <summary>The final VRMA was validated by the transport. An adopted stream must also be complete.</summary>
    public bool UseProgressiveResult()
    {
        if (Started && !Complete) throw new IOException("Incomplete progressive playback");
        return Started;
    }
}
