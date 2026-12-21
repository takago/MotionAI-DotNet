# MotionAI SDK for Unity

Unity 6のPackage Managerで `https://github.com/takago/MotionAI-DotNet.git#upm-v0.9.4` を追加し，Window > MotionAI > Getting Startedを開きます．UniVRM 1.0 / UniGLTFを導入し，必要なサンプルをImportしてください．Getting Startedで新規シーン用URLと共通セッションキーを指定できます．InspectorのURLはシーンに保存されますが，キーはEditorプロセス内だけで保持します．

- SimpleMotion：単発・連続5秒の生成．対応するシーンを作成し，MotionPlayerのInspectorでURLとAPIキーを設定してPlay．
- VoiceMotion：音声指示．シーンを作成しPlay後にStart listening．
- LLMChat：Realtime APIによる対話．`avatar.json`を設定し，Play後にConnect．任意のLLMChatStudioを含みます．
- Motion Tester：オフライン再生とAI機能の総合試験．

旧サンプルは`.meta`ごとAssets外に退避し，実際の接続情報をGitに含めないでください．SDK本体はサンプルなしでも使えます．

詳細は[ルートREADME](https://github.com/takago/MotionAI-DotNet/blob/main/README.ja.md)，[API](Documentation~/API.ja.md)，[ユーザガイド](Documentation~/USER-GUIDE.ja.md)，[アーキテクチャ](Documentation~/ARCHITECTURE.ja.md)，[制限](Documentation~/LIMITATIONS.ja.md)，[トラブルシューティング](Documentation~/TROUBLESHOOTING.ja.md) を参照してください．
