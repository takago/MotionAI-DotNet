# Monorepo migration (v0.3.0)

Original source snapshots: see `docs/source-commits.json`. The previously proposed refined patch is included; do not apply it separately. Existing C# assembly names, Unity package ID, original script GUIDs, Android application ID and storage remain. Unity Motion Tester scripts move to an optional sample assembly; existing projects using those scripts must import Motion Tester and must not import duplicate copies. Existing serialized references require testing. No remote repository is renamed or archived by this migration.

Unity source adapter is not directly installable until `make unity` builds Core and stages dependencies. Use the generated `dist/Unity/package.json` locally; `make release` creates a UPM tarball. Published Unity packages use the package-only Git branch `upm` and immutable release tags such as `upm-v0.5.0`.

The original Milo model and animation are retained from the former StereoKit repository; verify original asset redistribution conditions before public release.

Existing HTTP, native device and render-thread boundaries remain. This is a migration of the prior shared implementation, not a claim that all replay/voice orchestration has been unified.

## v0.9.3 → v0.9.4

- Quick Start / BasicMotion offline-only example is retired. Motion Tester still plays offline VRMA.
- SimpleMotion now generates five-second single or continuous motions; VoiceMotion replaces ContinuousVoice.
- LLMChat replaces the VoiceAvatar sample name; LLMChatStudio is a Unity-only tool.
- Motion Tester source directories replace FullDemo and the former StereoKit demo directories.
- Existing Core/runtime public types, Android package IDs and old make aliases remain. Reimport samples only after backing up old copies; deleted offline-only assets are not given new semantics.
