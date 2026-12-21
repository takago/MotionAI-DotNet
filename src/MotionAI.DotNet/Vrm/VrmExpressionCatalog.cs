using System.Text.Json;

namespace MotionAI.DotNet;

public sealed record VrmMorphBind(int Node, int Target, float Weight);
public sealed record VrmExpressionDefinition(string Name, bool Binary, string OverrideMouth, IReadOnlyList<VrmMorphBind> Binds);

/// <summary>Subset of VRM 0.x/1.0 presets for morph-only rendering. Material expressions are not silently approximated.</summary>
public static class VrmExpressionCatalog
{
    public static string Canonical(string name) => name.ToLowerInvariant() switch
    {
        "joy" => "happy", "sorrow" => "sad", "fun" => "relaxed", "a" => "aa",
        "happy" or "sad" or "angry" or "surprised" or "relaxed" or "aa" => name.ToLowerInvariant(), _ => ""
    };
    static bool NonEmpty(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array && v.GetArrayLength() > 0;
    static bool Binary(JsonElement e) => e.TryGetProperty("isBinary", out var b) && b.ValueKind == JsonValueKind.True;
    public static IReadOnlyList<VrmExpressionDefinition> Read(JsonElement root)
    {
        var result = new List<VrmExpressionDefinition>();
        if (!root.TryGetProperty("extensions", out var extensions)) return result;
        var nodes = root.GetProperty("nodes");
        if (extensions.TryGetProperty("VRMC_vrm", out var vrm) && vrm.TryGetProperty("expressions", out var expressions) && expressions.TryGetProperty("preset", out var presets))
        {
            foreach (var preset in presets.EnumerateObject())
            {
                var name = Canonical(preset.Name); var e = preset.Value;
                if (name.Length == 0 || NonEmpty(e, "materialColorBinds") || NonEmpty(e, "textureTransformBinds") || !e.TryGetProperty("morphTargetBinds", out var binds)) continue;
                var list = new List<VrmMorphBind>(); bool valid = true;
                foreach (var b in binds.EnumerateArray())
                {
                    int node = b.GetProperty("node").GetInt32(), index = b.GetProperty("index").GetInt32(); float w = b.GetProperty("weight").GetSingle();
                    if (node < 0 || node >= nodes.GetArrayLength() || index < 0 || !(w >= 0 && w <= 1)) { valid = false; break; }
                    list.Add(new(node, index, w));
                }
                string mouth = e.TryGetProperty("overrideMouth", out var m) ? m.GetString() ?? "none" : "none";
                if (valid && list.Count > 0 && mouth is ("none" or "block" or "blend")) result.Add(new(name, Binary(e), mouth, list));
            }
        }
        else if (extensions.TryGetProperty("VRM", out var legacy) && legacy.TryGetProperty("blendShapeMaster", out var master) && master.TryGetProperty("blendShapeGroups", out var groups))
        {
            foreach (var group in groups.EnumerateArray())
            {
                var name = Canonical(group.TryGetProperty("presetName", out var preset) ? preset.GetString() ?? "" : "");
                if (name.Length == 0 || NonEmpty(group, "materialValues") || !group.TryGetProperty("binds", out var binds)) continue;
                var list = new List<VrmMorphBind>(); bool valid = true;
                foreach (var b in binds.EnumerateArray())
                {
                    int mesh = b.GetProperty("mesh").GetInt32(), target = b.GetProperty("index").GetInt32(); float w = b.GetProperty("weight").GetSingle() / 100;
                    var matching = Enumerable.Range(0, nodes.GetArrayLength()).Where(i => nodes[i].TryGetProperty("mesh", out var v) && v.GetInt32() == mesh).ToArray();
                    if (matching.Length != 1 || target < 0 || !(w >= 0 && w <= 1)) { valid = false; break; }
                    list.Add(new(matching[0], target, w));
                }
                if (valid && list.Count > 0) result.Add(new(name, Binary(group), "none", list));
            }
        }
        return result.GroupBy(x => x.Name).Where(g => g.Count() == 1).Select(g => g.Single()).ToArray();
    }
}
