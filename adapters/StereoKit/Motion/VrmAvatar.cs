using System.Numerics;
using MotionAI.DotNet;
using MotionAI.DotNet.Avatar;
using StereoKit;

namespace MotionAI.StereoKit;

/// <summary>All StereoKit calls must run on the initialized application's frame thread.</summary>
public sealed class VrmAvatar
{
    sealed record Binding(string Name, ModelNode Node, Matrix4x4 Rest, Vector3 Scale, Quaternion Local, Quaternion InverseLocal, Quaternion CanonicalWorld, Quaternion InverseCanonicalWorld, Vector3 Position, Quaternion ModelRestRotation);
    readonly List<Binding> bindings=new();
    readonly Dictionary<string,Matrix4x4> visualBaseline=new();
    readonly Dictionary<string,Vector3> visualBasePoints=new();
    readonly Dictionary<string,Vector3> interactionPoints=new();
    readonly Matrix4x4 canonicalToHipParent;
    readonly Matrix4x4 hipParentToCanonical;
    public Model Model { get; }
    public Skeleton Rig { get; }
    public VrmFeatures Features {get;}
    public int BoneCount=>bindings.Count;
    public float YawDegrees { get; set; }
    public VrmAvatar(string path)
    {
        path=Path.GetFullPath(path);
        using var glb=Glb.Read(path);
        Rig=Skeleton.Read(glb.Json);Features=VrmFeatures.Read(glb.Json);
        Model=Model.FromFile(path)??throw new InvalidOperationException("StereoKit could not load VRM");
        YawDegrees=Rig.IsVrm0?0:180;
        var byName=new Dictionary<string,List<ModelNode>>(StringComparer.Ordinal);
        foreach(var node in Model.Nodes){if(!byName.TryGetValue(node.Name,out var list))byName[node.Name]=list=new();list.Add(node);}
        foreach(var (name,index) in Rig.Bones.OrderBy(b=>Rig.Nodes[b.Value].Depth))
        {
            var source=Rig.Nodes[index];
            if(!byName.TryGetValue(source.Name,out var list) || list.Count!=1) throw new NotSupportedException("Missing or ambiguous StereoKit bone node: "+source.Name);
            var node=list[0]; var rest=node.LocalTransform.m;
            if(!Matrix4x4.Decompose(rest,out var scale,out var local,out var pos))throw new FormatException("Cannot decompose bone: "+name);
            var basis=Rig.CanonicalBasis*source.WorldRotation;
            local=Quaternion.Normalize(local);basis=Quaternion.Normalize(basis);
            bindings.Add(new(name,node,rest,scale,local,Quaternion.Inverse(local),basis,Quaternion.Inverse(basis),pos,RotationOrIdentity(node.ModelTransform.m)));
        }
        var hip=bindings.Single(b=>b.Name=="hips");
        // glTF loader applies Y180 to root nodes. Convert the canonical VRM frame to the loaded model frame,
        // then through the inverse REST parent matrix into hip-local translation coordinates.
        var canonicalToModel=Matrix4x4.CreateFromQuaternion(Quaternion.CreateFromAxisAngle(Vector3.UnitY,MathF.PI)*Quaternion.Inverse(Rig.CanonicalBasis));
        var parent=hip.Node.Parent;
        var parentRest=parent==null?Matrix4x4.Identity:parent.ModelTransform.m;
        if(!Matrix4x4.Invert(parentRest,out var inv))throw new FormatException("Invalid hip parent transform");
        canonicalToHipParent=canonicalToModel*inv;
        if(!Matrix4x4.Invert(canonicalToHipParent,out hipParentToCanonical))throw new FormatException("Invalid hip basis");
    }
    static Quaternion RotationOrIdentity(Matrix4x4 m)=>Matrix4x4.Decompose(m,out _,out var q,out _)?Quaternion.Normalize(q):Quaternion.Identity;
    public void Reset(){visualBaseline.Clear();visualBasePoints.Clear();foreach(var b in bindings)b.Node.LocalTransform=new Matrix(b.Rest);}
    public void Apply(HumanoidPose pose)
    {
        visualBaseline.Clear();visualBasePoints.Clear();
        foreach(var b in bindings)
        {
            var delta=HumanoidBones.Fold(pose,b.Name,Rig.Bones);
            var q=Quaternion.Normalize(b.Local*b.InverseCanonicalWorld*delta*b.CanonicalWorld);
            var pos=b.Position;
            if(b.Name=="hips")pos+=Vector3.TransformNormal(new Vector3(0,pose.HipsOffset.Y,0)*(Rig.HipHeight/.9f),canonicalToHipParent);
            b.Node.LocalTransform=new Matrix(Matrix4x4.CreateScale(b.Scale)*Matrix4x4.CreateFromQuaternion(q)*Matrix4x4.CreateTranslation(pos));
        }
    }
    public HumanoidPose CapturePose()
    {
        var pose=new HumanoidPose();
        foreach(var b in bindings)
        {
            if(!Matrix4x4.Decompose(visualBaseline.TryGetValue(b.Name,out var baseMatrix)?baseMatrix:b.Node.LocalTransform.m,out _,out var local,out var pos))throw new FormatException("Invalid current bone transform");
            pose.Rotations[b.Name]=Quaternion.Normalize(b.CanonicalWorld*b.InverseLocal*local*b.InverseCanonicalWorld);
            if(b.Name=="hips")pose.HipsOffset=Vector3.TransformNormal(pos-b.Position,hipParentToCanonical)*(.9f/Rig.HipHeight);
        }
        return pose;
    }
    public PoseFrame CaptureFrame(long sequence,double time,Vector3 travel)
    {
        var pose=CapturePose();
        var points=new Dictionary<string,Vector3>();
        var loadedToCanonical=Rig.CanonicalBasis*Quaternion.CreateFromAxisAngle(Vector3.UnitY,-MathF.PI);
        float scale=.9f/Rig.HipHeight;
        foreach(var b in bindings)
            points[b.Name]=Vector3.Transform(visualBasePoints.TryGetValue(b.Name,out var p)?p:b.Node.ModelTransform.m.Translation,loadedToCanonical)*scale+travel;
        PoseWire.CompletePoints(points);
        return PoseWire.Frame(pose,points,sequence,time);
    }
    public bool HasHead=>bindings.Any(b=>b.Name=="head");
    public bool TryHeadWorld(Vec3 origin,Vector3 travel,out Vec3 point)
    {
        var head=bindings.FirstOrDefault(b=>b.Name=="head");if(head==null){point=default;return false;}
        var matrix=DrawTransform(origin,travel,1);
        var p=Vector3.Transform(head.Node.ModelTransform.m.Translation,matrix.m);point=new Vec3(p.X,p.Y,p.Z);return true;
    }
    Matrix DrawTransform(Vec3 origin,Vector3 travel,float scale)
    {
        // Travel is in canonical coordinates. Account for configurable visual yaw.
        float angle=(YawDegrees+(Rig.IsVrm0?0:180))*MathF.PI/180;
        var shift=Vector3.Transform(travel*(Rig.HipHeight/.9f)*scale,Quaternion.CreateFromAxisAngle(Vector3.UnitY,angle));
        return Matrix.TRS(new Vec3(origin.x+shift.X,origin.y+shift.Y,origin.z+shift.Z),Quat.FromAngles(0,YawDegrees,0),scale);
    }
    // Geometry and offsets use exactly the same transform as Draw (including VRM0/1 and travel).
    public IReadOnlyDictionary<string,Vector3> UpdateInteractionGeometry(AvatarInteraction interaction,Vec3 origin,Vector3 travel,float scale=1)
    {
        var draw=DrawTransform(origin,travel,scale).m;
        var modelForward=Vector3.Transform(Vector3.UnitZ,Quaternion.CreateFromAxisAngle(Vector3.UnitY,MathF.PI)*Quaternion.Inverse(Rig.CanonicalBasis));
        var forward=Vector3.TransformNormal(modelForward,draw);var gaze=forward;
        interactionPoints.Clear();
        foreach(var b in bindings){var model=b.Node.ModelTransform.m;interactionPoints[b.Name]=Vector3.Transform(model.Translation,draw);
            if(b.Name=="head"||b.Name=="hips"){
                var f=Vector3.TransformNormal(Vector3.Transform(modelForward,RotationOrIdentity(model)*Quaternion.Inverse(b.ModelRestRotation)),draw);
                if(b.Name=="head")gaze=f;else forward=f;
            }
        }
        interaction.UpdateGeometry(interactionPoints,Rig.HipHeight*scale,forward,gaze);return interactionPoints;
    }
    public void ApplyInteraction(AvatarInteraction interaction,Vec3 origin,Vector3 travel,float scale=1)
    {
        foreach(var b in bindings)if(visualBaseline.TryGetValue(b.Name,out var saved))b.Node.LocalTransform=new Matrix(saved);
        visualBaseline.Clear();visualBasePoints.Clear();
        if(interaction.Offsets.Count==0)return;
        foreach(var b in bindings)visualBasePoints[b.Name]=b.Node.ModelTransform.m.Translation;
        var drawRotation=Skeleton.Rotation(DrawTransform(origin,travel,scale).m);
        foreach(var o in interaction.Offsets){var b=bindings.FirstOrDefault(x=>x.Name==o.Bone);if(b==null)continue;
            var local=b.Node.LocalTransform.m;if(!Matrix4x4.Decompose(local,out var size,out var rotation,out var position))continue;
            if(!visualBaseline.ContainsKey(b.Name))visualBaseline[b.Name]=local;
            var parent=b.Node.Parent;var parentRotation=Quaternion.Identity;if(parent!=null&&!Matrix4x4.Decompose(parent.ModelTransform.m,out _,out parentRotation,out _))continue;
            var worldParent=drawRotation*parentRotation;
            var q=Quaternion.Normalize(Quaternion.Inverse(worldParent)*o.WorldDelta*worldParent*rotation);
            b.Node.LocalTransform=new Matrix(Matrix4x4.CreateScale(size)*Matrix4x4.CreateFromQuaternion(q)*Matrix4x4.CreateTranslation(position));
        }
    }
    public void Draw(Vec3 origin,Vector3 travel,float scale=1)=>Model.Draw(DrawTransform(origin,travel,scale));
}
