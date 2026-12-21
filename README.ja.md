# MotionAI-DotNet

[English](README.md) · [MotionAI](https://github.com/takago/MotionAI)

[VRM-Motion-Engine](https://github.com/takago/VRM-Motion-Engine) を利用するオープンソースの.NET SDKです．モーション生成・認識・ストリーミング・再生と自律動作を，共通CoreとUnity / StereoKitアダプタで提供します．

**v0.9.7 — 開発版（behavior-v2専用）**

## サンプルと総合試験

| 用途 | Unity | StereoKit |
| --- | --- | --- |
| SimpleMotion（単発） | Window > MotionAI > SimpleMotion (Single) | `make simple-motion` |
| SimpleMotion（連続） | Window > MotionAI > SimpleMotion (Continuous) | `make continuous-motion` |
| VoiceMotion | Window > MotionAI > VoiceMotion | `make voice-motion` |
| LLMChat | Window > MotionAI > LLMChat | `make llmchat-stereokit` |
| Motion Tester | Window > MotionAI > Motion Tester | `make motion-tester` |

SimpleMotionは5秒の動作生成を試す最小例です．単発は「両腕を真上に上げて，体をひねる」，連続は「恐る恐る歩く」です．UnityはSettings，StereoKitはsettings.jsonで接続先を設定します．VoiceMotionは音声による連続動作指示，LLMChatは音声・テキスト対話と，発話に応じた身振り・表情・頭上の感情テキストを統合する[Avatar Performance](docs/AVATAR-PERFORMANCE-dev.ja.md)の例です．Motion Testerはオフライン再生を含む総合試験ツールです．

## Unity 6

Package ManagerのInstall package from git URLに次を指定します．

```text
https://github.com/takago/MotionAI-DotNet.git#upm-v0.9.7
```

UniVRM 1.0 / UniGLTFを導入してください．SDKに全サンプルとツールを標準収録し，Importは不要です．**Window > MotionAI > Settings**で非公開の`settings.json`を選択または作成し，Motion Engineと必要に応じてRealtime Chatを設定します．SimpleMotion，VoiceMotionまたはLLMChatを開き，Miloまたは登録済みVRMとシーン保存先を選んで作成します．標準は`Assets/MotionAI/Scenes`で，作成先を表示しProjectで選択します．Playで実行します．[Unityガイド](adapters/Unity/README.ja.md)を参照してください．

更新前に旧サンプル（`.meta`を含む）をAssets外へ退避し，同一サンプルの複数バージョンを同時に導入しないでください．SDKのGUIDとRuntimeの型名は維持しています．廃止したオフライン専用サンプルのGUIDはオンライン生成用に流用しません．

## StereoKit / OpenXR / Android

```sh
git clone https://github.com/takago/MotionAI-DotNet.git
cd MotionAI-DotNet
git checkout v0.9.7
make setup
# 必要に応じて (umask 077; cp -n settings.example.json settings.json); chmod 600 settings.json
# settings.json の motion.baseUrl と motion.apiKey を設定
make simple-motion
make continuous-motion
make voice-motion
make motion-tester
```

PC版は`settings.json`を共用します．`SETTINGS_CONFIG=/path/to/settings.json`で別ファイルを指定できます．旧engine.json・avatar.jsonや個別指定も利用できます．`XR=1`でOpenXRを利用できます．Motion Testerは`make xr`，Android版は`make apk`です．[Androidセットアップ](docs/StereoKit/ANDROID.md)，[VoiceMotion](samples/StereoKit/VoiceMotion/README.md)，[LLMChat](docs/LLMCHAT.ja.md)，[Quest向けLLMChat](docs/LLMCHAT-QUEST.ja.md)，[uChatEngine](docs/UCHAT.md) を参照してください．LLMChatは非公開の`settings.json`のchatを設定し，Android版は`make llmchat-apk`を使います．AECは未実装です．

## 開発

```sh
make build
make test
make unity
make release
```

`make release`はローカルで配布物を作成するだけです．[開発手順](docs/DEVELOPMENT.md)，[リリース手順](docs/RELEASE.md)，[移行](docs/MIGRATION.md)，[素材の利用条件](samples/Shared/assets/README.md) を参照してください．コードはMITです．Unity Player/IL2CPPおよびAndroid実機の動作は別途確認してください．APIキーをGitに含めないでください．
