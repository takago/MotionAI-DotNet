# MotionAI SDK for Unity

[English](README.md) · [API](Documentation~/API.ja.md) · [ユーザガイド](Documentation~/USER-GUIDE.ja.md) · [制限事項](Documentation~/LIMITATIONS.ja.md)

## Quick start

1. Unity 6のPackage Managerで **Install package from git URL** を選び，`https://github.com/takago/MotionAI-DotNet.git#upm-v0.9.3` を指定します．
2. **Window > MotionAI > Getting Started** を開き，Package ManagerのSamplesから必要なサンプルをImportします．
3. 下記の各メニューから起動します．配布済みUPMパッケージには.NET SDKの追加導入は不要です．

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


SDKを開発する場合はMotionAI-DotNetのルートで `make unity` を実行し，`dist/Unity/package.json` をInstall package from diskで指定します．未ビルドのAdapterを直接導入しないでください．以前のパッケージを外してから切り替え，Motion Testerの複数バージョンを同時にImportしないでください．
