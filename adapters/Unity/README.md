# MotionAI SDK for Unity

In Unity 6 Package Manager install `https://github.com/takago/MotionAI-DotNet.git#upm-v0.9.4`, then open Window > MotionAI > Getting Started. Install UniVRM 1.0 / UniGLTF and import the desired sample. Getting Started accepts defaults for new scenes and a shared session key; the scene URL is saved but the masked key is process-only.

- SimpleMotion: single and continuous five-second generation. Create the scene, configure URL and session API key in MotionPlayer Inspector, then enter Play Mode.
- VoiceMotion: spoken motion commands. Create the scene, Play and Start listening.
- LLMChat: realtime conversation. Configure private `avatar.json`, Play and Connect. Includes optional LLMChatStudio.
- Motion Tester: integrated testing including offline VRMA playback.

Back up old samples with their `.meta` files outside Assets; never commit actual keys. The SDK works without samples.

See [root README](https://github.com/takago/MotionAI-DotNet), [API](Documentation~/API.md), [user guide](Documentation~/USER-GUIDE.md), [architecture](Documentation~/ARCHITECTURE.md), [limitations](Documentation~/LIMITATIONS.md) and [troubleshooting](Documentation~/TROUBLESHOOTING.md).
