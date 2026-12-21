using System;
using System.Threading;
using MotionAI.DotNet.UChat;
using UnityEngine;

namespace MotionAI
{
    // AudioClip PCMReaderCallback may run well ahead of playback. Tap the audio
    // mixer instead, immediately before device buffering. No Unity calls here.
    [AddComponentMenu("")]
    public sealed class UnityAecRenderTap : MonoBehaviour
    {
        UChatAudioProcessor processor;
        int sourceRate,filled;
        double sum;
        readonly float[] reference=new float[8192];
        public void Initialize(UChatAudioProcessor target,int sampleRate){sourceRate=Math.Max(8000,sampleRate);Volatile.Write(ref processor,target);}
        public void Detach()=>Volatile.Write(ref processor,null);
        void OnAudioFilterRead(float[] data,int channels)
        {
            var target=Volatile.Read(ref processor);if(target==null||channels<1||sourceRate<=0)return;
            long start=UChatAudioProcessor.NowSamples;int count=0;
            for(int i=0;i+channels<=data.Length;i+=channels){double mono=0;for(int c=0;c<channels;c++)mono+=data[i+c];mono/=channels;
                int remaining=24000;while(remaining>0){int n=Math.Min(remaining,sourceRate-filled);sum+=mono*n;filled+=n;remaining-=n;
                    if(filled==sourceRate){reference[count++]=(float)(sum/sourceRate);sum=0;filled=0;
                        if(count==reference.Length){target.WriteRender(reference,count,start);start+=count;count=0;}}}}
            if(count>0)target.WriteRender(reference,count,start);
        }
    }
}
