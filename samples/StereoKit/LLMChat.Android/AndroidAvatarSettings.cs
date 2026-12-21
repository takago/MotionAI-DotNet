using MotionAI.AndroidSupport;
using MotionAI.DotNet;
using MotionAI.DotNet.Avatar;

namespace MotionAI.VoiceAvatar.AndroidApp;

internal sealed class AndroidAvatarSettings(string directory)
{
    readonly EncryptedSettingsStore store = new(Path.Combine(directory, "avatar.settings.enc"), "motionai.voiceavatar.settings.v1");
    static AvatarSettings Parse(byte[] bytes)
    {
        using var input=new MemoryStream(bytes,false);var settings=AvatarSettings.Read(input);
        settings.Motion.Validate(httpsOnly:true);settings.Llm.Validate(httpsOnly:true);
        var motion=new Uri(settings.Motion.BaseUrl);var chat=settings.Chat.Endpoint();
        if(motion.IsLoopback||chat.IsLoopback||chat.Scheme!="wss")throw new FormatException("Reachable HTTPS/WSS endpoints required");
        return settings;
    }
    public AvatarSettings Load(string? stagingDir)
    {
        string? staged = stagingDir == null ? null : Path.Combine(stagingDir, "settings.json");
        if (staged != null && File.Exists(staged))
        {
            try
            {
                byte[] plain = EncryptedSettingsStore.ReadBounded(staged, EngineConnectionSettings.MaxBytes);
                try
                {
                    var result = Parse(plain); store.Save(plain);
                    global::Android.Util.Log.Info("VoiceAvatar", "ADB configuration imported"); return result;
                }
                finally { Array.Clear(plain); }
            }
            finally
            {
                // Invalid imports never overwrite encrypted settings; staged plaintext is single-use.
                try { File.Delete(staged); }
                catch (Exception) { global::Android.Util.Log.Warn("VoiceAvatar", "Remove staged settings.json manually"); }
            }
        }
        if (!store.Exists) throw new IOException("No configuration; use make llmchat-config");
        byte[] decoded = store.Load();
        try { return Parse(decoded); }
        finally { Array.Clear(decoded); }
    }
}
