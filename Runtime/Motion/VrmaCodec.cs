using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace MotionAI
{
    // GLB 2.0, VRMC_vrm_animation 1.0, float accessors, LINEAR/STEP body tracks.
    public static class VrmaCodec
    {
        public const int MaxBytes=32*1024*1024;
        public static Vector3 Vec(JToken a)=>new Vector3(F(a[0]),F(a[1]),F(a[2]));
        static float F(JToken t){float v=t.Value<float>();if(float.IsNaN(v)||float.IsInfinity(v))throw new FormatException("Nonfinite number");return v;}
        public static MotionData Read(byte[] bytes)=>FromClip(ReadCore(bytes));
        public static void Validate(byte[] bytes){_ = new ClipPlaybackSource(ReadCore(bytes));}
        internal static MotionAI.DotNet.MotionClip ReadCore(byte[] bytes)
        {
            if(bytes==null||bytes.Length<20||bytes.Length>MaxBytes)throw new FormatException("Invalid VRMA size");
            return MotionAI.DotNet.MotionClip.Read(bytes);
        }
        internal static MotionData FromClip(MotionAI.DotNet.MotionClip clip)
        {
            var motion=new MotionData();
            foreach(var pair in clip.Rotations)
            {
                if(!HumanBones.Map.ContainsKey(pair.Key))continue;
                var source=pair.Value;
                var target=new Track<Quaternion>{Step=source.IsStep};
                for(int i=0;i<source.KeyCount;i++){
                    var q=source.GetValue(i);
                    target.Add(source.GetTime(i),HumanBones.Unit(HumanBones.Mirror(new Quaternion(q.X,q.Y,q.Z,q.W))));
                }
                motion.Rotations.Add(pair.Key,target);
                motion.Duration=Mathf.Max(motion.Duration,source.Duration);
            }
            if(clip.Hips!=null)
            {
                var source=clip.Hips;
                motion.Hips.Step=source.IsStep;
                for(int i=0;i<source.KeyCount;i++){
                    var p=source.GetValue(i);
                    motion.Hips.Add(source.GetTime(i),HumanBones.Mirror(new Vector3(p.X,p.Y,p.Z)));
                }
                motion.Duration=Mathf.Max(motion.Duration,source.Duration);
            }
            if(motion.Rotations.Count==0&&motion.Hips.Times.Count==0)throw new FormatException("No supported motion channels");
            return motion;
        }
        // Explicit authoring boundary: convert editable Unity keys once, then use the shared writer.
        public static byte[] Write(MotionData motion)
        {
            var rotations=new Dictionary<string,MotionAI.DotNet.Track<System.Numerics.Quaternion>>();
            foreach(var pair in motion.Rotations)
            {
                var tr=pair.Value;if(tr.Times.Count!=tr.Values.Count)throw new FormatException("Invalid rotation track");
                if(tr.Times.Count==0)continue;
                rotations[pair.Key]=new MotionAI.DotNet.Track<System.Numerics.Quaternion>(tr.Times.ToArray(),tr.Values.Select(q=>{q=HumanBones.Mirror(HumanBones.Unit(q));return new System.Numerics.Quaternion(q.x,q.y,q.z,q.w);}).ToArray(),tr.Step);
            }
            var h=motion.Hips;if(h.Times.Count!=h.Values.Count)throw new FormatException("Invalid hip track");
            MotionAI.DotNet.Track<System.Numerics.Vector3> hips=null;
            if(h.Times.Count>0)hips=new MotionAI.DotNet.Track<System.Numerics.Vector3>(h.Times.ToArray(),h.Values.Select(v=>{v=HumanBones.Mirror(v);return new System.Numerics.Vector3(v.x,v.y,v.z);}).ToArray(),h.Step);
            return MotionAI.DotNet.VrmaWriter.Write(rotations,hips);
        }
    }
}
