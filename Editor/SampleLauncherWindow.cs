using System;
using UnityEditor;
using UnityEngine;
using UnityEditor.SceneManagement;
using MotionAI;

namespace MotionAI.Unity.Editor
{
    public abstract class SampleLauncherWindow : EditorWindow
    {
        [SerializeField] string folder = SampleScene.DefaultFolder;
        [SerializeField] int mode;
        [SerializeField] GameObject model;
        string saved;
        protected abstract string SampleTitle { get; }
        protected abstract string[] SceneNames { get; }
        protected abstract Type[] Components { get; }
        protected virtual bool RequiresRealtime => false;
        protected virtual void Configure(GameObject root, Camera camera, Light light) { }
        protected virtual void OnEnable() => minSize = new Vector2(390,320);
        bool Ja => Application.systemLanguage == SystemLanguage.Japanese;
        string T(string en,string ja) => Ja ? ja : en;
        protected virtual void OnGUI()
        {
            EditorGUILayout.LabelField(SampleTitle, EditorStyles.boldLabel);
            if (SceneNames.Length > 1) mode = EditorGUILayout.Popup(T("Motion generation", "モーション生成方式"), Mathf.Clamp(mode,0,SceneNames.Length-1), new[]{T("Single (5 s)", "単発（5秒）"),T("Continuous (5 s per clip)", "連続（各5秒）")});
            else mode = 0;
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || PrefabStageUtility.GetCurrentPrefabStage()!=null))
            {
                model = VrmModels.Choose(model);
                model = (GameObject)EditorGUILayout.ObjectField(T("Custom VRM / Prefab", "個別VRM・Prefab"), model, typeof(GameObject), false);
                if (GUILayout.Button(T("Manage registered models", "VRM登録を開く"))) VrmModels.Open();
                EditorGUILayout.LabelField(T("Scene save folder", "シーン保存先"), EditorStyles.boldLabel);
                folder = EditorGUILayout.TextField(folder);
                if (GUILayout.Button(T("Choose Assets folder…", "Assets内のフォルダを選択…"))) folder = SampleScene.ChooseFolder(folder);
                string preview = null;
                try { preview = SampleScene.NextPath(folder,SceneNames[mode]); } catch { }
                EditorGUILayout.HelpBox(preview ?? T("Choose a folder under Assets.", "Assets内のフォルダを指定してください．"), preview == null ? MessageType.Warning : MessageType.Info);
                EditorGUILayout.LabelField(T("Settings file", "設定ファイル"), RequiresRealtime ? UnifiedConnection.ChatPath() : UnifiedConnection.SettingsPath, EditorStyles.wordWrappedLabel);
                if (GUILayout.Button(T("Settings…", "Settingsを開く"))) MotionAISettings.Open();
                using (new EditorGUI.DisabledScope(preview == null || (model != null && !VrmModels.Valid(model)) || (RequiresRealtime && !System.IO.File.Exists(UnifiedConnection.ChatPath()))))
                if (GUILayout.Button(T("Create scene", "シーンを作成"),GUILayout.Height(32)))
                { var path = SampleScene.CreateScene(Components[mode], SceneNames[mode], Configure, model, folder); if (path != null) saved = path; }
            }
            if (!string.IsNullOrEmpty(saved))
            {
                EditorGUILayout.HelpBox(T("Created: ", "作成済み：")+saved, MessageType.Info);
                if (GUILayout.Button(T("Show scene in Project", "Projectでシーンを表示"))) SampleScene.PingScene(saved);
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling || !string.Equals(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path,saved,StringComparison.Ordinal)))
                    if (GUILayout.Button(T("Play created scene", "作成したシーンを実行"))) { if (EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) EditorApplication.isPlaying = true; }
            }
        }
    }
}
