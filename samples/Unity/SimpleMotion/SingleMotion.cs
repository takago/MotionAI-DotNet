using System;
using UnityEngine;
using MotionAI;

// Configure the MotionPlayer connection in the Inspector.
[RequireComponent(typeof(MotionPlayer))]
public sealed class SingleMotion : MonoBehaviour
{
    MotionPlayer player;
    async void Start()
    {
        player = GetComponent<MotionPlayer>();
        try
        {
            if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("MOTION_API_KEY")))
            { Debug.LogError("Set the API key in MotionPlayer Inspector before Play.", this); return; }
            await player.GenerateAndPlayAsync("両腕を真上に上げて，体をひねる", duration: 5);
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { Debug.LogError("SingleMotion: " + e.GetType().Name + "; check MotionPlayer connection.", this); }
    }
    void OnDisable() { if (player != null) player.Stop(); }
}
