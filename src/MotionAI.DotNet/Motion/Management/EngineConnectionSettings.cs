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
    static readonly JsonSerializerOptions JsonOptions = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, WriteIndented = true };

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
        using var output = new MemoryStream();
        byte[] buffer = new byte[4096];
        int n;
        while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
        {
            if (output.Length + n > MaxBytes) throw new FormatException("Settings exceed 64 KiB.");
            output.Write(buffer, 0, n);
        }
        byte[] data = output.ToArray();
        try
        {
            int start = data.Length >= 3 && data[0] == 0xef && data[1] == 0xbb && data[2] == 0xbf ? 3 : 0;
            using var doc = JsonDocument.Parse(data.AsMemory(start));
            if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new FormatException("Expected a JSON settings object.");
            var root = doc.RootElement;
            static HashSet<string> Unique(JsonElement obj)
            {
                if (obj.ValueKind != JsonValueKind.Object) throw new FormatException("Expected a JSON settings object.");
                var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (var property in obj.EnumerateObject())
                    if (!keys.Add(property.Name)) throw new FormatException("Duplicate settings field.");
                return keys;
            }
            var seen = Unique(root);
            // Unified settings.json or legacy flat engine.json. Chat is not required for motion-only clients.
            if (seen.Contains("motion"))
            {
                if (seen.Contains("baseUrl") || seen.Contains("apiKey")) throw new FormatException("Ambiguous motion settings.");
                root = root.EnumerateObject().First(p => string.Equals(p.Name, "motion", StringComparison.OrdinalIgnoreCase)).Value;
                seen = Unique(root);
            }
            if (requireBaseUrl && !seen.Contains("baseUrl")) throw new FormatException("baseUrl is required.");
            var result = root.Deserialize<EngineConnectionSettings>(JsonOptions) ?? throw new FormatException("Invalid settings.");
            result.Validate(httpsOnly);
            return result;
        }
        catch (JsonException) { throw new FormatException("Invalid Engine settings JSON or field type."); }
        finally { Array.Clear(data, 0, data.Length); Array.Clear(buffer, 0, buffer.Length); if (output.TryGetBuffer(out var backing) && backing.Array != null) Array.Clear(backing.Array, 0, backing.Array.Length); }
    }
    public byte[] Encode(bool httpsOnly = false)
    {
        Validate(httpsOnly);
        return JsonSerializer.SerializeToUtf8Bytes(this, JsonOptions);
    }
}
