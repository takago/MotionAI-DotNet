# MotionAI-DotNet

[日本語](README.ja.md) · [MotionAI](https://github.com/takago/MotionAI)

Open-source .NET SDK for [VRM-Motion-Engine](https://github.com/takago/VRM-Motion-Engine). Generate, recognize, stream and replay humanoid motions, including pose-conditioned generation and autonomous behavior. Unity and StereoKit adapters share a renderer-independent Core.

**v0.9.0 — early development; behavior-v2 only.** No Git submodules or AI model weights are included.

## VoiceAvatar (experimental)

**Build and run:** [Desktop guide](docs/VOICEAVATAR.md) · [Quest guide](docs/VOICEAVATAR-QUEST.md) · [日本語](docs/VOICEAVATAR.ja.md). For standalone Quest (experimental), build with `make voiceavatar-apk` even without a headset; install and configure later with `make voiceavatar-install` and `make voiceavatar-config`. Quest hardware testing is pending.

Optional **uChatEngine** streams voice/text through an OpenAI-compatible Realtime endpoint and connects function calls to MotionAI. Configure `samples/Shared/avatar.example.json`, then use `make voiceavatar-stereokit`, `make voiceavatar-xr` or `make voiceavatar-unity`. See [VoiceAvatar](docs/VOICEAVATAR.md) and [uChatEngine](docs/UCHAT.md). Use headphones or half duplex; AEC is not included.

## Demos

![Milo running in StereoKit and Unity](docs/images/motionai-stereokit-unity-demo.png)

Milo in two environments using the shared SDK and VRM-Motion-Engine. Left: StereoKit (desktop simulator); right: Unity Full Demo.

## Unity 6

In Package Manager, choose **Install package from git URL**:

```text
https://github.com/takago/MotionAI-DotNet.git#upm-v0.9.0
```

The SDK alone is sufficient for your application; no separate .NET SDK is needed for the published UPM package. Optionally import **Quick Start** (offline playback) or **Full Demo** under Samples. For Full Demo, open Window > MotionAI > MotionAI Unity Demo. Use a Humanoid Animator (or create a test humanoid in Edit Mode) and capture a T-pose. See the [Unity guide](adapters/Unity/README.md).

The Full Demo supports optional VRM 1.0 and GLB/glTF placement via [UniVRM / UniGLTF](https://github.com/vrm-c/UniVRM), including the shared Milo avatar. We gratefully acknowledge the VRM Consortium and the UniVRM developers and contributors (MIT). See the [Full Demo guide](demos/Unity/FullDemo/README.md) and [third-party notices](demos/Unity/FullDemo/THIRD-PARTY-NOTICES.md).

## StereoKit / OpenXR / Android

```sh
git clone https://github.com/takago/MotionAI-DotNet.git
cd MotionAI-DotNet
git checkout v0.9.0
make setup
make sample-stereokit
make run
```

`make sample-stereokit` runs minimal offline playback; `make run` starts the full desktop simulator demo. Use `make xr` for OpenXR or `make apk` after [Android setup](docs/StereoKit/ANDROID.md). A compatible Microsoft .NET 10 SDK in `~/.dotnet` is used by default.

For continuous spoken motion commands, try `make sample-voice` ([Continuous Voice example](samples/StereoKit/ContinuousVoice/README.md)).

## Engine connection

Offline VRMA playback needs no server. AI functions need a reachable, configured Engine. Use an OpenAI-compatible API base URL ending in `/v1` (for example `https://gateway.example/v1`). Connection checks use `/v1/models`; Engine defaults are checked separately. No `/health` endpoint is required. Autonomous/recovery modes require behavior-v2 (Engine v0.16.0 or later recommended); pose streaming remains protocol v1. Keep TLS verification enabled and API keys out of Git. See [integration](docs/INTEGRATION.md) and [behavior-v2](docs/BEHAVIOR-V2.md).

## SDK development

| Directory | Purpose |
|---|---|
| `src/MotionAI.DotNet` | Shared protocol, motion, pose, recovery and PCM |
| `adapters` | Unity SDK and StereoKit rendering adapter |
| `samples`, `demos` | Minimal examples and integrated demos |
| `tests` | Eight smoke programs (Unity Editor tests are in the adapter) |
| `dist` | Generated packages (not committed) |

```sh
make build       # Core: netstandard2.1 and net10.0
make test        # desktop solution and smoke tests
make unity       # local dist/Unity UPM package
make release     # local NuGet and UPM archives; no push
```

Install `dist/Unity/package.json` from disk for Unity SDK development. NuGet packages are distributed through GitHub Releases, not necessarily nuget.org. See [development](docs/DEVELOPMENT.md), [release checklist](docs/RELEASE.md) and [migration](docs/MIGRATION.md).

## Status and license

The maintainer previously confirmed Unity Full Demo and StereoKit desktop operation and APK generation. Recheck each release; Android hardware and Unity player/IL2CPP/AOT support remain unverified. APIs may change. Code is MIT licensed; bundled assets and dependencies have separate terms ([asset notes](samples/Shared/assets/README.md)).
