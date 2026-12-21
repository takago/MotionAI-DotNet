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
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("MOTION_API_KEY")))
            { Debug.LogError("Set the API key in MotionPlayer Inspector before Play.", this); return; }
            await player.StartContinuousAsync("恐る恐る歩く", duration: 5);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Debug.LogError("ContinuousMotion: " + e.GetType().Name + "; check MotionPlayer connection.", this); }
    }
    void OnDisable() { if (player != null) player.Stop(); }
}
