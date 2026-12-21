using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using MotionAI.Editor;

// Imported with Quick Start only. The runtime example BasicMotion stays minimal.
public static class QuickStartLauncher
{
    [MenuItem("Window/MotionAI/Quick Start", false, 10)]
    public static void Run()
    {
        if (!CanRun()) return;
        try
        {
            var motion = FindBundledMotion();
            if (PrefabStageUtility.GetCurrentPrefabStage() != null)
                throw new InvalidOperationException("Exit Prefab Mode before running Quick Start.");
            bool ja = Application.systemLanguage == SystemLanguage.Japanese;
            if (!EditorUtility.DisplayDialog("Quick Start",
                ja ? "新しいオフライン試験シーンを作成して再生します．現在のシーンは保存確認を行い，既存のシーンファイルは上書きしません．" : "Create and play a new offline test scene. You will be asked to save modified scenes; existing scene files are never overwritten.",
                ja ? "作成して再生" : "Create and play", ja ? "キャンセル" : "Cancel")) return;
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var player = TestHumanoid.CreateForStudio();
            var sample = Undo.AddComponent<BasicMotion>(player.gameObject);
            sample.motion = motion;
            EditorUtility.SetDirty(sample);
            var cam = new GameObject("Quick Start Camera").AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.transform.position = new Vector3(0, 1.1f, 3.6f);
            cam.transform.LookAt(new Vector3(0, 0.9f, 0));
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(.13f, .15f, .18f);
            cam.fieldOfView = 40;
            var light = new GameObject("Quick Start Light").AddComponent<Light>();
            light.type = LightType.Directional; light.intensity = 1;
            light.transform.rotation = Quaternion.Euler(35, -30, 0);
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(.4f, .4f, .4f);
            // TestHumanoid creates Assets/MotionAI-Test for its persistent Avatar asset.
            var path = AssetDatabase.GenerateUniqueAssetPath("Assets/MotionAI-Test/QuickStart.unity");
            EditorSceneManager.MarkSceneDirty(scene);
            if (!EditorSceneManager.SaveScene(scene, path))
                throw new IOException("Could not save Quick Start scene. Play Mode was not started.");
            AssetDatabase.SaveAssets();
            EditorApplication.ExecuteMenuItem("Window/General/Game");
            EditorApplication.isPlaying = true;
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            EditorUtility.DisplayDialog("Quick Start", e.Message, "OK");
        }
    }
    [MenuItem("Window/MotionAI/Quick Start", true)]
    static bool CanRun() => !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling;
    static TextAsset FindBundledMotion()
    {
        // Resolve alongside the actual imported script, not a version/name-specific Samples folder.
        TextAsset result = null;
        foreach (var guid in AssetDatabase.FindAssets("BasicMotion t:MonoScript", new[] { "Assets" }))
        {
            string scriptPath = AssetDatabase.GUIDToAssetPath(guid);
            var script = AssetDatabase.LoadAssetAtPath<MonoScript>(scriptPath);
            if (script == null || script.GetClass() != typeof(BasicMotion)) continue;
            string path = Path.Combine(Path.GetDirectoryName(scriptPath), "test-wave.bytes").Replace('\\', '/');
            var asset = AssetDatabase.LoadAssetAtPath<TextAsset>(path);
            if (asset == null) continue;
            if (result != null && result != asset)
                throw new InvalidOperationException("Multiple Quick Start samples found. Back up old copies outside Assets.");
            result = asset;
        }
        if (result == null) throw new FileNotFoundException("Import Quick Start from MotionAI SDK > Samples (test-wave.bytes is missing).");
        return result;
    }
}
