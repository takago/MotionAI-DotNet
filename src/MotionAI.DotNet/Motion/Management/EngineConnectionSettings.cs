using System.Text.Json;

namespace MotionAI.DotNet;

/// <summary>Portable settings format. No persistence, device permissions, or environment overrides.</summary>
public sealed class EngineConnectionSettings
{
    public const int MaxBytes = 64 * 1024;
    public string BaseUrl { get; set; } = "http://127.0.0.1:28003/v1";
    public string ApiKey { get; set; } = "";
    public bool AllowInsecureRemoteHttp { get; set; }
    public bool SkipTlsVerification { get; set; }
    public string GenerationModel { get; set; } = "ardy";
    public string RecognitionModel { get; set; } = "mg-motionllm-m2t";
    public string Language { get; set; } = "auto";
    public string OutputLanguage { get; set; } = "en";
    public bool Stream { get; set; } = true;

    public void Validate(bool httpsOnly = false)
    {
        static void Check(string? value, int max, bool empty = false)
        {
            if (value == null || value.Length > max || (!empty && string.IsNullOrWhiteSpace(value)) || value.Any(char.IsControl))
                throw new FormatException("Invalid Engine settings field.");
        }
        Check(BaseUrl, 4096); Check(ApiKey, 8192, true); Check(GenerationModel, 256);
        Check(RecognitionModel, 256); Check(Language, 64); Check(OutputLanguage, 64);
        if (ApiKey.Trim().Any(c => char.IsWhiteSpace(c) || c > 126)) throw new FormatException("Invalid API key format.");
        var uri = new Uri(MotionApiClient.NormalizeBaseUrl(BaseUrl));
        if (uri.Scheme == "http" && (httpsOnly || (!uri.IsLoopback && !AllowInsecureRemoteHttp)))
            throw new FormatException("HTTPS is required for this connection.");
        if (RecognitionModel is not ("mg-motionllm-m2t" or "mg-motionllm-m2dt")) throw new FormatException("Unsupported recognition model.");
    }
    public static EngineConnectionSettings Read(Stream input, bool requireBaseUrl = true, bool httpsOnly = false)
    {
        var result = SettingsJson.Read(input, root =>
        {
            var motion = SettingsJson.Section(root, "motion");
            if (requireBaseUrl && !motion.EnumerateObject().Any(p => string.Equals(p.Name, "baseUrl", StringComparison.OrdinalIgnoreCase)))
                throw new FormatException("motion.baseUrl is required.");
            return motion.Deserialize<EngineConnectionSettings>(SettingsJson.Options) ?? throw new FormatException("Invalid motion settings.");
        });
        result.Validate(httpsOnly);
        return result;
    }
    /// <summary>Apply local environment overrides. Never forward a stored key or TLS exception to a changed endpoint.</summary>
    public void ApplyEnvironment()
    {
        var url = Environment.GetEnvironmentVariable("MOTION_API_BASE_URL");
        if (!string.IsNullOrWhiteSpace(url) && MotionApiClient.NormalizeBaseUrl(url) != MotionApiClient.NormalizeBaseUrl(BaseUrl))
        {
            BaseUrl = url; ApiKey = ""; AllowInsecureRemoteHttp = false; SkipTlsVerification = false;
        }
        ApiKey = Environment.GetEnvironmentVariable("MOTION_API_KEY") ?? ApiKey;
        Validate();
    }
    public byte[] Encode(bool httpsOnly = false)
    {
        Validate(httpsOnly);
        return JsonSerializer.SerializeToUtf8Bytes(new { motion = this }, SettingsJson.Options);
    }
}
