# 自然なインタラクション — v0.9.10 開発版

基準は添付ソースの b064876efeee947b7874dd02e02467dda633277f（v0.9.9）．AEC・VAD・キャリブレーション・設定のスキーマには変更を加えない．dev2では接触発声専用のRealtime要求と応答識別のみ追加．本機能は LLMChat / LLMChat で既定有効．既存の単純モーションサンプルや Motion Tester の動作を変更しない．

## レイヤー構造

1. Animator / VRMA / Engine / ストリーミング再生から既存の基準姿勢を決定．既存のルート移動・排他制御を維持．
2. 基準姿勢を認識・次の生成へ使用．Unity は MotionPlayer (10000) → SharedPoseSession (11000)，StereoKit は VrmAvatar.Apply → pose.Publish．
3. 基準姿勢の Humanoid ボーンからメートル単位の球・カプセルを構成し，マウスのレイまたは人差し指先を判定．
4. `AvatarInteraction` が世界座標軸の加算回転を生成．上半身・頭部・眼球（存在する場合）に適用し，hips・足・ルート移動は変更しない．Unity は UnityAvatarInteraction (12000)，StereoKit は描画直前．Unity は次フレームの既存基準復元前に表示専用回転を復元し，StereoKit は毎フレーム基準姿勢を再適用する．基準ローカル回転を別途保存するため，次の生成初期姿勢に表示用回転を含めない．
5. 既存の表情にローカル反応を合成する．既存表情の重みを優先し，残りの重みを使う．音声リップシンクの算出方法は変更なし．対応するVRM表情がない場合は身体反応のみ．Unity は既存の表情更新順序を維持するため，反応表情が最大1フレーム遅れる．頭上テキストは既存の表示機構を利用し，通常の会話由来テキストを優先する．

## 共通コア

`src/MotionAI.Core/Avatar/AvatarInteraction.cs`．外部物理エンジン・通信・LLMに依存しない．形状は実際の関節位置に追従し，rest hip height を基準に半径を調整．頭・首・胴・腰・左右の腕・手・脚・足に対応．未定義ボーンは省略する．精密なメッシュ衝突判定ではない．レイは最前面のヒットを選択．指先は球・カプセルとの重なりの進入時に反応し，保持では再反応しない．共通クールダウンは0.35秒．

- タッチ方向は腰の水平前方を基準として前方・側面・背後を分類する．頭の前方は happy，それ以外は surprised を基本に，部位と方向で反応を変える．背後への振り返りは上半身・首・頭に分散する．
- 視野は基準頭部方向を中心とした半角65度・最大6mの円錐．遮蔽判定は未実装．頭部が腰より十分高い姿勢でのみ追従し，歩行・ダンス等の再生中は追従を約25%に抑え，待機揺れ・呼吸を減衰させる．反応は視覚専用で，生成モーションを中断しない．
- 待機時は時間変化するヨー軸揺れと胸部の微小なピッチ回転を合成．周期・振幅は低周波の変調を加える．呼吸は胸郭の実際の膨張を模倣するものではなく，微小な骨回転で表す．
- `Natural interaction` をオフにすると反応を停止．`Interaction debug` は形状と視野のワイヤー表示（視野円錐は表示用に短縮）・直近接触部位・方向・視野判定を表示する．

## レンダラー別

StereoKit：`StereoKitAvatarMotion.NaturalInteraction` を有効にする．LLMChatの simulator ではマウス左クリックまたは約0.8秒のホバー，XRでは `Input.Hand` の人差し指先を使用する．Questの既存Androidサンプルにも同じLLMChatAppを使用．UI操作中は可能な限り抑制する．VRM0/1の描画変換・移動を共通形状へ適用する．

Unity：LLMChatの `AvatarSessionBehaviour` が `UnityAvatarInteraction` を自動追加する．一般のシーンでは明示的にコンポーネントを追加可能．`userCamera`，必要に応じて `reverseForward`，`trackingOrigin` を設定する．legacy mouse と Input System の反射による取得に対応するコードを用意．`CommonUsages.handData` を供給するXRプロバイダでは人差し指先を利用する．XR Hands等のプロバイダで handData がない場合，追跡状態に応じて `leftIndexTip` / `rightIndexTip` の Transform を有効化するか，`SubmitTouchPoint` で世界座標（喪失時 null）を渡す．`SubmitTouchRay` で独自ポインタを接続できる．`BlockMouse` でシーン固有UIを除外する．Unityのデバッグ線は Hidden/Internal-Colored を利用するため，レンダーパイプラインによっては表示されない場合がある．

## 動作確認（開発候補）

```sh
make audit
make test-interaction
make test
make llmchat-stereokit
make llmchat-unity
```

サーバ未接続でも揺れ，視線，タッチを確認する．両アプリで Natural interaction / Interaction debug を切り替える．

| 操作 | 期待結果 |
|---|---|
| 正面・斜めから観察 | 視野内なら穏やかに追従．視野外で戻る |
| 頭や腕を左クリック | 部位・方向の表示，軽い揺れと表情 |
| View yaw を180度変えて背面をクリック | back と判定し，上半身と頭が振り返る |
| 接触を保持・離して再接触 | 保持で反復せず，再接触で反応 |
| 10秒以上待機 | 微小な変調された揺れと呼吸．回転のドリフトなし |
| ダンス・連続生成中に接触 | 既存モーションを中断せず控えめに反応 |
| 移動後・アバター表示距離変更 | ボリュームが実際の身体位置に追従 |
| 音声会話・リップシンク・頭上テキスト | v0.9.9から動作を維持 |
| Natural interaction OFF | 基準姿勢に戻り，累積なし |

Questでの追加試験：`make llmchat-apk` を用いて，ハンドトラッキング有効時の指先タッチ・喪失復帰・両手・UIの誤反応・フレームレートを確認．UnityのXR Hands接続とIL2CPP，Input System反射のストリッピング対策は実機検証が必要．

この開発候補を作成した環境には.NET SDK，Unity，Questがないため，C#のビルド・テスト実行と描画の動作は未検証．まずLinuxのDesktop 2種類で確認し，その後XRを試験する．


## 部位別の接触発声

FusionVRMの[現行利用ガイド](https://github.com/takago/FusionVRM/blob/main/docs/user/guide.md)にある約0.8秒の接触反応を参考に実装．過去の接触反応設計（最小発話間隔3秒，同一部位のラッチ）も踏襲する．FusionVRMの現行 touch_reactions.py も確認済みで，conversation: none を用いる方式は共通．本版は固定文の反応のみで，FusionVRMのAI/mixedモードの完全な移植ではない．

- 頭・首・胴・腰・左右の腕・手・脚の10部位に発話候補を用意．背後と短時間の同一部位再接触には別の候補を用いる．`TouchSpeech.cs` はPure C#で，選択にLLMを使用しない．左右の部位は別にラッチする．
- マウス左クリックは即時に揺れ・発声を要求，ホバーとVR指先は0.8秒で発声を要求する．指先は入った瞬間にも揺れる．同一部位を保持した場合は再発声しない．別部位でも3秒間隔を守り，抑制された発話を後で再生しない．
- 接続済みで会話・再生・ツール・音声キャリブレーション・モーションが待機している場合のみ発声する．未接続時は身体と表情の反応のみ．`Touch speech` をOFFにすると声と専用頭上テキストを無効化する．
- 既存のRealtime接続に `conversation: none`，空入力・ツールなしの `response.create` を送信する．クライアントでは音声を事前生成・キャッシュせず，返ってきたPCMを従来のAudioBufferへ流す．既存リップシンク/AEC参照経路をそのまま使用する．Realtime側で内部的にLLMを経由するか，固定文を正確に読むかはサーバ実装に依存する．独立TTS APIは新設しない．
- `RealtimeEngine.TrySpeakTouch` と反応用の応答識別を追加．通常のユーザ発話・アシスタント文・Performance解析に混入させない．metadataを返さないサーバでは既存の単一応答順序を前提とする．Gateway実機で同時VAD応答・割り込み・`conversation:none` 対応を確認すること．
- 現在の音声キャリブレーションの失敗は未調査・未修正．AEC/VAD本体や既存の音声パラメータ・サンプルレートは変更していない．

追加試験：`make test-interaction` で接触時間，ラッチ，10部位，3秒制限，抑制，テキストを確認し，`make test` に含まれる RealtimeSmoke で送信イベント・音声FIFO・会話分離・拒否時の復帰を確認する．実機では接続後に頭部・腕・脚をクリックまたは0.8秒ホバーし，背面から触れる．3秒以内の連打，長時間ホバー，通常会話・ダンス・キャリブレーション中，Touch speech OFFの挙動も確認する．

公開前の開発版では，利用者が接触時・待機時の揺れとタッチ発声を確認した．自動音声キャリブレーションの失敗は未解決．Unity／StereoKit双方での全項目，Quest，IL2CPPの検証済みを意味しない．
