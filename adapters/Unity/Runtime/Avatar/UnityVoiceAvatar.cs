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
        void Awake(){InteractionView=GetComponent<UnityAvatarInteraction>();if(InteractionView==null)InteractionView=gameObject.AddComponent<UnityAvatarInteraction>();InteractionView.Interaction.Speech.Request=line=>chat?.TrySpeakTouch(line)==true;InteractionView.SuspendInteraction=()=>chat?.AudioProcessing.CalibrationActive==true||Diagnostic!=null;InteractionView.BlockTouchSpeech=()=>!connectionReady||chat==null||chat.AudioProcessing.CalibrationActive||chat.Busy||chat.PlaybackActive;}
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
        public string MicrophoneDevice {get;set;}
        public bool HasAudioSetupFile=>UnityUChatAudio.HasSetupFile(MicrophoneDevice);
        public string TtsSetupPath=>Path.Combine(Path.GetDirectoryName(UnifiedConnection.ChatPath(settingsPath))??".",AudioSetup.ConfigName);
        public bool HasTtsSetupFile=>File.Exists(TtsSetupPath);
        public AudioDiagnostic Diagnostic=>chat?.AudioProcessing.Diagnostic;
        public string DiagnosticNotice {get;private set;}="";
        public async Task StartDiagnosticAsync(bool setup=false)
        {
            if(Running)return;ClearTextTest();var c=new CancellationTokenSource();life=c;Status="マイクを準備しています．";DiagnosticNotice="";
            try{
                var configPath=UnifiedConnection.ChatPath(settingsPath);UChatSettings cfg=new UChatSettings();if(setup){using var input=File.OpenRead(configPath);cfg=AvatarSettings.Read(input).Chat;}
                chat=new UChatEngine(cfg.WithAudioMode(UChatAudioMode.AecFullDuplex));
                chat.AudioProcessing.Diagnostic=new AudioDiagnostic();
                audio=new UnityUChatAudio(chat,GetComponent<AudioSource>());await audio.StartAsync(c.Token,MicrophoneDevice);c.Token.ThrowIfCancellationRequested();if(setup)chat.AudioProcessing.Diagnostic.BeginSetup(Path.Combine(Path.GetDirectoryName(configPath)??".",AudioSetup.ConfigName),cfg);Status="音声診断";
            }catch(Exception e){if(ReferenceEquals(life,c)){StopChat();DiagnosticNotice="音声診断を開始できません（"+e.GetType().Name+"）．設定とマイクを確認してください．";}}
        }
        public void SaveDiagnostic(){try{DiagnosticNotice=Diagnostic?.Save(Path.Combine(Application.persistentDataPath,"audio-diagnostics"))??"No recording";}catch(Exception e){DiagnosticNotice="Save failed: "+e.GetType().Name;}}
        public UChatAudioMode? AudioModeOverride {get;set;}
        public bool CanRecalibrateAudio=>false;
        public bool RecalibrateAudio(bool restart=false)=>audio?.Recalibrate(restart)==true;
        public string AudioDiagnostics=>chat?.AudioProcessing.Status??"";
        public bool CalibrationCaptureBlocked=>chat?.AudioProcessing.CalibrationCaptureBlocked==true;
    public AecCalibrationSnapshot CalibrationSnapshot=>chat?.AudioProcessing.CalibrationSnapshot??default;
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
                audio=new UnityUChatAudio(chat,GetComponent<AudioSource>());await audio.StartAsync(token,MicrophoneDevice);token.ThrowIfCancellationRequested();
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
