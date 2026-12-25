using System.Net;
using System.Text.Json;
using MotionAI.AndroidSupport;
using MotionAI.Core;

namespace LLMChat.AndroidApp;

// VoiceEngine v0.2.3 consumes a config filename. Keep the durable copy encrypted;
// expose a private, short-lived file only during an explicit setup session.
internal sealed class AndroidTtsSettings : IDisposable
{
    const string Name = "audio-setup-tts.json";
    readonly EncryptedSettingsStore store;
    readonly string runtimeFile;
    public AndroidTtsSettings(string directory, string cacheDirectory)
    {
        store = new(Path.Combine(directory, "avatar.tts.enc"), "motionai.llmchat.tts.v1");
        runtimeFile = Path.Combine(cacheDirectory, "motionai-audio-setup", Name);
        Clear(); // also remove leftovers after force-stop or crash
    }
    public bool HasConfig() => store.Exists;

    static void Validate(byte[] bytes)
    {
        using var document = JsonDocument.Parse(bytes);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new FormatException("Invalid TTS settings");
        var fields = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in root.EnumerateObject())
            if (!fields.TryAdd(p.Name, p.Value)) throw new FormatException("Duplicate TTS field");
        string Required(string name) => fields.TryGetValue(name, out var value) && value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()! : throw new FormatException("Missing TTS field");
        var url = Required("url");
        _ = Required("model");
        foreach (var name in new[] { "voice", "apiKey" })
            if (fields.TryGetValue(name, out var value) && value.ValueKind != JsonValueKind.String)
                throw new FormatException("Invalid TTS field");
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrWhiteSpace(uri.Host) || uri.IsLoopback || !string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment) || uri.Host.TrimEnd('.').Equals("localhost", StringComparison.OrdinalIgnoreCase))
            throw new FormatException("Reachable HTTPS TTS endpoint required");
        if (IPAddress.TryParse(uri.Host.Trim('[', ']'), out var ip) && (IPAddress.IsLoopback(ip) || ip.Equals(IPAddress.Any) || ip.Equals(IPAddress.IPv6Any)))
            throw new FormatException("Reachable HTTPS TTS endpoint required");
    }
    public void Import(string? stagingDirectory)
    {
        if (stagingDirectory == null) return;
        var staged = Path.Combine(stagingDirectory, Name);
        if (!File.Exists(staged)) return;
        try
        {
            byte[] plain = EncryptedSettingsStore.ReadBounded(staged, EngineConnectionSettings.MaxBytes);
            try { Validate(plain); store.Save(plain); }
            finally { Array.Clear(plain); }
            global::Android.Util.Log.Info("LLMChat", "ADB TTS configuration imported");
        }
        catch (Exception e)
        {
            // An optional bad TTS file must not replace a valid saved configuration
            // or prevent normal conversation. Do not log credentials or URLs.
            global::Android.Util.Log.Warn("LLMChat", "TTS import rejected; previous configuration retained (" + e.GetType().Name + ")");
        }
        finally
        {
            try { File.Delete(staged); }
            catch (Exception) { global::Android.Util.Log.Warn("LLMChat", "Remove staged audio-setup-tts.json manually"); }
        }
    }
    public string Prepare()
    {
        Clear();
        byte[] plain = store.Load();
        try
        {
            Validate(plain);
            Directory.CreateDirectory(Path.GetDirectoryName(runtimeFile)!);
            using var output = new FileStream(runtimeFile, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            output.Write(plain);
            return runtimeFile;
        }
        catch { Clear(); throw; }
        finally { Array.Clear(plain); }
    }
    public void Clear()
    {
        try { if (File.Exists(runtimeFile)) File.Delete(runtimeFile); }
        catch (Exception) { global::Android.Util.Log.Warn("LLMChat", "Unable to remove private temporary TTS configuration"); }
    }
    public void Dispose() => Clear();
}
