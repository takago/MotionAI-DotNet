# Motion Tester for Unity

[日本語](README.ja.md) · [Third-party acknowledgments](THIRD-PARTY-NOTICES.md)

Import the optional **Motion Tester** sample from the MotionAI SDK for Unity in Package Manager. Open **Window > MotionAI > Motion Tester**. The SDK and offline Motion Tester work without UniVRM; VRM placement requires UniVRM.

## Milo: VRM 1.0 demo

1. Install [UniVRM for VRM 1.0](https://vrm.dev/en/univrm1/install/) in your Unity 6 project. For current UniVRM releases, install `com.vrmc.gltf` and `com.vrmc.vrm` from the same official release. See the [official releases](https://github.com/vrm-c/UniVRM/releases). Do not mix duplicate glTF importers (for example glTFast and UniGLTF) for the same extensions.
2. Import Motion Tester. If it was already imported before UniVRM, reimport `Models/milo.vrm` in the imported sample. Check Console for import errors.
3. In a normal scene in Edit Mode, open Motion Tester and click **Place Milo (VRM 1.0)**. It instantiates the imported prefab, adds the existing MotionPlayer/HumanoidRig and captures Milo's rest T-pose. Save the scene.
4. Enter Play Mode, open the Files page, click **Load demo wave (offline)** and **Play**. No Engine connection is needed for this test. For generated motion and autonomous behavior, configure the Engine connection as usual.
5. If the model is not visible, frame Milo in the Scene view (select it in Hierarchy and press F); position the Game camera and lights as desired. The demo does not replace your scene camera or lighting.

Milo is copied from the canonical StereoKit asset when the UPM package is generated; its VRM metadata is unchanged. The offline test wave is the existing synthetic Unity fixture, retained under MotionTester. See `Models/ASSET-NOTICE.md` in the generated sample before redistributing the avatar.

## Other VRM and scene objects

Import your own `.vrm`, `.glb` or `.gltf` in the Unity project's Assets folder using UniVRM/UniGLTF. Preserve the relative paths of external `.bin` files and textures used by `.gltf`. In Project, select the imported asset, not an object in Hierarchy:

- **Place selected VRM**: place a VRM with a valid root Humanoid Animator, attach the SDK, verify the +Z-facing T-pose and capture it before playback.
- **Place selected GLB / glTF (scene model)**: place scenery or props, without attaching a MotionPlayer or changing the avatar target. Move, rotate or scale the object in the Unity scene. A general glTF model is not automatically a humanoid.

Existing Unity Humanoids (including Unity-chan) and the synthetic test character are still supported. Placement is Edit Mode only; runtime import of external files in a standalone player is not implemented in this stage. Import, rendering and playback must be verified in Unity; the sample does not bundle or modify UniVRM.

## Acknowledgments

We gratefully acknowledge the [UniVRM](https://github.com/vrm-c/UniVRM) project, the VRM Consortium, and its developers and contributors. Their open-source implementation of VRM and glTF makes this demo possible. UniVRM / UniGLTF are used under the MIT license; see [Third-party acknowledgments](THIRD-PARTY-NOTICES.md). MotionAI provides motion generation and control; model import is their work.

<!-- MotionTester task-oriented UI revision 1 -->
## Task-oriented UI (updated)

1. **Character**: place Milo or select an existing Humanoid, capture its T-pose, and enter Play Mode.
2. **Settings**: enter the Engine URL and API token and check the connection.
3. **Actions**: choose Text, Voice, Autonomous or Recover and start. Autonomous and Recover automatically connect a recognition-enabled pose session and wait for a fresh acknowledgement.
4. **Stop**: use the action or bottom Stop button to stop motion and disconnect the pose session.

The default autonomous instruction is `両腕を真上に上げて，体をひねる` (raise both arms straight overhead and twist the body). Non-empty saved instructions are preserved; Reset instruction restores the default. Recover ignores the instruction and waits if already upright. Files retains VRMA playback, generation, recognition, saving and AnimationClip conversion. Low-level pose controls and diagnostics are under Settings. Starting behavior enables `Application.runInBackground` during Play Mode; Unity pause or exiting Play Mode still stops progress.
