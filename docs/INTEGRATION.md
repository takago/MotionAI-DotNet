# Integration and recovery

MotionAI-DotNet was extracted from MotionAI-StereoKit v0.6.0-dev, which the maintainer subsequently released as v0.6.0. Existing motion math and protocol classes are retained. Since v0.2.0, the namespace is `MotionAI.DotNet`; update using directives when migrating from v0.1.0. The .NET Standard 2.1 target uses System.Text.Json 10.0.16 and portable HTTP/GLB helpers; the .NET 10 target uses its runtime JSON implementation. Unity integration requires a dependency and IL2CPP/AOT audit (reflection-based JSON, managed DLL dependencies, linker preservation and transport support). Do not copy only one DLL and assume it works in Unity. No engine-side changes.

## Thread ownership

On the frame thread call `RecoveringSession.Poll(busy, completed)` then consume `TakePlaybackInterrupted()` (pause any interrupted Engine-owned clip, retain current pose), apply returned motion, and call `Publish(capture, busy)` after applying current pose. The capture callback receives the new session sequence and monotonic time. `EngineSocket` runs transport asynchronously; pose frames are replaceable, not queued. `BehaviorSession` decodes accepted clips on a worker. Manual actions call `Interrupt`; intentional disconnection calls `Dispose`. Do not poll a disposed session. Do not retain old Socket/SessionId across reconnects. Use explicit pose conditioning if no fresh shared session is available.

## Recovery and diagnostics

- Socket failure, invalid protocol, 20 s ready timeout, or no advancing ACK for 6 s after readiness trigger a new session. Retry delay 1, 2, 4, 8, 15 s (bounded); reset after a fresh ACK. Manually disconnect to stop retrying.
- On failure discard old queues, pending decoded clips, session ID, ACK and revision; preserve requested behavior mode/policy only. The host pauses interrupted autonomous playback. Resume behavior only after the new connection has a fresh ACK and the host is idle. No replay of old commands. Manual interrupt during reconnection clears the desired mode.
- SentHz counts successful pose sends in the trailing two seconds divided by two; not an Engine receipt rate. Pose ACK age indicates receipt freshness. Caption age is based on client receipt/processing, not model execution time. Missing captions after 12 s are a warning, not grounds for reconnecting a healthy socket. The actual cause of the reported recognition stall is unknown.
- TLS verification is on by default; existing explicit development-only bypass remains supported for HTTPS/WSS. Never enable it on untrusted networks. No credentials in the source or test fixtures.
- This does not add incremental SSE chunk playback, full VRM rendering extensions, device capture, or Android APK support. Engine protocols are documented in the Engine repository.

## Verification

```sh
dotnet build src/MotionAI.DotNet -c Release
dotnet run --project tests/RecoverySmoke -- /path/to/wave.vrma
```

The recovery smoke starts a localhost-only mock WebSocket server and exercises new ACKs, interrupted playback and rearming behavior. The original StereoKit smoke programs remain in that repository. Test with real Engine and multiple avatars, then disconnect/reconnect network during autonomous playback and check the pose TX rate, ACK age, caption age and retry count. Verify manual stop remains effective. No C# tests have been executed in the packaging environment (no .NET SDK).
