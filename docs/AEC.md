# Acoustic echo cancellation (AEC)

The canonical DSP, setup and diagnostics specification is now in the [VoiceEngine-DotNet AEC guide](../external/VoiceEngine-DotNet/docs/AEC.md). In MotionAI, configure `chat.Client_Internal_Param` in `settings.json` and use `audio-setup-tts.json` in the same directory for explicit audio setup. Current saved profiles and device keys are unchanged.

```sh
make test-aec
make test-audio-parity
make llmchat-stereokit
make llmchat-unity
```

Full duplex and double talk remain experimental. Use half duplex or headphones if needed. See [LLMChat setup](LLMCHAT.md).
