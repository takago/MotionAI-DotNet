# SimpleMotion / StereoKit

Configure `settings.json` (motion.baseUrl, motion.apiKey); use `settings.example.json` as a template if needed. `SETTINGS_CONFIG=/path/to/settings.json` selects another file. `MOTION_API_BASE_URL` and `MOTION_API_KEY` override its values. From the repository root run `make simple-motion` or `make continuous-motion` (add `XR=1` for OpenXR). Each request is five seconds. Continuous mode prefetches one clip using the predecessor endpoint; it holds the pose when the Engine is slower than playback. Close the application to stop. Never commit a real key. Offline playback remains in Motion Tester.

日本語：settings.jsonのmotion.baseUrlとmotion.apiKeyを設定し，上記のmakeコマンドで実行します．単発は「両腕を真上に上げて，体をひねる」，連続は「恐る恐る歩く」です．
