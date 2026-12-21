namespace MotionAI.DotNet.Avatar;

/// <summary>Opt-in stage diagnostics. Never log transcripts, generated phrases, URLs or credentials.</summary>
internal static class PerformanceDiagnostics
{
    internal static void Text(string status)
    {
        if (Environment.GetEnvironmentVariable("MOTIONAI_PERFORMANCE_DEBUG") == "1")
            Console.WriteLine("[MotionAI emotionText] " + status);
    }
}
