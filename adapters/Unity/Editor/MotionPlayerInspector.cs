using System;
using UnityEditor;
using UnityEngine;

namespace MotionAI.Editor
{
    [CustomEditor(typeof(MotionPlayer)),CanEditMultipleObjects]
    public sealed class MotionPlayerInspector:UnityEditor.Editor
    {
        bool standalone=true,advanced;
        bool Ja=>Application.systemLanguage==SystemLanguage.Japanese;
        string T(string en,string ja)=>Ja?ja:en;
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.LabelField(T("Engine connection", "Engine接続設定"), EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(T("For SimpleMotion and VoiceMotion, set the scene URL below and enter the API key here before Play. The key is shared by this Editor process; use only trusted endpoints. It is not saved to scenes or assets.", "SimpleMotionとVoiceMotionでは，Play前に下のシーン用URLとAPIキーを設定します．キーはEditorプロセス共通です．信頼できる接続先だけを指定してください．シーンやアセットには保存しません．"), MessageType.Info);
            SampleConnectionFields.DrawKey(Ja);

            using(new EditorGUI.DisabledScope(true))EditorGUILayout.PropertyField(serializedObject.FindProperty("m_Script"));
            EditorGUILayout.HelpBox(T("Using Motion Tester? Set the server only in Demo > Connection. No connection setup is needed here.","Motion Testerを使用する場合，接続先はDemoの「接続」タブだけで設定してください．ここでの設定は不要です．"),MessageType.Info);
            if(GUILayout.Button(T("Open Motion Tester (optional)","Motion Testerを開く（任意）"))&&!EditorApplication.ExecuteMenuItem("Window/MotionAI/Motion Tester")) EditorUtility.DisplayDialog("MotionAI",T("Import Motion Tester from Package Manager > Samples first.","Package ManagerのSamplesからMotion Testerをインポートしてください．"),"OK");
            if(targets.Length==1&&((MotionPlayer)target).HasStudioConnection)
            {
                try{EditorGUILayout.LabelField(T("Active Demo connection","現在のDemo接続先"),((MotionPlayer)target).CreateClient().BaseUrl,EditorStyles.wordWrappedLabel);}catch(ArgumentException){}
            }
            standalone=EditorGUILayout.Foldout(standalone,T("Standalone / build connection (not Demo)","単独実行・ビルド用接続（Demoでは不要）"),true);
            if(standalone)
            {
                var shared=MotionConnectionSettings.Load();
                if(shared!=null){EditorGUILayout.LabelField(T("Shared runtime profile","ビルド用共通設定"),shared.baseUrl,EditorStyles.wordWrappedLabel);if(GUILayout.Button(T("Select shared profile","共通設定を選択")))Selection.activeObject=shared;}
                else EditorGUILayout.HelpBox(T("No shared runtime profile. Legacy local fields below are used for direct script calls. Create a shared profile with the optional Demo, or the button below.","共通設定がない場合，C#から直接操作するときは下の従来の個別設定を使用します．共通設定は任意のDemoまたは下のボタンから作成できます．"),MessageType.Info);
                if(GUILayout.Button(T("Save URL as runtime profile","URLを共通設定に保存")))SaveRuntimeProfile(((MotionPlayer)target).baseUrl);
                Fields("useStandaloneConnectionOverride");
                var over=serializedObject.FindProperty("useStandaloneConnectionOverride");
                using(new EditorGUI.DisabledScope(shared!=null&&!over.boolValue&&!over.hasMultipleDifferentValues))Fields("baseUrl","verifyTlsCertificate","allowTrustedLanHttp");
                EditorGUILayout.HelpBox(T("Runtime token: SetApiKey() or MOTION_API_KEY (including the session key above). No token is stored in the scene or profile.","実行時のキーはSetApiKey()またはMOTION_API_KEY（上のセッションキーを含む）で指定します．シーンや共通設定にキーは保存されません．"),MessageType.None);
            }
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

    // Process environment only: no EditorPrefs, SessionState, serialized fields or disk writes.
    internal static class SampleConnectionFields
    {
        internal static void DrawKey(bool ja)
        {
            var key = Environment.GetEnvironmentVariable("MOTION_API_KEY") ?? "";
            EditorGUI.BeginChangeCheck();
            var value = EditorGUILayout.PasswordField(ja ? "APIキー（セッション）" : "API key (session)", key);
            if (EditorGUI.EndChangeCheck()) Environment.SetEnvironmentVariable("MOTION_API_KEY", string.IsNullOrEmpty(value) ? null : value);
            if (GUILayout.Button(ja ? "APIキーを消去" : "Clear session API key"))
                Environment.SetEnvironmentVariable("MOTION_API_KEY", null);
        }
        internal static void DrawDefaults(bool ja)
        {
            EditorGUILayout.LabelField(ja ? "サンプル接続設定" : "Sample connection defaults", EditorStyles.boldLabel);
            var url = Environment.GetEnvironmentVariable("MOTION_API_BASE_URL") ?? "";
            EditorGUI.BeginChangeCheck();
            var value = EditorGUILayout.TextField(ja ? "新規シーンのURL" : "URL for new scenes", url);
            if (EditorGUI.EndChangeCheck()) Environment.SetEnvironmentVariable("MOTION_API_BASE_URL", string.IsNullOrWhiteSpace(value) ? null : value);
            DrawKey(ja);
            EditorGUILayout.HelpBox(ja ? "URLは新規シーンの初期値です．既存シーンのURLはMotionPlayerのInspectorで変更できます．キーはこのEditorプロセスのみで保持します．" : "URL is the default for newly created scenes. Edit existing scene URLs in MotionPlayer Inspector. The key is kept only for this Editor process.", MessageType.Info);
        }
    }
}
