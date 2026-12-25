# MotionAI-DotNet

[English](README.md) · [v0.9.19 ダウンロード](https://github.com/takago/MotionAI-DotNet/releases/tag/v0.9.19) · [MIT License](LICENSE)

**VRMキャラクターと会話し，AIの指示に応じて自然な動作をさせるためのC#/.NET SDKです．** UnityとStereoKitで共通のモーション処理を利用でき，Android/OpenXR向けアプリも用意しています．

## 何ができるか

- **モーション生成・再生**：テキストや音声の指示からモーションを生成し，VRMキャラクターに適用します．VRMAの読み込み・再生，ストリーミング生成にも対応します．
- **対話するアバター**：音声・テキスト対話と身振り・表情・リップシンク・頭上の感情テキストを組み合わせます．[Avatar Performance](docs/AVATAR-PERFORMANCE-dev.ja.md)で演技の頻度を調整できます．
- **認識・自律動作**：現在の姿勢をサーバーに送信し，モーション認識や自律動作，姿勢復帰に利用できます．
- **音声処理**：[VoiceEngine-DotNet](https://github.com/takago/VoiceEngine-DotNet)によるAEC，VAD，割り込み，音声自動調整を利用します．全二重・同時発話は試験的です．
- **共通SDK**：Unity 6，StereoKitのデスクトップ/OpenXR環境，Android ARM64のXRアプリでモーション処理を共有します．

モーション生成・認識は [VRM-Motion-Engine](https://github.com/takago/VRM-Motion-Engine)，Realtime音声対話は [OpenAI-Compat-Gateway](https://github.com/takago/OpenAI-Compat-Gateway) 等の対応サーバーが担当します．SDKにサーバーやAIモデルは含まれません．**VRMAのローカル再生はサーバーなしで試せます．**

## すぐに試す：アプリとサンプル

| アプリ／サンプル | 用途 | Unity | StereoKit (PC) | Android XR |
| --- | --- | --- | --- | --- |
| LLMChat | VRMとの音声対話・インタラクション | ○ | ○ | [APK](https://github.com/takago/MotionAI-DotNet/releases/download/v0.9.19/MotionAI-LLMChat-v0.9.19-arm64.apk) |
| MotionTester | VRMA再生・モーション生成・認識の試験 | ○ | ○ | [APK](https://github.com/takago/MotionAI-DotNet/releases/download/v0.9.19/MotionAI-MotionTester-v0.9.19-arm64.apk) |
| SimpleMotion | テキストによる単発・連続モーション生成 | ○ | ○ | — |
| VoiceMotion | 音声によるモーション指示 | ○ | ○ | — |

### Android / Meta Quest：APKを使う

Unityや.NET SDKの導入は不要です．Questでは開発者モードとUSBデバッグを有効にし，PCにADB（Android SDK Platform-Tools）を用意します．上の表から使いたいAPKをダウンロードしてください．

```bash
adb devices
# ダウンロードしたAPKを選んでインストール
adb install -r MotionAI-LLMChat-v0.9.19-arm64.apk
adb install -r MotionAI-MotionTester-v0.9.19-arm64.apk
```

ヘッドセットのアプリライブラリ（提供元不明のアプリ）から起動します．MotionTesterは同梱VRM・VRMAでオフライン再生を試せます．オンライン機能を利用するには端末から到達できるHTTPS/WSSの接続先と設定が必要です．

LLMChatの接続設定を転送する場合は，次のコマンドで設定ツールを取得します．ソースのビルドは不要です．`settings.json` は [設定例](settings.example.json) を参考に作成し，実際のURL・モデル・APIキーを設定してください．

```bash
git clone --branch v0.9.19 https://github.com/takago/MotionAI-DotNet.git
cd MotionAI-DotNet
make llmchat-config SETTINGS_CONFIG=/absolute/path/to/settings.json ADB=adb
adb shell pm grant jp.takago.motionai.llmchat android.permission.RECORD_AUDIO
```

アプリ上で接続を開始してください．任意の調整用TTS設定も転送できます．[LLMChat設定ガイド](docs/LLMCHAT-ANDROID.ja.md) ／ [MotionTester設定ガイド](docs/StereoKit/ANDROID.md)．v0.9.17以前のAPKから移行する場合は，新しいアプリIDへ設定を再転送します．

### Unity：Package Managerから導入する

Unity 6のPackage Managerで **Add package from git URL** を選択し，次の順に追加します．UniVRM 1.0 / UniGLTFも導入してください．

1. VoiceEngine v0.4.0：`https://github.com/takago/VoiceEngine-DotNet.git#upm-v0.4.0`
2. MotionAI v0.9.19：`https://github.com/takago/MotionAI-DotNet.git#upm-v0.9.19`

**Window > MotionAI > Settings** で非公開の設定ファイルを作成または指定し，**Window > MotionAI** の各サンプルからモデルを選んでシーンを作成します．LLMChatはPlay後に接続を開始します．まず同梱モデルを使い，動作を確認してから任意のVRMへ変更できます．詳細は [Unityガイド](adapters/MotionAI.Unity/README.ja.md)．

### StereoKit：Linuxのデスクトップで試す

.NET 10 SDKとStereoKitが動作するグラフィックス環境が必要です．`make setup` はユーザー領域に.NET SDKを導入します．

```bash
sudo apt install git make curl python3
git clone --branch v0.9.19 --recurse-submodules https://github.com/takago/MotionAI-DotNet.git
cd MotionAI-DotNet
make setup
(umask 077; cp -n settings.example.json settings.json)
make motion-tester
```

同梱VRM・VRMAを使ったMotionTesterが起動します．モーション生成を試す場合は `settings.json` の `motion` を，音声対話では `chat` も設定します．

```bash
make simple-motion       # テキストからモーション生成
make continuous-motion   # 連続モーション生成
make voice-motion        # 音声からモーション生成
make llmchat-stereokit   # アバターとの対話
```

任意のモデルは `VRM=/path/to/avatar.vrm`，MotionTesterのアニメーションは `VRMA=/path/to/motion.vrma` で指定します．OpenXRで対話する場合は `make llmchat-xr`，MotionTesterは `make xr` です．[LLMChatの設定・操作](docs/LLMCHAT.ja.md)．

## 接続設定と音声調整

| 設定セクション | 用途 |
| --- | --- |
| `motion` | モーション生成・認識サーバーのURL・モデル・APIキー |
| `chat.OpenAI_RealtimeAPI_Param` | Realtime音声対話のWSS URL・モデル・APIキー |
| `chat.Client_Internal_Param` | 音声処理・AEC・接続オプション |
| `llm` / `performance` | 任意の演技分析LLMと身振り・表情等の頻度 |

[settings.example.json](settings.example.json) の接続先は例です．実環境に置き換え，初回の会話では `chat.Client_Internal_Param.audioMode` を `halfDuplex` にして接続・入出力を確認することを推奨します．音声自動調整を試す場合は [audio-setup-tts.example.json](audio-setup-tts.example.json) を `audio-setup-tts.json` として設定ファイルの隣に置き，PCM16 WAV対応のTTSエンドポイントを設定します．[AECの説明](docs/AEC.ja.md)．秘密設定をGitや配布物に含めないでください．

## 自分の.NETアプリに組み込む

| パッケージ | 役割 |
| --- | --- |
| `MotionAI.Core` | VRMA読み込み・補間・通信・モーション管理（.NET Standard 2.1 / .NET 10） |
| `MotionAI.StereoKit` | StereoKit向けアダプター（.NET 10） |
| `jp.takago.motionai.unity` | Unity向けアダプター・エディターツール・サンプル（UPM） |

NuGetパッケージはGitHub Releasesで配布しています（NuGet.orgではありません）．.NET 10 SDKとGitHub CLI (`gh`) があれば，新しいコンソールアプリに次のように導入できます．

```bash
mkdir MotionDemo && cd MotionDemo
dotnet new console -f net10.0
mkdir packages
gh release download v0.9.19 -R takago/MotionAI-DotNet --pattern '*.nupkg' --dir packages
gh release download v0.4.0 -R takago/VoiceEngine-DotNet --pattern '*.nupkg' --dir packages
dotnet add package MotionAI.Core --version 0.9.19 --no-restore
dotnet restore --source "$PWD/packages" --source https://api.nuget.org/v3/index.json
```

`Program.cs` の最小例：VRMAファイルから姿勢を読み込みます（サーバー不要）．

```csharp
using MotionAI.Core;

var clip = MotionClip.Read(args[0]);
var pose = clip.Sample(clip.Duration / 2);
Console.WriteLine($"{clip.Duration:F2} s, {pose.Rotations.Count} bones");
```

`dotnet run --no-restore -- /path/to/motion.vrma` で実行します．StereoKitで描画するアプリには同様に `MotionAI.StereoKit` を追加します．Unityは上記UPMを利用してください．SDKの役割はモーション処理・通信であり，実際の描画は各アダプターが担当します．[統合APIと設計](docs/INTEGRATION.md)．

## 開発・リポジトリ構成

```text
src/MotionAI.Core/         共通ライブラリ
adapters/MotionAI.Unity/   Unityアダプター
adapters/MotionAI.StereoKit/  StereoKitアダプター
adapters/MotionAI.Android/ Android共通処理
samples/                   アプリ・サンプル（アプリ名.環境名）
external/VoiceEngine-DotNet/  音声ライブラリ（サブモジュール）
tests/  tools/  docs/       テスト・ビルドツール・資料
```

```bash
make audit && make test
make voiceengine-pack && make pack  # NuGet
make unity                         # ローカルUPM
make llmchat-unity                 # Unity EditorでLLMChatを試す
```

Androidのソースビルドは別途Android SDK・JDK・.NET Android workloadが必要です．`make setup-android`，`make doctor-android` で環境を用意し，`make llmchat-apk` / `make motiontester-apk` を実行します．[開発環境](docs/DEVELOPMENT.md) ／ [リリース手順](docs/RELEASE.md)．GitHubの自動生成ソースZIPにはサブモジュールの本体が含まれないため，ソースビルドには再帰的cloneを推奨します．

## 制限事項・移行

- v0.9.19のUnity版とQuest向け開発ビルドは開発者による動作確認済みです．最終UIの全項目，すべてのXR端末，IL2CPP/AOT，ハンドトラッキングを網羅的に検証したものではありません．
- Android XRは試験的対応です．音声自動調整用TTSの通信エラーが報告されており，解消は未確認です．全二重AECも環境に依存します．問題がある場合は半二重やヘッドホンを使用してください．
- v0.9.18以降はNuGet `MotionAI.Core` とUPM `jp.takago.motionai.unity` を使用します．旧UPMを外してから新パッケージを導入し，既存コードの名前空間を変更してください．Unityシーンの再作成が必要な場合があります．v0.9.19は [VoiceEngine v0.4.0のAPI変更](https://github.com/takago/VoiceEngine-DotNet/blob/v0.4.0/docs/API-MIGRATION-v040.md)に対応しています．

## 資料・ライセンス

[Unity](adapters/MotionAI.Unity/README.ja.md) · [LLMChat](docs/LLMCHAT.ja.md) · [Android XR](docs/LLMCHAT-ANDROID.ja.md) · [インタラクション](docs/INTERACTION.ja.md) · [Avatar Performance](docs/AVATAR-PERFORMANCE-dev.ja.md) · [AEC](docs/AEC.ja.md) · [変更履歴](CHANGELOG.md)

コードはMITライセンスです．VRM等の同梱素材は別途[素材の利用条件](samples/Shared/assets/README.md)と第三者ライセンスを確認してください．
