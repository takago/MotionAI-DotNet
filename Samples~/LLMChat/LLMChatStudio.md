# LLMChatStudio (Unity only)

Optional scene authoring and integration support for LLMChat. The source is separated from `samples/Unity/LLMChat`. UPM stages the Editor tool into the LLMChat sample so the tool and its component compile together. Open Window > MotionAI > LLMChatStudio after importing LLMChat. Configure private avatar.json, use Milo or an existing calibrated Humanoid, and explicitly choose whether to manage an existing scene camera/light. Existing scene assets are not overwritten.

The CLI is under `cli/llmchat.py`. From the repository root use `make llmchat-unity-prepare`, `make llmchat-unity-build` or `make llmchat-unity`. It creates a generator-owned project under dist, not your existing Unity project. Existing voiceavatar-* make targets remain compatibility aliases.
