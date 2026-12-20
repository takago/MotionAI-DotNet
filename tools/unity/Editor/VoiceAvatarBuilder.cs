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
    public static void Build()
    {
        const string asset="Assets/VoiceAvatar/Avatar.vrm";
        AssetDatabase.Refresh(ImportAssetOptions.ForceSynchronousImport);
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
        var camera=new GameObject("Camera").AddComponent<Camera>();camera.tag="MainCamera";camera.gameObject.AddComponent<AudioListener>();camera.transform.position=new Vector3(0,1.2f,3.2f);camera.transform.LookAt(new Vector3(0,.95f,0));camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.12f,.14f,.17f);camera.fieldOfView=40;
        var light=new GameObject("Key Light").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.3f;light.transform.rotation=Quaternion.Euler(35,-30,0);RenderSettings.ambientLight=new Color(.65f,.65f,.65f);
        const string scenePath="Assets/VoiceAvatar/VoiceAvatar.unity";EditorSceneManager.SaveScene(scene,scenePath);EditorBuildSettings.scenes=new[]{new EditorBuildSettingsScene(scenePath,true)};
        PlayerSettings.productName="VoiceAvatar";PlayerSettings.companyName="TAKAGO LAB";PlayerSettings.defaultScreenWidth=1280;PlayerSettings.defaultScreenHeight=800;
        var target=EditorUserBuildSettings.activeBuildTarget;
        if(target!=BuildTarget.StandaloneLinux64&&target!=BuildTarget.StandaloneWindows64)throw new InvalidOperationException("Use Linux64 or Win64 build target");
        string output=Environment.GetEnvironmentVariable("VOICEAVATAR_BUILD")??throw new InvalidOperationException("VOICEAVATAR_BUILD missing");Directory.CreateDirectory(Path.GetDirectoryName(output));
        var report=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{scenePath},locationPathName=output,target=target,options=BuildOptions.None});
        if(report.summary.result!=BuildResult.Succeeded)throw new InvalidOperationException("VoiceAvatar build failed: "+report.summary.result);
    }
}
