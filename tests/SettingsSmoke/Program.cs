using System.Text;
using MotionAI.Core;
using MotionAI.Core.Avatar;

static EngineConnectionSettings Parse(string json, bool httpsOnly = true)
{
    using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));
    return EngineConnectionSettings.Read(stream, httpsOnly: httpsOnly);
}
static void Reject(string json, bool httpsOnly = true)
{
    try { Parse(json, httpsOnly); }
    catch (Exception e) when (e is FormatException or ArgumentException) { return; }
    throw new Exception("Invalid settings accepted");
}
var s = Parse("\uFEFF" + """
{"motion":{"baseUrl":"https://engine.example/v1","apiKey":"fake-test-token","skipTlsVerification":true,"allowInsecureRemoteHttp":false,"generationModel":"ardy","recognitionModel":"mg-motionllm-m2dt","language":"ja","outputLanguage":"ja","stream":false}}
""");
using var roundtrip = new MemoryStream(s.Encode(httpsOnly: true));
var r = EngineConnectionSettings.Read(roundtrip, httpsOnly: true);
if (r.BaseUrl != s.BaseUrl || r.ApiKey != s.ApiKey || !r.SkipTlsVerification || r.Stream || r.RecognitionModel != "mg-motionllm-m2dt" || r.Language != "ja" || r.OutputLanguage != "ja" || r.AllowInsecureRemoteHttp) throw new Exception("Roundtrip mismatch");
if (Parse("""{"motion":{"baseUrl":"https://engine.example"}}""").SkipTlsVerification) throw new Exception("Insecure default");
Reject("{}"); Reject("[]"); Reject("{");
Reject("""{"motion":{"baseUrl":"https://engine.example","BaseUrl":"https://other.example"}}""");
Reject("""{"motion":{"baseUrl":"https://engine.example","apiKey":null}}""");
Reject("""{"motion":{"baseUrl":"https://engine.example","apiKey":"abc\r\nxyz"}}""");
Reject("""{"motion":{"baseUrl":"https://engine.example","skipTlsVerification":"true"}}""");
Reject("""{"motion":{"baseUrl":"https://user:pass@engine.example"}}""");
Reject("""{"motion":{"baseUrl":"https://engine.example/?token=secret"}}""");
Reject("""{"motion":{"baseUrl":"http://engine.example","allowInsecureRemoteHttp":true}}""");
Reject("""{"motion":{"baseUrl":"http://127.0.0.1:28003"}}""");
Reject("""{"motion":{"baseUrl":"http://engine.example"}}""", false);
Parse("""{"motion":{"baseUrl":"http://engine.example","allowInsecureRemoteHttp":true}}""", false);
Parse("""{"motion":{"baseUrl":"http://127.0.0.1:28003"}}""", false);
Reject("""{"motion":{"baseUrl":"https://engine.example"}}""" + new string(' ', EngineConnectionSettings.MaxBytes));
if(new EngineConnectionSettings().BaseUrl!="http://127.0.0.1:28003/v1")throw new Exception("Default API base URL");
var unified = Parse("""{"motion":{"baseUrl":"https://engine.example","apiKey":"fake-test-token"},"chat":{"model":""}}""");
if(unified.ApiKey!="fake-test-token")throw new Exception("Unified motion read failed");
Reject("""{"motion":{"baseUrl":"https://engine.example","BaseUrl":"https://other.example"}}""");
Reject("""{"motion":null}""");
Reject("""{"motion":{"baseUrl":"https://engine.example"},"baseUrl":"https://other.example"}""");
Reject("""{"baseUrl":"https://engine.example"}""");
static AvatarSettings ParseAvatar(string json)
{
    using var input = new MemoryStream(Encoding.UTF8.GetBytes(json));
    return AvatarSettings.Read(input, requireChat: false);
}
_ = ParseAvatar("\uFEFF" + """{"motion":{"baseUrl":"https://engine.example"}}""");
try { ParseAvatar("""{"motion":{"baseUrl":"https://engine.example"},"performance":{"motion":{"frequency":"low","Frequency":"off"}}}"""); throw new Exception("Duplicate avatar setting accepted"); }
catch (FormatException) { }
string? oldUrl = Environment.GetEnvironmentVariable("MOTION_API_BASE_URL"), oldKey = Environment.GetEnvironmentVariable("MOTION_API_KEY");
try
{
    Environment.SetEnvironmentVariable("MOTION_API_BASE_URL", "https://other.example/v1");
    Environment.SetEnvironmentVariable("MOTION_API_KEY", null);
    var overrideSettings = new EngineConnectionSettings { BaseUrl = "https://engine.example/v1", ApiKey = "stored-key", SkipTlsVerification = true };
    overrideSettings.ApplyEnvironment();
    if (overrideSettings.ApiKey != "" || overrideSettings.SkipTlsVerification || overrideSettings.BaseUrl != "https://other.example/v1") throw new Exception("Endpoint override leaked old credentials or TLS settings");
}
finally { Environment.SetEnvironmentVariable("MOTION_API_BASE_URL", oldUrl); Environment.SetEnvironmentVariable("MOTION_API_KEY", oldKey); }
Console.WriteLine("SettingsSmoke OK");

// dev8: old and new formats must produce identical settings and wire JSON.
var oldChat = System.Text.Json.JsonSerializer.Deserialize<VoiceEngine.Core.Realtime.RealtimeSettings>("""
{"url":"wss://example.com/v1/realtime","model":"test","apiKey":"test-key","halfDuplex":true,"aecEnabled":true,"gatewayExtensions":false,"speechStartMs":81,"vadThreshold":0.31,"prefixPaddingMs":900,"silenceDurationMs":300,"transcriptionModel":"test-asr","aecNearEndVadSensitivity":0.85,"aecOnsetLookaheadMs":400,"skipTlsVerification":true,"allowInsecureRemoteWs":true,"aecHoldAdaptationOnDoubleTalk":false,"responseTimeoutSeconds":70}
""")!;
var groupedJson=System.Text.Json.JsonSerializer.Serialize(oldChat);
var newChat=System.Text.Json.JsonSerializer.Deserialize<VoiceEngine.Core.Realtime.RealtimeSettings>(groupedJson)!;
if(newChat.AudioMode!=VoiceEngine.Core.Realtime.RealtimeAudioMode.HalfDuplex||newChat.AecNearEndVadSensitivity!=.85f||newChat.AecOnsetLookaheadMs!=400||!newChat.SkipTlsVerification||!newChat.AllowInsecureRemoteWs||newChat.AecHoldAdaptationOnDoubleTalk||newChat.ResponseTimeoutSeconds!=70||newChat.ApiKey!="test-key"||newChat.TranscriptionModel!="test-asr"||newChat.PrefixPaddingMs!=900||newChat.VadThreshold!=.31f)throw new Exception("Grouped chat migration mismatch");
using(var doc=System.Text.Json.JsonDocument.Parse(groupedJson)){
    if(doc.RootElement.EnumerateObject().Count()!=2||!doc.RootElement.TryGetProperty("OpenAI_RealtimeAPI_Param",out _)||!doc.RootElement.TryGetProperty("Client_Internal_Param",out _))throw new Exception("Grouped serialization shape");
}
using(var doc=System.Text.Json.JsonDocument.Parse(groupedJson)){
    var api=doc.RootElement.GetProperty("OpenAI_RealtimeAPI_Param");
    if(api.TryGetProperty("gatewayExtensions",out _)||api.TryGetProperty("speechStartMs",out _))throw new Exception("Retired Gateway settings serialized");
}
var legacyGateway=System.Text.Json.JsonSerializer.Deserialize<VoiceEngine.Core.Realtime.RealtimeSettings>("""{"gatewayExtensions":true,"speechStartMs":64,"transcriptionModel":"whisper-1","transcriptionLanguage":"ja"}""")!;
if(legacyGateway.TranscriptionModel!=""||legacyGateway.TranscriptionLanguage!="ja")throw new Exception("Legacy Gateway model must remain implicit");
var mixed=System.Text.Json.JsonSerializer.Deserialize<VoiceEngine.Core.Realtime.RealtimeSettings>("""{"model":"old","halfDuplex":true,"OpenAI_RealtimeAPI_Param":{"model":"new"},"Client_Internal_Param":{"audioMode":"fullDuplex"}}""")!;
if(mixed.Model!="new"||mixed.AudioMode!=VoiceEngine.Core.Realtime.RealtimeAudioMode.FullDuplex)throw new Exception("Grouped precedence");
var copied=newChat.WithAudioMode(VoiceEngine.Core.Realtime.RealtimeAudioMode.AecFullDuplex);copied.ApiKey="different";
if(newChat.AudioMode!=VoiceEngine.Core.Realtime.RealtimeAudioMode.HalfDuplex||newChat.ApiKey!="test-key")throw new Exception("Grouped settings clone isolation");
var defaults=new VoiceEngine.Core.Realtime.RealtimeSettings();
if(defaults.AecNearEndVadSensitivity!=.50f||defaults.AecOnsetLookaheadMs!=200)throw new Exception("Chat defaults");
foreach(var bad in new[]{"{\"Client_Internal_Param\":null}","{\"Client_Internal_Param\":{\"audioMode\":\"bad\"}}","{\"OpenAI_RealtimeAPI_Param\":{\"url\":\"a\",\"Url\":\"b\"}}"}){
    try{System.Text.Json.JsonSerializer.Deserialize<VoiceEngine.Core.Realtime.RealtimeSettings>(bad);throw new Exception("Invalid grouped settings accepted");}catch(System.Text.Json.JsonException){}
}
Console.WriteLine("Grouped chat settings OK");
