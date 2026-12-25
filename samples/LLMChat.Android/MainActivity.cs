using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Widget;
using MotionAI.AndroidSupport;
using MotionAI.Core.Avatar;
using LLMChat.StereoKit;

namespace LLMChat.AndroidApp;

[Activity(Name="jp.takago.motionai.llmchat.MainActivity", Label="LLMChat", MainLauncher=true,
    Exported=true, LaunchMode=LaunchMode.SingleTask, ConfigurationChanges=ConfigChanges.Orientation|ConfigChanges.ScreenSize|ConfigChanges.KeyboardHidden,
    Theme="@android:style/Theme.Material.NoActionBar.Fullscreen")]
[IntentFilter(new[]{Intent.ActionMain},Categories=new[]{Intent.CategoryLauncher,"com.oculus.intent.category.VR"})]
public sealed class MainActivity : Activity
{
    AndroidXrProcess? xr;
    bool launchAttempted;
    int pauseRevision;
    bool CanRecord()=>CheckSelfPermission(global::Android.Manifest.Permission.RecordAudio)==Permission.Granted;
    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        AndroidXrProcess.Trace(this,"OnCreate");
        _=GetExternalFilesDir(null); // Creates ADB staging folder even on first launch.
        if(!CanRecord())RequestPermissions(new[]{global::Android.Manifest.Permission.RecordAudio},1);
        else LaunchLLMChat();
    }
    public override void OnRequestPermissionsResult(int requestCode,string[] permissions,Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode,permissions,grantResults);
        if(requestCode==1)LaunchLLMChat(); // Offline view remains usable if denied.
    }
    void LaunchLLMChat()
    {
        if(launchAttempted||IsFinishing||IsDestroyed)return;
        launchAttempted=true;
        xr=AndroidXrProcess.Start(this,shouldStop=>{
            string dir=FilesDir!.AbsolutePath;
            var external=GetExternalFilesDir(null);
            using var tts=new AndroidTtsSettings(dir,CacheDir!.AbsolutePath);
            tts.Import(external?.AbsolutePath);
            var store=new AndroidAvatarSettings(dir);
            AvatarSettings settings=store.Load(external?.AbsolutePath);
            string dest=Path.Combine(dir,"avatar.vrm"),tmp=dest+".tmp";
            try{using(var src=Assets!.Open("avatar.vrm"))using(var dst=File.Create(tmp))src.CopyTo(dst);File.Move(tmp,dest,true);}
            finally{if(File.Exists(tmp))File.Delete(tmp);}
            Directory.SetCurrentDirectory(dir);
            if(shouldStop())return;
            // The connection settings are encrypted. This synthetic config path is only used to name avatar.view.json.
            int code=LLMChatApp.Run(dest,Path.Combine(dir,"avatar.json"),"default",true,settings,CanRecord,
                shouldStop,()=>Volatile.Read(ref pauseRevision),androidFloor:true,hasTtsSetup:tts.HasConfig,prepareTtsSetup:tts.Prepare,clearTtsSetup:tts.Clear);
            if(code!=0)throw new IOException("OpenXR initialization failed");
        },()=>Toast.MakeText(this,"LLMChat: check configuration (make llmchat-config) and OpenXR",ToastLength.Long)?.Show());
    }
    protected override void OnResume(){base.OnResume();AndroidXrProcess.Trace(this,"OnResume");}
    protected override void OnPause(){AndroidXrProcess.Trace(this,"OnPause");Interlocked.Increment(ref pauseRevision);base.OnPause();}
    protected override void OnDestroy(){AndroidXrProcess.Trace(this,"OnDestroy");xr?.RequestStop();base.OnDestroy();}
}
