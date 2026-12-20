using System;
using System.Collections.Generic;
using UnityEngine;
using Newtonsoft.Json.Linq;

namespace MotionAI
{
    public static class HumanBones
    {
        public static readonly string[] PoseBones = System.Linq.Enumerable.ToArray(MotionAI.DotNet.VrmaWriter.Body);
        public static readonly string[] SharedPoseBones = System.Linq.Enumerable.ToArray(MotionAI.DotNet.PoseWire.Body);
        public static readonly Dictionary<string, HumanBodyBones> Map = Build();
        public static readonly Dictionary<string,string> Parent = BuildParents();
        static Dictionary<string, HumanBodyBones> Build()
        {
            var d = new Dictionary<string, HumanBodyBones>(StringComparer.Ordinal);
            foreach (HumanBodyBones b in Enum.GetValues(typeof(HumanBodyBones))) {
                if(b == HumanBodyBones.LastBone) continue;
                string n=b.ToString();
                if(n.EndsWith("ThumbProximal")) n=n.Replace("ThumbProximal","ThumbMetacarpal");
                else if(n.EndsWith("ThumbIntermediate")) n=n.Replace("ThumbIntermediate","ThumbProximal");
                d[char.ToLowerInvariant(n[0])+n.Substring(1)]=b;
            }
            return d;
        }
        static Dictionary<string,string> BuildParents()
        {
            var d=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var pair in MotionAI.DotNet.HumanoidBones.Parents)d.Add(pair.Key,pair.Value);
            return d;
        }
        public static bool IsOptionalWireBone(string n)=>MotionAI.DotNet.PoseWire.IsOptionalBone(n);
        public static Quaternion Mirror(Quaternion q) => new Quaternion(q.x,-q.y,-q.z,q.w);
        public static Vector3 Mirror(Vector3 p) => new Vector3(-p.x,p.y,p.z);
        public static Quaternion Unit(Quaternion q){float n=Mathf.Sqrt(Quaternion.Dot(q,q));if(!(n>1e-8f)||float.IsInfinity(n))throw new FormatException("Invalid quaternion");return new Quaternion(q.x/n,q.y/n,q.z/n,q.w/n);}
        public static Quaternion EulerXYZ(Vector3 e) => Quaternion.AngleAxis(e.x,Vector3.right)*Quaternion.AngleAxis(e.y,Vector3.up)*Quaternion.AngleAxis(e.z,Vector3.forward);
        public static bool IsLeg(string n)=>n.Contains("Leg")||n.EndsWith("Foot")||n.EndsWith("Toes");
    }
    public sealed class Pose
    {
        public readonly Dictionary<string,Quaternion> Rotations = new Dictionary<string,Quaternion>();
        // Unity coordinates; meters relative to source T-pose hips, normalized to 0.9 m hip height.
        public Vector3 HipsOffset;
        public bool HasHips;
        public Quaternion Rotation(string n)=>Rotations.TryGetValue(n,out var q)?q:Quaternion.identity;
        internal MotionAI.DotNet.HumanoidPose ToCore()
        {
            var hip=HumanBones.Mirror(HipsOffset);var p=new MotionAI.DotNet.HumanoidPose{HipsOffset=new System.Numerics.Vector3(hip.x,hip.y,hip.z)};
            foreach(var pair in Rotations){var q=HumanBones.Mirror(HumanBones.Unit(pair.Value));p.Rotations[pair.Key]=new System.Numerics.Quaternion(q.x,q.y,q.z,q.w);}return p;
        }
        internal static Pose FromCore(MotionAI.DotNet.HumanoidPose p,bool hasHips)
        {
            var h=p.HipsOffset;var result=new Pose{HasHips=hasHips,HipsOffset=HumanBones.Mirror(new Vector3(h.X,h.Y,h.Z))};
            foreach(var pair in p.Rotations){if(!HumanBones.Map.ContainsKey(pair.Key))continue;var q=pair.Value;result.Rotations[pair.Key]=HumanBones.Mirror(new Quaternion(q.X,q.Y,q.Z,q.W));}return result;
        }
        internal object ConditionPayload(bool includeHorizontal=false)=>MotionAI.DotNet.PoseWire.Initial(ToCore(),includeHorizontal);
        public JObject ToCondition(bool includeHorizontal=false)=>JObject.Parse(System.Text.Json.JsonSerializer.Serialize(ConditionPayload(includeHorizontal)));
    }
    public sealed class Track<T>
    {
        public readonly List<float> Times=new List<float>();
        public readonly List<T> Values=new List<T>();
        public bool Step;
        public void Add(float t,T v){if(float.IsNaN(t)||float.IsInfinity(t)||t<0)throw new FormatException("Invalid key time");if(Times.Count>0&&t<=Times[Times.Count-1])throw new FormatException("Non-increasing key times");Times.Add(t);Values.Add(v);}
        public T Sample(float t,Func<T,T,float,T> lerp)
            =>MotionAI.DotNet.TrackSampling.Sample(Times,Values,Step,t,lerp);
    }
    public sealed class MotionData
    {
        public readonly Dictionary<string,Track<Quaternion>> Rotations=new Dictionary<string,Track<Quaternion>>();
        public readonly Track<Vector3> Hips=new Track<Vector3>();
        public float Duration {get;set;}
        public Pose Sample(float t)
        {
            var p=new Pose();foreach(var kv in Rotations)if(kv.Value.Times.Count>0)p.Rotations[kv.Key]=kv.Value.Sample(t,Quaternion.Slerp);
            if(Hips.Times.Count>0){p.HasHips=true;p.HipsOffset=Hips.Sample(t,Vector3.Lerp);}return p;
        }
        readonly MotionAI.DotNet.MotionChunks stream=new MotionAI.DotNet.MotionChunks();
        public int StreamFrames=>stream.Frames;
        static System.Text.Json.JsonDocument Parse(JObject j)=>System.Text.Json.JsonDocument.Parse(j.ToString(Newtonsoft.Json.Formatting.None));
        public void BeginStream(JObject meta)
        {
            if(Hips.Times.Count!=0||Rotations.Count!=0)throw new FormatException("Duplicate stream metadata");
            using(var doc=Parse(meta))stream.Begin(doc.RootElement);
        }
        public void AppendChunk(JObject chunk)
        {
            MotionAI.DotNet.MotionChunk data;
            using(var doc=Parse(chunk))data=stream.Append(doc.RootElement);
            for(int i=0;i<data.Times.Length;i++){var p=data.Hips[i];Hips.Add(data.Times[i],HumanBones.Mirror(new Vector3(p.X,p.Y,p.Z)));}
            foreach(var kv in data.Rotations){if(!HumanBones.Map.ContainsKey(kv.Key))continue;if(!Rotations.TryGetValue(kv.Key,out var tr))Rotations[kv.Key]=tr=new Track<Quaternion>();for(int i=0;i<data.Times.Length;i++){var q=kv.Value[i];tr.Add(data.Times[i],HumanBones.Mirror(new Quaternion(q.X,q.Y,q.Z,q.W)));}}
            Duration=data.Times[data.Times.Length-1];
        }
        public void CompleteStream()=>stream.Complete();
    }
}
