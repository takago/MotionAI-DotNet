# MotionAI-DotNet

> v0.9.18：NuGet `MotionAI.Core` とUPM `jp.takago.motionai.unity` に改名します．旧パッケージを外してから新パッケージを導入してください．Coreのusingを更新してください．v0.9.19はVoiceEngine v0.4.0に対応し，旧 `MotionAI.DotNet.UChat` は `VoiceEngine.Core.Realtime` に変更します．既存Unityシーンは再作成が必要な場合があります．

Android XRアプリはLLMChatとMotionTesterの2種類です．v0.9.18からパッケージIDを変更し，設定を再転送する必要があります．`make llmchat-config` は通常設定と任意の音声自動調整用TTS設定を取り込みます．Questは試験端末であり，音声自動調整時のHTTPエラーは未解決です．

ソースからビルドする場合は `git clone --recurse-submodules https://github.com/takago/MotionAI-DotNet.git` または `git submodule update --init --recursive` を実行してください．GitHubの自動生成ソースZIPにはサブモジュールの中身は含まれません．NuGetをローカルで利用する場合は[VoiceEngine](https://github.com/takago/VoiceEngine-DotNet)の配布物も必要です．

> **v0.9.19 開発版**：VoiceEngine v0.4.0を独立UPMとして先に導入してください．ソースビルドは同じ版のサブモジュールを参照します．全二重・ダブルトークは試験的です．Quest 2でLLMChat・Motion TesterのVRM表示を確認しました（開発ビルド）．音声対話・ハンドトラッキング等は要検証です．

開発中は `make unity` で生成した `external/VoiceEngine-DotNet/dist/Unity/package.json` を先に追加し，次に `dist/Unity/package.json` を追加してください．公開後はVoiceEngine `https://github.com/takago/VoiceEngine-DotNet.git#upm-v0.4.0` とMotionAIのGitタグを利用できます．ローカルNuGetが必要なら `make voiceengine-pack pack` を実行します．

音声自動調整を使用するには，`audio-setup-tts.example.json` を `audio-setup-tts.json` にコピーし，利用する `settings.json` と同じディレクトリに置いて URL・モデル・音声・API キーを設定してください．TTS は PCM16 WAV 対応の OpenAI 互換 `/v1/audio/speech` が必要です．接続前にマイクを選択して「音声自動調整」を押してください．録音したマイク音声は調整中に外部へ送信しません．調整用の秘密設定は公開しないでください．Questでは `make llmchat-config` で音声対話設定と調整用TTS設定を転送できます．[Quest設定手順](docs/LLMCHAT-ANDROID.ja.md)を参照してください．

[English](README.md) · [MotionAI](https://github.com/takago/MotionAI)

[VRM-Motion-Engine](https://github.com/takago/VRM-Motion-Engine)を利用し，自然に動く3Dキャラクターを実現するためのオープンソース.NET SDKです．UnityとStereoKitで共通Coreを利用します．

**v0.9.19 開発版 — VoiceEngine v0.4.0 APIへの移行．** 音声対話等は要検証です．

Quest実機の修正開発版でLLMChatの再起動が正常になったことを確認しました．Motion Testerの再起動は実機未確認です．[再起動対策と試験手順](docs/StereoKit/QUEST-XR-RELAUNCH.md)を参照してください．

## 特徴

- モーション生成・認識・ストリーミング・再生・自律動作・姿勢復帰．
- 音声・テキスト対話と，身振り・表情・頭上の感情テキストを統合する[Avatar Performance](docs/AVATAR-PERFORMANCE-dev.ja.md)．
- 共通Pure C# [AEC・簡易VAD](docs/AEC.ja.md)と自動キャリブレーション・プロファイル保存．
- Unity 6，StereoKit，OpenXR，実験的なAndroid／Quest対応．

## 利用方法

[自然なインタラクションの設計・試験手順](docs/INTERACTION.ja.md)

**Unity：** Package Managerで `https://github.com/takago/MotionAI-DotNet.git#upm-v0.9.19` を指定します．開発ソースでは`make unity`を実行し，`dist/Unity/package.json`をローカルパッケージとして導入します．UniVRM 1.0 / UniGLTFを導入し，**Window > MotionAI > Settings**で非公開の`settings.json`を指定してシーンを作成してください．[Unityガイド](adapters/MotionAI.Unity/README.ja.md)を参照してください．

**StereoKit（デスクトップ）：** ソースディレクトリで以下を実行します．

```sh
make setup
(umask 077; cp -n settings.example.json settings.json)
# motion.baseUrlとmotion.apiKeyを設定する
make simple-motion
```

別の設定ファイルは`SETTINGS_CONFIG=/path/to/settings.json`，OpenXRは`XR=1`で指定します．LLMChatでは`chat`，演技制御では`llm`と`performance`も設定します．秘密情報はGitや配布物に含めないでください．

### Android / Meta Quest

StereoKit / OpenXRを利用したAndroid ARM64向けアプリを[v0.9.17のリリース](https://github.com/takago/MotionAI-DotNet/releases/tag/v0.9.17)で配布しています．ソースからのビルドやUnityの導入は不要です．

| アプリ | 用途 | ダウンロード |
| --- | --- | --- |
| LLMChat | VRMキャラクターとの音声対話・インタラクション | [APK](https://github.com/takago/MotionAI-DotNet/releases/download/v0.9.17/MotionAI-LLMChat-v0.9.17-arm64.apk) |
| Motion Tester | VRMAのオフライン再生・モーション生成・検証 | [APK](https://github.com/takago/MotionAI-DotNet/releases/download/v0.9.17/MotionAI-MotionTester-v0.9.17-arm64.apk) |

Questの開発者モードを有効にし，USBでPCに接続してUSBデバッグを許可します．PCにAndroid SDK Platform-Toolsを導入し，ダウンロード先のディレクトリで必要なAPKのインストールコマンドを実行してください．

```sh
adb devices
adb install -r MotionAI-LLMChat-v0.9.17-arm64.apk
adb install -r MotionAI-MotionTester-v0.9.17-arm64.apk
```

Questのアプリライブラリ（提供元不明のアプリ），または以下の対応するADBコマンドから起動できます．

```sh
adb shell am start -n jp.takago.motionai.llmchat/.MainActivity
adb shell am start -n jp.takago.motionai.motiontester/.MainActivity
```

両APKにはMiloを同梱しており，開発用署名を使用しています．Motion Testerにはオフライン再生用のモーションも同梱しています．Quest 2の開発ビルドで起動とVRM表示を確認済みですが，音声対話・ハンドトラッキング等は検証中です．オンライン機能にはQuestから接続可能なHTTPS/WSSサービスと非公開の接続設定が必要です．詳細は[LLMChatの設定手順](docs/LLMCHAT-ANDROID.ja.md)，[Motion Testerの設定手順](docs/StereoKit/ANDROID.md)，[Quest実機検証記録](docs/StereoKit/QUEST-v0.9.16.md)を参照してください．

## サンプル

| 用途 | Unity：Window > MotionAI | StereoKit |
| --- | --- | --- |
| SimpleMotion（単発） | SimpleMotion (Single) | `make simple-motion` |
| SimpleMotion（連続） | SimpleMotion (Continuous) | `make continuous-motion` |
| VoiceMotion | VoiceMotion | `make voice-motion` |
| LLMChat | LLMChat | `make llmchat-stereokit` |
| Motion Tester | Motion Tester | `make motion-tester` |

## ドキュメント

[接続・統合](docs/INTEGRATION.md) · [LLMChat](docs/LLMCHAT.ja.md) · [Avatar Performance](docs/AVATAR-PERFORMANCE-dev.ja.md) · [Android](docs/StereoKit/ANDROID.md) · [Quest](docs/LLMCHAT-ANDROID.ja.md) · [開発](docs/DEVELOPMENT.md) · [公開手順](docs/RELEASE.md) · [改修内容](docs/REFACTORING-v0.9.8.md)

コードはMITです．配布前に[素材の利用条件](samples/Shared/assets/README.md)と第三者ライセンスを確認してください．Quest 2のLLMChat・Motion TesterでVRM表示を確認済みです（開発ビルド）．音声対話・ハンドトラッキング・IL2CPPは未検証です．LLMChatでは実験的なPure C# AECを利用できます．[AECの設定・検証](docs/AEC.ja.md)を参照してください．問題がある場合はヘッドホンまたは半二重を利用してください．
