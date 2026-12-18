# MotionAI-DotNet

A shared, platform-independent C# client library for [VRM-Motion-Engine](https://github.com/takago/VRM-Motion-Engine), by **TAKAGO LAB** (MIT).

- Local VRMA parsing, normalized humanoid poses, motion sampling, blending and playback.
- REST/SSE motion generation and recognition, voice/capture request serialization.
- Realtime pose WebSocket, ACK freshness, autonomous playback coordination and reconnection.
- No Unity, StereoKit, Android, native renderer, device capture or AI model dependency.

## Quick Start

On Linux, run `make setup` once if the SDK is missing, then `make` to build and `make test` for local checks. For all commands and SDK configuration see [development setup](docs/DEVELOPMENT.md). Standard .NET CLI commands also work:

```sh
dotnet build src/MotionAI.DotNet -c Release
```

Reference `src/MotionAI.DotNet/MotionAI.DotNet.csproj` from a .NET application. The assembly is `MotionAI.DotNet`; the namespace is `MotionAI.DotNet` (breaking change from v0.1.0).

```csharp
using MotionAI.DotNet;
var clip = MotionClip.Read("wave.vrma");
var player = new MotionPlayer();
player.Play(clip);
player.Update(0.016f);
HumanoidPose pose = player.Current;
```

See [integration and recovery](docs/INTEGRATION.md) for realtime use, platform boundaries and verification. The library targets .NET Standard 2.1 and .NET 10; Unity/IL2CPP and Android integration are future work. This development version requires build and runtime verification; no Unity integration or NuGet publication is claimed.

Portable `EngineConnectionSettings` parses bounded JSON and validates connection parameters. Applications own persistence and credential protection.
