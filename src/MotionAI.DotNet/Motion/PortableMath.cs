namespace MotionAI.DotNet;
internal static class PortableMath
{
    internal static bool IsFinite(float value)=>!float.IsNaN(value)&&!float.IsInfinity(value);
}
