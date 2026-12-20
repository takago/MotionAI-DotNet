using MotionAI.VoiceAvatar;

if(args.Length!=4||args[3] is not ("--simulator" or "--xr")){Console.Error.WriteLine("VoiceAvatar avatar.vrm avatar.json microphone --simulator|--xr");return 1;}
return VoiceAvatarApp.Run(args[0],args[1],args[2],args[3]=="--xr");
