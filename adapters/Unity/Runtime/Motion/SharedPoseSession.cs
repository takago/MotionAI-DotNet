using System;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using UnityEngine;
using Core=MotionAI.DotNet;

namespace MotionAI
{
    public enum BehaviorMode { Off, Recovery, Autonomous }
    [DefaultExecutionOrder(11000),DisallowMultipleComponent,RequireComponent(typeof(MotionPlayer))]
    public sealed class SharedPoseSession : MonoBehaviour
    {
        [Range(5,60)] public int sampleHz=20;
        public bool recognize;
        [Range(.2f,9.8f)] public float window=4,hop=2;
        [Range(.5f,3f)] public float ackTimeout=1.25f;
        [Range(0,1f)] public float ackWait=.75f;
        public string recognitionModel="mg-motionllm-m2t",outputLanguage="ja";
        Core.RecoveringSession session;
        Core.BehaviorSession Behavior=>session?.Behavior;
        Core.EngineSocket Socket=>session?.Socket;
        MotionPlayer player; HumanoidRig activeRig; Animator activeAnimator; Avatar activeAvatar;
        int calibrationRevision; Vector3 origin; Quaternion basis; bool ownsMotion,sessionRecognizes;
        TaskCompletionSource<bool> lifetime;
        public BehaviorMode mode=>session?.Mode=="autonomous"?BehaviorMode.Autonomous:session?.Mode=="recovery"?BehaviorMode.Recovery:BehaviorMode.Off;
        public string Policy {get;private set;}="";
        public string SessionId=>Connected?Socket.SessionId:null;
        public string Status {get;private set;}="Disconnected";
        public string Caption=>session?.Caption??"";
        public JObject BehaviorStatus=>Behavior?.BehaviorStatus is System.Text.Json.JsonElement j?JObject.Parse(j.GetRawText()):null;
        public bool Connected=>Socket?.Ready==true&&!Socket.Completion.IsCompleted;
        public bool Running=>session!=null;
        internal bool LocalMotionReserved {get;set;}
        public bool SupportsBehavior=>Socket?.SupportsBehavior==true;
        public bool IsFresh=>Socket?.Fresh==true;
        public double PoseAckAge=>Socket?.AckAge??double.PositiveInfinity;
        public double AcknowledgedPoseAge=>Socket?.AckSampleAge??double.PositiveInfinity;
        public double PoseCaptureAge=>Socket?.CaptureAge??double.PositiveInfinity;
        public double PoseAckTransit=>Socket?.AckTransit??double.PositiveInfinity;
        public long PoseFramesCaptured=>session?.Sequence??0;
        public long PoseFramesSent=>Socket?.SentCount??0;
        public long LastAcknowledgedSequence=>Socket?.LastAcknowledgedSequence??-1;
        public int AcceptedMotions=>Behavior?.Accepted??0;
        public int FinishedMotions=>Behavior?.Finished??0;
        public int RejectedMotions=>Behavior?.Rejected??0;
        public int DeferredMotions=>Behavior?.Deferred??0;
        public int RecoveredMotions=>Behavior?.Recovered??0;
        public bool WaitingForAck=>Behavior?.WaitingForAck==true;
        public double AckWaitAge=>Behavior?.PendingAge??0;
        public double LastRejectedAckAge=>Behavior?.LastRejectedAckAge??double.PositiveInfinity;
        public double LastRejectedPoseAge=>Behavior?.LastRejectedPoseAge??double.PositiveInfinity;
        public string LastRejection=>Behavior?.LastRejection??"";
        public string LastBehaviorError=>Behavior?.LastError??"";
        public string LastModeChange {get;private set;}="";
        public double StageAge=>Behavior?.StageAge??0;
        public int ReconnectCount=>session?.ReconnectCount??0;
        public event Action<JObject> Message;
        public event Action<string> Failed;
        void Awake(){player=GetComponent<MotionPlayer>();player.ManualMotionRequested+=Manual;player.PlaybackFinished+=Finished;}
        void OnDisable()=>Disconnect();
        void OnDestroy(){Disconnect();if(player!=null){player.ManualMotionRequested-=Manual;player.PlaybackFinished-=Finished;}}
        void Finished()
        {
            if(!ownsMotion)return;
            ownsMotion=false;var current=session;var clip=current?.Active;
            if(clip!=null&&!current.ConfirmFinished(clip)&&ReferenceEquals(current.Active,clip))current.RejectActive("completion_without_start");
        }
        void StopOwned(){if(!ownsMotion)return;ownsMotion=false;player.StopEngineMotion();}
        void Manual(){if(session==null)return;session.Interrupt();ownsMotion=false;Policy="";LastModeChange="manual_motion_or_stop";}
        public void SetBehavior(BehaviorMode value,string policy="")
        {
            if(session==null)throw new InvalidOperationException("Connect pose session first");
            if(value!=BehaviorMode.Off&&(!IsFresh||!SupportsBehavior||!sessionRecognizes))throw new InvalidOperationException("Connect with recognition enabled and wait for fresh ACK");
            if((policy??"").Length>2000)throw new ArgumentException("Behavior policy exceeds 2000 characters");
            session.SetMode(value.ToString().ToLowerInvariant(),policy??"");StopOwned();Policy=policy??"";LastModeChange="explicit_mode_change";
        }
        public Task ConnectAsync()
        {
            if(Running)throw new InvalidOperationException("Session already running");
            if(player==null)player=GetComponent<MotionPlayer>();activeRig=player.GetComponent<HumanoidRig>();
            if(activeRig==null||!activeRig.Calibrated)throw new InvalidOperationException("Capture T-pose first");
            activeAnimator=activeRig.animator;activeAvatar=activeAnimator.avatar;calibrationRevision=activeRig.CalibrationRevision;
            origin=activeRig.Root.position;basis=activeRig.Root.rotation;sessionRecognizes=recognize;
            var api=player.CreateClient();api.PoseSocketUri(); // validate URL and LAN policy synchronously
            double w=Math.Max(.2,Math.Min(9.8,Math.Round(window*20.0)/20.0)), h=Math.Max(.2,Math.Min(w,Math.Round(hop*20.0)/20.0));
            var rec=recognitionModel;var output=outputLanguage;var timeout=Math.Max(.5,Math.Min(3,ackTimeout));
            session=new Core.RecoveringSession(()=>api.CreatePoseSocket(sessionRecognizes,rec,output,w,h,timeout),sessionRecognizes,sampleHz,ackWait);
            session.Message+=j=>Message?.Invoke(JObject.Parse(j.GetRawText()));
            lifetime=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            Policy=LastModeChange="";Status="Connecting";return lifetime.Task;
        }
        public void Disconnect()
        {
            var old=session;session=null;old?.Dispose();StopOwned();Policy="";Status="Disconnected";
            var t=lifetime;lifetime=null;t?.TrySetResult(true);
        }
        void LateUpdate()
        {
            if(session==null)return;
            try
            {
                if(activeRig==null||activeRig.CalibrationRevision!=calibrationRevision||activeAnimator==null||activeRig.animator!=activeAnimator||activeAnimator.avatar!=activeAvatar){Disconnect();Status="Avatar changed; reconnect pose session";return;}
                var current=session;
                var clip=current.Poll(player.IsBusy||LocalMotionReserved);
                if(session!=current)return;
                if(current.TakePlaybackInterrupted())StopOwned();
                if(clip!=null)
                {
                    try
                    {
                        ownsMotion=true;player.PlayEngineClip(clip.Clip,clip.Bytes,clip.Prompt);
                        if(!ownsMotion||!current.ConfirmStarted(clip))StopOwned();
                    }
                    catch(Exception e){current.RejectActive("playback: "+e.Message);StopOwned();Failed?.Invoke(e.Message);}
                }
                current.Publish((seq,t)=>activeRig.CaptureWireFrame(seq,t,origin,basis),player.IsBusy||LocalMotionReserved);
                Status=current.ConnectionStatus;
            }
            catch(Exception e){Disconnect();Status="Error: "+e.Message;Failed?.Invoke(Status);}
        }
        internal static double NextSampleDeadline(double due,double now,double interval)=>Core.PoseTiming.NextSampleDeadline(due,now,interval);
        internal static bool Fresh(double now,double receipt,double sample,double capture,double timeout)=>Core.PoseTiming.Fresh(now,receipt,sample,capture,timeout);
        internal static int PendingDecision(bool fresh,double now,double received,double deadline,bool wasDeferred)=>Core.PoseTiming.PendingDecision(fresh,now,received,deadline,wasDeferred);
    }
}
