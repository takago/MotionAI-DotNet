# Changelog

## v0.9.20 (development candidate)

- Pin VoiceEngine v0.4.1 and its independent Unity UPM; use standard Realtime events with Gateway v1.6.0.
- Remove legacy Gateway options from newly saved settings; migrate old settings without activating previously ignored STT models.
- Expose transcription model and language in Unity settings; preserve them during FusionVRM import and Quest transfer.
- No intentional changes to motion, avatar rendering, or local audio processing. Runtime/device verification is pending.

## v0.9.19 (development candidate)

- Upgrade the pinned VoiceEngine source and independent UPM to v0.4.0; migrate all consumers to the new VoiceEngine API.
- Keep MotionAI package IDs, Android application IDs and settings formats. No intentional new motion or rendering features.


## v0.9.18 (development release)

- Breaking package identity change: MotionAI.Core replaces the MotionAI.DotNet NuGet and assembly; jp.takago.motionai.unity replaces the old UPM ID. Remove old packages before installing the new ones. VoiceEngine compatibility namespaces remain unchanged.
- Standardize LLMChat and MotionTester names, Android IDs, sample paths, Unity editor tooling, and build/package references. Preserve existing Unity script .meta GUIDs where files move; existing scenes and scripts may need recreation or source updates.
- Import connection and optional audio-setup TTS settings together with `make llmchat-config`; encrypt both on Android. Audio-setup TTS HTTP failure on the tested Quest remains unresolved.
- New Android IDs require reinstallation and configuration import. Keep the previous XR lifecycle workaround, StereoKit 0.3.11 and VoiceEngine 0.2.3.

## v0.9.17 (development release)

- Prevent duplicate Android XR renderer lifetimes in a process; perform application cleanup before a single StereoKit shutdown, then recycle only the app process after renderer exit. Retain SingleTask and existing XR render settings.
- Add lifecycle diagnostics and document the Quest relaunch workaround. The maintainer reported normal LLMChat relaunch behavior on the corrected development build; the exact underlying duplicate-image cause is not established.
- Keep StereoKit 0.3.11 and VoiceEngine 0.2.3. Motion Tester hardware relaunch, comprehensive voice/hand tracking, desktop runtime regression and Unity IL2CPP are not confirmed by that test.

## v0.9.16 (development release)

- Share Android XR D16 depth and 0.2–20 m clipping defaults between StereoKit LLMChat and Motion Tester; desktop settings remain unchanged.
- Maintainer observed improved VRM rendering in both Quest 2 apps on development builds. Z-fighting is suspected; individual parameter contributions were not isolated.
- Build and verify both ARM64 Android APKs with Milo; retain StereoKit 0.3.11 and VoiceEngine 0.2.3. Voice, hand tracking, complete motion/API verification and Unity IL2CPP remain unverified.

## v0.9.15 (development release)

- Package the standard OpenXR loader for both Android apps and disable .NET Android marshal methods to work around an observed JNI startup failure in LLMChat.
- Declare optional Meta hand tracking; runtime verification pending.
- Use D16 depth and 0.2–20 m clip distances for Android LLMChat. VRM surface artifacts improved on a Quest 2 development build; the independent contribution of each setting was not measured.
- Verify ARM64 native libraries in APKs and retain Milo as the default avatar. StereoKit 0.3.11 and VoiceEngine 0.2.3 remain pinned.
- Quest 2 startup and VRM display were observed on the development build. Motion Tester, voice interaction, hand tracking, IL2CPP and full release runtime regression remain unverified. Duplicate libStereoKitC packaging warning remains under investigation.

## v0.9.13 (development prerelease)

- Extract the managed audio/Realtime engine to VoiceEngine-DotNet 0.1.0 (Git submodule). No DSP or audio default changes intended. Phase 2 automated verification and Linux Unity/StereoKit runtime checks passed; standalone VoiceEngine UPM and Quest remain unverified.


## v0.9.12 (development prerelease)

- Refactor Pure C# audio processing: capture timing, render reference, AEC/DSP, near-end/send policy, gain and lookahead, profile loading, and session lifecycle.
- Use the same live PCM processing path for audio setup evaluation; show saved profiles and opt-in rolling 60-second diagnostics. Audio setup is never automatically started on Connect.
- Remove the retired three-stage calibration implementation, public APIs and obsolete settings (breaking SDK change). Current v0.9.11 audio setup profiles remain supported; retired profiles require fresh setup.
- Add deterministic PCM/resampler parity, audio setup, send queue, lifecycle, diagnostics and regression tests. Keep the existing default audio parameters.
- Maintainer confirmed desktop voice conversation and the new audio setup results in Unity and StereoKit. Double-talk/full-duplex interruption, speech retention and onset recovery remain experimental. Quest hardware, IL2CPP and long-session stability are unverified.
- GitHub release packages: Core and StereoKit NuGet archives and Unity UPM package. No APK or nuget.org publication.

## v0.9.11 (development prerelease)

- Separate, explicitly initiated audio setup with Japanese visual/voice instructions, OpenAI-compatible TTS and direct microphone selection. Reuse saved profiles without automatically playing test audio on connection.
- Local echo-path estimation using GCC-PHAT and regularized frequency-domain fitting; evaluate on held-out audio. Save successful setup profiles, with experimental VAD sensitivity and onset lookahead tuning.
- Protect learned AEC coefficients, track timing, limit noise amplification, and add experimental near-end send protection and speech-onset recovery during playback.
- Double-talk detection, full-duplex interruption and echo rejection are **experimental**. False interruptions, missed interruptions and long-session instability remain possible. The setup score is not an end-to-end validation of live conversation.
- Maintainer confirmed successful audio setup and restored interruption on Linux StereoKit during development. Unity final-snapshot runtime, Quest hardware, IL2CPP and long-duration stability are not verified. Audio processing refactoring is planned for a later version.
- No APK distribution or nuget.org publication. The Unity UPM and NuGet archives are built from the release source.

## v0.9.10 (development release)

- Add optional FusionVRM-inspired touch speech and hover dwell through the existing Realtime voice.

- Add renderer-independent avatar interaction (sphere/capsule, mouse ray, fingertip entry, local touch reaction, rear turn, gaze, sway and breathing).
- Enable the visual layer in LLMChat for Unity and StereoKit; debug toggle and independent local facial reaction.
- Preserve base motion and shared pose; AEC/VAD and calibration unchanged; add isolated Realtime response requests for touch speech.
- Add InteractionSmoke. Maintainer reported working touch/idle sway and audible touch speech on the development build; renderer-specific coverage, Quest and IL2CPP remain unverified. Automatic audio calibration failure was reported and remains unresolved.

## v0.9.9 (development release)

- Shared dependency-free Pure C# 24 kHz AEC with 10 ms NLMS, SIMD, delay tracking, double-talk handling and residual echo suppression for Unity and StereoKit.
- Automatic local calibration, silent reuse of validated profiles, three audio modes and optional diagnostics/WAV traces.
- Near-end activity detector protects user speech during TTS; default sensitivity 0.50 and ordered onset lookahead 800 ms. Gateway VAD and wire protocol remain unchanged.
- Larger bounded TTS playback FIFO (300 s default), response inactivity watchdog and disconnect diagnostics for long responses.
- Group chat settings into `OpenAI_RealtimeAPI_Param` (including Gateway extensions) and `Client_Internal_Param`; retain legacy flat configuration and provide a private migration backup.
- Experimental audio processing: earlier StereoKit candidates passed calibration and demonstrated full-duplex interruption and long-response playback; sensitivity and onset recovery remain environment-dependent. Release-source smoke tests and desktop checks are required before publication. Quest hardware and IL2CPP remain unverified.

## v0.9.8 (development release)

- Retire the speech-only analyzer and legacy configuration paths; consolidate Avatar Performance, body arbitration and cancellation.
- Separate Unity expression and TextMeshPro rendering; optimize StereoKit CPU morph processing and frame allocations; retain emotion text test controls.
- Consolidate Realtime response observation, settings validation and Android encrypted settings storage. Old Motion Tester settings must be reimported.
- Share progressive playback admission and clock calculations; retain renderer-specific playback and split Motion Tester editor responsibilities.
- No dependency version upgrades. API and old configuration compatibility are not guaranteed. Android application identities are unchanged.
- Maintainer confirmed desktop operation in Unity and StereoKit through dev3. Quest hardware, IL2CPP and performance gains remain unverified. No APK or NuGet.org publication.

## v0.9.7 (development)

- Unified optional speech-driven gestures, facial expressions and floating emotion text in one LLM analysis; independent visual channels preserve explicit motion priority.
- Unity optional UniVRM expressions; StereoKit CPU morph expressions enabled for supported models when configured, with a disable override.
- Independent frequencies, legacy settings compatibility and safe HTTP/TLS/timeout diagnostics; no additional package dependencies.
- Maintainer confirmed expressions and emotion text in both desktop renderers on the initial development snapshot; final regression and Quest hardware tests remain pending.

## v0.9.5 (development)

- Unified examples: SimpleMotion, VoiceMotion and LLMChat; integrated Motion Tester in both renderers.
- Added five-second single and pose-conditioned continuous generation, plus Unity Milo scene creation.
- SimpleMotion and VoiceMotion use MotionPlayer Inspector in Unity and engine.json in StereoKit; no source key edits.
- Split Unity-specific LLMChatStudio authoring/CLI source; retained offline playback in Motion Tester.
- Preserved SDK API, Android IDs and retained Unity GUIDs; updated package/build paths and compatibility make aliases.


## v0.9.3 — Unity onboarding

- Rename Full Demo to Motion Tester and VoiceAvatar sample to Avatar Studio; retain source paths and APIs.
- Add Getting Started to the SDK and a one-step offline Quick Start scene launcher.
- Explain sample prerequisites, import and menu paths in Package Manager and bilingual documentation.
- Rebuild both Android packages with incremented version codes; Quest hardware validation remains pending.


## v0.9.2 — VoiceAvatar Studio

- Unity Editor menu: Window > MotionAI > VoiceAvatar Studio.
- Create and save a new demo scene from bundled Milo or an imported Humanoid VRM/prefab; start conversation in Play Mode without a desktop build.
- Add VoiceAvatar to an existing scene while leaving custom camera and lighting control opt-in.
- Choose an external avatar.json without copying credentials; retain CLI builds.
- Rebuild both Android packages with incremented version codes; Quest hardware validation remains pending.

## v0.9.1 — FullDemo usability

- Task-oriented Unity FullDemo: Character, Actions, Files, Settings.
- Start autonomous motion or standing recovery directly with automatic recognition and pose connection.
- Default instruction: 両腕を真上に上げて，体をひねる. Existing non-empty saved instructions are preserved.
- Move low-level settings and diagnostics into optional panels.
- Rebuild both Android packages with incremented version codes; Quest hardware validation remains pending.

## v0.9.0 — development

- Organize shared code by Motion, Audio, UChat and Avatar while preserving existing APIs.
- Add experimental Realtime chat, streamed audio, motion tools and VoiceAvatar examples.
- No new native AEC dependency. Hardware and interoperability checks are required before release.


## Unreleased

## v0.8.1 — OpenAI-compatible gateway connection

- Use GET /v1/models for connection checks in Unity and StereoKit; remove the /health requirement.
- Recommend API base URLs ending in /v1 while retaining existing URL normalization.
- Remove HealthAsync from the shared SDK and Unity adapter (breaking API change).
- Keep Engine defaults and WebSocket diagnostics separate; update settings, documentation and tests.

## v0.8.0 — Shared SDK update

- Update the bundled shared SDK to v0.8.0; the ContinuousVoice sample is for StereoKit. Unity adapter behavior and optional UniVRM integration are unchanged.

## v0.7.2 — Unity 6.4 compatibility

- Use the non-obsolete object search overload in the Full Demo on Unity 6.4 and later; retain the Unity 6.0–6.3 path.
- No runtime API or protocol changes.

## v0.7.1 — Unity package metadata fix

- Restore the historical package.json.meta and validate the immutable UPM asset tree before publication.
- No runtime API or protocol changes.

## v0.7.0 — Optional UniVRM / UniGLTF demo integration

- Add Milo placement and offline wave playback to the optional Unity Full Demo.
- Place imported VRM 1.0 avatars and GLB/glTF scene objects in Edit Mode.
- Reuse canonical demo assets; keep UniVRM optional and preserve upstream MIT notices and acknowledgments.
- Preserve existing SDK APIs and behavior-v2; runtime external-file import is not included.

## v0.6.0 — Refactoring and release workflow

- Reduce redundant pose sampling, allocations in motion/voice decoding, and HTTP/WebSocket/SSE buffer copies.
- Share missing-joint rotation folding across Unity and StereoKit; sample each frame once during Unity animation export.
- Add regression checks for pose, transport, voice and Unity animation conversion.
- Build the desktop solution once for smoke tests; check package and Android version consistency.
- Clarify SDK setup, packaging and release procedures. No protocol or dependency version changes.

## v0.5.0 — Behavior v2 only

- Remove legacy behavior negotiation and ACK paths; keep pose protocol version 1 and recognition. Require explicit playback lifecycle callbacks.
- Rebuild Unity and StereoKit clients against the shared SDK. Engine v0.16.0 recommended.


## v0.4.0

- Confirm owned playback start and natural completion through the shared behavior-v2 coordinator; preserve v1 fallback. Unity runtime validation pending.

## v0.3.0 (integrated SDK; follows the standalone Unity v0.4.7 series)

- Adopt MotionAI-DotNet for canonical VRMA and progressive playback, VRMA export, typed pose frames, generation/SSE, live pose recovery and behavior state. No full keyframe copies in normal playback and no Newtonsoft round-trip for internal pose/SSE paths. Preserve Unity MonoBehaviour, native UnityWebRequest/microphone/Animator integration and public editing APIs.
- Unity Full Demo confirmed by the maintainer; Unity Player and IL2CPP/AOT remain unverified.

## v0.4.7

- Rename the Editor demo to MotionAI Unity Demo. Preserve package, Editor class, metadata GUIDs and stored preferences.

## 0.4.6 — Pose ACK timing and autonomous transport

- Run pose WebSocket send/receive and JSON serialization/parsing on background workers. Unity capture and playback remain on the main thread; use bounded queues and latest-frame/state mailboxes.
- Separate ACK receipt age, acknowledged sample age and local capture age. Default receipt timeout 1.25 s, independent sample/capture safety limits retained.
- Briefly defer an otherwise eligible behavior motion for a fresh ACK (default 0.75 s); cancel on mode/revision changes, busy player or timeout. Report deferred/recovered counts and last rejection ages.
- Studio exposes persistent recognition window/hop and ACK timing controls; reconnect to apply. Existing recognition defaults unchanged. Voice, TLS transport, Engine protocol unchanged.

## 0.4.5 — Autonomous diagnostics and pose cadence

- Show Engine stage, reason, elapsed time, pose ACK freshness, motion accept/finish/reject counts and timing metrics in Studio; copy diagnostics without including connection credentials. Warn about manual commands ending autonomy and Hold Last Pose.
- Schedule pose sampling against a fixed cadence without backfilling samples; distinguish internal behavior playback stops from manual stops. Preserve Engine freshness checks and protocol. No Engine, microphone or TLS changes. Unity tests pending.

## 0.4.4 — Clarify connection ownership and microphone capture

- Hide standalone connection fields behind an explicit Inspector foldout; Studio uses one project preference and a nonserialized connection snapshot. Optional runtime profile shares a URL across players in builds without copying credentials or insecure TLS settings. Legacy fields remain available.
- Capture at Unity audio output rate by default (selectable 16/44.1/48 kHz), read behind the write head, show RMS, peak and write position, warn on pause/focus, add local five-second recording with explicit WAV export. No Engine, WebSocket, AEC or OS-specific changes. Unity hardware tests pending.

## 0.4.3 — Decouple microphone capture and voice transport

- Capture on the Unity thread; serialize network writes on an independent async worker with bounded FIFO and send timeout. Discard microphone startup samples before regular polling; improve peak visibility and capture/queue diagnostics.
- Add a local-only microphone test without Engine or avatar; never persist or send its audio. No Engine, TLS or AEC changes. Unity tests pending.

## 0.4.2 — WebSocket TLS workaround and remembered target

- Explicit development-only WSS opt-out now uses a socket-local SslStream and validated HTTP upgrade, then the .NET WebSocket framing API. Verified TLS still uses ClientWebSocket. No global policy changes, no native dependency and no Engine changes. Actual Unity TLS behavior remains to be tested.
- Voice and pose share the same connection factory; add independent ready-message checks to Connection without requiring a microphone or avatar.
- Remember the Edit Mode target using GlobalObjectId for saved scenes, with a session-only hierarchy fallback for unsaved objects. Restore on Play Mode changes and scene opening; do not silently choose another character when the saved one is absent. Save the scene to persist its identity across Editor restarts. Runtime-only selections are not persisted.

## 0.4.1 — Unified pose conditioning

- One project preference for text, microphone, file generation and Studio continuous generation; enabled by default, visible beside the generation controls. The first upgrade initializes this new preference to ON.
- Continuous generation uses the existing preceding-clip endpoint when enabled; disabling the preference also disables Studio queue conditioning. Runtime C# API defaults remain unchanged.
- File generation without a calibrated target warns and remains unconditioned. No microphone transport, echo cancellation or Engine changes. Unity verification pending.

## 0.4.0 — Microphone motion commands

- Add microphone selection, input meter, automatic Engine VAD over authenticated PCM WebSocket, and manual WAV recording over REST.
- Prepare voice commands on Engine, display transcript and motion prompt, then generate and play using the existing player; ignore non-motion speech.
- Keep listening during generation with a bounded FIFO (3 waiting utterances); new generated motion replaces current playback. Cancel pending work on stop, target loss or window/Play Mode exit.
- Persist microphone preferences, reuse existing TLS policy and add explicit REST alternative for runtimes lacking per-socket TLS control. No Engine changes. Unity tests pending.

## 0.3.0 — Studio redesign

- Separate Motion, Files, Behavior and Connection tasks; keep a fixed playback/status footer with Stop / cancel.
- Add guided target setup, Play Mode controls, example prompts, collapsible advanced controls and direct scene-component playback settings.
- Add bundled test motion loading, explicit file selection and temporary Editor-session VRMA recovery across domain reloads.
- Retain project settings, security defaults, all prior API workflows and runtime code. Unity compilation and GUI verification pending.

## 0.2.7 — Playback target setup

- Show playback prerequisites and the last operation beside generation controls; distinguish missing target, disabled component, missing T-pose, Edit Mode and an outstanding operation.
- Create and select the synthetic test humanoid directly in Studio in Edit Mode; find a selected or unique scene MotionPlayer and recover a missing target on mode changes. Never choose arbitrarily between multiple targets.
- Unity Editor compilation and playback of this revision still require verification.

## 0.2.6 — TLS diagnostics and request deadlines

- Add default-on TLS verification in Studio and MotionPlayer, with explicit development-only opt-out, warning, per-project persistence and reset when the server origin changes.
- Apply opt-out per HTTPS request (REST and SSE) and per WSS socket when supported by the runtime; never modify global certificate policy.
- Use paced request polling, a monotonic deadline, and an Editor update watchdog for connection diagnostics; show transport errors without an HTTP status.
- Unity compilation, TLS interoperability and Edit Mode timing remain to be verified.

## 0.2.5 — Inline connection feedback

- Display connection/model checks immediately below their buttons: pending, healthy, partial, failed or cancelled. Show request URL, expandable copyable details and local cancellation.
- Distinguish healthy Engine from degraded/unavailable backends or a reachable model listing; do not claim authentication or generation has been verified. Clear results when connection settings change. Use a 30-second timeout per diagnostic request.
- Unity compilation and visual verification remain pending.

## 0.2.4 — Studio settings and connection diagnostics

- Persist Studio settings per project using EditorPrefs, and retain tokens during the Editor session using SessionState. Optional unencrypted token persistence requires explicit confirmation; clearing the saved token disables persistence.
- Normalize pasted Engine endpoint URLs, preserve ports and proxy prefixes, show the resolved base URL and include HTTP method/URL in connection errors.
- Fall back from missing `/health` (404/405) to `/v1/models`, with a separate model-list check and explicit scope warning.
- Add URL normalization and diagnostics regression tests. Unity compilation and live testing remain pending.

## 0.2.3 — Unity package import fix

- Remove legacy `optionalUnityReferences` from the test assembly definition to avoid duplicate TestRunner references; retain explicit NUnit, TestRunner and Newtonsoft.Json references.
- Add TAKAGO LAB author metadata and documentation, changelog and license links.
- Unity recompilation and runtime verification are pending.

## 0.2.2 — FusionVRM 0.43.0 source review

- Match ARDY split SSE `hips` / `tracks` data and absolute key times; validate metadata, frame order, skeleton consistency and final frame count before progressive completion.
- Reject malformed chunks transactionally; do not rewind on a mid-playback failure. Update the mock and add Unity EditMode regression tests.
- Preserve current blend weight on interrupted transitions, use smoothstep stop fade, wait for final crossfade before completion, and handle late queue exhaustion.
- Align missing torso/toe position synthesis with FusionVRM and flatten world-space root deltas.
- FusionVRM source tests passed (11); Unity C# compilation/playback and live Engine remain unverified.

## 0.2.1 — Engine 0.14.6 source review

- Review against supplied Engine commit `8d26aba9f41916e88ff44ab58cb65827a91fe23f`.
- Check ACK sender timestamp/sequence, negotiate prefetch, ignore old behavior status, require reconnect after avatar/calibration changes.
- Send 22-body explicit constraints, omit initial horizontal displacement, include available optional bones in live frames.
- Retry one stale-session HTTP 409 for automatic current-pose generation; parse Engine error envelopes; add waypoints forwarding and voice target pose.
- Engine pose/behavior tests: 50 passed; Unity client execution remains unverified.

## 0.2.0 — Engine integration technical preview

- Rename upstream references to VRM-Motion-Engine.
- Add language, output_language, session_id, public defaults/models, voice file REST.
- Add native shared pose WebSocket, optional live captions, experimental behavior-v1 and playing_id prefetch support.
- Preserve explicit 20-bone conditioning and VRMA workflows; exclude live session from cache.
- Add Studio controls and contract tests; Unity/real Engine verification pending.


## 0.1.0 — technical preview
- REST/SSE generation and file recognition client with cancellation.
- Partial VRMA 1.0 body motion codec, T-pose calibration and FK retargeting.
- Runtime overlay playback, queue/loop/continuous generation, masks, crossfade, additive blending and translation modes.
- Experimental progressive single-motion playback and pose conditioning.
- Motion Studio, target-specific transform clip export, experimental clip sampling and synthetic sample.
- EditMode tests and local mock server. Unity compilation and real model/server verification pending.
