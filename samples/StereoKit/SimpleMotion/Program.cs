using System.Diagnostics;
using MotionAI.DotNet;
using MotionAI.StereoKit;
using StereoKit;

if (args.Length != 4 || args[2] is not ("--single" or "--continuous") || args[3] is not ("--simulator" or "--xr"))
{
    Console.Error.WriteLine("Usage: SimpleMotion avatar.vrm settings.json --single|--continuous --simulator|--xr");
    return 1;
}
var settings = new EngineConnectionSettings();
try
{
    if (File.Exists(args[1]))
    {
        using var file = File.OpenRead(args[1]);
        settings = EngineConnectionSettings.Read(file, requireBaseUrl: false);
    }
    else if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("MOTION_API_BASE_URL")))
        throw new FileNotFoundException("Configure settings.json or MOTION_API_BASE_URL.");
    settings.BaseUrl = Environment.GetEnvironmentVariable("MOTION_API_BASE_URL") ?? settings.BaseUrl;
    settings.ApiKey = Environment.GetEnvironmentVariable("MOTION_API_KEY") ?? settings.ApiKey;
    settings.Validate();
    if (string.IsNullOrWhiteSpace(settings.ApiKey)) throw new FormatException("API key required.");
}
catch (Exception e)
{
    Console.Error.WriteLine("Engine settings: " + e.GetType().Name + "; check settings.json and environment overrides.");
    return 1;
}
if (settings.SkipTlsVerification) Console.Error.WriteLine("WARNING: Engine TLS certificate verification disabled.");
using var client = new MotionApiClient(settings.BaseUrl, settings.ApiKey,
    settings.AllowInsecureRemoteHttp, requestTimeout: TimeSpan.FromSeconds(90), skipTlsVerification: settings.SkipTlsVerification);
bool continuous = args[2] == "--continuous";
if (!SK.Initialize(new SKSettings { appName = "MotionAI SimpleMotion", mode = args.Contains("--xr") ? AppMode.XR : AppMode.Simulator })) return 1;
using var stop = new CancellationTokenSource();
Task<MotionClip>? job = null;
try
{
    var avatar = new VrmAvatar(args[0]);
    var player = new MotionPlayer { Loop = false, RootMotion = false };
    var clock = Stopwatch.StartNew(); double last = clock.Elapsed.TotalSeconds;
    MotionClip? next = null;
    bool failed = false;
    job = continuous ? ContinuousMotion.GenerateAsync(client, settings, avatar.CapturePose(), stop.Token) : SingleMotion.GenerateAsync(client, settings, stop.Token);
    SK.Run(() =>
    {
        double now = clock.Elapsed.TotalSeconds;
        player.Update((float)Math.Clamp(now-last, 0, .1)); last = now;
        avatar.Apply(player.Current);
        if (job?.IsCompleted == true)
        {
            try { next = job.GetAwaiter().GetResult(); }
            catch (Exception e) { Console.Error.WriteLine("Motion generation failed: " + e.GetType().Name + "; verify settings.json and environment overrides."); failed = true; }
            job = null;
        }
        if (!failed && !player.Playing && next != null)
        {
            var clip = next; next = null; player.Play(clip);
            // Prefetch one clip against the actual predecessor endpoint, not a replay loop.
            if (continuous)
            {
                var initial = clip.Sample(clip.Duration);
                initial.HipsOffset = new System.Numerics.Vector3(0, initial.HipsOffset.Y, 0);
                job = ContinuousMotion.GenerateAsync(client, settings, initial, stop.Token);
            }
        }
        avatar.Draw(new Vec3(0, -1.4f, -2.5f), player.Travel);
    });
    return failed ? 1 : 0;
}
finally { stop.Cancel(); SK.Shutdown(); try { job?.GetAwaiter().GetResult(); } catch (Exception) { } }
