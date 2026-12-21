using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using MotionAI.DotNet;

namespace MotionAI.AndroidSupport;

/// <summary>Versioned AES-GCM storage using each application's own Android Keystore alias.</summary>
internal sealed class EncryptedSettingsStore(string file, string alias)
{
    const int IvLength = 12, TagLength = 16, HeaderLength = 1 + IvLength;
    readonly object gate = new();
    public bool Exists => File.Exists(file);
    IKey Key(bool create)
    {
        using var store = KeyStore.GetInstance("AndroidKeyStore")!;
        store.Load(null, null);
        var key = store.GetKey(alias, null);
        if (key != null) return key;
        if (!create) throw new IOException("Settings key unavailable.");
        using var generator = KeyGenerator.GetInstance("AES", "AndroidKeyStore")!;
        using var builder = new KeyGenParameterSpec.Builder(alias, KeyStorePurpose.Encrypt | KeyStorePurpose.Decrypt);
        using var spec = builder.SetBlockModes("GCM").SetEncryptionPaddings("NoPadding").SetKeySize(256).Build();
        generator.Init(spec);
        return generator.GenerateKey()!;
    }
    public static byte[] ReadBounded(string path, int max)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length < 1 || stream.Length > max) throw new FormatException("Invalid settings length.");
        var data = new byte[(int)stream.Length]; stream.ReadExactly(data); return data;
    }
    public byte[] Load()
    {
        lock (gate)
        {
            byte[] data = ReadBounded(file, EngineConnectionSettings.MaxBytes + HeaderLength + TagLength);
            if (data.Length < HeaderLength + TagLength || data[0] != 1) throw new FormatException("Invalid encrypted settings.");
            using var key = Key(false);
            using var cipher = Cipher.GetInstance("AES/GCM/NoPadding")!;
            using var parameters = new GCMParameterSpec(128, data[1..HeaderLength]);
            cipher.Init(CipherMode.DecryptMode, key, parameters);
            return cipher.DoFinal(data[HeaderLength..])!;
        }
    }
    public void Save(byte[] plain)
    {
        if (plain.Length < 1 || plain.Length > EngineConnectionSettings.MaxBytes) throw new FormatException("Invalid settings length.");
        lock (gate)
        {
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using var key = Key(true);
                using var cipher = Cipher.GetInstance("AES/GCM/NoPadding")!;
                cipher.Init(CipherMode.EncryptMode, key);
                byte[] iv = cipher.GetIV()!;
                if (iv.Length != IvLength) throw new IOException("Unexpected encryption IV.");
                byte[] encrypted = cipher.DoFinal(plain)!;
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                { output.WriteByte(1); output.Write(iv); output.Write(encrypted); output.Flush(true); }
                File.Move(temp, file, true);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
    }
}
