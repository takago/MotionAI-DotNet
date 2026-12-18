# MotionAI-DotNet integration (v0.3.0)

From the MotionAI-DotNet repository root, `make unity` builds the .NET Standard 2.1 managed dependency closure and stages it in `dist/Unity/Runtime/Plugins/MotionAI-DotNet`. `manifest.json` records the core commit and DLL SHA-256 values. The Unity package is not installable from the patched source alone until this staging step succeeds.

## Shared responsibilities

MotionAI-DotNet owns VRMA reading **and writing**, canonical clip storage, streaming motion storage (`StreamingMotion`), key sampling, sparse rotation blending, pose conditioning, normalized skeleton and joint completion, request fields, SSE framing/event validation, PCM/WAV, standard WebSocket connection, pose ACK/behavior orchestration and recovery. Both hosts use one ACK policy; ACKs must match a transmitted sample sequence and timestamp (1 ms rounding tolerance). An ACK deferral is bounded by `ackWait` (0–1 s); a decode with continuously fresh ACKs has a separate 2.5 s upper bound.

Unity's normal playback holds shared clips or streaming motion and converts just the sampled pose at the renderer boundary. It does not build a second set of Unity keyframes or reparse SSE chunks through Newtonsoft. The public `Pose`, `MotionData`, `Track`, `JObject` callbacks and `VrmaCodec.Read` editing API remain for source compatibility; explicit callers of these APIs may still convert data. `VrmaCodec.Write` delegates to the shared writer; explicit authoring/export preserves the existing 20-bone output, separate from the 22-bone live pose protocol. The shared wire supports optional tracked face/finger joints without requiring them from StereoKit.

Unity retains native UnityWebRequest for HTTP/TLS/main-thread callbacks, Animator overlays and body masks, root motion application, its playback queue/fade state and microphone/live voice orchestration. The standard WebSocket connector is shared; only an explicitly disabled WSS certificate check can use the old Unity-local SslStream/Upgrade adapter. The core knows nothing about Unity, and there is no platform flag in ACK logic. Do not disable TLS verification for untrusted servers. Full HTTP transport, playback queue and voice orchestration unification are outside this revision.

The shared RecoveringSession runs on LateUpdate, after the player. Connection loss stops only Engine-owned playback, invalidates stale state, and attempts reconnect; behavior re-arms after a fresh ACK and an idle host. Manual action interrupts desired behavior. Metrics are per connection and reset on reconnect. Unity's configurable ACK timeout/window/hop/sample rate are retained. Reconnect attempts are visible in the Demo. No stale session IDs are reused.

## Verify before publishing

1. Run `make test` and `make unity` from the repository root. Use `git status` for changed files and commit IDs.
2. Open the local package from the generated `package.json` in Unity 6 Package Manager. Run `make unity-audit UNITY_PROJECT=/path/to/project` from the repository root before import (optional, detects filename collisions; not an assembly compatibility proof). Resolve any Unity/NuGet managed assembly collisions before proceeding; do not delete framework dependencies blindly. Confirm the Console contains no C# errors. Run the existing EditMode tests in the Unity Test Runner (including GLB round-trip, malformed SSE/chunks, voice and pose timing).
3. Use MotionAI Unity Demo with the usual Unity-chan target. Test REST generation, progressive SSE, voice preparation/live microphone, recognition, current/target pose, segmentation, loop/continuous generation, masks, root motion and stopping. Verify normal TLS and explicit trusted development TLS opt-out separately. Disconnect the network during autonomous playback; check that the session reconnects and that manually stopping during reconnect does not resume autonomy. Verify a changed Avatar stops the session.
4. Test StereoKit desktop and Android; use `make apk` for the existing Android build. Test Unity player/IL2CPP separately. Reflection-based System.Text.Json on IL2CPP and dependency compatibility remain unverified; the linker preservation file is not an AOT guarantee.

Local build commands do not push or tag. The Unity HTTP transport remains platform-specific intentionally; the shared .NET HTTP implementation is available to other hosts.
