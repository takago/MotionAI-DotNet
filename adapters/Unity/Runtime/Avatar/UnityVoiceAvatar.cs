using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using MotionAI.DotNet.Avatar;
using MotionAI.DotNet.UChat;

namespace MotionAI
{
    [RequireComponent(typeof(MotionPlayer),typeof(SharedPoseSession),typeof(AudioSource))]
    public sealed class UnityVoiceAvatar : MonoBehaviour
    {
        public string settingsPath="avatar.json";
        public SkinnedMeshRenderer mouthMesh;
        public int mouthBlendShape=-1;
        UChatEngine chat;
        AvatarSession avatar;
        UnityUChatAudio audio;
        CancellationTokenSource life;
        MotionPlayer player;
        SharedPoseSession pose;
        public string Status {get;private set;}="Stopped";
        public string UserText=>chat?.UserText??"";
        public string AssistantText=>chat?.AssistantText??"";
        public string MotionStatus=>avatar?.MotionStatus??"";
        public bool Running=>life!=null;
        public bool Muted {get=>chat?.MicMuted??false;set{if(chat!=null)chat.MicMuted=value;}}
        public bool SendText(string text)=>chat?.SendText(text)==true;
        public void Interrupt()=>chat?.Interrupt();
        public async Task StartChatAsync()
        {
            if(Running)return;var c=new CancellationTokenSource();life=c;Status="Connecting";
            try{
                string path=Environment.GetEnvironmentVariable("AVATAR_CONFIG")??settingsPath;using var f=File.OpenRead(path);var settings=AvatarSettings.Read(f);
                player=GetComponent<MotionPlayer>();pose=GetComponent<SharedPoseSession>();
                if(!player.Rig.Calibrated)player.Rig.CaptureTPose();
                var m=settings.Motion;player.SetStudioConnection(m.BaseUrl,m.ApiKey,m.AllowInsecureRemoteHttp,!m.SkipTlsVerification);player.generationModel=m.GenerationModel;player.recognitionModel=m.RecognitionModel;player.inputLanguage=m.Language;player.outputLanguage=m.OutputLanguage;player.useSse=m.Stream;player.progressivePlayback=m.Stream;player.movement=MovementMode.RootMotion;
                pose.recognize=true;pose.recognitionModel=m.RecognitionModel;pose.outputLanguage=m.OutputLanguage;_=pose.ConnectAsync();
                chat=new UChatEngine(settings.Chat,(uri,key,skip,ct)=>EngineWebSocket.ConnectAsync(uri,key,!skip,ct));avatar=new AvatarSession(chat,new UnityAvatarMotion(player,pose));
                await avatar.ConnectAsync();c.Token.ThrowIfCancellationRequested();
                audio=new UnityUChatAudio(chat,GetComponent<AudioSource>());await audio.StartAsync(c.Token);c.Token.ThrowIfCancellationRequested();Status="Ready";
            }catch(Exception e){if(ReferenceEquals(life,c)){StopChat();Status=e.GetType().Name;Debug.LogWarning("VoiceAvatar: "+Status);}}
        }
        void Update(){if(!Running)return;try{avatar?.Tick();audio?.Tick();if(audio!=null&&chat!=null){Status=chat.Status;if(!chat.Connected){StopChat();Status="Disconnected; start again";return;}}if(mouthMesh!=null&&mouthBlendShape>=0&&mouthBlendShape<mouthMesh.sharedMesh.blendShapeCount)mouthMesh.SetBlendShapeWeight(mouthBlendShape,Mathf.Clamp01((chat?.Audio.Level??0)*5)*100);}catch(Exception e){StopChat();Status=e.GetType().Name;}}
        public void StopChat(){var old=life;life=null;old?.Cancel();audio?.Dispose();audio=null;avatar?.Dispose();avatar=null;chat?.Dispose();chat=null;if(pose!=null)pose.Disconnect();if(player!=null)player.Stop();if(mouthMesh!=null&&mouthBlendShape>=0&&mouthBlendShape<mouthMesh.sharedMesh.blendShapeCount)mouthMesh.SetBlendShapeWeight(mouthBlendShape,0);old?.Dispose();Status="Stopped";}
        void OnDisable()=>StopChat();
    }
}
