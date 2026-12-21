using MotionAI.DotNet;

static class ContinuousMotion
{
    public static async Task<MotionClip> GenerateAsync(MotionApiClient client, EngineConnectionSettings settings, HumanoidPose initial, CancellationToken ct)
    {
        return MotionClip.Read(await client.GenerateAsync(new GenerationRequest("恐る恐る歩く", Model: settings.GenerationModel, Duration: 5, Language: settings.Language, InitialPose: PoseWire.Initial(initial)), ct));
    }
}
