# MotionAI-DotNet

> v0.9.18 migration: NuGet `MotionAI.Core` replaces `MotionAI.DotNet`; Unity UPM `jp.takago.motionai.unity` replaces `jp.takago.motionai`. Remove the old package before adding the new one. Update Core imports. v0.9.19 requires VoiceEngine v0.4.0; its old `MotionAI.DotNet.UChat` namespace is replaced by `VoiceEngine.Core.Realtime`. Existing Unity scenes may need recreation.

Android XR: the two apps are LLMChat and MotionTester. From v0.9.18 they use `jp.takago.motionai.llmchat` and `jp.takago.motionai.motiontester`; configuration must be imported again. `make llmchat-config` imports connection and optional audio-setup TTS settings. Quest is the tested device; audio-setup TTS HTTP errors remain under investigation.

For source builds use `git clone --recurse-submodules https://github.com/takago/MotionAI-DotNet.git` or `git submodule update --init --recursive`. GitHub source ZIPs omit submodule contents. Local NuGet consumers also need the [VoiceEngine](https://github.com/takago/VoiceEngine-DotNet) release packages.

> **v0.9.19 development:** install the independent VoiceEngine v0.4.0 UPM first. Source builds use the same pinned submodule. Full duplex/double talk remain experimental; Quest 2 VRM display was verified in LLMChat and Motion Tester development builds; voice, hand tracking and other runtime checks remain pending.

During development run `make unity` and install `external/VoiceEngine-DotNet/dist/Unity/package.json` first, followed by `dist/Unity/package.json`. After both releases, install `https://github.com/takago/VoiceEngine-DotNet.git#upm-v0.4.0` and then the MotionAI Git tag. For local NuGet files run `make voiceengine-pack pack`.

To use audio setup, copy `audio-setup-tts.example.json` to `audio-setup-tts.json` next to your active `settings.json`. Configure an OpenAI-compatible `/v1/audio/speech` endpoint supporting PCM16 WAV, model, voice and API key. Select your microphone and explicitly start audio setup before connecting. Microphone recordings are not uploaded during setup. Keep the TTS configuration private. For Quest, `make llmchat-config` also imports the optional TTS configuration. See [Quest setup](docs/LLMCHAT-ANDROID.md).

[日本語](README.ja.md) · [MotionAI](https://github.com/takago/MotionAI)

Open-source .NET SDK for naturally moving 3D avatars using [VRM-Motion-Engine](https://github.com/takago/VRM-Motion-Engine). A shared Core supports Unity and StereoKit.

**v0.9.19 development — VoiceEngine v0.4.0 API migration.** Further runtime verification required.

LLMChat relaunch was reported normal on a corrected Quest development build. Motion Tester relaunch is not yet hardware-verified. See [Quest XR relaunch](docs/StereoKit/QUEST-XR-RELAUNCH.md).

## Features

- Generate, stream, recognize and replay humanoid motions; autonomous motion and pose recovery.
- Realtime voice/text conversation with optional [Avatar Performance](docs/AVATAR-PERFORMANCE.md): gestures, expressions and floating emotion text.
- Shared Pure C# [AEC and near-end VAD](docs/AEC.md) with automatic calibration and persistent profiles.
- Unity 6, StereoKit, OpenXR and experimental Android/Quest support.

## Quick start

[Interaction design and verification (Japanese)](docs/INTERACTION.ja.md)

**Unity:** install `https://github.com/takago/MotionAI-DotNet.git#upm-v0.9.19` via Package Manager. For development source, run `make unity` and install `dist/Unity/package.json` locally. Install UniVRM 1.0 / UniGLTF, open **Window > MotionAI > Settings**, select a private `settings.json`, and create a sample scene. See the [Unity guide](adapters/MotionAI.Unity/README.md).

**StereoKit (desktop):** from this source tree:

```sh
make setup
(umask 077; cp -n settings.example.json settings.json)
# Configure motion.baseUrl and motion.apiKey in settings.json.
make simple-motion
```

Use `SETTINGS_CONFIG=/path/to/settings.json` to choose a different configuration, and `XR=1` for OpenXR. Configure the `chat` and optionally `llm` / `performance` sections for LLMChat. Keep credentials outside Git and distribution packages.

### Android / Meta Quest

Prebuilt StereoKit/OpenXR apps for Android ARM64 are available from the [v0.9.17 release](https://github.com/takago/MotionAI-DotNet/releases/tag/v0.9.17). No source build or Unity installation is needed.

| App | Purpose | Download |
| --- | --- | --- |
| LLMChat | Realtime conversation and avatar interaction | [APK](https://github.com/takago/MotionAI-DotNet/releases/download/v0.9.17/MotionAI-LLMChat-v0.9.17-arm64.apk) |
| Motion Tester | Offline VRMA playback, motion generation and testing | [APK](https://github.com/takago/MotionAI-DotNet/releases/download/v0.9.17/MotionAI-MotionTester-v0.9.17-arm64.apk) |

Enable developer mode on your Quest, connect via USB, and approve USB debugging. Install Android SDK Platform-Tools on your PC, download the desired APK, and run the corresponding install command in the download directory:

```sh
adb devices
adb install -r MotionAI-LLMChat-v0.9.17-arm64.apk
adb install -r MotionAI-MotionTester-v0.9.17-arm64.apk
```

Launch either app from the headset app library (Unknown Sources), or use the corresponding ADB command:

```sh
adb shell am start -n jp.takago.motionai.llmchat/.MainActivity
adb shell am start -n jp.takago.motionai.motiontester/.MainActivity
```

Both APKs bundle Milo and use development signing. Motion Tester also includes an offline wave animation. Startup and VRM rendering were verified on Quest 2 development builds; voice conversation, hand tracking and other runtime features remain experimental. Online features require reachable HTTPS/WSS services and private connection settings. See [LLMChat setup](docs/LLMCHAT-ANDROID.md), [Motion Tester setup](docs/StereoKit/ANDROID.md) and [Quest verification notes](docs/StereoKit/QUEST-v0.9.16.md).

## Examples

| Example | Unity: Window > MotionAI | StereoKit |
| --- | --- | --- |
| SimpleMotion (single) | SimpleMotion (Single) | `make simple-motion` |
| SimpleMotion (continuous) | SimpleMotion (Continuous) | `make continuous-motion` |
| VoiceMotion | VoiceMotion | `make voice-motion` |
| LLMChat | LLMChat | `make llmchat-stereokit` |
| Motion Tester | Motion Tester | `make motion-tester` |

## Documentation

[Integration](docs/INTEGRATION.md) · [LLMChat](docs/LLMCHAT.md) · [Avatar Performance](docs/AVATAR-PERFORMANCE.md) · [Android](docs/StereoKit/ANDROID.md) · [Quest LLMChat](docs/LLMCHAT-ANDROID.md) · [Development](docs/DEVELOPMENT.md) · [Release checklist](docs/RELEASE.md) · [Refactoring notes](docs/REFACTORING-v0.9.8.md)

Code: MIT. Review [sample asset terms](samples/Shared/assets/README.md) and third-party notices before distribution. Quest 2 VRM display was verified in LLMChat and Motion Tester development builds; voice, hand tracking and IL2CPP remain unverified. Experimental Pure C# AEC is available in both LLMChat samples; see [AEC](docs/AEC.md). Headphones or half duplex remain fallback modes.
