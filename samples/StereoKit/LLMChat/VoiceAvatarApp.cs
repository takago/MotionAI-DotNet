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
    var performanceView=new StereoKitPerformanceView(model,uiFont,vrmPath,settings.Llm.Enabled&&settings.Performance.Resolve(settings.SpeechMotion).Expression!="off");
    using var motion=new StereoKitAvatarMotion(model,settings.Motion);
    // Use the same frame timeline and world-space renderer as analyzed emotion text.
    var testFrame = new EmotionTextFrame("やっほー！",1f,0f,1.2f,1f,.68f,.25f);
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
    UChatEngine? chat=null;AvatarSession? avatar=null;StereoKitUChatAudio? audio=null;Task? connection=null;
    string text="",error="";var origin=new Vec3(0,(androidFloor?1.4f:0)-view.Height,-view.Distance);var panel=new global::StereoKit.Pose(new Vec3(.45f,androidFloor?1.52f:.12f,-.9f),Quat.Identity);
    void Stop(){textTestActive=false;textTestStatus="";audio?.Dispose();audio=null;avatar?.Dispose();avatar=null;chat?.Dispose();chat=null;if(connection!=null)_=connection.ContinueWith(t=>{_=t.Exception;},TaskScheduler.Default);connection=null;motion.Stop();}
    void Start(){Stop();error="";if(canRecord?.Invoke()==false){error="Microphone permission required; restart after granting permission";return;}chat=new UChatEngine(settings.Chat);avatar=new AvatarSession(chat,motion,settings,performanceView.Expressions,performanceView.SupportsText);connection=avatar.ConnectAsync();}
    int seenPause=pauseRevision?.Invoke()??0;
    var clock=Stopwatch.StartNew();double last=clock.Elapsed.TotalSeconds;
    try{SK.Run(()=>{
        if(shouldStop?.Invoke()==true){Stop();SK.Quit();return;}
        int paused=pauseRevision?.Invoke()??0;if(paused!=seenPause){seenPause=paused;Stop();error="Paused; reconnect when ready";}
        using var fontScope=uiFont.Push();
        origin=new Vec3(0,(androidFloor?1.4f:0)-view.Height,-view.Distance);
        double now=clock.Elapsed.TotalSeconds;float dt=(float)Math.Clamp(now-last,0,.1);last=now;
        try{if(connection?.IsCompleted==true){connection.GetAwaiter().GetResult();connection=null;audio=new StereoKitUChatAudio(chat!);if(canRecord?.Invoke()==false)throw new UnauthorizedAccessException();audio.Start(microphone);}avatar?.Tick();audio?.Tick(origin+new Vec3(0,1.5f,0));if(audio!=null&&chat?.Connected!=true){Stop();error="Disconnected; connect again";}}catch(Exception e){Stop();error=e.GetType().Name;}
        DrawGrid(origin);
        motion.Tick(dt,origin,()=>performanceView.ApplyExpressions(avatar?.ExpressionWeights,chat?.Audio.Level??0));
        performanceView.Draw(textTestActive ? testFrame : avatar?.EmotionText,origin,motion.Travel);
        if(textTestActive)textTestStatus=performanceView.TextDrawStatus;
        UI.WindowBegin("LLMChat",ref panel,new Vec2(.4f,0));UI.Label(uiFont.Available?"音声対話 / Voice chat":"Voice chat (Japanese font unavailable)");UI.Label(chat?.Status??"Disconnected");UI.Label(avatar?.MotionStatus??motion.Status);
        if(UI.Button(chat==null?"Connect":"Disconnect")){if(chat==null)Start();else Stop();}
        if(chat!=null){if(UI.Button(chat.MicMuted?"Unmute microphone":"Mute microphone"))chat.MicMuted=!chat.MicMuted;if(UI.Button("Interrupt response"))chat.Interrupt();UI.Input("Message",ref text);if(UI.Button("Send")&&chat.SendText(text))text="";UI.Text("You: "+chat.UserText,TextAlign.TopLeft);UI.Text("Avatar: "+chat.AssistantText,TextAlign.TopLeft);}
        if(UI.Button(textTestActive?"Hide test emotion text":"Test emotion text")){
            textTestActive=!textTestActive;
            textTestStatus=textTestActive?"Text test: waiting for draw":"";
            Console.WriteLine("[MotionAI] emotion text test "+(textTestActive?"ON":"OFF"));
        }
        if(textTestStatus.Length>0)UI.Label(textTestStatus);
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
    });}finally{Stop();}
    return 0;
}finally{SK.Shutdown();}
}
}
