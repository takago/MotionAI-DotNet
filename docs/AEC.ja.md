# 音響エコーキャンセル（AEC）

詳細仕様は[VoiceEngine-DotNetのAECガイド](../external/VoiceEngine-DotNet/docs/AEC.ja.md)へ移管した．MotionAIでは `settings.json` の `chat.Client_Internal_Param` で設定し，TTSは同じディレクトリの `audio-setup-tts.json` を使用する．保存済みプロファイルとデバイスキーは従来どおり．

```sh
make test-aec
make test-audio-parity
make llmchat-stereokit
make llmchat-unity
```

全二重・ダブルトークは試験的機能．必要に応じて半二重・ヘッドホンを使用する．[LLMChatの設定](LLMCHAT.ja.md)も参照．
