using System.Text.Json;

namespace MotionAI.DotNet.UChat;

public sealed class UChatSettings
{
    public string Url { get; set; } = "wss://localhost:18765/v1/realtime";
    public string Model { get; set; } = "";
    public string ApiKey { get; set; } = "";
    public string Voice { get; set; } = "";
    public string Instructions { get; set; } = "日本語で自然に短く応答してください．";
    public bool HalfDuplex { get; set; }
    public bool AllowInsecureRemoteWs { get; set; }
    public bool SkipTlsVerification { get; set; }
    public float VadThreshold { get; set; } = .45f;
    public int PrefixPaddingMs { get; set; } = 1000;
    public int SilenceDurationMs { get; set; } = 250;
    public bool GatewayExtensions { get; set; } = true;
    public int SpeechStartMs { get; set; } = 64;
    public string TranscriptionLanguage { get; set; } = "ja";
    public string TranscriptionModel { get; set; } = "whisper-1";
    public int ResponseTimeoutSeconds { get; set; } = 120;
    public Uri Endpoint()
    {
        if (!Uri.TryCreate(Url, UriKind.Absolute, out var uri) || (uri.Scheme != "ws" && uri.Scheme != "wss") || uri.UserInfo.Length != 0 || uri.Fragment.Length != 0)
            throw new FormatException("Invalid Realtime WebSocket URL");
        if (uri.Scheme == "ws" && !uri.IsLoopback && !AllowInsecureRemoteWs) throw new FormatException("Remote ws requires explicit opt-in");
        if (string.IsNullOrWhiteSpace(Model) || Model.Length > 256 || Model.Any(char.IsControl)) throw new FormatException("Realtime model required");
        if (ApiKey.Any(c => c < 33 || c > 126)) throw new FormatException("Invalid Realtime key");
        if (!(VadThreshold >= 0 && VadThreshold <= 1) || PrefixPaddingMs < 0 || PrefixPaddingMs > 5000 || SilenceDurationMs < 100 || SilenceDurationMs > 5000 || SpeechStartMs < 0 || SpeechStartMs > 1000 || ResponseTimeoutSeconds < 5 || ResponseTimeoutSeconds > 600) throw new FormatException("Invalid Realtime settings");
        var query = uri.Query.TrimStart('?').Split('&').Where(x => x.Length != 0 && !string.Equals(Uri.UnescapeDataString(x.Split('=')[0]), "model", StringComparison.OrdinalIgnoreCase));
        return new UriBuilder(uri) { Path = uri.AbsolutePath == "/" ? "/v1/realtime" : uri.AbsolutePath, Query = string.Join("&", query.Concat(new[]{"model="+Uri.EscapeDataString(Model)})) }.Uri;
    }
    internal object Session(IEnumerable<object> tools, string instructions)
    {
        var vad = new Dictionary<string,object> { ["type"]="server_vad", ["threshold"]=VadThreshold, ["prefix_padding_ms"]=PrefixPaddingMs, ["silence_duration_ms"]=SilenceDurationMs, ["create_response"]=true, ["interrupt_response"]=!HalfDuplex };
        if (GatewayExtensions) vad["speech_start_ms"] = SpeechStartMs;
        var transcription = new Dictionary<string,object> { ["language"]=TranscriptionLanguage };
        if (!GatewayExtensions) transcription["model"]=TranscriptionModel;
        var format = new { type="audio/pcm", rate=24000 };
        var output = new Dictionary<string,object> { ["format"]=format };
        if (!string.IsNullOrWhiteSpace(Voice)) output["voice"]=Voice;
        return new { type="session.update", session=new { type="realtime", instructions, output_modalities=new[]{"audio"}, audio=new { input=new { format, transcription, turn_detection=vad }, output }, tools=tools.ToArray(), tool_choice="auto" } };
    }
}
