using System.Diagnostics;
using MotionAI.DotNet.Avatar;
using MotionAI.DotNet.UChat;
using MotionAI.StereoKit;
using StereoKit;

if(args.Length!=4||args[3] is not ("--simulator" or "--xr")){Console.Error.WriteLine("VoiceAvatar avatar.vrm avatar.json microphone --simulator|--xr");return 1;}
using var file=File.OpenRead(args[1]);var settings=AvatarSettings.Read(file);
if(!SK.Initialize(new SKSettings{appName="MotionAI VoiceAvatar",mode=args[3]=="--xr"?AppMode.XR:AppMode.Simulator}))return 1;
try{
    using var motion=new StereoKitAvatarMotion(new VrmAvatar(args[0]),settings.Motion);
    UChatEngine? chat=null;AvatarSession? avatar=null;StereoKitUChatAudio? audio=null;Task? connection=null;
    string text="",error="";var origin=new Vec3(0,-1.4f,-2.5f);var panel=new global::StereoKit.Pose(new Vec3(.45f,.12f,-.9f),Quat.Identity);
    void Stop(){audio?.Dispose();audio=null;avatar?.Dispose();avatar=null;chat?.Dispose();chat=null;if(connection!=null)_=connection.ContinueWith(t=>{_=t.Exception;},TaskScheduler.Default);connection=null;motion.Stop();}
    void Start(){Stop();error="";chat=new UChatEngine(settings.Chat);avatar=new AvatarSession(chat,motion);connection=avatar.ConnectAsync();}
    var clock=Stopwatch.StartNew();double last=clock.Elapsed.TotalSeconds;
    try{SK.Run(()=>{
        double now=clock.Elapsed.TotalSeconds;float dt=(float)Math.Clamp(now-last,0,.1);last=now;
        try{if(connection?.IsCompleted==true){connection.GetAwaiter().GetResult();connection=null;audio=new StereoKitUChatAudio(chat!);audio.Start(args[2]);}avatar?.Tick();audio?.Tick(origin+new Vec3(0,1.5f,0));if(audio!=null&&chat?.Connected!=true){Stop();error="Disconnected; connect again";}}catch(Exception e){Stop();error=e.GetType().Name;}
        motion.Tick(dt,origin);
        UI.WindowBegin("VoiceAvatar",ref panel,new Vec2(.4f,0));UI.Label(chat?.Status??"Disconnected");UI.Label(avatar?.MotionStatus??motion.Status);
        if(UI.Button(chat==null?"Connect":"Disconnect")){if(chat==null)Start();else Stop();}
        if(chat!=null){if(UI.Button(chat.MicMuted?"Unmute microphone":"Mute microphone"))chat.MicMuted=!chat.MicMuted;if(UI.Button("Interrupt response"))chat.Interrupt();UI.Input("Message",ref text);if(UI.Button("Send")&&chat.SendText(text))text="";UI.Text("You: "+chat.UserText,TextAlign.TopLeft);UI.Text("Avatar: "+chat.AssistantText,TextAlign.TopLeft);}
        if(error.Length>0)UI.Label(error);if(UI.Button("Quit"))SK.Quit();UI.WindowEnd();
    });}finally{Stop();}
    return 0;
}finally{SK.Shutdown();}
