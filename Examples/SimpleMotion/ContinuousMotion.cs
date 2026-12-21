using System;
using UnityEngine;
using MotionAI;

// Generates new five-second clips, conditioned on the previous endpoint.
[RequireComponent(typeof(MotionPlayer))]
public sealed class ContinuousMotion : MonoBehaviour
{
    MotionPlayer player;
    async void Start()
    {
        player = GetComponent<MotionPlayer>();
        player.conditionNextPose = true;
        try
        {
            var settings=player.useStandaloneConnectionOverride?null:UnifiedConnection.ReadMotion();
            if(settings!=null){player.generationModel=settings.GenerationModel;player.inputLanguage=settings.Language;player.outputLanguage=settings.OutputLanguage;player.useSse=settings.Stream;}
            await player.StartContinuousAsync("恐る恐る歩く", duration: 5);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Debug.LogError("ContinuousMotion: " + e.GetType().Name + "; check MotionPlayer connection.", this); }
    }
    void OnDisable() { if (player != null) player.Stop(); }
}
