using UnityEditor;
using UnityEngine;

namespace MotionAI.Editor
{
    // This window belongs to the SDK, not to any imported sample.
    // Menu dispatch avoids a compile-time dependency on optional sample assemblies.
    public sealed class GettingStarted : EditorWindow
    {
        const string LanguagePref = "jp.takago.motionai.getting-started.japanese";
        bool japanese;
        Vector2 scroll;
        string message = "";
        [MenuItem("Window/MotionAI/Getting Started", false, 0)]
        public static void Open() => GetWindow<GettingStarted>("Getting Started");
        void OnEnable()
        {
            minSize = new Vector2(350, 380);
            japanese = EditorPrefs.GetBool(LanguagePref, Application.systemLanguage == SystemLanguage.Japanese);
        }
        string T(string en, string ja) => japanese ? ja : en;
        void OpenPackages()
        {
            // Use the public editor menu instead of depending on UPM UI internals.
            if (!EditorApplication.ExecuteMenuItem("Window/Package Manager") &&
                !EditorApplication.ExecuteMenuItem("Window/Package Management/Package Manager"))
                message = T("Open Package Manager from Window, select MotionAI SDK for Unity, then Samples.",
                    "WindowからPackage Managerを開き，MotionAI SDK for UnityのSamplesを選択してください．");
        }
        void Launch(string menu, string sample)
        {
            if (EditorApplication.ExecuteMenuItem(menu)) { message = ""; return; }
            message = T("Import the current " + sample + " sample in Package Manager > Samples, then try again. Check Console if the menu is still missing.",
                "Package ManagerのSamplesから現在の" + sample + "をインポートしてください．メニューが表示されない場合はConsoleも確認してください．");
        }
        void Sample(string name, string explanation, string prerequisites, string instructions, string menu, string action, bool editOnly = false)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(name, EditorStyles.boldLabel);
                EditorGUILayout.LabelField(explanation, EditorStyles.wordWrappedLabel);
                EditorGUILayout.LabelField(prerequisites, EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField(instructions, EditorStyles.wordWrappedLabel);
                EditorGUILayout.LabelField(menu.Replace("/", " > "), EditorStyles.wordWrappedMiniLabel);
                using (new EditorGUI.DisabledScope(editOnly && EditorApplication.isPlayingOrWillChangePlaymode))
                    if (GUILayout.Button(action, GUILayout.Height(30))) Launch(menu, name);
            }
            GUILayout.Space(6);
        }
        void OnGUI()
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("MotionAI — Getting Started", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(japanese ? "EN" : "日本語", EditorStyles.miniButton, GUILayout.Width(54)))
                { japanese = !japanese; EditorPrefs.SetBool(LanguagePref, japanese); message = ""; }
            }
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.HelpBox(T("Select MotionAI SDK for Unity in Package Manager > Samples. Import only the sample you need, then open it below. The SDK works without any samples. To upgrade, back up old imported samples outside Assets; do not keep two versions of the same sample.",
                "Package ManagerでMotionAI SDK for UnityのSamplesを選び，必要なサンプルだけをImportしてから，下のボタンを押します．SDK本体はサンプルなしでも利用できます．更新時は旧サンプルをAssetsの外にバックアップし，同じサンプルを複数導入しないでください．"), MessageType.Info);
            if (GUILayout.Button(T("Open Package Manager → Samples", "Package Managerを開く → Samples"), GUILayout.Height(30))) OpenPackages();
            GUILayout.Space(8);
            Sample("Quick Start", T("Create a test character and play a bundled motion. See BasicMotion.cs for the minimal C# example.", "テスト人型と同梱モーションを使って，SDKをすぐに試せます．最小のC#例はBasicMotion.csです．"),
                T("Offline. No Engine, API key or UniVRM needed.", "オフライン動作．Engine，APIキー，UniVRMは不要です．"),
                T("Click Run, confirm the new test scene, then look at the Game view.", "実行ボタンを押して試験シーンの作成を確認すると，Gameビューで再生されます．"),
                "Window/MotionAI/Quick Start", T("Run Quick Start", "Quick Startを実行"), true);
            Sample("Motion Tester", T("Test motion generation, recognition, playback, autonomous behavior and voice motion commands.", "モーション生成・認識・再生・自律動作・音声による動作指示を試験します．"),
                T("Engine required for AI functions; UniVRM optional for VRM models.", "AI機能にはEngineが必要です．VRM利用時はUniVRMを導入してください．"),
                T("Choose a character, enter Play Mode, then use Actions or Files. Set the server URL and key under Settings for AI features.", "キャラクターを選び，Play Modeを開始し，動作またはファイルを操作します．AI機能のURLとキーは設定タブで指定します．"),
                "Window/MotionAI/Motion Tester", T("Open Motion Tester", "Motion Testerを開く"));
            Sample("Avatar Studio", T("Build an AI character with realtime voice/text conversation, or attach it to an existing scene.", "リアルタイム音声・テキスト対話が可能なAIキャラクターを構築し，既存シーンにも組み込めます．"),
                T("Requires Realtime API, Engine and avatar.json; UniVRM for VRM import.", "Realtime API，Engine，avatar.jsonが必要です．VRMの読み込みにはUniVRMが必要です．"),
                T("Choose avatar.json and Milo or an existing Humanoid, start Play Mode, then connect the conversation.", "avatar.jsonとMiloまたは既存Humanoidを指定し，Play Modeを開始して音声対話を接続します．"),
                "Window/MotionAI/Avatar Studio", T("Open Avatar Studio", "Avatar Studioを開く"));
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Warning);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(T("Unity guide", "Unityガイド"))) Application.OpenURL("https://github.com/takago/MotionAI-DotNet/blob/main/adapters/Unity/" + (japanese ? "README.ja.md" : "README.md"));
                if (GUILayout.Button(T("Avatar guide", "アバター設定ガイド"))) Application.OpenURL("https://github.com/takago/MotionAI-DotNet/blob/main/docs/" + (japanese ? "VOICEAVATAR.ja.md" : "VOICEAVATAR.md"));
            }
            EditorGUILayout.EndScrollView();
        }
    }
}
