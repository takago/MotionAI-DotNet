> Earlier Core documentation; see root README and MIGRATION.md for current layout.

# Integration and recovery

MotionAI-DotNet was extracted from MotionAI-StereoKit v0.6.0-dev, which the maintainer subsequently released as v0.6.0. Existing motion math and protocol classes are retained. Since v0.2.0, the namespace is `MotionAI.DotNet`; update using directives when migrating from v0.1.0. The .NET Standard 2.1 target uses System.Text.Json 10.0.16 and portable HTTP/GLB helpers; the .NET 10 target uses its runtime JSON implementation. Unity integration is implemented in the development adapter and requires a dependency and IL2CPP/AOT audit (reflection-based JSON, managed DLL dependencies, linker preservation and transport support). Do not copy only one DLL and assume it works in Unity. No engine-side changes.

## Thread ownership

On the frame thread call `RecoveringSession.Poll(busy, completed)` then consume `TakePlaybackInterrupted()` (pause any interrupted Engine-owned clip, retain current pose), apply returned motion, and call `Publish(capture, busy)` after applying current pose. For the v2 lifecycle, opt in via the `EngineSocket` constructor overload with `behaviorV2: true`, call `ConfirmStarted(clip)` after successful playback start and `ConfirmFinished(clip)` only at natural completion; call `StopActive(clip)` for interruptions. See [Behavior v2](BEHAVIOR-V2.md). The capture callback receives the new session sequence and monotonic time. `EngineSocket` runs transport asynchronously; pose frames are replaceable, not queued. `BehaviorSession` decodes accepted clips on a worker. Manual actions call `Interrupt`; intentional disconnection calls `Dispose`. Do not poll a disposed session. Do not retain old Socket/SessionId across reconnects. Use explicit pose conditioning if no fresh shared session is available.

## Recovery and diagnostics

- Socket failure, invalid protocol, 20 s ready timeout, or no advancing ACK for 6 s after readiness trigger a new session. Retry delay 1, 2, 4, 8, 15 s (bounded); reset after a fresh ACK. Manually disconnect to stop retrying.
- On failure discard old queues, pending decoded clips, session ID, ACK and revision; preserve requested behavior mode/policy only. The host pauses interrupted autonomous playback. Resume behavior only after the new connection has a fresh ACK and the host is idle. No replay of old commands. Manual interrupt during reconnection clears the desired mode.
- SentHz counts successful pose sends in the trailing two seconds divided by two; not an Engine receipt rate. Pose ACK age indicates receipt freshness. Caption age is based on client receipt/processing, not model execution time. Missing captions after 12 s are a warning, not grounds for reconnecting a healthy socket. The actual cause of the reported recognition stall is unknown.
- TLS verification is on by default; existing explicit development-only bypass remains supported for HTTPS/WSS. Never enable it on untrusted networks. No credentials in the source or test fixtures.
- The library exposes raw incremental SSE events and validated chunks; playback scheduling and device capture are host responsibilities; canonical growing-track storage is shared. It does not add full VRM rendering or Android APK packaging. Engine protocols are documented in the Engine repository.

## Verification

```sh
dotnet build src/MotionAI.DotNet -c Release
dotnet run --project tests/RecoverySmoke -- /path/to/wave.vrma
```

The recovery smoke starts a localhost-only mock WebSocket server and exercises new ACKs, interrupted playback and rearming behavior. The original StereoKit smoke programs are now in this repository under `tests/`; use `make test`. Test with real Engine and multiple avatars, then disconnect/reconnect network during autonomous playback and check the pose TX rate, ACK age, caption age and retry count. Verify manual stop remains effective. The maintainer built the integration and ran the Unity and StereoKit demos; run `make test` again before publication.

### Shared motion and transport boundaries

Use `MotionClip` for completed clips, `StreamingMotion` for validated growing ARDY tracks, and `VrmaWriter` to export the canonical 20-bone authoring skeleton or a static pose. `PoseWire.Frame` returns a typed frame containing 22 required body joints and optionally actual tracked face/finger joints. `EngineSocket` takes an optional connector delegate; the default is `ClientWebSocket`. No platform-specific TLS workaround lives in this library. ACK freshness uses the same sample/receipt/capture rules and transmitted sequence/time validation for every client; the ACK deferral is capped at 1 s and decode at 2.5 s.
