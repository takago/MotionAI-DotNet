# MotionAI SDK for Unity

[日本語](README.ja.md) · [API](Documentation~/API.md) · [User guide](Documentation~/USER-GUIDE.md) · [Limitations](Documentation~/LIMITATIONS.md)

## Quick start

1. In Unity 6 Package Manager choose **Install package from git URL**: `https://github.com/takago/MotionAI-DotNet.git#upm-v0.9.3`.
2. Open **Window > MotionAI > Getting Started**, select the package in Package Manager > Samples, and import the sample you need.
3. Use the appropriate menu below. The published UPM package does not require a separate .NET SDK.

## Start in Unity Editor

1. In Unity 6, install **MotionAI SDK for Unity** using Package Manager → Install package from git URL (use the versioned installation URL in this README).
2. Open **Window > MotionAI > Getting Started**. It is part of the SDK and works before any sample is imported.
3. In Package Manager, select MotionAI SDK for Unity > Samples and import the sample you need. Return to Getting Started or use its menu directly.

| Sample | Open in Unity | Purpose |
| --- | --- | --- |
| Quick Start | Window > MotionAI > Quick Start | Offline test scene, no Engine or UniVRM required. The minimal C# example is `BasicMotion.cs`. |
| Motion Tester | Window > MotionAI > Motion Tester | Test generation, playback, recognition, voice commands and autonomous behavior. Engine required for AI features. |
| Avatar Studio | Window > MotionAI > Avatar Studio | Create or integrate an AI avatar with realtime voice/text chat. Requires Engine, Realtime API and `avatar.json`. |

When updating, back up old imported sample folders (including `.meta` files) outside `Assets` before importing replacements. Do not import two versions of the same sample; the old Full Demo and VoiceAvatar are now Motion Tester and Avatar Studio. Review scene references when replacing samples. Install UniVRM 1.0/UniGLTF for VRM models. Keep `avatar.json` outside `Assets` and Git.


For SDK development, run `make unity` at the MotionAI-DotNet repository root and install `dist/Unity/package.json` from disk. Do not install the unbuilt adapter source directly. Existing MotionPlayer and HumanoidRig APIs and original component GUIDs are retained. Remove the former package reference before switching; import Motion Tester only once per project. Old imported sample copies can conflict with newer ones. See [integration notes](Documentation~/DOTNET-INTEGRATION.md) for details.
