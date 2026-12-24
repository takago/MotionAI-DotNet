# MotionAI SDK for Unity

> **v0.9.16 開発版**：VoiceEngine v0.2.3を独立UPMとして先に導入してください．ソースビルドは同じ版のサブモジュールを参照します．全二重・ダブルトークは試験的です．Quest 2でLLMChat・Motion TesterのVRM表示を確認しました（開発ビルド）．音声対話・ハンドトラッキング等は要検証です．

開発中は `make unity` で生成した `external/VoiceEngine-DotNet/dist/Unity/package.json` を先に追加し，次に `dist/Unity/package.json` を追加してください．公開後はVoiceEngine `https://github.com/takago/VoiceEngine-DotNet.git#upm-v0.2.3` とMotionAIのGitタグを利用できます．ローカルNuGetが必要なら `make voiceengine-pack pack` を実行します．

Unity 6のPackage Managerで `https://github.com/takago/MotionAI-DotNet.git#upm-v0.9.16` を追加し，UniVRM 1.0 / UniGLTFを導入します．全サンプルとツールは標準収録され，Importは不要です．

**Window > MotionAI > Settings**でUnityプロジェクト外の非公開`settings.json`を選択または作成します．Motion Engine，Realtime Chat，Avatar Performanceの3タブで設定します．演技制御は共通の解析LLMと3機能の頻度を設定します．APIキーはマスク表示し，非公開ファイルだけに保存します．LLM・STT・TTSはGatewayのRealtimeプロファイルに任せます．Motion Engineは`/v1/models`による接続テスト，Realtime Chatは通信なしの設定確認ができます．

- VRM Models：インポート済みVRM・Humanoid Prefabを登録．
- SimpleMotion：単発・連続5秒の生成．
- VoiceMotion：音声指示．Play後にStart listening．
- LLMChat：Realtime対話．Play後にConnect．
- Motion Tester：オフライン再生を含む総合試験．起動時に共通設定を読み込む．
- LLMChatStudio：新規シーン作成と既存Humanoidへの組み込み．対話操作はGameビューで行う．

シーン作成前にモデル・保存先を選択します．標準は`Assets/MotionAI/Scenes`で，作成したファイルのパスを表示しProjectで選択します．既存シーンは上書きしません．Miloは初回使用時に`Assets/MotionAI/Models/MotionAI-Milo.vrm`へ展開し，UniVRMでインポートします．

ビルドしたアプリでは`MOTIONAI_SETTINGS`で外部ファイルを指定するか，作業ディレクトリの`settings.json`を使用します．環境変数による上書きも有効です．APIキーをGitやAssetsに含めないでください．

詳細は[ルートREADME](https://github.com/takago/MotionAI-DotNet/blob/main/README.ja.md)，[API](Documentation~/API.ja.md)，[ユーザガイド](Documentation~/USER-GUIDE.ja.md)，[アーキテクチャ](Documentation~/ARCHITECTURE.ja.md)，[制限](Documentation~/LIMITATIONS.ja.md)，[トラブルシューティング](Documentation~/TROUBLESHOOTING.ja.md) を参照してください．
