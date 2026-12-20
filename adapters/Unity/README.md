# MotionAI SDK for Unity

[日本語](README.ja.md) · [API](Documentation~/API.md) · [User guide](Documentation~/USER-GUIDE.md) · [Limitations](Documentation~/LIMITATIONS.md)

## Quick start

1. In Unity 6 Package Manager choose **Install package from git URL**: `https://github.com/takago/MotionAI-DotNet.git#upm-v0.8.0`.
2. Select the package, open Samples, and import **Quick Start** or **Full Demo** as needed. The SDK alone is sufficient for your own projects. No .NET SDK installation is needed for the distributed UPM package.
3. Use a Humanoid Animator or create a test humanoid via GameObject > MotionAI > Create test humanoid in Edit Mode. Capture a genuine T-pose. Quick Start uses the BasicMotion component and its bundled TextAsset. For Full Demo open Window > MotionAI > MotionAI Unity Demo, select the target, enter Play Mode and use Files > Load bundled test motion > Play. Configure Engine connection for AI features.

For SDK development, run `make unity` at the MotionAI-DotNet repository root and install `dist/Unity/package.json` from disk. Do not install the unbuilt adapter source directly. Existing MotionPlayer and HumanoidRig APIs and original component GUIDs are retained. Remove the former package reference before switching; import Full Demo only once per project. Old imported sample copies can conflict with newer ones. See [integration notes](Documentation~/DOTNET-INTEGRATION.md) for details.
