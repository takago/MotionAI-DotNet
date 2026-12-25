using System;
using UnityEditor;
using MotionAI.Unity.Editor;
public sealed class VoiceMotionLauncher : SampleLauncherWindow
{
    [MenuItem("Window/MotionAI/VoiceMotion", false, 11)]
    public static void Open()=>GetWindow<VoiceMotionLauncher>("VoiceMotion");
    protected override string SampleTitle=>"VoiceMotion";
    protected override string[] SceneNames=>new[]{"VoiceMotion"};
    protected override Type[] Components=>new[]{typeof(VoiceMotion)};
}
