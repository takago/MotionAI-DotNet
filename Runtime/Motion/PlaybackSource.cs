using System;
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
        readonly Core.HumanoidPose scratch=new Core.HumanoidPose();
        public ClipPlaybackSource(Core.MotionClip clip)
        {
            this.clip=clip??throw new ArgumentNullException(nameof(clip));
            bool supported=clip.Hips!=null;float duration=clip.Hips?.Duration??0;
            foreach(var pair in clip.Rotations)if(HumanBones.Map.ContainsKey(pair.Key)){supported=true;duration=Math.Max(duration,pair.Value.Duration);}
            if(!supported)throw new FormatException("No supported motion channels");Duration=duration;
        }
        public float Duration {get;}
        public Pose Sample(float time){clip.SampleInto(time,scratch);return Pose.FromCore(scratch,clip.Hips!=null);}
    }
    internal sealed class StreamPlaybackSource:IPlaybackSource
    {
        readonly Core.StreamingMotion stream;
        readonly Core.HumanoidPose scratch=new Core.HumanoidPose();
        public StreamPlaybackSource(Core.StreamingMotion stream)=>this.stream=stream;
        public float Duration=>stream.Duration;
        public Pose Sample(float time){stream.SampleInto(time,scratch);return Pose.FromCore(scratch,true);}
    }
}
