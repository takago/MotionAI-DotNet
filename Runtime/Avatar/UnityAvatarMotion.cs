using System;
using System.Threading;
using System.Threading.Tasks;
using MotionAI.DotNet.Avatar;

namespace MotionAI
{
    public sealed class UnityAvatarMotion : ISpeechAvatarMotion
    {
        readonly MotionPlayer player;
        readonly SharedPoseSession pose;
        public UnityAvatarMotion(MotionPlayer player,SharedPoseSession pose){this.player=player;this.pose=pose;}
        public string Status=>player.IsGenerating?"generating":player.IsPlaying?"playing":pose.mode.ToString().ToLowerInvariant();
        public Task GenerateAsync(string prompt,float duration,bool repeat,CancellationToken ct)=>player.GenerateAndPlayAsync(new GenerationRequest{Input=prompt,Duration=duration,Steps=4,Model=player.generationModel,Language=player.inputLanguage,OutputLanguage=player.outputLanguage},repeat,true,ct);
        public bool IsBusy=>player.IsBusy;
        public bool IsPlaying=>player.IsPlaying;
        public void SetSpeechReservation(bool reserved)=>pose.LocalMotionReserved=reserved;
        public Task GenerateSpeechAsync(string prompt,float duration,CancellationToken ct)=>player.GenerateSpeechAsync(new GenerationRequest{Input=prompt,Duration=duration,Steps=4,Model=player.generationModel,Language=player.inputLanguage,OutputLanguage=player.outputLanguage},ct);
        public void CancelSpeech()=>player.FreezeSpeechMotion();
        public void Stop(){player.Stop();if(pose.Running)pose.SetBehavior(BehaviorMode.Off);}
        public async Task<string> RecognizePoseAsync(CancellationToken ct){var result=await player.DescribeCurrentPoseAsync(ct);return result.ToString(Newtonsoft.Json.Formatting.None);}
        public void SetBehavior(string mode,string policy){player.Stop();pose.SetBehavior(mode=="autonomous"?BehaviorMode.Autonomous:mode=="recovery"?BehaviorMode.Recovery:BehaviorMode.Off,policy);}
    }
}
