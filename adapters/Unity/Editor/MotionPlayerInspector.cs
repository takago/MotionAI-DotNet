using System;
using UnityEditor;
using UnityEngine;

namespace MotionAI.Editor
{
    [CustomEditor(typeof(MotionPlayer)),CanEditMultipleObjects]
    public sealed class MotionPlayerInspector:UnityEditor.Editor
    {
        bool advanced;
        bool Ja=>Application.systemLanguage==SystemLanguage.Japanese;
        string T(string en,string ja)=>Ja?ja:en;
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            using(new EditorGUI.DisabledScope(true))EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));
            EditorGUILayout.LabelField(T("Engine connection","Engine接続設定"),EditorStyles.boldLabel);
            EditorGUILayout.LabelField("settings.json",UnifiedConnection.SettingsPath,EditorStyles.wordWrappedLabel);
            if(GUILayout.Button(T("Open Settings","Settingsを開く")))MotionAISettings.Open();
            Fields("useStandaloneConnectionOverride");
            var over=serializedObject.FindProperty("useStandaloneConnectionOverride");
            if(over.boolValue||over.hasMultipleDifferentValues)Fields("baseUrl","verifyTlsCertificate","allowTrustedLanHttp");
            EditorGUILayout.HelpBox(T("Common settings.json is used by default. A scene URL override may use the file token only for the same endpoint, or an explicitly supplied token. Keys are never stored in scenes.","標準では共通settings.jsonを使います．シーン個別URLでは同じ接続先のキーか明示指定のキーだけを使用します．キーはシーンに保存しません．"),MessageType.Info);
            if(targets.Length==1&&((MotionPlayer)target).HasStudioConnection)
                EditorGUILayout.HelpBox(T("An active tool or LLMChat controls this connection.","現在はツールまたはLLMChatが接続を管理しています．"),MessageType.Info);
            EditorGUILayout.Space();EditorGUILayout.LabelField(T("Playback","再生設定"),EditorStyles.boldLabel);
            Fields("speed","crossFadeSeconds","weight","bodyRegion","blend","movement","holdLastPose");
            advanced=EditorGUILayout.Foldout(advanced,T("Advanced generation / playback","生成・再生の詳細設定"),true);
            if(advanced)Fields("generationModel","recognitionModel","inputLanguage","outputLanguage","useSse","progressivePlayback","lowLatency","conditionNextPose","cacheSeeded","prebufferSeconds");
            serializedObject.ApplyModifiedProperties();
        }
        void Fields(params string[] names){foreach(string name in names)EditorGUILayout.PropertyField(serializedObject.FindProperty(name));}
        public static void SaveRuntimeProfile(string url)
        {
            var normalized=MotionApiClient.NormalizeBaseUrl(url);
            var asset=MotionConnectionSettings.Load();
            if(asset!=null&&!EditorUtility.DisplayDialog("MotionAI","Update the shared runtime profile URL and reset TLS verification to ON? No token is copied.","Update","Cancel"))return;
            if(asset==null){
                const string path="Assets/Resources/MotionAI/Connection.asset";
                if(!AssetDatabase.IsValidFolder("Assets/Resources"))AssetDatabase.CreateFolder("Assets","Resources");
                if(!AssetDatabase.IsValidFolder("Assets/Resources/MotionAI"))AssetDatabase.CreateFolder("Assets/Resources","MotionAI");
                if(AssetDatabase.LoadMainAssetAtPath(path)!=null)throw new InvalidOperationException("Runtime profile path already exists: "+path);
                asset=ScriptableObject.CreateInstance<MotionConnectionSettings>();asset.baseUrl=normalized;AssetDatabase.CreateAsset(asset,path);
            }
            Undo.RecordObject(asset,"MotionAI runtime connection");asset.baseUrl=normalized;asset.verifyTlsCertificate=true;asset.allowTrustedLanHttp=false;EditorUtility.SetDirty(asset);AssetDatabase.SaveAssets();Selection.activeObject=asset;
        }
    }

}
