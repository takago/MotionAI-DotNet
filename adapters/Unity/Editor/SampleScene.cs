using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;
using MotionAI;

namespace MotionAI.Editor
{
    public static class SampleScene
    {
        // Resolve Milo beside the selected sample rather than searching all imports.
        public static void Create(Type component, string title, Action<GameObject, Camera, Light> configure = null)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || PrefabStageUtility.GetCurrentPrefabStage() != null) return;
            try
            {
                GameObject prefab = null;
                foreach (string guid in AssetDatabase.FindAssets(component.Name + " t:MonoScript", new[] { "Assets" }))
                {
                    string path = AssetDatabase.GUIDToAssetPath(guid);
                    var script = AssetDatabase.LoadAssetAtPath<MonoScript>(path);
                    if (script == null || script.GetClass() != component) continue;
                    var candidate = AssetDatabase.LoadAssetAtPath<GameObject>(Path.Combine(Path.GetDirectoryName(path), "Models/milo.vrm").Replace('\\', '/'));
                    if (candidate == null) continue;
                    if (prefab != null && prefab != candidate) throw new InvalidOperationException("Multiple sample versions are imported.");
                    prefab = candidate;
                }
                if (prefab == null) throw new InvalidOperationException("Milo not imported. Install UniVRM 1.0 / UniGLTF and import the sample.");
                var a = prefab.GetComponent<Animator>();
                if (a == null || a.avatar == null || !a.avatar.isValid || !a.avatar.isHuman) throw new InvalidOperationException("Milo needs a valid Humanoid Animator.");
                if (!EditorUtility.DisplayDialog(title, "Create a new sample scene? Existing scene files will not be overwritten.", "Create", "Cancel")) return;
                if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
                var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                var root = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
                if (root == null) throw new InvalidOperationException("Milo instantiation failed.");
                var animator = root.GetComponent<Animator>(); animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                var player = root.GetComponent<MotionPlayer>() ?? Undo.AddComponent<MotionPlayer>(root);
                if (title == "SingleMotion" || title == "ContinuousMotion" || title == "VoiceMotion")
                {
                    var profile = MotionConnectionSettings.Load();
                    if (profile != null)
                    {
                        player.baseUrl = profile.baseUrl;
                        player.verifyTlsCertificate = profile.verifyTlsCertificate;
                        player.allowTrustedLanHttp = profile.allowTrustedLanHttp;
                    }
                    var sessionUrl = Environment.GetEnvironmentVariable("MOTION_API_BASE_URL");
                    if (!string.IsNullOrWhiteSpace(sessionUrl))
                    {
                        // A different default endpoint must not inherit insecure TLS flags.
                        if (sessionUrl != player.baseUrl)
                        { player.verifyTlsCertificate = true; player.allowTrustedLanHttp = false; }
                        player.baseUrl = sessionUrl;
                    }
                    player.useStandaloneConnectionOverride = true;
                    EditorUtility.SetDirty(player);
                    PrefabUtility.RecordPrefabInstancePropertyModifications(player);
                }
                var rig = root.GetComponent<HumanoidRig>(); rig.animator = animator; rig.CaptureTPose();
                if (!rig.Calibrated) throw new InvalidOperationException("T-pose calibration failed.");
                EditorUtility.SetDirty(rig); PrefabUtility.RecordPrefabInstancePropertyModifications(rig); PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
                Undo.AddComponent(root, component);
                var camera = new GameObject("Main Camera").AddComponent<Camera>(); camera.tag = "MainCamera"; camera.gameObject.AddComponent<AudioListener>();
                camera.transform.position = new Vector3(0, 1.2f, 3.2f); camera.transform.LookAt(new Vector3(0, .95f, 0));
                camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.12f, .14f, .17f); camera.fieldOfView = 40;
                var light = new GameObject("Key Light").AddComponent<Light>(); light.type = LightType.Directional; light.intensity = .8f; light.transform.rotation = Quaternion.Euler(35, -30, 0);
                RenderSettings.ambientMode = AmbientMode.Flat; RenderSettings.ambientLight = new Color(.35f, .35f, .35f);
                configure?.Invoke(root, camera, light);
                const string folder = "Assets/MotionAI-Samples";
                if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets", "MotionAI-Samples");
                var output = AssetDatabase.GenerateUniqueAssetPath(folder + "/" + title + ".unity");
                EditorSceneManager.MarkSceneDirty(scene);
                if (!EditorSceneManager.SaveScene(scene, output)) throw new IOException("Could not save sample scene.");
                AssetDatabase.SaveAssets(); Selection.activeGameObject = root;
                EditorApplication.ExecuteMenuItem("Window/General/Game");
            }
            catch (Exception e) { Debug.LogException(e); EditorUtility.DisplayDialog(title, e.Message, "OK"); }
        }
    }
}
