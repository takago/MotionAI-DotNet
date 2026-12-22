using System.Numerics;
using MotionAI.DotNet.Avatar;
static void Check(bool ok,string message){if(!ok)throw new Exception(message);}
static bool Close(float a,float b)=>MathF.Abs(a-b)<1e-4f;
var cap=new AvatarCollider("arm",Vector3.Zero,Vector3.UnitY,.1f);
Check(cap.Contains(new(.05f,.5f,0))&&!cap.Contains(new(.15f,.5f,0)),"capsule containment");
Check(cap.Raycast(new(0,.5f,1),-Vector3.UnitZ,out var t)&&Close(t,.9f),"cylinder surface");
Check(cap.Raycast(new(0,2,0),-Vector3.UnitY,out t)&&Close(t,.9f),"endcap");
Check(cap.Raycast(new(0,.5f,0),Vector3.UnitX,out t)&&Close(t,0),"inside origin");
Check(!cap.Raycast(new(0,.5f,1),Vector3.UnitZ,out _)&&!cap.Raycast(Vector3.Zero,Vector3.Zero,out _),"away and zero ray");
var sphere=new AvatarCollider("head",Vector3.Zero,Vector3.Zero,.2f);
Check(sphere.Raycast(Vector3.UnitZ,-Vector3.UnitZ,out t)&&Close(t,.8f),"sphere");
var bones=new Dictionary<string,Vector3>{["hips"]=new(0,.9f,0),["spine"]=new(0,1.08f,0),["chest"]=new(0,1.25f,0),["neck"]=new(0,1.45f,0),["head"]=new(0,1.6f,0),["leftUpperArm"]=new(-.2f,1.3f,0),["leftLowerArm"]=new(-.45f,1.3f,0),["leftHand"]=new(-.65f,1.3f,0)};
AvatarInteraction Make(){var c=new AvatarInteraction();c.UpdateGeometry(bones,.9f,Vector3.UnitZ,Vector3.UnitZ);return c;}
void Advance(AvatarInteraction c,int frames,Vector3? user=null,bool busy=false){for(int frame=0;frame<frames;frame++)c.Step(.05f,user,busy,bones);}
var i=Make();Check(i.Colliders.Any(c=>c.Part=="head")&&i.Colliders.Any(c=>c.Part=="leftLowerArm")&&!i.Colliders.Any(c=>c.Part=="rightHand"),"missing bone tolerance");
Check(i.TryRay(new(0,1.665f,2),-Vector3.UnitZ,out var hit)&&hit.Part=="head","closest head hit");
Check(i.TouchRay(new(0,1.665f,-2),Vector3.UnitZ)&&i.LastDirection=="back","rear touch");
Advance(i,10);var head=i.Offsets.Single(o=>o.Bone=="head");Check(MathF.Abs(Vector3.Transform(Vector3.UnitZ,head.WorldDelta).X)>.25f,"rear turn");
Check(i.ExpressionWeight>0&&i.MixExpressions(null).ContainsKey("surprised"),"local facial reaction");
var original=new Dictionary<string,float>{{"happy",.85f}};var mix=i.MixExpressions(original);Check(mix["happy"]==.85f&&mix["surprised"]<=.15001f&&original.Count==1,"facial priority and no mutation");
Advance(i,100);Check(i.ExpressionWeight==0,"expression fades out");
var j=Make();var tip=new Vector3(0,1.665f,.08f);Check(j.TouchPoint("finger",tip)&&j.LastDirection=="front","point entry");Advance(j,40);Check(!j.TouchPoint("finger",tip),"held touch does not retrigger");j.TouchPoint("finger",null);Check(j.TouchPoint("finger",tip),"tracking loss releases contact");
var gaze=Make();Advance(gaze,20,new(.6f,1.6f,1));Check(gaze.UserVisible&&Vector3.Transform(Vector3.UnitZ,gaze.Offsets.Single(o=>o.Bone=="head").WorldDelta).X>.05f,"front tracking");Advance(gaze,20,new(0,1.6f,-2));Check(!gaze.UserVisible,"behind FOV");
var idle=Make();Advance(idle,20);Check(idle.Offsets.Any(o=>MathF.Abs(o.WorldDelta.Y)>1e-4f),"idle yaw");Advance(idle,160,null,true);Check(idle.Offsets.All(o=>MathF.Abs(o.WorldDelta.W)>.99999f),"busy suppresses idle");
var moved=Make();var shift=new Vector3(3,0,-2);var shifted=bones.ToDictionary(p=>p.Key,p=>p.Value+shift);moved.UpdateGeometry(shifted,.9f,Vector3.UnitZ,Vector3.UnitZ);Check(!moved.TryRay(new(0,1.665f,2),-Vector3.UnitZ,out _)&&moved.TryRay(new(3,1.665f,2),-Vector3.UnitZ,out _),"volumes follow travel");
Check(idle.Offsets.Select(o=>o.Bone).Distinct().Count()==idle.Offsets.Count&&idle.Offsets.All(o=>o.Bone!="hips"&&!o.Bone.EndsWith("Leg")),"unique non-root channels");
gaze.Enabled=false;gaze.Step(.05f,null,false,bones);Check(gaze.Offsets.Count==0&&gaze.ExpressionWeight==0&&!gaze.UserVisible&&!gaze.TouchPoint("finger",tip),"disable resets");
Check(moved.DebugLines().Any(),"debug geometry");
Console.WriteLine("InteractionSmoke passed: capsule, sphere, nearest hit, direction, touch latch, gaze, idle, expressions, travel and disable");
// FusionVRM-style spoken reaction: click or dwell, one latch per body region,
// shared across inputs, no stale queue when busy, minimum speech interval.
var spoken=new List<string>();var speech=new TouchSpeech(new Random(42)){Request=line=>{spoken.Add(line);return true;}};
void Hover(string source,string? part,int frames,bool blocked=false,string direction="front"){
    for(int n=0;n<frames;n++){speech.Tick(.05f);speech.Observe(source,part,direction,.05f,false,blocked);}
}
Hover("mouse","head",15);Check(spoken.Count==0,"no speech before dwell");Hover("mouse","head",1);Check(spoken.Count==1,"dwell speaks");
Hover("mouse","head",80);Hover("other","head",16);Check(spoken.Count==1,"held/shared region latch");
Hover("mouse",null,1);Hover("other",null,1);speech.Observe("mouse","leftHand","front",0,true,false);Check(spoken.Count==2&&speech.LastLine==spoken[1],"click after cooldown");
Hover("mouse",null,1);speech.Observe("mouse","torso","front",0,true,false);Check(spoken.Count==2,"global cooldown");
Hover("mouse","torso",100);Check(spoken.Count==2,"cooldown must not queue speech");
Hover("mouse",null,1);Hover("left","leftUpperArm",16,true);Hover("left","leftLowerArm",100);Check(spoken.Count==2,"busy latch / same spoken region");
Hover("left",null,1);speech.Observe("mouse","head","back",0,true,false);Check(spoken.Count==3&&(spoken[2].Contains("後ろ")||spoken[2].Contains("そこ")||spoken[2].Contains("びっくり")),"rear reaction");
speech.Tick(.1f);Check(speech.Text?.Text==spoken[2],"local emotion text");speech.Enabled=false;Check(speech.Text==null,"disable spoken text");speech.Reset();
Check(new[]{"head","neck","torso","hips","leftUpperArm","leftHand","rightLowerArm","rightHand","leftFoot","rightUpperLeg"}.Select(TouchSpeech.Region).Distinct().Count()==10,"ten spoken regions");
Console.WriteLine("TouchSpeech smoke PASS");
