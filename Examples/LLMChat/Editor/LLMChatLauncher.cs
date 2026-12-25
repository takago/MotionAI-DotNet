using System;
using UnityEditor;
using UnityEngine;
using MotionAI.Unity.Editor;
using MotionAI;

public sealed class LLMChatLauncher : SampleLauncherWindow
{
    [MenuItem("Window/MotionAI/LLMChat", false, 12)]
    public static void Open()=>GetWindow<LLMChatLauncher>("LLMChat");
    protected override string SampleTitle=>"LLMChat";
    protected override string[] SceneNames=>new[]{"LLMChat"};
    protected override Type[] Components=>new[]{typeof(LLMChatBehaviour)};
    protected override bool RequiresRealtime=>true;
    protected override void Configure(GameObject root,Camera camera,Light light)
    {
        var view = root.GetComponent<LLMChatBehaviour>(); view.viewCamera = camera; view.keyLight = light;
        var chat = root.GetComponent<AvatarSessionBehaviour>();
        foreach (var mesh in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
        {
            if (mesh.sharedMesh == null) continue;
            for (int i = 0; i < mesh.sharedMesh.blendShapeCount; i++)
            {
                string n = mesh.sharedMesh.GetBlendShapeName(i).ToLowerInvariant();
                if (n == "aa" || n == "a" || n.EndsWith("_a") || n.EndsWith(".a"))
                { chat.mouthMesh = mesh; chat.mouthBlendShape = i; break; }
            }
            if (chat.mouthMesh != null) break;
        }
        // Keep the existing Studio material path for compatibility and shader retention.
        const string folder = "Assets/MotionAI";
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets", "MotionAI");
        const string materialPath = folder + "/LLMChatFloorGrid.mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if (material == null)
        {
            var shader = Shader.Find("Unlit/Color");
            if (shader != null) { material = new Material(shader); AssetDatabase.CreateAsset(material, materialPath); }
        }
        view.gridMaterial = material;
        EditorUtility.SetDirty(view); EditorUtility.SetDirty(chat);
    }
}
