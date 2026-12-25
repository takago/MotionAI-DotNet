using System.Diagnostics;
using VoiceEngine.Core.Realtime;

namespace MotionAI.Core.Avatar;

/// <summary>Renderer motion lane. All calls are on the frame thread.</summary>
public interface ISpeechAvatarMotion : IAvatarMotion
{
    bool IsBusy { get; }
    bool IsPlaying { get; }
    void SetSpeechReservation(bool reserved);
    Task GenerateSpeechAsync(string prompt, float duration, CancellationToken ct);
    void CancelSpeech();
}

/// <summary>Owns local motion arbitration, not LLM analysis. Generation and playback may overlap.</summary>
public sealed class AvatarMotionCoordinator : IDisposable
{
    enum MotionKind { Explicit, Gesture }
    sealed class Operation(MotionKind kind, CancellationTokenSource token, double deadline)
    {
        public readonly MotionKind Kind = kind;
        public readonly CancellationTokenSource Token = token;
        public readonly double Deadline = deadline;
        public Task? Worker;
        public bool StartedPlaying;
        public bool Cancelled => Token.IsCancellationRequested;
    }
    readonly IAvatarMotion motion;
    readonly ISpeechAvatarMotion? speech;
    readonly bool gesturesEnabled;
    readonly Func<double> now;
    internal const double MaxGestureAge = 10;
    long epoch = -1;
    bool suppressed, disposed;
    (GestureDecision Decision, double Deadline)? pendingGesture;
    (string Prompt, float Duration, bool Repeat)? pendingExplicit;
    Operation? active;
    public string LastError { get; private set; } = "";
    public string Status => LastError.Length != 0 ? LastError : pendingExplicit != null ? "explicit queued" :
        active != null ? active.Cancelled ? "cancelling" : active.Kind == MotionKind.Gesture ? "speech " + motion.Status : motion.Status :
        pendingGesture != null ? "speech waiting" : motion.Status;

    public AvatarMotionCoordinator(IAvatarMotion motion, bool gesturesEnabled = true, Func<double>? clock = null)
    {
        this.motion = motion;
        speech = motion as ISpeechAvatarMotion;
        this.gesturesEnabled = gesturesEnabled && speech != null;
        var timer = Stopwatch.StartNew();
        now = clock ?? (() => timer.Elapsed.TotalSeconds);
    }
    internal static bool IsMotionTool(string name) => name is "generate_motion" or "stop_motion" or "set_motion_behavior";
    public bool CanAcceptSpeech => !disposed && gesturesEnabled && !suppressed && pendingExplicit == null && active?.Kind != MotionKind.Explicit;
    public void OfferSpeech(long sourceEpoch, GestureDecision gesture, double age)
    {
        if (sourceEpoch != epoch || !CanAcceptSpeech || age < 0 || age > MaxGestureAge) return;
        pendingGesture = (gesture, now() + MaxGestureAge - age);
    }
    public void Observe(RealtimeResponseSnapshot snapshot)
    {
        if (disposed) return;
        if (snapshot.Epoch != epoch) { epoch = snapshot.Epoch; suppressed = false; InvalidateGesture(); }
        if (snapshot.Tools.Any(IsMotionTool)) { suppressed = true; InvalidateGesture(); }
    }
    public void Disconnect()
    {
        // A disconnected conversation cannot submit queued commands. Existing explicit playback is owned by the host.
        pendingExplicit = null;
        suppressed = true;
        epoch = -1;
        InvalidateGesture();
    }
    public void Explicit(string prompt, float duration, bool repeat)
    {
        if (disposed) return;
        suppressed = true;
        InvalidateGesture();
        pendingExplicit = (prompt, duration, repeat);
        LastError = "";
        if (active is { Kind: MotionKind.Explicit, Cancelled: false }) { CancelActive(); motion.Stop(); }
    }
    public void StopAll()
    {
        suppressed = true; pendingGesture = null; pendingExplicit = null;
        CancelActive(); motion.Stop(); LastError = "";
    }
    public void SetBehavior(string mode, string policy) { StopAll(); motion.SetBehavior(mode, policy); }
    void InvalidateGesture()
    {
        pendingGesture = null;
        if (active is { Kind: MotionKind.Gesture, Cancelled: false }) { CancelActive(); speech!.CancelSpeech(); }
    }
    void CancelActive() { if (active is { Cancelled: false }) active.Token.Cancel(); }
    void Finish(Operation op)
    {
        active = null;
        op.Token.Dispose();
        speech?.SetSpeechReservation(false);
    }
    public void Tick()
    {
        if (disposed) return;
        if (active is {} op)
        {
            if (op.Kind == MotionKind.Gesture && !op.Cancelled)
            {
                op.StartedPlaying |= speech!.IsPlaying;
                if (!op.StartedPlaying && now() > op.Deadline) { CancelActive(); speech.CancelSpeech(); }
            }
            if (op.Worker?.IsCompleted == true)
            {
                bool failed = false;
                try { op.Worker.GetAwaiter().GetResult(); }
                catch (OperationCanceledException) { failed = true; }
                catch (Exception e) { failed = true; if (!op.Cancelled) LastError = "motion failed: " + e.GetType().Name; }
                if (op.Cancelled || failed || !(speech?.IsBusy ?? (motion.Status is "playing" or "generating")))
                {
                    if (failed && op.Kind == MotionKind.Gesture && !op.Cancelled) speech!.CancelSpeech();
                    Finish(op);
                }
            }
        }
        if (pendingExplicit is {} explicitRequest)
        {
            if (active == null) { pendingExplicit = null; Start(explicitRequest.Prompt, explicitRequest.Duration, explicitRequest.Repeat, MotionKind.Explicit, double.PositiveInfinity); }
            return;
        }
        if (pendingGesture is {} queued)
        {
            if (!CanAcceptSpeech || now() > queued.Deadline) pendingGesture = null;
            else if (active == null && !speech!.IsBusy)
            {
                pendingGesture = null;
                Start(queued.Decision.Prompt, queued.Decision.Duration, false, MotionKind.Gesture, queued.Deadline);
            }
        }
    }
    void Start(string prompt, float duration, bool repeat, MotionKind kind, double deadline)
    {
        LastError = "";
        var op = new Operation(kind, new CancellationTokenSource(), deadline);
        active = op;
        try
        {
            speech?.SetSpeechReservation(true);
            op.Worker = kind == MotionKind.Gesture ? speech!.GenerateSpeechAsync(prompt, duration, op.Token.Token) : motion.GenerateAsync(prompt, duration, repeat, op.Token.Token);
        }
        catch (Exception e)
        {
            LastError = "motion failed: " + e.GetType().Name;
            try { if (kind == MotionKind.Gesture) speech!.CancelSpeech(); }
            finally { Finish(op); }
        }
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true; pendingExplicit = null; pendingGesture = null;
        var op = active; active = null;
        if (op != null)
        {
            try
            {
                op.Token.Cancel();
                if (op.Kind == MotionKind.Gesture) speech!.CancelSpeech();
                else motion.Stop();
            }
            catch (Exception e) { LastError = "motion cleanup failed: " + e.GetType().Name; }
            finally
            {
                if (op.Worker is {} worker) _ = worker.ContinueWith(t => { _ = t.Exception; op.Token.Dispose(); }, TaskScheduler.Default);
                else op.Token.Dispose();
            }
        }
        speech?.SetSpeechReservation(false);
    }
}
