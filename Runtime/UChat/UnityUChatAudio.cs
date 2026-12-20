using System;
using System.Threading;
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
        readonly double latency;
        public UnityUChatAudio(UChatEngine chat,AudioSource output){this.chat=chat;this.output=output;AudioSettings.GetDSPBufferSize(out int size,out int buffers);latency=Math.Max(.15,(double)size*buffers/Math.Max(1,AudioSettings.outputSampleRate)+.08);}
        public async Task StartAsync(CancellationToken ct)
        {
            capture=new MicrophoneCapture(null,0,24000);
            await capture.StartAsync(ct);ct.ThrowIfCancellationRequested();
            if(disposed)throw new ObjectDisposedException(nameof(UnityUChatAudio));
            clip=AudioClip.Create("uChat PCM",24000,1,24000,true,Read);output.clip=clip;output.loop=true;output.spatialBlend=0;epoch=chat.Audio.Epoch;output.Play();
        }
        void Read(float[] samples){int n=chat.Audio.Read(samples);chat.MarkAudioDelivered(n,latency);}
        public void Tick(){if(disposed||capture==null||clip==null)return;int current=chat.Audio.Epoch;if(epoch!=current){epoch=current;output.Stop();output.Play();}capture.Poll(chat.SendPcm);}
        public void Dispose(){if(disposed)return;disposed=true;capture?.Dispose();capture=null;output.Stop();output.clip=null;if(clip!=null)UnityEngine.Object.Destroy(clip);clip=null;}
    }
}
