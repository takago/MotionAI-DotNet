namespace MotionAI.DotNet.Avatar;

public sealed class SpeechMotionSettings
{
    public string Frequency {get;set;}="normal";
    public void Validate(){if(Frequency is not ("off" or "low" or "normal" or "high"))throw new FormatException("Invalid speech motion frequency");}
}
