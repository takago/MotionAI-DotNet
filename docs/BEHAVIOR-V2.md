# Behavior v2 (experimental)

Since v0.5.0, MotionAI-DotNet uses behavior-v2 exclusively. `EngineSocket` automatically requests `behavior_version: 2` in the pose hello; the pose protocol remains version 1. An Engine that does not advertise `behavior-v2` can still provide poses and recognition, but autonomous/recovery control is unavailable. Engine v0.16.0 is recommended. No legacy ACK or prefetch protocol is used.

- `Poll(busy)` returns a reserved/decoded clip, not a playing clip. Call `ConfirmStarted(clip)` after actual playback starts and `ConfirmFinished(clip)` only at natural completion. Call `StopActive(clip)` on interruption, `RejectActive(reason)` on failure. There is no boolean completion shortcut. The Unity and StereoKit adapters implement these explicit lifecycle calls.
- The terminal boundary uses the last captured pose sequence and current session stopwatch time. The next pose sample is strictly later. State snapshots have monotonic `state_seq`; lifecycle messages retain their `event_seq` until receipt. They are never carried across connections.
- Temporary busy conditions do not increment revision. A mode/policy change or manual interruption invalidates the old clip; reconnect creates a fresh socket, revision and queues. Pose capture, recognition, generation, voice, TLS and native XR integration are unchanged.
- `SupportsBehavior` indicates negotiated v2 support; prefetch is part of that protocol, not a separate capability. The old bool constructor overload and `SupportsBehaviorV2`/`SupportsPrefetch` properties were removed. Rebuild external hosts and Unity packages.

Validation: run `make test` (including BehaviorV2Smoke and RecoverySmoke), `make unity`, and `make apk`. Verify multiple autonomous clips, standing recovery, manual interruption and reconnect in Unity Motion Tester, StereoKit desktop and Android. Run these checks for each release; smoke tests do not replace Unity Editor or Android hardware verification.
