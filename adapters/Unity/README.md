# MotionAI SDK for Unity

> **v0.9.12 development prerelease:** Audio processing has been refactored and the retired three-stage calibration API removed. Audio setup is explicitly initiated. Double-talk detection, full-duplex interruption and residual echo suppression remain experimental; false or missed interruptions and speech-onset loss are possible. Use half duplex for a conservative fallback.

Install `https://github.com/takago/MotionAI-DotNet.git#upm-v0.9.12` in Unity 6 Package Manager and install UniVRM 1.0 / UniGLTF. All examples and tools are installed automatically.

Open **Window > MotionAI > Settings** and choose or create a private `settings.json` outside the Unity project. The Motion Engine tab edits `motion`; Realtime Chat edits `chat`; Avatar Performance configures one analysis LLM and independent gesture, expression and emotion text frequencies. API keys are masked, saved only in the private file, not in Assets or EditorPrefs. The Realtime profile specifies LLM/STT/TTS on the Gateway. Motion Engine offers a `/v1/models` test; Chat validation is local only.

- VRM Models: register imported VRM / Humanoid prefabs.
- SimpleMotion: single / continuous five-second generation.
- VoiceMotion: spoken motion commands; Play and Start listening.
- LLMChat: realtime conversation; Play and Connect.
- Motion Tester: integrated testing, including offline playback. Loads the common configuration when opened.
- LLMChatStudio: create a scene or attach to an existing Humanoid; use Game view for conversation.

Choose a model and folder before creating a scene. Default: `Assets/MotionAI/Scenes`; the exact unique filename is displayed and selected after saving. Existing scenes are never overwritten. Milo is extracted once from the built-in package to `Assets/MotionAI/Models/MotionAI-Milo.vrm` and imported by UniVRM.

For a built player, set `MOTIONAI_SETTINGS` to an external file or provide `settings.json` in the working directory. Explicit environment overrides remain supported. Do not commit credentials. No sample import is necessary.

See [root README](https://github.com/takago/MotionAI-DotNet), [API](Documentation~/API.md), [user guide](Documentation~/USER-GUIDE.md), [architecture](Documentation~/ARCHITECTURE.md), [limitations](Documentation~/LIMITATIONS.md) and [troubleshooting](Documentation~/TROUBLESHOOTING.md).
