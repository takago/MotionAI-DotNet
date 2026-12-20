# Unity Full Demo

[English](README.md) · [外部プロジェクトへの謝辞とライセンス](THIRD-PARTY-NOTICES.md)

Package ManagerのMotionAI SDK for Unityから任意のサンプル **Full Demo** をImportし，**Window > MotionAI > MotionAI Unity Demo** を開きます．SDK本体とQuick Startは，このデモやUniVRMを導入しなくても利用できます．

## Milo：VRM 1.0デモ

1. Unity 6のプロジェクトに[UniVRMのVRM 1.0対応版](https://vrm.dev/univrm1/install/)を導入します．現行版では同じ公式リリースの `com.vrmc.gltf` と `com.vrmc.vrm` を使用します．[公式リリース](https://github.com/vrm-c/UniVRM/releases)を参照してください．glTFastなど，同じ拡張子を扱うインポーターを重複導入しないでください．
2. Full DemoをImportします．UniVRM導入前にImportしていた場合は，Import先の `Models/milo.vrm` を再インポートし，Consoleでエラーがないことを確認します．
3. 通常のシーンをEdit Modeで開き，MotionAI Unity Demoの **Miloを配置（VRM 1.0）** を押します．インポートされたPrefabを配置し，既存のMotionPlayer/HumanoidRigを設定してMiloのTポーズを記録します．シーンを保存してください．
4. Play Modeを開始し，ファイル画面で **サンプル動作を読み込む（オフライン）** と **再生** を押します．この確認にはEngineとの接続は不要です．生成・自律行動には従来どおりEngine接続を設定します．
5. モデルが見えない場合はHierarchyでMiloを選択し，SceneビューでFキーを押して表示範囲を合わせます．Gameビュー用カメラと照明は必要に応じて配置してください．既存シーンのカメラ・照明は自動変更しません．

UPM生成時にはStereoKitで使用するMiloの原本を再利用し，VRMのメタデータを変更しません．オフライン動作はQuick Startのテスト用素材を利用します．再配布時は生成されたサンプル内の `Models/ASSET-NOTICE.md` を参照してください．

## 任意のVRM・背景・小道具

UniVRM/UniGLTFを使用して，`.vrm`，`.glb`，`.gltf` をUnityプロジェクトのAssetsにインポートしてください．外部の `.bin` やテクスチャを参照するglTFでは相対パスを維持してください．HierarchyではなくProjectでインポート済みの素材を選択します．

- **選択したVRMを配置**：ルートに有効なHumanoid AnimatorがあるVRMを配置し，SDKを設定します．+Z向きのTポーズを確認して記録してください．
- **選択したGLB / glTFを配置（シーン素材）**：背景・小道具として配置し，Unityの操作ツールで移動・回転・拡縮します．MotionPlayerは追加せず，再生対象も変更しません．一般的なglTFは自動的にHumanoidになるわけではありません．

Unity-chanなどの既存Humanoidやテスト用人型も引き続き利用できます．今回の配置機能はEdit Mode専用で，スタンドアロンアプリで実行中に外部ファイルを読み込む機能はまだ実装していません．Unity上でのインポート・描画・再生の確認が必要です．UniVRMのコードは同梱・改変していません．

## 謝辞

VRMとglTFをUnityで扱うための優れたオープンソース実装を公開・維持されている [UniVRM](https://github.com/vrm-c/UniVRM) プロジェクト，VRMコンソーシアムならびに開発者・コントリビューターの皆様に深く感謝します．本デモのモデル読み込みはUniVRM/UniGLTFによるものであり，MotionAIはモーション生成・認識・制御を担当します．UniVRM/UniGLTFのMITライセンスについては[謝辞とライセンス](THIRD-PARTY-NOTICES.md)をご覧ください．
