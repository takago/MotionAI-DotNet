# RealtimeEngine (experimental)

A small optional Realtime WebSocket client in `VoiceEngine.Core.Realtime`, not a separate ASR/LLM/TTS stack. The server handles VAD, transcription, conversation history, language-model inference and speech synthesis. The client streams 24 kHz mono signed little-endian PCM16 and receives audio deltas. Tested protocol target (design): OpenAI-Compat-Gateway GA-style Realtime events; direct OpenAI interoperability is a compatibility goal, not established by tests in this bundle. No new native AEC dependencies.

## Use

Create `RealtimeEngine` with `RealtimeSettings`, register zero or more `RealtimeTool` instances before `ConnectAsync`, send PCM using `SendPcm`, and read the `Audio` FIFO on the audio thread or frame thread. `SendText` returns false while a response is busy; retry manually. `Interrupt` cancels the current response and clears local audio. `Dispose` ends the connection; create a new engine instance to reconnect. Server conversation history is session-scoped and is not restored across a reconnect. The shipped device adapters use experimental AEC full duplex by default. Set `chat.Client_Internal_Param.audioMode` to `halfDuplex` to suppress microphone transmission while responding or playing audio, or to `fullDuplex` for raw full duplex (headphones). See [AEC](AEC.md). `SendPcm` is the low-level raw transport; adapters call `AudioProcessing.BeginCapture`, publish render samples with `WriteRender`, and call `SendCapturedPcm` for AEC. General noise suppression is not included. Server ASR partials depend on the provider.

The shared `VoicePcmEncoder` retains the old 16 kHz/512-sample default and adds 24 kHz/20 ms frames. It accepts interleaved float samples. `AudioBuffer` is bounded; overflow stops the session instead of silently skipping parts of the answer. Live input has a separate bounded queue. Stale response audio is ignored after cancellation. VoiceEngine v0.4.1 sends conversation-item truncation using estimated playback position; device-specific latency still needs runtime verification. Native mixer buffers can take a short time to drain. Reconnect after protocol/time-out failures; accepted motion jobs are not automatically retried. Unity and StereoKit own device permissions and renderer updates.

In `chat.OpenAI_RealtimeAPI_Param`, server VAD settings: threshold 0.45, prefix 1000 ms, silence 250 ms. VoiceEngine v0.4.1 uses standard Realtime events without Gateway-specific flags. Configure speech onset in the Gateway profile. Leave the transcription model empty for the Gateway default or specify a registered permitted model; for OpenAI use a supported model and voice. Keep TLS verification enabled; trusted-development exceptions are explicit. Never ship API keys inside an app or commit them to Git. Environment variables are convenient for local development, not a production authentication mechanism.

## Function calling

Tools are executed only after a completed response, using `call_id` for at-most-once execution within the session. The results are returned using `function_call_output` before requesting continuation. Tool dispatch is separate from WebSocket receive; rendering code is never called from the transport worker. The Avatar layer registers the built-in motion tools and runs their callbacks on the host thread through `AvatarSession.Tick`. A queued motion is not guaranteed to have started; check `get_motion_status`. Existing behavior-v2 sessions still own pose ACKs and autonomous motion state.

## Test status

`make test` includes RealtimeSmoke (PCM and fake WebSocket events). This is not a substitute for Gateway interoperability, microphone and headset tests. See [LLMChat](LLMCHAT.md).
