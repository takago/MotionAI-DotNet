# LLMChat：Android/OpenXR単体版（実験的対応）

> v0.9.18：AndroidパッケージIDを変更しました．新規アプリとして導入し，設定を再転送してください．Questは試験対象であり，必須端末ではありません．実機の音声自動調整TTSのHTTPエラーは未解決です．

> v0.9.17: [XR relaunch fix and testing](StereoKit/QUEST-XR-RELAUNCH.md). LLMChat development build relaunch reported normal.

> v0.9.16: [Shared Quest rendering defaults and APK installation](StereoKit/QUEST-v0.9.16.md). Motion Tester rendering improved on a Quest 2 development build; other runtime checks remain pending.

> v0.9.15 update: [Quest 2 startup/rendering verification and remaining limitations](StereoKit/QUEST-v0.9.15.md). The earlier hardware status below describes the prior baseline.

[English](LLMCHAT-ANDROID.md) ｜ [PC版と共通設定](LLMCHAT.ja.md)

StereoKit/OpenXRを利用するAndroid ARM64アプリです．PC版と同じ音声対話・モーション処理・表示設定を使います．PCからの映像ストリーミングは不要ですが，QuestからRealtime GatewayとVRM-Motion-Engineへのネットワーク接続が必要です．従来の `make apk` で生成するMotionTesterとは別アプリ（`jp.takago.motionai.llmchat`）です．

**確認状況：** Unity/StereoKitのPC版は開発者による動作確認済みです．Quest版のAPK生成・実機での音声，OpenXR，設定保存，サスペンド復帰は未確認です．

## 1．Questが手元になくてもできる準備（Linux）

リポジトリのルートで実行します．v0.9.0のQuest対応差分を適用済みであることが前提です．

```bash
cd /path/to/MotionAI-DotNet
make doctor-android
```

標準のSDKは `$HOME/.dotnet`，Android SDKは `$HOME/Android/Sdk`，JDKは `$HOME/Android/jdk` です．既存の環境を使い，apt版.NET SDKには切り替えません．JDK 21，Android SDKのコマンドラインツール，platform-toolsが必要です．Android workloadが未導入の場合のみ以下を実行してください．

```bash
make setup-android
make doctor-android
# Android SDKのライセンスを確認した上で，不足パッケージを導入する場合：
make llmchat-android-deps ACCEPT_ANDROID_LICENSES=yes
```

SDK/JDKの場所が異なる場合は `ANDROID_HOME` と `JAVA_HOME` をMakeの変数として指定できます．通常は変更不要です．既存の `make apk` の環境が動く場合，まずそのまま試してください．

```bash
make llmchat-apk
```

APKの生成にはQuestのUSB接続は不要です．生成先：

```text
samples/LLMChat.Android/bin/Release/net10.0-android/android-arm64/publish/jp.takago.motionai.llmchat-Signed.apk
```

ARM64ライブラリ，VRMアセット，秘密設定ファイル名の検査を行います（包括的な秘密情報検査ではありません）．開発用署名のAPKです．標準モデルはMiloで，別のVRMを入れる場合は次のように再ビルドします．

```bash
make llmchat-apk VRM=/absolute/path/to/character.vrm
```

## 2．接続設定を準備する

PC版で動作した `settings.json` をそのまま利用できます．なければ[共通設定手順](LLMCHAT.ja.md)に従います．次の項目を確認してください．

| 項目 | Questでの条件 |
|---|---|
| `motion.baseUrl` | Questから到達できるHTTPSのEngine URL（末尾 `/v1`） |
| `chat.OpenAI_RealtimeAPI_Param.url` | Questから到達できるWSSのRealtime URL（通常 `/v1/realtime`） |
| `chat.OpenAI_RealtimeAPI_Param.model` | Gatewayで登録したRealtimeプロファイル名 |
| `motion.apiKey` / `chat.OpenAI_RealtimeAPI_Param.apiKey` | 各サーバに対応するキー |
| `chat.Client_Internal_Param.audioMode` | `aecFullDuplex`（既定），`fullDuplex`（AECなし），`halfDuplex`（半二重） |
| `skipTlsVerification` | 原則として両サービスとも `false` |

`localhost` や `127.0.0.1` はQuest自身を指すため転送ツールが拒否します．PCのVPNは自動で共有されません．Questとサーバ間の経路，DNS，ファイアウォール，TLS証明書を確認してください．環境変数 `MOTION_API_BASE_URL`，`MOTION_API_KEY`，`UCHAT_URL`，`UCHAT_MODEL`，`UCHAT_API_KEY` が設定されている場合，転送時にJSONの該当値を上書きします．推論強度はGatewayのRealtimeプロファイル側で設定します．

## 3．Questを入手・接続したら

1. Metaの開発者モードを有効にする（必要に応じて開発者登録）．USBデータ通信対応ケーブルで接続する．
2. ヘッドセット内でUSBデバッグ許可を承認する．
3. PCで次を実行し，端末が `device` として表示されることを確認する．

```bash
export PATH="$HOME/Android/Sdk/platform-tools:$PATH"
adb devices -l
```

`unauthorized` の場合はQuest内の許可画面を確認します．複数台接続している場合は `export ANDROID_SERIAL=端末シリアル` で対象を指定します．

**すでにAPKを作ってある場合（再ビルド不要）：**

```bash
make llmchat-install
make llmchat-config
```

**まとめてビルド・インストール・設定転送・起動する場合：**

```bash
make llmchat-android
# 別のモデル・設定を使う例：
# make llmchat-android VRM=/absolute/path/avatar.vrm SETTINGS_CONFIG=settings.local.json
```

`ADB=/path/to/adb` または `ADB=adb` でADBを変更できます．設定転送は既存のLLMChatプロセスを停止してから起動し直します．マイク許可を求められたら許可してください．VR空間内の **Connect** を押すと会話が始まります．ADBコマンドの成功は，設定の取り込み・XR起動・会話の成功を保証しません．Questの画面とログで確認してください．

## 4．VR内での操作と確認

- まず等身大のVRMと1m間隔の床グリッドを確認する．床の高さが合わない場合は **View settings → Floor calibration (m)** で調整する（1.4mが床オフセット0の初期値）．距離・方向・照明・グリッドも調整できる．**Save view** で端末内に保存する．
- Connectを押し，「こんにちは」「右手を振って」「その場で歩いて」「止まって」などと話す．音声・日本語字幕・モーションを確認する．
- Mute microphone，Interrupt response，Disconnect，Quitを確認する．日本語の文字表示は端末のシステムフォントに依存する．文字入力IMEや絵文字まで保証するものではない．
- ヘッドセットの取り外し・復帰，アプリの中断・再開，Wi-Fiの切断・復帰を確認する．中断時は次の描画フレームで切断する設計で，復帰後は再度Connectが必要になる．マイク権限を拒否した場合は許可してアプリを再起動する．

設定が保存されていれば，次回からQuest内のアプリ一覧（提供元不明のアプリ等，OSによって異なる）から **LLMChat** を起動できます．PCやUSBケーブルは不要です．

## 5．更新・設定だけの変更

```bash
# 接続URL・APIキー・声・半二重設定などを変更した場合
make llmchat-config
# 別の設定ファイルを使う場合
make llmchat-config SETTINGS_CONFIG=settings.local.json
# ソースやVRMを更新した場合
make llmchat-apk
make llmchat-install
# 起動（設定取り込み済みの場合）
adb shell am start -n jp.takago.motionai.llmchat/.MainActivity
```

同一パッケージID・同一署名なら `adb install -r` による更新で暗号化設定・表示設定が維持される設計です．アンインストールやデータ消去で設定は失われます．署名不一致時はすぐにアンインストールせず，署名を確認してください．配布時はAndroidのversionCodeの増加も必要です．

## 音声自動調整用TTS設定の転送

`make llmchat-config` は `~/Downloads/MotionAI-settings.json` が存在する場合，既定でそれを使用します．存在しない場合は従来どおりリポジトリ内の `settings.json` を使用します．`SETTINGS_CONFIG` または `MOTIONAI_SETTINGS` で明示指定できます．指定した接続設定と同じディレクトリの `audio-setup-tts.json` も，存在すれば一緒に転送します．別のファイルを使う場合は次のように指定できます．

```bash
make llmchat-config SETTINGS_CONFIG="$HOME/Downloads/MotionAI-settings.json" TTS_CONFIG="$HOME/Downloads/audio-setup-tts.json"
```

TTSにはQuestから到達可能なHTTPSのOpenAI互換音声合成URLとモデル名が必要です．PCM16 WAVに対応するサーバを指定してください．任意の音声名・APIキーと既存の追加項目は保持します．`TTS_CONFIG=none` または既定のTTSファイルがない場合は，通常の設定だけを送り，既存の保存済みTTS設定を維持します．明示指定したファイルが見つからない場合やJSONが不正な場合は転送前に停止します．

初回はこの機能を含むAPKへの更新が必要です．以降はAPKの再ビルド不要です．`adb logcat -d -s LLMChat` の `ADB TTS configuration imported` とアプリの「TTS設定あり」を確認し，音声自動調整を試してください．取り込み成功とTTSサーバへの接続成功は別です．TTSが未設定でも通常の会話と詳細音声診断は使用できます．

TTS設定はAndroid Keystoreによる暗号化ファイル `avatar.tts.enc` に保存します．既存VoiceEngineのファイル読み込みAPIに対応するため，音声自動調整中だけアプリ専用キャッシュに平文を作成し，調整を閉じた時・終了時・次回起動時に削除します．異常終了や強制停止直後には次回起動まで残る場合があります．ADB転送用の平文も取り込み後に削除しますが，起動に至らない場合は残ることがあります．ログにAPIキーやURLを出力しません．Android実機での取り込み・音声合成・調整結果は別途検証してください．

## 6．設定の保存と安全性

APIキーをAPKやGitに入れません．ホストの転送ツールは一時ファイルを0600で作り，ADBで `/sdcard/Android/data/jp.takago.motionai.llmchat/files/settings.json` に転送します．アプリは起動時に検証し，Android KeystoreのAES-GCM鍵で暗号化してアプリ内部の `avatar.settings.enc` に保存し，転送ファイルを削除します．不正な設定は既存の暗号化設定を上書きしませんが，その起動は失敗します．起動し直すと以前の設定を利用できます．

起動前に転送が失敗した場合やマイク許可画面で止めた場合などは平文が残る可能性があります．転送を中止した場合は次で削除します．

```bash
adb shell rm -f /sdcard/Android/data/jp.takago.motionai.llmchat/files/settings.json \
  /sdcard/Android/data/jp.takago.motionai.llmchat/files/audio-setup-tts.json
```

表示設定は内部の `avatar.view.json` に分離されています．PC側の表示設定を自動転送する機能ではありません．

## 7．トラブルシューティング

| 症状 | 確認事項 |
|---|---|
| Android workloadがない | `make setup-android`，`make doctor-android` |
| SDKパッケージ不足 | ライセンス確認後 `make llmchat-android-deps ACCEPT_ANDROID_LICENSES=yes` |
| ADBで認識しない | `adb devices -l`，USBデバッグ許可，ケーブル，LinuxのUSB権限 |
| ADB転送先を作れない | Quest内でアプリを一度起動してから `make llmchat-config` を再実行 |
| 起動直後に終了 | 未設定，設定不正，OpenXR初期化失敗をログで確認 |
| Connectに失敗 | HTTPS/WSS，モデル名，キー，Questからの経路，証明書を確認 |
| 音声入力できない | マイク権限を許可し再起動，Mute解除を確認 |
| AIが自身の声に反応する | `chat.Client_Internal_Param.audioMode: "halfDuplex"` にして再転送，音量やイヤホンを調整 |
| 日本語が欠ける | Androidシステムフォントの対応状況を確認 |
| 床の位置がずれる | Questの境界・床設定とFloor calibrationを確認 |

```bash
adb logcat -s LLMChat
# 保存済みログだけを取得する場合
adb logcat -d -s LLMChat
```

ログを共有する場合はURLやキー等の機密情報を確認して除去してください．

## 8．実機試験チェックリスト

- [ ] APK生成・インストール・起動・マイク許可
- [ ] 設定取り込みと再起動後の復元（転送ファイルが残っていない）
- [ ] 音声対話・音声モーション指示・停止・自律動作
- [ ] マイクミュート，割り込み，半二重，切断
- [ ] 日本語表示・UI操作・グリッド・床位置・表示設定保存
- [ ] Questの中断/復帰，ネットワーク切断/復帰，終了
- [ ] 更新インストール後も保存設定が残る

AECは実験的な実装で，Quest実機での遅延・処理速度は未検証です．StereoKitのVRM表情・リップシンクはQuestで未検証であり，MRパススルーは未対応です．Quest実機での動作が確認できるまでは実験的機能として扱います．
