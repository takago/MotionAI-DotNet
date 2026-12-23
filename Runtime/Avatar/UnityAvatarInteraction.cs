using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using MotionAI.DotNet.Avatar;
using N = System.Numerics;

namespace MotionAI
{
    // After the existing MotionPlayer (10000) and SharedPoseSession (11000).
    [DefaultExecutionOrder(12000), DisallowMultipleComponent, RequireComponent(typeof(MotionPlayer))]
    public sealed class UnityAvatarInteraction : MonoBehaviour
    {
        public Camera userCamera;
        public Transform trackingOrigin, leftIndexTip, rightIndexTip;
        public bool interactionEnabled=true, debugDisplay;
        [Tooltip("Enable if this rig's forward direction is -Z rather than +Z.")]
        public bool reverseForward;
        public Func<Vector2,bool> BlockMouse;
        public Func<bool> BlockTouchSpeech;
        public Func<bool> SuspendInteraction;
        public AvatarInteraction Interaction {get;}=new AvatarInteraction();
        readonly Dictionary<string,N.Vector3> points=new Dictionary<string,N.Vector3>();
        readonly List<Bone> fingerBones=new List<Bone>(5);
        MotionPlayer player; HumanoidRig rig; Material debugMaterial;
        static N.Vector3 ToN(Vector3 v)=>new N.Vector3(v.x,v.y,v.z);
        static Vector3 ToU(N.Vector3 v)=>new Vector3(v.X,v.Y,v.Z);
        void Awake(){player=GetComponent<MotionPlayer>();rig=GetComponent<HumanoidRig>();}
        // Optional integration for XR Hands providers that do not expose legacy XR handData.
        public bool SubmitTouchRay(Ray ray)=>Interaction.TouchRay(ToN(ray.origin),ToN(ray.direction));
        public bool SubmitTouchPoint(string source,Vector3? worldPoint)=>Interaction.TouchPoint(source,worldPoint.HasValue?ToN(worldPoint.Value):(N.Vector3?)null);
        N.Vector3? Finger(XRNode node,Transform tip)
        {
            if(tip!=null&&tip.gameObject.activeInHierarchy)return ToN(tip.position);
            var d=InputDevices.GetDeviceAtXRNode(node);fingerBones.Clear();
            if(d.isValid&&(!d.TryGetFeatureValue(CommonUsages.isTracked,out bool tracked)||tracked)&&d.TryGetFeatureValue(CommonUsages.handData,out Hand hand)&&hand.TryGetFingerBones(HandFinger.Index,fingerBones)&&fingerBones.Count>0&&fingerBones[fingerBones.Count-1].TryGetPosition(out var p))
                return ToN(trackingOrigin!=null?trackingOrigin.TransformPoint(p):p);
            return null;
        }
        void Mouse(Camera camera,float dt,bool blocked)
        {
            N.Vector3? origin=null;N.Vector3 direction=default;bool click=false;
            if(camera!=null){
#if ENABLE_LEGACY_INPUT_MANAGER
                Vector2 p=Input.mousePosition;click=Input.GetMouseButtonDown(0);
                if(camera.pixelRect.Contains(p)&&BlockMouse?.Invoke(p)!=true){var ray=camera.ScreenPointToRay(p);origin=ToN(ray.origin);direction=ToN(ray.direction);}
#elif ENABLE_INPUT_SYSTEM
                var type=Type.GetType("UnityEngine.InputSystem.Mouse, Unity.InputSystem");var mouse=type?.GetProperty("current")?.GetValue(null);
                if(mouse!=null){var button=type.GetProperty("leftButton")?.GetValue(mouse);click=button?.GetType().GetProperty("wasPressedThisFrame")?.GetValue(button) is bool pressed&&pressed;
                    var pos=type.GetProperty("position")?.GetValue(mouse);var read=pos?.GetType().GetMethod("ReadValue",Type.EmptyTypes);
                    if(read!=null&&read.Invoke(pos,null) is Vector2 p&&camera.pixelRect.Contains(p)&&BlockMouse?.Invoke(p)!=true){var ray=camera.ScreenPointToRay(p);origin=ToN(ray.origin);direction=ToN(ray.direction);}}
#endif
            }
            Interaction.ObserveRay("mouse",origin,direction,dt,click,blocked);
        }
        void Geometry()
        {
            points.Clear();Vector3 forward=rig.Root.forward*(reverseForward?-1:1),gaze=forward;
            foreach(var b in rig.Bindings){if(b.bone==null)continue;points[b.name]=ToN(b.bone.position);if(b.name=="head")gaze=b.bone.rotation*Quaternion.Inverse(b.restGlobal)*(Vector3.forward*(reverseForward?-1:1));if(b.name=="hips")forward=b.bone.rotation*Quaternion.Inverse(b.restGlobal)*(Vector3.forward*(reverseForward?-1:1));}
            Interaction.UpdateGeometry(points,rig.Root.TransformVector(Vector3.up).magnitude*rig.HipsHeight,ToN(forward),ToN(gaze));
        }
        void LateUpdate()
        {
            if(rig==null||!rig.Calibrated||player==null||!player.isActiveAndEnabled)return;
            rig.RestoreVisualLayer();Interaction.Enabled=interactionEnabled&&SuspendInteraction?.Invoke()!=true;Interaction.Debug=debugDisplay;Geometry();
            var cam=userCamera!=null?userCamera:Camera.main;
            Interaction.Speech.Tick(Time.deltaTime);
            if(Interaction.Enabled){bool blocked=player.IsBusy||BlockTouchSpeech?.Invoke()==true;Mouse(cam,Time.deltaTime,blocked);Interaction.ObservePoint("left",Finger(XRNode.LeftHand,leftIndexTip),Time.deltaTime,blocked);Interaction.ObservePoint("right",Finger(XRNode.RightHand,rightIndexTip),Time.deltaTime,blocked);}
            Interaction.Step(Time.deltaTime,cam!=null?ToN(cam.transform.position):(N.Vector3?)null,player.IsBusy,points);
            foreach(var o in Interaction.Offsets){var q=o.WorldDelta;rig.ApplyVisualRotation(o.Bone,new Quaternion(q.X,q.Y,q.Z,q.W));}
            // Debug volumes follow the final visual bones, not the rest pose.
            if(debugDisplay)Geometry();
        }
        void OnRenderObject()
        {
            if(!debugDisplay||!isActiveAndEnabled)return;
            if(debugMaterial==null){var shader=Shader.Find("Hidden/Internal-Colored");if(shader==null)return;debugMaterial=new Material(shader){hideFlags=HideFlags.HideAndDontSave};debugMaterial.SetInt("_SrcBlend",(int)UnityEngine.Rendering.BlendMode.SrcAlpha);debugMaterial.SetInt("_DstBlend",(int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);debugMaterial.SetInt("_Cull",(int)UnityEngine.Rendering.CullMode.Off);debugMaterial.SetInt("_ZWrite",0);}
            if(!debugMaterial.SetPass(0))return;GL.PushMatrix();GL.Begin(GL.LINES);GL.Color(new Color(.15f,1,.55f,.85f));foreach(var line in Interaction.DebugLines()){GL.Vertex(ToU(line.A));GL.Vertex(ToU(line.B));}GL.End();GL.PopMatrix();
        }
        void OnDisable(){if(rig!=null)rig.RestoreVisualLayer();Interaction.Enabled=false;Interaction.Step(0,null,false,points);}
        void OnDestroy(){if(debugMaterial!=null)Destroy(debugMaterial);}
    }
}
