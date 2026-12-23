using System;
using System.Collections.Generic;
using UnityEngine;

namespace MotionAI
{
    public enum BodyRegion { FullBody, UpperBody, LowerBody, LeftArm, RightArm, Head }
    public enum MotionBlend { Override, Additive }
    public enum MovementMode { InPlace, RootMotion, ExternalControl }
    [Serializable] public sealed class BoneBinding
    {public string name;public Transform bone;public Quaternion restLocal,restGlobal;public Vector3 restPosition;}
    [DisallowMultipleComponent]
    public sealed class HumanoidRig:MonoBehaviour
    {
        public Animator animator;
        [SerializeField] List<BoneBinding> bindings=new List<BoneBinding>();
        [SerializeField] float hipsHeight;
        Dictionary<string,BoneBinding> map;
        readonly Dictionary<Transform,Quaternion> visualBaseline=new Dictionary<Transform,Quaternion>();
        readonly Dictionary<Transform,Vector3> visualBasePoints=new Dictionary<Transform,Vector3>();
        Dictionary<string,Quaternion> baseline=new Dictionary<string,Quaternion>();Vector3 baseHip;bool hasBaseline;
        public bool Calibrated=>bindings.Count>0&&hipsHeight>0.001f;
        public IReadOnlyList<BoneBinding> Bindings=>bindings;
        public float HipsHeight=>hipsHeight;
        public int CalibrationRevision {get;private set;}
        public Transform Root=>animator!=null?animator.transform:transform;
        void Ensure(){if(!Calibrated)throw new InvalidOperationException("Calibrate in a T-pose first");if(map==null){map=new Dictionary<string,BoneBinding>();foreach(var b in bindings)if(b.bone!=null)map[b.name]=b;}}
        [ContextMenu("Capture current T-pose")]
        public void CaptureTPose(){RestoreVisualLayer();if(animator==null)animator=GetComponent<Animator>();if(animator==null||animator.avatar==null||!animator.avatar.isHuman||!animator.avatar.isValid)throw new InvalidOperationException("A valid Humanoid Animator is required");bindings.Clear();foreach(var kv in HumanBones.Map){var t=animator.GetBoneTransform(kv.Value);if(t!=null)bindings.Add(new BoneBinding{name=kv.Key,bone=t,restLocal=t.localRotation,restGlobal=Quaternion.Inverse(Root.rotation)*t.rotation,restPosition=t.localPosition});}var hips=animator.GetBoneTransform(HumanBodyBones.Hips);hipsHeight=Root.InverseTransformPoint(hips.position).y;if(hipsHeight<=0.001f)throw new InvalidOperationException("Root must be at feet in T-pose");map=null;hasBaseline=false;CalibrationRevision++;}
        public static bool Includes(string n,BodyRegion region){switch(region){case BodyRegion.FullBody:return true;case BodyRegion.UpperBody:return n!="hips"&&!HumanBones.IsLeg(n);case BodyRegion.LowerBody:return n=="hips"||HumanBones.IsLeg(n);case BodyRegion.LeftArm:return n.StartsWith("left")&&!HumanBones.IsLeg(n)&&!n.EndsWith("Eye");case BodyRegion.RightArm:return n.StartsWith("right")&&!HumanBones.IsLeg(n)&&!n.EndsWith("Eye");case BodyRegion.Head:return n=="head"||n=="neck"||n=="jaw"||n.EndsWith("Eye");default:return false;}}
        public void CaptureBaseline(){RestoreVisualLayer();Ensure();baseline.Clear();foreach(var b in map.Values)baseline[b.name]=b.bone.localRotation;if(map.TryGetValue("hips",out var hip))baseHip=hip.bone.localPosition;hasBaseline=true;}
        public void RestoreBaseline(){RestoreVisualLayer();if(!hasBaseline||map==null)return;foreach(var b in map.Values)if(b.bone!=null&&baseline.TryGetValue(b.name,out var q))b.bone.localRotation=q;if(map.TryGetValue("hips",out var hip)&&hip.bone!=null)hip.bone.localPosition=baseHip;hasBaseline=false;}
        static readonly Func<Quaternion,Quaternion,Quaternion> Multiply=(a,b)=>a*b;
        Quaternion Fold(Pose p,string name,out bool hasRotation)=>MotionAI.DotNet.HumanoidBones.Fold(p.Rotations,name,map,HumanBones.Parent,Quaternion.identity,Multiply,out hasRotation);
        static Quaternion Retarget(BoneBinding b,Quaternion delta)=>b.restLocal*Quaternion.Inverse(b.restGlobal)*delta*b.restGlobal;
        public Quaternion LocalRotation(BoneBinding b,Pose p){Ensure();return Retarget(b,Fold(p,b.name,out _));}
        Vector3 LocalHip(BoneBinding b,Vector3 offset){var delta=offset*(hipsHeight/.9f);var world=Root.TransformVector(delta);return b.restPosition+(b.bone.parent!=null?b.bone.parent.InverseTransformVector(world):world);}
        public Vector3 LocalHip(Pose p){Ensure();return LocalHip(map["hips"],p.HipsOffset);}
        public void Apply(Pose p,float weight,BodyRegion region,MotionBlend blend,MovementMode movement)
        {Ensure();weight=Mathf.Clamp01(weight);foreach(var b in map.Values){if(!Includes(b.name,region))continue;var delta=Fold(p,b.name,out bool has);if(!has)continue;var q=Retarget(b,delta);var from=b.bone.localRotation;if(blend==MotionBlend.Additive)q=from*Quaternion.Inverse(b.restLocal)*q;b.bone.localRotation=Quaternion.Slerp(from,q,weight);}
            if(p.HasHips&&Includes("hips",region)&&map.TryGetValue("hips",out var hip)){var dest=LocalHip(hip,new Vector3(0,p.HipsOffset.y,0));if(blend==MotionBlend.Additive)dest=hip.bone.localPosition+(dest-hip.restPosition);hip.bone.localPosition=Vector3.Lerp(hip.bone.localPosition,dest,weight);}}
        public void Move(Vector3 normalizedDelta){var delta=normalizedDelta*(hipsHeight/.9f);var world=Root.TransformVector(new Vector3(delta.x,0,delta.z));world.y=0;Root.position+=world;}
        // Positions in a fixed session scene basis, scaled using the captured rest hip height.
        public Newtonsoft.Json.Linq.JObject CaptureSharedFrame(long seq,double time,Vector3 origin,Quaternion basis)
            =>Newtonsoft.Json.Linq.JObject.Parse(System.Text.Json.JsonSerializer.Serialize(CaptureWireFrame(seq,time,origin,basis)));
        internal MotionAI.DotNet.PoseFrame CaptureWireFrame(long seq,double time,Vector3 origin,Quaternion basis)
        {
            Ensure();var pose=CaptureCanonicalPose();var inv=Quaternion.Inverse(basis);
            float scale=Root.TransformVector(Vector3.up).magnitude*hipsHeight;
            if(scale<=.001f)throw new InvalidOperationException("Invalid world hip height");
            var points=new Dictionary<string,System.Numerics.Vector3>(map.Count+2);
            System.Numerics.Vector3 CanonicalPoint(Vector3 world){var v=HumanBones.Mirror(inv*(world-origin)*(.9f/scale));return new System.Numerics.Vector3(v.x,v.y,v.z);}
            foreach(var b in map.Values)points[b.name]=CanonicalPoint(visualBasePoints.TryGetValue(b.bone,out var savedPoint)?savedPoint:b.bone.position);
            void FillToes(string toes,string footName){if(!points.ContainsKey(toes)&&map.TryGetValue(footName,out var foot))points[toes]=CanonicalPoint(foot.bone.position+foot.bone.rotation*Quaternion.Inverse(foot.restGlobal)*new Vector3(0,-.055f,.12f)*(scale/.9f));}
            FillToes("leftToes","leftFoot");FillToes("rightToes","rightFoot");
            MotionAI.DotNet.PoseWire.CompletePoints(points);
            return MotionAI.DotNet.PoseWire.Frame(pose,points,seq,time,true);
        }
        Quaternion RestRelativeRotation(BoneBinding b)=>HumanBones.Unit(b.restGlobal*Quaternion.Inverse(b.restLocal)*(visualBaseline.TryGetValue(b.bone,out var q)?q:b.bone.localRotation)*Quaternion.Inverse(b.restGlobal));
        internal void RestoreVisualLayer(){foreach(var p in visualBaseline)if(p.Key!=null)p.Key.localRotation=p.Value;visualBaseline.Clear();visualBasePoints.Clear();}
        internal void ApplyVisualRotation(string name,Quaternion worldDelta){Ensure();if(!map.TryGetValue(name,out var b)||b.bone==null)return;var t=b.bone;if(visualBaseline.Count==0)foreach(var joint in map.Values)if(joint.bone!=null)visualBasePoints[joint.bone]=joint.bone.position;if(!visualBaseline.ContainsKey(t))visualBaseline[t]=t.localRotation;t.rotation=worldDelta*t.rotation;}
        Vector3 CaptureHipOffset(BoneBinding hip){var delta=hip.bone.localPosition-hip.restPosition;var w=hip.bone.parent!=null?hip.bone.parent.TransformVector(delta):delta;return Root.InverseTransformVector(w)*(.9f/hipsHeight);}
        public Pose CapturePose(){Ensure();var p=new Pose();foreach(var b in map.Values)p.Rotations[b.name]=RestRelativeRotation(b);if(map.TryGetValue("hips",out var hip)){p.HipsOffset=CaptureHipOffset(hip);p.HasHips=true;}return p;}
        internal MotionAI.DotNet.HumanoidPose CaptureCanonicalPose()
        {
            Ensure();var p=new MotionAI.DotNet.HumanoidPose();
            foreach(var b in map.Values){var q=HumanBones.Mirror(RestRelativeRotation(b));p.Rotations[b.name]=new System.Numerics.Quaternion(q.x,q.y,q.z,q.w);}
            if(map.TryGetValue("hips",out var hip)){var h=HumanBones.Mirror(CaptureHipOffset(hip));p.HipsOffset=new System.Numerics.Vector3(h.x,h.y,h.z);}
            return p;
        }
    }
    public static class PoseBlend
    {
        public static Pose Mix(Pose a,Pose b,float alpha)
        {
            alpha=Mathf.Clamp01(alpha);var result=new Pose{HasHips=a.HasHips||b.HasHips,HipsOffset=Vector3.Lerp(a.HipsOffset,b.HipsOffset,alpha)};
            MotionAI.DotNet.PoseInterpolation.MixRotations(a.Rotations,b.Rotations,result.Rotations,Quaternion.identity,alpha,(x,y,t)=>Quaternion.Slerp(HumanBones.Unit(x),HumanBones.Unit(y),t));
            return result;
        }
    }
}
