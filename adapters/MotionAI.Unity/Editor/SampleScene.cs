using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

namespace MotionAI.Unity.Editor
{
    public static class SampleScene
    {
        public const string DefaultFolder = "Assets/MotionAI/Scenes";
        const string Package = "Packages/jp.takago.motionai.unity";
        public static void EnsureFolder(string folder)
        {
            folder = Folder(folder);
            string parent = "Assets";
            foreach (var part in folder.Split('/').Skip(1))
            {
                string next = parent + "/" + part;
                if (!AssetDatabase.IsValidFolder(next))
                {
                    if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, part)) || !AssetDatabase.IsValidFolder(next)) throw new IOException("Cannot create folder: " + next);
                }
                parent = next;
            }
        }
        static string Folder(string folder)
        {
            var f = (folder ?? "").Trim().Replace('\\', '/').TrimEnd('/');
            if (f != "Assets" && !f.StartsWith("Assets/", StringComparison.Ordinal)) throw new ArgumentException("Choose a folder under Assets.");
            if (f.Split('/').Any(p => string.IsNullOrWhiteSpace(p) || p == "." || p == ".." || p.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || p.IndexOfAny(new[]{':','*','?','\"','<','>','|'}) >= 0)) throw new ArgumentException("Invalid folder.");
            return f;
        }
        public static string ChooseFolder(string current)
        {
            string chosen = EditorUtility.OpenFolderPanel("Choose scene folder", Application.dataPath, "");
            if (string.IsNullOrEmpty(chosen)) return current;
            var root = Application.dataPath.Replace('\\','/').TrimEnd('/');
            var full = Path.GetFullPath(chosen).Replace('\\','/').TrimEnd('/');
            var cmp = Application.platform == RuntimePlatform.WindowsEditor ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (!full.Equals(root,cmp) && !full.StartsWith(root+"/",cmp)) { EditorUtility.DisplayDialog("MotionAI","Choose a folder under Assets.","OK"); return current; }
            return "Assets" + full.Substring(root.Length);
        }
        public static string NextPath(string folder,string title)
        {
            folder = Folder(folder);
            if (title.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || title.Contains("/") || title.Contains("\\")) throw new ArgumentException("Invalid scene name.");
            string path = folder+"/"+title+".unity";
            for(int i=1;File.Exists(path)||AssetDatabase.LoadMainAssetAtPath(path)!=null;i++) path=folder+"/"+title+"_"+i+".unity";
            return path;
        }
        public static void PingScene(string path)
        {
            var asset = AssetDatabase.LoadAssetAtPath<SceneAsset>(path);
            if(asset!=null){Selection.activeObject=asset;EditorGUIUtility.PingObject(asset);}
        }
        // Immutable package carries one copy as bytes; UniVRM imports a single generated asset under Assets.
        public static string DefaultModelPath()
        {
            const string folder = "Assets/MotionAI/Models";
            const string path = folder + "/MotionAI-Milo.vrm";
            var bytes = AssetDatabase.LoadAssetAtPath<TextAsset>(Package+"/Models/milo.vrm.bytes");
            if(bytes==null) throw new InvalidOperationException("Bundled Milo not found.");
            EnsureFolder(folder);
            if(!File.Exists(path))
            {
                using(var file=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None)){var data=bytes.bytes;file.Write(data,0,data.Length);}
                AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            }
            else if(!File.ReadAllBytes(path).SequenceEqual(bytes.bytes)) throw new InvalidOperationException("The generated Milo path contains a different file. Move it or select your own model.");
            if(!VrmModels.Valid(AssetDatabase.LoadAssetAtPath<GameObject>(path))) throw new InvalidOperationException("Install UniVRM 1.0 / UniGLTF and reimport the generated Milo VRM.");
            return path;
        }
        public static void Create(Type component,string title,Action<GameObject,Camera,Light> configure=null) => CreateScene(component,title,configure,null,DefaultFolder);
        public static string CreateScene(Type component,string title,Action<GameObject,Camera,Light> configure,GameObject model,string folder)
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||PrefabStageUtility.GetCurrentPrefabStage()!=null)return null;
            try
            {
                var prefab=model!=null?model:AssetDatabase.LoadAssetAtPath<GameObject>(DefaultModelPath());
                if(!VrmModels.Valid(prefab))throw new InvalidOperationException("Select an imported model with a valid root Humanoid Animator.");
                if(model!=null&&!EditorUtility.DisplayDialog(title,"Confirm a genuine T-pose, facing +Z, with the root at the feet.","Create","Cancel"))return null;
                if(!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())return null;
                EnsureFolder(folder);
                var output=NextPath(folder,title);
                var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
                var root=(GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);
                if(root==null)throw new InvalidOperationException("Model instantiation failed.");
                var animator=root.GetComponent<Animator>();animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                var player=root.GetComponent<MotionPlayer>()??Undo.AddComponent<MotionPlayer>(root);
                player.useStandaloneConnectionOverride=false;
                var rig=root.GetComponent<HumanoidRig>();rig.animator=animator;rig.CaptureTPose();
                if(!rig.Calibrated)throw new InvalidOperationException("T-pose calibration failed.");
                EditorUtility.SetDirty(rig);PrefabUtility.RecordPrefabInstancePropertyModifications(rig);PrefabUtility.RecordPrefabInstancePropertyModifications(animator);PrefabUtility.RecordPrefabInstancePropertyModifications(player);
                if(root.GetComponent(component)==null)Undo.AddComponent(root,component);
                var camera=new GameObject("Main Camera").AddComponent<Camera>();camera.tag="MainCamera";camera.gameObject.AddComponent<AudioListener>();
                camera.transform.position=new Vector3(0,1.2f,3.2f);camera.transform.LookAt(new Vector3(0,.95f,0));camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.12f,.14f,.17f);camera.fieldOfView=40;
                var light=new GameObject("Key Light").AddComponent<Light>();light.type=LightType.Directional;light.intensity=.8f;light.transform.rotation=Quaternion.Euler(35,-30,0);
                RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.35f,.35f,.35f);
                configure?.Invoke(root,camera,light);
                EditorSceneManager.MarkSceneDirty(scene);
                if(!EditorSceneManager.SaveScene(scene,output))throw new IOException("Could not save scene.");
                AssetDatabase.SaveAssets();PingScene(output);Debug.Log("MotionAI scene created: "+output);
                return output;
            }
            catch(Exception e){Debug.LogError("MotionAI scene creation: "+e.GetType().Name);EditorUtility.DisplayDialog(title,e.Message,"OK");return null;}
        }
    }
}
