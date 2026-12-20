using System;
using System.Text.Json;
using Core=MotionAI.DotNet;

namespace MotionAI
{
    internal interface IPlaybackSource
    {
        float Duration {get;}
        Pose Sample(float time);
    }
    internal sealed class ClipPlaybackSource:IPlaybackSource
    {
        readonly Core.MotionClip clip;
        public ClipPlaybackSource(Core.MotionClip clip)
        {
            this.clip=clip??throw new ArgumentNullException(nameof(clip));
            bool supported=clip.Hips!=null;float duration=clip.Hips?.Duration??0;
            foreach(var pair in clip.Rotations)if(HumanBones.Map.ContainsKey(pair.Key)){supported=true;duration=Math.Max(duration,pair.Value.Duration);}
            if(!supported)throw new FormatException("No supported motion channels");Duration=duration;
        }
        public float Duration {get;}
        public Pose Sample(float time)=>Pose.FromCore(clip.Sample(time),clip.Hips!=null);
    }
    internal sealed class StreamPlaybackSource:IPlaybackSource
    {
        readonly Core.StreamingMotion stream=new Core.StreamingMotion();
        public float Duration=>stream.Duration;
        public int StreamFrames=>stream.Frames;
        public void BeginStream(JsonElement meta)=>stream.Begin(meta);
        public void AppendChunk(JsonElement chunk)=>stream.Append(chunk);
        public void CompleteStream()=>stream.Complete();
        public Pose Sample(float time)=>Pose.FromCore(stream.Sample(time),true);
    }
}
