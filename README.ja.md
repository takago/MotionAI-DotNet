# MotionAI-DotNet

[English](README.md) · [MotionAI](https://github.com/takago/MotionAI)

[VRM-Motion-Engine](https://github.com/takago/VRM-Motion-Engine)を利用するためのオープンソース.NET SDKです．ヒューマノイドのモーション生成・認識・ストリーミング・再生，姿勢を条件とした生成，自律動作に対応します．UnityとStereoKitは描画環境に依存しない共通Coreを利用します．

**v0.9.3 — 開発版・behavior-v2専用．** GitサブモジュールやAIモデルの重みは含みません．

## Unity Editorで最初に行うこと

1. Unity 6のPackage ManagerでInstall package from git URLを選び，MotionAI SDK for Unityを導入します（README内のバージョン付きURLを使用します）．
2. **Window > MotionAI > Getting Started** を開きます．SDK本体に含まれるため，サンプル未導入でも利用できます．
3. Package ManagerでMotionAI SDK for UnityのSamplesを開き，必要なサンプルをImportします．Getting Startedに戻るか，各メニューを直接開きます．

| サンプル | Unity Editorの起動メニュー | 用途 |
| --- | --- | --- |
| Quick Start | Window > MotionAI > Quick Start | オフライン試験シーンを作成・再生．EngineやUniVRMは不要．最小C#例は`BasicMotion.cs`． |
| Motion Tester | Window > MotionAI > Motion Tester | モーション生成・再生・認識・音声動作指示・自律動作の試験．AI機能にはEngineが必要． |
| Avatar Studio | Window > MotionAI > Avatar Studio | 音声・テキスト対話が可能なAIキャラクターを構築・組み込み．Engine，Realtime API，`avatar.json`が必要． |

更新時は旧サンプルのフォルダを`.meta`ファイルごとAssets外にバックアップし，旧版と新版を重複してImportしないでください．Full DemoはMotion Tester，VoiceAvatarはAvatar Studioに名称変更しました．置換後は既存シーンの参照も確認してください．VRMを利用する場合はUniVRM 1.0／UniGLTFを導入します．`avatar.json`はAssetsやGitの外に置きます．

## VoiceAvatar（開発版）

**ビルド・実行：** [PC版・共通設定](docs/VOICEAVATAR.ja.md) ｜ [Quest単体版（実験的対応）](docs/VOICEAVATAR-QUEST.ja.md)．Questがなくても `make voiceavatar-apk` でビルドでき，後日 `make voiceavatar-install` と `make voiceavatar-config` で起動できます．Quest実機確認は未完了です．

付加機能 **uChatEngine** はOpenAI互換Realtime APIで音声・テキスト対話を行い，ツール呼び出しでモーションを制御します．`samples/Shared/avatar.example.json` を設定して `make voiceavatar-stereokit`，`make voiceavatar-xr` または `make voiceavatar-unity` を実行してください．[VoiceAvatar](docs/VOICEAVATAR.md)，[uChatEngine](docs/UCHAT.md)を参照してください．AECは含みません．ヘッドセットまたは半二重モードを使用してください．

## デモ

![StereoKitとUnityで動作する共通デモアバターMilo](docs/images/motionai-stereokit-unity-demo.png)

共通SDKとVRM-Motion-Engineを利用するMiloの実行例．左：StereoKit（デスクトップシミュレータ），右：Unity Motion Tester．

## Unity 6

Package Managerで **Install package from git URL** を選択し，以下を指定します．

```text
https://github.com/takago/MotionAI-DotNet.git#upm-v0.9.3
```

自作アプリにはSDKだけで十分です．配布済みUPMパッケージの利用に.NET SDKの別途導入は不要です．上記の導入手順と[Unityガイド](adapters/Unity/README.ja.md)を参照してください．

Motion Testerでは，[UniVRM / UniGLTF](https://github.com/vrm-c/UniVRM)（MIT）の任意導入により，共通デモアバターMiloの配置やVRM 1.0・GLB・glTFの配置に対応します．VRMコンソーシアム，UniVRMの開発者・コントリビューターの皆様に深く感謝します．[Motion Testerガイド](demos/Unity/FullDemo/README.ja.md)，[謝辞とライセンス](demos/Unity/FullDemo/THIRD-PARTY-NOTICES.md)を参照してください．

## StereoKit / OpenXR / Android

```sh
git clone https://github.com/takago/MotionAI-DotNet.git
cd MotionAI-DotNet
git checkout v0.9.3
make setup
make sample-stereokit
make run
```

`make sample-stereokit` は最小オフライン再生，`make run` は統合デモのデスクトップシミュレータを起動します．OpenXRは `make xr`，[Android環境構築](docs/StereoKit/ANDROID.md)後は `make apk` を使います．標準では `~/.dotnet` のMicrosoft .NET 10 SDKを利用します．

音声指示を継続的に受け付けるサンプルは `make sample-voice` で実行できます（[Continuous Voice](samples/StereoKit/ContinuousVoice/README.md)）．

## Engineとの接続

オフラインVRMA再生にはサーバは不要です．AI機能には設定済みのEngineが必要です．API Base URLはOpenAI互換の `/v1` までを推奨します（例：`https://gateway.example/v1`）．接続確認は `/v1/models` を使用し，Engine標準設定は別途確認します．`/health` は不要です．自律動作・姿勢復帰にはbehavior-v2（Engine v0.16.0以降を推奨）が必要ですが，姿勢ストリームのプロトコルはv1のままです．TLS証明書検証を有効にし，APIキーをGitに登録しないでください．[統合ガイド](docs/INTEGRATION.md)，[behavior-v2](docs/BEHAVIOR-V2.md)を参照してください．

## SDKの開発

| ディレクトリ | 用途 |
|---|---|
| `src/MotionAI.DotNet` | 共通通信・モーション・姿勢・復旧・PCM |
| `adapters` | Unity SDK・StereoKit描画アダプタ |
| `samples`，`demos` | 最小サンプル・統合デモ |
| `tests` | 8つのSmokeテスト（Unity Editorテストはadapter内） |
| `dist` | 生成された配布物（Git登録対象外） |

```sh
make build       # Core: netstandard2.1とnet10.0
make test        # デスクトップ一式のビルドとSmokeテスト
make unity       # ローカルUPMパッケージ dist/Unity
make release     # NuGet・UPMの配布物生成（pushなし）
```

Unity SDKの開発では `dist/Unity/package.json` をディスクから導入します．NuGetパッケージはGitHub Releaseから配布します（nuget.orgへの公開は保証しません）．[開発手順](docs/DEVELOPMENT.md)，[リリース手順](docs/RELEASE.md)，[移行ガイド](docs/MIGRATION.md)を参照してください．

## 開発状況・ライセンス

従来版のUnity Motion Tester，StereoKitデスクトップ動作，APK生成は開発者が確認しています．各リリースで再確認してください．Android実機およびUnity Player・IL2CPP/AOTの動作は未確認です．APIは変更される場合があります．コードはMITライセンスで，同梱素材と外部依存には個別の条件があります（[素材について](samples/Shared/assets/README.md)）．
