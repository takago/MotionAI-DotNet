using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEditor;
using UnityEngine;
using MotionAI.Core.Avatar;
using VoiceEngine.Core.Realtime;
using MotionAI;
using EngineSettings = MotionAI.Core.EngineConnectionSettings;

namespace MotionAI.Unity.Editor
{
    public sealed class MotionAISettings : EditorWindow
    {
        static string ProjectRoot => UnifiedConnection.ProjectRoot;
        public static string EffectivePath => UnifiedConnection.SettingsPath;
        public static bool EnvironmentOverride => !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("MOTIONAI_SETTINGS"));
        public static void SelectPath(string path) { if(!EnvironmentOverride) EditorPrefs.SetString(UnifiedConnection.PreferenceKey,Path.GetFullPath(path)); }
        int tab;
        bool advanced;
        System.Threading.CancellationTokenSource test;
        JObject document;
        string loadedPath, loadedText, status = "";
        bool changed;
        Vector2 scroll;
        bool Ja => Application.systemLanguage == SystemLanguage.Japanese;
        string T(string en,string ja) => Ja ? ja : en;
        [MenuItem("Window/MotionAI/Settings", false, 1)]
        public static void Open() => GetWindow<MotionAISettings>("Settings");
        void OnEnable() { minSize = new Vector2(420,420); Reload(); }
        void OnDisable() { test?.Cancel(); document = null; loadedText = null; }
        // Never persist private values in EditorPrefs, assets or window serialization.
        static JObject Section(JObject obj,string name) => obj.GetValue(name,StringComparison.OrdinalIgnoreCase) as JObject;
        static string Value(JObject obj,string name,string fallback="") => (string)obj.GetValue(name,StringComparison.OrdinalIgnoreCase) ?? fallback;
        void Put(JObject obj,string name,JToken value)
        {
            var p = obj.Properties().FirstOrDefault(x=>string.Equals(x.Name,name,StringComparison.OrdinalIgnoreCase));
            if (p != null) { if (JToken.DeepEquals(p.Value,value)) return; p.Value=value; }
            else obj[name]=value;
            changed=true;
        }
        void Text(JObject obj,string name,string label,string fallback="",bool secret=false)
        {
            var old = Value(obj,name,fallback);
            var next = secret ? EditorGUILayout.PasswordField(label,old) : EditorGUILayout.TextField(label,old);
            if (next!=old) Put(obj,name,new JValue(next));
        }
        bool Discard() => !changed || EditorUtility.DisplayDialog("Settings",T("Discard unsaved edits?","未保存の変更を破棄しますか？"),T("Discard","破棄"),T("Cancel","キャンセル"));
        // Normalize the editable document without writing private settings until Save.
        static void NormalizeChat(JObject chat)
        {
            string apiName=RealtimeSettingsConverter.ApiSection, clientName=RealtimeSettingsConverter.ClientSection;
            JObject Move(string section,string[] fields)
            {
                var existing=chat.GetValue(section,StringComparison.OrdinalIgnoreCase);
                if(existing!=null && !(existing is JObject))throw new FormatException("Invalid chat section");
                var group=existing as JObject ?? new JObject();
                foreach(var field in fields)
                {
                    var old=chat.Properties().FirstOrDefault(x=>string.Equals(x.Name,field,StringComparison.OrdinalIgnoreCase));
                    if(old==null)continue;
                    if(group.GetValue(field,StringComparison.OrdinalIgnoreCase)==null)group[field]=old.Value.DeepClone();
                    old.Remove();
                }
                if(existing==null)chat[section]=group;
                return group;
            }
            var api=Move(apiName,new[]{"url","model","apiKey","voice","instructions","vadThreshold","prefixPaddingMs","silenceDurationMs","gatewayExtensions","speechStartMs","transcriptionLanguage","transcriptionModel"});
            // The legacy Gateway mode ignored the saved STT model. Keep the server default.
            var legacy=api.GetValue("gatewayExtensions",StringComparison.OrdinalIgnoreCase);
            bool legacyGateway=legacy!=null && legacy.Type==JTokenType.Boolean && (bool)legacy;
            foreach(var old in api.Properties().Where(x=>string.Equals(x.Name,"gatewayExtensions",StringComparison.OrdinalIgnoreCase)||string.Equals(x.Name,"speechStartMs",StringComparison.OrdinalIgnoreCase)||(legacyGateway&&string.Equals(x.Name,"transcriptionModel",StringComparison.OrdinalIgnoreCase))).ToArray())old.Remove();
            var client=Move(clientName,new[]{"aecAutoTune","aecRecordWav","aecHoldAdaptationOnDoubleTalk","aecNearEndVadEnabled","aecNearEndVadSensitivity","aecLogEvents","aecOnsetLookaheadMs","playbackBufferSeconds","aecTaps","aecMaxDelayMs","allowInsecureRemoteWs","skipTlsVerification","responseTimeoutSeconds","audioMode"});
            foreach(var old in client.Properties().Where(x=>string.Equals(x.Name,"aecAutoCalibration",StringComparison.OrdinalIgnoreCase)).ToArray())old.Remove();
            foreach(var old in chat.Properties().Where(x=>string.Equals(x.Name,"aecAutoCalibration",StringComparison.OrdinalIgnoreCase)).ToArray())old.Remove();
            if(client.GetValue("audioMode",StringComparison.OrdinalIgnoreCase)==null)
            {
                bool half=(bool?)chat.GetValue("halfDuplex",StringComparison.OrdinalIgnoreCase)??false;
                bool aec=(bool?)chat.GetValue("aecEnabled",StringComparison.OrdinalIgnoreCase)??true;
                client["audioMode"]=half?"halfDuplex":aec?"aecFullDuplex":"fullDuplex";
            }
            foreach(var old in chat.Properties().Where(x=>string.Equals(x.Name,"halfDuplex",StringComparison.OrdinalIgnoreCase)||string.Equals(x.Name,"aecEnabled",StringComparison.OrdinalIgnoreCase)).ToArray())old.Remove();
        }
        void Reload()
        {
            document=null; loadedPath=null; loadedText=null; changed=false;
            try
            {
                loadedPath=EffectivePath;
                if (!File.Exists(loadedPath)) { status=T("Select or create a private settings.json.","非公開のsettings.jsonを選択または作成してください．");return; }
                if (new FileInfo(loadedPath).Length>65536) throw new FormatException();
                loadedText=File.ReadAllText(loadedPath); document=JObject.Parse(loadedText,new JsonLoadSettings{DuplicatePropertyNameHandling=DuplicatePropertyNameHandling.Error});
                if (Section(document,"motion")==null || Section(document,"chat")==null) throw new FormatException();
                var original=(JObject)document.DeepClone(); NormalizeChat(Section(document,"chat")); changed=!JToken.DeepEquals(original,document);
                status=T("Configuration loaded. No network request was made.","設定を読み込みました．ネットワーク通信は行っていません．");
            }
            catch(Exception e){document=null;status=T("Cannot load configuration: ","設定を読み込めません：")+e.GetType().Name;}
        }
        void Choose()
        {
            if (!Discard()) return;
            var file=EditorUtility.OpenFilePanel("settings.json",ProjectRoot,"json");
            if (!string.IsNullOrEmpty(file)) { SelectPath(file); Reload(); }
        }
        void NewFile()
        {
            if (!Discard()) return;
            var path=EditorUtility.SaveFilePanel(T("Create private settings.json","非公開のsettings.jsonを作成"),Environment.GetFolderPath(Environment.SpecialFolder.Personal),"settings","json");
            if (string.IsNullOrEmpty(path)) return;
            if (File.Exists(path)) { status=T("Choose a new file; existing files are not overwritten here.","新しいファイル名を選択してください．");return; }
            SelectPath(path); loadedPath=EffectivePath; loadedText=null;
            var p=MotionAI.MotionConnectionSettings.Load();
            document=new JObject {
                ["motion"]=new JObject{["baseUrl"]=p!=null?p.baseUrl:"http://127.0.0.1:28003/v1",["apiKey"]="",["language"]="auto",["outputLanguage"]="ja",["stream"]=true},
                ["chat"]=new JObject{["url"]="wss://localhost:18765/v1/realtime",["model"]="",["apiKey"]="",["voice"]="",["instructions"]="日本語で自然に短く応答してください．",["transcriptionModel"]="",["transcriptionLanguage"]="ja"}
            }; NormalizeChat(Section(document,"chat")); changed=true; status=T("New configuration; edit and save explicitly.","新規設定です．編集してから保存してください．");
        }
        byte[] Validate()
        {
            var bytes=new UTF8Encoding(false).GetBytes(document.ToString(Newtonsoft.Json.Formatting.Indented)+"\n");
            try {
                using(var stream=new MemoryStream(bytes,false)) EngineSettings.Read(stream);
                using(var stream=new MemoryStream(bytes,false)) AvatarSettings.Read(stream,requireChat:!string.IsNullOrWhiteSpace(Value(Section(Section(document,"chat"),RealtimeSettingsConverter.ApiSection),"model")));
                return bytes;
            }
            catch { Array.Clear(bytes,0,bytes.Length);throw; }
        }
        [DllImport("libc",SetLastError=true)] static extern int chmod(string path,uint mode);
        void Save()
        {
            byte[] bytes=null;string temp=null;
            try
            {
                if (document==null || loadedPath!=EffectivePath) throw new InvalidOperationException();
                var full=Path.GetFullPath(loadedPath);
                // Do not write credential files into Unity import/build trees.
                // New or edited files must live outside the project to avoid accidental Git commits.
                var root=Path.GetFullPath(ProjectRoot).TrimEnd(Path.DirectorySeparatorChar,Path.AltDirectorySeparatorChar)+Path.DirectorySeparatorChar;
                var comparison=Application.platform==RuntimePlatform.WindowsEditor?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
                if (full.StartsWith(root,comparison)) { status=T("Save private settings outside the Unity project. Use an existing external file or Create new.","秘密情報はUnityプロジェクト外に保存してください．外部ファイルを選ぶか，新規作成してください．");return; }
                if (File.Exists(full) != (loadedText!=null) || (loadedText!=null && File.ReadAllText(full)!=loadedText)) { status=T("File changed externally. Reload before saving.","ファイルが外部で変更されました．再読み込みしてください．");return; }
                bytes=Validate();
                if (!EditorUtility.DisplayDialog("Settings",T("Write the selected private JSON file? API keys are stored as plaintext in that file, not in Unity assets.","指定した非公開JSONに保存しますか？APIキーはファイル内に平文で保存されますが，Unityアセットには保存しません．"),T("Save","保存"),T("Cancel","キャンセル"))) return;
                temp=Path.Combine(Path.GetDirectoryName(full),".motionai-"+Guid.NewGuid().ToString("N")+".tmp");
                using(var f=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None))
                {
                    // On Unix set owner-only permission before writing any credentials.
                    if (Application.platform!=RuntimePlatform.WindowsEditor && chmod(temp,384)!=0) throw new IOException("chmod failed");
                    f.Write(bytes,0,bytes.Length); f.Flush();
                }
                if (File.Exists(full)) File.Replace(temp,full,null); else File.Move(temp,full);
                temp=null; loadedText=File.ReadAllText(full); changed=false;status=T("Private configuration saved.","非公開設定を保存しました．");
            }
            catch(Exception e) {status=T("Could not save configuration: ","設定を保存できません：")+e.GetType().Name;}
            finally {if(bytes!=null)Array.Clear(bytes,0,bytes.Length);if(temp!=null)try{File.Delete(temp);}catch{}}
        }
        void Toggle(JObject obj,string name,string label,bool fallback=false)
        {
            var old=(bool?)obj.GetValue(name,StringComparison.OrdinalIgnoreCase)??fallback;
            var next=EditorGUILayout.ToggleLeft(label,old);if(next!=old)Put(obj,name,new JValue(next));
        }
        async void CheckMotion()
        {
            var c=new System.Threading.CancellationTokenSource();test=c;
            byte[] bytes=null;
            try
            {
                bytes=new UTF8Encoding(false).GetBytes(document.ToString(Newtonsoft.Json.Formatting.None));
                EngineSettings m;using(var f=new MemoryStream(bytes,false))m=EngineSettings.Read(f);
                var api=new MotionApiClient(m.BaseUrl,m.ApiKey){AllowInsecureRemoteHttp=m.AllowInsecureRemoteHttp,VerifyTlsCertificate=!m.SkipTlsVerification,TimeoutSeconds=15};
                status=T("Checking /v1/models…","接続を確認中…");Repaint();await api.ModelsAsync(c.Token);
                status=T("Connection successful (/v1/models).","接続成功（/v1/models）．");
            }
            catch(OperationCanceledException){status=T("Canceled.","中止しました．");}
            catch(Exception e){status=T("Connection failed: ","接続失敗：")+e.GetType().Name;}
            finally{if(bytes!=null)Array.Clear(bytes,0,bytes.Length);if(test==c)test=null;c.Dispose();if(this!=null)Repaint();}
        }
        async void CheckSpeech()
        {
            var c=new System.Threading.CancellationTokenSource();test=c;byte[] bytes=null;
            try{
                bytes=new UTF8Encoding(false).GetBytes(document.ToString(Newtonsoft.Json.Formatting.None));
                AvatarSettings config;using(var f=new MemoryStream(bytes,false))config=AvatarSettings.Read(f,requireChat:false);
                if(!config.Llm.Enabled)throw new InvalidOperationException("Analysis disabled");
                using(var analyzer=new PerformanceAnalyzer(config.Llm)){
                    status=T("Checking analysis LLM…","解析LLMを確認中…");Repaint();
                    await analyzer.AnalyzeAsync(new PerformanceRequest("こんにちは！",new PerformancePolicy("normal","normal","low"),PerformanceAnalyzer.StandardExpressions),c.Token);
                    status=T("Analysis connection successful.","解析LLMの接続成功．");}
            }catch(OperationCanceledException){status=T("Canceled or timed out.","中止またはタイムアウト．");}
            catch(Exception e){status=T("Analysis failed: ","解析失敗：")+MotionAI.Core.LLM.LlmError.Describe(e);}
            finally{if(bytes!=null)Array.Clear(bytes,0,bytes.Length);if(test==c)test=null;c.Dispose();if(this!=null)Repaint();}
        }
        void Frequency(JObject parent,string key,string label,string fallback)
        {
            var section=Section(parent,key);var levels=new[]{"off","low","normal","high"};
            int old=Array.IndexOf(levels,section==null?fallback:Value(section,"frequency",fallback));
            int next=EditorGUILayout.Popup(label,Math.Max(0,old),new[]{"Off","Low","Normal","High"});
            if(next!=old){if(section==null){section=new JObject();Put(parent,key,section);}Put(section,"frequency",new JValue(levels[next]));}
        }
        void OnGUI()
        {
            scroll=EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("MotionAI Settings",EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(T("One private settings.json for Unity and StereoKit. Realtime profiles select LLM, STT and TTS.","Unity・StereoKit共通の非公開settings.jsonです．LLM・STT・TTSはRealtime側のプロファイルで選択します．"),MessageType.Info);
            string path;try{path=EffectivePath;}catch{path=T("Invalid path","無効なパス");}
            EditorGUILayout.LabelField("settings.json",path,EditorStyles.wordWrappedLabel);
            using(new EditorGUI.DisabledScope(EnvironmentOverride||EditorApplication.isPlayingOrWillChangePlaymode||test!=null))
            using(new EditorGUILayout.HorizontalScope())
            {if(GUILayout.Button(T("Select file…","ファイルを選択…")))Choose();if(GUILayout.Button(T("Create new…","新規作成…")))NewFile();}
            if(EnvironmentOverride)EditorGUILayout.HelpBox("MOTIONAI_SETTINGS overrides the selected path.",MessageType.Info);
            using(new EditorGUI.DisabledScope(test!=null))if(GUILayout.Button(T("Reload file","再読み込み"))&&Discard())Reload();
            tab=GUILayout.Toolbar(tab,new[]{"Motion Engine","Realtime Chat","Avatar Performance"});
            if(document!=null)
            using(new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode||loadedPath!=path||test!=null))
            {
                var chat=Section(document,"chat");var api=Section(chat,RealtimeSettingsConverter.ApiSection);var local=Section(chat,RealtimeSettingsConverter.ClientSection);var motion=Section(document,"motion");
                if(tab==0)
                {
                    Text(motion,"baseUrl","API Base URL");Text(motion,"apiKey","API key","",true);
                    Toggle(motion,"allowInsecureRemoteHttp",T("Allow trusted LAN HTTP","信頼できるLANのHTTPを許可"));
                    Toggle(motion,"skipTlsVerification",T("Disable TLS verification (development only)","TLS検証を無効化（開発専用）"));
                    if((bool?)motion.GetValue("skipTlsVerification",StringComparison.OrdinalIgnoreCase)==true)EditorGUILayout.HelpBox(T("TLS verification is disabled.","TLS検証が無効です．"),MessageType.Warning);
                    advanced=EditorGUILayout.Foldout(advanced,T("Advanced motion settings","モーション詳細設定"),true);
                    if(advanced)
                    {
                        Text(motion,"generationModel","Generation model","ardy");Text(motion,"recognitionModel","Recognition model","mg-motionllm-m2t");
                        Text(motion,"language","Input language","auto");Text(motion,"outputLanguage","Output language","ja");Toggle(motion,"stream",T("Stream","ストリーミング"),true);
                    }
                    if(GUILayout.Button(T("Test connection","接続テスト")))CheckMotion();
                }
                else if(tab==1)
                {
                    EditorGUILayout.LabelField(RealtimeSettingsConverter.ApiSection,EditorStyles.boldLabel);
                    Text(api,"url","WebSocket URL");Text(api,"model",T("Model / profile","モデル・プロファイル"));Text(api,"apiKey","API key","",true);Text(api,"voice",T("Voice","音声"));
                    EditorGUILayout.LabelField(T("Instructions","会話指示"));var instructions=Value(api,"instructions");var next=EditorGUILayout.TextArea(instructions,GUILayout.MinHeight(50));if(next!=instructions)Put(api,"instructions",new JValue(next));
                    Text(api,"transcriptionModel",T("Transcription model (empty: default)","文字起こしモデル（空欄：既定）"));
                    Text(api,"transcriptionLanguage",T("Recognition language (empty: auto)","認識言語（空欄：自動）"),"ja");
                    EditorGUILayout.LabelField(RealtimeSettingsConverter.ClientSection,EditorStyles.boldLabel);
                    var modes=new[]{"aecFullDuplex","halfDuplex","fullDuplex"};
                    int mode=Array.IndexOf(modes,Value(local,"audioMode",modes[0]));
                    int selected=EditorGUILayout.Popup(T("Audio mode","音声モード"),Math.Max(0,mode),new[]{T("AEC full duplex","AEC付き全二重"),T("Half duplex","半二重"),T("Full duplex (AEC off)","全二重（AECなし）")});
                    if(selected!=mode && mode>=0)Put(local,"audioMode",new JValue(modes[selected]));
                    Toggle(local,"allowInsecureRemoteWs",T("Allow trusted LAN WebSocket (ws)","信頼できるLANのwsを許可"));
                    Toggle(local,"skipTlsVerification",T("Disable TLS verification (development only)","TLS検証を無効化（開発専用）"));
                    EditorGUILayout.LabelField(T("An empty profile is allowed for motion-only use.","モーションだけ使う場合はプロファイルを空欄にできます．"),EditorStyles.wordWrappedMiniLabel);
                }
                else
                {
                    var llm=Section(document,"llm");var performance=Section(document,"performance");
                    if(llm==null||performance==null){if(GUILayout.Button(T("Add performance settings","演技設定を追加"))){
                        if(llm==null)Put(document,"llm",new JObject{["enabled"]=false,["baseUrl"]="https://localhost:18765/v1",["apiKey"]="",["model"]="",["reasoningEffort"]="auto",["timeout"]=10});
                        if(performance==null)Put(document,"performance",new JObject{["motion"]=new JObject{["frequency"]="normal"},["expression"]=new JObject{["frequency"]="normal"},["emotionText"]=new JObject{["frequency"]="low"}});}}
                    else{
                        Toggle(llm,"enabled",T("Enable analysis LLM","発話解析LLMを有効にする"));
                        Text(llm,"baseUrl","API Base URL","https://localhost:18765/v1");Text(llm,"apiKey","API key","",true);Text(llm,"model","Model");
                        var efforts=new[]{"auto","none","minimal","low","medium","high","xhigh"};int oldEffort=Array.IndexOf(efforts,Value(llm,"reasoningEffort","auto"));int nextEffort=EditorGUILayout.Popup("Reasoning effort",Math.Max(0,oldEffort),efforts);if(nextEffort!=oldEffort)Put(llm,"reasoningEffort",new JValue(efforts[nextEffort]));
                        int oldTimeout=(int?)llm.GetValue("timeout",StringComparison.OrdinalIgnoreCase)??10;int newTimeout=EditorGUILayout.IntField("Timeout (sec)",oldTimeout);if(newTimeout!=oldTimeout)Put(llm,"timeout",new JValue(newTimeout));
                        Toggle(llm,"allowInsecureRemoteHttp",T("Allow trusted LAN HTTP","信頼できるLANのHTTPを許可"));
                        Frequency(performance,"motion",T("Motion frequency","動作頻度"),"normal");
                        Frequency(performance,"expression",T("Expression frequency","表情頻度"),"off");
                        Frequency(performance,"emotionText",T("Emotion text frequency","感情テキスト頻度"),"off");
                        using(new EditorGUI.DisabledScope((bool?)llm.GetValue("enabled",StringComparison.OrdinalIgnoreCase)!=true))if(GUILayout.Button(T("Test analysis connection","解析LLM接続テスト")))CheckSpeech();
                        EditorGUILayout.HelpBox(T("Separate from Realtime chat. Reconnect to apply changes.","Realtime会話とは独立した解析用LLMです．設定変更後は再接続してください．"),MessageType.Info);
                    }
                }
                if(GUILayout.Button(T("Validate settings (no network)","設定を確認（通信なし）")))try{var b=Validate();Array.Clear(b,0,b.Length);status=T("Settings valid.","設定を確認しました．");}catch(Exception e){status=T("Invalid settings: ","設定エラー：")+e.GetType().Name;}
                using(new EditorGUI.DisabledScope(!changed))if(GUILayout.Button(T("Save private file","非公開ファイルを保存"),GUILayout.Height(32)))Save();
            }
            if(test!=null&&GUILayout.Button(T("Cancel test","テスト中止")))test.Cancel();
            EditorGUILayout.HelpBox(T("MOTION_API_* / UCHAT_* environment variables can override file values. Keep the private file outside the Unity project and Git.","環境変数による上書きは引き続き有効です．非公開JSONはUnityプロジェクトとGitの外に置いてください．"),MessageType.Info);
            if(!string.IsNullOrEmpty(status))EditorGUILayout.HelpBox(status,MessageType.Info);
            EditorGUILayout.EndScrollView();
        }
    }
}
