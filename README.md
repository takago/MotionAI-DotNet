# MotionAI-DotNet

> **v0.9.11 development prerelease:** Audio setup is explicitly initiated. Double-talk detection, full-duplex interruption and residual echo suppression are experimental; false or missed interruptions remain possible. Use half duplex for a conservative fallback. Audio processing refactoring is planned.

To use audio setup, copy `audio-setup-tts.example.json` to `audio-setup-tts.json` next to your active `settings.json`. Configure an OpenAI-compatible `/v1/audio/speech` endpoint supporting PCM16 WAV, model, voice and API key. Select your microphone and explicitly start audio setup before connecting. Microphone recordings are not uploaded during setup. Keep the TTS configuration private. Quest TTS configuration transfer is not implemented.

[日本語](README.ja.md) · [MotionAI](https://github.com/takago/MotionAI)

Open-source .NET SDK for naturally moving 3D avatars using [VRM-Motion-Engine](https://github.com/takago/VRM-Motion-Engine). A shared Core supports Unity and StereoKit.

**v0.9.10 — development release; behavior-v2 only.** Local touch reactions and Realtime touch speech, gaze and idle animation; AEC/VAD unchanged from v0.9.9. Automatic audio calibration failure has been reported; Quest and IL2CPP remain unverified.

## Features

- Generate, stream, recognize and replay humanoid motions; autonomous motion and pose recovery.
- Realtime voice/text conversation with optional [Avatar Performance](docs/AVATAR-PERFORMANCE.md): gestures, expressions and floating emotion text.
- Shared Pure C# [AEC and near-end VAD](docs/AEC.md) with automatic calibration and persistent profiles.
- Unity 6, StereoKit, OpenXR and experimental Android/Quest support.

## Quick start

[Interaction design and verification (Japanese)](docs/INTERACTION.ja.md)

**Unity:** install `https://github.com/takago/MotionAI-DotNet.git#upm-v0.9.11` via Package Manager. For development source, run `make unity` and install `dist/Unity/package.json` locally. Install UniVRM 1.0 / UniGLTF, open **Window > MotionAI > Settings**, select a private `settings.json`, and create a sample scene. See the [Unity guide](adapters/Unity/README.md).

**StereoKit:** from this source tree:

```sh
make setup
(umask 077; cp -n settings.example.json settings.json)
# Configure motion.baseUrl and motion.apiKey in settings.json.
make simple-motion
```

Use `SETTINGS_CONFIG=/path/to/settings.json` to choose a different configuration, and `XR=1` for OpenXR. Configure the `chat` and optionally `llm` / `performance` sections for LLMChat. Keep credentials outside Git and distribution packages.

## Examples

| Example | Unity: Window > MotionAI | StereoKit |
| --- | --- | --- |
| SimpleMotion (single) | SimpleMotion (Single) | `make simple-motion` |
| SimpleMotion (continuous) | SimpleMotion (Continuous) | `make continuous-motion` |
| VoiceMotion | VoiceMotion | `make voice-motion` |
| LLMChat | LLMChat | `make llmchat-stereokit` |
| Motion Tester | Motion Tester | `make motion-tester` |

## Documentation

[Integration](docs/INTEGRATION.md) · [LLMChat](docs/LLMCHAT.md) · [Avatar Performance](docs/AVATAR-PERFORMANCE.md) · [Android](docs/StereoKit/ANDROID.md) · [Quest LLMChat](docs/LLMCHAT-QUEST.md) · [Development](docs/DEVELOPMENT.md) · [Release checklist](docs/RELEASE.md) · [Refactoring notes](docs/REFACTORING-v0.9.8.md)

Code: MIT. Review [sample asset terms](samples/Shared/assets/README.md) and third-party notices before distribution. Quest hardware and IL2CPP are not verified for this development version. Experimental Pure C# AEC is available in both LLMChat samples; see [AEC](docs/AEC.md). Headphones or half duplex remain fallback modes.
