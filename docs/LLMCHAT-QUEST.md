# LLMChat on Meta Quest (experimental)

> v0.9.17: [XR relaunch fix and testing](StereoKit/QUEST-XR-RELAUNCH.md). LLMChat development build relaunch reported normal.

> v0.9.16: [Shared Quest rendering defaults and APK installation](StereoKit/QUEST-v0.9.16.md). Motion Tester rendering improved on a Quest 2 development build; other runtime checks remain pending.

> v0.9.15 update: [Quest 2 startup/rendering verification and remaining limitations](StereoKit/QUEST-v0.9.15.md). The earlier hardware status below describes the prior baseline.

[日本語・詳細手順](LLMCHAT-QUEST.ja.md) | [Desktop and shared settings](LLMCHAT.md)

Standalone Android ARM64 / OpenXR app sharing the desktop StereoKit VoiceAvatar code. Package ID `jp.takagolab.voiceavatar` is distinct from the existing `make apk` MotionAI Demo. The PC is not needed after installation, but the headset needs network access to the Realtime Gateway and Motion Engine. Desktop VoiceAvatar was exercised by the maintainer; Quest APK build and hardware operation are **not yet verified**.

## Before the headset is available

From the repository root, with the Quest development patch applied:

```sh
make doctor-android
# Only if the .NET Android workload is missing:
make setup-android
# If SDK packages are missing, after reviewing the licenses:
make llmchat-android-deps ACCEPT_ANDROID_LICENSES=yes
make llmchat-apk
```

Use the existing official .NET SDK under `~/.dotnet`, Android SDK under `~/Android/Sdk`, and JDK 21 under `~/Android/jdk` (override `ANDROID_HOME` / `JAVA_HOME` if necessary). No USB connection is needed for the APK build. Output:

```
samples/StereoKit/LLMChat.Android/bin/Release/net10.0-android/android-arm64/publish/jp.takagolab.voiceavatar-Signed.apk
```

This is a development-signed APK. The build checks for ARM64 libraries, the VRM asset and private configuration filenames (not a comprehensive secret scan). Default model is Milo; use `make llmchat-apk VRM=/absolute/path/avatar.vrm` for another model.

## Configuration

Reuse the working desktop `settings.json` or follow [shared setup](LLMCHAT.md). `motion.baseUrl` must be HTTPS (normally ending `/v1`); `chat.OpenAI_RealtimeAPI_Param.url` must be WSS (normally `/v1/realtime`). Both must be reachable from Quest itself. Loopback addresses are rejected; a PC-only VPN is not shared automatically. Verify DNS, routing, firewall, keys and Realtime profile name (`chat.OpenAI_RealtimeAPI_Param.model`). TLS verification should remain enabled. The usual `MOTION_API_BASE_URL`, `MOTION_API_KEY`, `UCHAT_URL`, `UCHAT_MODEL`, `UCHAT_API_KEY` environment overrides are applied at transfer time. Reasoning effort is set on the Gateway Realtime profile. Experimental AEC full duplex is the default; set `chat.Client_Internal_Param.audioMode` to `halfDuplex` if feedback remains. See [AEC](AEC.md). Quest performance and audio timing are not verified.

## Install and launch later

Enable developer mode and USB debugging, connect with a data cable, and approve USB debugging in the headset.

```sh
export PATH="$HOME/Android/Sdk/platform-tools:$PATH"
adb devices -l
# If the APK has already been built:
make llmchat-install
make llmchat-config
# Or build, install, transfer config and launch in one command:
# make llmchat-quest
```

The device must show `device`, not `unauthorized`. For multiple devices set `ANDROID_SERIAL`. Override `ADB` or `SETTINGS_CONFIG` as needed, for example `make llmchat-config SETTINGS_CONFIG=settings.local.json`. Allow microphone permission, then select Connect in the XR UI. Successful ADB launch is not proof of successful import or XR initialization. Verify the headset and log. After successful setup, launch **MotionAI LLMChat** from the headset's app list without a PC.

## Operation and updates

Use Connect, speech/text, Mute microphone, Interrupt response, Disconnect and Quit. Try greeting, waving, walking and stopping. View settings controls lighting, avatar position/yaw, the 1 m grid, and floor calibration (1.4 m corresponds to zero floor offset); Save view persists the headset's local presentation settings. Japanese text relies on Android system font availability. On pause the app requests disconnection on the next frame; reconnect after resume. If microphone access was denied, grant it and restart. Test headset removal, resume and network interruptions on hardware.

- Config-only changes: `make llmchat-config` (force-stops, stages and starts the app; no rebuild).
- Source/model updates: `make llmchat-apk` then `make llmchat-install`; same package/signature preserves settings. Keep versionCode increasing for distributed releases. Uninstall or clear-data deletes settings.
- Relaunch with saved config: `adb shell am start -n jp.takagolab.voiceavatar/.MainActivity`.

## Private settings

No API key is embedded in the APK. A host temporary file (0600) is transferred to `/sdcard/Android/data/jp.takagolab.voiceavatar/files/settings.json`. On startup, the app validates it, encrypts it with Android Keystore AES-GCM into private `avatar.settings.enc`, and removes the staging file after the import attempt. An invalid import preserves the old encrypted file but aborts that launch; reopen to use old settings. If staging fails before the import or permission is pending, plaintext may remain. On abandoned setup remove it:

```sh
adb shell rm -f /sdcard/Android/data/jp.takagolab.voiceavatar/files/settings.json
```

View preferences are a separate internal `avatar.view.json`; PC view settings are not transferred automatically. Do not commit private files or distribute personal settings.

## Troubleshooting

| Symptom | Action |
|---|---|
| Build missing workload / SDK | `make setup-android` / `make doctor-android`; install dependencies after license review |
| ADB unauthorized | Approve USB debugging in the headset |
| Staging folder unavailable | Launch the installed app once, then retry `make llmchat-config` |
| App closes at startup | Check config import and OpenXR initialization in logs |
| Connect fails | Verify HTTPS/WSS, profile, credentials, certificate and Quest network |
| No microphone | Grant permission, restart, unmute |
| Feedback | Use half duplex, lower volume or use headphones |
| Missing Japanese glyphs | Android system font availability |
| Floor mismatch | Check Quest floor/boundary calibration and Floor calibration slider |

```sh
adb logcat -s VoiceAvatar
# Existing log only:
adb logcat -d -s VoiceAvatar
```

Remove credentials and private URLs from shared logs. Do not uninstall just to resolve a signature mismatch without preserving settings.

## Hardware acceptance checklist

- [ ] Build, install, launch and microphone permission
- [ ] Config import, staging cleanup and persistence after restart
- [ ] Voice/text conversation, motion instructions, stop and autonomy
- [ ] Mute, interrupt, half duplex and disconnect
- [ ] Japanese glyphs, grid, floor alignment, view settings and persistence
- [ ] Pause/resume, network interruption and exit
- [ ] Update install preserves settings

AEC is implemented experimentally but not verified on Quest. StereoKit VRM facial expressions/lip-sync and MR passthrough are not verified on Quest. Until tested on Quest hardware this remains experimental.
