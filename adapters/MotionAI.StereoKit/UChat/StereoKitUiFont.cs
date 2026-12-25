using StereoKit;

namespace MotionAI.StereoKit;

/// <summary>Load a local Japanese-capable font once after SK.Initialize. No bundled font or new native dependency.</summary>
public sealed class StereoKitUiFont
{
    readonly Font? font;
    readonly TextStyle style;
    public TextStyle WorldStyle {get;}
    public TextStyle CalibrationTimerStyle {get;}
    public TextStyle CalibrationReadingStyle {get;}
    public bool Available=>font!=null;
    public StereoKitUiFont()
    {
        var explicitPath=Environment.GetEnvironmentVariable("MOTIONAI_FONT");
        var paths=new List<string>();
        if(!string.IsNullOrWhiteSpace(explicitPath))paths.Add(explicitPath);
        if(OperatingSystem.IsWindows()){
            var dir=Environment.GetFolderPath(Environment.SpecialFolder.Fonts);
            paths.Add(Path.Combine(dir,"meiryo.ttc"));paths.Add(Path.Combine(dir,"YuGothR.ttc"));paths.Add(Path.Combine(dir,"msgothic.ttc"));
        }else if(OperatingSystem.IsAndroid()){
            paths.Add("/system/fonts/NotoSansCJK-Regular.ttc");paths.Add("/system/fonts/NotoSansJP-Regular.otf");
        }else if(OperatingSystem.IsMacOS()){
            paths.Add("/System/Library/Fonts/ヒラギノ角ゴシック W3.ttc");
            paths.Add("/System/Library/Fonts/Supplemental/Arial Unicode.ttf");
        }else{
            paths.Add("/usr/share/fonts/opentype/noto/NotoSansCJK-Regular.ttc");
            paths.Add("/usr/share/fonts/opentype/noto/NotoSansCJKjp-Regular.otf");
            paths.Add("/usr/share/fonts/opentype/ipafont-gothic/ipag.ttf");
            paths.Add("/usr/share/fonts/truetype/fonts-japanese-gothic.ttf");
        }
        foreach(string path in paths){
            try{
                string full=Path.GetFullPath(path);if(!File.Exists(full))continue;
                var candidate=Font.FromFile(full);if(candidate==null)continue;
                var candidateStyle=Text.MakeStyle(candidate,UI.TextStyle.CharHeight,Color.White);
                WorldStyle=Text.MakeStyle(candidate,.055f,Color.White);CalibrationTimerStyle=Text.MakeStyle(candidate,.035f,Color.White);CalibrationReadingStyle=Text.MakeStyle(candidate,.025f,new Color(1f,.3f,.3f,1f));font=candidate;style=candidateStyle;Console.WriteLine("[MotionAI] UI font: "+full);return;
            }catch(Exception e){Console.Error.WriteLine("[MotionAI] UI font load failed: "+e.GetType().Name);}
        }
        Console.Error.WriteLine("[MotionAI] Japanese font unavailable; set MOTIONAI_FONT to a Japanese TTF/OTF/TTC. Linux: install fonts-noto-cjk or fonts-ipafont-gothic.");
    }
    public Scope Push(){if(Available)UI.PushTextStyle(style);return new Scope(Available);}
    public readonly struct Scope : IDisposable
    {
        readonly bool pushed;
        internal Scope(bool pushed){this.pushed=pushed;}
        public void Dispose(){if(pushed)UI.PopTextStyle();}
    }
}
