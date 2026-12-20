# MotionAI-DotNet

An open-source .NET SDK for [VRM-Motion-Engine](https://github.com/takago/VRM-Motion-Engine). Generate, recognize, stream and replay humanoid motions, including autonomous behavior and pose-conditioned generation. Unity and StereoKit adapters, minimal samples and full demos are maintained together; the core has no dependency on either renderer.

**v0.5.0 — behavior-v2 only (early development).** No Git submodules are needed.

## Unity 6: install the SDK

In Unity Package Manager, select **Install package from git URL** and enter:

```text
https://github.com/takago/MotionAI-DotNet.git#upm-v0.5.0
```

Install only the SDK to build your own application. Under Samples, optionally import **Quick Start** (offline playback) or **Full Demo** (interactive Engine controls). For Full Demo, open Window > MotionAI > MotionAI Unity Demo. Use an existing Humanoid Animator or GameObject > MotionAI > Create test humanoid in Edit Mode. Capture a T-pose before playback. See the [Unity package guide](adapters/Unity/README.md).

## StereoKit: build and run

```sh
git clone https://github.com/takago/MotionAI-DotNet.git
cd MotionAI-DotNet
git checkout v0.5.0
make setup             # Microsoft .NET SDK in ~/.dotnet, if needed
make sample-stereokit   # minimal offline playback
make run                # full demo, desktop simulator
```

Use `make xr` for OpenXR or `make apk` for Android (see [Android setup](docs/StereoKit/ANDROID.md)). AI functions require a reachable, configured VRM-Motion-Engine. No AI model weights are included. Keep TLS certificate verification enabled and keep API keys out of Git.

## SDK development and packaging

| Directory | Purpose |
|---|---|
| `src/MotionAI.DotNet` | Core: protocol, VRMA, pose, motion, recovery, PCM |
| `adapters/Unity` | Unity runtime/editor SDK source and tests |
| `adapters/StereoKit` | VRM rendering/retargeting adapter |
| `samples` | Minimal SDK usage examples |
| `demos` | Optional integrated Unity and StereoKit desktop/Android demos |
| `dist` | Generated packages (not source) |

```sh
make                 # build Core, both target frameworks
make test            # build desktop projects and run smoke checks
make unity           # generate dist/Unity UPM package for local installation
make audit           # static release structure checks
make release         # local NuGet + UPM tarball; does not publish
```

Unity SDK developers can install `dist/Unity/package.json` using Package Manager > Install package from disk. NuGet packages (`MotionAI.DotNet`, `MotionAI.StereoKit`) are supplied as GitHub Release assets, not necessarily published to nuget.org. See [development setup](docs/DEVELOPMENT.md), [integration](docs/INTEGRATION.md) and [migration notes](docs/MIGRATION.md).

## Status and license

The maintainer confirmed the integrated Unity Full Demo and StereoKit desktop operation, and successful APK generation. Android hardware behavior and Unity player/IL2CPP/AOT compatibility remain unverified. The SDK is under active development; APIs may change. Source code is MIT licensed; bundled assets and third-party dependencies have their own terms (see [asset notes](samples/StereoKit/assets/README.md)).

### Engine compatibility

Autonomous and recovery modes require `behavior-v2` (Engine v0.16.0 recommended). Pose streaming version 1 and recognition-only connections remain supported. Hosts must use explicit `ConfirmStarted`, `ConfirmFinished`, and `StopActive` calls; `Poll` takes only `busy`. See [Behavior v2](docs/BEHAVIOR-V2.md).
