# MotionAI-DotNet

[日本語](README.ja.md) · [Download v0.9.19](https://github.com/takago/MotionAI-DotNet/releases/tag/v0.9.19) · [MIT License](LICENSE)

**A C#/.NET SDK for conversational, naturally moving VRM avatars.** Share motion processing across Unity and StereoKit, with ready-to-use Android/OpenXR applications and examples.

## What you can do

- **Generate and play motions:** turn text or spoken commands into humanoid motions; load and play VRMA clips, including streamed motion generation.
- **Build conversational avatars:** combine realtime voice/text conversation with gestures, expressions, lip sync and floating emotion text. [Avatar Performance](docs/AVATAR-PERFORMANCE.md) provides configurable performance frequencies.
- **Recognize poses and drive autonomous behavior:** stream the current pose to a server for recognition, behavior control and pose recovery.
- **Handle voice interaction:** [VoiceEngine-DotNet](https://github.com/takago/VoiceEngine-DotNet) provides AEC, VAD, interruption and calibration. Full duplex and double talk are experimental.
- **Share an SDK across platforms:** Unity 6, StereoKit desktop/OpenXR and Android ARM64 XR applications use shared motion processing.

Motion generation and recognition require [VRM-Motion-Engine](https://github.com/takago/VRM-Motion-Engine). Realtime conversation requires a compatible server such as [OpenAI-Compat-Gateway](https://github.com/takago/OpenAI-Compat-Gateway). Servers and AI models are not included. **Local VRMA playback works without a server.**

## Try it now: applications and examples

| App / example | Purpose | Unity | StereoKit (PC) | Android XR |
| --- | --- | --- | --- | --- |
| LLMChat | Realtime conversation and avatar interaction | Yes | Yes | [APK](https://github.com/takago/MotionAI-DotNet/releases/download/v0.9.19/MotionAI-LLMChat-v0.9.19-arm64.apk) |
| MotionTester | VRMA playback, motion generation and recognition experiments | Yes | Yes | [APK](https://github.com/takago/MotionAI-DotNet/releases/download/v0.9.19/MotionAI-MotionTester-v0.9.19-arm64.apk) |
| SimpleMotion | Single and continuous text-driven motion generation | Yes | Yes | — |
| VoiceMotion | Spoken motion commands | Yes | Yes | — |

### Android / Meta Quest: install an APK

No Unity or .NET SDK installation is required. Enable developer mode and USB debugging on Quest, install ADB (Android SDK Platform-Tools) on your PC, and download the desired APK from the table above.

```bash
adb devices
# Install the APK(s) you downloaded.
adb install -r MotionAI-LLMChat-v0.9.19-arm64.apk
adb install -r MotionAI-MotionTester-v0.9.19-arm64.apk
```

Launch the app from the headset's app library (Unknown Sources). MotionTester includes a VRM avatar and a VRMA clip for offline playback. Online features require HTTPS/WSS services reachable from the headset and private connection settings.

To provision LLMChat, obtain the settings transfer tool with the following commands; no source build is required. Create a private `settings.json` using [the example](settings.example.json), with your actual URLs, model names and keys.

```bash
git clone --branch v0.9.19 https://github.com/takago/MotionAI-DotNet.git
cd MotionAI-DotNet
make llmchat-config SETTINGS_CONFIG=/absolute/path/to/settings.json ADB=adb
adb shell pm grant jp.takago.motionai.llmchat android.permission.RECORD_AUDIO
```

Start the conversation in the app. Optional calibration TTS settings can also be transferred. See [LLMChat setup](docs/LLMCHAT-ANDROID.md) and [MotionTester setup](docs/StereoKit/ANDROID.md). Upgrading from v0.9.17 or earlier requires provisioning the new application IDs again.

### Unity: install via Package Manager

In Unity 6 Package Manager, choose **Add package from git URL** and install these packages in order. Install UniVRM 1.0 / UniGLTF as well.

1. VoiceEngine v0.4.0: `https://github.com/takago/VoiceEngine-DotNet.git#upm-v0.4.0`
2. MotionAI v0.9.19: `https://github.com/takago/MotionAI-DotNet.git#upm-v0.9.19`

Open **Window > MotionAI > Settings** to create or select a private settings file. Use the examples under **Window > MotionAI** to select a model and create a scene. For LLMChat, enter Play mode and start the connection. Try the bundled model before switching to your own VRM. See the [Unity guide](adapters/MotionAI.Unity/README.md).

### StereoKit: try the Linux desktop examples

You need the .NET 10 SDK and a graphics environment supported by StereoKit. `make setup` installs the SDK in your user directory.

```bash
sudo apt install git make curl python3
git clone --branch v0.9.19 --recurse-submodules https://github.com/takago/MotionAI-DotNet.git
cd MotionAI-DotNet
make setup
(umask 077; cp -n settings.example.json settings.json)
make motion-tester
```

MotionTester starts with the bundled VRM and VRMA. Configure `motion` in `settings.json` for online motion generation, and `chat` for realtime conversation.

```bash
make simple-motion       # Text-to-motion
make continuous-motion   # Continuous motion generation
make voice-motion        # Spoken motion commands
make llmchat-stereokit   # Avatar conversation
```

Set `VRM=/path/to/avatar.vrm` for your own avatar and `VRMA=/path/to/motion.vrma` for a custom MotionTester clip. Use `make llmchat-xr` for XR conversation and `make xr` for XR MotionTester. See [LLMChat configuration and operation](docs/LLMCHAT.md).

## Connection settings and audio calibration

| Section | Purpose |
| --- | --- |
| `motion` | Motion generation/recognition server URL, models and API key |
| `chat.OpenAI_RealtimeAPI_Param` | Realtime WSS URL, model and API key |
| `chat.Client_Internal_Param` | Audio processing, AEC and connection options |
| `llm` / `performance` | Optional performance-analysis LLM and gesture/expression frequencies |

The endpoints in [settings.example.json](settings.example.json) are examples; replace them with your own. Set `chat.Client_Internal_Param.audioMode` to `halfDuplex` for an initial conversation test. For audio calibration, copy [audio-setup-tts.example.json](audio-setup-tts.example.json) to `audio-setup-tts.json` beside your active settings file and configure a PCM16 WAV-capable TTS endpoint. See [AEC](docs/AEC.md). Keep credentials out of Git and distributions.

## Integrate into your own .NET application

| Package | Purpose |
| --- | --- |
| `MotionAI.Core` | VRMA loading, pose sampling, transport and motion management (.NET Standard 2.1 / .NET 10) |
| `MotionAI.StereoKit` | StereoKit adapter (.NET 10) |
| `jp.takago.motionai.unity` | Unity adapter, editor tools and examples (UPM) |

NuGet packages are distributed on GitHub Releases, not NuGet.org. With the .NET 10 SDK and GitHub CLI (`gh`), create a console project and install local packages:

```bash
mkdir MotionDemo && cd MotionDemo
dotnet new console -f net10.0
mkdir packages
gh release download v0.9.19 -R takago/MotionAI-DotNet --pattern '*.nupkg' --dir packages
gh release download v0.4.0 -R takago/VoiceEngine-DotNet --pattern '*.nupkg' --dir packages
dotnet add package MotionAI.Core --version 0.9.19 --no-restore
dotnet restore --source "$PWD/packages" --source https://api.nuget.org/v3/index.json
```

Minimal `Program.cs`: load a VRMA clip and sample a pose without a server.

```csharp
using MotionAI.Core;

var clip = MotionClip.Read(args[0]);
var pose = clip.Sample(clip.Duration / 2);
Console.WriteLine($"{clip.Duration:F2} s, {pose.Rotations.Count} bones");
```

Run `dotnet run --no-restore -- /path/to/motion.vrma`. Add `MotionAI.StereoKit` in the same way for StereoKit rendering, or use the UPM packages above in Unity. Core handles motion and transport; rendering is the responsibility of the adapters. See [integration API and architecture](docs/INTEGRATION.md).

## Development and repository layout

```text
src/MotionAI.Core/            Shared library
adapters/MotionAI.Unity/      Unity adapter
adapters/MotionAI.StereoKit/  StereoKit adapter
adapters/MotionAI.Android/    Shared Android implementation
samples/                      Applications and examples (App.Platform)
external/VoiceEngine-DotNet/  Voice library (submodule)
tests/  tools/  docs/          Tests, build tools and documentation
```

```bash
make audit && make test
make voiceengine-pack && make pack  # NuGet
make unity                         # Local UPM packages
make llmchat-unity                 # Try LLMChat in Unity Editor
```

Android source builds require the Android SDK, JDK and .NET Android workload. Use `make setup-android` and `make doctor-android`, then `make llmchat-apk` / `make motiontester-apk`. See [development setup](docs/DEVELOPMENT.md) and [release process](docs/RELEASE.md). GitHub's automatically generated source ZIP omits submodule contents; use a recursive clone for source builds.

## Limitations and migration

- Unity and Quest development builds of v0.9.19 were exercised by the maintainer. This does not constitute exhaustive validation of the final UI, all XR devices, IL2CPP/AOT or hand tracking.
- Android XR is experimental. An audio calibration TTS communication failure has been reported and is not confirmed fixed. Full-duplex AEC also depends on the device and acoustic environment; use half duplex or headphones if needed.
- Since v0.9.18 use NuGet `MotionAI.Core` and UPM `jp.takago.motionai.unity`. Remove the old UPM package first and update C# imports. Existing Unity scenes may need recreation. v0.9.19 uses the [VoiceEngine v0.4.0 API](https://github.com/takago/VoiceEngine-DotNet/blob/v0.4.0/docs/API-MIGRATION-v040.md).

## Documentation and license

[Unity](adapters/MotionAI.Unity/README.md) · [LLMChat](docs/LLMCHAT.md) · [Android XR](docs/LLMCHAT-ANDROID.md) · [Interaction design (Japanese)](docs/INTERACTION.ja.md) · [Avatar Performance](docs/AVATAR-PERFORMANCE.md) · [AEC](docs/AEC.md) · [Changelog](CHANGELOG.md)

Code is MIT licensed. Review the [bundled asset terms](samples/Shared/assets/README.md) and third-party notices separately before redistribution.
