# MotionAI SDK for Unity

[English](README.md) · [API](Documentation~/API.ja.md) · [ユーザガイド](Documentation~/USER-GUIDE.ja.md) · [制限事項](Documentation~/LIMITATIONS.ja.md)

## Quick start

1. Unity 6のPackage Managerで **Install package from git URL** を選び，`https://github.com/takago/MotionAI-DotNet.git#upm-v0.8.1` を指定します．
2. Samplesで必要に応じてQuick Start（最小サンプル）またはFull Demo（統合デモ）をImportします．自作アプリにはSDKだけで十分です．配布済みパッケージの利用に.NET SDKの導入は不要です．
3. 既存Humanoidを使うか，Edit Modeで GameObject > MotionAI > Create test humanoid を実行し，Tポーズを記録します．Quick StartではBasicMotionコンポーネントと同梱TextAssetを使用します．Full Demoは Window > MotionAI > MotionAI Unity Demo を開き，再生対象を選んでPlay Modeに入り，「ファイル」タブから同梱モーションを読み込み再生します．AI機能にはEngineの接続設定が必要です．

SDKを開発する場合はMotionAI-DotNetのルートで `make unity` を実行し，`dist/Unity/package.json` をInstall package from diskで指定します．未ビルドのAdapterを直接導入しないでください．以前のパッケージを外してから切り替え，Full Demoの複数バージョンを同時にImportしないでください．
