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

## v0.9.14 (development)

- Depend on VoiceEngine v0.2.3 as an independent Unity UPM; remove the embedded audio adapter and shared runtime DLLs from the MotionAI UPM.
- Pin the source build submodule and StereoKit project references to the matching VoiceEngine release.
- Update generated Unity projects and packaging audits. Runtime verification pending.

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

- Add renderer-independent avatar interaction (sphere/capsule, mouse ray, fingertip entry, local touch reaction, rear turn, gaze, sway and breathing).
- Enable the visual layer in LLMChat for Unity and StereoKit; debug toggle and independent local facial reaction.
- Preserve base motion and shared pose; AEC, VAD, calibration and audio settings unchanged.
- FusionVRM-inspired contact speech (ten regions, click or 0.8-second dwell, three-second interval, shared contact latch, no cache). Use isolated Realtime response and the existing playback/lip-sync path; verify Gateway support and interruption on hardware.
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

## v0.9.6 (development)

- Optional semantic speech gestures in Unity and StereoKit LLMChat using a separate OpenAI-compatible LLM.
- Preserve explicit motion priority and Engine behavior during transient speech gestures; track generation and playback separately.
- Extend private unified settings and Android validation; add speech-motion smoke tests. Maintainer verified desktop LLMChat on Unity and StereoKit, including a greeting gesture and explicit motion priority; Android hardware verification pending.

## v0.9.5 (development)

- Unified desktop `settings.json` for motion and Realtime Chat; legacy config readers retained.
- Unity examples/tools are built into the package; shared Milo and VRM registry.
- Settings replaces Getting Started; scene creation windows show the save folder and resulting scene.
- LLMChatStudio separates scene creation from existing-scene integration; conversation controls live in Game view.
- Preserve Android identities and existing core APIs. Unity and Android runtime verification pending.

## v0.9.4 (development)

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

## v0.8.0 — Continuous voice sample

- Add a minimal StereoKit ContinuousVoice sample for repeated spoken motion commands, with VAD, bounded audio buffering, pose-conditioned prefetch and root motion.
- Add optional speech-triggered recording limits and input-tail handling to VoicePcm, retaining the existing recording API.
- Add VAD regression tests, the sample to the desktop solution, make sample-voice, and an actual Linux desktop screenshot.
- Voice generation uses utterance-level HTTP requests; live voice WebSocket and autonomous behavior are not part of this sample.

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

# Monorepo integration (0.3.0)

- Integrate Unity and StereoKit adapters, minimal samples and optional full demos.
- Generate standalone UPM and NuGet distribution artifacts.
- Remove cross-repository submodule dependencies.
- Preserve the previous SDK assembly name, Unity package ID and Android application ID.


## v0.4.0

- Negotiate Engine behavior-v2 with v1 fallback. Separate decode/reservation, confirmed playback and terminal state; use session-scoped event sequences, pose boundaries, state sequences and receipt-based retries.
- Distinguish natural StereoKit completion from pause/stop; report Unity playback lifecycle from the owned player. Retain reconnect and manual interruption semantics.
- Add behavior-v2 mock transport smoke test. Build and runtime validation pending.

## v0.3.0

- Shared canonical VRMA read/write and progressive stream storage, generation/SSE protocol, PCM/WAV, typed pose frames, sparse blending, standard WebSocket connector and common ACK/recovery policy.
- ACKs match transmitted sequence and sample time; a separate decode timeout avoids discarding a motion solely because parsing takes longer than the ACK deferral. Platform-specific TLS behavior stays outside the core.
- Early integrated release: Unity Full Demo and StereoKit desktop operation confirmed by the maintainer; APK generated successfully. Android device execution and Unity player/IL2CPP remain unverified.

## v0.2.2

- Standard user-local .NET SDK, global.json and Makefile development commands. No runtime API changes.

## v0.2.1

- Portable Engine settings JSON parser, size/type validation and serialization.
- No platform-dependent storage or UI; persistence is the caller’s responsibility.
- Add settings smoke checks.

## v0.2.0

- Rename the public namespace to MotionAI.DotNet (breaking source change).
- Add portable mono microphone PCM conversion, RMS VAD and WAV encoding.
- Keep protocol and transport behavior unchanged.

## v0.1.0 (initial development release)

- Extract the VRMA, normalized pose, playback and Engine protocol components from MotionAI-StereoKit.
- Target .NET Standard 2.1 and .NET 10; preserve the original namespace at that time.
- Add reconnect supervisor, fresh-session behavior recovery, successful pose send rate, caption age and recognition status.
- Add localhost WebSocket recovery smoke test.
- Unity and Android integration remain unverified and are not included in this release.
