> Migrated reference from the former StereoKit repository. Use the root README and Makefile for current build instructions.

## v0.9.13 (local integration candidate)

- Extract the managed audio/Realtime engine to VoiceEngine-DotNet 0.1.0 (Git submodule). No DSP or audio default changes intended. Build and device verification required before publication.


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

## v0.9.3 — package refresh

- Rebuild Android packages with incremented version codes. No new StereoKit runtime features. Quest hardware validation remains pending.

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


# Changelog

## v0.8.4-dev

- Update the pinned MotionAI-DotNet dependency to the shared integration development version; use typed pose frames and the same transmitted-sample ACK policy as all other hosts. Retain desktop and Android frontends.
- Development candidate; build and runtime verification required.

## v0.8.3

- Rename the sample to MotionAI StereoKit Demo, including project paths and sample namespace. Preserve Android package and Engine settings.

## v0.8.2

- Standard .NET SDK setup and Makefile commands for desktop, smoke tests and Android APKs.
- Update the shared library to v0.2.2; no motion or Android runtime changes.

## v0.8.1

- Adopt MotionAI-DotNet v0.2.1 settings parser and validation.
- Android JSON file picker and ADB staging import, with review before apply.
- Android Keystore AES-GCM settings storage and legacy private JSON migration.
- APK build and XR hardware verification required for this update.

## v0.8.0

- Adopt MotionAI-DotNet v0.2.0 and rename imports and smoke projects.
- Native StereoKit microphone with portable 48 kHz to 16 kHz PCM/VAD.
- Shared Motion Studio entry point and experimental Android ARM64 APK project.
- Save Engine settings from the UI. Linux local camera remains optional; Android local camera is not implemented.
- Desktop and Android builds require verification.

## v0.7.0

- Extract MotionAI-DotNet as a pinned Git submodule.
- Reconnect pose sessions and resume behavior only after a fresh ACK.
- Show send rate, caption age and reconnect status.
- Android and Unity migration remain future work.

## v0.6.0 (integration preview)

- Add shared pose-stream-v1 WebSocket, 22-body-bone canonical frames, ACK freshness and recognition captions.
- Add explicit/session-conditioned generation, bounded manual continuous prefetch and Engine behavior/recovery/prefetch with revision and completion ACKs.
- Add Linux FFmpeg microphone capture with optional RMS VAD and 1 s pre-roll; voice multipart API.
- Add live capture API, optional local V4L2 JPEG upload, latest pose interpolation and VRMA retrieval.
- Add optional XR avatar grab handle and VRM extension inventory.
- Keep v0.2.1 TLS configuration, CLI avatar selection and bundled assets.
- Add payload smoke checks and advanced verification guide. No .NET runtime build or XR hardware test was possible in the packaging environment.
- Remaining: within-request SSE playback, full MToon, Spring Bone, expressions and physical XR collision/navigation.

## v0.2.1

- Add explicit, opt-in `skipTlsVerification` for Engine HTTPS requests (disabled by default).
- Show a persistent Engine panel warning and a startup warning when enabled.
- Print full request exception details, including inner exceptions, to the terminal.
- Keep remote HTTP and redirect restrictions unchanged.

## v0.2.0

- Add Engine REST health, models, defaults, text generation and multipart file recognition.
- Add bounded SSE generation with progress, completion validation and cancellation.
- Add in-memory VRMA parsing, background requests, automatic crossfade playback, local VRMA saving and an Engine control panel.
- Add JSON configuration with environment overrides, bundled Milo/wave quick start and mock/live API smoke checks.
- Preserve the v0.1.0 rig and playback implementation. Live pose sessions, partial chunk playback, voice/video and autonomous behavior remain future work.

## 0.1.0 (development preview)

- Initial SDK/Core separation and local VRM/VRMA playback sample.
- Experimental retargeting, normalized pose capture, playback and root displacement.
- CLI smoke project and documentation. Engine networking is not implemented yet.
