using System.Text;
using MotionAI.DotNet;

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
{"baseUrl":"https://engine.example/v1","apiKey":"fake-test-token","skipTlsVerification":true,"allowInsecureRemoteHttp":false,"generationModel":"ardy","recognitionModel":"mg-motionllm-m2dt","language":"ja","outputLanguage":"ja","stream":false}
""");
using var roundtrip = new MemoryStream(s.Encode(httpsOnly: true));
var r = EngineConnectionSettings.Read(roundtrip, httpsOnly: true);
if (r.BaseUrl != s.BaseUrl || r.ApiKey != s.ApiKey || !r.SkipTlsVerification || r.Stream || r.RecognitionModel != "mg-motionllm-m2dt" || r.Language != "ja" || r.OutputLanguage != "ja" || r.AllowInsecureRemoteHttp) throw new Exception("Roundtrip mismatch");
if (Parse("""{"baseUrl":"https://engine.example"}""").SkipTlsVerification) throw new Exception("Insecure default");
Reject("{}"); Reject("[]"); Reject("{");
Reject("""{"baseUrl":"https://engine.example","BaseUrl":"https://other.example"}""");
Reject("""{"baseUrl":"https://engine.example","apiKey":null}""");
Reject("""{"baseUrl":"https://engine.example","apiKey":"abc\r\nxyz"}""");
Reject("""{"baseUrl":"https://engine.example","skipTlsVerification":"true"}""");
Reject("""{"baseUrl":"https://user:pass@engine.example"}""");
Reject("""{"baseUrl":"https://engine.example/?token=secret"}""");
Reject("""{"baseUrl":"http://engine.example","allowInsecureRemoteHttp":true}""");
Reject("""{"baseUrl":"http://127.0.0.1:28003"}""");
Reject("""{"baseUrl":"http://engine.example"}""", false);
Parse("""{"baseUrl":"http://engine.example","allowInsecureRemoteHttp":true}""", false);
Parse("""{"baseUrl":"http://127.0.0.1:28003"}""", false);
Reject("""{"baseUrl":"https://engine.example"}""" + new string(' ', EngineConnectionSettings.MaxBytes));
if(new EngineConnectionSettings().BaseUrl!="http://127.0.0.1:28003/v1")throw new Exception("Default API base URL");
var unified = Parse("""{"motion":{"baseUrl":"https://engine.example","apiKey":"fake-test-token"},"chat":{"model":""}}""");
if(unified.ApiKey!="fake-test-token")throw new Exception("Unified motion read failed");
Reject("""{"motion":{"baseUrl":"https://engine.example","BaseUrl":"https://other.example"}}""");
Reject("""{"motion":null}""");
Reject("""{"motion":{"baseUrl":"https://engine.example"},"baseUrl":"https://other.example"}""");
Console.WriteLine("SettingsSmoke OK");
