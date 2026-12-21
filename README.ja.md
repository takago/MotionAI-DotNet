# MotionAI-DotNet

[English](README.md) · [MotionAI](https://github.com/takago/MotionAI)

[VRM-Motion-Engine](https://github.com/takago/VRM-Motion-Engine) を利用するオープンソースの.NET SDKです．モーション生成・認識・ストリーミング・再生と自律動作を，共通CoreとUnity / StereoKitアダプタで提供します．

**v0.9.4 — 開発版（behavior-v2専用）**

## サンプルと総合試験

| 用途 | Unity | StereoKit |
| --- | --- | --- |
| SimpleMotion（単発） | Window > MotionAI > SimpleMotion > Single | `make simple-motion` |
| SimpleMotion（連続） | Window > MotionAI > SimpleMotion > Continuous | `make continuous-motion` |
| VoiceMotion | Window > MotionAI > VoiceMotion | `make voice-motion` |
| LLMChat | Window > MotionAI > LLMChat | `make llmchat-stereokit` |
| Motion Tester | Window > MotionAI > Motion Tester | `make motion-tester` |

SimpleMotionは5秒の動作生成を試す最小例です．単発は「両腕を真上に上げて，体をひねる」，連続は「恐る恐る歩く」です．UnityはMotionPlayerのInspector，StereoKitはengine.jsonで接続先を設定します．VoiceMotionは音声による連続動作指示，LLMChatは音声・テキスト対話の例です．Motion Testerはオフライン再生を含む総合試験ツールです．

## Unity 6

Package ManagerのInstall package from git URLに次を指定します．

```text
https://github.com/takago/MotionAI-DotNet.git#upm-v0.9.4
```

Window > MotionAI > Getting Startedを開き，共通URLとマスク表示のセッションキーを必要に応じて設定し，サンプルをImportします．SimpleMotionとVoiceMotionではMiloのMotionPlayerのInspectorでシーン別URLとセッションキーを設定してからPlayします．キーはEditorプロセス共通で，シーンやアセットには保存しません．Editor再起動後は環境変数を継承していなければ再入力してください．UniVRM 1.0 / UniGLTFを導入してMiloのシーンを作成し，Playします．SDK本体には別途.NET SDKは不要です．LLMChatのImportには任意の構築支援ツールLLMChatStudioも含まれます．そのソースとCLIは`tools/Unity/LLMChatStudio`に分離しています．[Unityガイド](adapters/Unity/README.ja.md) を参照してください．

更新前に旧サンプル（`.meta`を含む）をAssets外へ退避し，同一サンプルの複数バージョンを同時に導入しないでください．SDKのGUIDとRuntimeの型名は維持しています．廃止したオフライン専用サンプルのGUIDはオンライン生成用に流用しません．

## StereoKit / OpenXR / Android

```sh
git clone https://github.com/takago/MotionAI-DotNet.git
cd MotionAI-DotNet
git checkout v0.9.4
make setup
# 必要に応じて cp -n engine.example.json engine.json; chmod 600 engine.json
# engine.json の baseUrl と apiKey を設定
make simple-motion
make continuous-motion
make voice-motion
make motion-tester
```

3つのモーションサンプルはengine.jsonを共用します．`ENGINE_CONFIG=/path/to/engine.json`で別ファイルを選択でき，従来の`VOICE_CONFIG`と環境変数による上書きも利用できます．`XR=1`でOpenXRを利用できます．Motion Testerは`make xr`，Android版は`make apk`です．[Androidセットアップ](docs/StereoKit/ANDROID.md)，[VoiceMotion](samples/StereoKit/VoiceMotion/README.md)，[LLMChat](docs/LLMCHAT.ja.md)，[Quest向けLLMChat](docs/LLMCHAT-QUEST.ja.md)，[uChatEngine](docs/UCHAT.md) を参照してください．LLMChatは非公開の`avatar.json`を設定し，Android版は`make llmchat-apk`を使います．AECは未実装です．

## 開発

```sh
make build
make test
make unity
make release
```

`make release`はローカルで配布物を作成するだけです．[開発手順](docs/DEVELOPMENT.md)，[リリース手順](docs/RELEASE.md)，[移行](docs/MIGRATION.md)，[素材の利用条件](samples/Shared/assets/README.md) を参照してください．コードはMITです．Unity Player/IL2CPPおよびAndroid実機の動作は別途確認してください．APIキーをGitに含めないでください．
