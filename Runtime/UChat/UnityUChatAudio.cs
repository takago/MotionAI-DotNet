using System;
using System.Threading;
using System.IO;
using System.Threading.Tasks;
using MotionAI.DotNet.UChat;
using UnityEngine;

namespace MotionAI
{
    /// <summary>Capture on the Unity thread; playback callback reads the bounded PCM FIFO.</summary>
    public sealed class UnityUChatAudio : IDisposable
    {
        readonly UChatEngine chat;
        readonly AudioSource output;
        MicrophoneCapture capture;
        AudioClip clip;
        int epoch;
        bool disposed;
        string profileDirectory,deviceKey;
        UnityAecRenderTap renderTap;
        readonly double latency;
        readonly Action<byte[]> send;
        readonly Action<long> beginCapture;
        public UnityUChatAudio(UChatEngine chat,AudioSource output){this.chat=chat;this.output=output;send=chat.SendCapturedPcm;beginCapture=chat.AudioProcessing.BeginCapture;AudioSettings.GetDSPBufferSize(out int size,out int buffers);latency=Math.Max(.15,(double)size*buffers/Math.Max(1,AudioSettings.outputSampleRate)+.08);}
        public async Task StartAsync(CancellationToken ct)
        {
            capture=new MicrophoneCapture(null,0,24000);
            await capture.StartAsync(ct);ct.ThrowIfCancellationRequested();
            if(disposed)throw new ObjectDisposedException(nameof(UnityUChatAudio));
            profileDirectory=Path.Combine(Application.persistentDataPath,"aec");deviceKey="Unity|"+string.Join("|",Microphone.devices)+"|"+AudioSettings.outputSampleRate+"|"+AudioSettings.speakerMode;
            chat.StartAudioCalibration(profileDirectory,deviceKey);
            if(chat.AudioProcessing.Mode==UChatAudioMode.AecFullDuplex){renderTap=output.gameObject.AddComponent<UnityAecRenderTap>();renderTap.Initialize(chat.AudioProcessing,AudioSettings.outputSampleRate);}
            clip=AudioClip.Create("uChat PCM",24000,1,24000,true,Read);output.clip=clip;output.loop=true;output.spatialBlend=0;epoch=chat.Audio.Epoch;output.Play();
        }
        void Read(float[] samples){bool local=chat.AudioProcessing.CalibrationActive;int n=local?chat.AudioProcessing.ReadCalibrationRender(samples):chat.Audio.Read(samples);chat.MarkAudioDelivered(n,latency);}
        public bool Recalibrate()=>!disposed&&capture!=null&&chat.TryRecalibrateAudio(profileDirectory,deviceKey);
        public void Tick(){if(disposed||capture==null||clip==null)return;int current=chat.Audio.Epoch;if(epoch!=current){epoch=current;output.Stop();chat.AudioProcessing.DiscardFutureRender(UChatAudioProcessor.NowSamples);output.Play();}capture.Poll(send,beginCapture);chat.AudioProcessing.TickCalibration();}
        public void Dispose(){if(disposed)return;disposed=true;chat.AudioProcessing.FlushTrace();if(renderTap!=null){renderTap.Detach();UnityEngine.Object.Destroy(renderTap);renderTap=null;}capture?.Dispose();capture=null;output.Stop();output.clip=null;if(clip!=null)UnityEngine.Object.Destroy(clip);clip=null;}
    }
}
