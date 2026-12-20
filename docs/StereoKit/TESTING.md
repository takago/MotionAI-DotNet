# Test checklist

1. Run `make test` from the root. It builds the desktop solution and runs all eight smoke programs using the bundled assets where required. Checks include parsing, quaternion normalization, retargeting, playback, transport and recovery; they do not exercise native skinning.
2. Launch the simulator with Milo and wave. Verify direction and right arm motion. Milo uses rigid mesh parts, so also repeat on a genuinely skinned VRM with permission to use it. Verify shoulders, elbow, hips, and legs.
3. Try Pause/Resume, Stop, Loop, Seek, Speed, Scale, Distance and Yaw. Verify there is no jump in accumulated travel at loop wrap with a walking clip. Capture pose and inspect console count.
4. Test a second avatar, then `--xr` with OpenXR runtime and hardware. A fallback simulator does not prove headset support.

## Engine tests

Run the deterministic mock HTTP checks without an Engine:

```bash
dotnet run --project tests/MotionAI.DotNet.ApiSmoke -- samples/StereoKit/assets/wave.vrma
```

This covers URL normalization, Bearer authorization, binary generation, fragmented SSE (including UTF-8), missing final/DONE, duplicate final, HTTP errors, cancellation, multipart recognition, and in-memory decoding.

An optional live test uses real inference (one generation and one recognition):

```bash
export MOTION_API_BASE_URL=https://your-engine.example
read -rsp 'Engine key: ' MOTION_API_KEY; echo; export MOTION_API_KEY
dotnet run --project tests/MotionAI.DotNet.ApiSmoke -- samples/StereoKit/assets/wave.vrma --live
unset MOTION_API_KEY
```

For GUI verification: run the bundled demo, verify local playback, Check connection, Generate & play with SSE on/off, cancel during generation (the previous clip must remain), Recognize current VRMA, Save current VRMA and inspect `generated/`. Verify the frame loop remains responsive. Test wrong credentials and an unreachable endpoint, then retry. The real XR device and Engine connection are not tested in the authoring environment.

## Shared pose and behavior

`make test` includes PoseSmoke, BehaviorV2Smoke and RecoverySmoke. Follow [ADVANCED.md](ADVANCED.md) for live tests, including stale ACKs, behavior cancellation and capture cleanup. Record actual test results for each release.
