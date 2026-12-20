using MotionAI.DotNet;
using MotionAI.DotNet.UChat;
using StereoKit;

namespace MotionAI.StereoKit;

/// <summary>All StereoKit calls must be on its frame thread. The stream ring stays below 100 ms.</summary>
public sealed class StereoKitUChatAudio : IDisposable
{
    readonly UChatEngine chat;
    readonly VoicePcmEncoder encoder=new(48000,1,24000);
    readonly float[] mic=new float[4096], audio=new float[480];
    float[] read;
    Sound? stream;
    SoundInst instance;
    int epoch;
    bool started;
    public StereoKitUChatAudio(UChatEngine chat){this.chat=chat;read=mic;epoch=chat.Audio.Epoch;}
    public void Start(string device){if(Microphone.IsRecording)throw new InvalidOperationException("Microphone already in use");if(!Microphone.Start(device=="default"?null:device))throw new IOException("Microphone start failed");started=true;}
    public void Tick(Vec3 position)
    {
        if(!started)return;
        if(!Microphone.IsRecording)throw new IOException("Microphone stopped");
        if(epoch!=chat.Audio.Epoch){epoch=chat.Audio.Epoch;if(stream!=null)instance.Stop();stream=null;}
        for(int i=0;i<5&&chat.Audio.Count>0;i++){
            if(stream!=null&&stream.UnreadSamples>=3840)break;
            int n=chat.Audio.Read(audio);if(n==0)break;
            // StereoKit uses 48 kHz. Duplicate samples (2x) for a simple bounded conversion.
            var up=new float[2*n];for(int k=0;k<n;k++){up[k*2]=audio[k];up[k*2+1]=audio[k];}
            if(stream==null){stream=Sound.CreateStream(.5f);stream.WriteSamples(up);instance=stream.Play(position);}
            else{stream.WriteSamples(up);if(!instance.IsPlaying)instance=stream.Play(position);}
            chat.MarkAudioDelivered(n,stream.UnreadSamples/48000.0+.12);
        }
        if(stream!=null&&instance.IsPlaying)instance.Position=position;
        for(int i=0;i<8&&Microphone.Sound.UnreadSamples>0;i++){
            int n=Microphone.Sound.ReadSamples(ref read);if(n<=0)break;encoder.Feed(read,0,n,chat.SendPcm);
        }
    }
    public void Dispose(){if(started&&Microphone.IsRecording)Microphone.Stop();started=false;if(stream!=null)instance.Stop();stream=null;}
}
