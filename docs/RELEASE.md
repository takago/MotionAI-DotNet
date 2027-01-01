# Release checklist

The source repository (`main`) and generated Unity package (`upm`) are distinct. A source tag `vX.Y.Z` and the corresponding package-only tag `upm-vX.Y.Z` must identify the same release. Do not force-push either branch or move existing tags.

## 1. Prepare the source release

Start with an up-to-date clean clone. Update the Core and StereoKit `.csproj` Version, `adapters/MotionAI.Unity/package.json` version, Android ApplicationDisplayVersion, and increment Android ApplicationVersion. Update the installation examples in both root and Unity READMEs, and both changelogs. The Android application ID and existing Unity GUIDs must remain unchanged. `make audit` checks version consistency across package metadata; the Android versionCode increment must be checked against the prior release.

```sh
make setup
make audit
make test
make unity
```

Check Unity Editor compilation and tests with the generated `dist/Unity/package.json` and inspect duplicate assemblies with `make unity-audit UNITY_PROJECT=/path/to/project`. Run SimpleMotion (both modes), VoiceMotion, LLMChat, LLMChatEditor, Motion Tester including offline playback, and `make run` with a configured Engine. Check playback, manual interruption, reconnection and natural completion. See [behavior-v2](BEHAVIOR-V2.md) and [StereoKit testing](StereoKit/TESTING.md). Review changes and commit before the final package build, so the package manifest records the actual release commit.

## 2. Build distribution files

For v0.9.20 and later, `bash publish.sh prepare` runs the audit, smoke tests, local NuGet/UPM builds and both Android builds and stages the five assets in `dist/release-vX.Y.Z/`. It does not push or create a release. Run this from a clean committed source tree, with the Android SDK configured and the VoiceEngine submodule initialized. Review the asset authorization and run device tests before publication. `bash publish.sh publish --verified` then publishes the prepared commit, generated UPM and assets; the flag records the maintainer's review, not an automated device test. If an immutable tag already exists, the script stops rather than rewriting it.


```sh
make release
# If Android environment is already configured:
make apk
```

Outputs:

- `dist/nuget/MotionAI.Core.X.Y.Z.nupkg`
- `dist/nuget/MotionAI.StereoKit.X.Y.Z.nupkg`
- `dist/jp.takago.motionai.unity-X.Y.Z.tgz` (contains `package/`)
- `dist/Unity/` (the generated UPM tree)
- `samples/MotionTester.Android/bin/Release/net10.0-android/android-arm64/publish/jp.takago.motionai.motiontester-Signed.apk` (development signing, if built)

`make release` only builds local packages. It does not run tests, create tags, upload assets, or publish to nuget.org. `make unity` and `make release` may download pinned third-party license notices; do not skip a failed notice check. Verify generated DLL hashes in `Runtime/Plugins/MotionAI-DotNet/manifest.json`, source commit, package versions, samples, license notices, and absence of credentials. Review the bundled [asset authorization](../samples/Shared/assets/README.md). The APK filename check alone does not prove the absence of secrets.

## 3. Publish

Confirm GitHub authentication and current remote branch tips. Stage only the generated `dist/Unity` contents at the root of the existing package-only `upm` branch (prefer a separate worktree/clone). Preserve its history and review the diff; never add `dist`, private settings, or build caches to `main`. Commit the generated package and create the two immutable tags on their respective commits. Push both branches and tags without force, then create the GitHub Release for `vX.Y.Z` with the matching NuGet archives, UPM tarball and APK if built and approved for distribution. Use GitHub CLI `gh release create` or the web interface. Confirm the tag, assets and UPM installation URL after publication.

Document the actual results of smoke tests, Unity Editor/IL2CPP, StereoKit desktop and Android device checks separately. A successful APK build does not establish headset compatibility. Do not claim hardware verification that was not performed.
