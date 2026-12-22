using System.Text.Json;

namespace MotionAI.DotNet;

/// <summary>One bounded, BOM-aware reader for private settings, with case-insensitive duplicate checking.</summary>
internal static class SettingsJson
{
    internal static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = true, WriteIndented = true };
    internal static T Read<T>(Stream input, Func<JsonElement, T> read)
    {
        using var output = new MemoryStream();
        byte[] buffer = new byte[4096];
        try
        {
            int n;
            while ((n = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (output.Length + n > EngineConnectionSettings.MaxBytes) throw new FormatException("Settings exceed 64 KiB.");
                output.Write(buffer, 0, n);
            }
            byte[] data = output.ToArray();
            try
            {
                int start = data.Length >= 3 && data[0] == 0xef && data[1] == 0xbb && data[2] == 0xbf ? 3 : 0;
                using var doc = JsonDocument.Parse(data.AsMemory(start), new JsonDocumentOptions { MaxDepth = 32 });
                if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new FormatException("Expected settings object.");
                CheckUnique(doc.RootElement);
                return read(doc.RootElement);
            }
            finally { Array.Clear(data, 0, data.Length); }
        }
        catch (JsonException e) { throw new FormatException($"Invalid settings JSON or field type (line {e.LineNumber}, byte {e.BytePositionInLine})."); }
        finally
        {
            Array.Clear(buffer, 0, buffer.Length);
            if (output.TryGetBuffer(out var backing) && backing.Array != null) Array.Clear(backing.Array, 0, backing.Array.Length);
        }
    }
    static void CheckUnique(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in element.EnumerateObject())
            {
                if (!keys.Add(property.Name)) throw new FormatException("Duplicate settings field.");
                CheckUnique(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var value in element.EnumerateArray()) CheckUnique(value);
    }
    internal static JsonElement Section(JsonElement root, string name)
    {
        if (string.Equals(name, "motion", StringComparison.OrdinalIgnoreCase) && root.EnumerateObject().Any(p => string.Equals(p.Name, "baseUrl", StringComparison.OrdinalIgnoreCase) || string.Equals(p.Name, "apiKey", StringComparison.OrdinalIgnoreCase)))
            throw new FormatException("Use the motion section for connection settings.");
        foreach (var p in root.EnumerateObject())
        {
            if (!string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase)) continue;
            if (p.Value.ValueKind != JsonValueKind.Object) throw new FormatException("Invalid settings section.");
            return p.Value;
        }
        throw new FormatException("Required settings section missing: " + name);
    }
}
