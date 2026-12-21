using MotionAI.DotNet;
using MotionAI.DotNet.UChat;
using StereoKit;

namespace MotionAI.StereoKit;

/// <summary>All StereoKit calls must be on its frame thread. The stream ring stays below 100 ms.</summary>
public sealed class StereoKitUChatAudio : IDisposable
{
    readonly UChatEngine chat;
    readonly VoicePcmEncoder encoder=new(48000,1,24000);
    readonly float[] mic=new float[4096], audio=new float[480], up=new float[960];
    readonly Action<byte[]> send;
    float[] read;
    Sound? stream;
    SoundInst instance;
    int epoch;
    bool started,wasCalibrating;
    long renderEnd=long.MinValue;
    // Give the estimated reference clock 40 ms of headroom for frame polling
    // and ADC latency. AEC delay includes this offset (not a measured DAC time).
    const int ReferenceLeadSamples=960;
    string profileDirectory="",deviceKey="";
    public StereoKitUChatAudio(UChatEngine chat){this.chat=chat;send=chat.SendCapturedPcm;read=mic;epoch=chat.Audio.Epoch;}
    public void Start(string device,string? profilePath=null){if(Microphone.IsRecording)throw new InvalidOperationException("Microphone already in use");if(!Microphone.Start(device=="default"?null:device))throw new IOException("Microphone start failed");started=true;profileDirectory=profilePath??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"MotionAI","aec");deviceKey="StereoKit|"+device+"|48000|aec3-head-relative-lead40";chat.StartAudioCalibration(profileDirectory,deviceKey);wasCalibrating=chat.AudioProcessing.CalibrationActive;}
    public bool Recalibrate()=>started&&chat.TryRecalibrateAudio(profileDirectory,deviceKey);
    public void Tick(Vec3 position)
    {
        if(!started)return;
        if(!Microphone.IsRecording)throw new IOException("Microphone stopped");
        if(epoch!=chat.Audio.Epoch){epoch=chat.Audio.Epoch;renderEnd=long.MinValue;if(stream!=null)instance.Stop();stream=null;chat.AudioProcessing.DiscardFutureRender(UChatAudioProcessor.NowSamples-ReferenceLeadSamples);}
        bool calibrating=chat.AudioProcessing.CalibrationActive;
        // AEC must train against the same playback path used for TTS. In AEC
        // mode keep the source at the listener, avoiding avatar-distance/pan
        // changes to the room response. Other modes retain spatial playback.
        if(chat.AudioProcessing.Mode==UChatAudioMode.AecFullDuplex)position=Input.Head.position;
        for(int i=0;i<5&&(chat.AudioProcessing.CalibrationActive?chat.AudioProcessing.CalibrationNeedsRender:chat.Audio.Count>0);i++){
            if(stream!=null&&stream.UnreadSamples>=3840)break;
            bool local=chat.AudioProcessing.CalibrationActive;int n=local?chat.AudioProcessing.ReadCalibrationRender(audio):chat.Audio.Read(audio);if(n==0)break;
            // StereoKit uses 48 kHz. Duplicate samples (2x) for a simple bounded conversion.
            // Keep the existing exact-length stream write for a partial last chunk.
            float[] chunk=n==audio.Length?up:new float[2*n];for(int k=0;k<n;k++){chunk[k*2]=audio[k];chunk[k*2+1]=audio[k];}
            int queued=stream==null?0:(int)stream.UnreadSamples;
            long renderStart=UChatAudioProcessor.NowSamples+queued/2-ReferenceLeadSamples;
            bool fresh=stream==null||!instance.IsPlaying||renderEnd==long.MinValue||(queued==0&&Math.Abs(renderStart-renderEnd)>480);
            if(!fresh&&Math.Abs(renderStart-renderEnd)<=2400)renderStart=renderEnd;
            renderEnd=renderStart+n;
            if(stream==null){stream=Sound.CreateStream(.5f);stream.WriteSamples(chunk);instance=stream.Play(position);}
            else{stream.WriteSamples(chunk);if(!instance.IsPlaying)instance=stream.Play(position);}
            chat.AudioProcessing.WriteRender(audio,n,renderStart,fresh);
            chat.MarkAudioDelivered(n,stream.UnreadSamples/48000.0+.12);
        }
        if(stream!=null&&instance.IsPlaying)instance.Position=position;
        for(int i=0;i<8&&Microphone.Sound.UnreadSamples>0;i++){
            int n=Microphone.Sound.ReadSamples(ref read);if(n<=0)break;
            // The post-read queue depth plus the samples actually read anchors
            // the first sample, rather than assuming the pre-read depth stayed fixed.
            long first=UChatAudioProcessor.NowSamples-((long)Microphone.Sound.UnreadSamples+n)/2-encoder.PendingSamples;
            chat.AudioProcessing.BeginCapture(first);encoder.Feed(read,0,n,send);
        }
        chat.AudioProcessing.TickCalibration();
        if((wasCalibrating||calibrating)&&!chat.AudioProcessing.CalibrationActive)
            Console.WriteLine("[MotionAI] StereoKit calibration result:\n"+chat.AudioProcessing.Status);
        wasCalibrating=chat.AudioProcessing.CalibrationActive;
    }
    public void Dispose(){chat.AudioProcessing.FlushTrace();if(started&&Microphone.IsRecording)Microphone.Stop();started=false;if(stream!=null)instance.Stop();stream=null;}
}
