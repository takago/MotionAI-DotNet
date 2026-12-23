using System;
using System.IO;
using UnityEngine;
using MotionAI.DotNet;

namespace MotionAI
{
    // Runtime selection is file-based; UnityEditor preferences contain only a pathname.
    public static class UnifiedConnection
    {
        public const string DefaultFile = "settings.json";
        public static string ProjectRoot => Path.GetDirectoryName(Application.dataPath);
        public static string PreferenceKey => "jp.takago.motionai.settings."+Application.dataPath;
        public static string SettingsPath
        {
            get
            {
                string path=Environment.GetEnvironmentVariable("MOTIONAI_SETTINGS");
#if UNITY_EDITOR
                if(string.IsNullOrWhiteSpace(path))path=UnityEditor.EditorPrefs.GetString(PreferenceKey,Path.Combine(ProjectRoot,DefaultFile));
                return Path.GetFullPath(Path.IsPathRooted(path)?path:Path.Combine(ProjectRoot,path));
#else
                return Path.GetFullPath(string.IsNullOrWhiteSpace(path)?DefaultFile:path);
#endif
            }
        }
        public static string ChatPath(string scenePath=DefaultFile)
        {
            if(!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("MOTIONAI_SETTINGS")))return SettingsPath;
            if(!string.IsNullOrWhiteSpace(scenePath)&&scenePath!=DefaultFile)return scenePath;
            return SettingsPath;
        }
        public static EngineConnectionSettings ReadMotion()
        {
            var path=SettingsPath;
            var envUrl=Environment.GetEnvironmentVariable("MOTION_API_BASE_URL");
            EngineConnectionSettings m;
            if(File.Exists(path)){using var f=File.OpenRead(path);m=EngineConnectionSettings.Read(f);}
            else
            {
                if(!string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("MOTIONAI_SETTINGS")))throw new FileNotFoundException("Configured settings.json does not exist.");
                if(string.IsNullOrWhiteSpace(envUrl))return null;
                m=new EngineConnectionSettings{BaseUrl=envUrl};
            }
            m.ApplyEnvironment();return m;
        }
    }
}
