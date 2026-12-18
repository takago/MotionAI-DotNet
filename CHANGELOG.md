# Changelog

## v0.2.2

- Standard user-local .NET SDK, global.json and Makefile development commands. No runtime API changes.

## v0.2.1

- Portable Engine settings JSON parser, size/type validation and serialization.
- No platform-dependent storage or UI; persistence is the caller’s responsibility.
- Add settings smoke checks.

## v0.2.0

- Rename the public namespace to MotionAI.DotNet (breaking source change).
- Add portable mono microphone PCM conversion, RMS VAD and WAV encoding.
- Keep protocol and transport behavior unchanged.

## v0.1.0 (initial development release)

- Extract the VRMA, normalized pose, playback and Engine protocol components from MotionAI-StereoKit.
- Target .NET Standard 2.1 and .NET 10; preserve the original namespace at that time.
- Add reconnect supervisor, fresh-session behavior recovery, successful pose send rate, caption age and recognition status.
- Add localhost WebSocket recovery smoke test.
- Unity and Android integration remain unverified and are not included in this release.
