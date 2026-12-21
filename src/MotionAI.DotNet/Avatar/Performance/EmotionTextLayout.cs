namespace MotionAI.DotNet.Avatar;

/// <summary>Shared world-space layout, measured once from the avatar's initial geometry.</summary>
public sealed record EmotionTextLayout(float ModelHeight, float Clearance, float CharacterHeight)
{
    public static EmotionTextLayout Measure(float modelHeight, float headToTop)
    {
        if (float.IsNaN(modelHeight) || float.IsInfinity(modelHeight) || modelHeight <= .01f) modelHeight = 1.7f;
        if (float.IsNaN(headToTop) || float.IsInfinity(headToTop)) headToTop = modelHeight * .22f;
        // Gap above geometry includes half the glyph height and a little air.
        return new EmotionTextLayout(modelHeight, Math.Max(0, headToTop) + modelHeight * .075f, modelHeight * .045f);
    }
}
