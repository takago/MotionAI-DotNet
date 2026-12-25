using VoicePcmEncoder = global::VoiceEngine.Core.Audio.VoicePcmEncoder;
using MotionAI.Core;
static void Check(bool condition,string message) { if(!condition)throw new Exception(message); }
var times=new List<float>{0,1,2}; var vals=new List<float>{0,2,8};
float Lerp(float a,float b,float t)=>a+(b-a)*t;
Check(TrackSampling.Sample(times,vals,false,.5f,Lerp)==1,"linear");
Check(TrackSampling.Sample(times,vals,true,1.5f,Lerp)==2,"step");
Check(TrackSampling.Sample(times,vals,true,1,Lerp)==2,"exact");
Check(TrackSampling.Sample(times,vals,false,-1,Lerp)==0,"left endpoint");
Check(TrackSampling.Sample(times,vals,false,9,Lerp)==8,"right endpoint");
var clip=MotionClip.Read(args[0]); Check(clip.Duration>0,"fixture");
foreach(var tr in clip.Rotations.Values)Check(tr.KeyCount>0 && tr.GetTime(tr.KeyCount-1)==tr.Duration,"key access");
foreach(var rate in new[]{16000,44100,48000}){
    var e=new VoicePcmEncoder(rate,2); var frames=new List<byte[]>();
    var samples=Enumerable.Repeat(.5f,rate*2).ToArray();
    e.Feed(samples[..222],frames.Add);e.Feed(samples[222..],frames.Add);
    Check(frames.Count==31 && frames.All(f=>f.Length==1024 && f[0]==0 && f[1]==64),"PCM at "+rate);
}
Check(MotionApiClient.NormalizeBaseUrl("https://example.org:38003/prefix/v1/motions/voice/live")=="https://example.org:38003/prefix","URL");
Check(PoseWire.Body.Count==22,"body bones");
Check(PoseWire.Body.All(b=>!PoseWire.IsOptionalBone(b))&&PoseWire.IsOptionalBone("jaw")&&PoseWire.IsOptionalBone("leftIndexDistal")&&!PoseWire.IsOptionalBone("unknown"),"optional bone membership");
Console.WriteLine("UnityBridgeSmoke passed");

using(var d=System.Text.Json.JsonDocument.Parse("{\"numFrames\":2,\"fps\":20}")){
    var chunks=new MotionChunks();chunks.Begin(d.RootElement);
    const string json="{\"index\":0,\"startFrame\":0,\"hips\":[{\"t\":0,\"p\":[0,0,0]},{\"t\":0.05,\"p\":[1,0,0]}],\"tracks\":{\"hips\":[{\"r\":[0,0,0]},{\"r\":[0,90,0]}]}}";
    foreach(var invalid in new[]{"[0,\"bad\",0]","[0,100000,0]","[0,0]"})
    {
        using var bad=System.Text.Json.JsonDocument.Parse(json.Replace("[0,90,0]",invalid));
        try{chunks.Append(bad.RootElement);throw new Exception("invalid vector accepted");}catch(FormatException){}
        Check(chunks.Frames==0,"invalid vector did not commit chunk");
    }
    using var j=System.Text.Json.JsonDocument.Parse(json);var chunk=chunks.Append(j.RootElement);chunks.Complete();
    Check(chunks.Frames==2&&chunk.Hips[1].X==1&&Math.Abs(chunk.Rotations["hips"][1].Y-.7071068)<1e-5,"incremental chunks");
    try{chunks.Append(j.RootElement);throw new Exception("duplicate chunk accepted");}catch(FormatException){}
    Check(chunks.Frames==2,"invalid chunk did not mutate state");
}
var raw=new List<string>();var parser=new SseParser(raw.Add);foreach(byte x in System.Text.Encoding.UTF8.GetBytes("data: 日本\r\ndata: 語\r\n\r\n"))parser.Feed(new[]{x},1);parser.Finish();Check(raw.SequenceEqual(new[]{"日本\n語"}),"SSE fragmented UTF-8");
var request=new GenerationRequest("wave",OutputLanguage:"ja",TargetPose:new{test=true},Segments:new[]{"a"},Waypoints:new[]{"b"},Continuous:false);
var payload=MotionApiClient.GenerationPayload(request,true);Check(payload.ContainsKey("targetPose")&&payload.ContainsKey("segments")&&payload.ContainsKey("waypoints")&&(string)payload["output_language"]=="ja"&&!(bool)payload["continuous"],"Unity request fields");
Check(PoseTiming.Fresh(10,9.7,9.05,9.98,1.25),"shared ACK freshness");
Check(!PoseTiming.Fresh(10,9.7,8.6,9.98,3),"stale ACK sample");
Check(PoseTiming.PendingDecision(true,10.8,10,10.75,true)==2,"bounded ACK deferral");
Console.WriteLine("Shared protocol checks passed");

var p0=new System.Numerics.Vector3(0,-.1f,0);
var authored=new HumanoidPose{HipsOffset=p0};authored.Rotations["head"]=System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY,.5f);
var written=MotionClip.Read(VrmaWriter.WritePose(authored));
Check(written.Duration==1 && System.Numerics.Vector3.Distance(written.Sample(.5f).HipsOffset,p0)<1e-5,"shared VRMA hips roundtrip");
Check(Math.Abs(System.Numerics.Quaternion.Dot(written.Sample(.5f).Rotation("head"),authored.Rotation("head")))>.9999,"shared VRMA rotation roundtrip");
var positions=PoseWire.Body.ToDictionary(n=>n,n=>System.Numerics.Vector3.Zero);positions["jaw"]=System.Numerics.Vector3.One;authored.Rotations["jaw"]=System.Numerics.Quaternion.Identity;
var wire=PoseWire.Frame(authored,positions,7,.1,true);
Check(wire.seq==7&&wire.positions.Count==23&&wire.rotations.Count==23,"typed pose with optional joint");
Check(PoseWire.Frame(authored,positions,7,.1).positions.Count==22,"body-only frame");
var stream=new StreamingMotion();using(var m=System.Text.Json.JsonDocument.Parse("{\"fps\":20,\"numFrames\":2}"))stream.Begin(m.RootElement);
using(var chunk=System.Text.Json.JsonDocument.Parse("{\"index\":0,\"startFrame\":0,\"hips\":[{\"t\":0,\"p\":[0,0,0]},{\"t\":0.05,\"p\":[1,0,0]}],\"tracks\":{\"hips\":[{\"r\":[0,0,0]},{\"r\":[0,90,0]}]}}"))stream.Append(chunk.RootElement);
stream.Complete();Check(stream.Frames==2&&Math.Abs(stream.Sample(.025f).HipsOffset.X-.5f)<1e-6,"shared progressive sampling");
Check(PoseTiming.PendingDecision(true,10.8,10,10.75,false)==1,"fresh ACK during decode");
Check(PoseTiming.PendingDecision(true,12.6,10,10.75,false)==2,"bounded decode duration");
Console.WriteLine("Refined shared pose, stream and VRMA writer checks passed");

// Shared sparse hierarchy folding: preserve multiplication order, stop at an available
// ancestor, and distinguish an absent channel from an explicit identity channel.
var sparse=new HumanoidPose();
var available=new Dictionary<string,int>{{"hips",0},{"head",1}};
var neck=System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitX,.6f);
var chest=System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitY,.4f);
var head=System.Numerics.Quaternion.CreateFromAxisAngle(System.Numerics.Vector3.UnitZ,.3f);
var identity=System.Numerics.Quaternion.Identity;
System.Numerics.Quaternion Fold(out bool found)=>HumanoidBones.Fold(sparse.Rotations,"head",available,HumanoidBones.Parents,identity,(a,b)=>a*b,out found);
Check(Fold(out var present)==identity&&!present,"absent channel");
sparse.Rotations["head"]=identity;Check(Fold(out present)==identity&&present,"explicit identity");
sparse.Rotations["head"]=head;sparse.Rotations["neck"]=neck;sparse.Rotations["chest"]=chest;sparse.Rotations["hips"]=head;
Check(System.Numerics.Quaternion.Dot(Fold(out present),chest*neck*head)>.99999f&&present,"fold order and stop at mapped ancestor");
Check(System.Numerics.Quaternion.Dot(HumanoidBones.Fold(sparse,"head",available),System.Numerics.Quaternion.Normalize(chest*neck*head))>.99999f,"canonical fold");
available["neck"]=2;Check(System.Numerics.Quaternion.Dot(Fold(out present),head)>.99999f,"mapped parent stops fold");
sparse.Rotations.Remove("head");Check(Fold(out present)==identity&&!present,"mapped parent does not supply a channel");
Console.WriteLine("Shared sparse rotation folding passed");

// Both renderers share stream admission; the renderer starts playback exactly once.
GenerationEvent Event(string type,string json)
{
    using var doc=System.Text.Json.JsonDocument.Parse(json);
    return new GenerationEvent(doc.RootElement.Clone(),new MotionStreamProgress(type,0));
}
var meta=Event("meta", """{"fps":20,"numFrames":2}""");
var data=Event("chunk", """{"index":0,"startFrame":0,"hips":[{"t":0,"p":[0,0,0]},{"t":0.05,"p":[1,0,0]}],"tracks":{"hips":[{"r":[0,0,0]},{"r":[0,90,0]}]}}""");
var final=Event("final","{}");
var progressive=new ProgressivePlayback(.025f);
Check(!progressive.Accept(meta)&&progressive.Accept(data),"adopt after prebuffer");
Check(progressive.Started&&!progressive.Complete,"adopted not yet complete");
try{progressive.UseProgressiveResult();throw new Exception("missing final accepted");}catch(IOException){}
var progressivePlayer=new MotionPlayer{RootMotion=true};progressivePlayer.PlayStreaming(progressive.Source,0);
progressivePlayer.Update(.1f);Check(progressivePlayer.Playing&&!progressivePlayer.CompletedNaturally,"buffer end waits for completion");
Check(Math.Abs(progressivePlayer.Travel.X-1)<1e-6,"progressive hip delta");
Check(!progressive.Accept(final)&&progressive.UseProgressiveResult(),"finish adopted stream without replacement");
progressivePlayer.CompleteStreaming();progressivePlayer.Update(.1f);
Check(progressivePlayer.CompletedNaturally&&Math.Abs(progressivePlayer.Travel.X-1)<1e-6,"completion does not repeat root movement");
var fallback=new ProgressivePlayback(.25f);
Check(!fallback.Accept(data)&&fallback.Rejected&&!fallback.UseProgressiveResult(),"invalid before playback falls back");
Check(!fallback.Accept(meta)&&!fallback.Accept(data),"rejected stream stays rejected");
var shortStream=new ProgressivePlayback(.25f);
shortStream.Accept(meta);Check(!shortStream.Accept(data),"short stream waits for final VRMA");shortStream.Accept(final);
Check(shortStream.Complete&&!shortStream.UseProgressiveResult(),"short valid stream uses final VRMA");
var corrupt=new ProgressivePlayback(.025f);corrupt.Accept(meta);corrupt.Accept(data);
try{corrupt.Accept(data);throw new Exception("duplicate after adoption accepted");}catch(IOException){}
Check(corrupt.Started&&!corrupt.Rejected,"adopted stream cannot fall back");
var scratch=new HumanoidPose();scratch.Rotations["stale"]=identity;
stream.SampleInto(.025f,scratch);Check(!scratch.Rotations.ContainsKey("stale")&&Math.Abs(scratch.HipsOffset.X-.5f)<1e-6,"scratch clears stale channels");
var independent=stream.Sample(0);stream.SampleInto(.05f,scratch);Check(independent.HipsOffset.X==0&&scratch.HipsOffset.X==1,"sample ownership preserved");
scratch.Rotations["stale"]=identity;written.SampleInto(.5f,scratch);Check(!scratch.Rotations.ContainsKey("stale")&&scratch.Rotations.ContainsKey("head")&&scratch.Rotations.Count==written.Rotations.Count,"clip scratch clears old channels");
Check(PlaybackTiming.AdvanceClamped(.9f,1,.5f,1)==1&&PlaybackTiming.AtEnd(.99995f,1,.0001f),"clamped end and tolerance");
Check(Math.Abs(PlaybackTiming.AdvanceLooping(.75f,1,2.5f,out int cycles)-.25f)<1e-6&&cycles==3,"multiple wrap clock");
Console.WriteLine("Progressive playback, root motion and scratch ownership checks passed");
