using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using MotionAI;
using MotionAI.Editor;
using MotionAI.DotNet.Avatar;
using Object = UnityEngine.Object;

// Optional imported sample. Does not depend on UniVRM assemblies directly.
public sealed class VoiceAvatarStudio : EditorWindow
{
    [SerializeField] GameObject prefab;
    [SerializeField] GameObject character;
    [SerializeField] VoiceAvatar target;
    [SerializeField] Camera existingCamera;
    [SerializeField] Light existingLight;
    [SerializeField] bool manageExistingView;
    [SerializeField] bool addMissingView;
    bool japanese;
    string status = "", createdPath = "";
    [SerializeField] string folder = SampleScene.DefaultFolder;
    [SerializeField] int tab;
    [SerializeField] bool detailed;
    bool error;
    Vector2 scroll;
    double repaintAt;
    string Pref(string name) => "jp.takago.motionai.voiceavatar.studio." + Application.dataPath + "." + name;
    string T(string en, string ja) => japanese ? ja : en;
    string ProjectRoot => Path.GetDirectoryName(Application.dataPath);
    string EffectiveConfig => UnifiedConnection.ChatPath();
    static bool SceneObject(Component c) => c != null && c.gameObject.scene.IsValid() && c.gameObject.scene.isLoaded && !EditorUtility.IsPersistent(c);
    static VoiceAvatar[] SceneAvatars() => Resources.FindObjectsOfTypeAll<VoiceAvatar>().Where(SceneObject).ToArray();
    static bool ValidAnimator(Animator a) => a != null && a.avatar != null && a.avatar.isValid && a.avatar.isHuman;
    static Animator SelectedAnimator(GameObject go) => go == null ? null : go.GetComponentInParent<Animator>(true);
    static bool Editable => !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling && PrefabStageUtility.GetCurrentPrefabStage() == null;

    [MenuItem("Window/MotionAI/LLMChatStudio", false, 30)]
    public static void Open() => GetWindow<VoiceAvatarStudio>("LLMChatStudio");
    void OnEnable()
    {
        minSize = new Vector2(390, 530);
        japanese = EditorPrefs.GetBool(Pref("japanese"), Application.systemLanguage == SystemLanguage.Japanese);
        FindTarget();
        EditorApplication.playModeStateChanged += ModeChanged;
        EditorApplication.update += Tick;
    }
    void OnDisable()
    {
        EditorApplication.playModeStateChanged -= ModeChanged;
        EditorApplication.update -= Tick;
        // Closing the Editor UI must not disconnect a running VoiceAvatar.
    }
    void ModeChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.EnteredPlayMode || state == PlayModeStateChange.EnteredEditMode) { FindTarget(); Repaint(); }
    }
    void Tick()
    {
        if (!Application.isPlaying || EditorApplication.timeSinceStartup < repaintAt) return;
        repaintAt = EditorApplication.timeSinceStartup + .15;
        Repaint();
    }
    void FindTarget()
    {
        if (SceneObject(target)) return;
        var all = SceneAvatars();
        target = all.Length == 1 ? all[0] : null;
    }
    void Report(string message, bool failed = false) { status = message; error = failed; Repaint(); }
    void Try(Action action)
    {
        try { action(); }
        catch (Exception e) { Report(e.Message, true); }
    }
    void Heading(string title) { GUILayout.Space(7); EditorGUILayout.LabelField(title, EditorStyles.boldLabel); }
    bool Button(string text, bool enabled = true, bool primary = false)
    {
        using (new EditorGUI.DisabledScope(!enabled))
            return GUILayout.Button(text, GUILayout.Height(primary ? 32 : 25));
    }
    string Absolute(string path) => Path.IsPathRooted(path) ? Path.GetFullPath(path) : Path.GetFullPath(Path.Combine(ProjectRoot, path));
    bool ConfigExists()
    {
        try { return !string.IsNullOrWhiteSpace(EffectiveConfig) && File.Exists(Absolute(EffectiveConfig)); }
        catch { return false; }
    }
    bool ValidateConfig()
    {
        try
        {
            using (var f = File.OpenRead(Absolute(EffectiveConfig))) AvatarSettings.Read(f);
            return true;
        }
        catch (Exception e)
        {
            // Never echo parsed credential values or JSON contents in the Editor UI.
            Report(T("Cannot read settings.json: ", "settings.jsonを読み込めません：") + e.GetType().Name, true);
            return false;
        }
    }
    void ApplyConfig(VoiceAvatar voice)
    {
        if (!SceneObject(voice)) throw new InvalidOperationException(T("Select a scene VoiceAvatar.", "シーン内のVoiceAvatarを選択してください．"));
        var chat = voice.GetComponent<UnityVoiceAvatar>();
        if (chat == null) throw new InvalidOperationException("UnityVoiceAvatar missing");
        if (chat.Running) throw new InvalidOperationException(T("Disconnect before changing configuration.", "接続を切断してから設定を変更してください．"));
        if (string.IsNullOrWhiteSpace(EffectiveConfig)) throw new InvalidOperationException(T("Choose settings.json first.", "先にsettings.jsonを選択してください．"));
        // MOTIONAI_SETTINGS is a process override; never change it silently.
        string path = UnifiedConnection.DefaultFile;
        if (chat.settingsPath == path) return;
        Undo.RecordObject(chat, "VoiceAvatar configuration");
        chat.settingsPath = path;
        PrefabUtility.RecordPrefabInstancePropertyModifications(chat);
        EditorUtility.SetDirty(chat);
        EditorSceneManager.MarkSceneDirty(voice.gameObject.scene);
    }
    string FindMilo()=>SampleScene.DefaultModelPath();
    void RequireEditable()
    {
        if (!Editable) throw new InvalidOperationException(T("Exit Play Mode and Prefab Mode first.", "Play ModeとPrefab Modeを終了してください．"));
    }
    bool ConfirmPose() => EditorUtility.DisplayDialog(T("Confirm T-pose", "Tポーズの確認"),
        T("The Humanoid must be in its genuine T-pose, facing +Z, with its root at the feet. Capture that pose?", "モデルが正しいTポーズで，前方が+Z，ルートが足元にあることを確認してください．現在の姿勢を記録しますか？"), T("Capture", "記録する"), T("Cancel", "キャンセル"));
    void CreateScene(GameObject asset, bool knownMilo)
    {
        RequireEditable();
        if (asset == null || !EditorUtility.IsPersistent(asset) || !ValidAnimator(asset.GetComponent<Animator>()))
            throw new InvalidOperationException(T("Select an imported prefab or VRM with a valid root Humanoid Animator. Check UniVRM.", "有効なHumanoid Animatorをルートに持つインポート済みVRMまたはPrefabを選択してください．UniVRMも確認してください．"));
        if (!ValidateConfig()) return;
        if (!knownMilo && !ConfirmPose()) return;
        SampleScene.EnsureFolder(folder);
        string path=SampleScene.NextPath(folder,"LLMChat");
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var root = PrefabUtility.InstantiatePrefab(asset, scene) as GameObject;
        if (root == null) throw new InvalidOperationException("Could not instantiate VRM/prefab");
        Undo.RegisterCreatedObjectUndo(root, "Place VoiceAvatar");
        root.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        target = Setup(root.GetComponent<Animator>(), true, true, null, null, true);
        if (!EditorSceneManager.SaveScene(scene, path)) throw new IOException(T("Scene was created but could not be saved. Save it manually.", "シーンを作成しましたが保存できませんでした．手動で保存してください．"));
        createdPath=path;SampleScene.PingScene(path);
        Report(T("Created: ","作成済み：")+path);

    }
    void Attach()
    {
        RequireEditable();
        var animator = SelectedAnimator(character);
        if (!SceneObject(animator) || !ValidAnimator(animator)) throw new InvalidOperationException(T("Select a scene Humanoid in Hierarchy.", "Hierarchyで有効なHumanoidを選択してください．"));
        if (!ValidateConfig()) return;
        if (SceneAvatars().Any(v => v.gameObject != animator.gameObject))
            throw new InvalidOperationException(T("This sample supports one VoiceAvatar in the loaded scenes. Open another scene or use the existing VoiceAvatar.", "このサンプルは読み込み中のシーンにVoiceAvatarを1体だけ配置します．別のシーンを開くか，既存のVoiceAvatarを使用してください．"));
        var rig = animator.GetComponent<HumanoidRig>();
        bool capture = rig == null || !rig.Calibrated || rig.animator != animator;
        if (capture && !ConfirmPose()) return;
        Undo.IncrementCurrentGroup(); int group = Undo.GetCurrentGroup(); Undo.SetCurrentGroupName("Add VoiceAvatar");
        try
        {
            target = Setup(animator, capture, manageExistingView, existingCamera, existingLight, addMissingView);
            Undo.CollapseUndoOperations(group);
            Selection.activeGameObject = animator.gameObject;
            Report(T("LLMChat ready. Save the scene and start Play Mode.", "LLMChatを追加しました．シーンを保存してPlay Modeを開始してください．"));
        }
        catch { Undo.RevertAllDownToGroup(group); throw; }
    }
    VoiceAvatar Setup(Animator animator, bool capture, bool manage, Camera camera, Light light, bool addMissing)
    {
        if (!ValidAnimator(animator)) throw new InvalidOperationException("Invalid Humanoid Animator");
        var root = animator.gameObject;
        var scene = root.scene;
        var player = root.GetComponent<MotionPlayer>() ?? Undo.AddComponent<MotionPlayer>(root);
        var rig = root.GetComponent<HumanoidRig>();
        Undo.RecordObject(animator, "VoiceAvatar Animator"); animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        Undo.RecordObject(rig, "VoiceAvatar T-pose"); rig.animator = animator;
        if (capture) rig.CaptureTPose();
        PrefabUtility.RecordPrefabInstancePropertyModifications(animator);
        PrefabUtility.RecordPrefabInstancePropertyModifications(rig);
        if (!rig.Calibrated) throw new InvalidOperationException("T-pose calibration failed");
        EditorUtility.SetDirty(rig);
        var voice = root.GetComponent<VoiceAvatar>() ?? Undo.AddComponent<VoiceAvatar>(root);
        var chat = root.GetComponent<UnityVoiceAvatar>();
        Undo.RecordObject(voice, "VoiceAvatar view"); Undo.RecordObject(chat, "VoiceAvatar lip sync");
        if (chat.mouthMesh == null || chat.mouthBlendShape < 0 || chat.mouthMesh.sharedMesh == null || chat.mouthBlendShape >= chat.mouthMesh.sharedMesh.blendShapeCount)
        {
            chat.mouthMesh = null; chat.mouthBlendShape = -1;
            foreach (var mesh in root.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (mesh.sharedMesh == null) continue;
                for (int i = 0; i < mesh.sharedMesh.blendShapeCount; i++)
                {
                    string n = mesh.sharedMesh.GetBlendShapeName(i).ToLowerInvariant();
                    if (n == "aa" || n == "a" || n.EndsWith("_a") || n.EndsWith(".a")) { chat.mouthMesh = mesh; chat.mouthBlendShape = i; break; }
                }
                if (chat.mouthMesh != null) break;
            }
        }
        // Never modify a pre-existing camera/light merely by attaching the sample.
        // A user can explicitly allow the runtime view panel to drive their camera.
        if (!SceneObject(camera)) camera = InScene<Camera>(scene).FirstOrDefault(c => c.CompareTag("MainCamera")) ?? InScene<Camera>(scene).FirstOrDefault();
        if (!SceneObject(light)) light = InScene<Light>(scene).FirstOrDefault(l => l.type == LightType.Directional);
        if (camera != null && camera.gameObject.scene != scene) throw new InvalidOperationException(T("Choose a camera in the character's scene.", "キャラクターと同じシーンのカメラを指定してください．"));
        if (light != null && light.gameObject.scene != scene) throw new InvalidOperationException(T("Choose a light in the character's scene.", "キャラクターと同じシーンの照明を指定してください．"));
        if (camera == null && addMissing)
        {
            var go = NewObject("VoiceAvatar Camera", scene);
            camera = Undo.AddComponent<Camera>(go); go.tag = "MainCamera";
            go.transform.position = root.transform.position + new Vector3(0, 1.2f, 3.2f);
            go.transform.LookAt(root.transform.position + Vector3.up * .95f);
            camera.clearFlags = CameraClearFlags.SolidColor; camera.backgroundColor = new Color(.12f, .14f, .17f); camera.fieldOfView = 40; camera.allowMSAA = true;
            if (UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline == null) camera.renderingPath = RenderingPath.Forward;
        }
        if (camera != null && addMissing && !Resources.FindObjectsOfTypeAll<AudioListener>().Any(a => SceneObject(a) && a.isActiveAndEnabled))
        {
            var listener = camera.GetComponent<AudioListener>();
            if (listener == null) Undo.AddComponent<AudioListener>(camera.gameObject);
            else { Undo.RecordObject(listener, "VoiceAvatar listener"); listener.enabled = true; }
        }
        if (light == null && addMissing)
        {
            var go = NewObject("VoiceAvatar Key Light", scene);
            light = Undo.AddComponent<Light>(go); light.type = LightType.Directional; light.intensity = .8f; go.transform.rotation = Quaternion.Euler(35, -30, 0);
        }
        voice.viewCamera = camera; voice.keyLight = light; voice.manageView = manage;
        if (manage && voice.gridMaterial == null) voice.gridMaterial = GridMaterial();
        ApplyConfig(voice);
        PrefabUtility.RecordPrefabInstancePropertyModifications(voice);
        PrefabUtility.RecordPrefabInstancePropertyModifications(chat);
        EditorUtility.SetDirty(voice); EditorUtility.SetDirty(chat); EditorSceneManager.MarkSceneDirty(scene);
        return voice;
    }
    static Material GridMaterial()
    {
        var shader = Shader.Find("Unlit/Color");
        if (shader == null || !shader.isSupported) return null;
        const string folder = "Assets/MotionAI";
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder("Assets", "MotionAI");
        const string path = folder + "/VoiceAvatarFloorGrid.mat";
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null && existing.shader == shader) return existing;
        // Never replace an unrelated asset at the same path.
        string unique = AssetDatabase.GenerateUniqueAssetPath(path);
        var material = new Material(shader);
        AssetDatabase.CreateAsset(material, unique);
        return material;
    }
    static TComp[] InScene<TComp>(Scene scene) where TComp : Behaviour => Resources.FindObjectsOfTypeAll<TComp>().Where(c => SceneObject(c) && c.gameObject.scene == scene && c.isActiveAndEnabled).ToArray();
    static GameObject NewObject(string name, Scene scene)
    {
        var go = new GameObject(name); SceneManager.MoveGameObjectToScene(go, scene); Undo.RegisterCreatedObjectUndo(go, name); return go;
    }
    void Play()
    {
        RequireEditable();
        if (!ValidateConfig()) return;
        if (!SceneObject(target) || !target.isActiveAndEnabled) throw new InvalidOperationException(T("Prepare an enabled VoiceAvatar first.", "有効なVoiceAvatarを準備してください．"));
        ApplyConfig(target);
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        EditorApplication.isPlaying = true;
    }
    void OnGUI()
    {
        FindTarget();
        using(new EditorGUILayout.HorizontalScope())
        {
            GUILayout.Label("LLMChatStudio",EditorStyles.boldLabel);GUILayout.FlexibleSpace();
            if(GUILayout.Button(japanese?"EN":"日本語",EditorStyles.miniButton,GUILayout.Width(55))){japanese=!japanese;EditorPrefs.SetBool(Pref("japanese"),japanese);}
        }
        scroll=EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.LabelField("settings.json",EffectiveConfig,EditorStyles.wordWrappedLabel);
        if(Button(T("Open Settings","Settingsを開く")))MotionAISettings.Open();
        if(!ConfigExists())EditorGUILayout.HelpBox(T("Select a private settings.json first.","先に非公開settings.jsonを指定してください．"),MessageType.Warning);
        tab=GUILayout.Toolbar(tab,new[]{T("Create scene","シーン作成"),T("Existing scene","既存シーン")});
        if(Application.isPlaying)
        {
            EditorGUILayout.HelpBox(T("Use Connect and conversation controls in Game view.","対話の開始・停止などはGameビューで操作します．"),MessageType.Info);
            if(Button(T("Exit Play Mode","Play Modeを終了")))EditorApplication.isPlaying=false;
        }
        else if(tab==0)
        {
            using(new EditorGUI.DisabledScope(!Editable))
            {
                prefab=VrmModels.Choose(prefab);
                prefab=(GameObject)EditorGUILayout.ObjectField(T("Custom model","個別モデル"),prefab,typeof(GameObject),false);
                if(Button(T("VRM Models…","VRM登録を開く")))VrmModels.Open();
                Heading(T("Scene save folder","シーン保存先"));
                folder=EditorGUILayout.TextField(folder);
                if(Button(T("Choose Assets folder…","Assets内のフォルダを選択…")))folder=SampleScene.ChooseFolder(folder);
                string preview=null;try{preview=SampleScene.NextPath(folder,"LLMChat");}catch{}
                EditorGUILayout.HelpBox(preview??T("Choose an Assets folder.","Assets内のフォルダを指定してください．"),preview==null?MessageType.Warning:MessageType.Info);
                if(Button(T("Create scene","シーンを作成"),Editable&&ConfigExists()&&preview!=null&&(prefab==null||VrmModels.Valid(prefab)),true))Try(()=>CreateScene(prefab!=null?prefab:AssetDatabase.LoadAssetAtPath<GameObject>(FindMilo()),prefab==null));
                if(!string.IsNullOrEmpty(createdPath)&&Button(T("Show scene in Project","Projectでシーンを表示")))SampleScene.PingScene(createdPath);
            }
        }
        else
        {
            Heading(T("Attach to an existing Humanoid","既存Humanoidへの組み込み"));
            character=(GameObject)EditorGUILayout.ObjectField(T("Character","キャラクター"),character,typeof(GameObject),true);
            if(Button(T("Use Hierarchy selection","Hierarchyの選択を使用")))character=Selection.activeGameObject;
            detailed=EditorGUILayout.Foldout(detailed,T("View / lighting options","カメラ・照明の詳細設定"),true);
            if(detailed)
            {
                manageExistingView=EditorGUILayout.ToggleLeft(T("Let LLMChat manage camera / lighting","LLMChatでカメラ・照明を調整"),manageExistingView);
                addMissingView=EditorGUILayout.ToggleLeft(T("Add missing camera / light / listener","不足するカメラ・照明・AudioListenerを追加"),addMissingView);
                existingCamera=(Camera)EditorGUILayout.ObjectField(T("Camera (optional)","カメラ（任意）"),existingCamera,typeof(Camera),true);
                existingLight=(Light)EditorGUILayout.ObjectField(T("Light (optional)","照明（任意）"),existingLight,typeof(Light),true);
                EditorGUILayout.HelpBox(T("For external display / XR keep both options off unless needed.","外部ディスプレイ・XRでは必要な場合を除き両方OFFにしてください．"),MessageType.Info);
            }
            if(Button(T("Attach LLMChat","LLMChatを組み込む"),Editable&&ConfigExists()&&character!=null,true))Try(Attach);
        }
        if(!Application.isPlaying)
        {
            Heading(T("Run","実行"));
            target=(VoiceAvatar)EditorGUILayout.ObjectField(T("Scene target","シーン内の対象"),target,typeof(VoiceAvatar),true);
            if(Button(T("Play scene","Play Modeを開始"),Editable&&ConfigExists()&&SceneObject(target)&&target.isActiveAndEnabled,true))Try(Play);
        }
        if(!string.IsNullOrEmpty(status))EditorGUILayout.HelpBox(status,error?MessageType.Error:MessageType.Info);
        EditorGUILayout.EndScrollView();
    }
}
