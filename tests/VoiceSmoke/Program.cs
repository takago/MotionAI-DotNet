using MotionAI.DotNet;
using System.Buffers.Binary;
var p=new VoicePcm(1,false); var samples=Enumerable.Repeat(.25f,48000).ToArray();
p.Push(samples,1); p.Push(samples,47999); var wav=p.Finish();
if(!p.Complete || wav.Length!=32044 || BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(24))!=16000 || BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(44))!=8192) throw new Exception("WAV conversion");
var v=new VoicePcm(5); var silence=new float[960]; var voice=Enumerable.Repeat(.2f,960).ToArray();
for(int i=0;i<60;i++)v.Push(silence,960); v.Push(voice,960); for(int i=0;i<30;i++)v.Push(silence,960);
if(!v.Complete || v.Finish().Length!=80*640+44)throw new Exception("VAD / pre-roll");
var n=new VoicePcm(1); n.Push(new float[48000],48000); bool rejected=false; try{n.Finish();}catch(IOException){rejected=true;} if(!rejected)throw new Exception("Silence accepted");
// Verify that reuse of the frame buffer preserves the final partial frame and sample order.
var partial=new VoicePcm(2,false);var alternating=Enumerable.Range(0,4803).Select(i=>i/3%2==0?.5f:-.5f).ToArray();
partial.Push(alternating,4803);var partialWav=partial.Finish();
if(partial.SampleCount!=1601||partialWav.Length!=44+1601*2)throw new Exception("Partial WAV frame");
for(int i=0;i<1601;i++)if(BinaryPrimitives.ReadInt16LittleEndian(partialWav.AsSpan(44+i*2))!=(i%2==0?16384:-16384))throw new Exception("PCM order");
Console.WriteLine("VoiceSmoke OK");
