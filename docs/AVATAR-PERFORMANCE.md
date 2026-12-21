# Avatar Performance

[Japanese guide](AVATAR-PERFORMANCE-dev.ja.md)

LLMChat optionally analyzes the avatar's own speech once to choose independent body gestures, facial expressions and floating emotion text. Speech does not wait for analysis. Explicit body motion takes priority without suppressing visual channels.

Reuse the existing private `llm` configuration and enable `llm.enabled`. Add the following top-level section:

```json
"performance": {
  "motion": { "frequency": "normal" },
  "expression": { "frequency": "normal" },
  "emotionText": { "frequency": "low" }
}
```

Frequencies: off, low, normal, high. Configure all three channels in `performance`; defaults are motion normal, expression off, emotion text off. Reconnect after editing. Unity Settings has an Avatar Performance tab. Never commit API keys.

Unity uses optional UniVRM expression integration. StereoKit 0.3.11 uses CPU morph targets for supported skinned primitives only; sparse nonzero vertex indices skip unnecessary delta arithmetic; unsupported expressions are skipped. Set `MOTIONAI_DISABLE_MORPHS=1` if a model has rendering problems. Material and tangent morphs are unsupported. Text uses a local Japanese-capable font; no font is bundled. Quest font availability and runtime performance remain unverified.

The maintainer verified desktop expression and text rendering in v0.9.7. v0.9.8 runtime regression, including dance coexistence, cancellation, lip-sync and Quest/IL2CPP, must be verified separately. Run `make test`, `make audit`, `make unity`, `make llmchat-stereokit` and `make llmchat-unity` before release.

## Emotion text diagnostics

High asks the LLM to generate a short phrase for most suitable conversational turns; it may still choose null. No additional LLM request or fixed phrase fallback is used. `MOTIONAI_PERFORMANCE_DEBUG=1` logs analysis, validation, rejection and scheduling stages without logging text or credentials.

## Unity world-space text

Emotion text uses TextMeshPro (Unity 6 uGUI), a depth-tested SDF shader, and a head anchor updated after body motion. Install a Japanese OS font such as Noto Sans CJK JP, or set `MOTIONAI_FONT` to a local font path. On older uGUI versions import TMP Essential Resources if required. For custom player builds retain the normal TMP SDF shader in the build (the generated LLMChat project does this automatically). No Overlay shader or legacy TextMesh is used.
