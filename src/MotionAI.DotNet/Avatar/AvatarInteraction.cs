using System.Numerics;

namespace MotionAI.DotNet.Avatar;

public readonly record struct AvatarCollider(string Part, Vector3 A, Vector3 B, float Radius)
{
    public Vector3 Closest(Vector3 p)
    {
        var d=B-A; float n=d.LengthSquared();
        return n<1e-10f?A:A+d*InteractionMath.Clamp(Vector3.Dot(p-A,d)/n,0,1);
    }
    public bool Contains(Vector3 p,float padding=0)=>Vector3.DistanceSquared(p,Closest(p))<=MathF.Pow(Radius+padding,2);
    // Exact ray/sphere + finite cylinder intersection, including an inside origin.
    public bool Raycast(Vector3 origin,Vector3 direction,out float distance)
    {
        distance=float.PositiveInfinity;
        if(direction.LengthSquared()<1e-10f)return false;
        direction=Vector3.Normalize(direction);
        if(Contains(origin)){distance=0;return true;}
        float best=float.PositiveInfinity;float radius=Radius;var axis=B-A;float length=axis.Length();
        void Sphere(Vector3 center){var oc=origin-center;float b=Vector3.Dot(oc,direction),c=oc.LengthSquared()-radius*radius,h=b*b-c;if(h>=0){float t=-b-MathF.Sqrt(h);if(t>=0)best=MathF.Min(best,t);}}
        Sphere(A);Sphere(B);
        if(length>1e-5f){var u=axis/length;var oc=origin-A;float vd=Vector3.Dot(direction,u),od=Vector3.Dot(oc,u);var v=direction-u*vd;var w=oc-u*od;float a=v.LengthSquared(),b=Vector3.Dot(v,w),c=w.LengthSquared()-radius*radius,h=b*b-a*c;if(a>1e-8f&&h>=0){float t=(-b-MathF.Sqrt(h))/a;float y=od+t*vd;if(t>=0&&y>=0&&y<=length)best=MathF.Min(best,t);}}
        distance=best;return !float.IsInfinity(best);
    }
}
public readonly record struct AvatarTouch(string Part,Vector3 Point,Vector3 Source);
public readonly record struct AvatarBoneOffset(string Bone,Quaternion WorldDelta);
public static class InteractionMath
{
    public static float Clamp(float x,float min,float max)=>MathF.Max(min,MathF.Min(max,x));
    public static Vector3 Unit(Vector3 v,Vector3 fallback)=>v.LengthSquared()>1e-10f?Vector3.Normalize(v):fallback;
    public static float Smooth(float from,float to,float dt,float rate)=>from+(to-from)*(1-MathF.Exp(-dt*rate));
    public static Vector3 Horizontal(Vector3 v,Vector3 fallback)=>Unit(new Vector3(v.X,0,v.Z),fallback);
}

/// <summary>Renderer-neutral, metre-space collision and bounded visual-only reaction controller. One instance per avatar/frame thread.</summary>
public sealed class AvatarInteraction
{
    public bool Enabled {get;set;}=true;
    public bool Debug {get;set;}
    public TouchSpeech Speech {get;}=new TouchSpeech();
    public const float HalfFovDegrees=65, ViewDistance=6;
    const float Rad=MathF.PI/180;
    static readonly string[] Sides={"left","right"};
    readonly List<AvatarCollider> colliders=new();
    readonly List<AvatarBoneOffset> offsets=new();
    readonly Dictionary<string,bool> touching=new();
    readonly Dictionary<string,float> mixed=new();
    static readonly IReadOnlyDictionary<string,float> Empty=new Dictionary<string,float>();
    float time, age=100, cooldown, idle=1, lookYaw,lookPitch,turnYaw,turnPitch, recoilYaw,recoilRoll,recoilPitch;
    float targetTurn, targetPitch, hitSide,hitPitch;
    string expression="surprised";
    Vector3 torsoForward=Vector3.UnitZ, headForward=Vector3.UnitZ, head, hips;
    bool hasHead, upright;
    public IReadOnlyList<AvatarCollider> Colliders=>colliders;
    public IReadOnlyList<AvatarBoneOffset> Offsets=>offsets;
    public Vector3 Head=>head;
    public Vector3 HeadForward=>headForward;
    public bool HasHead=>hasHead;
    public bool UserVisible {get;private set;}
    public string LastTouch {get;private set;}="";
    public string LastDirection {get;private set;}="";
    public float ExpressionWeight {get;private set;}
    public void UpdateGeometry(IReadOnlyDictionary<string,Vector3> bones,float hipHeight,Vector3 bodyForward,Vector3 gazeForward)
    {
        colliders.Clear();torsoForward=InteractionMath.Horizontal(bodyForward,Vector3.UnitZ);headForward=InteractionMath.Unit(gazeForward,torsoForward);
        hasHead=bones.TryGetValue("head",out head);bool hasHip=bones.TryGetValue("hips",out hips);
        float s=InteractionMath.Clamp(hipHeight/.9f,.05f,10);upright=hasHead&&hasHip&&(head.Y-hips.Y)>.25f*s;
        void Cap(string part,string a,string b,float r){if(bones.TryGetValue(a,out var p)&&bones.TryGetValue(b,out var q))colliders.Add(new(part,p,q,r*s));}
        void Ball(string part,string a,float r){if(bones.TryGetValue(a,out var p))colliders.Add(new(part,p,p,r*s));}
        if(hasHead){var up=bones.TryGetValue("neck",out var neck)?InteractionMath.Unit(head-neck,Vector3.UnitY):Vector3.UnitY;var p=head+up*(.065f*s);colliders.Add(new("head",p,p,.12f*s));}
        Cap("neck","neck","head",.065f);
        // Select actual joints, not assumed rest offsets; optional chest/neck may be absent.
        string upper=bones.ContainsKey("upperChest")?"upperChest":bones.ContainsKey("chest")?"chest":bones.ContainsKey("spine")?"spine":"hips";
        Cap("torso","hips",upper,.15f);if(upper!="hips")Cap("torso",upper,bones.ContainsKey("neck")?"neck":"head",.15f);
        Ball("hips","hips",.15f);
        foreach(var side in Sides){
            Cap(side+"UpperArm",side+"UpperArm",side+"LowerArm",.065f);Cap(side+"LowerArm",side+"LowerArm",side+"Hand",.05f);Ball(side+"Hand",side+"Hand",.065f);
            Cap(side+"UpperLeg",side+"UpperLeg",side+"LowerLeg",.09f);Cap(side+"LowerLeg",side+"LowerLeg",side+"Foot",.065f);Ball(side+"Foot",side+"Foot",.075f);
        }
    }
    public bool TryRay(Vector3 origin,Vector3 direction,out AvatarTouch hit,float maxDistance=10)
    {
        hit=default;float best=maxDistance;bool found=false;var d=InteractionMath.Unit(direction,Vector3.Zero);
        foreach(var c in colliders)if(c.Raycast(origin,d,out float t)&&t<best){best=t;hit=new(c.Part,origin+d*t,origin);found=true;}
        return found;
    }
    public bool TryPoint(Vector3 point,out AvatarTouch hit,float padding=.015f)
    {
        hit=default;float best=float.PositiveInfinity;bool found=false;
        foreach(var c in colliders){var near=c.Closest(point);float d=Vector3.Distance(point,near);if(d>c.Radius+padding)continue;float score=d/c.Radius;if(score<best){best=score;hit=new(c.Part,near,point);found=true;}}
        return found;
    }
    public bool TouchPoint(string source,Vector3? point)
    {
        if(!Enabled){touching.Remove(source);return false;}
        AvatarTouch hit=default;bool inside=point.HasValue&&TryPoint(point.Value,out hit);
        touching.TryGetValue(source,out bool before);touching[source]=inside;
        return inside&&!before&&Touch(hit);
    }
    public bool TouchRay(Vector3 origin,Vector3 direction)=>Enabled&&TryRay(origin,direction,out var hit)&&Touch(hit);
    string Direction(AvatarTouch hit)
    {
        var from=InteractionMath.Unit(hit.Source-hit.Point,torsoForward);
        float f=Vector3.Dot(from,torsoForward),r=Vector3.Dot(from,Vector3.Cross(Vector3.UnitY,torsoForward));
        return f<-.35f?"back":f>.45f?"front":r<0?"side -X":"side +X";
    }
    public void ObserveRay(string source,Vector3? origin,Vector3 direction,float dt,bool click,bool blocked)
    {
        if(!Enabled||!origin.HasValue||!TryRay(origin.Value,direction,out var hit)){Speech.Observe(source,null,"",dt,false,blocked);return;}
        bool dwell=Speech.Observe(source,hit.Part,Direction(hit),dt,click,blocked);
        if(click||dwell)Touch(hit);
    }
    public void ObservePoint(string source,Vector3? point,float dt,bool blocked)
    {
        bool entered=TouchPoint(source,point);
        if(!Enabled||!point.HasValue||!TryPoint(point.Value,out var hit)){Speech.Observe(source,null,"",dt,false,blocked);return;}
        bool dwell=Speech.Observe(source,hit.Part,Direction(hit),dt,false,blocked);
        if(dwell&&!entered)Touch(hit);
    }

    public bool Touch(AvatarTouch hit)
    {
        if(!Enabled||cooldown>0||string.IsNullOrEmpty(hit.Part))return false;
        var from=InteractionMath.Unit(hit.Source-hit.Point,torsoForward); // ray approaches from source; fingertip uses nearest axis
        var right=Vector3.Cross(Vector3.UnitY,torsoForward);float f=Vector3.Dot(from,torsoForward),r=Vector3.Dot(from,right);
        LastTouch=hit.Part;LastDirection=Direction(hit);
        hitSide=MathF.Abs(r)>.15f?MathF.Sign(r):1;hitPitch=hit.Part=="head"?1:.6f;
        targetTurn=f<-.35f?InteractionMath.Clamp(MathF.Atan2(r,f)/Rad,-105,105):InteractionMath.Clamp(MathF.Atan2(r,f)/Rad,-40,40)*.5f;
        targetPitch=hit.Part=="head"?-5:hit.Part.EndsWith("Leg",StringComparison.Ordinal)||hit.Part.EndsWith("Foot",StringComparison.Ordinal)?12:3;
        expression=hit.Part=="head"&&f>=-.35f?"happy":"surprised";age=0;cooldown=.35f;return true;
    }
    public void Step(float dt,Vector3? user,bool busy,IReadOnlyDictionary<string,Vector3> bones)
    {
        dt=InteractionMath.Clamp(dt,0,.1f);time+=dt;age+=dt;cooldown=MathF.Max(0,cooldown-dt);offsets.Clear();
        if(!Enabled){Speech.Reset();touching.Clear();UserVisible=false;ExpressionWeight=0;age=100;cooldown=0;idle=lookYaw=lookPitch=turnYaw=turnPitch=0;return;}
        var direction=user.HasValue?user.Value-head:Vector3.Zero;float len=direction.Length();var u=InteractionMath.Unit(direction,headForward);
        UserVisible=Enabled&&hasHead&&upright&&user.HasValue&&len>.05f&&len<=ViewDistance&&Vector3.Dot(u,headForward)>=MathF.Cos(HalfFovDegrees*Rad);
        float yaw=0,pitch=0;var right=Vector3.Cross(Vector3.UnitY,torsoForward);
        if(UserVisible){var gaze=InteractionMath.Horizontal(headForward,torsoForward);var gazeRight=Vector3.Cross(Vector3.UnitY,gaze);yaw=InteractionMath.Clamp(MathF.Atan2(Vector3.Dot(u,gazeRight),Vector3.Dot(u,gaze))/Rad,-45,45);pitch=InteractionMath.Clamp((MathF.Asin(InteractionMath.Clamp(headForward.Y,-1,1))-MathF.Asin(InteractionMath.Clamp(u.Y,-1,1)))/Rad,-22,22);}
        float activity=busy ? .25f : 1;float allow=Enabled&&upright?1:0;
        float follow=allow*activity;lookYaw=InteractionMath.Smooth(lookYaw,yaw*follow,dt,4);lookPitch=InteractionMath.Smooth(lookPitch,pitch*follow,dt,4);
        idle=InteractionMath.Smooth(idle,allow*(busy?0:1),dt,3);
        float hold=age<.65f?1:MathF.Max(0,1-(age-.65f)/1.15f);
        turnYaw=InteractionMath.Smooth(turnYaw,targetTurn*hold*follow,dt,5);turnPitch=InteractionMath.Smooth(turnPitch,targetPitch*hold*follow,dt,5);
        float kick=MathF.Sin(age*13)*MathF.Exp(-age*5)*allow*(busy ? .45f : 1);
        recoilYaw=kick*hitSide*5;recoilRoll=-kick*hitSide*5;recoilPitch=kick*hitPitch*6;
        float sway=(MathF.Sin(time*1.1f+.35f*MathF.Sin(time*.31f))*(1.1f+.5f*MathF.Sin(time*.22f)))*idle;
        float breath=MathF.Sin(time*1.75f+.2f*MathF.Sin(time*.19f))*.65f*idle;
        ExpressionWeight=Enabled?MathF.Min(1,age/.09f)*MathF.Max(0,1-age/1.25f)*.55f:0;
        float y=lookYaw*(1-hold)+turnYaw,p=lookPitch*(1-hold)+turnPitch;
        // Do not disturb feet, hips or root motion. Each offset is relative to the current animation frame.
        string spine=bones.ContainsKey("spine")?"spine":bones.ContainsKey("chest")?"chest":"";
        string chest=bones.ContainsKey("upperChest")?"upperChest":bones.ContainsKey("chest")?"chest":spine;
        void Add(string bone,float a,float b,float c){if(bone.Length==0||!bones.ContainsKey(bone))return;var q=Quaternion.CreateFromAxisAngle(Vector3.UnitY,a*Rad)*Quaternion.CreateFromAxisAngle(right,b*Rad)*Quaternion.CreateFromAxisAngle(torsoForward,c*Rad);offsets.Add(new(bone,Quaternion.Normalize(q)));}
        if(spine==chest)Add(spine,y*.37f+sway+recoilYaw,p*.15f+breath+recoilPitch,recoilRoll);
        else{Add(spine,y*.15f+sway*.6f,recoilPitch*.35f,recoilRoll*.4f);Add(chest,y*.22f+sway*.4f+recoilYaw,p*.15f+breath+recoilPitch*.65f,recoilRoll*.6f);}
        Add("neck",y*.17f,p*.25f,0);Add("head",y*.40f,p*.55f,0);
        Add("leftEye",y*.06f,p*.05f,0);Add("rightEye",y*.06f,p*.05f,0);
    }
    // Existing dialogue expressions retain priority; local reactions fill remaining headroom. Lip sync is separate.
    public IReadOnlyDictionary<string,float> MixExpressions(IReadOnlyDictionary<string,float>? existing)
    {
        if(ExpressionWeight<=0)return existing??Empty;
        mixed.Clear();float total=0;if(existing!=null)foreach(var p in existing){mixed[p.Key]=p.Value;if(p.Key!="aa")total+=MathF.Max(0,p.Value);}
        mixed.TryGetValue(expression,out float prior);mixed[expression]=MathF.Max(prior,MathF.Min(ExpressionWeight,MathF.Max(0,1-total)));return mixed;
    }
    public IEnumerable<(Vector3 A,Vector3 B)> DebugLines()
    {
        const int segments=16;
        foreach(var c in colliders){var u=InteractionMath.Unit(c.B-c.A,Vector3.UnitY);var x=InteractionMath.Unit(Vector3.Cross(u,MathF.Abs(u.Y)>.9f?Vector3.UnitX:Vector3.UnitY),Vector3.UnitX);var z=Vector3.Cross(u,x);
            foreach(var center in new[]{c.A,c.B})foreach(var plane in new[]{(x,z),(x,u),(z,u)})for(int i=0;i<segments;i++){float a=i*2*MathF.PI/segments,b=(i+1)*2*MathF.PI/segments;yield return(center+c.Radius*(plane.Item1*MathF.Cos(a)+plane.Item2*MathF.Sin(a)),center+c.Radius*(plane.Item1*MathF.Cos(b)+plane.Item2*MathF.Sin(b)));}
            foreach(var v in new[]{x,-x,z,-z})yield return(c.A+v*c.Radius,c.B+v*c.Radius);
        }
        if(!hasHead)yield break;var f=headForward;var side=InteractionMath.Unit(Vector3.Cross(Vector3.UnitY,f),Vector3.UnitX);var up=Vector3.Cross(f,side);float length=1.2f;var centerF=head+f*length*MathF.Cos(HalfFovDegrees*Rad);float radius=length*MathF.Sin(HalfFovDegrees*Rad);
        for(int i=0;i<segments;i++){float a=i*2*MathF.PI/segments,b=(i+1)*2*MathF.PI/segments;var p=centerF+radius*(side*MathF.Cos(a)+up*MathF.Sin(a));var q=centerF+radius*(side*MathF.Cos(b)+up*MathF.Sin(b));yield return(p,q);if(i%4==0)yield return(head,p);}
    }
}
