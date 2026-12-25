# LLMChat is optional. It does not change the existing SDK build targets.
UNITY_EDITOR ?= $(wildcard $(HOME)/Unity/Hub/Editor/6000.7.1f1/Editor/Unity)
UNIVRM_VERSION ?= v0.131.4
LLMCHAT_SAMPLE := samples/LLMChat.StereoKit/LLMChat.StereoKit.csproj
export UNITY_EDITOR UNIVRM_VERSION
.PHONY: llmchat-stereokit llmchat-xr llmchat-unity-prepare llmchat-unity-build llmchat-unity
llmchat-stereokit llmchat-xr: sdk-check
	"$(DOTNET)" run -c "$(CONFIGURATION)" --project "$(LLMCHAT_SAMPLE)" -- "$$VRM" "$$SETTINGS_CONFIG" "$$MIC" --$(if $(filter llmchat-xr,$@),xr,simulator)
llmchat-unity-prepare: unity
	python3 tools/Unity/LLMChatEditor/cli/llmchat.py prepare --vrm "$$VRM"
llmchat-unity-build: unity
	python3 tools/Unity/LLMChatEditor/cli/llmchat.py build --vrm "$$VRM"
llmchat-unity: unity
	python3 tools/Unity/LLMChatEditor/cli/llmchat.py run --vrm "$$VRM"

# Android LLMChat is separate from the existing MotionTester APK.
LLMCHAT_ANDROID := samples/LLMChat.Android/LLMChat.Android.csproj
LLMCHAT_APK := samples/LLMChat.Android/bin/Release/net10.0-android/android-arm64/publish/jp.takago.motionai.llmchat-Signed.apk
ADB ?= $(ANDROID_HOME)/platform-tools/adb
.PHONY: llmchat-apk llmchat-android-deps llmchat-install llmchat-config llmchat-android llmchat-quest
llmchat-android-deps: android-check
	@test "$(ACCEPT_ANDROID_LICENSES)" = yes || { echo 'Review Android SDK licenses, then make llmchat-android-deps ACCEPT_ANDROID_LICENSES=yes' >&2; exit 1; }
	"$(DOTNET)" build "$(LLMCHAT_ANDROID)" -t:InstallAndroidDependencies -f net10.0-android -p:AndroidSdkDirectory="$$ANDROID_HOME" -p:JavaSdkDirectory="$$JAVA_HOME" -p:AcceptAndroidSDKLicenses=True
llmchat-apk: android-check
	@test -f "$$VRM" || { echo 'VRM file missing; set VRM=/path/to/avatar.vrm' >&2; exit 1; }
	"$(DOTNET)" publish "$(LLMCHAT_ANDROID)" -c Release -p:AndroidSdkDirectory="$$ANDROID_HOME" -p:JavaSdkDirectory="$$JAVA_HOME" -p:LLMChatVrm="$(abspath $(VRM))"
	python3 tools/check-apk.py "$(LLMCHAT_APK)" --llmchat
llmchat-install:
	"$(ADB)" install -r "$(LLMCHAT_APK)"
llmchat-config:
	python3 tools/android-llmchat-config.py --adb "$(ADB)" --config "$$ANDROID_SETTINGS_CONFIG" --tts-config "$$TTS_CONFIG"
llmchat-android llmchat-quest: llmchat-apk
	$(MAKE) llmchat-install
	$(MAKE) llmchat-config
