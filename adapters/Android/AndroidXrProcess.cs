using Android.App;
using Android.Util;
using global::StereoKit;
using AndroidProcess = Android.OS.Process;

namespace MotionAI.AndroidSupport;

/// <summary>
/// One XR renderer per Android app process. Quest testing showed that a fresh
/// process avoids a duplicate image after relaunch. Do not recycle on pause:
/// the system menu, permission dialog and document picker can temporarily cover XR.
/// </summary>
internal sealed class AndroidXrProcess
{
    const string Tag = "MotionAI-XR";
    // Intentionally never cleared: once a renderer exits, recycle this process.
    static AndroidXrProcess? owner;
    int stopping;

    public static void Trace(Activity activity, string state) =>
        Android.Util.Log.Info(Tag, $"pid={AndroidProcess.MyPid()} task={activity.TaskId} activity={activity.GetHashCode():x} {state}");

    public void RequestStop() => Interlocked.Exchange(ref stopping, 1);
    bool StopRequested() => Volatile.Read(ref stopping) != 0;

    public static AndroidXrProcess? Start(Activity activity, Action<Func<bool>> run,
        Action? notifyFailure = null)
    {
        var instance = new AndroidXrProcess();
        var previous = Interlocked.CompareExchange(ref owner, instance, null);
        if (previous != null)
        {
            // A new Activity can arrive before the old XR thread finishes.
            // Never let it touch process-global StereoKit or asset state.
            Trace(activity, "duplicate Activity during XR lifetime; requesting old renderer stop; relaunch after exit");
            previous.RequestStop();
            activity.Finish();
            return null;
        }

        void FinishAndRecycle()
        {
            activity.RunOnUiThread(() =>
            {
                try
                {
                    Trace(activity, "XR worker finished; finish Activity and recycle app process");
                    if (!activity.IsFinishing && !activity.IsDestroyed) activity.Finish();
                }
                finally
                {
                    // Only this APK's process is killed, after its XR cleanup.
                    // A new launcher start will get a clean native/managed runtime.
                    AndroidProcess.KillProcess(AndroidProcess.MyPid());
                }
            });
        }

        void ReportFailure(Exception error)
        {
            // Do not log settings, exception messages or credentials.
            Android.Util.Log.Error(Tag, "XR worker failed: " + error.GetType().Name);
            if (notifyFailure != null)
                activity.RunOnUiThread(() => { if (!activity.IsDestroyed && !activity.IsFinishing) notifyFailure(); });
        }

        var thread = new Thread(() =>
        {
            try
            {
                Trace(activity, $"XR worker start managedThread={Environment.CurrentManagedThreadId}");
                if (!instance.StopRequested())
                {
                    SK.AndroidActivity = activity;
                    run(instance.StopRequested);
                }
            }
            catch (Exception error) { ReportFailure(error); }
            finally { FinishAndRecycle(); }
        }) { Name = "MotionAI XR" };
        try { thread.Start(); }
        catch (Exception error)
        {
            ReportFailure(error);
            FinishAndRecycle();
        }
        return instance;
    }
}
