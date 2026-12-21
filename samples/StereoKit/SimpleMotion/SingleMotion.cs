using MotionAI.DotNet;

// Connection settings are read once by Program.cs.
static class SingleMotion
{
    public static async Task<MotionClip> GenerateAsync(MotionApiClient client, EngineConnectionSettings settings, CancellationToken ct)
    {
        return MotionClip.Read(await client.GenerateAsync(new GenerationRequest("両腕を真上に上げて，体をひねる", Model: settings.GenerationModel, Duration: 5, Language: settings.Language), ct));
    }
}
