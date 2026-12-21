namespace MotionAI.DotNet.Avatar;

public sealed class PerformanceChannelSettings
{
    // Null means use the legacy/default value, not an explicit Off.
    public string? Frequency { get; set; }
    internal string Resolve(string fallback) => Frequency ?? fallback;
    internal void Validate()
    {
        if (Frequency is not (null or "off" or "low" or "normal" or "high"))
            throw new FormatException("Invalid performance frequency");
    }
}

public sealed class PerformanceSettings
{
    public PerformanceChannelSettings Motion { get; set; } = new();
    public PerformanceChannelSettings Expression { get; set; } = new();
    public PerformanceChannelSettings EmotionText { get; set; } = new();
    public void Validate()
    {
        if (Motion == null || Expression == null || EmotionText == null)
            throw new FormatException("Invalid performance settings");
        Motion.Validate(); Expression.Validate(); EmotionText.Validate();
    }
    public PerformancePolicy Resolve(SpeechMotionSettings legacy) => new(
        Motion.Resolve(legacy.Frequency), Expression.Resolve("off"), EmotionText.Resolve("off"));
}

public sealed record PerformancePolicy(string Motion, string Expression, string EmotionText);
