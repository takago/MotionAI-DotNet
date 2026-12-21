using System.Text.Json;
using MotionAI.DotNet;
using StereoKit;

namespace MotionAI.StereoKit;

/// <summary>Morph expressions for the pinned StereoKit 0.3.11 CPU skinning path.
/// Never updates the loader's original mesh; fail closed for ambiguous or unsupported mappings.</summary>
internal sealed class StereoKitMorphExpressions
{
    sealed class Primitive
    {
        public readonly ModelNode Node;
        public readonly string OriginalId;
        public readonly Vertex[] Base, Work;
        public readonly Dictionary<int, (float[]? Position, float[]? Normal)> Deltas = new();
        public readonly Dictionary<int, float> Last = new();
        public readonly Dictionary<int, float> Current = new();
        public Primitive(ModelNode node, Vertex[] vertices) { Node = node; OriginalId = node.Mesh.Id; Base = vertices; Work = (Vertex[])vertices.Clone(); }
    }
    sealed record Binding(Primitive Primitive, int Target, float Weight);
    sealed record Expression(VrmExpressionDefinition Definition, List<Binding> Bindings);
    readonly Dictionary<string, Expression> expressions = new();
    readonly Dictionary<(int, int), Primitive> primitives = new();
    Primitive[] used = Array.Empty<Primitive>();
    bool failed;
    public string[] Names => expressions.Keys.Where(x => x != "aa").ToArray();
    static bool Match(Vertex[] vertices, float[] positions)
    {
        if (vertices.Length * 3 != positions.Length) return false;
        for (int i = 0; i < vertices.Length; i++)
        {
            var v = vertices[i].pos;
            if (Math.Abs(v.x - positions[i * 3]) > .00001f || Math.Abs(v.y - positions[i * 3 + 1]) > .00001f || Math.Abs(v.z - positions[i * 3 + 2]) > .00001f) return false;
        }
        return true;
    }
    public StereoKitMorphExpressions(VrmAvatar avatar, string path)
    {
        using var glb = Glb.Read(path);
        var nodes = glb.Json.GetProperty("nodes"); var meshes = glb.Json.GetProperty("meshes");
        var visuals = avatar.Model.Visuals.ToArray();
        long storedFloats = 0;
        foreach (var definition in VrmExpressionCatalog.Read(glb.Json))
        {
            try
            {
                var bindings = new List<Binding>();
                foreach (var bind in definition.Binds)
                {
                    var node = nodes[bind.Node];
                    // This adapter only handles skinned primitives with an unambiguous loader mapping.
                    if (!node.TryGetProperty("skin", out _) || !node.TryGetProperty("name", out var name) || !node.TryGetProperty("mesh", out var mesh)) throw new NotSupportedException();
                    string n = name.GetString() ?? "";
                    var sourcePrimitives = meshes[mesh.GetInt32()].GetProperty("primitives");
                    for (int p = 0; p < sourcePrimitives.GetArrayLength(); p++)
                    {
                        var source = sourcePrimitives[p];
                        if (!source.TryGetProperty("targets", out var targets) || bind.Target >= targets.GetArrayLength()) throw new NotSupportedException();
                        var target = targets[bind.Target];
                        bool pos = target.TryGetProperty("POSITION", out var posIndex), norm = target.TryGetProperty("NORMAL", out var normIndex);
                        if (target.TryGetProperty("TANGENT", out _)) throw new NotSupportedException();
                        if (!pos && !norm) continue;
                        if (!primitives.TryGetValue((bind.Node, p), out var primitive))
                        {
                            var positions = VrmMorphAccessor.Read(glb, source.GetProperty("attributes").GetProperty("POSITION").GetInt32());
                            var matching = visuals.Where(v => v.Name == n && v.Mesh.VertCount * 3 == positions.Length).Select(v => (Node: v, Vertices: v.Mesh.GetVerts())).Where(v => v.Vertices != null && Match(v.Vertices, positions)).ToArray();
                            if (matching.Length != 1 || primitives.Values.Any(v => v.OriginalId == matching[0].Node.Mesh.Id) || primitives.Count >= 16) throw new NotSupportedException();
                            primitive = new Primitive(matching[0].Node, matching[0].Vertices); primitives.Add((bind.Node, p), primitive);
                        }
                        if (!primitive.Deltas.ContainsKey(bind.Target))
                        {
                            int count = primitive.Base.Length;
                            storedFloats += (long)count * 3 * ((pos ? 1 : 0) + (norm ? 1 : 0));
                            if (storedFloats > 6_000_000) throw new NotSupportedException();
                            primitive.Deltas.Add(bind.Target, (pos ? VrmMorphAccessor.Read(glb, posIndex.GetInt32(), count) : null, norm ? VrmMorphAccessor.Read(glb, normIndex.GetInt32(), count) : null));
                        }
                        bindings.Add(new(primitive, bind.Target, bind.Weight));
                    }
                }
                if (bindings.Count > 0) expressions.Add(definition.Name, new(definition, bindings));
            }
            catch (Exception e) when (e is FormatException or NotSupportedException or InvalidOperationException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException)
            { Console.Error.WriteLine("[MotionAI] Unsupported StereoKit morph preset: " + definition.Name); }
        }
        used = expressions.Values.SelectMany(x => x.Bindings).Select(x => x.Primitive).Distinct().ToArray();
        Console.WriteLine("[MotionAI] StereoKit morph presets: " + string.Join(",", expressions.Keys));
    }
    public void Apply(IReadOnlyDictionary<string, float> weights, float lip)
    {
        if (failed || expressions.Count == 0) return;
        // On first draw the native animation system copies the skinned meshes. Do not mutate originals.
        if (used.Any(p => p.Node.Mesh == null || p.Node.Mesh.Id == p.OriginalId)) return;
        try
        {
            foreach (var p in used) p.Current.Clear();
            float mouthBlend = 0; bool mouthBlocked = false;
            foreach (var pair in expressions)
            {
                if (pair.Key == "aa") continue;
                if (!weights.TryGetValue(pair.Key, out var w)) continue;
                w = pair.Value.Definition.Binary ? (w > .5f ? 1 : 0) : Math.Clamp(w, 0, 1);
                if (w <= 0) continue;
                if (pair.Value.Definition.OverrideMouth == "block") mouthBlocked = true;
                if (pair.Value.Definition.OverrideMouth == "blend") mouthBlend += w;
                Accumulate(pair.Value, w);
            }
            if (expressions.TryGetValue("aa", out var mouth) && !mouthBlocked) Accumulate(mouth, Math.Clamp(lip, 0, 1) * (1 - Math.Clamp(mouthBlend, 0, 1)));
            void Accumulate(Expression e, float w)
            {
                if (e.Definition.Binary) w = w > .5f ? 1 : 0;
                if (w <= 0) return;
                foreach (var b in e.Bindings) { var t = b.Primitive.Current; t.TryGetValue(b.Target, out var old); t[b.Target] = Math.Clamp(old + w * b.Weight, 0, 1); }
            }
            foreach (var p in used)
            {
                var current = p.Current;
                if (current.Count == p.Last.Count && current.All(x => p.Last.TryGetValue(x.Key, out var old) && Math.Abs(x.Value - old) < .002f)) continue;
                if (p.Node.Mesh.VertCount != p.Base.Length) throw new InvalidOperationException();
                Array.Copy(p.Base, p.Work, p.Base.Length);
                foreach (var weight in current)
                {
                    if (weight.Value <= 0) continue;
                    var delta = p.Deltas[weight.Key];
                    for (int i = 0; i < p.Work.Length; i++)
                    {
                        int k = i * 3; float w = weight.Value;
                        if (delta.Position is {} d) p.Work[i].pos += new Vec3(d[k] * w, d[k+1] * w, d[k+2] * w);
                        if (delta.Normal is {} n) p.Work[i].norm += new Vec3(n[k] * w, n[k+1] * w, n[k+2] * w);
                    }
                }
                for (int i = 0; i < p.Work.Length; i++)
                {
                    var n = p.Work[i].norm; float len = MathF.Sqrt(n.x*n.x+n.y*n.y+n.z*n.z);
                    if (len > .00001f) p.Work[i].norm = new Vec3(n.x/len,n.y/len,n.z/len);
                }
                p.Node.Mesh.SetVerts(p.Work, false); p.Last.Clear(); foreach (var w in current) p.Last[w.Key] = w.Value;
            }
        }
        catch (Exception)
        {
            failed = true;
            foreach (var p in used) try { if (p.Node.Mesh.Id != p.OriginalId && p.Node.Mesh.VertCount == p.Base.Length) p.Node.Mesh.SetVerts(p.Base, false); } catch (Exception) { }
            Console.Error.WriteLine("[MotionAI] StereoKit morph expressions disabled after renderer failure");
        }
    }
}
