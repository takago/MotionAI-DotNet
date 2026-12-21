using UnityEditor;
using MotionAI.Editor;

public static class VoiceMotionLauncher
{
    [MenuItem("Window/MotionAI/VoiceMotion", false, 12)]
    public static void Open() => SampleScene.Create(typeof(VoiceMotion), "VoiceMotion");
}
