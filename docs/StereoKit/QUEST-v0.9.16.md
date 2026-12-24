# Quest 2 rendering fix (v0.9.16)

The maintainer observed VRM surface flickering in Motion Tester on Quest 2 and confirmed that applying the same D16 depth and 0.2–20 m clipping settings used in LLMChat improved rendering. The individual contributions were not isolated; depth precision / Z-fighting is a likely explanation, not a proven root cause. The earlier startup issues and workarounds are recorded in [v0.9.15 notes](QUEST-v0.9.15.md).

Both apps now use `AndroidXrRenderDefaults` in the StereoKit adapter. Non-Android rendering defaults are unchanged. Geometry within 0.2 m or beyond 20 m may be clipped; this is a deliberate sample-app tradeoff. StereoKit 0.3.11 and VoiceEngine 0.2.3 are unchanged.

The maintainer reported startup and improved avatar rendering on the development builds. Full voice, hand tracking, motion/API, Unity IL2CPP and long-session verification remain pending. The XA4301 duplicate native-library input warning remains under investigation.

## Android APKs

Both APKs target ARM64 and bundle Milo; Motion Tester also bundles wave.vrma. APKs use development signing, not a production/store signing key. Do not distribute without authorization for both assets. The package IDs are unchanged; an update requires a matching signing key. Do not uninstall merely to update, since that removes saved settings. Never bundle private settings or API keys.

```sh
adb install -r MotionAI-LLMChat-v0.9.16-arm64.apk
adb shell am start -W -n jp.takagolab.voiceavatar/.MainActivity
adb install -r MotionAI-MotionTester-v0.9.16-arm64.apk
adb shell am start -W -n jp.takagolab.motionstudio/.MainActivity
```

Use `make llmchat-config SETTINGS_CONFIG=/path/to/private/settings.json` from the source tree for LLMChat configuration. Review the existing Quest and Android guides for settings import. The APKs do not include credentials.
