# Avatar Performance v0.9.7

[English](AVATAR-PERFORMANCE.md)

LLMChatの発話を1回解析し，身体動作・表情・感情テキストを独立して実行します．uChatEngineは汎用会話エンジンのままです．音声応答を解析やモーション生成で待たせません．

## 設定

既存の非公開 `settings.json` の `llm`（接続先・APIキー・モデル）を再利用します．`llm.enabled` を有効にし，次の項目を追加してください．

```json
"performance": {
  "motion": { "frequency": "normal" },
  "expression": { "frequency": "normal" },
  "emotionText": { "frequency": "low" }
}
```

`off` / `low` / `normal` / `high`．旧設定では `speechMotion.frequency` が有効で，表情・文字はoffです．Unity SettingsのAvatar Performanceタブから変更できます．再接続して反映します．APIキーはGitやAPKに含めないでください．

## 動作

- 明示動作を優先し，踊りや生成の最中も表情・文字は独立して実行できます．自律動作の再生を会話連動の身振りで中断しません．
- 解析結果はepoch・応答ID・取消・有効期限で検証します．表情は補間して通常状態に戻り，文字は頭上に追従しフェードします．
- UnityはUniVRMの表情APIを利用し，対応しないモデルは安全に縮退します．StereoKitはVRM 0.x/1.0の対応Morph Targetを利用します．対応表情が存在しない場合は無理に変形しません．
- StereoKitでは表情設定が有効なら通常起動でMorph Targetを利用します．問題時は `MOTIONAI_DISABLE_MORPHS=1 make llmchat-stereokit` で無効にできます．旧 `MOTIONAI_EXPERIMENTAL_MORPHS=0` も無効化として扱います．
- StereoKitは0.3.11のCPUスキニング用メッシュの元頂点を更新します．対応が一意なスキニング済みプリミティブのみ対象です．マテリアル表情・タンジェント・複雑なマッピングは非対応です．
- 文字には日本語対応フォントが必要です．LinuxではNoto Sans CJK JP等を導入し，StereoKitでは `MOTIONAI_FONT` も指定できます．Questにフォントがない場合は文字を表示できないことがあります．フォントは同梱していません．
- 解析エラーは認証・HTTPステータス・TLS・タイムアウトなどを分類し，秘密情報を表示しません．

## 検証

初回v0.9.7開発版では開発者がUnityとStereoKitの表情・文字の表示を確認済みです．本仕上げ版の回帰確認，踊り中の会話，リップシンク，キャンセル，頻度，Android・Questの実機動作は未確認です．UnityのIL2CPP/AOTも未確認です．

`make test`，`make audit`，`make unity`，`make llmchat-stereokit`，`make llmchat-unity` を確認してください．既存サンプルは `make simple-motion`，`make continuous-motion`，`make voice-motion`，`make motion-tester`，Androidは `make apk`，`make llmchat-apk` です．

旧公開APIのSpeechMotionAnalyzerとCoordinatorコンストラクターは互換性のため残しています．LLMChat本体はPerformanceAnalyzerを利用します．

## 感情テキストの診断

Highでは通常の会話でも原則として文字を生成するようLLMに指示します．不適切な場面ではnullを許容します．固定文言や追加LLM呼び出しは使用しません．`MOTIONAI_PERFORMANCE_DEBUG=1` で解析・検証・破棄・表示予約の段階をログに出力します．発話や生成文字列，秘密情報は出力しません．

## Unityの文字描画

感情テキストはTextMeshPro（Unity 6のuGUI）と通常の深度テスト付きSDFシェーダーを使用します．身体動作反映後に頭の位置へ追従します．Noto Sans CJK JPなどの日本語OSフォントを導入するか，`MOTIONAI_FONT`でローカルフォントを指定してください．旧uGUIでは必要に応じてTMP Essential ResourcesをImportします．独自のPlayerビルドでは通常のTMP SDFシェーダーをビルドに含めてください（生成専用LLMChatでは自動処理）．Overlayと旧TextMeshは使いません．
