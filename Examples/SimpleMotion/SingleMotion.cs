using System;
using UnityEngine;
using MotionAI;

// Configure the shared settings.json in Window > MotionAI > Settings.
[RequireComponent(typeof(MotionPlayer))]
public sealed class SingleMotion : MonoBehaviour
{
    MotionPlayer player;
    async void Start()
    {
        player = GetComponent<MotionPlayer>();
        try
        {
            var settings=player.useStandaloneConnectionOverride?null:UnifiedConnection.ReadMotion();
            if(settings!=null){player.generationModel=settings.GenerationModel;player.inputLanguage=settings.Language;player.outputLanguage=settings.OutputLanguage;player.useSse=settings.Stream;}
            await player.GenerateAndPlayAsync("両腕を真上に上げて，体をひねる", duration: 5);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Debug.LogError("SingleMotion: " + e.GetType().Name + "; check MotionPlayer connection.", this); }
    }
    void OnDisable() { if (player != null) player.Stop(); }
}
