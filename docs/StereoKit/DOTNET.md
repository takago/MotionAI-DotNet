# Shared SDK and pose recovery

Core is built from `src/MotionAI.Core` using ProjectReference. The renderer adapter is in `adapters/MotionAI.StereoKit`; the full desktop and Android demo projects are in `samples/MotionTester.StereoKit` and `samples/MotionTester.Android`. Initialize the VoiceEngine submodule before building. All device handling and rendering stay on the host side.

Open Pose / behavior to view connection status, pose TX rate, ACK age, caption age and reconnect count. On transport failure or 6 s without advancing ACK, the session is recreated; interrupted autonomous playback is paused. Behavior resumes only after a fresh ACK and an idle player. Manual Behavior off cancels intent; Disconnect stops retrying. A missing caption alone is a warning, not a reconnect trigger. See [Core integration](../INTEGRATION.md) for details.

Run `make test` from the repository root for mock and smoke tests. Verify actual Engine generation, recognition, pose conditioning, continuous motion and behavior recovery separately. Android device testing remains necessary even after a successful APK build; see [Android](ANDROID.md).
