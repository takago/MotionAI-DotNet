# VoiceAvatar (development candidate)

Unity and StereoKit use the same uChatEngine and AvatarSession. The existing full demos and offline/voice-motion examples remain available.

## Configure and run

```sh
cp -n samples/Shared/avatar.example.json avatar.json
chmod 600 avatar.json
# Edit both service URLs, Realtime profile/model and local options.
export MOTION_API_KEY='...'
export UCHAT_API_KEY='...'
make voiceavatar-stereokit
make voiceavatar-xr
```

Select Connect in the app, speak to the avatar, ask it to wave, stop, describe its pose, or start autonomous behavior. `MIC=default` or a named StereoKit microphone device, `VRM=/path/to/avatar.vrm`, and `AVATAR_CONFIG=/path/to/avatar.json` are supported. For full duplex use headphones. The config file is not part of the package build. `UCHAT_URL`, `UCHAT_MODEL`, `MOTION_API_BASE_URL` also override the file.

## Unity 6 CLI (desktop)

```sh
export UNITY_EDITOR="$HOME/Unity/Hub/Editor/<version>/Editor/Unity"
make voiceavatar-unity-prepare
make voiceavatar-unity-build
make voiceavatar-unity
```

These targets stage a generated project under `dist/VoiceAvatarUnity`; they do not change your existing projects. The local UPM package and UniVRM VRM 1.0 dependencies are installed via the generated manifest (default UniVRM v0.125.0; override `UNIVRM_VERSION` if your Unity requires another version). Unity license and the selected Linux or Windows standalone build module are required. The CLI creates a scene from a VRM with a valid root Humanoid Animator and captures its T-pose. It then builds a desktop player under `dist/VoiceAvatarPlayer`. `make voiceavatar-unity` passes the absolute local configuration path to that player. Build logs: `dist/unity-voiceavatar.log`. In a normal Unity project, import the VoiceAvatar sample, use a calibrated MotionPlayer on a Humanoid, attach VoiceAvatar and UnityVoiceAvatar, and use an AudioSource and SharedPoseSession. The optional mouth blend shape is configured on UnityVoiceAvatar; only simple recognized blend-shape names are selected automatically by the scene builder. The StereoKit renderer in v0.8.1 does not implement VRM facial expressions; lip-sync there is deferred, not simulated by modifying skeletal poses.

## Verification checklist before publishing

- Run `make audit`, `make test`, and `make release`; inspect the generated UPM and check `make unity-audit UNITY_PROJECT=...`.
- Test Unity Quick Start and Full Demo regressions; build and run VoiceAvatar.
- Run StereoKit BasicMotion, ContinuousVoice, the existing full demo, and VoiceAvatar in the simulator and OpenXR.
- Verify audio is heard before the entire response finishes, full-duplex interruption works with a headset, half-duplex prevents feedback, mute and disconnect stop capture, and network interruption is handled.
- Verify motion generation, progressive SSE playback, natural completion, stop, current-pose recognition and autonomous behavior. Check tool calls are not duplicated. Verify the use of the actual pose and root translation at clip boundaries.
- Review model redistribution authorization before publishing the shared Milo assets (same existing source). Android standalone VoiceAvatar and ELF-SR2-specific integration are not included in this initial candidate; the existing Android full demo remains unchanged except version/path updates.

No hardware test results are supplied by the development archive. The release script requires local build/tests and explicit human approval after runtime verification. See [uChatEngine](UCHAT.md).
