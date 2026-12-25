using VoicePcm = global::VoiceEngine.Core.Audio.VoicePcm;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;
using MotionAI;
using MotionAI.Core;
using Player = MotionAI.MotionPlayer;

[RequireComponent(typeof(Player))]
public sealed class VoiceMotion : MonoBehaviour
{
    Player player;
    AudioClip mic;
    VoicePcm recorder;
    readonly Queue<byte[]> pending = new Queue<byte[]>();
    CancellationTokenSource life;
    Task<byte[]> job;
    byte[] next;
    int readPosition;
    string status = "Press Start listening";
    bool listening;
    void Awake() { player = GetComponent<Player>(); }
    void OnGUI()
    {
        GUILayout.BeginArea(new Rect(12, 12, 330, 150), GUI.skin.box);
        GUILayout.Label("VoiceMotion — " + status);
        GUILayout.Label("Queued: " + pending.Count + "/2");
        GUI.enabled = listening || job == null;
        if (GUILayout.Button(listening ? "Stop listening" : "Start listening")) { if (listening) StopListening(); else Begin(); }
        GUI.enabled = true;
        GUILayout.EndArea();
    }
    void Begin()
    {
        try
        {
            var settings=player.useStandaloneConnectionOverride?null:UnifiedConnection.ReadMotion();
            if(settings!=null){player.generationModel=settings.GenerationModel;player.inputLanguage=settings.Language;player.outputLanguage=settings.OutputLanguage;}
            _ = player.CreateClient(); // Validate the configured URL before opening the microphone.
            mic = Microphone.Start(null, true, 2, 48000);
            if (mic == null) throw new InvalidOperationException("Microphone unavailable");
            if (mic.channels != 1 || mic.frequency != 48000) throw new InvalidOperationException("48 kHz mono microphone required");
            readPosition = 0; recorder = new VoicePcm(15, true, true); life = new CancellationTokenSource(); listening = true;
            status = "Listening";
        }
        catch (Exception e) { StopListening(); status = "Connection/microphone: " + e.GetType().Name; }
    }
    void Update()
    {
        if (job != null && job.IsCompleted)
        {
            try { var result = job.GetAwaiter().GetResult(); if (listening) next = result; }
            catch (OperationCanceledException) { }
            catch (Exception e) { status = "Generation: " + e.GetType().Name; }
            finally { job = null; if (!listening) { life?.Dispose(); life = null; } }
        }
        if (!listening) return;
        try
        {
            int position = Microphone.GetPosition(null);
            if (position < 0 || !Microphone.IsRecording(null)) throw new InvalidOperationException("Microphone stopped");
            int available = (position - readPosition + mic.samples) % mic.samples;
            // Read complete blocks without crossing the ring boundary.
            while (available > 0)
            {
                int n = Math.Min(4096, Math.Min(available, mic.samples - readPosition));
                var buffer = new float[n];
                if (!mic.GetData(buffer, readPosition)) throw new InvalidOperationException("Microphone read failed");
                readPosition = (readPosition + n) % mic.samples; available -= n;
                for (int offset = 0; offset < n; )
                {
                    int consumed = recorder.Push(buffer, offset, n - offset);
                    offset += consumed;
                    if (recorder.Complete)
                    {
                        var wav = recorder.Finish(); recorder = new VoicePcm(15, true, true);
                        if (pending.Count < 2) pending.Enqueue(wav); else status = "Queue full; dropped newest utterance";
                    }
                    else if (consumed == 0) break;
                }
            }
            if (!player.IsPlaying && next != null) { player.PlayVrma(next); next = null; status = "Playing; listening"; }
            // Use actual held pose; wait until playback ends before requesting the next clip.
            if (job == null && next == null && !player.IsPlaying && pending.Count > 0)
            {
                var wav = pending.Dequeue();
                job = player.CreateClient().GenerateVoiceAsync(wav, initialPose: player.Rig.CapturePose(), ct: life.Token);
                status = "Generating; listening";
            }
        }
        catch (Exception e) { StopListening(); status = e.GetType().Name; }
    }
    void StopListening()
    {
        listening = false; life?.Cancel(); pending.Clear(); next = null; recorder = null;
        if (mic != null) { Microphone.End(null); Destroy(mic); mic = null; }
        if (player != null) player.Stop();
        if (job == null) { life?.Dispose(); life = null; }
        status = "Stopped";
    }
    void OnDisable() { StopListening(); if (job != null) { var old = life; _ = job.ContinueWith(t => { _ = t.Exception; old?.Dispose(); }, TaskScheduler.Default); job = null; life = null; } }
}
