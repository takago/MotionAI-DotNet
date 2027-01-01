# LLMChat (development candidate)

[日本語ビルド・実行ガイド](LLMCHAT.ja.md) | [Quest installation guide](LLMCHAT-ANDROID.md)

Unity and StereoKit use the same RealtimeEngine and AvatarSession. The existing full demos and offline/voice-motion examples remain available.

## Configure and run

Chat settings are grouped into `chat.OpenAI_RealtimeAPI_Param` (standard Realtime) and `chat.Client_Internal_Param` (local audio and transport controls). Flat legacy files remain readable; grouped values take precedence. Explicit migration: `python3 tools/migrate-chat-settings.py settings.json` (owner-only `.pre-v0920.bak` backup). Keep both files private. Legacy `gatewayExtensions` and `speechStartMs` are removed by migration. For Gateway v1.6.0 leave `transcriptionModel` empty to use the profile default; an explicit supported model selects that STT. Legacy Gateway-mode model values are dropped because they were previously ignored. Configure speech onset on the Gateway. Direct OpenAI connections need a supported transcription model.

Reuse a working `settings.json`. To migrate local FusionVRM settings, run `python3 tools/import-fusionvrm-avatar.py` (creates a private file without overwriting an existing one). See the Japanese guide for the complete field/override table. Otherwise use the example below.

```sh
(umask 077; cp -n settings.example.json settings.json)
chmod 600 settings.json
# Edit both service URLs, Realtime profile/model and local options.
export MOTION_API_KEY='...'
export UCHAT_API_KEY='...'
make llmchat-stereokit
make llmchat-xr
```

Select Connect in the app, speak to the avatar, ask it to wave, stop, describe its pose, or start autonomous behavior. `MIC=default` or a named StereoKit microphone device, `VRM=/path/to/avatar.vrm`, and `SETTINGS_CONFIG=/path/to/settings.json` are supported. AEC full duplex is the default in v0.9.9; use headphones or half duplex if echo remains. See [AEC modes and diagnostics](AEC.md). The config file is not part of the package build. A changed URL override does not reuse the stored API key or insecure transport exceptions; set the matching key explicitly. `UCHAT_URL`, `UCHAT_MODEL`, `MOTION_API_BASE_URL` also override the file.

## StereoKit Japanese font and repeated motions

The UI loads a local Japanese-capable font (e.g. Noto Sans CJK JP). On Debian/Ubuntu/Mint, install `fonts-noto-cjk` or `fonts-ipafont-gothic` if necessary. Set `MOTIONAI_FONT` to an absolute font path to override discovery. No font is bundled. The simulator and OpenXR use the same font helper; the existing full demo and VoiceMotion sample also use it. IME input and emoji coverage are separate issues.

Repeated LLMChat motions regenerate from the actual rendered final pose instead of looping the previous VRMA. The endpoint is held during generation, so brief gaps are possible; there is no prefetch yet. New motions send the current pose and use a longer transition if the returned first pose differs substantially. Console `[LLMChat motion]` diagnostics show conditioning bone count, hip displacement and first-frame angular difference without logging prompts or keys.

## Display settings

Open **View settings** in either LLMChat sample. Adjust key/directional light, ambient light, distance, eye/camera height, and view yaw while running. **Save view** stores a local sidecar (`settings.view.json` for `settings.json`, `settings.local.view.json` for `settings.local.json`); **Reset view** restores renderer defaults without saving until requested. Both applications read the same sidecar at startup. Connection configuration and API keys are never written by this feature. With no sidecar, Unity uses key light 0.8, ambient 0.35, distance 3.2 m and height 1.2 m. StereoKit retains the previous default distance 2.5 m, height 1.4 m and original skylight; its lighting controls scale the original spherical harmonics, so numerical settings do not produce identical shading in both renderers. In XR the controls reposition the avatar, not the tracked head. View yaw is presentation only and does not alter motion conditioning. Unity's orbit is centered on the initial stage position, not a following camera. Lighting adjustments cannot restore missing textures or fix shader incompatibilities. No new dependencies are required.

### Unity display quality

The Unity View settings panel also includes **Display settings (Unity)**. Choose HD, Full HD, WQHD, 4K, or the desktop resolution, switch between resizable windowed and borderless fullscreen, and select MSAA Off/2x/4x/8x at runtime. The actual dimensions are shown after Unity applies the request. Fullscreen uses the desktop display mode; supported sizes and actual rendering resolution depend on the OS/GPU. The generated desktop player defaults to 1920 x 1080, windowed, MSAA 8x in the Built-in Render Pipeline, full-resolution textures and anisotropic filtering. MSAA availability depends on the renderer and hardware. Other render pipelines manage MSAA separately.

**Save display** saves Unity-only preferences in `settings.display.json` (or the sidecar corresponding to `MOTIONAI_SETTINGS`). Windowed mode saves the actual window size, including a mouse resize; fullscreen saves the requested resolution. **Reset display** restores defaults without saving. Screen changes settle asynchronously; saving is disabled briefly after requesting a change. Explicit Unity screen command-line flags take precedence over the saved screen mode at startup. Delete the display sidecar with the app closed to restore startup defaults. The shared `settings.view.json` and credential-bearing connection config are unaffected. Neither sidecar is distributed. In Unity Editor Play Mode, use the Game view controls instead of the desktop window controls.

### Floor reference grid

Both LLMChat samples show a 1 m XZ floor grid by default. The minor lines are thin gray, every 5 m line is brighter, and the two origin axes are emphasized. No opaque floor, collider, or shadow is added. The default is 20 m × 20 m; use **Show floor grid** and the 10/20/40 m size controls in **View settings**. **Save view** stores `showGrid` and `gridSize` in the existing view sidecar (older files use the new defaults); **Reset view** resets the grid too. Grid geometry is relative to the fixed stage origin, not the avatar's root travel. In StereoKit, adjusting eye height or avatar distance shifts the whole display stage, including the floor, without changing XR head tracking. Unity's generated desktop project uses a small cached unlit mesh and includes its material in the scene; StereoKit uses its native line renderer. The feature is presentation-only and does not alter motion, physics, or API configuration.

## Unity 6 CLI (desktop)

The maintainer exercised Unity 6000.7.1f1 / UniVRM v0.131.4. After a successful build, run `MOTIONAI_SETTINGS="$PWD/settings.json" ./dist/LLMChatPlayer/LLMChat.x86_64` on Linux to reuse the existing player without rebuilding. To change the model, use `make llmchat-unity VRM=/absolute/path/avatar.vrm`.

```sh
export UNITY_EDITOR="$HOME/Unity/Hub/Editor/<version>/Editor/Unity"
make llmchat-unity-prepare
make llmchat-unity-build
make llmchat-unity
```

These targets stage a generated project under `dist/LLMChatUnity-v0918`; they do not change your existing projects. The local UPM package and UniVRM VRM 1.0 dependencies are installed via the generated manifest (default UniVRM v0.131.4; override `UNIVRM_VERSION` if your Unity requires another version). Unity license and the selected Linux or Windows standalone build module are required. The CLI creates a scene from a VRM with a valid root Humanoid Animator and captures its T-pose. It then builds a desktop player under `dist/LLMChatPlayer`. `make llmchat-unity` passes the absolute local configuration path to that player. Build logs: `dist/unity-llmchat.log`. In a normal Unity project, import the LLMChat sample, use a calibrated MotionPlayer on a Humanoid, attach LLMChat and AvatarSessionBehaviour, and use an AudioSource and SharedPoseSession. The optional mouth blend shape is configured on AvatarSessionBehaviour; only simple recognized blend-shape names are selected automatically by the scene builder. The StereoKit renderer in v0.8.1 does not implement VRM facial expressions; lip-sync there is deferred, not simulated by modifying skeletal poses.

## Verification checklist before publishing

- Run `make audit`, `make test`, and `make release`; inspect the generated UPM and check `make unity-audit UNITY_PROJECT=...`.
- Test Unity SimpleMotion and Motion Tester regressions; build and run LLMChat.
- Run StereoKit SimpleMotion, VoiceMotion, the existing full demo, and LLMChat in the simulator and OpenXR.
- Verify streaming playback, all three audio modes, double talk, delay/ERLE diagnostics, headset interruption, half-duplex feedback prevention, mute, disconnect and network interruption. Run `make test-aec` first.
- Verify motion generation, progressive SSE playback, natural completion, stop, current-pose recognition and autonomous behavior. Check tool calls are not duplicated. Verify the use of the actual pose and root translation at clip boundaries.
- Review model redistribution authorization before publishing the shared Milo assets (same existing source). Android standalone LLMChat is experimental; see [Quest setup](LLMCHAT-ANDROID.md). ELF-SR2-specific integration is deferred. The existing Android full demo remains separate.

The maintainer reported successful Unity and StereoKit desktop operation, including view, display and grid changes. Quest APK build and hardware verification remain pending. The release script requires local build/tests and explicit human approval after runtime verification. See [RealtimeEngine](UCHAT.md).

## Android / Quest

See [Quest setup](LLMCHAT-ANDROID.md) / [日本語](LLMCHAT-ANDROID.ja.md). Build now without a headset using `make llmchat-apk`. Later run `make llmchat-install` and `make llmchat-config`, or `make llmchat-quest` to do all three. No private config is included in the APK. Quest runtime remains experimental.

<!-- voiceavatar-studio -->
## LLMChatEditor (Unity Editor)

LLMChat and LLMChatEditor are built into the SDK. Install UniVRM 1.0/UniGLTF and import a VRM before creating a scene. Open **Window > MotionAI > LLMChatEditor**.

1. Choose `settings.json` in Window > MotionAI > Settings. The optional `MOTIONAI_SETTINGS` environment variable takes precedence. The Studio stores only the path, not the credentials. The file check does not contact either server.
2. Click **Create with Milo** (if imported) or select an imported VRM/Prefab with a valid root Humanoid Animator and click **Create with selected model**. Confirm the T-pose for custom models and choose a new `.unity` file. Current scene changes prompt for saving; existing scene files are not overwritten. The new scene includes camera, light, AudioListener and the sample UI.
3. Click Play, then **Connect** in Game view. Speak a motion command or chat. Stop using the same controls.

To use your existing scene (including a custom display or XR camera), select its Humanoid in Hierarchy and click **Attach LLMChat**. Existing calibration is kept when valid. View control and adding missing camera/light/listener are opt-in for existing scenes; the Studio does not move their cameras or lights during setup. Use one LLMChat sample per loaded scene set. For external displays, leave view control off; the sample's floor grid and Game-view overlay are still present and can be adjusted. Actual display SDK/XR integration is separate.

The Studio is a sample, not a new networking backend. Existing `make llmchat-unity` and CLI builds remain supported. For FusionVRM settings migration, run `python3 tools/import-fusionvrm-avatar.py` in the source repository and choose its resulting `settings.json` (never publish the private configuration). Choose experimental AEC full duplex, half duplex or headset full duplex before connecting. See [AEC](AEC.md).
