# VoiceAvatar Studio（Unity Editor）

Package ManagerでVoiceAvatarサンプルをインポートし，UniVRM 1.0／UniGLTFを導入してください．**Window → MotionAI → VoiceAvatar Studio** を開きます．EN／日本語ボタンで表示言語を切り替えられます．

1. 既存の `avatar.json` を指定します．APIキーをAssetsやGitに含めないでください．`AVATAR_CONFIG` が設定されている場合はそちらが優先されます．設定ファイルの確認はネットワーク通信を行いません．
2. 「Miloでシーンを作る」，またはProjectでインポート済みVRM／Prefabを選んで「指定モデルでシーンを作る」を押します．独自モデルは正しいTポーズ・+Z方向・足元のルートを確認してください．新規シーン名を指定します．既存のシーンファイルを上書きせず，カメラ・照明・AudioListener・VoiceAvatarを配置します．
3. 「Play Modeを開始」，続いてStudioの「音声対話を開始」またはGameビューのConnectを押します．

既存シーンではHierarchyのHumanoidを指定して「キャラクターにVoiceAvatarを追加」を押します．有効なTポーズ記録を維持します．既存カメラ・照明の制御と不足オブジェクト追加は初期状態でOFFです．外部ディスプレイやXR用カメラを使う場合はOFFのままにしてください．サンプルの床グリッドとGameビューのUIは残ります．複数のシーンを開いている場合もVoiceAvatarサンプルは1体にしてください．

FusionVRMから設定を移行する場合は，リポジトリで `python3 tools/import-fusionvrm-avatar.py` を実行し，生成された設定ファイルを指定します．既存CLIビルドは引き続き利用できます．AECは未実装なのでヘッドセットまたは半二重を使用してください．裸眼立体ディスプレイ・XRの実機連携は別途必要です．
