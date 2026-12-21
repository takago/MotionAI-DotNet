using System.Buffers.Binary;
using System.Text.Json;

namespace MotionAI.DotNet;

/// <summary>Bounded GLB FLOAT VEC3 morph accessor, including sparse overrides. No external buffers.</summary>
public static class VrmMorphAccessor
{
    static int Int(JsonElement e, string name, int fallback = 0) => e.TryGetProperty(name, out var v) ? v.GetInt32() : fallback;
    static (int offset, int stride) Region(Glb glb, int viewIndex, int offset, int count, int width, bool sparse)
    {
        var v = glb.Json.GetProperty("bufferViews")[viewIndex];
        int start = Int(v, "byteOffset"), length = v.GetProperty("byteLength").GetInt32(), stride = sparse ? width : Int(v, "byteStride", width);
        if (v.GetProperty("buffer").GetInt32() != 0 || start < 0 || length < 0 || offset < 0 || count < 1 || stride < width || (long)start + length > glb.Binary.Length || (long)offset + (long)(count - 1) * stride + width > length)
            throw new FormatException("Invalid morph buffer region");
        return (start + offset, stride);
    }
    static float ReadFloat(byte[] bytes, int offset)
    {
        float v = BitConverter.Int32BitsToSingle(BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(offset, 4)));
        if (float.IsNaN(v) || float.IsInfinity(v)) throw new FormatException("Nonfinite morph delta");
        return v;
    }
    public static float[] Read(Glb glb, int index, int expectedCount = 0)
    {
        var a = glb.Json.GetProperty("accessors")[index];
        int count = a.GetProperty("count").GetInt32();
        if (a.GetProperty("componentType").GetInt32() != 5126 || a.GetProperty("type").GetString() != "VEC3" || count < 1 || count > 150000 || (expectedCount != 0 && count != expectedCount))
            throw new NotSupportedException("Unsupported morph accessor");
        var result = new float[count * 3];
        if (a.TryGetProperty("bufferView", out var view))
        {
            var region = Region(glb, view.GetInt32(), Int(a, "byteOffset"), count, 12, false);
            for (int i = 0; i < count; i++) for (int k = 0; k < 3; k++) result[i * 3 + k] = ReadFloat(glb.Binary, region.offset + i * region.stride + k * 4);
        }
        else if (!a.TryGetProperty("sparse", out _)) throw new FormatException("Missing morph data");
        if (a.TryGetProperty("sparse", out var sparse))
        {
            int n = sparse.GetProperty("count").GetInt32(); if (n < 1 || n > count) throw new FormatException("Invalid sparse count");
            var indices = sparse.GetProperty("indices"); var values = sparse.GetProperty("values");
            int width = indices.GetProperty("componentType").GetInt32() switch { 5121 => 1, 5123 => 2, 5125 => 4, _ => throw new FormatException("Invalid sparse index type") };
            var ir = Region(glb, indices.GetProperty("bufferView").GetInt32(), Int(indices, "byteOffset"), n, width, true);
            var vr = Region(glb, values.GetProperty("bufferView").GetInt32(), Int(values, "byteOffset"), n, 12, true);
            long previous = -1;
            for (int i = 0; i < n; i++)
            {
                int offset = ir.offset + i * width;
                long vertex = width switch { 1 => glb.Binary[offset], 2 => BinaryPrimitives.ReadUInt16LittleEndian(glb.Binary.AsSpan(offset, 2)), _ => BinaryPrimitives.ReadUInt32LittleEndian(glb.Binary.AsSpan(offset, 4)) };
                if (vertex <= previous || vertex >= count) throw new FormatException("Invalid sparse index"); previous = vertex;
                for (int k = 0; k < 3; k++) result[(int)vertex * 3 + k] = ReadFloat(glb.Binary, vr.offset + i * 12 + k * 4);
            }
        }
        return result;
    }
}
