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
    public sealed partial class MotionTesterWindow:EditorWindow
    {
        [SerializeField] MotionPlayer player;[SerializeField] AnimationClip clip;string inputLanguage="auto",outputLanguage="ja",policy="";bool liveRecognition;string url="http://127.0.0.1:28003/v1",prompt="Wave your right hand and then lower it",status="Ready",description="";float duration=4;int steps=4;bool sse,progressive,lan,fromPose=true;byte[] vrma;CancellationTokenSource cancel;bool japanese,verifyTls=true;[NonSerialized] string key="";
        enum ConnectionState { Idle, Connecting, Success, Warning, Failure, Cancelled }
        ConnectionState connectionState;
        bool modelsVerified;
        string connectionSummary="",connectionDetails="",connectionTarget="";
        bool showConnectionDetails;
        enum Page { Motion, Files, Behavior, Connection, Character }
        enum StudioAction { Text, Voice, Autonomous, Recovery }
        StudioAction studioAction;
        const string DefaultBehaviorPolicy="両腕を真上に上げて，体をひねる";
        bool voiceDetails,behaviorDetails,poseSettingsDetails,settingsGenerationDetails;
        [SerializeField] Page page;
        [SerializeField] bool targetDetails, generationDetails, playbackDetails, securityDetails, clipDetails;
        bool operationError;
        string operationName="", streamStatus="", fileName="", connectionKind="", engineDefaults="";
        byte[] previousPlayerVrma;
        double operationStarted,nextRepaint;
        bool continuousOperation;
        Vector2[] pageScroll=new Vector2[5];
        double connectionDeadline;
        Vector2 connectionScroll;
        bool voiceManual,voiceActive,voiceRecording,voiceFinish,voiceMonitor;
        VoiceCaptureStats voiceStats;
        float voiceThreshold=.5f,voiceLevel;
        float poseWindow=4,poseHop=2,poseAckTimeout=1.25f,poseAckWait=.75f;
        int voiceSampleRate;
        byte[] localMicWav;
        string voiceDevice="",voiceState="",voiceJob="",voiceTranscript="",voicePrompt="",voiceError="";
        const string DefaultUrl="http://127.0.0.1:28003/v1";
        string Pref(string name)=>"jp.takago.motionai.studio."+Application.dataPath+"."+name;
        void LoadSettings()
        {
            url=EditorPrefs.GetString(Pref("url"),DefaultUrl);prompt=EditorPrefs.GetString(Pref("prompt"),"Wave your right hand and then lower it");
            inputLanguage=EditorPrefs.GetString(Pref("inputLanguage"),"auto");outputLanguage=EditorPrefs.GetString(Pref("outputLanguage"),"ja");policy=EditorPrefs.GetString(Pref("policy"),DefaultBehaviorPolicy);if(string.IsNullOrWhiteSpace(policy))policy=DefaultBehaviorPolicy;
            duration=Mathf.Clamp(EditorPrefs.GetFloat(Pref("duration"),4),.2f,60);steps=Mathf.Clamp(EditorPrefs.GetInt(Pref("steps"),4),1,10);
            sse=EditorPrefs.GetBool(Pref("sse"),false);progressive=EditorPrefs.GetBool(Pref("progressive"),false);lan=EditorPrefs.GetBool(Pref("lan"),false);fromPose=EditorPrefs.GetBool(Pref("conditionMotionPose"),true);japanese=EditorPrefs.GetBool(Pref("japanese"),Application.systemLanguage==SystemLanguage.Japanese);liveRecognition=EditorPrefs.GetBool(Pref("liveRecognition"),false);
            poseWindow=Mathf.Clamp(EditorPrefs.GetFloat(Pref("poseWindow"),4),.2f,9.8f);poseHop=Mathf.Clamp(EditorPrefs.GetFloat(Pref("poseHop"),2),.2f,poseWindow);poseAckTimeout=Mathf.Clamp(EditorPrefs.GetFloat(Pref("poseAckTimeout"),1.25f),.5f,3);poseAckWait=Mathf.Clamp(EditorPrefs.GetFloat(Pref("poseAckWait"),.75f),0,1);
            verifyTls=EditorPrefs.GetBool(Pref("verifyTls"),true);
            studioAction=(StudioAction)EditorPrefs.GetInt(Pref("studioAction"),0);
            if(!Enum.IsDefined(typeof(StudioAction),studioAction))studioAction=StudioAction.Text;
            if(page==Page.Behavior){page=Page.Motion;studioAction=StudioAction.Autonomous;}voiceManual=EditorPrefs.GetBool(Pref("voiceManual"),false);
            voiceSampleRate=EditorPrefs.GetInt(Pref("voiceSampleRate"),0);voiceDevice=EditorPrefs.GetString(Pref("voiceDevice"),"");voiceThreshold=Mathf.Clamp(EditorPrefs.GetFloat(Pref("voiceThreshold"),.5f),.1f,.95f);
            key="";
        }
        void LoadCommonConnection(bool report)
        {
            try
            {
                var m=UnifiedConnection.ReadMotion();
                if(m==null){if(report)SetResult(T("No settings.json found.","settings.jsonが見つかりません．"),true);return;}
                url=m.BaseUrl;key=m.ApiKey;lan=m.AllowInsecureRemoteHttp;verifyTls=!m.SkipTlsVerification;
                inputLanguage=m.Language;outputLanguage=m.OutputLanguage;sse=m.Stream;
                connectionState=ConnectionState.Idle;modelsVerified=false;connectionDetails="";connectionTarget="";engineDefaults="";
                if(report)SetResult(T("Loaded common settings.","共通設定を読み込みました．"));
            }
            catch(Exception e){if(report)SetResult(T("Settings error: ","設定エラー：")+e.GetType().Name,true);}
        }
        void SaveSettings()
        {
            EditorPrefs.SetString(Pref("url"),url);EditorPrefs.SetString(Pref("prompt"),prompt);EditorPrefs.SetString(Pref("inputLanguage"),inputLanguage);EditorPrefs.SetString(Pref("outputLanguage"),outputLanguage);EditorPrefs.SetString(Pref("policy"),policy);
            EditorPrefs.SetFloat(Pref("duration"),duration);EditorPrefs.SetInt(Pref("steps"),steps);EditorPrefs.SetBool(Pref("sse"),sse);EditorPrefs.SetBool(Pref("progressive"),progressive);EditorPrefs.SetBool(Pref("lan"),lan);EditorPrefs.SetBool(Pref("conditionMotionPose"),fromPose);EditorPrefs.SetBool(Pref("japanese"),japanese);EditorPrefs.SetBool(Pref("liveRecognition"),liveRecognition);
            EditorPrefs.SetFloat(Pref("poseWindow"),poseWindow);EditorPrefs.SetFloat(Pref("poseHop"),poseHop);EditorPrefs.SetFloat(Pref("poseAckTimeout"),poseAckTimeout);EditorPrefs.SetFloat(Pref("poseAckWait"),poseAckWait);
            EditorPrefs.SetBool(Pref("verifyTls"),verifyTls);
            EditorPrefs.SetInt(Pref("studioAction"),(int)studioAction);EditorPrefs.SetBool(Pref("voiceManual"),voiceManual);EditorPrefs.SetInt(Pref("voiceSampleRate"),voiceSampleRate);EditorPrefs.SetString(Pref("voiceDevice"),voiceDevice);EditorPrefs.SetFloat(Pref("voiceThreshold"),voiceThreshold);

        }
        [MenuItem("Window/MotionAI/Motion Tester", false, 20)]
        public static void Open()=>GetWindow<MotionTesterWindow>("Motion Tester");
        void OnEnable(){minSize=new Vector2(380,600);LoadSettings();LoadCommonConnection(false);RestoreSessionMotion();EditorApplication.playModeStateChanged+=PlayModeChanged;EditorApplication.update+=TickPendingRequest;EditorSceneManager.sceneSaved+=SceneSaved;EditorSceneManager.sceneOpened+=SceneOpened;TryAutoSelectTarget();}
        void OnDisable(){localMicWav=null;KeepSessionMotion();SaveSettings();EditorApplication.playModeStateChanged-=PlayModeChanged;EditorApplication.update-=TickPendingRequest;EditorSceneManager.sceneSaved-=SceneSaved;EditorSceneManager.sceneOpened-=SceneOpened;cancel?.Cancel();if(player!=null&&Application.isPlaying){var session=player.GetComponent<SharedPoseSession>();if(session==null||session.mode==BehaviorMode.Off){session?.Disconnect();player.Stop();}}}
        void SceneOpened(UnityEngine.SceneManagement.Scene scene,OpenSceneMode mode){if(!IsScenePlayer(player)){TryAutoSelectTarget();Repaint();}}
        void SceneSaved(UnityEngine.SceneManagement.Scene scene){if(!Application.isPlaying&&IsScenePlayer(player)&&player.gameObject.scene==scene)RememberTarget();}
        void PlayModeChanged(PlayModeStateChange state)
        {
            if(state==PlayModeStateChange.ExitingEditMode&&IsScenePlayer(player))RememberTarget();
            if(state==PlayModeStateChange.ExitingPlayMode||state==PlayModeStateChange.ExitingEditMode){KeepSessionMotion();SaveSettings();cancel?.Cancel();if(voiceActive&&player!=null)player.Stop();}
            if(state==PlayModeStateChange.EnteredPlayMode||state==PlayModeStateChange.EnteredEditMode){TryAutoSelectTarget();Repaint();}
        }
        static bool IsScenePlayer(MotionPlayer candidate)=>candidate!=null&&candidate.gameObject.scene.IsValid()&&candidate.gameObject.scene.isLoaded;
        static MotionPlayer SelectedPlayer()
        {
            var go=Selection.activeGameObject;
            if(go==null)return null;
            var candidate=go.GetComponentInParent<MotionPlayer>(true);
            return IsScenePlayer(candidate)?candidate:null;
        }
        static MotionPlayer[] ScenePlayers()
        {
#if UNITY_6000_4_OR_NEWER
            var players=UnityEngine.Object.FindObjectsByType<MotionPlayer>(FindObjectsInactive.Exclude);
#else
            var players=UnityEngine.Object.FindObjectsByType<MotionPlayer>(FindObjectsInactive.Exclude,FindObjectsSortMode.None);
#endif
            return Array.FindAll(players,IsScenePlayer);
        }
        // Store scene identity, not a transient Unity instance ID. Session fallback
        // supports new/unsaved scene objects across an Edit -> Play -> Edit reload.
        void RememberTarget()
        {
            if(Application.isPlaying)return; // runtime-only objects must not overwrite the edit target
            if(!IsScenePlayer(player)){EditorPrefs.DeleteKey(Pref("targetGlobalId"));SessionState.EraseString(Pref("targetHierarchy"));return;}
            var scene=player.gameObject.scene;
            var id=GlobalObjectId.GetGlobalObjectIdSlow(player);
            if(!string.IsNullOrEmpty(scene.path)&&id.targetObjectId!=0&&id.identifierType!=0)EditorPrefs.SetString(Pref("targetGlobalId"),id.ToString());
            else EditorPrefs.DeleteKey(Pref("targetGlobalId"));
            var hierarchy=new JArray();
            for(var t=player.transform;t!=null;t=t.parent)hierarchy.Insert(0,new JObject{["index"]=t.GetSiblingIndex(),["name"]=t.name});
            SessionState.SetString(Pref("targetHierarchy"),new JObject{["scenePath"]=scene.path,["sceneName"]=scene.name,["hierarchy"]=hierarchy}.ToString(Newtonsoft.Json.Formatting.None));
        }
        void SetTarget(MotionPlayer value,bool remember=true)
        {
            player=IsScenePlayer(value)?value:null;previousPlayerVrma=player!=null?player.LastVrma:null;
            if(remember)RememberTarget();
        }
        MotionPlayer RestoreTarget(out bool remembered)
        {
            string global=EditorPrefs.GetString(Pref("targetGlobalId"),""),fallback=SessionState.GetString(Pref("targetHierarchy"),"");
            remembered=global.Length>0||fallback.Length>0;
            if(GlobalObjectId.TryParse(global,out var id)){
                var candidate=GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as MotionPlayer;
                if(IsScenePlayer(candidate))return candidate;
            }
            if(fallback.Length==0)return null;
            try{
                var j=JObject.Parse(fallback);string path=j.Value<string>("scenePath"),name=j.Value<string>("sceneName");
                UnityEngine.SceneManagement.Scene match=default;int matches=0;
                for(int i=0;i<UnityEngine.SceneManagement.SceneManager.sceneCount;i++){
                    var scene=UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);
                    if(scene.isLoaded&&(string.IsNullOrEmpty(path)?string.IsNullOrEmpty(scene.path)&&scene.name==name:scene.path==path)){match=scene;matches++;}
                }
                if(matches!=1||!(j["hierarchy"] is JArray parts)||parts.Count==0)return null;
                var roots=match.GetRootGameObjects();Transform current=null;
                foreach(var part in parts){int index=part.Value<int>("index");string partName=part.Value<string>("name");if(index<0)return null;
                    if(current==null){var root=Array.Find(roots,g=>g.transform.GetSiblingIndex()==index);if(root==null)return null;current=root.transform;}
                    else {if(index>=current.childCount)return null;current=current.GetChild(index);}
                    if(current.name!=partName)return null;
                }
                var candidate2=current.GetComponent<MotionPlayer>();return IsScenePlayer(candidate2)?candidate2:null;
            }catch(Exception){return null;}
        }
        void TryAutoSelectTarget()
        {
            var restored=RestoreTarget(out bool remembered);
            if(IsScenePlayer(restored)){SetTarget(restored,false);return;}
            if(remembered){SetTarget(null,false);return;} // never silently substitute another character
            if(IsScenePlayer(player)){RememberTarget();return;}
            var selected=SelectedPlayer();
            if(selected==null){var candidates=ScenePlayers();if(candidates.Length==1)selected=candidates[0];}
            if(selected!=null)SetTarget(selected);
        }
        string PlaybackBlockReason()
        {
            if(cancel!=null)return T("Operation running. Use Stop / cancel in the status bar.","処理中です．固定ステータス欄から中断できます．");
            if(!IsScenePlayer(player))return T("No target. Create a test humanoid in Edit Mode or select a scene MotionPlayer above.","対象が未指定です．Edit Modeでテスト人型を作成するか，上でシーン内のMotionPlayerを選択してください．");
            if(!player.isActiveAndEnabled)return T("Target MotionPlayer or its GameObject is disabled.","対象のMotionPlayerまたはGameObjectが無効になっています．");
            var rig=player.GetComponent<HumanoidRig>();
            if(rig==null||!rig.Calibrated)return T("Target is not calibrated. Capture its T-pose in Edit Mode first.","対象のTポーズが未記録です．Edit Modeで記録してください．");
            if(!Application.isPlaying)return T("Enter Play Mode in the Character section.","キャラクター欄からPlay Modeを開始してください．");
            if(EditorApplication.isPaused)return T("Resume Unity Play Mode first.","Unityの一時停止を解除してください．");
            return null;
        }
        void AttachSelectedPlayer()
        {
            var existing=SelectedPlayer();if(existing!=null){SetTarget(existing);SetResult(T("Target: ","対象：")+player.name);return;}
            var go=Selection.activeGameObject;var anim=go!=null?go.GetComponentInParent<Animator>(true):null;
            if(anim==null||!anim.gameObject.scene.IsValid()||!anim.gameObject.scene.isLoaded){SetResult(T("Select a scene GameObject with a Humanoid Animator.","シーン内のHumanoid Animator付きGameObjectを選択してください．"),true);return;}
            if(Application.isPlaying){SetResult(T("Stop Play Mode before adding a MotionPlayer.","MotionPlayerを追加するにはPlay Modeを終了してください．"),true);return;}
            if(anim.avatar==null||!anim.avatar.isValid||!anim.avatar.isHuman){SetResult(T("Animator needs a valid Humanoid Avatar.","Animatorに有効なHumanoid Avatarが必要です．"),true);return;}
            SetTarget(Undo.AddComponent<MotionPlayer>(anim.gameObject));var rig=player.GetComponent<HumanoidRig>();Undo.RecordObject(rig,"Set Animator");rig.animator=anim;EditorUtility.SetDirty(rig);EditorSceneManager.MarkSceneDirty(anim.gameObject.scene);SetResult(T("Target: ","対象：")+player.name);
        }
        // UniVRM / UniGLTF supply imported prefab assets. Keep this optional
        // sample independent of their assemblies and of their package versions.
        string DemoAssetPath(string name)
        {
            var script=AssetDatabase.GetAssetPath(MonoScript.FromScriptableObject(this));
            if(string.IsNullOrEmpty(script))throw new InvalidOperationException(T("Cannot locate Motion Tester assets.","Motion Testerの素材を見つけられません．"));
            return Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(script)),"Models",name).Replace('\\','/');
        }
        static bool HasExtension(string path,string extension)=>string.Equals(Path.GetExtension(path),extension,StringComparison.OrdinalIgnoreCase);
        GameObject InstantiateImportedModel(string path)
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode||TargetLocked)throw new InvalidOperationException(T("Stop Play Mode and active operations first.","Play Modeと実行中の処理を停止してください．"));
            if(PrefabStageUtility.GetCurrentPrefabStage()!=null)throw new InvalidOperationException(T("Exit Prefab Mode and open a scene first.","Prefab Modeを終了し，シーンを開いてください．"));
            var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
            if(!scene.IsValid()||!scene.isLoaded)throw new InvalidOperationException(T("Open a loaded scene first.","シーンを開いてください．"));
            if(string.IsNullOrEmpty(path)||!path.StartsWith("Assets/",StringComparison.Ordinal))throw new InvalidOperationException(T("Select an imported model under Assets in the Project window.","ProjectウィンドウのAssets内にあるインポート済みモデルを選択してください．"));
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if(asset==null)throw new InvalidOperationException(T("No imported model prefab. Install UniVRM (VRM 1.0 / UniGLTF), reimport the asset and check Console.","モデルのPrefabがありません．UniVRM（VRM 1.0 / UniGLTF）を導入し，素材を再インポートしてConsoleを確認してください．"));
            var root=PrefabUtility.InstantiatePrefab(asset,scene) as GameObject;
            if(root==null)throw new InvalidOperationException(T("Could not instantiate the imported model.","インポート済みモデルを配置できませんでした．"));
            return root;
        }
        void PlaceVrm(string path,bool isMilo)
        {
            if(!VrmModels.Valid(AssetDatabase.LoadAssetAtPath<GameObject>(path)))throw new InvalidOperationException(T("Select an imported Humanoid VRM or prefab.","インポート済みHumanoid VRM・Prefabを選択してください．"));
            var root=InstantiateImportedModel(path);
            MotionPlayer target;
            try
            {
                var animator=root.GetComponent<Animator>();
                if(animator==null||animator.avatar==null||!animator.avatar.isValid||!animator.avatar.isHuman)
                    throw new InvalidOperationException(T("Imported VRM needs a valid root Humanoid Animator. Check the UniVRM import settings.","インポートしたVRMのルートに有効なHumanoid Animatorが必要です．UniVRMの設定を確認してください．"));
                animator.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                target=root.GetComponent<MotionPlayer>()??root.AddComponent<MotionPlayer>();
                var rig=target.GetComponent<HumanoidRig>();
                rig.animator=animator;
                // Milo is our VRM 1.0 rest-pose demo. For other models let
                // the user verify +Z and the T-pose before calibration.
                if(isMilo)rig.CaptureTPose();
                if(isMilo&&!rig.Calibrated)throw new InvalidOperationException(T("Milo T-pose calibration failed.","MiloのTポーズ記録に失敗しました．"));
            }
            catch
            {
                UnityEngine.Object.DestroyImmediate(root);
                throw;
            }
            Undo.RegisterCreatedObjectUndo(root,"Place MotionAI VRM");
            EditorSceneManager.MarkSceneDirty(root.scene);
            Selection.activeGameObject=root;
            SetTarget(target);
            SetResult(isMilo?T("Milo placed and calibrated. Save the scene, then enter Play Mode.","Miloを配置しTポーズを記録しました．シーンを保存し，Play Modeを開始してください．"):T("VRM placed. Verify +Z and the T-pose, then capture it.","VRMを配置しました．+Z向きとTポーズを確認し，記録してください．"));
        }
        void PlaceSelectedGltf()
        {
            var path=AssetDatabase.GetAssetPath(Selection.activeObject);
            if(!HasExtension(path,".glb")&&!HasExtension(path,".gltf"))throw new InvalidOperationException(T("Select an imported .glb or .gltf asset in Project.","Projectでインポート済みの.glbまたは.gltfを選択してください．"));
            var root=InstantiateImportedModel(path);
            Undo.RegisterCreatedObjectUndo(root,"Place MotionAI scene model");
            EditorSceneManager.MarkSceneDirty(root.scene);
            Selection.activeGameObject=root;
            SetResult(T("Scene model placed. Move, rotate or scale it with Unity tools.","シーン素材を配置しました．Unityの操作ツールで移動・回転・拡縮できます．"));
        }
        void LoadDemoWave()
        {
            var asset=AssetDatabase.LoadAssetAtPath<TextAsset>(DemoAssetPath("test-wave.bytes"));
            if(asset==null)throw new InvalidOperationException(T("Demo motion missing. Reimport the Motion Tester sample.","デモモーションがありません．Motion Testerを再インポートしてください．"));
            var bytes=asset.bytes;VrmaCodec.Validate(bytes);vrma=bytes;fileName="test-wave.vrma";
            SetResult(T("Demo wave loaded. Enter Play Mode and select Play.","サンプル動作を読み込みました．Play Modeで再生してください．"));
        }
        void TickPendingRequest()
        {
            if(Application.isPlaying||cancel!=null){double now=EditorApplication.timeSinceStartup;if(now>=nextRepaint){nextRepaint=now+.1;Repaint();}}
            if(cancel==null)return;
            // Keep Edit Mode's player loop moving even when Studio is not focused.
            if(!Application.isPlaying)EditorApplication.QueuePlayerLoopUpdate();
            if(connectionState==ConnectionState.Connecting&&EditorApplication.timeSinceStartup>=connectionDeadline){
                connectionDetails+=(connectionDetails.Length==0?"":"\n\n")+connectionTarget+"\nConnection check exceeded its deadline.";
                ConnectionResult(ConnectionState.Failure,T("Connection check timed out.","接続確認がタイムアウトしました．"));
                cancel.Cancel();
            }
        }
        string T(string en,string ja)=>japanese?ja:en;
        MotionApiClient Client()=>new MotionApiClient(url,string.IsNullOrEmpty(key)?Environment.GetEnvironmentVariable("MOTION_API_KEY"):key){AllowInsecureRemoteHttp=lan,VerifyTlsCertificate=verifyTls};
        GenerationRequest Request()=>new GenerationRequest{Input=prompt,Duration=duration,Steps=steps,Language=inputLanguage,OutputLanguage=outputLanguage};
        void Configure(){player.SetStudioConnection(url,string.IsNullOrEmpty(key)?null:key,lan,verifyTls);player.useSse=sse;player.progressivePlayback=progressive;player.inputLanguage=inputLanguage;player.outputLanguage=outputLanguage;player.conditionNextPose=fromPose;}
        void SetResult(string message,bool error=false){status=message;operationError=error;operationName="";Repaint();}
        async void Run(string name,Func<CancellationToken,Task> work,string success,bool continuous=false)
        {
            if(cancel!=null)return;
            var c=new CancellationTokenSource();cancel=c;operationName=name;operationStarted=EditorApplication.timeSinceStartup;
            operationError=false;continuousOperation=continuous;streamStatus="";status=T("Working...","処理中...");Repaint();
            try{await work(c.Token);c.Token.ThrowIfCancellationRequested();SetResult(success);}
            catch(OperationCanceledException){SetResult(T("Cancelled","中断しました．"));}
            catch(Exception e){SetResult(e.Message,true);Debug.LogException(e);}
            finally{if(cancel==c)cancel=null;continuousOperation=false;c.Dispose();Repaint();}
        }
        async void ConnectPose(SharedPoseSession session){try{await session.ConnectAsync();}catch(Exception e){SetResult(e.Message,true);Debug.LogException(e);}}
        void TryAction(Action action){try{action();}catch(Exception e){SetResult(e.Message,true);Debug.LogException(e);}}
        void Save(string ext,string name,Action<string> write){TryAction(()=>{var path=EditorUtility.SaveFilePanel("Save "+ext,"",name,ext);if(!string.IsNullOrEmpty(path)){write(path);SetResult(T("Saved: ","保存しました：")+Path.GetFileName(path));}});}
        static bool SameOrigin(string a,string b)
        {try{return new Uri(MotionApiClient.NormalizeBaseUrl(a)).GetLeftPart(UriPartial.Authority)==new Uri(MotionApiClient.NormalizeBaseUrl(b)).GetLeftPart(UriPartial.Authority);}catch(ArgumentException){return false;}}
        string SessionMotionPath()
        {
            string id=SessionState.GetString(Pref("motionTempId"),"");
            if(!Guid.TryParseExact(id,"N",out _)){id=Guid.NewGuid().ToString("N");SessionState.SetString(Pref("motionTempId"),id);}
            return Path.Combine(Path.GetDirectoryName(Application.dataPath),"Temp","MotionAIStudio-"+id+".vrma");
        }
        void KeepSessionMotion()
        {
            if(vrma==null)return;
            try{string path=SessionMotionPath();Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllBytes(path,vrma);SessionState.SetString(Pref("motionTempName"),fileName??"VRMA");}
            catch(Exception e){Debug.LogWarning("MotionAI temporary motion: "+e.Message);}
        }
        void RestoreSessionMotion()
        {
            if(vrma!=null)return;
            try{string path=SessionMotionPath();if(File.Exists(path)&&new FileInfo(path).Length<=VrmaCodec.MaxBytes){var b=File.ReadAllBytes(path);VrmaCodec.Validate(b);vrma=b;fileName=SessionState.GetString(Pref("motionTempName"),"VRMA");}}
            catch(Exception e){Debug.LogWarning("MotionAI temporary motion: "+e.Message);}
        }
        // Layout: fixed navigation and status, with independent scroll positions per task.
        void Go(Page next){page=next;GUI.FocusControl(null);Repaint();}
        void Heading(string title,string hint=null)
        {
            EditorGUILayout.LabelField(title,EditorStyles.boldLabel);
            if(!string.IsNullOrEmpty(hint))EditorGUILayout.LabelField(hint,EditorStyles.wordWrappedLabel);
        }
        bool Button(string text, bool primary=false, bool enabled=true)
        {
            using(new EditorGUI.DisabledScope(!enabled))
                return GUILayout.Button(text,primary?new GUIStyle(GUI.skin.button){fontStyle=FontStyle.Bold}:GUI.skin.button,GUILayout.Height(primary?32:24));
        }
        void Notice(string text,MessageType type=MessageType.Info)=>EditorGUILayout.HelpBox(text,type);
        void Gap()=>GUILayout.Space(7);
        bool TargetLocked=>cancel!=null||(IsScenePlayer(player)&&Application.isPlaying&&(player.IsBusy||(player.GetComponent<SharedPoseSession>()?.Running??false)));
        HumanoidRig TargetRig=>IsScenePlayer(player)?player.GetComponent<HumanoidRig>():null;
        MotionPlayer observedPlayer;
        void ObserveLatest()
        {
            if(!Application.isPlaying||!IsScenePlayer(player))return;
            if(observedPlayer!=player){observedPlayer=player;previousPlayerVrma=player.LastVrma;return;}
            var latest=player.LastVrma;
            if(latest==null||ReferenceEquals(latest,previousPlayerVrma))return;
            previousPlayerVrma=latest;if(page==Page.Motion||continuousOperation||player.GetComponent<SharedPoseSession>()?.mode==BehaviorMode.Autonomous){vrma=latest;fileName=T("Last motion","最新モーション");}
        }
        void CancelOrStop()
        {
            cancel?.Cancel();
            if(IsScenePlayer(player)&&Application.isPlaying){player.Stop();player.GetComponent<SharedPoseSession>()?.Disconnect();}
            if(cancel==null)SetResult(T("Playback stopped.","再生を停止しました．"));
        }
        void DrawHeader()
        {
            using(new EditorGUILayout.HorizontalScope())
            {
                GUILayout.Label("Motion Tester",EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                GUILayout.Label("0.9.3",EditorStyles.miniLabel);
                if(GUILayout.Button(japanese?"EN":"日本語",EditorStyles.miniButton,GUILayout.Width(55))){japanese=!japanese;SaveSettings();}
            }
            var names=new[]{T("Character","キャラクター"),T("Actions","動作"),T("Files","ファイル"),T("Settings","設定")};
            var pages=new[]{Page.Character,Page.Motion,Page.Files,Page.Connection};
            int index=Math.Max(0,Array.IndexOf(pages,page));var next=pages[GUILayout.Toolbar(index,names,GUILayout.Height(30))];
            if(next!=page)Go(next);
            using(new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
            {
                GUILayout.Label(Application.isPlaying?"Play Mode":"Edit Mode",EditorStyles.miniBoldLabel,GUILayout.Width(75));
                GUILayout.FlexibleSpace();
                var connectionLabel=connectionState==ConnectionState.Connecting?T("Connecting…","接続中…"):connectionState==ConnectionState.Failure?T("Connection error","接続エラー"):modelsVerified?T("Models checked","モデル一覧取得済み"):connectionState==ConnectionState.Warning?T("Check result","接続結果あり"):T("Not checked","接続未確認");
                if(GUILayout.Button(connectionLabel,EditorStyles.miniButton))Go(Page.Connection);
            }
        }
        void DrawFooter()
        {
            using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using(new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label(IsScenePlayer(player)?player.name:T("No target","対象なし"),EditorStyles.miniBoldLabel,GUILayout.ExpandWidth(true));
                    using(new EditorGUI.DisabledScope(cancel==null&&(!Application.isPlaying||!IsScenePlayer(player))))
                        if(GUILayout.Button(T("Stop / cancel","停止・中断"),GUILayout.Width(105),GUILayout.Height(24)))CancelOrStop();
                }
                if(Application.isPlaying&&IsScenePlayer(player))
                {
                    var label=player.IsBuffering?T("Buffering","バッファ待ち"):player.IsGenerating?T("Generating","生成中"):player.IsPlaying?T("Playing","再生中"):T("Idle","待機中");
                    if(continuousOperation)label=T("Continuous · ","連続 · ")+label;
                    var pose=player.GetComponent<SharedPoseSession>();
                    if(pose!=null&&pose.mode!=BehaviorMode.Off){
                        string stage=pose.BehaviorStatus?.Value<string>("stage")??"";
                        label=(pose.mode==BehaviorMode.Autonomous?T("Autonomous · ","自律動作 · "):T("Recovery · ","立位復帰 · "))+BehaviorStage(stage);
                    }
                    if(player.PlaybackDuration>0)
                    {
                        var rect=GUILayoutUtility.GetRect(1,18,GUILayout.ExpandWidth(true));
                        EditorGUI.ProgressBar(rect,Mathf.Clamp01(player.PlaybackTime/player.PlaybackDuration),$"{label}  {player.PlaybackTime:F1} / {player.PlaybackDuration:F1}s  |  {T("Queue","待ち")}: {player.QueuedCount}");
                    }
                    else GUILayout.Label(label,EditorStyles.miniLabel);
                    if(!string.IsNullOrEmpty(player.CurrentPrompt))EditorGUILayout.LabelField(player.CurrentPrompt,EditorStyles.wordWrappedLabel);
                }
                if(voiceActive)EditorGUILayout.LabelField(T("Microphone: ","マイク：")+VoiceStateLabel()+ (string.IsNullOrEmpty(voiceJob)?"":" · "+voiceJob),EditorStyles.wordWrappedLabel);
                if(cancel!=null)
                {
                    string elapsed=(EditorApplication.timeSinceStartup-operationStarted).ToString("F1");
                    EditorGUILayout.LabelField(operationName+"  ·  "+elapsed+"s",EditorStyles.wordWrappedLabel);
                    if(!string.IsNullOrEmpty(streamStatus))EditorGUILayout.LabelField(streamStatus,EditorStyles.wordWrappedLabel);
                }
                else if(status!="Ready"&&!string.IsNullOrEmpty(status))
                {
                    // Keep the fixed footer compact; long messages remain available in a details dialog.
                    var first=status.Split('\n')[0];
                    if(first.Length>110)first=first.Substring(0,110)+"…";
                    using(new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField((operationError?T("Error: ","エラー："):"")+first,EditorStyles.wordWrappedLabel);
                        if(GUILayout.Button(T("Details","詳細"),GUILayout.Width(52)))EditorUtility.DisplayDialog(T("Last operation","直近の処理"),status,"OK");
                    }
                }
            }
        }
        GameObject registeredModel;
        void DrawTarget()
        {
            Heading(T("Prepare a character","キャラクターを準備する"));
            using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using(new EditorGUI.DisabledScope(TargetLocked))
                {
                    EditorGUILayout.LabelField(T("Playback target","再生対象"),EditorStyles.miniLabel);
                    var next=(MotionPlayer)EditorGUILayout.ObjectField(player,typeof(MotionPlayer),true);
                    if(next!=player)SetTarget(next);
                    if(IsScenePlayer(player))EditorGUILayout.LabelField(T("Target remembered in Edit Mode. Save the scene to keep it after restarting Unity.","Edit Modeの再生対象を記憶します．Unity再起動後も使うにはシーンを保存してください．"),EditorStyles.wordWrappedLabel);
                    else if(EditorPrefs.HasKey(Pref("targetGlobalId"))||SessionState.GetString(Pref("targetHierarchy"),"").Length>0){Notice(T("Saved target is not in a loaded scene. Open its scene or select another target.","保存した対象が開いているシーンにありません．シーンを開くか対象を選び直してください．"));if(Button(T("Restore saved target","保存した対象を復元")))TryAutoSelectTarget();}
                    bool canPlace=!EditorApplication.isPlayingOrWillChangePlaymode;
                    if(Button(T("Place Milo (VRM 1.0)","Miloを配置（VRM 1.0）"),!IsScenePlayer(player),canPlace))TryAction(()=>PlaceVrm(SampleScene.DefaultModelPath(),true));
                    if(Button(T("Place selected VRM","選択したVRMを配置"),false,canPlace))TryAction(()=>PlaceVrm(AssetDatabase.GetAssetPath(Selection.activeObject),false));
                    registeredModel=VrmModels.Choose(registeredModel);
                    if(Button(T("Place registered model","登録モデルを配置"),false,canPlace&&registeredModel!=null))TryAction(()=>PlaceVrm(AssetDatabase.GetAssetPath(registeredModel),false));
                    if(Button(T("Place selected GLB / glTF (scene model)","選択したGLB / glTFを配置（シーン素材）"),false,canPlace))TryAction(PlaceSelectedGltf);
                    EditorGUILayout.LabelField(T("VRM / glTF import is provided by UniVRM / UniGLTF (optional, MIT).", "VRM / glTFの読み込み：UniVRM / UniGLTF（任意導入・MIT）"),EditorStyles.wordWrappedLabel);
                    if(Button(T("UniVRM installation and acknowledgments","UniVRMの導入・謝辞")))Application.OpenURL("https://vrm.dev/en/univrm1/install/");
                    if(!IsScenePlayer(player))
                    {
                        if(Button(T("Create test character","テスト用人型を作成"),true,!EditorApplication.isPlayingOrWillChangePlaymode))TryAction(()=>{SetTarget(TestHumanoid.CreateForStudio());SetResult(T("Test character created.","テスト用人型を作成しました．"));});
                        if(Button(T("Use selected character","Hierarchyの選択を使用")))TryAction(AttachSelectedPlayer);
                        Notice(Application.isPlaying?T("Stop Play Mode to create a character, or select an existing MotionPlayer.","人型を作成する場合はPlay Modeを終了してください．既存のMotionPlayerも選択できます．"):T("No character yet. Create a test character or use an imported Humanoid.","対象がありません．テスト用人型を作るか，インポートしたHumanoidを選択してください．"));
                    }
                    targetDetails=EditorGUILayout.Foldout(targetDetails,T("Target setup / T-pose","対象の変更・Tポーズ設定"),true);
                    if(targetDetails)
                    {
                        if(IsScenePlayer(player)&&Button(T("Use selected character","Hierarchyの選択を使用")))TryAction(AttachSelectedPlayer);
                        if(Button(T("Find unique scene target","シーン内の対象を検索")))TryAction(()=>{var selected=SelectedPlayer();var list=ScenePlayers();if(selected!=null)SetTarget(selected);else if(list.Length==1)SetTarget(list[0]);else throw new InvalidOperationException(list.Length==0?T("No active MotionPlayer.","有効なMotionPlayerがありません．"):T("Multiple targets. Select one in Hierarchy.","対象が複数あります．Hierarchyで選択してください．"));});
                        if(IsScenePlayer(player)&&Button(T("Create another test character","別のテスト用人型を作成"),false,!EditorApplication.isPlayingOrWillChangePlaymode))TryAction(()=>{SetTarget(TestHumanoid.CreateForStudio());SetResult(T("Test character created.","テスト用人型を作成しました．"));});
                        if(Button(T("Capture T-pose","現在のTポーズを記録"),false,TargetRig!=null&&!EditorApplication.isPlayingOrWillChangePlaymode))CapturePose();
                    }
                }
                if(TargetRig!=null&&!TargetRig.Calibrated)
                {
                    Notice(T("T-pose is missing. Put the model in a genuine T-pose, facing +Z, before capturing.","Tポーズが未記録です．モデルを+Z向きの正しいTポーズにしてから記録してください．"),MessageType.Warning);
                    if(!targetDetails&&Button(T("Capture T-pose","現在のTポーズを記録"),false,!EditorApplication.isPlayingOrWillChangePlaymode&&!TargetLocked))CapturePose();
                }
                if(TargetLocked)EditorGUILayout.LabelField(T("Stop using the bottom Stop button before changing the target.","対象を変更するには下の停止ボタンを押してください．"),EditorStyles.wordWrappedLabel);
                if(!Application.isPlaying&&IsScenePlayer(player)&&TargetRig!=null&&TargetRig.Calibrated)
                {
                    if(Button(T("Enter Play Mode","Play Modeを開始"),true,cancel==null&&!EditorApplication.isPlayingOrWillChangePlaymode)){SaveSettings();EditorApplication.isPlaying=true;}
                }
                else if(Application.isPlaying&&Button(T("Exit Play Mode","Play Modeを終了"),false,cancel==null))EditorApplication.isPlaying=false;
                if(IsScenePlayer(player)&&TargetRig!=null&&TargetRig.Calibrated&&Button(T("Go to actions →","動作画面へ →"),true))Go(Page.Motion);
            }
        }
        void CapturePose()=>TryAction(()=>{var rig=TargetRig;if(rig==null)return;Undo.RecordObject(rig,"Capture T-pose");rig.CaptureTPose();EditorUtility.SetDirty(rig);EditorSceneManager.MarkSceneDirty(rig.gameObject.scene);SetResult(T("T-pose captured. Save the scene.","Tポーズを記録しました．シーンを保存してください．"));});
        void DrawMotion()
        {
            Heading(T("What do you want to do?","何をしますか？"));
            using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField(T("Character","対象キャラクター"),IsScenePlayer(player)?player.name:T("Not selected","未選択"));
                if(Button(T("Select / prepare character →","キャラクターの選択・準備 →")))Go(Page.Character);
                var block=PlaybackBlockReason();
                if(block!=null&&cancel==null)Notice(block,MessageType.Warning);
                if(!Application.isPlaying&&IsScenePlayer(player)&&TargetRig!=null&&TargetRig.Calibrated&&Button(T("Enter Play Mode","Play Modeを開始"),true,!EditorApplication.isPlayingOrWillChangePlaymode&&cancel==null)){SaveSettings();EditorApplication.isPlaying=true;}
                if(EditorApplication.isPaused&&Application.isPlaying)Notice(T("Unity is paused. Resume using Unity's Pause button.","Unityが一時停止中です．Unityの一時停止を解除してください．"),MessageType.Warning);
            }
            var session=IsScenePlayer(player)?player.GetComponent<SharedPoseSession>():null;
            bool active=session!=null&&session.mode!=BehaviorMode.Off;
            if(active)studioAction=session.mode==BehaviorMode.Autonomous?StudioAction.Autonomous:StudioAction.Recovery;
            using(new EditorGUI.DisabledScope(cancel!=null||active))
            {
                int selected=GUILayout.Toolbar((int)studioAction,new[]{T("Text","テキスト"),T("Voice","音声"),T("Autonomous","自律動作"),T("Recover","立位復帰")},GUILayout.Height(32));
                if(selected!=(int)studioAction){studioAction=(StudioAction)selected;SaveSettings();}
            }
            Gap();
            switch(studioAction)
            {
                case StudioAction.Voice: DrawVoice();break;
                case StudioAction.Autonomous: DrawBehavior(BehaviorMode.Autonomous);break;
                case StudioAction.Recovery: DrawBehavior(BehaviorMode.Recovery);break;
                default: DrawTextMotion();break;
            }
            if(operationError&&!string.IsNullOrEmpty(status))Notice(status,MessageType.Error);
        }
        void DrawTextMotion()
        {
            Heading(T("Move by text","テキストで動かす"),T("Describe the motion and select Generate and play.","動作を文章で指示し，生成・再生します．"));
            using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using(new EditorGUI.DisabledScope(cancel!=null))
                {
                    prompt=EditorGUILayout.TextArea(prompt,GUILayout.MinHeight(64));
                    using(new EditorGUILayout.HorizontalScope())
                    {
                        if(Button(T("Wave","手を振る"))){prompt=T("Wave your right hand, then lower it.","右手を振ってから腕を下ろす．");SaveSettings();}
                        if(Button(T("Bow","お辞儀"))){prompt=T("Bow politely and stand upright.","丁寧にお辞儀してから立ち姿勢に戻る．");SaveSettings();}
                        if(Button(T("Dance","ダンス"))){prompt=T("Dance with rhythmic arm movements.","両腕をリズミカルに動かしながら踊る．");SaveSettings();}
                    }
                    EditorGUILayout.LabelField(T("Duration (seconds)","動作時間（秒）"),EditorStyles.miniLabel);
                    duration=Mathf.Clamp(EditorGUILayout.FloatField(duration),.2f,60);
                }
                string block=PlaybackBlockReason();
                string reason=block??(string.IsNullOrWhiteSpace(prompt)?T("Enter a motion prompt.","モーション指示を入力してください．"):null);
                if(reason!=null)Notice(reason,MessageType.Warning);
                if(connectionState==ConnectionState.Idle||connectionState==ConnectionState.Failure)
                    if(Button(T("Configure / check server connection","サーバ接続を設定・確認")))Go(Page.Connection);
                if(!verifyTls)EditorGUILayout.LabelField(T("TLS verification OFF (development only)","TLS検証OFF（開発専用）"),EditorStyles.wordWrappedLabel);
                if(Button(T("Generate and play","生成して再生"),true,reason==null))Run(T("Generating motion","モーション生成"),async ct=>{Configure();await player.GenerateAndPlayAsync(prompt,duration,steps,fromCurrentPose:fromPose);vrma=player.LastVrma;previousPlayerVrma=vrma;fileName=T("Generated motion","生成モーション");},T("Motion generated; playback started.","生成完了・再生を開始しました．"));
                if(Button(T("Continuous generation","連続生成を開始"),false,reason==null))Run(T("Continuous generation","連続生成"),async ct=>{Configure();await player.StartContinuousAsync(prompt,duration,steps);},T("Continuous generation ended.","連続生成が終了しました．"),true);
                EditorGUILayout.LabelField(T("Continuous: creates new motions repeatedly until stopped.","連続生成：停止するまで新しい動作を生成します．"),EditorStyles.wordWrappedLabel);
                if(vrma!=null&&Button(T("Open motion files →","生成モーションの保存・反復再生 →")))Go(Page.Files);
                generationDetails=EditorGUILayout.Foldout(generationDetails,T("Advanced generation","生成の詳細設定"),true);
                if(generationDetails)DrawGenerationSettings();
            }
        }
        void DrawPoseCondition()
        {
            fromPose=EditorGUILayout.ToggleLeft(T("Generate from current pose","現在の姿勢から生成する"),fromPose);
            EditorGUILayout.LabelField(T("Shared by text, voice and file generation. When enabled, continuous generation uses the previous motion's end pose.","テキスト・音声・ファイル生成で共通です．ONの場合，連続生成では先行モーションの終端姿勢を使います．"),EditorStyles.wordWrappedLabel);
        }
        void DrawGenerationSettings()
        {
            using(new EditorGUI.DisabledScope(cancel!=null))
            {
                DrawPoseCondition();
                steps=EditorGUILayout.IntSlider("Steps",steps,1,10);
                inputLanguage=EditorGUILayout.TextField(T("Input language","入力言語"),inputLanguage);
                outputLanguage=EditorGUILayout.TextField(T("Output language","出力言語"),outputLanguage);
                sse=EditorGUILayout.ToggleLeft(T("Use SSE streaming","SSEストリーミング"),sse);
                using(new EditorGUI.DisabledScope(!sse))progressive=EditorGUILayout.ToggleLeft(T("Progressive playback (experimental)","逐次再生（実験的）"),progressive);
                if(!sse)progressive=false;
            }
        }
        void DrawPlaybackSettings()
        {
            if(!IsScenePlayer(player)){Notice(T("Select a character first.","先に対象を選択してください．"));return;}
            // SerializedObject provides Undo, dirty tracking and prefab overrides in Edit Mode.
            var serialized=new SerializedObject(player);serialized.Update();
            using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                Prop(serialized,"speed",T("Speed","再生速度"));
                Prop(serialized,"crossFadeSeconds",T("Crossfade (seconds)","遷移時間（秒）"));
                Prop(serialized,"weight",T("Blend weight","ブレンド重み"));
                Prop(serialized,"bodyRegion",T("Body region","身体部位"));
                Prop(serialized,"blend",T("Blend mode","ブレンド方式"));
                Prop(serialized,"movement",T("Movement","移動方式"));
                Prop(serialized,"holdLastPose",T("Hold last pose","最終姿勢を維持"));
                Prop(serialized,"prebufferSeconds",T("Prebuffer (seconds)","先読みバッファ（秒）"));
            }
            serialized.ApplyModifiedProperties();
            EditorGUILayout.LabelField(Application.isPlaying?T("Play Mode changes are temporary.","Play Mode中の変更は一時的です．"):T("Save the scene to retain these character settings.","設定を保持するにはシーンを保存してください．"),EditorStyles.wordWrappedLabel);
        }
        static void Prop(SerializedObject obj,string name,string label){var prop=obj.FindProperty(name);if(prop!=null)EditorGUILayout.PropertyField(prop,new GUIContent(label));}
        void LoadVrma(string path)
        {
            if(new FileInfo(path).Length>VrmaCodec.MaxBytes)throw new IOException("VRMA too large");
            var bytes=File.ReadAllBytes(path);VrmaCodec.Validate(bytes);vrma=bytes;fileName=Path.GetFileName(path);SetResult(T("Loaded: ","読み込みました：")+fileName);
        }
        void DrawFiles()
        {
            Heading(T("Motion files","モーションファイル"),T("Generate, load, replay, recognize or export a VRMA.","VRMAの生成・読み込み・再生・認識・書き出しを行います．"));
            using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using(new EditorGUI.DisabledScope(cancel!=null))
                {
                    if(Button(T("Open VRMA…","VRMAを開く…"),true))TryAction(()=>{var path=EditorUtility.OpenFilePanel("VRMA","","vrma");if(!string.IsNullOrEmpty(path))LoadVrma(path);});
                    if(Button(T("Load demo wave (offline)","サンプル動作を読み込む（オフライン）")))TryAction(LoadDemoWave);
                    if(Button(T("Use latest generated motion","最新の生成モーションを使用"),false,IsScenePlayer(player)&&player.LastVrma!=null)){vrma=player.LastVrma;previousPlayerVrma=vrma;fileName=T("Last motion","最新モーション");SetResult(T("Latest motion selected.","最新モーションを選択しました．"));}
                }
                if(vrma!=null)EditorGUILayout.LabelField((string.IsNullOrEmpty(fileName)?"VRMA":fileName)+$"  ({vrma.Length/1024f:F1} KiB)",EditorStyles.wordWrappedLabel);
                else Notice(T("No VRMA loaded.","VRMAが読み込まれていません．"));
                var reason=PlaybackBlockReason();
                if(vrma!=null&&reason!=null){Notice(reason,MessageType.Warning);if(Button(T("Set up playback target","再生対象を設定")))Go(Page.Character);}
                using(new EditorGUILayout.HorizontalScope())
                {
                    if(Button(T("Play","再生"),true,vrma!=null&&reason==null))TryAction(()=>{player.PlayVrma(vrma);previousPlayerVrma=vrma;SetResult(T("Playback started.","再生を開始しました．"));});
                    if(Button(T("Loop","反復再生"),false,vrma!=null&&reason==null))TryAction(()=>{player.PlayVrma(vrma,true);previousPlayerVrma=vrma;SetResult(T("Loop playback started.","反復再生を開始しました．"));});
                }
                if(Button(T("Save VRMA…","VRMAを保存…"),false,vrma!=null&&cancel==null))Save("vrma","motion",p=>File.WriteAllBytes(p,vrma));
                if(Button(T("Recognize motion","モーションを認識"),false,vrma!=null&&cancel==null))Run(T("Recognizing motion","モーション認識"),async ct=>{var j=await Client().DescribeAsync(vrma,ct:ct,outputLanguage:outputLanguage);description=j.Value<string>("text")??j.ToString();},T("Recognition completed.","認識が完了しました．"));
                if(!string.IsNullOrEmpty(description)){EditorGUILayout.LabelField(T("Recognition result","認識結果"),EditorStyles.boldLabel);EditorGUILayout.SelectableLabel(description,EditorStyles.wordWrappedLabel,GUILayout.MinHeight(48),GUILayout.Height(Mathf.Clamp(EditorStyles.wordWrappedLabel.CalcHeight(new GUIContent(description),Mathf.Max(100,position.width-45)),48,180)));if(Button(T("Copy recognition result","認識結果をコピー")))EditorGUIUtility.systemCopyBuffer=description;}
            }
            Gap();Heading(T("Generate without playback","再生せずに生成"));
            using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using(new EditorGUI.DisabledScope(cancel!=null))
                {
                    prompt=EditorGUILayout.TextArea(prompt,GUILayout.MinHeight(50));
                    duration=Mathf.Clamp(EditorGUILayout.FloatField(T("Duration (seconds)","動作時間（秒）"),duration),.2f,60);
                    DrawPoseCondition();
                    if(fromPose&&(TargetRig==null||!TargetRig.Calibrated))Notice(T("No calibrated target: file generation will use no pose condition.","記録済みの対象がないため，ファイル生成では姿勢条件を使用しません．"),MessageType.Warning);
                    if(Button(T("Generate VRMA","VRMAを生成"),true,!string.IsNullOrWhiteSpace(prompt)))Run(T("Generating VRMA","VRMA生成"),async ct=>{var r=Request();var rig=TargetRig;if(fromPose&&rig!=null&&rig.Calibrated)r.InitialPose=rig.CapturePose();var b=sse?await Client().GenerateStreamAsync(r,j=>{streamStatus=j.Value<string>("type")??"stream";Repaint();},ct):await Client().GenerateAsync(r,ct);VrmaCodec.Validate(b);vrma=b;fileName=T("Generated motion","生成モーション");},T("VRMA generated. Ready to save or play.","VRMAを生成しました．保存・再生できます．"));
                    if(Button(T("Generate from WAV audio…","WAV音声から生成…")))TryAction(()=>{var path=EditorUtility.OpenFilePanel("Audio file","","wav");if(!string.IsNullOrEmpty(path))Run(T("Generating from audio","音声から生成"),async ct=>{if(new FileInfo(path).Length>16*1024*1024)throw new IOException("Audio exceeds 16 MiB");var rig=TargetRig;Pose initial=fromPose&&rig!=null&&rig.Calibrated?rig.CapturePose():null;var b=await Client().GenerateVoiceAsync(File.ReadAllBytes(path),Path.GetFileName(path),steps,inputLanguage,outputLanguage,initialPose:initial,ct:ct);VrmaCodec.Validate(b);vrma=b;fileName=Path.GetFileNameWithoutExtension(path)+".vrma";},T("Audio motion generated.","音声モーションを生成しました．"));});
                    if(Button(T("Generation settings →","生成設定を開く"))){settingsGenerationDetails=true;Go(Page.Connection);}
                }
            }
            Gap();clipDetails=EditorGUILayout.Foldout(clipDetails,T("AnimationClip conversion","AnimationClip変換"),true);
            if(clipDetails)
            {
                var rig=TargetRig;bool canConvert=rig!=null&&rig.Calibrated&&!EditorApplication.isPlayingOrWillChangePlaymode&&cancel==null;
                Notice(T("Requires a calibrated target in Edit Mode. Exported .anim uses target-specific Transform curves, not Humanoid muscle curves.","Edit ModeでTポーズ記録済みの対象が必要です．.animは対象専用Transformカーブであり，Humanoid Muscle形式ではありません．"));
                if(Button(T("Export target-specific .anim…","対象専用 .anim を保存…"),false,canConvert&&vrma!=null))TryAction(()=>{var path=EditorUtility.SaveFilePanelInProject("Save AnimationClip","motion","anim","Save target-specific transform clip");if(!string.IsNullOrEmpty(path)){var a=MotionClipTools.ToTransformClip(VrmaCodec.Read(vrma),rig);AssetDatabase.CreateAsset(a,AssetDatabase.GenerateUniqueAssetPath(path));AssetDatabase.SaveAssets();SetResult(T("AnimationClip saved.","AnimationClipを保存しました．"));}});
                clip=(AnimationClip)EditorGUILayout.ObjectField("AnimationClip",clip,typeof(AnimationClip),false);
                if(Button(T("Convert clip to VRMA (experimental)","Clip → VRMA（実験的）"),false,canConvert&&clip!=null))TryAction(()=>{vrma=MotionClipTools.ToVrma(clip,rig);fileName=clip.name+".vrma";SetResult(T("Converted. Save VRMA above.","変換しました．上のVRMA保存を押してください．"));});
            }
            if(operationError)Notice(status,MessageType.Error);
        }
        // FullDemo task-oriented UI revision 1
        void OnGUI()
        {
            ObserveLatest();EditorGUI.BeginChangeCheck();
            DrawHeader();
            var drawnPage=page;
            pageScroll[(int)drawnPage]=EditorGUILayout.BeginScrollView(pageScroll[(int)drawnPage],GUILayout.ExpandHeight(true));
            switch(drawnPage){case Page.Character:DrawTarget();break;case Page.Motion:case Page.Behavior:DrawMotion();break;case Page.Files:DrawFiles();break;case Page.Connection:DrawConnection();break;}
            EditorGUILayout.EndScrollView();
            DrawFooter();
            if(EditorGUI.EndChangeCheck())SaveSettings();
        }
    }
}
