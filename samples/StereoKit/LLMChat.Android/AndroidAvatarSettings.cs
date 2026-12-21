using Android.Security.Keystore;
using Java.Security;
using Javax.Crypto;
using Javax.Crypto.Spec;
using MotionAI.DotNet.Avatar;

namespace MotionAI.VoiceAvatar.AndroidApp;

internal sealed class AndroidAvatarSettings(string directory)
{
    const string Alias="motionai.voiceavatar.settings.v1";
    const int Limit=65536,IvLength=12;
    string Stored=>Path.Combine(directory,"avatar.settings.enc");
    static IKey Key(bool create)
    {
        using var store=KeyStore.GetInstance("AndroidKeyStore")!;store.Load(null,null);
        var key=store.GetKey(Alias,null);if(key!=null)return key;
        if(!create)throw new IOException("Key missing");
        using var generator=KeyGenerator.GetInstance("AES","AndroidKeyStore")!;
        using var builder=new KeyGenParameterSpec.Builder(Alias,KeyStorePurpose.Encrypt|KeyStorePurpose.Decrypt);
        using var spec=builder.SetBlockModes("GCM").SetEncryptionPaddings("NoPadding").SetKeySize(256).Build();
        generator.Init(spec);return generator.GenerateKey()!;
    }
    static AvatarSettings Parse(byte[] bytes)
    {
        using var input=new MemoryStream(bytes,false);var settings=AvatarSettings.Read(input);
        settings.Motion.Validate(httpsOnly:true);settings.Llm.Validate(httpsOnly:true);
        var motion=new Uri(settings.Motion.BaseUrl);var chat=settings.Chat.Endpoint();
        if(motion.IsLoopback||chat.IsLoopback||chat.Scheme!="wss")throw new FormatException("Reachable HTTPS/WSS endpoints required");
        return settings;
    }
    void Save(byte[] plain)
    {
        string tmp=Stored+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{
            using var key=Key(true);using var cipher=Cipher.GetInstance("AES/GCM/NoPadding")!;
            cipher.Init(CipherMode.EncryptMode,key);byte[] iv=cipher.GetIV()!;
            if(iv.Length!=IvLength)throw new IOException("Unexpected IV");
            byte[] encrypted=cipher.DoFinal(plain)!;
            using(var output=new FileStream(tmp,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                output.WriteByte(1);output.Write(iv);output.Write(encrypted);output.Flush(true);
            }
            File.Move(tmp,Stored,true);
        }finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    static byte[] ReadBounded(string path,int max)
    {
        using var stream=File.OpenRead(path);
        if(stream.Length<1||stream.Length>max)throw new FormatException("Invalid settings length");
        var data=new byte[(int)stream.Length];stream.ReadExactly(data);return data;
    }
    public AvatarSettings Load(string? stagingDir)
    {
        string? staged=stagingDir==null?null:Path.Combine(stagingDir,"avatar.json");
        if(staged!=null&&File.Exists(staged)){
            try{
                byte[] plain=ReadBounded(staged,Limit);
                try{var result=Parse(plain);Save(plain);global::Android.Util.Log.Info("VoiceAvatar","ADB configuration imported");return result;}
                finally{Array.Clear(plain);}
            }finally{
                // Explicit ADB staging file is single-use, even if invalid. Existing encrypted settings are unchanged on failure.
                try{File.Delete(staged);}catch(Exception){global::Android.Util.Log.Warn("VoiceAvatar","Remove staged avatar.json manually");}
            }
        }
        if(!File.Exists(Stored))throw new IOException("No configuration; use make voiceavatar-config");
        byte[] data=ReadBounded(Stored,Limit+1+IvLength+16);
        if(data.Length<1+IvLength+16||data[0]!=1)throw new FormatException("Invalid encrypted settings");
        using var key=Key(false);using var cipher=Cipher.GetInstance("AES/GCM/NoPadding")!;
        using var spec=new GCMParameterSpec(128,data[1..(1+IvLength)]);
        cipher.Init(CipherMode.DecryptMode,key,spec);
        byte[] decoded=cipher.DoFinal(data[(1+IvLength)..])!;
        try{return Parse(decoded);}finally{Array.Clear(decoded);}
    }
}
