# VoiceMotion (Linux / StereoKit)

A small C# example of continuous spoken motion instructions using the shared SDK.
Milo is loaded once; microphone capture, Engine requests and motion playback run
independently. Root motion is enabled; the avatar holds its last pose between clips.

![VoiceMotion running on Linux](continuous-voice.png)

Actual Linux desktop simulator screenshot supplied by the maintainer.

From the repository root:

```sh
make setup
# Only if settings.json does not already exist:
cp -n settings.example.json settings.json
chmod 600 settings.json
# Edit baseUrl, apiKey and language (auto or ja) in settings.json.
make voice-motion
```

Use **Start listening** and speak successive commands, e.g. "Wave your right hand",
then "Walk forward". Press **Stop listening** to stop the microphone, clear waiting
work and cancel the request. No audio is captured until Start is pressed. The
configured Engine must have ASR, Motion LLM and voice-to-VRMA enabled. See
[Engine connection](../../../docs/StereoKit/ENGINE.md). TLS verification remains on
by default. Do not commit keys. The optional environment overrides are
`MOTION_API_BASE_URL` and `MOTION_API_KEY`.

```sh
make voice-motion MIC=default XR=1
make voice-motion VRM=/path/to/avatar.vrm VOICE_CONFIG=/path/to/settings.json
```

`MIC` is a StereoKit microphone device name; omit it for the default device.
`XR=1` needs a working OpenXR runtime; default is the desktop simulator.

## How it works

- `VoicePcm` continuously detects speech, keeps up to 1 s of pre-roll, ends a
  segment after 600 ms of silence or 15 s from speech detection, and resamples
  48 kHz mono input to 16 kHz PCM WAV. Silence before speech has no time limit.
- Up to two waiting WAV segments, one HTTP generation job and one prepared clip
  bound memory and concurrency. Overflow drops the newest utterance visibly.
- `VoiceAsync` sends each completed utterance to `/v1/motions/voice`. The next
  motion is conditioned on the predecessor's endpoint or the held current pose.
- `MotionPlayer` plays once, fades to the next clip and accumulates horizontal
  root travel. `VrmAvatar` applies and renders the pose on the frame thread.

This is clip-level prefetch, not the Engine live-voice WebSocket or autonomous
behavior. It does not start generating before an utterance ends; gaps are
possible if generation is slow. The Engine controls generated clip duration.
There is no collision detection, automatic walking boundary, standing recovery,
or speaker separation. VAD is a simple RMS heuristic. Test in a quiet room.

## 日本語

`make voice-motion` で起動し，Start listeningを押してからマイクに動作を
指示してください．録音・生成・再生を並行させ，前の動作の終了姿勢を
次の生成条件に使用します．ルートモーションは初期状態で有効です．
Stop listeningで録音を停止し，待機中の指示を破棄して通信をキャンセル
します．音声は設定されたEngineに送信されます．自律動作ではなく，
ユーザが発話した指示を順番に処理するサンプルです．

`ENGINE_CONFIG=/path/to/settings.json` selects the shared configuration used by SimpleMotion and VoiceMotion. `VOICE_CONFIG` remains a VoiceMotion-only override.
