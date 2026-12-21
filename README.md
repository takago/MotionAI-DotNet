# MotionAI-DotNet

[日本語](README.ja.md) · [MotionAI](https://github.com/takago/MotionAI)

Open-source .NET SDK for [VRM-Motion-Engine](https://github.com/takago/VRM-Motion-Engine). Generate, recognize, stream and replay humanoid motions with a shared renderer-independent Core and Unity/StereoKit adapters.

**v0.9.4 — early development; behavior-v2 only.** No Git submodules or model weights are included.

## Examples

| Example | Unity | StereoKit |
| --- | --- | --- |
| SimpleMotion: single | Window > MotionAI > SimpleMotion > Single | `make simple-motion` |
| SimpleMotion: continuous | Window > MotionAI > SimpleMotion > Continuous | `make continuous-motion` |
| VoiceMotion | Window > MotionAI > VoiceMotion | `make voice-motion` |
| LLMChat | Window > MotionAI > LLMChat | `make llmchat-stereokit` |
| Motion Tester | Window > MotionAI > Motion Tester | `make motion-tester` |

SimpleMotion generates five-second clips from text; configure the MotionPlayer Inspector in Unity or engine.json in StereoKit. VoiceMotion accepts consecutive spoken motion instructions. LLMChat adds realtime voice/text conversation through an OpenAI-compatible Realtime endpoint. Motion Tester retains offline VRMA playback and integrated Engine testing.

## Unity 6

In Package Manager choose **Install package from git URL**:

```text
https://github.com/takago/MotionAI-DotNet.git#upm-v0.9.4
```

Open **Window > MotionAI > Getting Started**, optionally set the common URL and masked session key, import the needed sample, and create its Milo scene. For SimpleMotion and VoiceMotion, change the per-scene URL in the MotionPlayer Inspector and enter the masked session API key before Play. The key is shared by the Editor process and is not stored in scenes or assets; re-enter it after restarting the Editor unless inherited from the environment. Install UniVRM 1.0 / UniGLTF before importing VRMs. The SDK alone requires neither the .NET SDK nor imported samples. The optional Unity-only **LLMChatStudio** is included with the LLMChat import; its source and CLI construction support live under `tools/Unity/LLMChatStudio`. See the [Unity guide](adapters/Unity/README.md).

Back up old imported samples (including `.meta`) outside Assets before replacing them. Do not import two versions of the same sample. Runtime component names and existing SDK GUIDs are retained; removed offline-only sample assets are not reassigned to online samples.

## StereoKit / OpenXR / Android

```sh
git clone https://github.com/takago/MotionAI-DotNet.git
cd MotionAI-DotNet
git checkout v0.9.4
make setup
# If needed: cp -n engine.example.json engine.json; chmod 600 engine.json
# Set baseUrl and apiKey in engine.json first.
make simple-motion
make continuous-motion
make voice-motion
make motion-tester
```

The three motion examples share `engine.json`; use `ENGINE_CONFIG=/path/to/engine.json` to select another file. Existing `VOICE_CONFIG` and environment overrides remain supported. The two SimpleMotion C# files are under `samples/StereoKit/SimpleMotion`. Add `XR=1` for OpenXR instead of the simulator. Use `make xr` for Motion Tester in OpenXR and `make apk` for its Android package. See [Android setup](docs/StereoKit/ANDROID.md), [VoiceMotion](samples/StereoKit/VoiceMotion/README.md), [LLMChat](docs/LLMCHAT.md), [Quest LLMChat](docs/LLMCHAT-QUEST.md), [uChatEngine](docs/UCHAT.md). LLMChat uses private `avatar.json` and `make llmchat-apk` for its separate experimental Android application. Use headphones or half duplex; AEC is not included.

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
