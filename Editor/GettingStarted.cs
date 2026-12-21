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
            SampleConnectionFields.DrawDefaults(japanese);
            Sample("SimpleMotion — Single", T("Generate a single five-second motion.", "5秒の単発モーションを生成します．"),
                T("UniVRM and Engine; configure MotionPlayer in the Inspector.", "UniVRMとEngineが必要です．MotionPlayerのInspectorで接続先を設定してください．"),
                T("Import SimpleMotion, create scene, set URL/key in Inspector, then Play.", "SimpleMotionをImportし，シーン作成後にInspectorでURLとキーを設定してPlayします．"),
                "Window/MotionAI/SimpleMotion/Single", T("Create single scene", "単発シーンを作成"), true);
            Sample("SimpleMotion — Continuous", T("Generate new five-second clips continuously.", "5秒のモーションを姿勢条件付きで連続生成します．"),
                T("Configure MotionPlayer in the Inspector.", "MotionPlayerのInspectorで接続先を設定してください．"),
                T("Import SimpleMotion, create scene, set URL/key in Inspector, then Play.", "SimpleMotionをImportし，シーン作成後にInspectorでURLとキーを設定してPlayします．"),
                "Window/MotionAI/SimpleMotion/Continuous", T("Create continuous scene", "連続シーンを作成"), true);
            Sample("VoiceMotion", T("Motion instructions from the microphone.", "マイクからの音声で動作を指示します．"),
                T("UniVRM, Engine and microphone.", "UniVRM，Engine，マイクが必要です．"),
                T("Import VoiceMotion, create scene, configure MotionPlayer in Inspector, Play, then Start listening.", "VoiceMotionをImportし，シーン作成，Inspectorで接続設定，Play，Start listeningの順で実行します．"),
                "Window/MotionAI/VoiceMotion", T("Create voice scene", "音声シーンを作成"), true);
            Sample("LLMChat", T("Realtime voice and text conversation with motion.", "音声・テキスト対話とモーションを試します．"),
                T("UniVRM, Engine, Realtime API and avatar.json.", "UniVRM，Engine，Realtime API，avatar.jsonが必要です．"),
                T("Import LLMChat, set settingsPath or AVATAR_CONFIG, create scene and Play, then Connect.", "LLMChatをImportし，設定を指定してシーン作成，Play，Connectの順で実行します．"),
                "Window/MotionAI/LLMChat", T("Create chat scene", "対話シーンを作成"), true);
            Sample("Motion Tester", T("Integrated generation, recognition, playback, autonomous behavior and voice testing.", "生成・認識・再生・自律動作・音声指示の総合試験です．"),
                T("Offline playback remains available; Engine for AI.", "オフライン再生可能．AI機能にはEngineが必要です．"),
                T("Import Motion Tester and open the tool.", "Motion TesterをImportして開きます．"),
                "Window/MotionAI/Motion Tester", T("Open Motion Tester", "Motion Testerを開く"));
            Sample("LLMChatStudio", T("Optional Unity scene authoring and existing scene integration.", "Unity固有のシーン構築・既存シーンへの組込み支援です．"),
                T("Import LLMChat; the studio is included.", "LLMChatをImportすると利用できます．"),
                T("Open the optional studio.", "構築支援ツールを開きます．"),
                "Window/MotionAI/LLMChatStudio", T("Open LLMChatStudio", "LLMChatStudioを開く"));
            if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Warning);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button(T("Unity guide", "Unityガイド"))) Application.OpenURL("https://github.com/takago/MotionAI-DotNet/blob/main/adapters/Unity/" + (japanese ? "README.ja.md" : "README.md"));
                if (GUILayout.Button(T("Avatar guide", "アバター設定ガイド"))) Application.OpenURL("https://github.com/takago/MotionAI-DotNet/blob/main/docs/" + (japanese ? "LLMCHAT.ja.md" : "LLMCHAT.md"));
            }
            EditorGUILayout.EndScrollView();
        }
    }
}
