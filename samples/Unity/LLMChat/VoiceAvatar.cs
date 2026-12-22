using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using MotionAI;
using MotionAI.DotNet.Avatar;
using MotionAI.DotNet.UChat;

[RequireComponent(typeof(UnityVoiceAvatar))]
public sealed class VoiceAvatar : MonoBehaviour
{
    public Camera viewCamera;
    public Light keyLight;
    // VoiceAvatar Studio: optional scene-owned view control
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
    UnityVoiceAvatar avatar;
    static readonly string[] AudioModes={"Settings file","AEC full duplex","Half duplex","Full duplex (AEC off)"};
    AvatarViewSettings view;
    string configPath,viewStatus="";
    Vector3 viewOrigin;
    bool showView=true;
    string text="";
    Vector2 settingsScroll;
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
        GUILayout.Space(12);GUILayout.Label("Display settings (Unity)");
        GUILayout.Label("Actual: "+Screen.width+" x "+Screen.height+(Screen.fullScreen?" (fullscreen)":" (windowed)"));
        bool enabled=GUI.enabled;
        GUI.enabled=enabled&&!Application.isEditor&&!DisplayChanging;
        bool fullscreen=GUILayout.Toggle(display.fullscreen,"Fullscreen (borderless)");
        if(fullscreen!=display.fullscreen){CaptureWindowSize();display.fullscreen=fullscreen;ApplyResolution();displayStatus="Unsaved display changes";}
        for(int row=0;row<2;row++){
            GUILayout.BeginHorizontal();
            for(int col=0;col<2;col++){
                int i=row*2+col;
                if(GUILayout.Button(Resolutions[i])){display.width=Widths[i];display.height=Heights[i];ApplyResolution();displayStatus="Unsaved display changes";}
            }
            GUILayout.EndHorizontal();
        }
        if(GUILayout.Button("Desktop resolution")){var native=Screen.currentResolution;display.width=native.width;display.height=native.height;ApplyResolution();displayStatus="Unsaved display changes";}
        GUI.enabled=enabled&&Builtin;
        GUILayout.Label("MSAA: "+(display.msaa==0?"Off":display.msaa+"x"));
        GUILayout.BeginHorizontal();
        foreach(int sample in Samples)if(GUILayout.Button(sample==0?"Off":sample+"x")){display.msaa=sample;ApplyQuality();displayStatus="Unsaved display changes";}
        GUILayout.EndHorizontal();
        GUI.enabled=enabled;
        if(!Builtin)GUILayout.Label("MSAA is controlled by the active render pipeline.");
        if(Application.isEditor)GUILayout.Label("Window size controls are available in the desktop player.");
        GUI.enabled=enabled&&!DisplayChanging&&!Application.isEditor;
        if(GUILayout.Button("Save display")){try{SaveDisplay();displayStatus="Display saved";}catch(Exception e){displayStatus="Display save failed: "+e.GetType().Name;}}
        if(GUILayout.Button("Reset display")){display=new DisplaySettings();ApplyQuality();ApplyResolution();displayStatus="Display defaults (not saved)";}
        GUI.enabled=enabled;
        if(DisplayChanging)GUILayout.Label("Applying display...");
        if(displayStatus.Length>0)GUILayout.Label(displayStatus);
    }
    void Update()
    {
        // Also reflect changes made by the window manager or Unity shortcuts.
        if(!DisplayChanging&&!Application.isEditor)display.fullscreen=Screen.fullScreen;
    }
    void Awake()
    {
        avatar=GetComponent<UnityVoiceAvatar>();
        configPath=UnifiedConnection.ChatPath(avatar.settingsPath);
        view=AvatarViewSettings.Load(configPath,false,out viewStatus);
        viewOrigin=transform.position;
        if(manageView&&viewCamera==null)viewCamera=Camera.main;
        ApplyView();
        ApplyGrid();
        if (manageView) LoadDisplay();
    }
    void Start(){if(avatar.InteractionView!=null){avatar.InteractionView.userCamera=viewCamera;avatar.InteractionView.BlockMouse=p=>p.x<392||(showView&&p.x>Screen.width-312);}}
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
            if(shader==null||!shader.isSupported){if(!gridUnavailable)Debug.LogWarning("VoiceAvatar floor grid: unlit shader unavailable");gridUnavailable=true;return;}
            gridUnavailable=false;
            gridObject=new GameObject("VoiceAvatar Floor Grid");
            // Independent world-space stage object; never parent to moving avatar.
            gridObject.transform.position=viewOrigin+Vector3.down*.005f;
            gridMesh=new Mesh { name="VoiceAvatar 1m Floor Grid" };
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
        GUILayout.Space(6);GUILayout.Label("Floor grid (1 m)");
        bool visible=GUILayout.Toggle(view.ShowGrid,"Show floor grid");
        int current=Array.IndexOf(GridSizes,view.GridSize);
        int selected=GUILayout.SelectionGrid(Mathf.Max(0,current),GridSizeLabels,3);
        if(visible!=view.ShowGrid||selected!=current){view.ShowGrid=visible;view.GridSize=GridSizes[selected];ApplyGrid();viewStatus="Unsaved changes";}
        if(gridUnavailable&&view.ShowGrid)GUILayout.Label("Floor grid shader unavailable");
    }
    static float Slider(string label,float value,float min,float max)
    {
        GUILayout.Label(label+": "+value.ToString("F2"));
        return GUILayout.HorizontalSlider(value,min,max);
    }
    bool setupConfirm;
    bool micMenuOpen;
    Vector2 micMenuScroll;
    string[] micMenuDevices = Array.Empty<string>();
    void OnGUI()
    {
        GUILayout.BeginArea(new Rect(12,12,380,Screen.height-24),GUI.skin.box);
        GUILayout.Label("LLMChat / uChatEngine");GUILayout.Label(avatar.Status+" / "+avatar.MotionStatus);
        if(avatar.Diagnostic is { } diagnostic){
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
                GUILayout.Label("進捗 ["+setup.Progress+"]");GUILayout.Label("マイク ["+setup.Meter+"]");
                GUILayout.Label(setup.Report,new GUIStyle(GUI.skin.label){wordWrap=true});
                if(setup.CanSaveEchoDiagnostic&&GUILayout.Button("エコー診断データを保存"))setup.SaveEchoDiagnostic();
                if(setup.CanRetryStage&&GUILayout.Button("この段階を再測定する"))setup.RetryStage();
                if(GUILayout.Button(setup.Busy?"中止":"閉じる"))avatar.StopChat();
                GUILayout.EndArea();return;
            }
            GUILayout.Label("Offline audio diagnostic (AEC and network off)");
            GUILayout.Label(diagnostic.Instruction);GUILayout.Label(diagnostic.Timer,new GUIStyle(GUI.skin.label){fontSize=32,alignment=TextAnchor.MiddleCenter});
            GUILayout.Label("Mic ["+diagnostic.Meter+"]");GUILayout.Label(diagnostic.Waveform);GUILayout.Label(diagnostic.Status);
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
            if(GUILayout.Button("診断を閉じる"))avatar.StopChat();
            GUILayout.EndArea();return;
        }
        if(!avatar.Running){
            if(GUILayout.Button((micMenuOpen ? "[-] Mic: " : "[+] Mic: ")+(avatar.MicrophoneDevice??"システム既定"))){
                micMenuOpen=!micMenuOpen;
                if(micMenuOpen){micMenuDevices=Microphone.devices??Array.Empty<string>();micMenuScroll=Vector2.zero;}
            }
            if(micMenuOpen){
                GUILayout.BeginVertical(GUI.skin.box);
                GUILayout.Label("マイクを選択");
                if(GUILayout.Button((avatar.MicrophoneDevice==null?"(*) ":"( ) ")+"システム既定")){
                    avatar.MicrophoneDevice=null;micMenuOpen=false;
                }
                micMenuScroll=GUILayout.BeginScrollView(micMenuScroll,GUILayout.Height(Mathf.Clamp(micMenuDevices.Length*28f,36f,180f)));
                for(int m=0;m<micMenuDevices.Length;m++){
                    string device=micMenuDevices[m];
                    if(GUILayout.Button((avatar.MicrophoneDevice==device?"(*) ":"( ) ")+device)){
                        avatar.MicrophoneDevice=device;micMenuOpen=false;
                    }
                }
                if(micMenuDevices.Length==0)GUILayout.Label("マイクが見つかりません．");
                GUILayout.EndScrollView();
                if(GUILayout.Button("マイク一覧を更新"))micMenuDevices=Microphone.devices??Array.Empty<string>();
                if(GUILayout.Button("閉じる"))micMenuOpen=false;
                GUILayout.EndVertical();
                GUILayout.EndArea();return;
            }
            if(setupConfirm){GUILayout.Label("試験音声が再生されます．TTSに接続しますが，マイク音声は外部に送信しません．",new GUIStyle(GUI.skin.label){wordWrap=true});
                if(GUILayout.Button("自動調整を開始する")){setupConfirm=false;_=avatar.StartDiagnosticAsync(true);}
                if(GUILayout.Button("キャンセル"))setupConfirm=false;
                GUILayout.EndArea();return;}
            GUILayout.Label(avatar.HasAudioSetupFile?"調整結果ファイルあり：接続時に確認します．":"未調整：まず音声自動調整をおすすめします．",new GUIStyle(GUI.skin.label){wordWrap=true});
            if(!avatar.HasTtsSetupFile)GUILayout.Label("TTS設定がありません．settings.json と同じ場所に audio-setup-tts.json を設定してください．",new GUIStyle(GUI.skin.label){wordWrap=true});
            if(GUILayout.Button("音声自動調整"))setupConfirm=true;
            if(GUILayout.Button("詳細な音声診断"))_=avatar.StartDiagnosticAsync();
            GUILayout.Label("調整済み設定は接続時に読み込みます．未調整の場合はAECモードで半二重保護を使用します．",new GUIStyle(GUI.skin.label){wordWrap=true});
            if(!string.IsNullOrEmpty(avatar.DiagnosticNotice))GUILayout.Label(avatar.DiagnosticNotice);
        }
        bool audioGui=GUI.enabled;GUI.enabled=audioGui&&!avatar.Running;
        int selectedMode=GUILayout.SelectionGrid(avatar.AudioModeOverride.HasValue?(int)avatar.AudioModeOverride.Value+1:0,AudioModes,2);
        avatar.AudioModeOverride=selectedMode==0?(UChatAudioMode?)null:(UChatAudioMode)(selectedMode-1);
        GUI.enabled=audioGui;
        var cal=avatar.CalibrationSnapshot;
        if(cal.Active){
            GUILayout.Label($"Step {cal.Stage}/3 | {cal.Instruction}");
            var timerStyle=new GUIStyle(GUI.skin.label){fontSize=36,alignment=TextAnchor.MiddleCenter};
            GUILayout.Label(cal.Timer,timerStyle);
            void Bar(double value,string label){var rect=GUILayoutUtility.GetRect(10,18,GUILayout.ExpandWidth(true));GUI.Box(rect,"");if(Event.current.type==EventType.Repaint){var before=GUI.color;GUI.color=new Color(.1f,.7f,.55f);GUI.DrawTexture(new Rect(rect.x,rect.y,rect.width*(float)Math.Max(0,Math.Min(1,value)),rect.height),Texture2D.whiteTexture);GUI.color=before;}GUI.Label(rect,label);}
            Bar(cal.Progress,"Progress");Bar(cal.MicMeter,$"Mic {cal.MicDbfs:F1} dBFS");
        }
        if(!string.IsNullOrEmpty(avatar.AudioDiagnostics))GUILayout.Label(avatar.AudioDiagnostics);


        if(GUILayout.Button(avatar.Running?"切断":"接続")){if(avatar.Running)avatar.StopChat();else _=avatar.StartChatAsync();}
        avatar.Muted=GUILayout.Toggle(avatar.Muted,"Mute microphone");
        if(GUILayout.Button("Interrupt response"))avatar.Interrupt();
        if(GUILayout.Button(avatar.TextTestActive?"Hide test emotion text":"Test emotion text"))avatar.TestEmotionText();
        if(!string.IsNullOrEmpty(avatar.TextTestStatus))GUILayout.Label(avatar.TextTestStatus);
        if(avatar.InteractionView!=null){var i=avatar.InteractionView;i.interactionEnabled=GUILayout.Toggle(i.interactionEnabled,"Natural interaction");i.Interaction.Speech.Enabled=GUILayout.Toggle(i.Interaction.Speech.Enabled,"Touch speech");i.debugDisplay=GUILayout.Toggle(i.debugDisplay,"Interaction debug");if(i.debugDisplay)GUILayout.Label("Touch: "+i.Interaction.LastTouch+" / "+i.Interaction.LastDirection+" / visible="+i.Interaction.UserVisible);}
        showView=GUILayout.Toggle(showView,"View settings");
        text=GUILayout.TextField(text);if(GUILayout.Button("Send")&&avatar.SendText(text))text="";
        GUILayout.Label("You: "+avatar.UserText);GUILayout.Label("Avatar: "+avatar.AssistantText);GUILayout.EndArea();
        if(!showView)return;
        // A separate panel keeps conversation controls unchanged.
        GUILayout.BeginArea(new Rect(Mathf.Max(12,Screen.width-312),12,300,Mathf.Max(100,Screen.height-24)),GUI.skin.box);
        settingsScroll=GUILayout.BeginScrollView(settingsScroll);
        GUILayout.Label("View settings");
        bool viewGui=GUI.enabled; GUI.enabled=viewGui&&manageView;
        if(!manageView) GUILayout.Label("Camera / lighting controlled by the scene.");
        float k=Slider("Key light",view.KeyLight,0,2), a=Slider("Ambient light",view.Ambient,0,1), d=Slider("Camera distance (m)",view.Distance,.7f,6), h=Slider("Camera height (m)",view.Height,0,2.5f), y=Slider("View yaw (deg)",view.Yaw,-180,180);
        if(k!=view.KeyLight||a!=view.Ambient||d!=view.Distance||h!=view.Height||y!=view.Yaw){view.KeyLight=k;view.Ambient=a;view.Distance=d;view.Height=h;view.Yaw=y;ApplyView();viewStatus="Unsaved changes";}
        GUI.enabled=viewGui;
        GridPanel();
        if(GUILayout.Button("Save view")){try{view.Save(configPath);viewStatus="View saved";}catch(Exception e){viewStatus="Save failed: "+e.GetType().Name;}}
        if(GUILayout.Button("Reset view")){view=AvatarViewSettings.Defaults();ApplyView();ApplyGrid();viewStatus="Defaults (not saved)";}
        if(viewStatus.Length>0)GUILayout.Label(viewStatus);
        if (manageView) DisplayPanel();
        GUILayout.EndScrollView();
        GUILayout.EndArea();
    }
}
