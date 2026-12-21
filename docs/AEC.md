# Acoustic echo cancellation — v0.9.9 development release

[日本語](AEC.ja.md) | [LLMChat](LLMCHAT.md)

Both LLMChat adapters share a managed 24 kHz mono acoustic echo canceller. It needs no additional packages or native AEC code. Gateway server VAD and the existing 20 ms PCM16 Realtime chunks are unchanged.

| Mode | `chat.Client_Internal_Param.audioMode` |
|---|---|
| AEC full duplex (default) | `aecFullDuplex` |
| Half duplex | `halfDuplex` |
| Raw full duplex | `fullDuplex` |

Legacy half-duplex settings take precedence. An omitted `aecEnabled` defaults to true. Select a mode in the Unity MotionAI Settings window to persist it, or in either LLMChat sample before connecting for a temporary override. Disconnect before changing the mode; no new Realtime events are needed. Optional `chat.Client_Internal_Param.aecTaps` (128–4096, default 1024) and `chat.Client_Internal_Param.aecMaxDelayMs` (20–500, chat default 500) tune the FIR span and independent bulk-delay search.

## Implementation

- `AcousticEchoCanceller` processes 240 samples (10 ms) using time-domain NLMS, normalized cross-correlation delay estimation, double-talk adaptation hold, and conservative broadband residual suppression. `System.Numerics.Vector<float>` accelerates filter calculations when supported; a scalar path is available. DSP arrays are preallocated.
- `UChatAudioProcessor` associates render PCM with the shared monotonic clock using a bounded timestamped ring. The capture thread copies the relevant history and runs DSP outside the render lock. Unity supplies mixer OnAudioFilterRead time and microphone write position; StereoKit supplies 48 kHz queue estimates. These are estimates, not DAC/ADC hardware timestamps.
- The original 20 ms capture chunk is processed in place in two 10 ms frames before `SendPcm`. The existing encoder, capture APIs and transport may still allocate. On interruption the future reference is invalidated, preserving the past and the learned filter. A capture timeline discontinuity over 60 ms rechecks timing while retaining coefficients. In candidate 6 it also preserves pending PCM.
- While connected, diagnostics show lock/tracking/double talk, estimated delay, total AEC frame time (including bridge overhead), DSP time, smoothed ERLE (total and linear, only when far-end single talk is estimated), and SIMD availability. The delay includes clock/buffer estimation offset; ERLE is not valid during double talk.

## Automatic calibration

In AEC full-duplex mode, Connect starts a local calibration before the Realtime connection if no compatible saved profile exists: remain quiet for 2 s, speak normally for 4 s, then remain quiet during 6 s of low-level spectrally softened broadband test noise and a 1.5 s tail. Calibration PCM never goes to Gateway. The shared processor measures noise and speech levels, adjusts bounded input gain and double-talk noise threshold, and trains NLMS against the actual playback path. A valid delay, sufficient test data, at least 10 dB attenuation, detected speech and acceptable clipping are required to save coefficients. On a non-clipping failure with detected speech, it retries up to three times with bounded 1x/2x/3x test noise (digital peak at most 0.3). Gain is bounded to 0.5–8x. After final failure or a 50 s timeout it activates local half-duplex protection; this does not change Gateway settings. If headphones have no measurable echo, select raw full duplex if appropriate. The FIR length remains configurable, not automatically selected.

Unlocked calibration uses a 100 ms correlation window, noise-aware microphone thresholds and repeated confirmation for weaker matches; verified-profile conversation uses long-window tracking (unverified conversation retains the short window). StereoKit AEC mode positions playback at the listener for both stimulus and TTS, advances estimated reference time by 40 ms, anchors capture after the read, and uses a new profile key. Other StereoKit modes and Unity playback paths are unchanged. Displayed delay includes the reference lead. Trial correlation, signal levels, valid measurement count and final console diagnostics aid debugging.

A compatible previously passed profile (including dev3/dev4) loads immediately and silently on reconnect; this is not a fresh acoustic verification. Normal TTS continues adaptive learning in memory. Profiles are saved on successful explicit/initial calibration, not continuously during conversation. Sustained low measured linear ERLE can display a recalibration recommendation; output-device changes are not reliably detected. Use **Recalibrate audio** when the conversation is idle to perform a complete calibration. Profiles are local to the platform/device key; changes to the OS default output may require manual recalibration. Optional `chat.Client_Internal_Param.aecAutoCalibration` defaults to true; `chat.Client_Internal_Param.aecRecordWav` defaults to false. When enabled, the first 30 s of raw microphone, timestamp-aligned render and processed output are saved to `aec/traces` locally, at disconnect or after 30 s. These WAVs may contain private speech. The diagnostic status displays the location. Replay the files locally using `dotnet run -c Release --project tests/AecSmoke -- --replay /path/to/aec-stem` (omit the `-mic.wav` suffix). This replays from an untrained filter rather than reproducing the exact previous adaptive state.

## Verification

```sh
make test-aec
make audit
make test
make llmchat-stereokit
make llmchat-unity
# Quest, after desktop verification and Android setup:
make llmchat-apk
```

The standalone smoke program exercises synthetic echo, automatic delay acquisition and delay changes, simultaneous independent near-end speech, no-reference pass-through, timestamped PCM, mode compatibility and DSP allocations. It reports timing without imposing a machine-dependent CI timing threshold. For device tests, compare AEC off/on using the same speaker volume and position, request a long TTS response using text, then verify silence (no false user turn), user barge-in, microphone mute, reconnect, half duplex and existing avatar behavior. Observe peak frame time as well as the mean, particularly on Quest.

This is an experimental time-domain AEC, not a claim of WebRTC AEC3 equivalence. Nonlinear playback, long reverberation, low-level double talk, clock drift, delays outside the supported range, negative effective delay, or audio from other sources can defeat it. Initial learning may leak echo. Use headphones or half duplex if necessary. Test without local AEC if the OS already performs cancellation. Native hardware, Unity/IL2CPP and Quest performance have not been verified for this candidate; the preparation environment lacked the .NET SDK, so C# compilation and runtime tests were not executed. See the [Japanese guide](AEC.ja.md) for details.

## Candidate 4: post-calibration TTS false interruption

After verified calibration, track local delay using a 100 ms window, preserve the filter for confirmed small timing shifts, and use echo power, coherence and two consecutive near-end evidence frames for double-talk decisions. Strengthen residual suppression and cap microphone gain at unity during echo-dominant/ambiguous frames; weak ambiguous input with reference history but no aligned echo is also attenuated. This is not a fixed half-duplex mute; quiet near-end speech may still be attenuated and needs device testing. No Gateway/VAD changes. `aecLogEvents` (default true) logs monotonic TTS/capture/VAD/cancellation events without transcript content; `aecHoldAdaptationOnDoubleTalk: false` is a diagnostic-only adaptation override. With `aecRecordWav: true`, calibration and conversation traces are separate, each capped at 30 seconds; the conversation trace starts at the first valid render reference. The new smoke test covers a calibrated weak echo with colored/enveloped render and simultaneous near speech. C# execution and device testing remain unverified in the packaging environment.

## Candidate 5: quiet barge-in and silent reconnect

Verified-profile audio uses a fixed 60 ms lookahead before the existing PCM transport. A more sensitive, calibrated near-voice test requires independent residual energy, low residual/render coherence and a credible echo prediction. Adaptation is held from the first candidate if the hold setting is enabled. Confirmation restores only consecutive candidate frames from the linear AEC residual, not raw microphone or duplicate audio. Echo-only gain remains bounded as in candidate 4; confirmed near speech immediately restores the calibrated gain. The initial six frames emit silence. Explicit mute/clear, timing discontinuities and recalibration discard pending audio. The additional capture latency is 60 ms; the existing Gateway VAD and PCM chunking are unchanged. Conversation WAV traces pair delayed output with its corresponding capture/reference samples (pending tail is omitted at shutdown). Initial/manual calibration retains the 6 s stimulus and retry limits, with a gentler spectral shape and 250 ms fades. Hardware comfort, near-speech sensitivity and false interruption rates require real-device verification.

## Candidate 6

`chat.Client_Internal_Param.aecOnsetLookaheadMs` defaults to 800 (0–1000 in 10 ms steps); this adds the configured capture latency for verified AEC. Short candidate gaps up to 100 ms may be bridged, but only detected candidates are restored. Timing corrections preserve queued PCM; explicit clears discard it. `chat.Client_Internal_Param.playbackBufferSeconds` defaults to 300 (30–600). Active response progress refreshes the response inactivity deadline. Safe local disconnect diagnostics and a 32 MiB per-event limit are provided. No Gateway changes.

### Candidate 7: echo-aware near-end VAD

`chat.Client_Internal_Param.aecNearEndVadEnabled` (default `true`) enables an additional weak-near-end detector after verified calibration. `chat.Client_Internal_Param.aecNearEndVadSensitivity` (0–1, default `0.50`) adjusts the energy and independence thresholds; reconnect after editing settings. Start at 0.50; increase gradually if ordinary speech is suppressed, or decrease if echo interrupts playback. Set `false` to use the candidate 6 detector for A/B comparison. Neither option changes Gateway VAD.

The detector evaluates the frozen linear NLMS residual before adaptation/suppression: 30 ms periodicity history, 10 ms updates, speech-band energy, calibrated noise and voice level, echo-correlated residual floor and residual/reference correlation. Its 0–1 score is a heuristic, not a calibrated probability. Existing strong-near and quiet-near rules remain active. A candidate holds adaptation (unless the existing debug override disables the hold); two consecutive candidates restore full near-end gain and allow existing buffered onset recovery. A tentative VAD candidate can only gently relax suppression and does not restore the calibrated input gain yet. The extra detector is inactive during calibration, without a verified profile, or without a usable far-end signal. No model, native code or dependency is added.

`Near VAD` reports enabled state, latest score, sensitivity, band ratio and periodicity; transition logs include `nearVAD` and `vadCandidate`. The 1000 ms default lookahead is unchanged; tune it separately after verifying interruption sensitivity. Residual TTS can still look like speech (especially with nonlinear distortion or a stale profile); use real traces to tune.
