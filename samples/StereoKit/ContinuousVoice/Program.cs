using System.Diagnostics;
using MotionAI.DotNet;
using MotionAI.StereoKit;
using StereoKit;

// All microphone, avatar and player calls stay on StereoKit's frame thread.
// Only the HTTP request and VRMA decoding run on the worker.
if (args.Length != 4 || args[3] is not ("--simulator" or "--xr"))
{
    Console.WriteLine("Usage: ContinuousVoice avatar.vrm engine.json microphone --simulator|--xr");
    return 1;
}
var engine = new EngineConnectionSettings();
if (File.Exists(args[1]))
{
    using var file = File.OpenRead(args[1]);
    engine = EngineConnectionSettings.Read(file, requireBaseUrl: false);
}
engine.BaseUrl = Environment.GetEnvironmentVariable("MOTION_API_BASE_URL") ?? engine.BaseUrl;
engine.ApiKey = Environment.GetEnvironmentVariable("MOTION_API_KEY") ?? engine.ApiKey;
engine.Validate();
if (string.IsNullOrWhiteSpace(engine.ApiKey))
{
    Console.Error.WriteLine("Configure an Engine API key in engine.json or MOTION_API_KEY.");
    return 1;
}
if (engine.SkipTlsVerification) Console.Error.WriteLine("WARNING: Engine TLS certificate verification disabled.");
using var client = new MotionApiClient(engine.BaseUrl, engine.ApiKey,
    engine.AllowInsecureRemoteHttp, requestTimeout: TimeSpan.FromSeconds(90),
    skipTlsVerification: engine.SkipTlsVerification);
if (!SK.Initialize(new SKSettings { appName = "MotionAI Continuous Voice", mode = args[3] == "--xr" ? AppMode.XR : AppMode.Simulator })) return 1;

var pending = new Queue<byte[]>(); // At most two waiting utterances, FIFO.
const int MaxPending = 2;
VoicePcm? recorder = null;
CancellationTokenSource? request = null;
Task<MotionClip>? job = null;
MotionClip? next = null;
float[] microphoneBuffer = new float[4096];
string status = "Press Start listening";
int dropped = 0;

try
{
    var uiFont = new StereoKitUiFont();
    var avatar = new VrmAvatar(args[0]);
    var player = new MotionPlayer { Loop = false, RootMotion = true };
    var panel = new global::StereoKit.Pose(new Vec3(.45f, .12f, -.9f), Quat.Identity);
    var clock = Stopwatch.StartNew();
    double last = clock.Elapsed.TotalSeconds;

    void StartListening()
    {
        try
        {
            if (!Microphone.Start(args[2] == "default" ? null : args[2]))
                throw new IOException("Microphone failed to start");
            // Discard samples left in the device stream from an earlier session.
            int left = Microphone.Sound.UnreadSamples;
            while (left > 0)
            {
                int n = Microphone.Sound.ReadSamples(ref microphoneBuffer);
                if (n <= 0) break;
                left -= n;
            }
            recorder = new VoicePcm(15, true, true);
            status = "Listening; speak a motion instruction";
        }
        catch (Exception e)
        {
            if (Microphone.IsRecording) Microphone.Stop();
            recorder = null;
            status = "Microphone: " + e.GetType().Name;
        }
    }

    void StopListening()
    {
        recorder = null;
        if (Microphone.IsRecording) Microphone.Stop();
        pending.Clear(); next = null;
        request?.Cancel();
        player.Pause(); // Hold the actual pose and accumulated root travel.
        status = "Stopped";
    }

    void PollMicrophone()
    {
        if (recorder == null) return;
        try
        {
            if (!Microphone.IsRecording) throw new IOException("Microphone stopped");
            // Limit work per frame. Remaining samples stay in the device buffer.
            for (int read = 0; read < 8 && Microphone.Sound.UnreadSamples > 0; read++)
            {
                int n = Microphone.Sound.ReadSamples(ref microphoneBuffer);
                if (n <= 0) break;
                int offset = 0;
                while (offset < n)
                {
                    offset += recorder.Push(microphoneBuffer, offset, n - offset);
                    if (!recorder.Complete) break;
                    byte[] wav = recorder.Finish();
                    recorder = new VoicePcm(15, true, true);
                    if (pending.Count < MaxPending) pending.Enqueue(wav);
                    else { dropped++; status = "Queue full; newest utterance dropped"; }
                }
            }
        }
        catch (Exception e)
        {
            StopListening();
            status = "Microphone: " + e.GetType().Name;
        }
    }

    void PollGeneration()
    {
        if (job?.IsCompleted == true)
        {
            try
            {
                var result = job.GetAwaiter().GetResult(); // Already completed; never wait in a frame.
                if (request?.IsCancellationRequested == false && recorder != null)
                {
                    next = result;
                    status = "Motion ready";
                }
            }
            catch (OperationCanceledException) { status = recorder == null ? "Stopped" : "Request canceled or timed out"; }
            catch (MotionHttpException e) { status = $"Engine HTTP {(int)e.StatusCode}; speak to retry"; }
            catch (Exception e) { status = "Generation failed: " + e.GetType().Name; }
            finally { job = null; request?.Dispose(); request = null; }
        }
        if (recorder == null) return;
        if (!player.Playing && next != null)
        {
            player.Play(next); next = null;
            status = "Playing; listening for next instruction";
        }
        if (job != null || next != null || pending.Count == 0) return;
        // Prefetch against the predecessor's actual endpoint. If idle, use the held pose.
        var initial = player.Playing && player.Clip is MotionClip playing
            ? playing.Sample(playing.Duration) : avatar.CapturePose();
        var options = new GenerationRequest("", Model: engine.GenerationModel, Steps: 4,
            Language: engine.Language, InitialPose: PoseWire.Initial(initial));
        var audio = pending.Dequeue();
        request = new CancellationTokenSource();
        var token = request.Token;
        job = Task.Run(async () => MotionClip.Read(await client.VoiceAsync(audio, options, token)));
        status = "Generating; microphone remains active";
    }

    SK.Run(() =>
    {
        using var fontScope = uiFont.Push();
        double now = clock.Elapsed.TotalSeconds;
        player.Update((float)Math.Clamp(now - last, 0, .1));
        last = now;
        avatar.Apply(player.Current);
        PollMicrophone();
        PollGeneration();
        avatar.Draw(new Vec3(0, -1.4f, -2.5f), player.Travel);

        UI.WindowBegin("Continuous Voice", ref panel, new Vec2(.38f, 0));
        UI.PushEnabled(job == null || recorder != null);
        if (UI.Button(recorder == null ? "Start listening" : "Stop listening"))
        {
            if (recorder == null) StartListening(); else StopListening();
        }
        UI.PopEnabled();
        UI.Label(recorder == null ? "Microphone: off" : "Microphone: on (VAD)");
        UI.Label($"Queued audio: {pending.Count}/{MaxPending}; dropped: {dropped}");
        UI.Label(job != null ? "Engine: generating" : next != null ? "Engine: next motion ready" : "Engine: idle");
        UI.Label(player.Playing ? "Playback: playing" : "Playback: holding pose");
        UI.Text(status, TextAlign.TopLeft);
        if (UI.Button("Quit")) { StopListening(); SK.Quit(); }
        UI.WindowEnd();
    });
    return 0;
}
finally
{
    request?.Cancel();
    try { if (Microphone.IsRecording) Microphone.Stop(); }
    finally
    {
        SK.Shutdown();
        // Observe the worker only after the render loop has exited.
        try { job?.GetAwaiter().GetResult(); } catch (Exception) { }
        request?.Dispose();
    }
}
