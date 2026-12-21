# VoiceAvatar is optional. It does not change the existing SDK build targets.
AVATAR_CONFIG ?= $(if $(and $(filter settings.json,$(SETTINGS_CONFIG)),$(wildcard avatar.json),$(if $(wildcard settings.json),,yes)),avatar.json,$(SETTINGS_CONFIG))
UNITY_EDITOR ?= $(wildcard $(HOME)/Unity/Hub/Editor/6000.7.1f1/Editor/Unity)
UNIVRM_VERSION ?= v0.131.4
VOICEAVATAR_SAMPLE := samples/StereoKit/LLMChat/LLMChat.csproj
export AVATAR_CONFIG UNITY_EDITOR UNIVRM_VERSION
.PHONY: llmchat-stereokit llmchat-xr llmchat-unity-prepare llmchat-unity-build llmchat-unity
llmchat-stereokit llmchat-xr: sdk-check
	"$(DOTNET)" run -c "$(CONFIGURATION)" --project "$(VOICEAVATAR_SAMPLE)" -- "$$VRM" "$$AVATAR_CONFIG" "$$MIC" --$(if $(filter llmchat-xr,$@),xr,simulator)
llmchat-unity-prepare: unity
	python3 tools/Unity/LLMChatStudio/cli/llmchat.py prepare --vrm "$$VRM"
llmchat-unity-build: unity
	python3 tools/Unity/LLMChatStudio/cli/llmchat.py build --vrm "$$VRM"
llmchat-unity: unity
	python3 tools/Unity/LLMChatStudio/cli/llmchat.py run --vrm "$$VRM"

# Android VoiceAvatar is separate from the existing MotionAI StereoKit Demo APK.
VOICEAVATAR_ANDROID := samples/StereoKit/LLMChat.Android/LLMChat.Android.csproj
VOICEAVATAR_APK := samples/StereoKit/LLMChat.Android/bin/Release/net10.0-android/android-arm64/publish/jp.takagolab.voiceavatar-Signed.apk
ADB ?= $(ANDROID_HOME)/platform-tools/adb
.PHONY: llmchat-apk llmchat-android-deps llmchat-install llmchat-config llmchat-quest
llmchat-android-deps: android-check
	@test "$(ACCEPT_ANDROID_LICENSES)" = yes || { echo 'Review Android SDK licenses, then make llmchat-android-deps ACCEPT_ANDROID_LICENSES=yes' >&2; exit 1; }
	"$(DOTNET)" build "$(VOICEAVATAR_ANDROID)" -t:InstallAndroidDependencies -f net10.0-android -p:AndroidSdkDirectory="$$ANDROID_HOME" -p:JavaSdkDirectory="$$JAVA_HOME" -p:AcceptAndroidSDKLicenses=True
llmchat-apk: android-check
	@test -f "$$VRM" || { echo 'VRM file missing; set VRM=/path/to/avatar.vrm' >&2; exit 1; }
	"$(DOTNET)" publish "$(VOICEAVATAR_ANDROID)" -c Release -p:AndroidSdkDirectory="$$ANDROID_HOME" -p:JavaSdkDirectory="$$JAVA_HOME" -p:VoiceAvatarVrm="$(abspath $(VRM))"
	python3 tools/check-llmchat-apk.py "$(VOICEAVATAR_APK)"
llmchat-install:
	"$(ADB)" install -r "$(VOICEAVATAR_APK)"
llmchat-config:
	python3 tools/quest-llmchat-config.py --adb "$(ADB)" --config "$$AVATAR_CONFIG"
llmchat-quest: llmchat-apk
	$(MAKE) llmchat-install
	$(MAKE) llmchat-config

# Compatibility targets (v0.9.3 and earlier).
.PHONY: voiceavatar-stereokit voiceavatar-xr voiceavatar-unity-prepare voiceavatar-unity-build voiceavatar-unity voiceavatar-android-deps voiceavatar-apk voiceavatar-install voiceavatar-config voiceavatar-quest
voiceavatar-stereokit: llmchat-stereokit
voiceavatar-xr: llmchat-xr
voiceavatar-unity-prepare: llmchat-unity-prepare
voiceavatar-unity-build: llmchat-unity-build
voiceavatar-unity: llmchat-unity
voiceavatar-android-deps: llmchat-android-deps
voiceavatar-apk: llmchat-apk
voiceavatar-install: llmchat-install
voiceavatar-config: llmchat-config
voiceavatar-quest: llmchat-quest
