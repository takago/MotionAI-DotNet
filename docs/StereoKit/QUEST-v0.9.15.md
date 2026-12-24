# Quest 2 verification notes (v0.9.15)

On 2026-12-25 the maintainer observed LLMChat startup and VRM display on Quest 2 with Horizon OS v210 (Android 14). This was a development build, not a complete acceptance test of the release.

- Sideload launch restriction: restarting the headset restored launch access. Android user restrictions were absent; the Meta-side cause was not established.
- `libopenxr_loader.so` missing: set `SKOpenXRLoader=Standard` and reference StereoKit 0.3.11 directly from the Android projects. Verify both ARM64 native libraries in the APK. XA4301 duplicate StereoKitC input warning remains to be investigated.
- `MainActivity.n_onCreate` JNI UnsatisfiedLinkError after rebuilding: disabling `AndroidEnableMarshalMethods` and removing Android bin/obj before rebuilding restored LLMChat startup. Motion Tester uses the same workaround but is unverified on hardware.
- Surface artifacts on several VRMs: D16 depth and `Renderer.SetClip(0.2f, 20.0f)` are the settings retained in the successful development build. Z-fighting is suspected; no independent A/B test was performed. D32 was attempted before a startup failure, but the failure cannot be attributed to D32.
- Optional Meta hand tracking manifest declarations are present; tracking and touch are not yet verified on Quest.
- Milo is the default VRM. Clean the Android bin/obj when changing the bundled model; compare `sha256sum samples/Shared/assets/milo.vrm` with `unzip -p APK assets/avatar.vrm | sha256sum` for LLMChat. Check redistribution authorization before publication.
- Audio, motion, hand tracking, Motion Tester hardware, Unity IL2CPP, and final release runtime regression remain pending.
