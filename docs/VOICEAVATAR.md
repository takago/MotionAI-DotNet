# VoiceAvatar (development candidate)

[日本語ビルド・実行ガイド](VOICEAVATAR.ja.md) | [Quest installation guide](VOICEAVATAR-QUEST.md)

Unity and StereoKit use the same uChatEngine and AvatarSession. The existing full demos and offline/voice-motion examples remain available.

## Configure and run

Reuse a working `avatar.json`. To migrate local FusionVRM settings, run `python3 tools/import-fusionvrm-avatar.py` (creates a private file without overwriting an existing one). See the Japanese guide for the complete field/override table. Otherwise use the example below.

```sh
(umask 077; cp -n samples/Shared/avatar.example.json avatar.json)
chmod 600 avatar.json
# Edit both service URLs, Realtime profile/model and local options.
export MOTION_API_KEY='...'
export UCHAT_API_KEY='...'
make voiceavatar-stereokit
make voiceavatar-xr
```

Select Connect in the app, speak to the avatar, ask it to wave, stop, describe its pose, or start autonomous behavior. `MIC=default` or a named StereoKit microphone device, `VRM=/path/to/avatar.vrm`, and `AVATAR_CONFIG=/path/to/avatar.json` are supported. For full duplex use headphones. The config file is not part of the package build. `UCHAT_URL`, `UCHAT_MODEL`, `MOTION_API_BASE_URL` also override the file.

## StereoKit Japanese font and repeated motions

The UI loads a local Japanese-capable font (e.g. Noto Sans CJK JP). On Debian/Ubuntu/Mint, install `fonts-noto-cjk` or `fonts-ipafont-gothic` if necessary. Set `MOTIONAI_FONT` to an absolute font path to override discovery. No font is bundled. The simulator and OpenXR use the same font helper; the existing full demo and Continuous Voice sample also use it. IME input and emoji coverage are separate issues.

Repeated VoiceAvatar motions regenerate from the actual rendered final pose instead of looping the previous VRMA. The endpoint is held during generation, so brief gaps are possible; there is no prefetch yet. New motions send the current pose and use a longer transition if the returned first pose differs substantially. Console `[VoiceAvatar motion]` diagnostics show conditioning bone count, hip displacement and first-frame angular difference without logging prompts or keys.

## Display settings

Open **View settings** in either VoiceAvatar sample. Adjust key/directional light, ambient light, distance, eye/camera height, and view yaw while running. **Save view** stores a local sidecar (`avatar.view.json` for `avatar.json`, `avatar.local.view.json` for `avatar.local.json`); **Reset view** restores renderer defaults without saving until requested. Both applications read the same sidecar at startup. Connection configuration and API keys are never written by this feature. With no sidecar, Unity uses key light 0.8, ambient 0.35, distance 3.2 m and height 1.2 m. StereoKit retains the previous default distance 2.5 m, height 1.4 m and original skylight; its lighting controls scale the original spherical harmonics, so numerical settings do not produce identical shading in both renderers. In XR the controls reposition the avatar, not the tracked head. View yaw is presentation only and does not alter motion conditioning. Unity's orbit is centered on the initial stage position, not a following camera. Lighting adjustments cannot restore missing textures or fix shader incompatibilities. No new dependencies are required.

### Unity display quality

The Unity View settings panel also includes **Display settings (Unity)**. Choose HD, Full HD, WQHD, 4K, or the desktop resolution, switch between resizable windowed and borderless fullscreen, and select MSAA Off/2x/4x/8x at runtime. The actual dimensions are shown after Unity applies the request. Fullscreen uses the desktop display mode; supported sizes and actual rendering resolution depend on the OS/GPU. The generated desktop player defaults to 1920 x 1080, windowed, MSAA 8x in the Built-in Render Pipeline, full-resolution textures and anisotropic filtering. MSAA availability depends on the renderer and hardware. Other render pipelines manage MSAA separately.

**Save display** saves Unity-only preferences in `avatar.display.json` (or the sidecar corresponding to `AVATAR_CONFIG`). Windowed mode saves the actual window size, including a mouse resize; fullscreen saves the requested resolution. **Reset display** restores defaults without saving. Screen changes settle asynchronously; saving is disabled briefly after requesting a change. Explicit Unity screen command-line flags take precedence over the saved screen mode at startup. Delete the display sidecar with the app closed to restore startup defaults. The shared `avatar.view.json` and credential-bearing connection config are unaffected. Neither sidecar is distributed. In Unity Editor Play Mode, use the Game view controls instead of the desktop window controls.

### Floor reference grid

Both VoiceAvatar samples show a 1 m XZ floor grid by default. The minor lines are thin gray, every 5 m line is brighter, and the two origin axes are emphasized. No opaque floor, collider, or shadow is added. The default is 20 m × 20 m; use **Show floor grid** and the 10/20/40 m size controls in **View settings**. **Save view** stores `showGrid` and `gridSize` in the existing view sidecar (older files use the new defaults); **Reset view** resets the grid too. Grid geometry is relative to the fixed stage origin, not the avatar's root travel. In StereoKit, adjusting eye height or avatar distance shifts the whole display stage, including the floor, without changing XR head tracking. Unity's generated desktop project uses a small cached unlit mesh and includes its material in the scene; StereoKit uses its native line renderer. The feature is presentation-only and does not alter motion, physics, or API configuration.

## Unity 6 CLI (desktop)

The maintainer exercised Unity 6000.7.1f1 / UniVRM v0.131.4. After a successful build, run `AVATAR_CONFIG="$PWD/avatar.json" ./dist/VoiceAvatarPlayer/VoiceAvatar.x86_64` on Linux to reuse the existing player without rebuilding. To change the model, use `make voiceavatar-unity VRM=/absolute/path/avatar.vrm`.

```sh
export UNITY_EDITOR="$HOME/Unity/Hub/Editor/<version>/Editor/Unity"
make voiceavatar-unity-prepare
make voiceavatar-unity-build
make voiceavatar-unity
```

These targets stage a generated project under `dist/VoiceAvatarUnity`; they do not change your existing projects. The local UPM package and UniVRM VRM 1.0 dependencies are installed via the generated manifest (default UniVRM v0.131.4; override `UNIVRM_VERSION` if your Unity requires another version). Unity license and the selected Linux or Windows standalone build module are required. The CLI creates a scene from a VRM with a valid root Humanoid Animator and captures its T-pose. It then builds a desktop player under `dist/VoiceAvatarPlayer`. `make voiceavatar-unity` passes the absolute local configuration path to that player. Build logs: `dist/unity-voiceavatar.log`. In a normal Unity project, import the VoiceAvatar sample, use a calibrated MotionPlayer on a Humanoid, attach VoiceAvatar and UnityVoiceAvatar, and use an AudioSource and SharedPoseSession. The optional mouth blend shape is configured on UnityVoiceAvatar; only simple recognized blend-shape names are selected automatically by the scene builder. The StereoKit renderer in v0.8.1 does not implement VRM facial expressions; lip-sync there is deferred, not simulated by modifying skeletal poses.

## Verification checklist before publishing

- Run `make audit`, `make test`, and `make release`; inspect the generated UPM and check `make unity-audit UNITY_PROJECT=...`.
- Test Unity Quick Start and Full Demo regressions; build and run VoiceAvatar.
- Run StereoKit BasicMotion, ContinuousVoice, the existing full demo, and VoiceAvatar in the simulator and OpenXR.
- Verify audio is heard before the entire response finishes, full-duplex interruption works with a headset, half-duplex prevents feedback, mute and disconnect stop capture, and network interruption is handled.
- Verify motion generation, progressive SSE playback, natural completion, stop, current-pose recognition and autonomous behavior. Check tool calls are not duplicated. Verify the use of the actual pose and root translation at clip boundaries.
- Review model redistribution authorization before publishing the shared Milo assets (same existing source). Android standalone VoiceAvatar is experimental; see [Quest setup](VOICEAVATAR-QUEST.md). ELF-SR2-specific integration is deferred. The existing Android full demo remains separate.

The maintainer reported successful Unity and StereoKit desktop operation, including view, display and grid changes. Quest APK build and hardware verification remain pending. The release script requires local build/tests and explicit human approval after runtime verification. See [uChatEngine](UCHAT.md).

## Android / Quest

See [Quest setup](VOICEAVATAR-QUEST.md) / [日本語](VOICEAVATAR-QUEST.ja.md). Build now without a headset using `make voiceavatar-apk`. Later run `make voiceavatar-install` and `make voiceavatar-config`, or `make voiceavatar-quest` to do all three. No private config is included in the APK. Quest runtime remains experimental.

<!-- voiceavatar-studio -->
## VoiceAvatar Studio (Unity Editor)

Import the **VoiceAvatar** sample from Package Manager. Install UniVRM 1.0/UniGLTF and import a VRM before creating a scene. Open **Window > MotionAI > VoiceAvatar Studio**.

1. Choose your existing `avatar.json` outside `Assets` and Git. The optional `AVATAR_CONFIG` environment variable takes precedence. The Studio stores only the path, not the credentials. The file check does not contact either server.
2. Click **Create with Milo** (if imported) or select an imported VRM/Prefab with a valid root Humanoid Animator and click **Create with selected model**. Confirm the T-pose for custom models and choose a new `.unity` file. Current scene changes prompt for saving; existing scene files are not overwritten. The new scene includes camera, light, AudioListener and the sample UI.
3. Click **Start Play Mode**, then **Connect / start conversation** in Studio or **Connect** in Game view. Speak a motion command or chat. Stop using the same controls.

To use your existing scene (including a custom display or XR camera), select its Humanoid in Hierarchy and click **Add VoiceAvatar to character**. Existing calibration is kept when valid. View control and adding missing camera/light/listener are opt-in for existing scenes; the Studio does not move their cameras or lights during setup. Use one VoiceAvatar sample per loaded scene set. For external displays, leave view control off; the sample's floor grid and Game-view overlay are still present and can be adjusted. Actual display SDK/XR integration is separate.

The Studio is a sample, not a new networking backend. Existing `make voiceavatar-unity` and CLI builds remain supported. For FusionVRM settings migration, run `python3 tools/import-fusionvrm-avatar.py` in the source repository and choose its resulting `avatar.json` (never publish the private configuration). Use a headset or half duplex; no AEC is included.
