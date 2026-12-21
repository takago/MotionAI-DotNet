# LLMChat for Unity

Import LLMChat and create a Milo scene with Window > MotionAI > LLMChat. Alternatively, configure `UnityVoiceAvatar.settingsPath` or the `AVATAR_CONFIG` environment variable, and attach `VoiceAvatar` to a calibrated Humanoid. See the root repository `docs/LLMCHAT.md` for CLI project generation, optional UniVRM, configuration and testing. Requires a Realtime API and VRM-Motion-Engine. Use a headset or half duplex; there is no AEC.

<!-- voiceavatar-studio -->
## LLMChatStudio (Unity Editor)

Import the **LLMChat** sample from Package Manager (includes LLMChatStudio). Install UniVRM 1.0/UniGLTF and import a VRM before creating a scene. Open **Window > MotionAI > LLMChatStudio**.

1. Choose your existing `avatar.json` outside `Assets` and Git. The optional `AVATAR_CONFIG` environment variable takes precedence. The Studio stores only the path, not the credentials. The file check does not contact either server.
2. Click **Create with Milo** (if imported) or select an imported VRM/Prefab with a valid root Humanoid Animator and click **Create with selected model**. Confirm the T-pose for custom models and choose a new `.unity` file. Current scene changes prompt for saving; existing scene files are not overwritten. The new scene includes camera, light, AudioListener and the sample UI.
3. Click **Start Play Mode**, then **Connect / start conversation** in Studio or **Connect** in Game view. Speak a motion command or chat. Stop using the same controls.

To use your existing scene (including a custom display or XR camera), select its Humanoid in Hierarchy and click **Add VoiceAvatar to character**. Existing calibration is kept when valid. View control and adding missing camera/light/listener are opt-in for existing scenes; the Studio does not move their cameras or lights during setup. Use one VoiceAvatar sample per loaded scene set. For external displays, leave view control off; the sample's floor grid and Game-view overlay are still present and can be adjusted. Actual display SDK/XR integration is separate.

The Studio is a sample, not a new networking backend. Existing `make llmchat-unity` and CLI builds remain supported. For FusionVRM settings migration, run `python3 tools/import-fusionvrm-avatar.py` in the source repository and choose its resulting `avatar.json` (never publish the private configuration). Use a headset or half duplex; no AEC is included.
