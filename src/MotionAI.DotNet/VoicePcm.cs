namespace MotionAI.DotNet;

/// <summary>Mono 48 kHz float input, 16 kHz PCM WAV output. Single-threaded; no device dependency.</summary>
public sealed class VoicePcm
{
    readonly int maxSamples; readonly bool vad;
    readonly Queue<short[]> history = new();
    readonly List<short> pcm = new();
    readonly short[] frame = new short[320];
    int inputCount, decimation, frameCount, silentFrames; double sum; bool speech;
    public bool Complete { get; private set; }
    public int SampleCount => pcm.Count;
    public VoicePcm(int seconds, bool vad = true)
    {
        if (seconds < 1 || seconds > 30) throw new ArgumentOutOfRangeException(nameof(seconds));
        maxSamples = seconds * 48000; this.vad = vad; speech = !vad;
    }
    public void Push(float[] samples, int count)
    {
        if (samples == null || count < 0 || count > samples.Length) throw new ArgumentException("Invalid sample count");
        for (int i = 0; i < count && !Complete; i++)
        {
            float x = samples[i]; sum += float.IsNaN(x) || float.IsInfinity(x) ? 0 : Math.Max(-1, Math.Min(1, x));
            inputCount++;
            if (++decimation == 3)
            {
                frame[frameCount++] = (short)Math.Round(sum / 3 * 32767); sum = 0; decimation = 0;
                if (frameCount == frame.Length) FlushFrame();
            }
            if (inputCount >= maxSamples) Complete = true;
        }
    }
    void FlushFrame()
    {
        if (frameCount == 0) return;
        int count = frameCount; frameCount = 0;
        bool active = false;
        if (vad)
        {
            double energy = 0;
            for (int i = 0; i < count; i++) { double y = frame[i] / 32768.0; energy += y*y; }
            active = Math.Sqrt(energy / count) >= .012;
        }
        if (!speech)
        {
            // Only pre-roll frames must survive reuse of the input buffer.
            var block = new short[count]; Array.Copy(frame, block, count);
            history.Enqueue(block); while (history.Count > 50) history.Dequeue();
            if (active) { speech = true; foreach (var b in history) pcm.AddRange(b); history.Clear(); }
        }
        else
        {
            for (int i = 0; i < count; i++) pcm.Add(frame[i]);
            if (vad) { silentFrames = active ? 0 : silentFrames + 1; if (silentFrames >= 30) Complete = true; }
        }
    }
    public byte[] Finish()
    {
        FlushFrame(); Complete = true;
        if (!speech || pcm.Count < 1600) throw new IOException("No speech detected or microphone unavailable");
        using var result = new MemoryStream(); using var w = new BinaryWriter(result);
        w.Write(new byte[]{82,73,70,70}); w.Write(36+pcm.Count*2); w.Write(new byte[]{87,65,86,69,102,109,116,32});
        w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(16000); w.Write(32000); w.Write((short)2); w.Write((short)16);
        w.Write(new byte[]{100,97,116,97}); w.Write(pcm.Count*2); foreach (short x in pcm) w.Write(x); w.Flush(); return result.ToArray();
    }
}
