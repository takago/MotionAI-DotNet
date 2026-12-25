using global::VoiceEngine.StereoKit;
using System.Diagnostics;
using MotionAI.Core.Avatar;
using VoiceEngine.Core.Realtime;
using MotionAI.StereoKit;
using StereoKit;

namespace LLMChat.StereoKit;

public static class LLMChatApp
{
public static int Run(string vrmPath,string configPath,string microphone,bool xr,
    AvatarSettings? providedSettings=null,Func<bool>? canRecord=null,Func<bool>? shouldStop=null,
    Func<int>? pauseRevision=null,bool androidFloor=false,
    Func<bool>? hasTtsSetup=null,Func<string>? prepareTtsSetup=null,Action? clearTtsSetup=null)
{
    var settings=providedSettings;
    if(settings==null){using var file=File.OpenRead(configPath);settings=AvatarSettings.Read(file);}
    if(!SK.Initialize(new SKSettings{appName="LLMChat",mode=xr?AppMode.XR:AppMode.Simulator,
        origin=androidFloor?OriginMode.Floor:OriginMode.Local,noFlatscreenFallback=androidFloor,
        depthMode=AndroidXrRenderDefaults.Depth(androidFloor)}))return 1;
try{
    AndroidXrRenderDefaults.ApplyClip(androidFloor);
    var uiFont=new StereoKitUiFont();
    var model=new VrmAvatar(vrmPath);
    var performanceView=new StereoKitPerformanceView(model,uiFont,vrmPath,true);
    using var motion=new StereoKitAvatarMotion(model,settings.Motion){NaturalInteraction=true,SimulatorMouse=!xr};
    // Use the same frame timeline and world-space renderer as analyzed emotion text.
    var testFrame = PerformancePresentation.TestFrame;
    bool textTestActive = false;
    string textTestStatus = "";
    var view=AvatarViewSettings.Load(configPath,true,out string viewStatus);
    var originalLight=Renderer.SkyLight;float baseYaw=model.YawDegrees;
    var viewPanel=new global::StereoKit.Pose(new Vec3(-.45f,androidFloor?1.52f:.12f,-.9f),Quat.Identity);
    bool showView=false;
    int gridBuiltSize=0;
    AvatarFloorGrid.Line[] gridLines=Array.Empty<AvatarFloorGrid.Line>();
    void DrawGrid(Vec3 stage){
        if(!view.ShowGrid)return;
        if(gridBuiltSize!=view.GridSize){gridLines=AvatarFloorGrid.Build(view.GridSize);gridBuiltSize=view.GridSize;}
        // Stage is the fixed display origin, not the player's accumulated travel.
        // The height/distance view controls move the stage, never the tracked head.
        var floor=stage+new Vec3(0,-.005f,0);
        foreach(var line in gridLines){
            byte gray=AvatarFloorGrid.Gray(line.Kind);
            Lines.Add(floor+new Vec3(line.X1,0,line.Z1),floor+new Vec3(line.X2,0,line.Z2),new Color32(gray,gray,gray,255),AvatarFloorGrid.Width(line.Kind));
        }
    }
    // Preserve StereoKit's original light at default settings. Separate its
    // uniform SH coefficient and directional contrast, rather than change materials.
    void ApplyView(){
        view.Normalize();model.YawDegrees=baseYaw+view.Yaw;
        var sh=originalLight;float k=view.KeyLight/.8f,a=view.Ambient/.35f;
        sh.coefficient1=originalLight.coefficient1*((k+a)*.5f);
        sh.coefficient2=originalLight.coefficient2*k;sh.coefficient3=originalLight.coefficient3*k;
        sh.coefficient4=originalLight.coefficient4*k;sh.coefficient5=originalLight.coefficient5*k;
        sh.coefficient6=originalLight.coefficient6*k;sh.coefficient7=originalLight.coefficient7*k;
        sh.coefficient8=originalLight.coefficient8*k;sh.coefficient9=originalLight.coefficient9*k;
        Renderer.SkyLight=sh;
    }
    void Slider(string name,ref float value,float min,float max,float step){UI.Label($"{name}: {value:F2}");UI.HSlider(name,ref value,min,max,step);}
    ApplyView();
    RealtimeEngine? chat=null;AvatarSession? avatar=null;StereoKitRealtimeAudio? audio=null;Task? connection=null;bool connectionStarted=false;
    motion.Interaction.Speech.Request=line=>chat?.TrySpeakTouch(line)==true;
    RealtimeAudioMode? audioModeOverride=null;var configuredMode=settings.Chat.AudioMode;
    string text="",error="";var origin=new Vec3(0,(androidFloor?1.4f:0)-view.Height,-view.Distance);var panel=new global::StereoKit.Pose(new Vec3(.45f,androidFloor?1.52f:.12f,-.9f),Quat.Identity);
    string TtsPath()=>Path.Combine(Path.GetDirectoryName(configPath)??".",AudioSetup.ConfigName);
    bool HasTts()=>hasTtsSetup?.Invoke()??File.Exists(TtsPath());
    void Stop(){try{motion.Interaction.Speech.Reset();textTestActive=false;textTestStatus="";audio?.Dispose();audio=null;avatar?.Dispose();avatar=null;chat?.Dispose();chat=null;if(connection!=null)_=connection.ContinueWith(t=>{_=t.Exception;},TaskScheduler.Default);connection=null;connectionStarted=false;motion.Stop();}finally{clearTtsSetup?.Invoke();}}
    void Start(){Stop();error="";if(canRecord?.Invoke()==false){error="Microphone permission required; restart after granting permission";return;}var sessionSettings=new AvatarSettings{Motion=settings.Motion,Llm=settings.Llm,Performance=settings.Performance,Chat=settings.Chat.WithAudioMode(audioModeOverride??configuredMode)};chat=new RealtimeEngine(sessionSettings.Chat);avatar=new AvatarSession(chat,motion,sessionSettings,performanceView.Expressions,performanceView.SupportsText);try{audio=new StereoKitRealtimeAudio(chat);audio.Start(microphone,androidFloor?Path.Combine(Path.GetDirectoryName(configPath)!,"aec"):null);}catch(Exception e){Stop();error=e.GetType().Name;}}
    string[] micDevices=Array.Empty<string>();
    bool setupConfirm=false;
    bool micMenuOpen=false;
    int micMenuPage=0;
    const int micMenuPageSize=6;
    string diagnosticNotice="",savedProfileInfo="";
    void StartDiagnostic(bool setup=false){Stop();error="";diagnosticNotice="";if(setup)savedProfileInfo="";if(setup&&androidFloor&&!HasTts()){error="TTS設定がありません．";return;}if(canRecord?.Invoke()==false){error="マイクの利用許可が必要です．";return;}
        try{chat=new RealtimeEngine(settings.Chat.WithAudioMode(RealtimeAudioMode.AecFullDuplex));chat.AudioProcessing.Diagnostic=new AudioDiagnostic();audio=new StereoKitRealtimeAudio(chat);audio.Start(microphone,androidFloor?Path.Combine(Path.GetDirectoryName(configPath)!,"aec"):null);if(setup)chat.AudioProcessing.Diagnostic.BeginSetup(prepareTtsSetup?.Invoke()??TtsPath(),settings.Chat);}catch(Exception e){Stop();error="音声診断を開始できません（"+e.GetType().Name+"）．";}}
    int seenPause=pauseRevision?.Invoke()??0;
    var clock=Stopwatch.StartNew();double last=clock.Elapsed.TotalSeconds;
    // Own the Step loop so app/audio cleanup precedes the single SK.Shutdown below.
    Action frame=()=>{
        if(shouldStop?.Invoke()==true){SK.Quit();return;}
        int paused=pauseRevision?.Invoke()??0;if(paused!=seenPause){seenPause=paused;Stop();error="Paused; reconnect when ready";}
        using var fontScope=uiFont.Push();
        origin=new Vec3(0,(androidFloor?1.4f:0)-view.Height,-view.Distance);
        double now=clock.Elapsed.TotalSeconds;float dt=(float)Math.Clamp(now-last,0,.1);last=now;
        try{audio?.Tick(origin+new Vec3(0,1.5f,0));if(chat!=null&&audio!=null&&!connectionStarted&&chat.AudioProcessing.Diagnostic==null){connectionStarted=true;connection=avatar!.ConnectAsync();}if(connection?.IsCompleted==true){connection.GetAwaiter().GetResult();connection=null;}if(chat?.Connected==true)avatar?.Tick();if(audio!=null&&connectionStarted&&connection==null&&chat?.Connected!=true){Stop();error="Disconnected; connect again";}}catch(Exception e){Stop();error=e.GetType().Name;}
        DrawGrid(origin);
        UI.WindowBegin("LLMChat",ref panel,new Vec2(.4f,0));UI.Label(uiFont.Available?"音声対話 / Voice chat":"Voice chat (Japanese font unavailable)");UI.Label(chat?.Status??"Disconnected");UI.Label(avatar?.MotionStatus??motion.Status);
        if(chat?.AudioProcessing.Diagnostic is { } diagnostic){
            if(diagnostic.Setup is { } setup){
                UI.Label(setup.Heading);UI.Text(setup.Instruction,TextAlign.TopLeft);
                string readingText=setup.ReadingText;
                if(!string.IsNullOrEmpty(readingText)){
                    UI.Label("読み上げる文章");
                    if(uiFont.Available)UI.PushTextStyle(uiFont.CalibrationReadingStyle);
                    try{UI.Text("「"+readingText+"」",TextAlign.TopLeft);}
                    finally{if(uiFont.Available)UI.PopTextStyle();}
                }
                if(uiFont.Available)UI.PushTextStyle(uiFont.CalibrationTimerStyle);UI.Label(setup.Timer);if(uiFont.Available)UI.PopTextStyle();
                UI.Label("進捗 ["+setup.Progress+"]"+(setup.Succeeded?" 100%":""));UI.Label("マイク ["+setup.Meter+"]");UI.Text(setup.Report,TextAlign.TopLeft);
                if(setup.CanSaveEchoDiagnostic&&UI.Button("エコー診断データを保存"))setup.SaveEchoDiagnostic();
                if(setup.CanRetryStage&&UI.Button("この段階を再測定する"))setup.RetryStage();
                if(UI.Button(setup.Busy?"中止":"閉じる"))Stop();
            }else{
            UI.Label("詳細な音声診断（AEC・ネットワークなし）");UI.Label(diagnostic.Instruction);UI.Label(diagnostic.Timer);UI.Label("Mic ["+diagnostic.Meter+"]");UI.Label(diagnostic.Waveform);UI.Label(diagnostic.Status);
            if(!diagnostic.Busy){
                if(UI.Button("マイクテスト"))diagnostic.Start("Mic");
                if(UI.Button("スピーカー：雑音"))diagnostic.Start("Noise");
                if(UI.Button("スピーカー：スイープ"))diagnostic.Start("Sweep");
                if(UI.Button("スピーカー：疑似音声"))diagnostic.Start("Speech-like");
                if(diagnostic.HasRecording){if(UI.Button("録音を再生"))diagnostic.Play();if(UI.Button("遅延・相関を分析"))diagnostic.Analyze();if(UI.Button("WAV・レポートを保存")){try{diagnosticNotice=diagnostic.Save(Path.Combine(androidFloor?Path.GetDirectoryName(configPath)!:Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MotionAI","audio-diagnostics"));}catch(Exception e){diagnosticNotice="Save failed: "+e.GetType().Name;}}}
            }
            UI.Label(diagnosticNotice);if(UI.Button("診断を閉じる"))Stop();
            }
        }else{
        if(chat==null){
            if(UI.Button((micMenuOpen?"[-] Mic: ":"[+] Mic: ")+(microphone=="default"?"システム既定":microphone))){
                micMenuOpen=!micMenuOpen;
                if(micMenuOpen){micDevices=Microphone.GetDevices()??Array.Empty<string>();micMenuPage=0;}
            }
            if(micMenuOpen){
                UI.Label("マイクを選択");
                if(UI.Button((microphone=="default"?"(*) ":"( ) ")+"システム既定")){
                    microphone="default";micMenuOpen=false;savedProfileInfo="";
                }
                int pageCount=Math.Max(1,(micDevices.Length+micMenuPageSize-1)/micMenuPageSize);
                micMenuPage=Math.Max(0,Math.Min(micMenuPage,pageCount-1));
                for(int m=micMenuPage*micMenuPageSize;m<Math.Min(micDevices.Length,(micMenuPage+1)*micMenuPageSize);m++){
                    string device=micDevices[m];
                    if(UI.Button((microphone==device?"(*) ":"( ) ")+(m+1)+". "+device)){
                        microphone=device;micMenuOpen=false;savedProfileInfo="";
                    }
                }
                if(micDevices.Length==0)UI.Label("マイクが見つかりません．");
                if(pageCount>1){
                    UI.Label($"Page {micMenuPage+1}/{pageCount}");
                    if(micMenuPage>0&&UI.Button("前のページ"))micMenuPage--;
                    if(micMenuPage+1<pageCount&&UI.Button("次のページ"))micMenuPage++;
                }
                if(UI.Button("マイク一覧を更新")){micDevices=Microphone.GetDevices()??Array.Empty<string>();micMenuPage=0;}
                if(UI.Button("閉じる"))micMenuOpen=false;
            }
            if(setupConfirm){UI.Label("試験音声を再生します．マイク音声は外部へ送信しません．");if(UI.Button("自動調整を開始する")){setupConfirm=false;StartDiagnostic(true);}if(UI.Button("キャンセル"))setupConfirm=false;}
            else{
                UI.Text(StereoKitRealtimeAudio.HasSetupFile(microphone,androidFloor?Path.Combine(Path.GetDirectoryName(configPath)!,"aec"):null)?"調整結果ファイルあり：接続時に確認します．":"未調整：まず音声自動調整をおすすめします．",TextAlign.TopLeft);
                if(UI.Button("保存済み音声プロファイルを確認"))savedProfileInfo=StereoKitRealtimeAudio.DescribeSetup(microphone,androidFloor?Path.Combine(Path.GetDirectoryName(configPath)!,"aec"):null);
                if(savedProfileInfo.Length>0)UI.Text(savedProfileInfo,TextAlign.TopLeft);
                if(HasTts()){
                    if(androidFloor)UI.Label("TTS設定あり");
                    if(UI.Button("音声自動調整"))setupConfirm=true;
                }else{
                    UI.Text(androidFloor?"TTS設定がありません．PCで make llmchat-config を実行してください．":"TTS設定がありません．audio-setup-tts.json を設定してください．",TextAlign.TopLeft);
                    if(!androidFloor&&UI.Button("音声自動調整"))setupConfirm=true;
                }
                if(UI.Button("詳細な音声診断"))StartDiagnostic();}
            UI.Label("未調整時はAECモードで半二重保護を使用します．");
            string modeLabel=audioModeOverride?.ToString()??("Settings: "+configuredMode);
            if(UI.Button("Audio: "+modeLabel))audioModeOverride=audioModeOverride==null?RealtimeAudioMode.AecFullDuplex:audioModeOverride==RealtimeAudioMode.AecFullDuplex?RealtimeAudioMode.HalfDuplex:audioModeOverride==RealtimeAudioMode.HalfDuplex?RealtimeAudioMode.FullDuplex:(RealtimeAudioMode?)null;
        }else {
            if(chat.AudioProcessing.TraceEnabled&&UI.Button("直近60秒の音声診断を保存"))chat.AudioProcessing.SaveConversationTrace();
            UI.Label(chat.AudioProcessing.Status);


        }
        if(!setupConfirm&&chat?.AudioProcessing.Diagnostic==null&&UI.Button(chat==null?"接続":"切断")){if(chat==null)Start();else Stop();}
        if(chat!=null&&chat.AudioProcessing.Diagnostic==null){if(UI.Button(chat.MicMuted?"Unmute microphone":"Mute microphone"))chat.MicMuted=!chat.MicMuted;if(UI.Button("Interrupt response"))chat.Interrupt();UI.Input("Message",ref text);if(UI.Button("Send")&&chat.SendText(text))text="";UI.Text("You: "+chat.UserText,TextAlign.TopLeft);UI.Text("Avatar: "+chat.AssistantText,TextAlign.TopLeft);}
        if(UI.Button(textTestActive?"Hide test emotion text":"Test emotion text")){
            textTestActive=!textTestActive;
            textTestStatus=textTestActive?"Text test: waiting for draw":"";
            Console.WriteLine("[MotionAI] emotion text test "+(textTestActive?"ON":"OFF"));
        }
        if(textTestStatus.Length>0)UI.Label(textTestStatus);
        bool natural=motion.NaturalInteraction,debugInteraction=motion.Interaction.Debug;
        if(UI.Toggle("Natural interaction",ref natural))motion.NaturalInteraction=natural;
        bool touchSpeech=motion.Interaction.Speech.Enabled;if(UI.Toggle("Touch speech",ref touchSpeech))motion.Interaction.Speech.Enabled=touchSpeech;
        if(UI.Toggle("Interaction debug",ref debugInteraction))motion.Interaction.Debug=debugInteraction;
        if(debugInteraction)UI.Label($"Touch: {motion.Interaction.LastTouch} / {motion.Interaction.LastDirection} / visible={motion.Interaction.UserVisible}");
        if(UI.Button(showView?"Hide view settings":"View settings"))showView=!showView;
        } // normal conversation controls
        if(error.Length>0)UI.Label(error);if(UI.Button("Quit"))SK.Quit();UI.WindowEnd();
        if(showView){
            UI.WindowBegin("View settings",ref viewPanel,new Vec2(.32f,0));
            float k=view.KeyLight,a=view.Ambient,d=view.Distance,h=view.Height,y=view.Yaw;
            Slider("Directional light",ref k,0,2,.05f);Slider("Ambient light",ref a,0,1,.025f);
            Slider("Avatar distance (m)",ref d,.7f,6,.1f);Slider(androidFloor?"Floor calibration (m)":"Eye height (m)",ref h,0,2.5f,.05f);Slider("View yaw (deg)",ref y,-180,180,5);
            if(k!=view.KeyLight||a!=view.Ambient||d!=view.Distance||h!=view.Height||y!=view.Yaw){view.KeyLight=k;view.Ambient=a;view.Distance=d;view.Height=h;view.Yaw=y;ApplyView();viewStatus="Unsaved changes";}
            UI.Label("Floor grid (1 m)");bool visible=view.ShowGrid;
            if(UI.Toggle("Show floor grid",ref visible)){view.ShowGrid=visible;viewStatus="Unsaved changes";}
            if(UI.Button($"Grid size: {view.GridSize} m (change)")){view.GridSize=AvatarFloorGrid.NextSize(view.GridSize);viewStatus="Unsaved changes";}
            if(UI.Button("Save view")){try{view.Save(configPath);viewStatus="View saved";}catch(Exception e){viewStatus="Save failed: "+e.GetType().Name;}}
            if(UI.Button("Reset view")){view=AvatarViewSettings.Defaults(true);ApplyView();viewStatus="Defaults (not saved)";}
            if(viewStatus.Length>0)UI.Label(viewStatus);UI.WindowEnd();
        }
        motion.InteractionSuspended=chat?.AudioProcessing.Diagnostic!=null;
        motion.TouchSpeechBlocked=chat?.Connected!=true||chat.Busy||chat.PlaybackActive;
        motion.Tick(dt,origin,()=>performanceView.ApplyExpressions(motion.Interaction.MixExpressions(avatar?.ExpressionWeights),chat?.Audio.Level??0));
        performanceView.Draw(textTestActive ? testFrame : avatar?.EmotionText ?? motion.Interaction.Speech.Text,origin,motion.Travel,textTestActive);
        if(textTestActive)textTestStatus=performanceView.TextDrawStatus;
    };
    try{while(SK.Step(frame)) { }}finally{Stop();}
    return 0;
}finally{SK.Shutdown();}
}
}
