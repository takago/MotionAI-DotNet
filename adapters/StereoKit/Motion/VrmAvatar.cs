using System.Numerics;
using MotionAI.DotNet;
using StereoKit;

namespace MotionAI.StereoKit;

/// <summary>All StereoKit calls must run on the initialized application's frame thread.</summary>
public sealed class VrmAvatar
{
    sealed record Binding(string Name, ModelNode Node, Matrix4x4 Rest, Vector3 Scale, Quaternion Local, Quaternion InverseLocal, Quaternion CanonicalWorld, Quaternion InverseCanonicalWorld, Vector3 Position);
    readonly List<Binding> bindings=new();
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
            bindings.Add(new(name,node,rest,scale,local,Quaternion.Inverse(local),basis,Quaternion.Inverse(basis),pos));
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
    public void Reset(){foreach(var b in bindings)b.Node.LocalTransform=new Matrix(b.Rest);}
    public void Apply(HumanoidPose pose)
    {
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
            if(!Matrix4x4.Decompose(b.Node.LocalTransform.m,out _,out var local,out var pos))throw new FormatException("Invalid current bone transform");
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
            points[b.Name]=Vector3.Transform(b.Node.ModelTransform.m.Translation,loadedToCanonical)*scale+travel;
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
    public void Draw(Vec3 origin,Vector3 travel,float scale=1)=>Model.Draw(DrawTransform(origin,travel,scale));
}
