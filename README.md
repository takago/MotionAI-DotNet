# MotionAI-DotNet

[日本語](README.ja.md) · [MotionAI](https://github.com/takago/MotionAI)

Open-source .NET SDK for [VRM-Motion-Engine](https://github.com/takago/VRM-Motion-Engine). Generate, recognize, stream and replay humanoid motions with a shared renderer-independent Core and Unity/StereoKit adapters.

**v0.9.7 — early development; behavior-v2 only.** No Git submodules or model weights are included.

## Examples

| Example | Unity | StereoKit |
| --- | --- | --- |
| SimpleMotion: single | Window > MotionAI > SimpleMotion (Single) | `make simple-motion` |
| SimpleMotion: continuous | Window > MotionAI > SimpleMotion (Continuous) | `make continuous-motion` |
| VoiceMotion | Window > MotionAI > VoiceMotion | `make voice-motion` |
| LLMChat | Window > MotionAI > LLMChat | `make llmchat-stereokit` |
| Motion Tester | Window > MotionAI > Motion Tester | `make motion-tester` |

SimpleMotion generates five-second clips from text; configure the Settings in Unity or settings.json in StereoKit. VoiceMotion accepts consecutive spoken motion instructions. LLMChat adds realtime voice/text conversation through an OpenAI-compatible Realtime endpoint and optional [Avatar Performance](docs/AVATAR-PERFORMANCE.md): speech-driven gestures, facial expressions and floating emotion text from one analysis request. Motion Tester retains offline VRMA playback and integrated Engine testing.

## Unity 6

In Package Manager choose **Install package from git URL**:

```text
https://github.com/takago/MotionAI-DotNet.git#upm-v0.9.7
```

Install UniVRM 1.0 / UniGLTF. All examples and tools are included in the SDK; no sample import is required. Open **Window > MotionAI > Settings**, select or create a private `settings.json`, and configure Motion Engine and (if needed) Realtime Chat. Open SimpleMotion, VoiceMotion or LLMChat, select Milo or a registered VRM, choose the scene folder, and create the scene. The default folder is `Assets/MotionAI/Scenes`; the resulting path is displayed and selected in Project. Enter Play Mode. See the [Unity guide](adapters/Unity/README.md).

All samples are ordinary package assemblies. The built-in Milo source is stored once and imported into Assets on first use.

## StereoKit / OpenXR / Android

```sh
git clone https://github.com/takago/MotionAI-DotNet.git
cd MotionAI-DotNet
git checkout v0.9.7
make setup
# If needed: (umask 077; cp -n settings.example.json settings.json); chmod 600 settings.json
# Set motion.baseUrl and motion.apiKey in settings.json first.
make simple-motion
make continuous-motion
make voice-motion
make motion-tester
```

All desktop examples use `settings.json`. Use `SETTINGS_CONFIG=/path/to/settings.json` to select another file. Legacy `engine.json` / `avatar.json` and explicit `ENGINE_CONFIG`, `VOICE_CONFIG`, `AVATAR_CONFIG` remain supported. The two SimpleMotion C# files are under `samples/StereoKit/SimpleMotion`. Add `XR=1` for OpenXR instead of the simulator. Use `make xr` for Motion Tester in OpenXR and `make apk` for its Android package. See [Android setup](docs/StereoKit/ANDROID.md), [VoiceMotion](samples/StereoKit/VoiceMotion/README.md), [LLMChat](docs/LLMCHAT.md), [Quest LLMChat](docs/LLMCHAT-QUEST.md), [uChatEngine](docs/UCHAT.md). LLMChat uses the chat section of private `settings.json` and `make llmchat-apk` for its separate experimental Android application. Use headphones or half duplex; AEC is not included.

## Engine connection

AI features need a configured Engine and an API base ending in `/v1`. Offline Motion Tester playback needs no server. Use TLS verification, never commit real keys or local configuration, and use Engine behavior-v2 (v0.16.0 or later recommended) for autonomous/recovery behavior. See [integration](docs/INTEGRATION.md) and [behavior-v2](docs/BEHAVIOR-V2.md).

## Development

`src/MotionAI.DotNet` is Core; `adapters` contains renderer adapters; `samples` contains the three example families; `demos` contains Motion Tester; `tools` contains build and Unity authoring support.

```sh
make build
make test
make unity
make release
```

`make release` builds local packages only. See [development](docs/DEVELOPMENT.md), [release checklist](docs/RELEASE.md), [migration](docs/MIGRATION.md) and [asset terms](samples/Shared/assets/README.md). Code is MIT. Unity player/IL2CPP and Android hardware need separate verification; see the actual release results.
