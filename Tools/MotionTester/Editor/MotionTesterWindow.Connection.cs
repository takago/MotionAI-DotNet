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
        void ConnectionResult(ConnectionState state,string summary)
        {
            connectionState=state;connectionSummary=summary;Repaint();
        }
        void RecordConnectionResponse(string path,JObject response)
        {
            connectionDetails+=(connectionDetails.Length==0?"":"\n\n")+"GET "+path+"\n"+response.ToString();
        }
        async void RunConnection()
        {
            if(cancel!=null)return;
            var c=new CancellationTokenSource();cancel=c;
            connectionTarget="";connectionDetails="";connectionScroll=Vector2.zero;showConnectionDetails=false;
            modelsVerified=false;
            connectionKind=T("Connection / models","接続確認・モデル一覧");operationName=connectionKind;operationStarted=EditorApplication.timeSinceStartup;operationError=false;streamStatus="";status=T("Connecting...","接続中...");
            connectionDeadline=EditorApplication.timeSinceStartup+35;
            ConnectionResult(ConnectionState.Connecting,T("Connecting...","接続中..."));
            try
            {
                var client=Client();client.TimeoutSeconds=30;
                connectionTarget=client.BaseUrl+"/v1/models";
                Repaint();
                var models=await client.ModelsAsync(c.Token);c.Token.ThrowIfCancellationRequested();
                RecordConnectionResponse(connectionTarget,models);
                if(models["data"] is JArray entries)
                {
                    modelsVerified=true;
                    ConnectionResult(ConnectionState.Success,T("Connected: model list received (", "接続成功：モデル一覧を取得しました（")+entries.Count+T(" models). Engine generation and WebSockets are not tested.","件）．Engineの生成・WebSocket通信は未確認です．"));
                }
                else
                    ConnectionResult(ConnectionState.Failure,T("Endpoint reachable, but response is not a model list.","応答はありますが，モデル一覧の形式ではありません．"));
            }
            catch(OperationCanceledException){if(connectionState!=ConnectionState.Failure)ConnectionResult(ConnectionState.Cancelled,T("Connection check cancelled.","接続確認を中断しました．"));}
            catch(Exception e)
            {
                if(connectionState==ConnectionState.Failure&&c.IsCancellationRequested)return;
                connectionDetails+=(connectionDetails.Length==0?"":"\n\n")+e.Message;
                ConnectionResult(ConnectionState.Failure,T("Connection check failed: ","接続確認失敗：")+(e.Message.Split('\n')[0]));
            }
            finally{if(cancel==c)cancel=null;c.Dispose();SetResult(connectionSummary,connectionState==ConnectionState.Failure);Repaint();}
        }
        async void RunSocketCheck(bool voice)
        {
            if(cancel!=null)return;
            var c=new CancellationTokenSource();cancel=c;connectionTarget="";connectionDetails="";connectionScroll=Vector2.zero;showConnectionDetails=false;
            connectionKind=voice?T("Voice WebSocket","音声WebSocket"):T("Pose WebSocket","姿勢WebSocket");operationName=connectionKind;operationStarted=EditorApplication.timeSinceStartup;operationError=false;streamStatus="";connectionDeadline=EditorApplication.timeSinceStartup+20;
            ConnectionResult(ConnectionState.Connecting,T("Connecting and waiting for ready...","接続・初期化を確認中..."));
            try{
                var api=Client();connectionTarget=(voice?api.VoiceSocketUri():api.PoseSocketUri()).AbsoluteUri;
                var j=await api.CheckWebSocketAsync(voice,c.Token);c.Token.ThrowIfCancellationRequested();
                connectionDetails="TLS verification: "+(verifyTls?"ON":"OFF")+"\n"+j.ToString();
                ConnectionResult(ConnectionState.Success,T("WebSocket ready: connection and initialization succeeded.","WebSocket接続・初期化成功（ready）．"));
            }catch(OperationCanceledException){if(connectionState!=ConnectionState.Failure)ConnectionResult(ConnectionState.Cancelled,T("Connection check cancelled.","接続確認を中断しました．"));}
            catch(Exception e){if(connectionState==ConnectionState.Failure&&c.IsCancellationRequested)return;connectionDetails="TLS verification: "+(verifyTls?"ON":"OFF")+"\n"+e.ToString();if(!string.IsNullOrEmpty(key))connectionDetails=connectionDetails.Replace(key,"[redacted]");ConnectionResult(ConnectionState.Failure,T("WebSocket check failed: ","WebSocket接続確認失敗：")+e.Message);}
            finally{if(cancel==c)cancel=null;c.Dispose();SetResult(connectionSummary,connectionState==ConnectionState.Failure);Repaint();}
        }
        void DrawConnectionResult()
        {
            if(connectionState==ConnectionState.Idle){EditorGUILayout.HelpBox(T("Connection not checked yet.","接続確認はまだ実行されていません．"),MessageType.Info);return;}
            var type=connectionState==ConnectionState.Failure?MessageType.Error:connectionState==ConnectionState.Warning?MessageType.Warning:MessageType.Info;
            using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                if(!string.IsNullOrEmpty(connectionKind))EditorGUILayout.LabelField(connectionKind,EditorStyles.miniBoldLabel);
                if(connectionState==ConnectionState.Success)
                {
                    var style=new GUIStyle(EditorStyles.wordWrappedLabel){fontStyle=FontStyle.Bold};
                    style.normal.textColor=EditorGUIUtility.isProSkin?new Color(.45f,.9f,.5f):new Color(.05f,.4f,.12f);
                    EditorGUILayout.LabelField(connectionSummary,style);
                }
                else EditorGUILayout.HelpBox(connectionSummary,type);
                if(!string.IsNullOrEmpty(connectionTarget))EditorGUILayout.LabelField((connectionTarget.StartsWith("ws",StringComparison.Ordinal)?"WS ":"GET ")+connectionTarget,EditorStyles.wordWrappedLabel);
                if(connectionState==ConnectionState.Connecting&&GUILayout.Button(T("Cancel connection check","接続確認を中断")))cancel?.Cancel();
                if(!string.IsNullOrEmpty(connectionDetails))
                {
                    showConnectionDetails=EditorGUILayout.Foldout(showConnectionDetails,T("Response / error details","応答・エラー詳細"),true);
                    if(showConnectionDetails)
                    {
                        connectionScroll=EditorGUILayout.BeginScrollView(connectionScroll,GUILayout.Height(130));
                        var style=EditorStyles.wordWrappedLabel;
                        var height=style.CalcHeight(new GUIContent(connectionDetails),Mathf.Max(80,EditorGUIUtility.currentViewWidth-65));
                        EditorGUILayout.SelectableLabel(connectionDetails,style,GUILayout.Height(Mathf.Max(110,height)));
                        EditorGUILayout.EndScrollView();
                        if(GUILayout.Button(T("Copy details","詳細をコピー")))EditorGUIUtility.systemCopyBuffer=connectionDetails;
                    }
                }
            }
        }
        void DrawConnection()
        {
            Heading(T("Server connection","サーバ接続"));
            Notice(T("Motion Tester uses the common settings.json by default; temporary overrides apply only here.","標準は共通settings.jsonです．この画面の個別変更はMotion Testerだけに適用されます．"));
            if(Button(T("Open Settings","Settingsを開く")))MotionAISettings.Open();
            if(Button(T("Load common settings.json","共通settings.jsonを読み込む"),false,!TargetLocked&&!Application.isPlaying))LoadCommonConnection(true);
            var oldUrl=url;var oldKey=key;var oldLan=lan;var oldVerify=verifyTls;
            using(new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using(new EditorGUI.DisabledScope(cancel!=null))
                {
                    EditorGUILayout.LabelField("API Base URL (/v1)",EditorStyles.miniLabel);url=EditorGUILayout.TextField(url);
                    try{var resolved=MotionApiClient.NormalizeBaseUrl(url)+"/v1";if(resolved!=url)EditorGUILayout.LabelField(T("Resolved: ","接続先：")+resolved,EditorStyles.wordWrappedLabel);}catch(ArgumentException){Notice(T("Enter a valid HTTP(S) base URL.","有効なHTTP(S) URLを入力してください．"),MessageType.Warning);}
                    if(oldUrl!=url&&!SameOrigin(oldUrl,url)){key="";lan=false;verifyTls=true;}
                    EditorGUILayout.LabelField("Bearer token",EditorStyles.miniLabel);key=EditorGUILayout.PasswordField(key);
                    if(Button(T("Clear token","キーを消去")))key="";
                    if(oldUrl!=url&&!SameOrigin(oldUrl,url))verifyTls=true;
                    securityDetails=EditorGUILayout.Foldout(securityDetails,T("Security settings","通信・セキュリティ設定")+(verifyTls?" (TLS ON)":" (TLS OFF)"),true);
                    if(securityDetails)
                    {
                        lan=EditorGUILayout.ToggleLeft(T("Allow trusted LAN HTTP","信頼できるLANのHTTPを許可"),lan);
                        bool verify=EditorGUILayout.ToggleLeft(T("Verify TLS certificate","TLS証明書を検証する"),verifyTls);
                        if(!verify&&verifyTls)verify=!EditorUtility.DisplayDialog(T("Disable TLS verification?","TLS証明書の検証を無効にしますか？"),T("Development only. The server identity is not verified and your token could be intercepted.","開発・診断専用です．サーバの真正性が確認できず，APIキーを盗まれる危険があります．"),T("Disable verification","検証を無効にする"),T("Keep verification","検証を維持"));
                        verifyTls=verify;
                    }
                    if(!verifyTls)Notice(T("TLS verification is OFF. Development only.","TLS証明書の検証が無効です．開発・診断専用です．"),MessageType.Warning);
                }
                bool changed=oldUrl!=url||oldKey!=key||oldLan!=lan||oldVerify!=verifyTls;
                if(changed){SetResult(T("Connection settings changed; check again.","接続設定を変更しました．再確認してください．"));connectionState=ConnectionState.Idle;modelsVerified=false;connectionDetails="";connectionTarget="";engineDefaults="";if(IsScenePlayer(player)&&Application.isPlaying){player.GetComponent<SharedPoseSession>()?.Disconnect();player.ClearStudioConnection();}}
                if(Button(T("Check connection","接続確認"),true,cancel==null))RunConnection();
                if(securityDetails){
                    if(Button(T("Check voice WebSocket","音声WebSocket確認"),false,cancel==null))RunSocketCheck(true);
                    if(Button(T("Check pose WebSocket","姿勢WebSocket確認"),false,cancel==null))RunSocketCheck(false);
                }
                DrawConnectionResult();
                EditorGUILayout.LabelField(T("URL is saved per project; the token is not saved by Motion Tester.","URLのみプロジェクトごとに保存します．Motion Testerはキーを保存しません．"),EditorStyles.wordWrappedLabel);
            }
            Gap();Heading(T("Engine configuration","Engine設定"));
            if(Button(T("Read Engine defaults","Engine標準設定を取得"),false,cancel==null))Run(T("Reading Engine defaults","標準設定を取得"),async ct=>engineDefaults=(await Client().DefaultsAsync(ct)).ToString(),T("Engine defaults received.","Engine標準設定を取得しました．"));
            if(!string.IsNullOrEmpty(engineDefaults)){EditorGUILayout.SelectableLabel(engineDefaults,EditorStyles.wordWrappedLabel,GUILayout.MinHeight(100),GUILayout.Height(150));if(Button(T("Copy defaults","標準設定をコピー")))EditorGUIUtility.systemCopyBuffer=engineDefaults;}
            Gap();settingsGenerationDetails=EditorGUILayout.Foldout(settingsGenerationDetails,T("Generation settings","生成設定"),true);
            if(settingsGenerationDetails)DrawGenerationSettings();
            playbackDetails=EditorGUILayout.Foldout(playbackDetails,T("Playback settings (speed, movement, blending)","再生設定（速度・移動・ブレンド）"),true);
            if(playbackDetails)DrawPlaybackSettings();
            poseSettingsDetails=EditorGUILayout.Foldout(poseSettingsDetails,T("Pose stream / recognition / diagnostics","姿勢送信・認識・診断の詳細設定"),true);
            if(poseSettingsDetails)DrawPoseSettings();
            if(operationError&&connectionState!=ConnectionState.Failure)Notice(status,MessageType.Error);
        }
    }
}
