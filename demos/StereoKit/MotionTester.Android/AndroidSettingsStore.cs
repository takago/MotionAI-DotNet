using MotionAI.AndroidSupport;
using MotionAI.DotNet;

namespace MotionAI.StereoKit.Demo;

internal sealed class AndroidSettingsStore(string directory)
{
    readonly EncryptedSettingsStore store = new(Path.Combine(directory, "engine.settings.enc"), "motionai.engine.settings.v1");
    public EngineConnectionSettings Load()
    {
        if (!store.Exists) return new EngineConnectionSettings();
        var plain = store.Load();
        try { using var input = new MemoryStream(plain, false); return EngineConnectionSettings.Read(input, httpsOnly: true); }
        finally { Array.Clear(plain); }
    }
    public void Save(EngineConnectionSettings settings)
    {
        var plain = settings.Encode(httpsOnly: true);
        try { store.Save(plain); }
        finally { Array.Clear(plain); }
    }
}
