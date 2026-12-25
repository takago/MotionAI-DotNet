# Quest XR relaunch fix (v0.9.17)

## Evidence and scope

On Quest, LLMChat rendered normally after a cold launch, but could display a duplicate image after relaunch. The captured logs showed new Activity records in the same app process (PID 26872), an OpenXR instance destruction followed by a new initialization in that same process, and `LAUNCH_SINGLE_TASK` already in effect. Repeated `adb shell am force-stop jp.takago.motionai.llmchat` followed by a launch restored normal rendering each time in the maintainer's test of the original APK.

The exact source of the duplicate image (application state, StereoKit, OpenXR runtime or compositor) has not been proven. Two source-level lifetime problems were found: LLMChat called `SK.Shutdown()` after `SK.Run()` had already shut down StereoKit, and Motion Tester cleaned up its own resources after `SK.Run()` shut it down. Both Android Activities also guarded their render threads only per Activity, not per process.

## Changes

- Both shared sample apps use an explicit `SK.Step` loop and one `SK.Shutdown()` in a `finally` after successful initialization. App/audio/motion cleanup takes place first on the renderer thread. The same shutdown ordering is used on desktop; desktop does not recycle its process.
- Both Android apps link `AndroidXrProcess.cs`. The atomic process-wide claim permits only one renderer lifetime per app process. A new Activity arriving before teardown requests the previous renderer to stop and is closed; it cannot replace `SK.AndroidActivity` or start a second renderer.
- Once the renderer returns (including startup errors), the Activity is finished if necessary and **only its own process** is recycled. This is a deliberate Android workaround for the observed same-process relaunch issue, not a proven upstream fix. A launcher tap during shutdown may need to be repeated after the old process has exited. There is no automatic relaunch or timeout-based forced kill while XR is still cleaning up.
- OnPause alone does not request a process exit. System menus, permission prompts and the Motion Tester document picker are not treated as explicit quit operations. If Horizon OS actually ends the XR session while a picker is open, the process will still exit; use the existing ADB settings import fallback in that case.
- SingleTask, application IDs, signing configuration, settings formats, TLS, depth/clipping, SDK and dependency versions are unchanged. The process exit does not remove app data or intentionally affect FortiClient or other applications. The release updates Android display versions and increments both version codes.

Reference: [StereoKit v0.3.11 SK.cs](https://github.com/StereoKit/StereoKit/blob/v0.3.11/StereoKit/SK.cs), `Run`, `Step`, `Shutdown`.

## Build and install

Prefer applying the supplied patch to an existing checkout of the matching source, with its pinned VoiceEngine submodule already available. Check and initialize the submodule if necessary (`git submodule update --init --recursive`). GitHub source ZIPs do not contain the submodule contents or its gitlink revision; the v0.9.16 changelog identifies VoiceEngine v0.2.3. If using the source ZIP alone, obtain that dependency separately (e.g. clone the v0.2.3 tag into `external/VoiceEngine-DotNet`) rather than using its current main branch.

```sh
make llmchat-apk
make llmchat-install
make apk
adb install -r samples/MotionTester.Android/bin/Release/net10.0-android/android-arm64/publish/jp.takago.motionai.motiontester-Signed.apk
```

Keep the same signing key to retain settings. Do not uninstall merely to update. Release APKs use development signing.

## Hardware acceptance tests

First clear any old build's process once, then start the new APK from the Quest launcher. Do not use force-stop between normal relaunch attempts, otherwise the new lifecycle behavior is not being tested.

```sh
adb shell am force-stop jp.takago.motionai.llmchat
adb logcat -c
# Launch from Quest, check the image, then check PID:
adb shell pidof jp.takago.motionai.llmchat
# Quit using the in-app Quit button, then check PID again (expect no output):
adb shell pidof jp.takago.motionai.llmchat
# Relaunch from Quest, check the image and PID (expect a fresh PID).
# Repeat at least five times, then repeat with system Home/Resume and Home/Quit.
adb logcat -d -s MotionAI-XR StereoKit OpenXR_SessionImpl OpenXR_Properties > quest-relaunch.log
```

Expected: one `XR worker start` per PID; a real renderer exit produces `XR worker finished; finish Activity and recycle app process`; a simple resume may retain the original PID. During rapid relaunch, a rejected Activity must not start a second renderer. Retry after teardown if needed. No duplicate image in either eye. Verify microphone permission grant/deny, conversation stop/reconnect on resume, motion playback, saved settings, Motion Tester file import (and ADB fallback), and FortiClient connectivity. Repeat the same tests with `jp.takago.motionai.motiontester`. Check desktop LLMChat/Motion Tester startup and Quit because their shutdown order changed as well.

If the renderer does not return, the lifecycle log will lack `XR worker finished`; collect full logcat and use ADB force-stop as the existing recovery. If duplication persists even with a new PID, investigate the XR runtime/compositor and a minimal StereoKit repro instead of assuming managed-state leakage.

Validation: the maintainer successfully built and installed the corrected LLMChat development APK and reported normal relaunch behavior on Quest. The final versioned APKs, Motion Tester hardware relaunch, desktop runtime and Unity runtime need independent verification.
