# v0.9.8 refactoring — historical dev1 notes

The following records the initial dev1 snapshot, not the final release verification. See the root changelog for dev2/dev3 and release status.

Base: v0.9.7 source archive (upstream release commit 3283fac482efd64bf5fe512294baaea53264eaf6). No remote changes or release performed.

- Removed the old speech-only classifier/settings and migrated its arbitration tests to PerformanceSmoke. Gesture decisions belong to PerformanceAnalyzer; body scheduling belongs to AvatarMotionCoordinator. Generation completion and playback completion remain separate. The same motion reservation remains in force until a cancelled worker has drained. Pending gestures and active gestures have separate deadlines. Disconnect clears queued work and continues polling cancellation.
- The performance coordinator uses the motion coordinator as the sole body-admission authority. A superseded response can be reanalyzed after its previous worker completes; at most one worker is in flight. Expression/text remain independent.
- Shared lip weight, expression aliases, head offset and diagnostic test frame. Unity expression reflection and TMP text rendering are separate classes. TMP depth-tested rendering, adaptive model bounds, font and anchor lifecycle, and the test button are retained. Drawing diagnostics are formatted only during a text test.
- StereoKit precomputes sparse nonzero delta indices and retains the dense fallback, full normal normalization and native SetVerts upload. Failed preset loading rolls back its partial mappings and accounting. Original loader meshes must never be mutated. No performance gain has been measured yet.
- Response snapshots are immutable/read-only and cached while unchanged. Idle expression dictionaries are reused. Active expression and text frame allocations remain.
- Desktop launchers use settings.json, SETTINGS_CONFIG (Make) and MOTIONAI_SETTINGS (runtime). The old speechMotion setting and voiceavatar-* Make aliases are retired. The existing Android encrypted storage and its internal motion-only serialization are intentionally unchanged. The historical flat EngineConnectionSettings reader and migration helper remain for the Android storage path and explicit migration; this is not a full removal of every legacy API.
- No package dependency versions were changed. Existing Unity GUIDs and Android application IDs are retained. Android version codes incremented. Model/animation redistribution authorization and actual resolved dependency notices remain release checks.

## Verification required

Run `make test`, `make audit`, `make unity`, then `make llmchat-stereokit` and `make llmchat-unity`. Confirm greetings, dance coexistence, explicit interruption, reconnect, natural playback completion, gesture expiry, expression fades, lip-sync, Japanese text, text test toggle before/after connection, head position and font failure handling. Verify other samples and Motion Tester. Quest and IL2CPP must be tested separately. No runtime or build claim is made for this snapshot.

Remaining work: complete reference/coverage review of all transport, authoring and Android paths; profile renderer allocations and Morph processing on actual hardware; test compiled adapters and resolved package dependencies. Do not publish before verification.
