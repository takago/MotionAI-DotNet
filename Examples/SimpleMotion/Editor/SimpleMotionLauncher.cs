using System;
using UnityEditor;
using MotionAI.Unity.Editor;
public sealed class SimpleMotionLauncher : SampleLauncherWindow
{
    [MenuItem("Window/MotionAI/SimpleMotion", false, 10)]
    public static void Open() => GetWindow<SimpleMotionLauncher>("SimpleMotion");
    protected override string SampleTitle=>"SimpleMotion";
    protected override string[] SceneNames=>new[]{"SingleMotion","ContinuousMotion"};
    protected override Type[] Components=>new[]{typeof(SingleMotion),typeof(ContinuousMotion)};
}
