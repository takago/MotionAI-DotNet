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
        void ConfigurePose(SharedPoseSession session,bool recognize)
        {
            session.recognize=recognize;session.outputLanguage=outputLanguage;
            session.window=poseWindow;session.hop=poseHop;session.ackTimeout=poseAckTimeout;session.ackWait=poseAckWait;
        }
        void StartBehavior(BehaviorMode requested)
        {
            if(PlaybackBlockReason()!=null||EditorApplication.isPaused)return;
            var target=player;
            string requestedPolicy=requested==BehaviorMode.Autonomous?policy??"":"";
            if(requestedPolicy.Length>2000){SetResult(T("Policy exceeds 2000 characters.","行動指針は2000文字以内にしてください．"),true);return;}
            Run(T("Starting behavior…","自律制御を準備中…"),async ct=>{
                SharedPoseSession session=null;
                try{
                    Configure();target.Stop();
                    session=target.GetComponent<SharedPoseSession>()??target.gameObject.AddComponent<SharedPoseSession>();
                    session.Disconnect();
                    // Play Mode only. Continue pose streaming when the editor loses focus.
                    Application.runInBackground=true;
                    ConfigurePose(session,true);liveRecognition=true;SaveSettings();
                    _=session.ConnectAsync(); // lifetime task completes on disconnect, not on ready
                    double deadline=EditorApplication.timeSinceStartup+25;
                    while(true){
                        ct.ThrowIfCancellationRequested();
                        if(target==null||target!=player||!target.isActiveAndEnabled||!Application.isPlaying||session==null||!session.Running)throw new InvalidOperationException(T("Pose session stopped.","姿勢セッションが停止しました．"));
                        if(EditorApplication.isPaused)throw new InvalidOperationException(T("Unity is paused.","Unityが一時停止しています．"));
                        if(session.Connected&&!session.SupportsBehavior)throw new InvalidOperationException(T("Engine does not support behavior-v2 with recognition. Check the Engine version.","Engineが認識付きBehavior v2に対応していません．Engineのバージョンを確認してください．"));
                        if(session.Connected&&session.IsFresh&&!target.IsBusy)break;
                        if(EditorApplication.timeSinceStartup>=deadline)throw new TimeoutException(T("Could not establish a fresh pose session: ","新しい姿勢ACKを受信できませんでした：")+session.Status);
                        await Task.Delay(50,ct);
                    }
                    ct.ThrowIfCancellationRequested();session.SetBehavior(requested,requestedPolicy);
                }catch{if(session!=null)session.Disconnect();throw;}
            },requested==BehaviorMode.Autonomous?T("Autonomous behavior started.","自律動作を開始しました．"):T("Recovery started.","立位復帰を開始しました．"));
        }
        string FriendlyBehaviorDetail(string detail)
        {
            switch(detail){
                case "already_upright":return T("Already standing. No recovery needed.","既に立っています．復帰動作は不要です．");
                case "posture_uncertain":return T("Waiting for a clearer posture observation.","姿勢を確認しています．");
                case "planned_pause":return T("Planned pause before the next action.","次の動作まで計画的に休止中です．");
                case "no_recognition_result":return T("Waiting for the first recognition result.","最初の姿勢認識結果を待っています．");
                case "awaiting_full_idle_window":return T("Collecting a stationary pose interval.","待機姿勢を認識するために姿勢データを取得中です．");
                case "awaiting_post_transition_window":return T("Checking the pose after the last motion.","動作後の姿勢を確認しています．");
                case "pose_stream_stale":case "state_heartbeat_stale":return T("Pose updates interrupted. Check Unity Play Mode and connection.","姿勢更新が途切れています．Play Modeと接続を確認してください．");
                case "completion_event_overdue":return T("Waiting for playback completion. Stop and restart if it persists.","再生完了を待っています．長く続く場合は停止して再開してください．");
                case "other_motion":case "client_busy":case "engine_playback":return T("Waiting for the current motion to finish.","現在の動作の終了を待っています．");
                default:return "";
            }
        }
        void DrawBehavior(BehaviorMode requested)
        {
            bool autonomous=requested==BehaviorMode.Autonomous;
            var session=IsScenePlayer(player)?player.GetComponent<SharedPoseSession>():null;
            bool running=session!=null&&session.mode!=BehaviorMode.Off;
            Heading(autonomous?T("Move autonomously","自律的に動かす"):T("Return to standing","立位に復帰させる"));
            using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                if(autonomous){
                    EditorGUILayout.LabelField(T("Behavior instruction","行動指針"),EditorStyles.boldLabel);
                    using(new EditorGUI.DisabledScope(cancel!=null||running)){
                        policy=EditorGUILayout.TextArea(policy??"",GUILayout.MinHeight(65));
                        if(Button(T("Reset instruction","行動指針を初期値に戻す"))) {policy=DefaultBehaviorPolicy;SaveSettings();}
                    }
                    Notice(T("The Engine repeatedly recognizes the current pose, plans actions and generates motions. Stop to change the instruction.","現在の姿勢を認識し，行動指針に沿った動作を繰り返し生成します．指針を変更する場合は一度停止してください．"));
                }else Notice(T("Only recovery motions are generated when needed. If the character is already upright it waits. No behavior instruction is used.","立位への復帰が必要な場合だけ動作を生成します．既に立っている場合は待機します．行動指針は使用しません．"));
                var reason=PlaybackBlockReason();
                if(reason!=null&&cancel==null)Notice(reason,MessageType.Warning);
                if(connectionState==ConnectionState.Idle||connectionState==ConnectionState.Failure)if(Button(T("Server settings →","サーバ接続設定 →")))Go(Page.Connection);
                if(Button(autonomous?T("Start autonomous motion","自律動作を開始"):T("Start recovery","立位復帰を開始"),true,reason==null&&!running&&!EditorApplication.isPaused))StartBehavior(requested);
                if(Button(T("Stop","停止"),false,running||cancel!=null||(session!=null&&session.Running)))CancelOrStop();
                if(session!=null&&session.Running){
                    var j=session.BehaviorStatus;string stage=j?.Value<string>("stage")??"",detail=j?.Value<string>("detail")??"";
                    string msg=running?BehaviorStage(stage):T("Connecting / preparing pose stream","姿勢セッションを準備中");
                    if(running){string friendly=FriendlyBehaviorDetail(detail);if(friendly.Length>0)msg+="\n"+friendly;}
                    if(!session.Connected)msg+="\n"+session.Status;
                    Notice(msg);
                    if(!string.IsNullOrEmpty(session.Caption)){Heading(T("Current pose","現在の姿勢"));EditorGUILayout.LabelField(session.Caption,EditorStyles.wordWrappedLabel);}
                    if(j!=null){string p=j.Value<string>("current_prompt")??"";if(p.Length>0){Heading(T("Current action","現在の動作"));EditorGUILayout.LabelField(p,EditorStyles.wordWrappedLabel);}}
                    if(!string.IsNullOrEmpty(session.LastBehaviorError))Notice(session.LastBehaviorError,MessageType.Warning);
                }
                if(IsScenePlayer(player)&&!player.holdLastPose)Notice(T("Hold Last Pose is off. Enable it in Settings for continuous behavior.","最終姿勢を維持がOFFです．動作の連続性のため設定からONにすることを推奨します．"),MessageType.Warning);
                behaviorDetails=EditorGUILayout.Foldout(behaviorDetails,T("Detailed status / diagnostics","詳細状態・診断情報"),true);
                if(behaviorDetails&&session!=null&&session.Connected)DrawBehaviorDiagnostics(session);
            }
        }
        void DrawPoseSettings()
        {
            var session=IsScenePlayer(player)?player.GetComponent<SharedPoseSession>():null;
            bool running=session!=null&&session.Running;
            using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox)){
                Notice(T("Autonomous and recovery modes enable recognition and connect automatically. Manual pose connection is only for diagnostics / recognition.","自律動作・立位復帰は認識付き姿勢セッションを自動接続します．手動接続は診断・認識用です．"));
                using(new EditorGUI.DisabledScope(running||cancel!=null)){
                    liveRecognition=EditorGUILayout.ToggleLeft(T("Enable recognition for manual connection","手動接続でも連続認識を有効にする"),liveRecognition);
                    poseWindow=Mathf.Round(EditorGUILayout.Slider(T("Recognition window (s)","認識ウィンドウ（秒）"),poseWindow,.2f,9.8f)*20)/20;
                    poseHop=Mathf.Round(EditorGUILayout.Slider(T("Recognition hop (s)","認識間隔（秒）"),Mathf.Min(poseHop,poseWindow),.2f,poseWindow)*20)/20;
                    poseAckTimeout=EditorGUILayout.Slider(T("ACK timeout (s)","ACK受信の有効期限（秒）"),poseAckTimeout,.5f,3);
                    poseAckWait=EditorGUILayout.Slider(T("Wait for fresh ACK (s)","新しいACKの待ち時間（秒）"),poseAckWait,0,1);
                    if(Button(T("Reset pose settings","姿勢セッション設定を初期値に戻す"))){poseWindow=4;poseHop=2;poseAckTimeout=1.25f;poseAckWait=.75f;SaveSettings();}
                }
                if(Button(T("Connect manually","姿勢セッションを手動接続"),false,!running&&PlaybackBlockReason()==null&&!EditorApplication.isPaused))TryAction(()=>{Configure();if(session==null)session=player.gameObject.AddComponent<SharedPoseSession>();ConfigurePose(session,liveRecognition);ConnectPose(session);});
                if(running){Notice(session.Status);if(Button(T("Disconnect pose session","姿勢セッションを切断")))session.Disconnect();if(!string.IsNullOrEmpty(session.Caption))Notice(session.Caption);if(session.Connected)DrawBehaviorDiagnostics(session);}
            }
        }
        string BehaviorStage(string stage)
        {
            switch(stage){
                case "recognition":return T("Waiting for motion recognition","姿勢認識待ち");
                case "stale_recognition":return T("Waiting for fresh recognition","新しい姿勢認識待ち");
                case "pose":return T("Waiting for pose data","姿勢データ待ち");
                case "planning":return T("Planning action","行動計画中");
                case "generation":return T("Generating motion","モーション生成中");
                case "prefetch_planning":return T("Planning next action","次の行動を計画中");
                case "prefetch_generation":return T("Generating next motion","次の動作を先読み生成中");
                case "prefetched":return T("Next motion ready","次の動作を準備済み");
                case "reconditioning":return T("Regenerating from actual pose","実際の姿勢に合わせて再生成中");
                case "playback":return T("Playing motion","モーション再生中");
                case "busy":return T("Waiting for current playback","現在の再生・処理の終了待ち");
                case "waiting":return T("Waiting / planned pause","待機中（計画上の休止を含む）");
                default:return string.IsNullOrEmpty(stage)?T("Waiting for Engine status","Engineの状態通知待ち"):stage;
            }
        }
        static string AgeText(double age)=>double.IsInfinity(age)?"—":age.ToString("F3")+" s";
        static JToken AgeJson(double age)=>double.IsInfinity(age)?JValue.CreateNull():new JValue(age);
        void DrawBehaviorDiagnostics(SharedPoseSession session)
        {
            string stage=session.BehaviorStatus?.Value<string>("stage")??"",detail=session.BehaviorStatus?.Value<string>("detail")??"";
            var j=session.BehaviorStatus;

            Heading(T("Autonomous status","自律動作の状態"));
            Notice(BehaviorStage(stage)+(stage.Length>0?"  ("+session.StageAge.ToString("F1")+" s)":"")+(detail.Length>0?"\n"+detail:""));
            if(j!=null){
                foreach(var pair in new[]{("current_prompt",T("Current motion","現在の動作")),("next_prompt",T("Next motion","次の動作")),("goal",T("Goal","目標"))}){
                    string value=j.Value<string>(pair.Item1);if(!string.IsNullOrEmpty(value)){EditorGUILayout.LabelField(pair.Item2,EditorStyles.miniLabel);EditorGUILayout.LabelField(value,EditorStyles.wordWrappedLabel);}}
            }
            EditorGUILayout.LabelField(T("Reconnect attempts","再接続回数"),session.ReconnectCount.ToString());
            EditorGUILayout.LabelField(T("ACK receipt age","ACK受信後の経過時間"),AgeText(session.PoseAckAge));
            EditorGUILayout.LabelField(T("Acknowledged pose age","ACK済み姿勢の経過時間"),AgeText(session.AcknowledgedPoseAge));
            EditorGUILayout.LabelField(T("Capture to ACK latency","姿勢取得からACK受信まで"),AgeText(session.PoseAckTransit));
            EditorGUILayout.LabelField(T("Local capture age","最新の姿勢取得からの時間"),AgeText(session.PoseCaptureAge));
            EditorGUILayout.LabelField(T("Deferred / recovered motions","ACK待機 / 待機後の再生"),$"{session.DeferredMotions} / {session.RecoveredMotions}");
            if(session.WaitingForAck)Notice(T("Motion received; waiting for a fresh ACK: ","モーション受信済み・新しいACKを待機中：")+AgeText(session.AckWaitAge));
            if(!session.IsFresh&&!session.WaitingForAck)Notice(T("No fresh pose acknowledgement. Check pose streaming and Game view focus.","新しい姿勢ACKがありません．姿勢送信とGameビューのフォーカスを確認してください．"),MessageType.Warning);
            EditorGUILayout.LabelField(T("Pose captured / sent / ACK seq","姿勢取得 / 送信 / ACK番号"),$"{session.PoseFramesCaptured} / {session.PoseFramesSent} / {session.LastAcknowledgedSequence}");
            EditorGUILayout.LabelField(T("Motion accepted / finished / rejected","動作受信 / 完了 / 拒否"),$"{session.AcceptedMotions} / {session.FinishedMotions} / {session.RejectedMotions}");
            if(!string.IsNullOrEmpty(session.LastRejection))Notice(T("Last motion rejection: ","直近の動作拒否理由：")+session.LastRejection+" (ACK: "+AgeText(session.LastRejectedAckAge)+", pose: "+AgeText(session.LastRejectedPoseAge)+")",MessageType.Warning);
            if(!string.IsNullOrEmpty(session.LastBehaviorError))Notice(T("Last Engine error: ","直近のEngineエラー：")+session.LastBehaviorError,MessageType.Warning);
            if(session.mode==BehaviorMode.Off&&session.LastModeChange=="manual_motion_or_stop")Notice(T("Autonomy stopped by manual motion or Stop.","手動動作または停止操作で自律動作が解除されました．"));
            var metrics=j?["metrics"] as JObject;
            if(metrics!=null){foreach(var pair in new[]{("recognition_seconds",T("Recognition","認識")),("planning_seconds",T("Planning","計画")),("generation_seconds",T("Generation","生成")),("gap_seconds",T("Inter-motion gap","動作間の待ち時間"))}){var v=metrics.Value<double?>(pair.Item1);if(v.HasValue)EditorGUILayout.LabelField(pair.Item2,v.Value.ToString("F2")+" s");}}
            if(Button(T("Copy behavior diagnostics","自律動作の診断情報をコピー"))){
                var safe=new JObject{["mode"]=session.mode.ToString(),["connection"]=session.Status,["stage"]=stage,["detail"]=detail,["stage_seconds"]=session.StageAge,["pose_ack_age"]=AgeJson(session.PoseAckAge),["acknowledged_pose_age"]=AgeJson(session.AcknowledgedPoseAge),["pose_ack_transit"]=AgeJson(session.PoseAckTransit),["pose_capture_age"]=AgeJson(session.PoseCaptureAge),["ack_timeout"]=session.ackTimeout,["ack_wait"]=session.ackWait,["recognition_window"]=session.window,["recognition_hop"]=session.hop,["waiting_for_ack"]=session.WaitingForAck,["deferred"]=session.DeferredMotions,["recovered"]=session.RecoveredMotions,["last_rejected_ack_age"]=AgeJson(session.LastRejectedAckAge),["last_rejected_pose_age"]=AgeJson(session.LastRejectedPoseAge),["captured"]=session.PoseFramesCaptured,["sent"]=session.PoseFramesSent,["ack_seq"]=session.LastAcknowledgedSequence,["accepted"]=session.AcceptedMotions,["finished"]=session.FinishedMotions,["rejected"]=session.RejectedMotions,["last_rejection"]=session.LastRejection,["last_error"]=session.LastBehaviorError,["last_mode_change"]=session.LastModeChange,["metrics"]=metrics?.DeepClone()??new JObject()};
                EditorGUIUtility.systemCopyBuffer=safe.ToString();
            }
        }
    }
}
