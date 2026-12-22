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
        public string settingsPath="settings.json";
        public SkinnedMeshRenderer mouthMesh;
        public int mouthBlendShape=-1;
        UChatEngine chat;
        AvatarSession avatar;
        UnityUChatAudio audio;
        UnityPerformanceView performance;
        UnityExpressionView localExpressions;
        public UnityAvatarInteraction InteractionView {get;private set;}
        void Awake(){InteractionView=GetComponent<UnityAvatarInteraction>();if(InteractionView==null)InteractionView=gameObject.AddComponent<UnityAvatarInteraction>();InteractionView.Interaction.Speech.Request=line=>chat?.TrySpeakTouch(line)==true;InteractionView.BlockTouchSpeech=()=>!connectionReady||chat==null||chat.AudioProcessing.CalibrationActive||chat.Busy||chat.PlaybackActive;}
        System.Collections.Generic.IReadOnlyDictionary<string,float> InteractionWeights(System.Collections.Generic.IReadOnlyDictionary<string,float> weights)=>InteractionView!=null?InteractionView.Interaction.MixExpressions(weights):weights??emptyTextTestWeights;
        // Local rendering probe: independent of the chat connection and LLM policy.
        static readonly EmotionTextFrame testFrame = PerformancePresentation.TestFrame;
        public bool TextTestActive { get; private set; }
        UnityPerformanceView textTestView;
        static readonly System.Collections.Generic.IReadOnlyDictionary<string,float> emptyTextTestWeights = new System.Collections.Generic.Dictionary<string,float>();
        public string TextTestStatus { get; private set; } = "";
        public void TestEmotionText()
        {
            if (TextTestActive) { ClearTextTest(); return; }
            if (performance == null || !performance.SupportsText)
            {
                if (textTestView == null)
                    textTestView = new UnityPerformanceView(gameObject, null, -1, false, true);
                if (!textTestView.SupportsText)
                {
                    TextTestStatus = "Text unavailable: check head bone, TMP resources and Japanese font";
                    textTestView.Dispose(); textTestView = null;
                    return;
                }
            }
            TextTestActive = true;
            TextTestStatus = "Text test: waiting for draw";
            Debug.Log("MotionAI: emotion text test ON");
        }
        void ClearTextTest()
        {
            TextTestActive = false; textTestView?.Dispose(); textTestView = null; TextTestStatus = "";
        }
        CancellationTokenSource life;
        bool connectionReady;
        MotionPlayer player;
        SharedPoseSession pose;
        public string Status {get;private set;}="Stopped";
        public string UserText=>chat?.UserText??"";
        public string AssistantText=>chat?.AssistantText??"";
        public string MotionStatus=>avatar?.MotionStatus??"";
        public bool Running=>life!=null;
        public UChatAudioMode? AudioModeOverride {get;set;}
        public bool CanRecalibrateAudio=>audio!=null&&chat!=null&&chat.AudioProcessing.Mode==UChatAudioMode.AecFullDuplex&&!chat.AudioProcessing.CalibrationActive;
        public bool RecalibrateAudio()=>audio?.Recalibrate()==true;
        public string AudioDiagnostics=>chat?.AudioProcessing.Status??"";
        public bool Muted {get=>chat?.MicMuted??false;set{if(chat!=null)chat.MicMuted=value;}}
        public bool SendText(string text)=>chat?.SendText(text)==true;
        public void Interrupt()=>chat?.Interrupt();
        public async Task StartChatAsync()
        {
            if(Running)return;ClearTextTest();localExpressions?.Dispose();localExpressions=null;var c=new CancellationTokenSource();life=c;var token=c.Token;Status="Connecting";
            try{
                string path=UnifiedConnection.ChatPath(settingsPath);using var f=File.OpenRead(path);var settings=AvatarSettings.Read(f);if(AudioModeOverride.HasValue)settings.Chat.AudioMode=AudioModeOverride.Value;
                player=GetComponent<MotionPlayer>();pose=GetComponent<SharedPoseSession>();
                if(!player.Rig.Calibrated)player.Rig.CaptureTPose();
                var m=settings.Motion;player.SetStudioConnection(m.BaseUrl,m.ApiKey,m.AllowInsecureRemoteHttp,!m.SkipTlsVerification);player.generationModel=m.GenerationModel;player.recognitionModel=m.RecognitionModel;player.inputLanguage=m.Language;player.outputLanguage=m.OutputLanguage;player.useSse=m.Stream;player.progressivePlayback=m.Stream;player.movement=MovementMode.RootMotion;
                pose.recognize=true;pose.recognitionModel=m.RecognitionModel;pose.outputLanguage=m.OutputLanguage;_=pose.ConnectAsync();
                var policy=settings.Performance.Resolve();
                performance=new UnityPerformanceView(gameObject,mouthMesh,mouthBlendShape,true,true);
                chat=new UChatEngine(settings.Chat,(uri,key,skip,ct)=>EngineWebSocket.ConnectAsync(uri,key,!skip,ct));avatar=new AvatarSession(chat,new UnityAvatarMotion(player,pose),settings,performance.Expressions,performance.SupportsText&&settings.Llm.Enabled&&policy.EmotionText!="off");
                audio=new UnityUChatAudio(chat,GetComponent<AudioSource>());await audio.StartAsync(token);token.ThrowIfCancellationRequested();
                Status="Audio calibration";
                while(chat.AudioProcessing.CalibrationActive){await Task.Delay(30,token);token.ThrowIfCancellationRequested();}
                Status="Connecting";await avatar.ConnectAsync();token.ThrowIfCancellationRequested();connectionReady=true;Status="Ready";
            }catch(Exception e){if(ReferenceEquals(life,c)){StopChat();Status=e.GetType().Name;Debug.LogWarning("VoiceAvatar: "+Status);}}
        }
        void Update(){if(!Running)return;try{audio?.Tick();if(connectionReady)avatar?.Tick();if(connectionReady&&audio!=null&&chat!=null){Status=chat.AudioProcessing.CalibrationActive?"Audio calibration":chat.Status;if(!chat.Connected){StopChat();Status="Disconnected; start again";return;}}}catch(Exception e){StopChat();Status=e.GetType().Name;}}
        void LateUpdate()
        {
            var frame = TextTestActive ? testFrame : null;
            if (Running && avatar != null && performance != null)
                performance.Apply(InteractionWeights(avatar.ExpressionWeights), chat?.Audio.Level ?? 0, performance.SupportsText ? frame ?? avatar.EmotionText ?? InteractionView?.Interaction.Speech.Text : avatar.EmotionText, TextTestActive);
            if(!Running&&InteractionView!=null){
                if(InteractionView.Interaction.ExpressionWeight>0&&localExpressions==null)localExpressions=new UnityExpressionView(gameObject,null,-1,true);
                localExpressions?.Apply(InteractionWeights(null),0);
            }
            if (textTestView != null)
                textTestView.Apply(emptyTextTestWeights, 0, frame, TextTestActive);
            if (TextTestActive)
            {
                var target = textTestView ?? performance;
                TextTestStatus = target == null ? "Text test: no view" : target.TextDrawStatus;
            }
        }
        public void StopChat(){InteractionView?.Interaction.Speech.Reset();ClearTextTest();var old=life;life=null;connectionReady=false;old?.Cancel();audio?.Dispose();audio=null;performance?.Dispose();performance=null;avatar?.Dispose();avatar=null;chat?.Dispose();chat=null;if(pose!=null)pose.Disconnect();if(player!=null)player.Stop();old?.Dispose();Status="Stopped";}
        void OnDisable(){StopChat();localExpressions?.Dispose();localExpressions=null;}
    }
}
