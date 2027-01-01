# LLMChat：ビルド・実行ガイド

[English](LLMCHAT.md) ｜ [Quest単体版の詳細手順](LLMCHAT-ANDROID.ja.md)

LLMChatはVoiceEngine-DotNetのRealtimeEngineとモーション機能を組み合わせたサンプルです．Realtime GatewayとVRM-Motion-Engineの2つのサービスを使います．既存のフルデモとは別です．以下はv0.9.10開発版の手順です．

PC版の標準設定は `settings.json` です．motion/chat構造を使用します．`make llmchat-stereokit SETTINGS_CONFIG=/path/to/settings.json` で別ファイルを指定します．

接続先URLを環境変数で変更する場合は，対応するAPIキーも明示してください．以前の接続先のAPIキーやTLS検証無効設定は引き継ぎません．

## 1．共通設定

設定は `chat.OpenAI_RealtimeAPI_Param`（Realtime標準）と `chat.Client_Internal_Param`（ローカル音声処理・接続制御）の2区分．旧形式も読み込める．明示的な変換は `python3 tools/migrate-chat-settings.py settings.json` で行う（元のファイルを権限0600の `.pre-v0920.bak` に保存）．新旧混在時は新形式の値を優先する．APIキーを含むためバックアップも公開しない．旧 `gatewayExtensions` と `speechStartMs` は移行時に削除する．Gateway v1.6.0では `transcriptionModel` を空欄にするとプロファイルの既定STTを使う．旧Gatewayモードで無視されていたモデル名は移行時に除去する．発話開始時間はGateway側で設定する．OpenAI本家では対応する文字起こしモデルを明示する．

リポジトリのルートで実行します．既に動作する `settings.json` がある場合は再作成不要です．FusionVRMの設定を移行する場合：

```bash
python3 tools/import-fusionvrm-avatar.py
```

標準では `~/.config/fusionvrm/config.json`（XDG_CONFIG_HOMEにも対応）から変換し，0600権限で `settings.json` を作ります．既存ファイルを上書きしません．`--source`，`--output settings.local.json`，`--half-duplex` も利用できます．変換できない場合は手動設定にします．

```bash
# 設定がない場合のみ
(umask 077; cp -n settings.example.json settings.json)
chmod 600 settings.json
# エディタでURL・モデル・APIキーを設定
```

| JSON項目 | 内容 |
|---|---|
| `motion.baseUrl` | Motion EngineのベースURL（通常 `/v1`） |
| `motion.apiKey` | Motion EngineのAPIキー |
| `chat.OpenAI_RealtimeAPI_Param.url` | Realtime WebSocket URL（通常 `/v1/realtime`） |
| `chat.OpenAI_RealtimeAPI_Param.model` | Gatewayで登録したRealtimeプロファイル名 |
| `chat.OpenAI_RealtimeAPI_Param.apiKey` | Realtime用APIキー |
| `chat.OpenAI_RealtimeAPI_Param.voice` / `chat.OpenAI_RealtimeAPI_Param.instructions` | 音声と人格・会話指示 |
| `chat.Client_Internal_Param.audioMode` | `aecFullDuplex`（既定），`fullDuplex`（AECなし），`halfDuplex`（半二重） |
| `chat.Client_Internal_Param.aecTaps` / `chat.Client_Internal_Param.aecMaxDelayMs` | 適応フィルタ長と最大推定遅延（既定1024／500） |

TLS検証は原則有効にします．推論強度はGatewayのRealtimeプロファイルで設定します．LLMChat側には独立したreasoning_effort設定はありません．設定ファイルをGitに登録したり公開したりしないでください．`SETTINGS_CONFIG=/path/to/settings.json` で使用する設定を指定できます．環境変数 `MOTION_API_KEY`，`MOTION_API_BASE_URL`，`UCHAT_API_KEY`，`UCHAT_URL`，`UCHAT_MODEL` は設定値に優先します．

## 2．StereoKit PC版

```bash
make doctor
# SDKが未導入の場合のみ make setup
make llmchat-stereokit
```

日本語が表示されない場合は `sudo apt install fonts-noto-cjk` を実行します．`MOTIONAI_FONT` で日本語対応フォントの絶対パスを指定できます．OpenXRランタイムを設定済みのPCでVR表示する場合は `make llmchat-xr` です．Quest単体のAPKとは異なります．

```bash
make llmchat-stereokit VRM=/absolute/path/avatar.vrm
# 特定のマイクを指定する例
# make llmchat-stereokit MIC=default
make llmchat-xr
```

## 3．Unity PC版（Linux）

Unity 6，ライセンス認証済みのEditor，Linux Standalone Build Supportを用意します．確認済みの環境はUnity 6000.7.1f1とUniVRM v0.131.4です．

```bash
export UNITY_EDITOR="$HOME/Unity/Hub/Editor/6000.7.1f1/Editor/Unity"
make llmchat-unity
```

生成専用のUnityプロジェクトを `dist/LLMChatUnity-v0918` に作成し，UniVRMとローカルUPMを導入，ビルド，起動します．既存のUnityプロジェクトは変更しません．初回は依存パッケージの取得が必要です．

```bash
make llmchat-unity-prepare # プロジェクト生成のみ
make llmchat-unity-build   # プレイヤー生成まで
make llmchat-unity VRM=/absolute/path/avatar.vrm # モデル変更時
```

**設定だけ変更した場合，ビルドし直す必要はありません．**

```bash
MOTIONAI_SETTINGS="$PWD/settings.json" ./dist/LLMChatPlayer/LLMChat.x86_64
```

Unityのビルドログは `dist/unity-llmchat.log`，初回プロジェクト作成ログは `dist/unity-create.log` です．

```bash
grep -inE 'error|exception|failed|CS[0-9]{4}' dist/unity-llmchat.log | tail -n 60
```

## 4．実行時の操作

Connectで音声対話を始めます．日本語で話す・動作を指示する・自律動作を指示することができます．Mute microphone，Interrupt response，Disconnectも利用できます．

View settingsで照明，カメラ距離・高さ，表示方向，1m床グリッドの表示と範囲（10/20/40m）を調整できます．Save viewで設定を保存します．Unity版にはさらに解像度（HD/FHD/WQHD/4K/デスクトップ），ウィンドウ・全画面，MSAA Off/2x/4x/8x，Save displayがあります．初期値はFHD・8x MSAAです．実際の表示解像度やMSAAはOS・GPU・描画方式に依存します．Unityの照明調整は欠落したテクスチャや非対応シェーダの修復ではありません．

| ファイル | 内容 |
|---|---|
| `settings.json` | API接続・会話設定（秘密情報あり） |
| `settings.view.json` | 共通の照明・位置・グリッド設定 |
| `settings.display.json` | Unity固有の解像度・画質設定 |

`MOTIONAI_SETTINGS` が別名の場合，対応する名前のサイドカーを使います（例：`settings.local.view.json`）．保存は明示的に行います．Resetは保存するまでファイルに反映されません．StereoKitとUnityでは照明方式が異なります．

## 5．Quest単体版（Android ARM64）

**Questがなくてもビルド可能です．** 詳細は[Quest実行ガイド](LLMCHAT-ANDROID.ja.md)を参照してください．

```bash
make doctor-android
make llmchat-apk           # APK生成のみ
# 後日，QuestをUSB接続してADB認証した後：
make llmchat-install
make llmchat-config
# または全部まとめて：make llmchat-quest
```

Unity/StereoKit PC版は開発者による動作確認済み．Quest版はAPK生成と実機の確認が未完了であり，実験的対応です．

<!-- voiceavatar-studio -->
## LLMChatEditor（Unity Editor）

LLMChatEditorはSDKに標準収録されます．UniVRM 1.0／UniGLTFを導入してください．**Window → MotionAI → LLMChatEditor** を開きます．EN／日本語ボタンで表示言語を切り替えられます．

1. Settingsで共通の `settings.json` を指定します．APIキーをAssetsやGitに含めないでください．`MOTIONAI_SETTINGS` が設定されている場合はそちらが優先されます．設定ファイルの確認はネットワーク通信を行いません．
2. シーン作成タブでMiloまたは登録済みVRM／Prefabを選び，保存先を指定してシーンを作成します．独自モデルは正しいTポーズ・+Z方向・足元のルートを確認してください．新規シーン名を指定します．既存のシーンファイルを上書きせず，カメラ・照明・AudioListener・LLMChatを配置します．
3. 「Play Modeを開始」，続いてGameビューのConnectを押します．

既存シーンではHierarchyのHumanoidを指定して「LLMChatを組み込む」を押します．有効なTポーズ記録を維持します．既存カメラ・照明の制御と不足オブジェクト追加は初期状態でOFFです．外部ディスプレイやXR用カメラを使う場合はOFFのままにしてください．サンプルの床グリッドとGameビューのUIは残ります．複数のシーンを開いている場合もLLMChatサンプルは1体にしてください．

FusionVRMから設定を移行する場合は，リポジトリで `python3 tools/import-fusionvrm-avatar.py` を実行し，生成された設定ファイルを指定します．既存CLIビルドは引き続き利用できます．AEC付き全二重を既定とし，問題がある場合はヘッドセットまたは半二重を使用してください．[AECの設定・検証](AEC.ja.md)を参照してください．裸眼立体ディスプレイ・XRの実機連携は別途必要です．
