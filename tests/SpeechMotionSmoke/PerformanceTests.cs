using System.Net;
using System.Net.Http;
using System.Text;
using MotionAI.DotNet.Avatar;
using MotionAI.DotNet.LLM;
using MotionAI.DotNet.UChat;

internal static class PerformanceTests
{
    static void Need(bool value, string message) { if (!value) throw new Exception(message); }
    static void Wait(Action tick, Func<bool> ready, string message)
    { for (int i = 0; i < 500; i++) { tick(); if (ready()) return; Thread.Sleep(5); } throw new Exception(message); }
    static UChatResponseSnapshot Snap(long epoch, string text, params string[] tools) => new(epoch, "r" + epoch, text, true, tools);
    public static void Run()
    {
        var policy = new PerformancePolicy("normal", "normal", "low");
        var request = new PerformanceRequest("こんにちは！", policy, new[] { "happy", "sad" });
        var all = PerformanceAnalyzer.Parse("""{"motion":{"prompt":"wave","duration":2},"expression":{"name":"happy","intensity":0.8,"duration":2},"emotionText":{"text":"わーい！","style":"excited","duration":2}}""", request);
        Need(all.Motion != null && all.Expression != null && all.EmotionText != null, "all performance channels");
        var partial = PerformanceAnalyzer.Parse("""{"motion":{"prompt":"wave","duration":999},"expression":{"name":"sad","intensity":0.5,"duration":2},"emotionText":{"text":"<b>oops</b>","style":"normal","duration":2}}""", request);
        Need(partial.Motion == null && partial.Expression != null && partial.EmotionText == null, "invalid channels isolated");
        Need(PerformanceAnalyzer.Parse("""{"motion":null,"expression":{"name":"angry","intensity":1,"duration":2},"emotionText":null}""", request).Expression == null, "unsupported expression rejected");
        var high = request with { Policy = new PerformancePolicy("off", "off", "high") };
        var relaxedText = PerformanceAnalyzer.Parse("""{"emotionText":{"text":"なるほど！","style":"unknown","duration":0.2}}""", high).EmotionText;
        Need(relaxedText != null && relaxedText.Style == "normal" && relaxedText.Duration == 2f, "high text survives bad presentation metadata");
        Need(PerformanceAnalyzer.Parse("""{"emotionText":{"text":"ふふっ♪"}}""", high).EmotionText?.Duration == 2.5f, "missing presentation metadata defaults");
        Need(PerformanceAnalyzer.Parse("""{"emotionText":null}""", high).EmotionText == null, "no invented fallback text");
        Need(PerformanceAnalyzer.Parse("""{"emotionText":{"text":"<b>oops</b>"}}""", high).EmotionText == null, "invalid text still rejected");
        var off = request with { Policy = new PerformancePolicy("off", "off", "off") };
        Need(PerformanceAnalyzer.Parse("""{"motion":{"prompt":"wave","duration":2},"expression":{"name":"happy","intensity":0.8,"duration":2},"emotionText":{"text":"わーい！","style":"excited","duration":2}}""", off) == new PerformanceDecision(null, null, null), "Off channels ignored");
        using (var stream = new MemoryStream(Encoding.UTF8.GetBytes("""{"speechMotion":{"frequency":"low"}}""")))
        {
            var cfg = AvatarSettings.Read(stream, false); var p = cfg.Performance.Resolve(cfg.SpeechMotion);
            Need(p.Motion == "low" && p.Expression == "off" && p.EmotionText == "off", "legacy performance defaults");
        }
        var visuals = new PerformanceVisuals(); visuals.SetExpression(all.Expression!, 0);
        Need(visuals.Expressions(.2)["happy"] > 0 && visuals.Expressions(.2)["happy"] < .8f, "expression fade in");
        Need(Math.Abs(visuals.Expressions(.5)["happy"] - .8f) < .001f, "expression hold");
        visuals.SetExpression(new("sad", .6f, 1), .6); var mixed = visuals.Expressions(.8);
        Need(mixed.ContainsKey("happy") && mixed.ContainsKey("sad"), "expression crossfade");
        Need(visuals.Expressions(3).Count == 0, "expression returns neutral");
        visuals.ShowText(all.EmotionText!, 4); var t = visuals.Text(4.5);
        Need(t != null && t.Alpha > 0 && t.Rise > 0, "text timeline");
        Need(visuals.Text(6) == null, "text expiry");
        Need(LlmError.Describe(LlmError.Http(401)).Contains("401"), "authentication status retained");
        Need(!LlmError.Describe(new HttpRequestException("secret-marker")).Contains("secret-marker"), "error secrets suppressed");
        Need(LlmError.Describe(LlmError.Timeout()).Contains("タイムアウト"), "timeout category");
        using (var llm = new LlmClient(new LlmSettings { Enabled = true, Model = "test", BaseUrl = "https://example.invalid/v1" }, new ErrorHttp()))
        {
            try { llm.CompleteAsync("system", "input", CancellationToken.None).GetAwaiter().GetResult(); throw new Exception("expected 404"); }
            catch (LlmError e) { Need(e.StatusCode == 404 && e.Message.Contains("モデル名") && !e.Message.Contains("secret-marker"), "safe model error"); }
        }
        double now = 100; var motion = new FakeMotion(); var analyzer = new ControlledAnalyzer();
        using (var body = new AvatarMotionCoordinator(motion, new SpeechMotionSettings(), null, true))
        using (var performance = new PerformanceCoordinator(body, analyzer, policy, request.Expressions, true, () => now))
        {
            var snap = Snap(1, "踊ります！", "generate_motion"); body.Observe(snap); body.Explicit("dance", 3, true); body.Tick();
            Need(motion.ExplicitCalls == 1 && motion.Reserved, "explicit motion started");
            performance.Observe(snap); Wait(performance.Tick, () => analyzer.Calls == 1, "performance while explicit motion");
            Need(analyzer.Request!.Policy.Motion == "off", "body suppressed independently");
            analyzer.Complete(all); Wait(performance.Tick, () => performance.EmotionText != null, "text while dancing"); now += .5;
            Need(performance.ExpressionWeights.ContainsKey("happy") && motion.SpeechCalls == 0 && motion.CancelCalls == 0, "expression does not cancel dance");
            performance.Observe(snap); performance.Tick(); Need(analyzer.Calls == 1, "one analysis per epoch");
            now += 15; snap = Snap(2, "新しい発話．"); body.Observe(snap); performance.Observe(snap);
            Wait(performance.Tick, () => analyzer.Calls == 2, "second epoch");
            Need(analyzer.Request!.Policy.Motion == "off" && analyzer.Request.Policy.Expression != "off" && analyzer.Request.Policy.EmotionText != "off", "later conversation during explicit playback keeps visual channels enabled");
            Need(motion.ExplicitCalls == 1 && motion.CancelCalls == 0 && motion.Reserved, "later conversation preserves explicit reservation");
            var newer = Snap(3, "次の発話．"); body.Observe(newer); performance.Observe(newer); analyzer.Complete(all);
            Wait(() => { performance.Tick(); performance.Observe(newer); }, () => analyzer.Calls == 3, "stale request drained");
            Need(performance.EmotionText == null, "stale text discarded"); analyzer.Complete(new PerformanceDecision(null, null, null));
            performance.Disconnect(); performance.Tick(); Need(performance.EmotionText == null, "disconnect clears text");
        }
        var smallLayout = EmotionTextLayout.Measure(1, .2f);
        var largeLayout = EmotionTextLayout.Measure(2, .4f);
        Need(Math.Abs(largeLayout.Clearance - 2 * smallLayout.Clearance) < .0001f, "scale-aware text clearance");
        Need(Math.Abs(largeLayout.CharacterHeight - 2 * smallLayout.CharacterHeight) < .0001f, "scale-aware text height");
        Need(smallLayout.Clearance > .2f, "clearance above model top");
        Need(EmotionTextLayout.Measure(float.NaN, float.NaN).Clearance > 0, "invalid bounds fallback");
        Console.WriteLine("PerformanceTests PASS");
    }
    sealed class ControlledAnalyzer : IPerformanceAnalyzer
    {
        int calls; TaskCompletionSource<PerformanceDecision>? pending;
        public int Calls => Volatile.Read(ref calls);
        public PerformanceRequest? Request { get; private set; }
        public Task<PerformanceDecision> AnalyzeAsync(PerformanceRequest request, CancellationToken ct)
        { Request = request; pending = new(TaskCreationOptions.RunContinuationsAsynchronously); Interlocked.Increment(ref calls); return pending.Task; }
        public void Complete(PerformanceDecision decision) => pending!.TrySetResult(decision);
        public void Dispose() { }
    }
    sealed class ErrorHttp : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("""{"error":{"code":"model_not_found","message":"secret-marker"}}""") });
    }
}
