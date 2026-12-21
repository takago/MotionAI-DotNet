namespace MotionAI.DotNet.Avatar;

public sealed record EmotionTextFrame(string Text, float Alpha, float Rise, float Size, float Red, float Green, float Blue);

public static class PerformancePresentation
{
    public static EmotionTextFrame TestFrame { get; } = new("やっほー！", 1f, 0f, 1.2f, 1f, .68f, .25f);
    public static float LipWeight(float level) => Math.Max(0f, Math.Min(1f, level * 5f));
}

/// <summary>Monotonic frame-thread timeline, independent from motion playback.</summary>
public sealed class PerformanceVisuals
{
    static readonly string[] names = PerformanceAnalyzer.StandardExpressions;
    static readonly IReadOnlyDictionary<string, float> Empty = new System.Collections.ObjectModel.ReadOnlyDictionary<string, float>(new Dictionary<string, float>());
    readonly Dictionary<string, float> from = new();
    ExpressionDecision? expression;
    EmotionTextDecision? text;
    double expressionStart, textStart;
    const double FadeIn = .4, FadeOut = .7;
    static float Smooth(double value) { float t = (float)Math.Max(0, Math.Min(1, value)); return t * t * (3 - 2 * t); }
    public IReadOnlyDictionary<string, float> Expressions(double now)
    {
        if (expression == null) return Empty;
        double elapsed = Math.Max(0, now - expressionStart);
        float mix = Smooth(elapsed / FadeIn);
        float decay = 1 - Smooth((elapsed - FadeIn - expression.Duration) / FadeOut);
        if (decay <= 0) { expression = null; from.Clear(); return Empty; }
        var result = new Dictionary<string, float>(StringComparer.Ordinal);
        foreach (var n in names)
        {
            from.TryGetValue(n, out float prior);
            float target = n == expression.Name && n != "neutral" ? expression.Intensity : 0;
            float w = (prior * (1 - mix) + target * mix) * decay;
            if (w > 0) result[n] = w;
        }
        return result;
    }
    public void SetExpression(ExpressionDecision decision, double now)
    {
        var current = Expressions(now); from.Clear();
        foreach (var pair in current) from[pair.Key] = pair.Value;
        expression = decision; expressionStart = now;
    }
    public void ReturnToNeutral(double now) { if (expression != null) SetExpression(new("neutral", 0, 0), now); }
    public void ShowText(EmotionTextDecision decision, double now) { text = decision; textStart = now; }
    public void ClearText() => text = null;
    public void Clear() { expression = null; from.Clear(); text = null; }
    public EmotionTextFrame? Text(double now)
    {
        if (text == null) return null;
        double elapsed = Math.Max(0, now - textStart), t = elapsed / text.Duration;
        if (t >= 1) { text = null; return null; }
        float alpha = Smooth(t / .15) * (1 - Smooth((t - .55) / .45));
        var (r, g, b, size) = text.Style switch
        {
            "excited" => (1f, .68f, .25f, 1.2f), "thinking" => (.78f, .70f, 1f, .95f),
            "surprised" => (1f, .48f, .48f, 1.18f), "gentle" => (.47f, 1f, .79f, 1f),
            "sad" => (.67f, .80f, 1f, .92f), "angry" => (1f, .42f, .35f, 1.12f), _ => (1f, 1f, 1f, 1f)
        };
        return new(text.Text, alpha, .14f * Smooth(t), size, r, g, b);
    }
}
