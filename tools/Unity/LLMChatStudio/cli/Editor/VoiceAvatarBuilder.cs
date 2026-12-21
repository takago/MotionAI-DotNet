using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;
using MotionAI;

public static class VoiceAvatarBuilder
{
    static Shader EmotionTextShader()
    {
        return Shader.Find("TextMeshPro/Mobile/Distance Field") ?? Shader.Find("TextMeshPro/Distance Field");
    }
    // Called in a separate Editor process after UPM has resolved packages.
    // Do not queue an AssetDatabase.ImportPackage and immediately try to build.
    public static void ResolveEmotionTextResources()
    {
        string result=Environment.GetEnvironmentVariable("MOTIONAI_TMP_RESOURCES_RESULT");
        if(string.IsNullOrEmpty(result))throw new InvalidOperationException("MOTIONAI_TMP_RESOURCES_RESULT missing");
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        if(EmotionTextShader()!=null && Resources.Load<TMPro.TMP_Settings>("TMP Settings")!=null)
        {
            File.WriteAllText(result,"READY");
            return;
        }
        var info=UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages().FirstOrDefault(p=>p.name=="com.unity.ugui")
            ?? UnityEditor.PackageManager.PackageInfo.FindForAssetPath("Packages/com.unity.ugui");
        if(info==null || !Directory.Exists(info.resolvedPath))throw new InvalidOperationException("Cannot resolve installed uGUI package directory");
        string archive=Path.Combine(info.resolvedPath,"Package Resources","TMP Essential Resources.unitypackage");
        if(!File.Exists(archive))archive=Directory.GetFiles(info.resolvedPath,"TMP Essential Resources.unitypackage",SearchOption.AllDirectories).FirstOrDefault();
        if(string.IsNullOrEmpty(archive) || !File.Exists(archive))throw new InvalidOperationException("TMP Essential Resources archive missing in uGUI "+info.version+" at "+info.resolvedPath);
        File.WriteAllText(result,Path.GetFullPath(archive));
        Debug.Log("MotionAI: TMP resources found in uGUI "+info.version);
    }
    static void EnsureEmotionTextResources()
    {
        var shader=EmotionTextShader();
        if(shader==null || Resources.Load<TMPro.TMP_Settings>("TMP Settings")==null)
            throw new InvalidOperationException("TMP resources incomplete after CLI import; inspect dist/unity-tmp-resolve.log and dist/unity-tmp-import.log");
        const string folder="Assets/VoiceAvatar/Resources";
        if(!AssetDatabase.IsValidFolder(folder))AssetDatabase.CreateFolder("Assets/VoiceAvatar","Resources");
        const string path=folder+"/MotionAIEmotionText.mat";
        var material=AssetDatabase.LoadAssetAtPath<Material>(path);
        if(material==null)AssetDatabase.CreateAsset(new Material(shader),path);
        else if(material.shader!=shader){material.shader=shader;EditorUtility.SetDirty(material);}
        AssetDatabase.SaveAssets();
    }
    public static void Build()
    {
        const string asset="Assets/VoiceAvatar/Avatar.vrm";
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
        EnsureEmotionTextResources();
        var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(asset);
        if(prefab==null)throw new InvalidOperationException("VRM import failed; check UniVRM dependencies");
        var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
        var root=(GameObject)PrefabUtility.InstantiatePrefab(prefab,scene);
        var animator=root.GetComponent<Animator>();
        if(animator==null||animator.avatar==null||!animator.avatar.isHuman||!animator.avatar.isValid)throw new InvalidOperationException("VRM must have a valid root Humanoid Animator");
        animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
        var player=root.AddComponent<MotionPlayer>();var rig=root.GetComponent<HumanoidRig>();rig.animator=animator;rig.CaptureTPose();EditorUtility.SetDirty(rig);
        var voice=root.AddComponent<VoiceAvatar>();var chat=root.GetComponent<UnityVoiceAvatar>();
        foreach(var mesh in root.GetComponentsInChildren<SkinnedMeshRenderer>(true)){
            if(mesh.sharedMesh==null)continue;for(int i=0;i<mesh.sharedMesh.blendShapeCount;i++){string n=mesh.sharedMesh.GetBlendShapeName(i).ToLowerInvariant();if(n=="aa"||n=="a"||n.EndsWith("_a")||n.EndsWith(".a")){chat.mouthMesh=mesh;chat.mouthBlendShape=i;break;}}if(chat.mouthMesh!=null)break;
        }
        var camera=new GameObject("Camera").AddComponent<Camera>();camera.tag="MainCamera";camera.gameObject.AddComponent<AudioListener>();camera.transform.position=new Vector3(0,1.2f,3.2f);camera.transform.LookAt(new Vector3(0,.95f,0));camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.12f,.14f,.17f);camera.fieldOfView=40;camera.allowMSAA=true;
        if(UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline==null)camera.renderingPath=RenderingPath.Forward;
        var light=new GameObject("Key Light").AddComponent<Light>();light.type=LightType.Directional;light.intensity=.8f;light.transform.rotation=Quaternion.Euler(35,-30,0);RenderSettings.ambientMode=UnityEngine.Rendering.AmbientMode.Flat;RenderSettings.ambientIntensity=1;RenderSettings.ambientLight=new Color(.35f,.35f,.35f);
        voice.viewCamera=camera;voice.keyLight=light;
        // A persistent material reference ensures the unlit shader is included in the player.
        const string gridPath="Assets/VoiceAvatar/FloorGrid.mat";
        var gridTemplate=AssetDatabase.LoadAssetAtPath<Material>(gridPath);
        if(gridTemplate==null){
            var shader=Shader.Find("Unlit/Color");
            if(shader==null)throw new InvalidOperationException("Floor grid unlit shader not found");
            gridTemplate=new Material(shader);AssetDatabase.CreateAsset(gridTemplate,gridPath);
        }
        voice.gridMaterial=gridTemplate;EditorUtility.SetDirty(voice);AssetDatabase.SaveAssets();
        const string scenePath="Assets/VoiceAvatar/VoiceAvatar.unity";EditorSceneManager.SaveScene(scene,scenePath);EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(scenePath,true)};
        PlayerSettings.productName="LLMChat";PlayerSettings.companyName="TAKAGO LAB";PlayerSettings.defaultScreenWidth=1920;PlayerSettings.defaultScreenHeight=1080;
        PlayerSettings.fullScreenMode=FullScreenMode.Windowed;PlayerSettings.resizableWindow=true;
        var target=EditorUserBuildSettings.activeBuildTarget;
        if(target!=BuildTarget.StandaloneLinux64&&target!=BuildTarget.StandaloneWindows64)throw new InvalidOperationException("Use Linux64 or Win64 build target");
        string output=Environment.GetEnvironmentVariable("VOICEAVATAR_BUILD")??throw new InvalidOperationException("VOICEAVATAR_BUILD missing");Directory.CreateDirectory(Path.GetDirectoryName(output));
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{scenePath},locationPathName=output,target=target,options=BuildOptions.None});
        if(report.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("VoiceAvatar build failed: "+report.summary.result);
    }
}
