using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Widget;
using global::StereoKit;
using MotionAI.DotNet.Avatar;
using MotionAI.VoiceAvatar;

namespace MotionAI.VoiceAvatar.AndroidApp;

[Activity(Name="jp.takagolab.voiceavatar.MainActivity", Label="MotionAI VoiceAvatar", MainLauncher=true,
    Exported=true, LaunchMode=LaunchMode.SingleTask, ConfigurationChanges=ConfigChanges.Orientation|ConfigChanges.ScreenSize|ConfigChanges.KeyboardHidden,
    Theme="@android:style/Theme.Material.NoActionBar.Fullscreen")]
[IntentFilter(new[]{Intent.ActionMain},Categories=new[]{Intent.CategoryLauncher,"com.oculus.intent.category.VR"})]
public sealed class MainActivity : Activity
{
    Thread? renderThread;
    int stopping,pauseRevision;
    bool CanRecord()=>CheckSelfPermission(global::Android.Manifest.Permission.RecordAudio)==Permission.Granted;
    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        _=GetExternalFilesDir(null); // Creates ADB staging folder even on first launch.
        if(!CanRecord())RequestPermissions(new[]{global::Android.Manifest.Permission.RecordAudio},1);
        else LaunchAvatar();
    }
    public override void OnRequestPermissionsResult(int requestCode,string[] permissions,Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode,permissions,grantResults);
        if(requestCode==1)LaunchAvatar(); // Offline view remains usable if denied.
    }
    void LaunchAvatar()
    {
        if(renderThread!=null||IsFinishing)return;
        string dir=FilesDir!.AbsolutePath;
        var external=GetExternalFilesDir(null);
        SK.AndroidActivity=this;
        renderThread=new Thread(()=>{
            try{
                var store=new AndroidAvatarSettings(dir);
                AvatarSettings settings=store.Load(external?.AbsolutePath);
                string dest=Path.Combine(dir,"avatar.vrm"),tmp=dest+".tmp";
                try{using(var src=Assets!.Open("avatar.vrm"))using(var dst=File.Create(tmp))src.CopyTo(dst);File.Move(tmp,dest,true);}
                finally{if(File.Exists(tmp))File.Delete(tmp);}
                Directory.SetCurrentDirectory(dir);
                // The connection settings are encrypted. This synthetic config path is only used to name avatar.view.json.
                int code=VoiceAvatarApp.Run(dest,Path.Combine(dir,"avatar.json"),"default",true,settings,CanRecord,
                    ()=>Volatile.Read(ref stopping)!=0,()=>Volatile.Read(ref pauseRevision),androidFloor:true);
                if(code!=0)throw new IOException("OpenXR initialization failed");
            }catch(Exception e){
                // Never log exception messages or settings: they may contain URLs or credentials.
                global::Android.Util.Log.Error("VoiceAvatar", "Startup failed: "+e.GetType().Name+"; check ADB config and OpenXR");
                RunOnUiThread(()=>Toast.MakeText(this,"VoiceAvatar: check configuration (make voiceavatar-config) and OpenXR",ToastLength.Long)?.Show());
            }finally{RunOnUiThread(()=>Finish());}
        });renderThread.Start();
    }
    protected override void OnPause(){Interlocked.Increment(ref pauseRevision);base.OnPause();}
    protected override void OnDestroy(){Interlocked.Exchange(ref stopping,1);base.OnDestroy();}
}
