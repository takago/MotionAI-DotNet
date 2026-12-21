# SimpleMotion / Unity

Install UniVRM 1.0 / UniGLTF, import SimpleMotion, then use Window > MotionAI > SimpleMotion > Single or Continuous. The menu creates a new Milo scene with the correct component. Select Milo, set the URL and masked session API key in MotionPlayer Inspector, then enter Play Mode. Each generation requests five seconds; continuous mode generates new pose-conditioned clips rather than looping a VRMA file. Exit Play Mode to stop.

日本語：メニューでシーンを作成し，MiloのMotionPlayerのInspectorでURLとAPIキーを設定してPlayします．キーはEditorプロセス内だけに保持します．連続生成は前のクリップの終了姿勢を利用します．本物のキーをコミットしないでください．オフライン再生はMotion Testerで利用できます．
