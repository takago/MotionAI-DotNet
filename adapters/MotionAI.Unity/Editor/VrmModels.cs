using System;
using System.Linq;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace MotionAI.Unity.Editor
{
    public sealed class VrmModels : EditorWindow
    {
        static string Pref => "jp.takago.motionai.models." + Application.dataPath;
        GameObject candidate;
        string status = "";
        Vector2 scroll;
        static bool Ja => Application.systemLanguage == SystemLanguage.Japanese;
        static string T(string en,string ja) => Ja ? ja : en;
        public static bool Valid(GameObject model)
        {
            if (model == null || !EditorUtility.IsPersistent(model)) return false;
            var a = model.GetComponent<Animator>();
            return a != null && a.avatar != null && a.avatar.isValid && a.avatar.isHuman;
        }
        static string[] Guids() => EditorPrefs.GetString(Pref, "").Split(new[]{';'},StringSplitOptions.RemoveEmptyEntries).Distinct().ToArray();
        static void Save(string[] guids) => EditorPrefs.SetString(Pref, string.Join(";", guids));
        public static GameObject[] Registered() => Guids().Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g))).Where(Valid).ToArray();
        public static GameObject Choose(GameObject current, bool allowMilo = true)
        {
            var models = Registered();
            var labels = new System.Collections.Generic.List<string>{allowMilo ? "Milo (default)" : T("Choose a registered model", "登録モデルを選択")};
            labels.AddRange(models.Select(m=>m.name + " — " + AssetDatabase.GetAssetPath(m)));
            int old = Array.IndexOf(models,current)+1;
            if (current != null && old == 0) { labels.Add(current.name + T(" (custom)", "（個別）")); old = labels.Count-1; }
            int i = EditorGUILayout.Popup(T("Registered model", "登録モデル"), old, labels.ToArray());
            return i == 0 ? null : i <= models.Length ? models[i-1] : current;
        }
        [MenuItem("Window/MotionAI/VRM Models", false, 2)]
        public static void Open() => GetWindow<VrmModels>("VRM Models");
        void OnEnable() => minSize = new Vector2(380,260);
        void ImportVrm()
        {
            var file=EditorUtility.OpenFilePanel(T("Import VRM","VRMをインポート"),Application.dataPath,"vrm");
            if(string.IsNullOrEmpty(file))return;
            try
            {
                const string folder="Assets/MotionAI/Models";SampleScene.EnsureFolder(folder);
                var dest=AssetDatabase.GenerateUniqueAssetPath(folder+"/"+Path.GetFileName(file));
                File.Copy(file,dest,false);AssetDatabase.ImportAsset(dest,ImportAssetOptions.ForceSynchronousImport);
                var model=AssetDatabase.LoadAssetAtPath<GameObject>(dest);
                if(!Valid(model)){status=T("VRM copied but Humanoid import failed. Install UniVRM and reimport: ","VRMをコピーしましたがHumanoidを確認できません．UniVRMを導入し再インポートしてください：")+dest;return;}
                Save(Guids().Concat(new[]{AssetDatabase.AssetPathToGUID(dest)}).Distinct().ToArray());
                Selection.activeObject=model;EditorGUIUtility.PingObject(model);status=T("Imported and registered: ","インポート・登録しました：")+dest;
            }
            catch(Exception e){status=T("Import failed: ","インポート失敗：")+e.GetType().Name;}
        }
        void OnGUI()
        {
            EditorGUILayout.HelpBox(T("Register imported VRM / Humanoid prefabs. Only asset GUIDs are stored in project-specific Editor preferences; model files are not copied.", "インポート済みVRM・Humanoid Prefabを登録します．プロジェクト別のEditor設定にGUIDのみ記録し，モデルファイルはコピーしません．"), MessageType.Info);
            using(new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling))if(GUILayout.Button(T("Import and register VRM file…","VRMファイルをインポート・登録…")))ImportVrm();
            candidate = (GameObject)EditorGUILayout.ObjectField(T("VRM / Prefab", "VRM・Prefab"), candidate, typeof(GameObject), false);
            using (new EditorGUI.DisabledScope(!Valid(candidate))) if (GUILayout.Button(T("Register model", "モデルを登録")))
            { var g = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(candidate)); Save(Guids().Concat(new[]{g}).Distinct().ToArray()); status = T("Registered.", "登録しました．"); candidate = null; }
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var g in Guids())
            {
                var path = AssetDatabase.GUIDToAssetPath(g); var m = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField(m != null ? m.name : T("Missing model", "モデルが見つかりません"), EditorStyles.boldLabel);
                    EditorGUILayout.LabelField(string.IsNullOrEmpty(path) ? g : path, EditorStyles.wordWrappedMiniLabel);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUI.DisabledScope(m == null)) if (GUILayout.Button(T("Show in Project", "Projectで表示"))) { Selection.activeObject = m; EditorGUIUtility.PingObject(m); }
                        if (GUILayout.Button(T("Unregister", "登録解除"))) { Save(Guids().Where(x=>x!=g).ToArray()); break; }
                    }
                }
            }
            EditorGUILayout.EndScrollView();
            if (!string.IsNullOrEmpty(status)) EditorGUILayout.LabelField(status);
        }
    }
}
