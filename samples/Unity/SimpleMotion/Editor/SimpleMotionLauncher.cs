using UnityEditor;
using MotionAI.Editor;

public static class SimpleMotionLauncher
{
    [MenuItem("Window/MotionAI/SimpleMotion/Single", false, 10)]
    public static void Single() => SampleScene.Create(typeof(SingleMotion), "SingleMotion");
    [MenuItem("Window/MotionAI/SimpleMotion/Continuous", false, 11)]
    public static void Continuous() => SampleScene.Create(typeof(ContinuousMotion), "ContinuousMotion");
}
