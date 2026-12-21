# 会話連動モーション / Speech motion (v0.9.7)

現在の設定と演技制御の詳細は[Avatar Performance](AVATAR-PERFORMANCE-dev.ja.md) / [English](AVATAR-PERFORMANCE.md)を参照してください．以下の旧設定も引き続き使用できます．

LLMChatのAI自身の発話から，別のOpenAI互換LLMで意味に合った身振りを生成します．音声応答は動作解析や生成を待ちません．UnityとStereoKitで共通のCoreを利用します．

## 設定 / Configuration

既存の非公開settings.jsonに次の2セクションを追加します．motionとchatは既存の値を維持してください．

```json
{
  "llm": {
    "enabled": true,
    "baseUrl": "https://your-llm-server.example/v1",
    "apiKey": "",
    "model": "your-model",
    "reasoningEffort": "auto",
    "timeout": 10,
    "allowInsecureRemoteHttp": false
  },
  "speechMotion": {
    "frequency": "normal"
  }
}
```

これは追加するセクションの例であり，既存ファイル全体の置き換えではありません．`baseUrl`は`/chat/completions`の手前まで指定します．`auto`ではreasoning_effortを送信しません．解析には応答の速いモデルを推奨します．TLS証明書は検証します．ローカルHTTPは許可し，遠隔HTTPは明示的な許可が必要です．Questでは到達可能なHTTPSが必要です．`MOTIONAI_LLM_API_KEY`，`MOTIONAI_LLM_BASE_URL`，`MOTIONAI_LLM_MODEL`で値を上書きできます．APIキーをGit，Unityアセット，APKに含めないでください．

UnityではWindow > MotionAI > Settings > Avatar Performanceを開き，必要に応じて演技設定を追加を押して編集・保存します．接続設定は再接続時に読み込みます．StereoKitは同じJSONを読み込みます．Realtimeの会話モデルやTTS・STTの設定は変更不要です．

Frequency: off（無効），low（必要時），normal（通常），high（積極的）．旧settings.jsonではLLMが無効となり，従来どおり動きます．

## 実装と制御 / Lifecycle

- uChatEngineは応答ID，発話テキスト，ターン境界，ツール名を読み取り専用スナップショットとして公開します．Avatar層のフレーム処理が参照し，通信スレッドではモーションを実行しません．
- 原則1ユーザターンにつき1回，最初の文または応答完了時に解析します．明示的な動作ツールを受信したターンでは身振りを抑制します．
- モーション生成と再生の占有を別に管理します．生成終了は再生終了ではありません．キャンセル後はクライアントの生成Taskが終わるまで新規ローカル生成を開始しません．
- Engineの自律動作が既に再生中なら終了を待ちます．会話に関連する動作が古くなった場合は破棄します．解析開始から10秒以内に再生開始できない場合も破棄します．一時的な身振りはEngineの自律設定を解除しません．明示的な停止や動作は既存の自律解除方針を維持します．
- 会話連動モーションをキャンセルしてもT-poseに強制リセットしません．ただしUnityでholdLastPoseを無効にしている場合は通常のフェード処理が適用されます．
- 解析失敗は安全な分類とHTTPステータスをMotionStatusに表示し，会話は継続します．

## 検証 / Verification

`make test`にSpeechMotionSmokeが追加されます．`make unity`で最新CoreをUPMに取り込み，`make llmchat-stereokit`と`make llmchat-unity`を確認してください．明示的な動作，途中停止，発話中断，Engine自律動作との共存，Off，解析先の停止を実機で確認してください．Android版は`make llmchat-apk`でビルドし，既存の安全な設定転送を利用します．

表情と感情テキストはv0.9.7で追加しました．視線制御，長い発話への複数の身振り，ライブ設定再読込は対象外です．
