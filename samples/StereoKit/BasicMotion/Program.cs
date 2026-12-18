using System.Diagnostics;
using MotionAI.DotNet;
using MotionAI.StereoKit;
using StereoKit;

if (args.Length < 2) throw new ArgumentException("Provide VRM and VRMA paths");
var clip = MotionClip.Read(args[1]);
if (!SK.Initialize(new SKSettings { appName = "MotionAI Basic Motion", mode = args.Contains("--xr") ? AppMode.XR : AppMode.Simulator }))
    return 1;
try
{
    var avatar = new VrmAvatar(args[0]);
    var player = new MotionPlayer { Loop = true };
    player.Play(clip, 0);
    var clock = Stopwatch.StartNew();
    double last = clock.Elapsed.TotalSeconds;
    SK.Run(() =>
    {
        double now = clock.Elapsed.TotalSeconds;
        player.Update((float)Math.Clamp(now - last, 0, .1));
        last = now;
        avatar.Apply(player.Current);
        avatar.Draw(new Vec3(0, -1.4f, -2.5f), player.Travel);
    });
    return 0;
}
finally { SK.Shutdown(); }
