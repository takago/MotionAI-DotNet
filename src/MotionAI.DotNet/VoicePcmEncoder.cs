using System;
using System.IO;
using System.Text;

namespace MotionAI.DotNet;

// Streaming weighted box resampling; independent of capture device.
    public sealed class VoicePcmEncoder
    {
        public const int Rate=16000, FrameSamples=512, FrameBytes=1024;
        readonly int sourceRate,channels; int filled,offset; double sum; byte[] frame=new byte[FrameBytes];
        public VoicePcmEncoder(int sourceRate,int channels){if(sourceRate<8000||sourceRate>192000||channels<1||channels>32)throw new ArgumentException("Unsupported microphone format");this.sourceRate=sourceRate;this.channels=channels;}
        public void Feed(float[] data,Action<byte[]> emit)
        {
            if(data==null||data.Length%channels!=0)throw new ArgumentException("Incomplete interleaved samples");
            for(int i=0;i<data.Length;i+=channels){double mono=0;for(int ch=0;ch<channels;ch++){float v=data[i+ch];if(!float.IsNaN(v)&&!float.IsInfinity(v))mono+=Math.Max(-1,Math.Min(1,v));}mono/=channels;
                int remaining=Rate;while(remaining>0){int n=Math.Min(remaining,sourceRate-filled);sum+=mono*n;filled+=n;remaining-=n;if(filled==sourceRate){double v=Math.Max(-1,Math.Min(1,sum/sourceRate));short pcm=(short)Math.Round(v*(v<0?32768:32767));frame[offset++]=(byte)(pcm&255);frame[offset++]=(byte)((pcm>>8)&255);filled=0;sum=0;if(offset==FrameBytes){var complete=frame;frame=new byte[FrameBytes];offset=0;emit(complete);}}}
            }
        }
        public static byte[] Wav(byte[] pcm)
        {
            if(pcm==null||pcm.Length%2!=0||pcm.Length>Rate*2*30)throw new ArgumentException("Invalid PCM length");
            using(var stream=new MemoryStream())using(var w=new BinaryWriter(stream)){w.Write(Encoding.ASCII.GetBytes("RIFF"));w.Write(36+pcm.Length);w.Write(Encoding.ASCII.GetBytes("WAVEfmt "));w.Write(16);w.Write((short)1);w.Write((short)1);w.Write(Rate);w.Write(Rate*2);w.Write((short)2);w.Write((short)16);w.Write(Encoding.ASCII.GetBytes("data"));w.Write(pcm.Length);w.Write(pcm);return stream.ToArray();}
        }
    }
