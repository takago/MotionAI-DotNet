# Quick Start (offline)

[日本語](README.ja.md)

1. Import **Quick Start** from MotionAI SDK for Unity > Samples in Package Manager.
2. In Edit Mode open **Window > MotionAI > Quick Start** (also available from Getting Started).
3. Confirm creation of a new test scene. Save or discard current scene changes when prompted. The tool creates a calibrated test humanoid, assigns `BasicMotion` and the bundled `test-wave.bytes`, sets up a camera and light, saves a unique scene in `Assets/MotionAI-Test`, and enters Play Mode automatically. Look at the Game view. Stop Play Mode to end playback.

No Engine, API key or UniVRM is required. The original synthetic 2-second VRMA is `test-wave.vrma`; `.bytes` makes it a TextAsset. `BasicMotion.cs` is the minimal runtime C# example. To use it manually, create a test humanoid from GameObject > MotionAI > Create test humanoid and attach BasicMotion with the TextAsset.
