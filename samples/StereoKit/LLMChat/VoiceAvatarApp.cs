using System.Diagnostics;
using MotionAI.DotNet.Avatar;
using MotionAI.DotNet.UChat;
using MotionAI.StereoKit;
using StereoKit;

namespace MotionAI.VoiceAvatar;

public static class VoiceAvatarApp
{
public static int Run(string vrmPath,string configPath,string microphone,bool xr,
    AvatarSettings? providedSettings=null,Func<bool>? canRecord=null,Func<bool>? shouldStop=null,
    Func<int>? pauseRevision=null,bool androidFloor=false)
{
    var settings=providedSettings;
    if(settings==null){using var file=File.OpenRead(configPath);settings=AvatarSettings.Read(file);}
    if(!SK.Initialize(new SKSettings{appName="MotionAI LLMChat",mode=xr?AppMode.XR:AppMode.Simulator,
        origin=androidFloor?OriginMode.Floor:OriginMode.Local,noFlatscreenFallback=androidFloor}))return 1;
try{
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
    UChatEngine? chat=null;AvatarSession? avatar=null;StereoKitUChatAudio? audio=null;Task? connection=null;bool connectionStarted=false;
    motion.Interaction.Speech.Request=line=>chat?.TrySpeakTouch(line)==true;
    UChatAudioMode? audioModeOverride=null;var configuredMode=settings.Chat.AudioMode;
    string text="",error="";var origin=new Vec3(0,(androidFloor?1.4f:0)-view.Height,-view.Distance);var panel=new global::StereoKit.Pose(new Vec3(.45f,androidFloor?1.52f:.12f,-.9f),Quat.Identity);
    void Stop(){motion.Interaction.Speech.Reset();textTestActive=false;textTestStatus="";audio?.Dispose();audio=null;avatar?.Dispose();avatar=null;chat?.Dispose();chat=null;if(connection!=null)_=connection.ContinueWith(t=>{_=t.Exception;},TaskScheduler.Default);connection=null;connectionStarted=false;motion.Stop();}
    void Start(){Stop();error="";if(canRecord?.Invoke()==false){error="Microphone permission required; restart after granting permission";return;}var sessionSettings=new AvatarSettings{Motion=settings.Motion,Llm=settings.Llm,Performance=settings.Performance,Chat=settings.Chat.WithAudioMode(audioModeOverride??configuredMode)};chat=new UChatEngine(sessionSettings.Chat);avatar=new AvatarSession(chat,motion,sessionSettings,performanceView.Expressions,performanceView.SupportsText);try{audio=new StereoKitUChatAudio(chat);audio.Start(microphone,androidFloor?Path.Combine(Path.GetDirectoryName(configPath)!,"aec"):null);}catch(Exception e){Stop();error=e.GetType().Name;}}
    int seenPause=pauseRevision?.Invoke()??0;
    var clock=Stopwatch.StartNew();double last=clock.Elapsed.TotalSeconds;
    try{SK.Run(()=>{
        if(shouldStop?.Invoke()==true){Stop();SK.Quit();return;}
        int paused=pauseRevision?.Invoke()??0;if(paused!=seenPause){seenPause=paused;Stop();error="Paused; reconnect when ready";}
        using var fontScope=uiFont.Push();
        origin=new Vec3(0,(androidFloor?1.4f:0)-view.Height,-view.Distance);
        double now=clock.Elapsed.TotalSeconds;float dt=(float)Math.Clamp(now-last,0,.1);last=now;
        try{audio?.Tick(origin+new Vec3(0,1.5f,0));if(chat!=null&&audio!=null&&!connectionStarted&&!chat.AudioProcessing.CalibrationActive){connectionStarted=true;connection=avatar!.ConnectAsync();}if(connection?.IsCompleted==true){connection.GetAwaiter().GetResult();connection=null;}if(chat?.Connected==true)avatar?.Tick();if(audio!=null&&connectionStarted&&connection==null&&chat?.Connected!=true){Stop();error="Disconnected; connect again";}}catch(Exception e){Stop();error=e.GetType().Name;}
        DrawGrid(origin);
        UI.WindowBegin("LLMChat",ref panel,new Vec2(.4f,0));UI.Label(uiFont.Available?"音声対話 / Voice chat":"Voice chat (Japanese font unavailable)");UI.Label(chat?.AudioProcessing.CalibrationActive==true?"Audio calibration":chat?.Status??"Disconnected");UI.Label(avatar?.MotionStatus??motion.Status);
        if(chat==null){
            string modeLabel=audioModeOverride?.ToString()??("Settings: "+configuredMode);
            if(UI.Button("Audio: "+modeLabel))audioModeOverride=audioModeOverride==null?UChatAudioMode.AecFullDuplex:audioModeOverride==UChatAudioMode.AecFullDuplex?UChatAudioMode.HalfDuplex:audioModeOverride==UChatAudioMode.HalfDuplex?UChatAudioMode.FullDuplex:(UChatAudioMode?)null;
        }else {UI.Label(chat.AudioProcessing.Status);if(audio!=null&&chat.AudioProcessing.Mode==UChatAudioMode.AecFullDuplex&&!chat.AudioProcessing.CalibrationActive&&UI.Button("Recalibrate audio")){if(!audio.Recalibrate())error="Wait until the conversation is idle";else error="";}}
        if(UI.Button(chat==null?"Connect":"Disconnect")){if(chat==null)Start();else Stop();}
        if(chat!=null){if(UI.Button(chat.MicMuted?"Unmute microphone":"Mute microphone"))chat.MicMuted=!chat.MicMuted;if(UI.Button("Interrupt response"))chat.Interrupt();UI.Input("Message",ref text);if(UI.Button("Send")&&chat.SendText(text))text="";UI.Text("You: "+chat.UserText,TextAlign.TopLeft);UI.Text("Avatar: "+chat.AssistantText,TextAlign.TopLeft);}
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
        motion.TouchSpeechBlocked=chat?.Connected!=true||chat.AudioProcessing.CalibrationActive||chat.Busy||chat.PlaybackActive;
        motion.Tick(dt,origin,()=>performanceView.ApplyExpressions(motion.Interaction.MixExpressions(avatar?.ExpressionWeights),chat?.Audio.Level??0));
        performanceView.Draw(textTestActive ? testFrame : avatar?.EmotionText ?? motion.Interaction.Speech.Text,origin,motion.Travel,textTestActive);
        if(textTestActive)textTestStatus=performanceView.TextDrawStatus;
    });}finally{Stop();}
    return 0;
}finally{SK.Shutdown();}
}
}
