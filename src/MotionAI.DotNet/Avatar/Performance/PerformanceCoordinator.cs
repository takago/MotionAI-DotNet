using System.Diagnostics;
using MotionAI.DotNet.LLM;
using MotionAI.DotNet.UChat;

namespace MotionAI.DotNet.Avatar;

/// <summary>One analyzer per avatar, one request per speech epoch. Only Tick/Observe mutate renderer-facing state.</summary>
public sealed class PerformanceCoordinator : IDisposable
{
    readonly AvatarMotionCoordinator motion;
    readonly IPerformanceAnalyzer? analyzer;
    readonly PerformancePolicy policy;
    readonly string[] expressions;
    readonly bool supportsText;
    readonly Func<double> now;
    readonly CancellationTokenSource life = new();
    readonly PerformanceVisuals visuals = new();
    Task<PerformanceDecision>? analysis;
    CancellationTokenSource? requestToken;
    long epoch = -1, requestEpoch;
    string responseId = "", requestResponseId = "";
    bool submitted, disposed, connected, bodySuppressed;
    double submittedAt, lastTextAt = double.NegativeInfinity, lastExpressionAt = double.NegativeInfinity;
    public string LastError { get; private set; } = "";
    public string Status => LastError.Length > 0 ? "解析LLM：" + LastError : analysis != null ? "performance analyzing" : "";
    public IReadOnlyDictionary<string, float> ExpressionWeights => visuals.Expressions(now());
    public EmotionTextFrame? EmotionText => visuals.Text(now());
    public PerformanceCoordinator(AvatarMotionCoordinator motion, IPerformanceAnalyzer? analyzer, PerformancePolicy policy, IEnumerable<string>? expressions, bool supportsText, Func<double>? clock = null)
    {
        this.motion = motion; this.analyzer = analyzer; this.policy = policy;
        this.expressions = (expressions ?? Array.Empty<string>()).Intersect(PerformanceAnalyzer.StandardExpressions).Distinct().ToArray();
        this.supportsText = supportsText;
        var timer = Stopwatch.StartNew(); now = clock ?? (() => timer.Elapsed.TotalSeconds);
        PerformanceDiagnostics.Text($"configured frequency={policy.EmotionText} rendererSupported={supportsText} analyzerEnabled={analyzer != null}");
    }
    static bool MotionTool(string name) => name is "generate_motion" or "stop_motion" or "set_motion_behavior";
    PerformancePolicy Effective => new(bodySuppressed || !motion.CanAcceptSpeech ? "off" : policy.Motion, expressions.Length == 0 ? "off" : policy.Expression, !supportsText ? "off" : policy.EmotionText);
    static string EarlySentence(string text, bool complete)
    {
        text = text.Trim(); if (text.Length == 0) return "";
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is '。' or '！' or '？' or '．' or '!' or '?' or '\n' || (c == '.' && i + 1 < text.Length && char.IsWhiteSpace(text[i + 1])))
                return text.Substring(0, i + 1).Trim();
        }
        return complete ? text : "";
    }
    public void Observe(UChatResponseSnapshot snapshot)
    {
        if (disposed) return;
        connected = true;
        if (snapshot.Epoch != epoch)
        {
            epoch = snapshot.Epoch; submitted = false; bodySuppressed = false;
            if (visuals.Text(now()) != null) PerformanceDiagnostics.Text("cleared: new epoch");
            requestToken?.Cancel(); visuals.ClearText(); visuals.ReturnToNeutral(now()); LastError = "";
        }
        if (snapshot.ResponseId != responseId)
        {
            responseId = snapshot.ResponseId;
            if (analysis != null && requestResponseId != responseId) requestToken?.Cancel();
        }
        if (snapshot.Tools.Any(MotionTool)) bodySuppressed = true;
        if (analyzer == null || submitted || analysis != null || string.IsNullOrEmpty(responseId)) return;
        var effective = Effective;
        string text = EarlySentence(snapshot.Text, snapshot.Completed);
        if (text.Length == 0) return;
        if (effective.Motion == "off" && effective.Expression == "off" && effective.EmotionText == "off") { submitted = true; return; }
        if (text.Length > 2048) text = text.Substring(0, 2048);
        submitted = true; submittedAt = now(); requestEpoch = epoch; requestResponseId = responseId; LastError = "";
        requestToken = CancellationTokenSource.CreateLinkedTokenSource(life.Token);
        var ct = requestToken.Token;
        var request = new PerformanceRequest(text, effective, expressions);
        PerformanceDiagnostics.Text($"analysis submitted epoch={epoch} frequency={effective.EmotionText}");
        analysis = Task.Run(() => analyzer.AnalyzeAsync(request, ct), ct);
    }
    static double Cooldown(string frequency, bool text) => frequency switch { "low" => text ? 12 : 6, "normal" => text ? 5 : 2, "high" => 1, _ => double.PositiveInfinity };
    public void Tick()
    {
        if (disposed || analysis?.IsCompleted != true) return;
        bool current = connected && requestEpoch == epoch && requestResponseId == responseId && requestToken?.IsCancellationRequested == false;
        bool valid = current && now() - submittedAt <= 10;
        try
        {
            var decision = analysis.GetAwaiter().GetResult();
            if (!valid) { PerformanceDiagnostics.Text(current ? "discarded: expired analysis" : "discarded: stale or cancelled analysis"); return; }
            double time = now(); var effective = Effective;
            if (decision.Motion is {} gesture && effective.Motion != "off") motion.OfferSpeech(epoch, gesture, time - submittedAt);
            if (decision.Expression is {} expression && effective.Expression != "off" && expressions.Contains(expression.Name) && time - lastExpressionAt >= Cooldown(effective.Expression, false))
            { visuals.SetExpression(expression, time); lastExpressionAt = time; }
            if (decision.EmotionText is {} text)
            {
                if (effective.EmotionText == "off") PerformanceDiagnostics.Text("discarded: disabled or unsupported");
                else if (time - lastTextAt < Cooldown(effective.EmotionText, true)) PerformanceDiagnostics.Text("discarded: cooldown");
                else { visuals.ShowText(text, time); lastTextAt = time; PerformanceDiagnostics.Text($"show scheduled epoch={epoch}"); }
            }
            else PerformanceDiagnostics.Text("no valid text in decision");
        }
        catch (OperationCanceledException) { PerformanceDiagnostics.Text("analysis cancelled"); }
        catch (Exception e) { if (current) LastError = LlmError.Describe(e); PerformanceDiagnostics.Text("analysis failed: " + e.GetType().Name); }
        finally { analysis = null; requestToken?.Dispose(); requestToken = null; }
    }
    public void Disconnect()
    {
        if (!connected) return;
        connected = false; requestToken?.Cancel(); visuals.Clear(); submitted = false; epoch = -1; responseId = ""; LastError = "";
    }
    public void Dispose()
    {
        if (disposed) return;
        disposed = true; life.Cancel(); visuals.Clear();
        var token = requestToken;
        if (analysis != null) _ = analysis.ContinueWith(t => { _ = t.Exception; token?.Dispose(); analyzer?.Dispose(); }, TaskScheduler.Default);
        else { token?.Dispose(); analyzer?.Dispose(); }
        life.Dispose();
    }
}
