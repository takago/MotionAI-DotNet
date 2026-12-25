using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using MotionAI;
using MotionAI.Core.Avatar;
using VoiceEngine.Core.Realtime;

[RequireComponent(typeof(AvatarSessionBehaviour))]
public sealed class LLMChatBehaviour : MonoBehaviour
{
    public Camera viewCamera;
    public Light keyLight;
    // Optional scene-owned view control
    public bool manageView = true;
    // Serialized template in the generated scene retains the unlit shader in the player.
    public Material gridMaterial;
    GameObject gridObject;
    Mesh gridMesh;
    Material[] gridMaterials;
    int gridBuiltSize;
    bool gridUnavailable;
    static readonly int[] GridSizes={10,20,40};
    static readonly string[] GridSizeLabels={"10 m","20 m","40 m"};
    AvatarSessionBehaviour avatar;
    static readonly string[] AudioModes={"設定ファイルに従う","全二重（AECあり）","半二重","全二重（AECなし）"};
    static readonly string[] Tabs={"会話","音声設定","表示設定","動作確認"};
    AvatarViewSettings view;
    string configPath,viewStatus="";
    Vector3 viewOrigin;
    bool panelVisible=true;
    int tab;
    string text="",sendNotice="";
    Vector2 panelScroll,chatScroll,diagnosticScroll;
    string lastUserText="",lastAssistantText="";
    bool followChat=true;
    float PanelWidth=>Mathf.Min(Screen.width-24,Mathf.Clamp(Screen.width*.33f,330f,450f));
    Rect PanelRect=>new Rect(12,12,PanelWidth,Mathf.Max(1,Screen.height-24));
    Rect ShowPanelRect=>new Rect(12,12,142,32);
    [Serializable] sealed class DisplaySettings
    {
        public int width=1920,height=1080,msaa=8;
        public bool fullscreen=false;
        public void Normalize()
        {
            width=Mathf.Clamp(width,640,7680);height=Mathf.Clamp(height,480,4320);
            if(msaa!=0&&msaa!=2&&msaa!=4&&msaa!=8)msaa=8;
        }
    }
    DisplaySettings display=new DisplaySettings();
    string displayStatus="";
    float displayChangeUntil;
    static readonly int[] Widths={1280,1920,2560,3840};
    static readonly int[] Heights={720,1080,1440,2160};
    static readonly string[] Resolutions={"1280 x 720","1920 x 1080","2560 x 1440","3840 x 2160"};
    static readonly int[] Samples={0,2,4,8};
    string DisplayPath=>Path.ChangeExtension(Path.GetFullPath(configPath),".display.json");
    bool DisplayChanging=>Time.realtimeSinceStartup<displayChangeUntil;
    bool Builtin=>GraphicsSettings.currentRenderPipeline==null;
    void LoadDisplay()
    {
        bool saved=false;
        try {
            if(File.Exists(DisplayPath)) {
                var file=new FileInfo(DisplayPath);
                if(file.Length>8192)throw new FormatException("Display settings too large");
                var data=JsonUtility.FromJson<DisplaySettings>(File.ReadAllText(DisplayPath));
                if(data==null||data.width<640||data.height<480)throw new FormatException("Invalid display settings");
                display=data;display.Normalize();saved=true;
            }
        } catch(Exception e) {display=new DisplaySettings();displayStatus="Display settings: "+e.GetType().Name+"; defaults used";}
        ApplyQuality();
        // Preserve Unity's explicit command-line screen options when supplied.
        bool cli=Array.Exists(Environment.GetCommandLineArgs(),a=>a=="-screen-width"||a=="-screen-height"||a=="-screen-fullscreen"||a=="-window-mode");
        if(saved&&!cli&&!Application.isEditor)ApplyResolution();
        else {display.width=Screen.width;display.height=Screen.height;display.fullscreen=Screen.fullScreen;display.Normalize();}
    }
    void ApplyQuality()
    {
        display.Normalize();
        QualitySettings.globalTextureMipmapLimit=0;
        QualitySettings.anisotropicFiltering=AnisotropicFiltering.ForceEnable;
        if(Builtin) {
            QualitySettings.antiAliasing=display.msaa;
            if(viewCamera!=null)viewCamera.allowMSAA=display.msaa!=0;
        }
    }
    void ApplyResolution()
    {
        display.Normalize();
        if(Application.isEditor)return;
        Screen.SetResolution(display.width,display.height,display.fullscreen?FullScreenMode.FullScreenWindow:FullScreenMode.Windowed);
        // Unity applies the request after the current frame; let the window settle before saving.
        displayChangeUntil=Time.realtimeSinceStartup+.5f;
    }
    void CaptureWindowSize()
    {
        if(!Screen.fullScreen&&!DisplayChanging) {display.width=Screen.width;display.height=Screen.height;display.Normalize();}
    }
    void SaveDisplay()
    {
        if(DisplayChanging)return;
        CaptureWindowSize();display.fullscreen=Screen.fullScreen;display.Normalize();
        string path=DisplayPath;
        if(string.Equals(path,Path.GetFullPath(configPath),StringComparison.OrdinalIgnoreCase))throw new IOException("Display path equals connection config");
        string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try {
            using(var f=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            using(var writer=new StreamWriter(f))writer.WriteLine(JsonUtility.ToJson(display,true));
            if(File.Exists(path))File.Replace(tmp,path,null);else File.Move(tmp,path);
        } finally {if(File.Exists(tmp))File.Delete(tmp);}
    }
    void DisplayPanel()
    {
        GUILayout.Space(12);GUILayout.Label("画面・描画品質");
        GUILayout.Label("現在："+Screen.width+" x "+Screen.height+(Screen.fullScreen?"（全画面）":"（ウィンドウ）"));
        bool enabled=GUI.enabled;
        GUI.enabled=enabled&&!Application.isEditor&&!DisplayChanging;
        bool fullscreen=GUILayout.Toggle(display.fullscreen,"全画面（枠なし）");
        if(fullscreen!=display.fullscreen){CaptureWindowSize();display.fullscreen=fullscreen;ApplyResolution();displayStatus="画面設定変更（未保存）";}
        for(int row=0;row<2;row++){
            GUILayout.BeginHorizontal();
            for(int col=0;col<2;col++){
                int i=row*2+col;
                if(GUILayout.Button(Resolutions[i])){display.width=Widths[i];display.height=Heights[i];ApplyResolution();displayStatus="画面設定変更（未保存）";}
            }
            GUILayout.EndHorizontal();
        }
        if(GUILayout.Button("デスクトップの解像度")){var native=Screen.currentResolution;display.width=native.width;display.height=native.height;ApplyResolution();displayStatus="画面設定変更（未保存）";}
        GUI.enabled=enabled&&Builtin;
        GUILayout.Label("MSAA: "+(display.msaa==0?"Off":display.msaa+"x"));
        GUILayout.BeginHorizontal();
        foreach(int sample in Samples)if(GUILayout.Button(sample==0?"Off":sample+"x")){display.msaa=sample;ApplyQuality();displayStatus="画面設定変更（未保存）";}
        GUILayout.EndHorizontal();
        GUI.enabled=enabled;
        if(!Builtin)GUILayout.Label("MSAAはレンダーパイプライン側で設定します．");
        if(Application.isEditor)GUILayout.Label("ウィンドウサイズはデスクトッププレイヤーで変更できます．");
        GUI.enabled=enabled&&!DisplayChanging&&!Application.isEditor;
        if(GUILayout.Button("画面設定を保存")){try{SaveDisplay();displayStatus="画面設定を保存しました．";}catch(Exception e){displayStatus="画面設定の保存失敗："+e.GetType().Name;}}
        if(GUILayout.Button("画面設定を初期化")){display=new DisplaySettings();ApplyQuality();ApplyResolution();displayStatus="画面設定の初期値（未保存）";}
        GUI.enabled=enabled;
        if(DisplayChanging)GUILayout.Label("画面設定を適用中…");
        if(displayStatus.Length>0)GUILayout.Label(displayStatus);
    }
    void Update()
    {
        // Also reflect changes made by the window manager or Unity shortcuts.
        if(!DisplayChanging&&!Application.isEditor)display.fullscreen=Screen.fullScreen;
    }
    void Awake()
    {
        avatar=GetComponent<AvatarSessionBehaviour>();
        configPath=UnifiedConnection.ChatPath(avatar.settingsPath);
        view=AvatarViewSettings.Load(configPath,false,out viewStatus);
        viewOrigin=transform.position;
        if(manageView&&viewCamera==null)viewCamera=Camera.main;
        ApplyView();
        ApplyGrid();
        if (manageView) LoadDisplay();
    }
    void Start(){if(avatar.InteractionView!=null){avatar.InteractionView.userCamera=viewCamera;avatar.InteractionView.BlockMouse=p=>(panelVisible?PanelRect:ShowPanelRect).Contains(new Vector2(p.x,Screen.height-p.y));}}
    void ApplyView()
    {
        if (!manageView) return;
        view.Normalize();
        if(keyLight!=null){
            keyLight.intensity=view.KeyLight;
            RenderSettings.ambientMode=AmbientMode.Flat;
            RenderSettings.ambientIntensity=1;
            RenderSettings.ambientLight=new Color(view.Ambient,view.Ambient,view.Ambient);
        }
        if(viewCamera!=null){
            // Orbit the original stage, not the actual avatar transform. Motion and
            // the pose session's reference frame remain unchanged.
            viewCamera.transform.position=viewOrigin+Quaternion.Euler(0,-view.Yaw,0)*new Vector3(0,view.Height,view.Distance);
            viewCamera.transform.LookAt(viewOrigin+Vector3.up*.95f);
        }
    }
    void ApplyGrid()
    {
        if(!view.ShowGrid||!isActiveAndEnabled){if(gridObject!=null)gridObject.SetActive(false);return;}
        if(gridObject==null){
            Shader shader=gridMaterial!=null?gridMaterial.shader:Shader.Find("Unlit/Color");
            if(shader==null||!shader.isSupported){if(!gridUnavailable)Debug.LogWarning("LLMChat floor grid: unlit shader unavailable");gridUnavailable=true;return;}
            gridUnavailable=false;
            gridObject=new GameObject("LLMChat Floor Grid");
            // Independent world-space stage object; never parent to moving avatar.
            gridObject.transform.position=viewOrigin+Vector3.down*.005f;
            gridMesh=new Mesh { name="LLMChat 1m Floor Grid" };
            gridObject.AddComponent<MeshFilter>().sharedMesh=gridMesh;
            var renderer=gridObject.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            gridMaterials=new Material[3];
            for(int i=0;i<3;i++){
                var mat=gridMaterial!=null?new Material(gridMaterial):new Material(shader);
                byte gray=AvatarFloorGrid.Gray(i);mat.color=new Color32(gray,gray,gray,255);gridMaterials[i]=mat;
            }
            renderer.sharedMaterials=gridMaterials;
        }
        if(gridBuiltSize!=view.GridSize){
            var lines=AvatarFloorGrid.Build(view.GridSize);
            var vertices=new List<Vector3>(lines.Length*4);
            var indices=new[]{new List<int>(),new List<int>(),new List<int>()};
            foreach(var line in lines){
                var a=new Vector3(line.X1,0,line.Z1);var b=new Vector3(line.X2,0,line.Z2);
                var side=Vector3.Cross(Vector3.up,(b-a).normalized)*(AvatarFloorGrid.Width(line.Kind)*.5f);
                int n=vertices.Count;
                vertices.Add(a-side);vertices.Add(b-side);vertices.Add(b+side);vertices.Add(a+side);
                // Both sides visible, including a low camera. No collision or shadow geometry.
                indices[line.Kind].AddRange(new[]{n,n+1,n+2,n,n+2,n+3,n,n+2,n+1,n,n+3,n+2});
            }
            gridMesh.Clear();gridMesh.SetVertices(vertices);gridMesh.subMeshCount=3;
            for(int i=0;i<3;i++)gridMesh.SetTriangles(indices[i],i,false);
            gridMesh.RecalculateBounds();gridBuiltSize=view.GridSize;
        }
        gridObject.SetActive(true);
    }
    void OnEnable(){if(view!=null)ApplyGrid();}
    void OnDisable(){if(gridObject!=null)gridObject.SetActive(false);}
    void OnDestroy()
    {
        if(gridObject!=null)Destroy(gridObject);
        if(gridMesh!=null)Destroy(gridMesh);
        if(gridMaterials!=null)foreach(var material in gridMaterials)if(material!=null)Destroy(material);
    }
    void GridPanel()
    {
        GUILayout.Space(6);GUILayout.Label("床のグリッド（1 m間隔）");
        bool visible=GUILayout.Toggle(view.ShowGrid,"床グリッドを表示");
        int current=Array.IndexOf(GridSizes,view.GridSize);
        int selected=GUILayout.SelectionGrid(Mathf.Max(0,current),GridSizeLabels,3);
        if(visible!=view.ShowGrid||selected!=current){view.ShowGrid=visible;view.GridSize=GridSizes[selected];ApplyGrid();viewStatus="変更あり（未保存）";}
        if(gridUnavailable&&view.ShowGrid)GUILayout.Label("床グリッド用シェーダーが利用できません．");
    }
    static float Slider(string label,float value,float min,float max)
    {
        GUILayout.Label(label+": "+value.ToString("F2"));
        return GUILayout.HorizontalSlider(value,min,max);
    }
    bool setupConfirm;
    string savedProfileInfo="";
    bool micMenuOpen;
    Vector2 micMenuScroll;
    string[] micMenuDevices = Array.Empty<string>();
    static void Wrap(string value)
    {
        if(!string.IsNullOrEmpty(value))GUILayout.Label(value,new GUIStyle(GUI.skin.label){wordWrap=true});
    }
    static void Section(string title)
    {
        GUILayout.Space(8);
        GUILayout.Label(title,new GUIStyle(GUI.skin.label){fontStyle=FontStyle.Bold,fontSize=16,wordWrap=true});
    }
    void DiagnosticPanel(AudioDiagnostic diagnostic)
    {
            if(diagnostic.Setup is { } setup){
                GUILayout.Label(setup.Heading,new GUIStyle(GUI.skin.label){fontSize=22,wordWrap=true});
                GUILayout.Label(setup.Instruction,new GUIStyle(GUI.skin.label){fontSize=19,wordWrap=true});
                string readingText=setup.ReadingText;
                if(!string.IsNullOrEmpty(readingText)){
                    GUILayout.Space(8);
                    var readingStyle=new GUIStyle(GUI.skin.label){fontSize=26,fontStyle=FontStyle.Bold,wordWrap=true,alignment=TextAnchor.MiddleLeft};
                    readingStyle.normal.textColor=new Color(1f,.25f,.25f,1f);
                    GUILayout.BeginVertical(GUI.skin.box);
                    GUILayout.Label("読み上げる文章");
                    GUILayout.Label("「"+readingText+"」",readingStyle,GUILayout.ExpandWidth(true));
                    GUILayout.EndVertical();
                    GUILayout.Space(8);
                }
                GUILayout.Label(setup.Timer,new GUIStyle(GUI.skin.label){fontSize=36,alignment=TextAnchor.MiddleCenter});
                GUILayout.Label("進捗 ["+setup.Progress+"]"+(setup.Succeeded?" 100%":""));GUILayout.Label("マイク ["+setup.Meter+"]");
                GUILayout.Label(setup.Report,new GUIStyle(GUI.skin.label){wordWrap=true});
                if(setup.CanSaveEchoDiagnostic&&GUILayout.Button("エコー診断データを保存"))setup.SaveEchoDiagnostic();
                if(setup.CanRetryStage&&GUILayout.Button("この段階を再測定する"))setup.RetryStage();
                return;
            }
            Section("オフライン音声診断");
            Wrap("AEC・ネットワーク接続を使用せずに測定します．");
            GUILayout.Label(diagnostic.Instruction);GUILayout.Label(diagnostic.Timer,new GUIStyle(GUI.skin.label){fontSize=32,alignment=TextAnchor.MiddleCenter});
            GUILayout.Label("マイク ["+diagnostic.Meter+"]");GUILayout.Label(diagnostic.Waveform);GUILayout.Label(diagnostic.Status);
            bool enabled=GUI.enabled;GUI.enabled=enabled&&!diagnostic.Busy;
            if(GUILayout.Button("マイクテスト"))diagnostic.Start("Mic");
            if(GUILayout.Button("スピーカー：雑音"))diagnostic.Start("Noise");
            if(GUILayout.Button("スピーカー：スイープ"))diagnostic.Start("Sweep");
            if(GUILayout.Button("スピーカー：疑似音声"))diagnostic.Start("Speech-like");
            GUI.enabled=enabled&&!diagnostic.Busy&&diagnostic.HasRecording;
            if(GUILayout.Button("録音を再生"))diagnostic.Play();
            if(GUILayout.Button("遅延・相関を分析"))diagnostic.Analyze();
            if(GUILayout.Button("WAV・レポートを保存"))avatar.SaveDiagnostic();
            GUI.enabled=enabled;
            GUILayout.Label(avatar.DiagnosticNotice);
    }
    void AudioPanel()
    {
        Section("入出力・音声モード");
        if(avatar.Running)
        {
            Wrap("マイクや音声モードの変更，自動調整を行うには会話を停止してください．");
            Wrap(avatar.AudioDiagnostics);
            if(avatar.AudioTraceEnabled&&GUILayout.Button("直近60秒の音声診断を保存"))avatar.SaveAudioTrace();
            return;
        }
            if(GUILayout.Button((micMenuOpen ? "マイクを閉じる：" : "マイクを選択：")+(avatar.MicrophoneDevice??"システム既定"))){
                micMenuOpen=!micMenuOpen;
                if(micMenuOpen){micMenuDevices=Microphone.devices??Array.Empty<string>();micMenuScroll=Vector2.zero;}
            }
            if(micMenuOpen){
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label("マイクを選択");
                if(GUILayout.Button((avatar.MicrophoneDevice==null?"(*) ":"( ) ")+"システム既定")){
                    avatar.MicrophoneDevice=null;micMenuOpen=false;savedProfileInfo="";
                }
                micMenuScroll=GUILayout.BeginScrollView(micMenuScroll,GUILayout.Height(Mathf.Clamp(micMenuDevices.Length*28f,36f,180f)));
                for(int m=0;m<micMenuDevices.Length;m++){
                    string device=micMenuDevices[m];
                    if(GUILayout.Button((avatar.MicrophoneDevice==device?"(*) ":"( ) ")+device)){
                        avatar.MicrophoneDevice=device;micMenuOpen=false;savedProfileInfo="";
                    }
                }
                if(micMenuDevices.Length==0)GUILayout.Label("マイクが見つかりません．");
                GUILayout.EndScrollView();
                if(GUILayout.Button("マイク一覧を更新"))micMenuDevices=Microphone.devices??Array.Empty<string>();
                if(GUILayout.Button("閉じる"))micMenuOpen=false;
                GUILayout.EndVertical();
                return;
            }
        GUILayout.Label("音声モード");
        int selectedMode=GUILayout.SelectionGrid(avatar.AudioModeOverride.HasValue?(int)avatar.AudioModeOverride.Value+1:0,AudioModes,2);
        if(selectedMode>=0&&selectedMode<AudioModes.Length)avatar.AudioModeOverride=selectedMode==0?(RealtimeAudioMode?)null:(RealtimeAudioMode)(selectedMode-1);
        Section("エコーキャンセル・自動調整");
        Wrap(avatar.HasAudioSetupFile?"保存済みの調整結果あり（接続時に確認）":"未調整：音声自動調整をおすすめします．");
        if(!avatar.HasTtsSetupFile)Wrap("TTS設定がありません．settings.json と同じ場所に audio-setup-tts.json を配置してください．");
        bool enabled=GUI.enabled;
        GUI.enabled=enabled&&avatar.HasTtsSetupFile;
        if(GUILayout.Button("音声自動調整"))setupConfirm=true;
        GUI.enabled=enabled;
        if(setupConfirm)
        {
            Wrap("試験音声を再生します．TTSに接続しますが，マイク音声は外部に送信しません．");
            GUILayout.BeginHorizontal();
            GUI.enabled=enabled&&avatar.HasTtsSetupFile;
            if(GUILayout.Button("調整を開始")){setupConfirm=false;savedProfileInfo="";_=avatar.StartDiagnosticAsync(true);}
            GUI.enabled=enabled;
            if(GUILayout.Button("キャンセル"))setupConfirm=false;
            GUILayout.EndHorizontal();
        }
        if(GUILayout.Button("保存済み音声プロファイルを確認"))savedProfileInfo=avatar.DescribeAudioSetup();
        Wrap(savedProfileInfo);
        Wrap("未調整の場合，AECモードでは半二重保護を使用します．");
        Section("詳細診断");
        if(GUILayout.Button("マイク・スピーカーの診断")){setupConfirm=false;_=avatar.StartDiagnosticAsync();}
        Wrap(avatar.DiagnosticNotice);
    }
    void ConversationPanel()
    {
        GUILayout.BeginHorizontal();
        bool enabled=GUI.enabled;
        GUI.enabled=enabled&&avatar.ChatReady;
        avatar.Muted=GUILayout.Toggle(avatar.Muted,"マイク停止");
        if(GUILayout.Button("応答を中断"))avatar.Interrupt();
        GUI.enabled=enabled;
        GUILayout.EndHorizontal();
        followChat=GUILayout.Toggle(followChat,"最新の発話を表示");
        string user=avatar.UserText,assistant=avatar.AssistantText;
        if(followChat&&(user!=lastUserText||assistant!=lastAssistantText))chatScroll.y=1000000f;
        lastUserText=user;lastAssistantText=assistant;
        chatScroll=GUILayout.BeginScrollView(chatScroll,GUILayout.ExpandHeight(true));
        Section("あなた");Wrap(string.IsNullOrEmpty(user)?"（発話待ち）":user);
        Section("アバター");Wrap(string.IsNullOrEmpty(assistant)?"（応答待ち）":assistant);
        GUILayout.EndScrollView();
        GUILayout.Space(6);
        GUI.enabled=enabled&&avatar.ChatReady;
        GUILayout.Label("テキストで話しかける");
        GUILayout.BeginHorizontal();
        text=GUILayout.TextField(text,GUILayout.ExpandWidth(true));
        bool sendEnabled=GUI.enabled;
        GUI.enabled=sendEnabled&&!string.IsNullOrWhiteSpace(text);
        if(GUILayout.Button("送信",GUILayout.Width(70))){if(avatar.SendText(text)){text="";sendNotice="";}else sendNotice="送信できませんでした．応答終了後に再試行してください．";}
        GUI.enabled=enabled;
        GUILayout.EndHorizontal();
        Wrap(sendNotice);
    }
    void InteractionPanel()
    {
        Section("アバターの動作確認");
        if(GUILayout.Button(avatar.TextTestActive?"感情テキストを非表示":"感情テキストの表示テスト"))avatar.TestEmotionText();
        Wrap(avatar.TextTestStatus);
        if(avatar.InteractionView!=null)
        {
            var i=avatar.InteractionView;
            i.interactionEnabled=GUILayout.Toggle(i.interactionEnabled,"自然な反応・視線・タッチ");
            i.Interaction.Speech.Enabled=GUILayout.Toggle(i.Interaction.Speech.Enabled,"タッチ時の音声反応");
            i.debugDisplay=GUILayout.Toggle(i.debugDisplay,"インタラクション診断表示");
            if(i.debugDisplay)Wrap("Touch: "+i.Interaction.LastTouch+" / "+i.Interaction.LastDirection+" / visible="+i.Interaction.UserVisible);
        }
    }
    void ViewPanel()
    {
        Section("カメラ・照明");
        bool viewGui=GUI.enabled; GUI.enabled=viewGui&&manageView;
        if(!manageView) GUILayout.Label("カメラ・照明はシーン側で制御されています．");
        float k=Slider("主照明",view.KeyLight,0,2), a=Slider("環境光",view.Ambient,0,1), d=Slider("カメラ距離 (m)",view.Distance,.7f,6), h=Slider("カメラ高さ (m)",view.Height,0,2.5f), y=Slider("カメラ回転 (度)",view.Yaw,-180,180);
        if(k!=view.KeyLight||a!=view.Ambient||d!=view.Distance||h!=view.Height||y!=view.Yaw){view.KeyLight=k;view.Ambient=a;view.Distance=d;view.Height=h;view.Yaw=y;ApplyView();viewStatus="変更あり（未保存）";}
        GUI.enabled=viewGui;
        GridPanel();
        if(GUILayout.Button("表示設定を保存")){try{view.Save(configPath);viewStatus="表示設定を保存しました．";}catch(Exception e){viewStatus="保存失敗："+e.GetType().Name;}}
        if(GUILayout.Button("表示設定を初期化")){view=AvatarViewSettings.Defaults();ApplyView();ApplyGrid();viewStatus="初期値に戻しました（未保存）";}
        if(viewStatus.Length>0)GUILayout.Label(viewStatus);
        if (manageView) DisplayPanel();
    }
    static string StatusLabel(string value)
    {
        switch(value)
        {
            case "Stopped": return "未接続";
            case "Connecting": return "接続中";
            case "Ready": return "発話待ち";
            case "Responding": return "応答中";
            case "Interrupted": return "応答中断";
            case "Touch reaction": return "タッチに反応中";
            case "Disconnected": case "Disconnected; start again": return "切断済み・再接続してください";
            case "Realtime error": return "会話通信エラー";
            case "Transcription failed or empty": return "音声認識失敗・発話なし";
            default: return value;
        }
    }
    void OnGUI()
    {
        if(avatar==null)return;
        if(!panelVisible){if(GUI.Button(ShowPanelRect,"操作パネルを表示"))panelVisible=true;return;}
        GUILayout.BeginArea(PanelRect,GUI.skin.box);
        GUILayout.BeginHorizontal();
        GUILayout.Label("LLMChat",new GUIStyle(GUI.skin.label){fontSize=21,fontStyle=FontStyle.Bold});
        if(GUILayout.Button("隠す",GUILayout.Width(60)))panelVisible=false;
        GUILayout.EndHorizontal();
        var diagnostic=avatar.Diagnostic;
        string connection=avatar.ChatReady?"会話中":avatar.Running?(diagnostic!=null?"音声診断中":"準備・接続中"):"停止中";
        Wrap(connection+"  |  "+StatusLabel(avatar.Status));
        if(!string.IsNullOrEmpty(avatar.MotionStatus))Wrap("モーション："+avatar.MotionStatus);
        if(diagnostic!=null)
        {
            diagnosticScroll=GUILayout.BeginScrollView(diagnosticScroll,GUILayout.ExpandHeight(true));
            DiagnosticPanel(diagnostic);
            GUILayout.EndScrollView();
            if(GUILayout.Button(diagnostic.Setup is { } setup&&setup.Busy?"調整を中止":"診断を閉じる",GUILayout.Height(36))){avatar.StopChat();diagnosticScroll=Vector2.zero;}
        }
        else
        {
            if(GUILayout.Button(avatar.Running?"停止・切断":"会話を開始",GUILayout.Height(38)))
            {
                if(avatar.Running)avatar.StopChat();
                else{setupConfirm=false;micMenuOpen=false;sendNotice="";tab=0;_=avatar.StartChatAsync();}
            }
            int selected=GUILayout.SelectionGrid(tab,Tabs,2);
            if(selected>=0&&selected<Tabs.Length&&selected!=tab){tab=selected;panelScroll=Vector2.zero;}
            if(tab==0)ConversationPanel();
            else
            {
                panelScroll=GUILayout.BeginScrollView(panelScroll,GUILayout.ExpandHeight(true));
                if(tab==1)AudioPanel();else if(tab==2)ViewPanel();else InteractionPanel();
                GUILayout.EndScrollView();
            }
        }
        GUILayout.EndArea();
    }
}
