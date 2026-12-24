using global::StereoKit;

namespace MotionAI.StereoKit;

/// <summary>Shared rendering defaults for Android XR samples. Desktop remains unchanged.</summary>
public static class AndroidXrRenderDefaults
{
    public static DepthMode Depth(bool android) => android ? DepthMode.D16 : DepthMode.Balanced;

    // Keep the near plane far enough from zero for useful 16-bit depth precision.
    // Call after SK.Initialize; objects nearer than 0.2 m are clipped.
    public static void ApplyClip(bool android)
    {
        if (android) Renderer.SetClip(0.2f, 20.0f);
    }
}
