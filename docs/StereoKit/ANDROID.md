# Experimental Android / Quest target

> v0.9.17: [Quest XR relaunch and duplicate-image troubleshooting](QUEST-XR-RELAUNCH.md). LLMChat development build relaunch reported normal; Motion Tester hardware verification pending.

> v0.9.16: [Shared Quest rendering defaults and APK installation](QUEST-v0.9.16.md). Motion Tester rendering improved on a Quest 2 development build; other runtime checks remain pending.

> v0.9.15 update: [Quest 2 startup/rendering verification and remaining limitations](QUEST-v0.9.15.md). The earlier hardware status below describes the prior baseline.

The desktop sample and Android ARM64 app share `samples/MotionTester.StereoKit/MotionTesterApp.cs`; the desktop solution deliberately excludes the Android project so that ordinary `dotnet build` needs no mobile workload. The APK bundles Milo and wave. Android extracts them into app-private storage; there is no desktop CLI on Android. Engine settings can be edited and saved in the XR Engine panel. Use a reachable HTTPS Engine URL (127.0.0.1 is the headset itself). The API key input uses password mode; the app encrypts the entire settings object with an Android Keystore AES-GCM key and stores it in private app storage, not in the APK. TLS verification defaults to enabled. Do not commit a private config. Android cleartext HTTP is disabled in the manifest.

## Import connection settings (no browser)

On the PC, create `settings.json` using `settings.example.json`. Use the actual reachable HTTPS endpoint and your API key. `skipTlsVerification` is supported but weakens security; normally keep it false. The Android manifest prohibits cleartext HTTP; imports and saves on Android require HTTPS.

```sh
adb push settings.json /sdcard/Download/settings.json
```

In MotionTester, disconnect any pose session and finish/cancel active requests or capture. Open **MotionAI Engine**, select **Import settings**, pick the JSON file in the Android system file picker, review the URL and TLS warning, then select **Apply imported settings**. Cancel/discard/invalid input leaves the existing saved settings unchanged. The import does not contact the server; use **Check connection** afterwards. The API key is never displayed in the import preview.

Some XR runtimes may not provide a working system picker or may stop the XR session when another activity is opened. In that case use the app-specific external directory (launch the app once first):

```sh
adb shell mkdir -p /sdcard/Android/data/jp.takago.motionai.motiontester/files
adb push settings.json /sdcard/Android/data/jp.takago.motionai.motiontester/files/settings.json
```

Select **Import ADB settings**, then review and apply. This path does not open another activity and does not require broad storage permissions. ADB access to that directory depends on device firmware. After successful import, remove any transferred plaintext copies:

```sh
adb shell rm -f /sdcard/Download/settings.json
adb shell rm -f /sdcard/Android/data/jp.takago.motionai.motiontester/files/settings.json
```

The encrypted internal settings persist across APK updates with the same package ID/signing key; uninstall, clear-data or a lost Keystore key requires reimport. The old private plaintext migration has been removed. Reimport any saved pre-v0.9.8-dev2 flat settings using a new nested settings.json; manually remove obsolete plaintext files. If decryption fails the app opens with default settings and a warning; it does not overwrite stored data until explicitly saved/imported. The external source is not automatically deleted. Do not distribute private settings or embed them in an APK. File picker, ADB path, encryption and XR lifecycle are not yet tested on hardware.

## Linux development setup

From the repository root, use `make setup-android` (installs .NET if needed and the Android workload). Defaults are `ANDROID_HOME=$HOME/Android/Sdk` and `JAVA_HOME=$HOME/Android/jdk`; override explicitly if needed. Install JDK and Android SDK tools separately. Use `make doctor-android`, and `make android-deps ACCEPT_ANDROID_LICENSES=yes` only after reviewing the licenses. Run `make apk` to build and check the signed APK. No environment script is required. Standard CLI equivalents follow.

```sh
make setup-android
make doctor-android
# Only after reviewing Android SDK licenses:
make android-deps ACCEPT_ANDROID_LICENSES=yes
make apk
adb devices
# adb install -r samples/MotionTester.Android/bin/Release/net10.0-android/android-arm64/publish/jp.takago.motionai.motiontester-Signed.apk
```

Install JDK 21 and Android SDK command-line tools separately. See [development setup](../DEVELOPMENT.md) for SDK selection and [release checklist](../RELEASE.md) for packaging. The APK filename check is not a comprehensive secret scan.

For sideloading, enable developer mode and USB debugging on the headset. Accept the USB debugging prompt. `adb logcat` and Android log tag `MotionAI` help diagnose launch failures. No release signing credentials are bundled; development/debug signing only. Try `adb install -r` first. If signatures differ, uninstall and reinstall; uninstall deletes saved settings, so retain your private settings.json for reimport. Request microphone permission at launch; denying it must still allow local playback. The mic is accessed only after an explicit record action. Test permission denial, recording, cancellation, suspension/resume, networking, headset exit, and persistent settings. Android device camera (including Quest passthrough RGB) is not implemented. An existing Engine-side SRT source can be selected instead. No camera permission is requested.

The integrated v0.3.0 APK was built successfully by the maintainer. Native audio and Android runtime on hardware remain unverified. The Android display version follows the SDK release; the integer ApplicationVersion (versionCode) must increase with every distributed APK. Preserve the application ID and signing identity. StereoKit 0.3.11 is retained to avoid changing the tested desktop renderer; native Android packaging and lifecycle must be confirmed on hardware before claiming Quest support. No MToon, spring bone or morph support in this release.
