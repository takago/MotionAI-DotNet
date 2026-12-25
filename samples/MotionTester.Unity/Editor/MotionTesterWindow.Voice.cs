using global::VoiceEngine.Unity;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Newtonsoft.Json.Linq;

namespace MotionAI.Unity.Editor
{
    public sealed partial class MotionTesterWindow
    {
        string VoiceStateLabel()
        {
            switch(voiceState){
                case "checking":return T("Checking Engine voice settings…","Engineの音声設定を確認中…");
                case "connecting":return T("Connecting voice WebSocket…","音声WebSocketに接続中…");
                case "listening":return T("Listening for speech…","発話を待っています…");
                case "speech":return T("Speech detected · recording…","発話を検出・録音中…");
                case "mic_start":return T("Starting microphone…","マイクを準備中…");
                case "monitor":return T("Microphone test · local only","マイクテスト中（ローカルのみ）");
                case "manual":return T("Recording · speak now","録音中・話してください");
                case "queue_full":return T("Queue full; new utterance dropped","待機上限に達したため新しい発話を破棄しました");
                case "processing":return T("Microphone off · processing recording","マイク停止・録音を処理中");
                default:return T("Microphone off","マイク停止");
            }
        }
        void DrawVoice()
        {
            Heading(T("Move by voice","音声で動かす"),T("Say a motion instruction, for example ‘Wave your right hand’. This is motion control, not conversational chat.","『右手を振って』などと話してください．ここは音声による動作指示であり，音声対話ではありません．"));
            using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                var reason=PlaybackBlockReason();
                string[] devices=Microphone.devices??Array.Empty<string>();
                bool hasMic=devices.Length>0&&(string.IsNullOrEmpty(voiceDevice)||Array.IndexOf(devices,voiceDevice)>=0);
                using(new EditorGUI.DisabledScope(cancel!=null))
                {
                    var names=new System.Collections.Generic.List<string>{T("System default","既定のマイク")};names.AddRange(devices);
                    int selected=Array.IndexOf(devices,voiceDevice)+1;
                    if(!string.IsNullOrEmpty(voiceDevice)&&selected==0){names.Add(voiceDevice+T(" (unavailable)","（未接続）"));selected=names.Count-1;}
                    int next=EditorGUILayout.Popup(T("Microphone","マイク"),selected,names.ToArray());if(next!=selected&&next<=devices.Length)voiceDevice=next==0?"":devices[next-1];
                    voiceManual=GUILayout.Toolbar(voiceManual?1:0,new[]{T("Auto (VAD)","自動検出"),T("Manual recording","手動録音")},GUILayout.Height(26))==1;
                }
                if(voiceManual)Notice(T("Record, then select Finish recording and generate. Maximum 30 seconds.","録音を開始し，話し終えたら『録音終了・生成』を押してください．最大30秒です．"));
                else Notice(T("Start the microphone and speak. The Engine detects the end of each utterance automatically.","マイクを開始して話すと，発話終了を自動検出し動作を生成します．"));
                if(!hasMic)Notice(T("Select an available microphone.","利用可能なマイクを選択してください．"),MessageType.Warning);
                if(!voiceActive&&reason!=null)Notice(reason,MessageType.Warning);
                if(connectionState==ConnectionState.Idle||connectionState==ConnectionState.Failure)if(Button(T("Server settings →","サーバ接続設定 →")))Go(Page.Connection);
                if(!voiceActive&&Button(voiceManual?T("Start recording","録音開始"):T("Start microphone","マイク入力を開始"),true,reason==null&&hasMic&&!EditorApplication.isPaused))StartVoice();
                if(voiceActive)
                {
                    if(!voiceMonitor&&voiceManual&&Button(T("Finish recording and generate","録音終了・生成"),true,voiceRecording&&!voiceFinish))voiceFinish=true;
                    if(Button(T("Stop microphone / cancel","マイク停止・中断"),true)){if(voiceMonitor)cancel?.Cancel();else CancelOrStop();}
                }
                Notice(VoiceStateLabel());
                var rect=GUILayoutUtility.GetRect(1,18,GUILayout.ExpandWidth(true));EditorGUI.ProgressBar(rect,Mathf.Clamp01((20*Mathf.Log10(Mathf.Max(voiceLevel,1e-5f))+60)/60),T("Input level","入力レベル"));
                if(!string.IsNullOrEmpty(voiceJob))Notice(voiceJob);
                if(!string.IsNullOrEmpty(voiceError))Notice(voiceError,MessageType.Error);
                if(!string.IsNullOrEmpty(voiceTranscript)){Heading(T("Recognized speech","認識した発話"));EditorGUILayout.LabelField(voiceTranscript,EditorStyles.wordWrappedLabel);}
                if(!string.IsNullOrEmpty(voicePrompt)){Heading(T("Motion command","生成した動作指示"));EditorGUILayout.LabelField(voicePrompt,EditorStyles.wordWrappedLabel);}
                if(vrma!=null&&!voiceActive&&Button(T("Save / replay motion →","生成モーションの保存・再生 →")))Go(Page.Files);
                voiceDetails=EditorGUILayout.Foldout(voiceDetails,T("Microphone settings / tests","マイク詳細設定・テスト"),true);
                if(voiceDetails)
                {
                    Notice(T("No built-in echo cancellation. Use headphones or an OS-processed microphone.","エコーキャンセルは未実装です．ヘッドホンやOS側で処理されたマイクを使用してください．"));
                    using(new EditorGUI.DisabledScope(cancel!=null))
                    {
                        int[] rates={0,48000,44100,16000};string[] labels={T("Auto (Unity audio rate)","自動（Unityの音声周波数）"),"48000 Hz","44100 Hz","16000 Hz"};
                        voiceSampleRate=rates[EditorGUILayout.Popup(T("Capture sample rate","録音周波数"),Math.Max(0,Array.IndexOf(rates,voiceSampleRate)),labels)];
                        if(!voiceManual)voiceThreshold=EditorGUILayout.Slider(T("VAD threshold","発話検出閾値"),voiceThreshold,.1f,.95f);
                    }
                    if(!verifyTls)Notice(T("TLS verification OFF (development only).","TLS検証OFF（開発専用）．"),MessageType.Warning);
                    if(!Application.runInBackground)Notice(T("Run In Background is off. Keep Unity focused while recording.","Run In BackgroundがOFFです．録音中はUnityを前面にしてください．"));
                    if(AudioSettings.outputSampleRate<=0)Notice(T("Check Project Settings > Audio.","Project Settings → Audioを確認してください．"),MessageType.Warning);
                    bool canTest=cancel==null&&Application.isPlaying&&!EditorApplication.isPaused&&hasMic;
                    if(!voiceActive&&Button(T("Test microphone (local only)","マイク入力テスト（ローカルのみ）"),false,canTest))StartMicTest();
                    if(!voiceActive&&Button(T("Record 5 seconds locally","5秒間ローカル録音"),false,canTest))StartLocalRecording();
                    if(!voiceActive&&localMicWav!=null&&Button(T("Save local test WAV…","テスト録音をWAV保存…")))TryAction(()=>{string path=EditorUtility.SaveFilePanel(T("Save local recording","ローカル録音を保存"),"","microphone-test.wav","wav");if(!string.IsNullOrEmpty(path))File.WriteAllBytes(path,localMicWav);});
                    if(!voiceActive&&localMicWav!=null&&Button(T("Discard local recording","テスト録音を消去")))localMicWav=null;
                    if(voiceStats!=null){var v=voiceStats;double seconds=v.CapturedSamples/(double)v.SampleRate;
                        EditorGUILayout.LabelField(T("Capture: ","入力：")+v.Device+" · "+v.SampleRate+" Hz / "+v.Channels+" ch · "+seconds.ToString("F1")+" s",EditorStyles.wordWrappedLabel);
                        EditorGUILayout.LabelField(T("Write position / RMS: ","書込位置 / RMS：")+v.WritePosition+" / "+v.BufferSamples+" · "+(20*Mathf.Log10(Mathf.Max(v.Rms,1e-5f))).ToString("F1")+" dBFS",EditorStyles.wordWrappedLabel);
                        if(v.NetworkActive)EditorGUILayout.LabelField(T("PCM sent: ","送信済み：")+v.SentFrames+T(" frames · waiting: "," フレーム・待機：")+v.QueuedFrames+" / 128",EditorStyles.wordWrappedLabel);
                        if(seconds>=2&&v.Peak<.001f)Notice(T("Input is almost silent. Check the microphone and sample rate.","入力がほぼ無音です．マイクと録音周波数を確認してください．"),MessageType.Warning);
                    }
                }
                generationDetails=EditorGUILayout.Foldout(generationDetails,T("Advanced generation","生成の詳細設定"),true);
                if(generationDetails)DrawGenerationSettings();
            }
        }
        void UpdateVoiceStats(VoiceCaptureStats stats){voiceStats=stats;voiceLevel=stats.Level;}
        void StartMicTest()
        {
            if(cancel!=null||!Application.isPlaying)return;
            voiceMonitor=true;voiceActive=true;voiceState="mic_start";voiceLevel=0;voiceStats=null;voiceError=voiceJob=voiceTranscript=voicePrompt="";SaveSettings();
            Run(T("Microphone test","マイク入力テスト"),async ct=>{
                try{await VoiceInput.MonitorAsync(voiceDevice,UpdateVoiceStats,ct,()=>{voiceState="monitor";Repaint();},voiceSampleRate);}
                catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}
                catch(Exception e){voiceError=e.Message;throw;}
                finally{voiceMonitor=false;voiceActive=false;voiceLevel=0;voiceState="";Repaint();}
            },T("Microphone test finished.","マイク入力テスト終了．"));
        }
        void StartLocalRecording()
        {
            if(cancel!=null||!Application.isPlaying||EditorApplication.isPaused)return;
            localMicWav=null;voiceMonitor=true;voiceActive=true;voiceState="mic_start";voiceLevel=0;voiceStats=null;voiceError=voiceJob="";SaveSettings();
            Run(T("Local recording","ローカル録音"),async ct=>{
                double begin=0;
                try{localMicWav=await VoiceInput.RecordAsync(voiceDevice,()=>EditorApplication.timeSinceStartup-begin>=5,v=>voiceLevel=v,ct,()=>{begin=EditorApplication.timeSinceStartup;voiceState="monitor";Repaint();},UpdateVoiceStats,voiceSampleRate);voiceJob=T("Local recording ready. Save WAV to inspect it; nothing was sent.","ローカル録音完了．WAVを保存して確認できます．サーバへの送信は行っていません．");}
                catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}
                catch(Exception e){voiceError=e.Message;throw;}
                finally{voiceMonitor=false;voiceActive=false;voiceLevel=0;voiceState="";Repaint();}
            },T("Local recording completed.","ローカル録音完了．"));
        }
        void StartVoice()
        {
            if(PlaybackBlockReason()!=null)return;
            voiceMonitor=false;voiceStats=null;voiceActive=true;voiceFinish=false;voiceRecording=false;voiceState="checking";voiceLevel=0;voiceTranscript=voicePrompt=voiceJob=voiceError="";SaveSettings();
            Run(T("Voice control","音声操作"),async ct=>{
                try{
                    Configure();var target=player;var api=target.CreateClient();
                    var session=target.GetComponent<SharedPoseSession>();if(session!=null&&session.mode!=BehaviorMode.Off)session.SetBehavior(BehaviorMode.Off);
                    api.TimeoutSeconds=30;var voiceStatus=await api.VoiceStatusAsync(ct);api.TimeoutSeconds=180;if(voiceStatus.Value<bool?>("configured")!=true)throw new IOException("Engine voice API is not configured (VOICE_ENABLED / ASR / LLM settings)");
                    async Task Process(byte[] audio,CancellationToken token)
                    {
                        token.ThrowIfCancellationRequested();if(target==null||!target.isActiveAndEnabled||!Application.isPlaying)throw new InvalidOperationException("Voice target no longer available");
                        voiceJob=T("Recognizing speech and preparing command…","音声認識・動作指示を解析中…");voiceTranscript=voicePrompt="";Repaint();
                        var plan=await api.PrepareVoiceAsync(audio,inputLanguage,outputLanguage,token);token.ThrowIfCancellationRequested();
                        voiceTranscript=plan.Transcript;voicePrompt=plan.IsMotion?plan.DisplayPrompt:"";
                        if(!plan.IsMotion){voiceJob=T("Not a motion command. No motion generated.","動作指示ではないため生成しません．");Repaint();return;}
                        if(target==null||!target.isActiveAndEnabled||!Application.isPlaying)throw new InvalidOperationException("Voice target no longer available");
                        voiceJob=T("Generating motion…","モーション生成中…");Repaint();
                        // The prepare endpoint returns an English prompt, even for Japanese speech.
                        var request=new GenerationRequest{Input=plan.Prompt,Duration=Mathf.Clamp(plan.Duration,.2f,60),Steps=steps,Model=target.generationModel,LowLatency=target.lowLatency,Language="en",OutputLanguage=outputLanguage};
                        await target.GenerateAndPlayAsync(request,fromCurrentPose:fromPose,ct:token);token.ThrowIfCancellationRequested();
                        vrma=target.LastVrma;previousPlayerVrma=vrma;fileName="voice.vrma";voiceJob=T("Motion generated; playback started.","生成完了・再生を開始しました．");Repaint();
                    }
                    if(voiceManual){voiceState="mic_start";var audio=await VoiceInput.RecordAsync(voiceDevice,()=>voiceFinish||target==null||!target.isActiveAndEnabled||!Application.isPlaying,v=>voiceLevel=v,ct,()=>{voiceState="manual";voiceRecording=true;Repaint();},UpdateVoiceStats,voiceSampleRate);voiceRecording=false;voiceState="processing";voiceLevel=0;await Process(audio,ct);}
                    else await VoiceInput.ListenAsync(api,voiceDevice,voiceThreshold,v=>{voiceState=v;Repaint();},v=>{voiceLevel=v;if(target==null||!target.isActiveAndEnabled||!Application.isPlaying)throw new InvalidOperationException("Voice target no longer available");},Process,ct,UpdateVoiceStats,voiceSampleRate);
                }catch(OperationCanceledException)when(ct.IsCancellationRequested){throw;}
                catch(Exception e){voiceError=e.Message;voiceJob="";throw;}
                finally{if(ct.IsCancellationRequested)voiceJob=T("Stopped / cancelled.","停止・中断しました．");voiceActive=false;voiceRecording=false;voiceLevel=0;voiceState="";Repaint();}
            },T("Voice operation finished.","音声操作が終了しました．"));
        }
    }
}
