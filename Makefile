include mk/dotnet.mk
CORE := src/MotionAI.Core/MotionAI.Core.csproj
STEREO := adapters/MotionAI.StereoKit/MotionAI.StereoKit.csproj
DEMO := samples/MotionTester.StereoKit/MotionTester.StereoKit.csproj
SAMPLE := samples/SimpleMotion.StereoKit/SimpleMotion.StereoKit.csproj
VOICE_SAMPLE := samples/VoiceMotion.StereoKit/VoiceMotion.StereoKit.csproj
# Android default: respect explicit settings, then prefer the Downloads file.
ifndef ANDROID_SETTINGS_CONFIG
ANDROID_SETTINGS_CONFIG := $(or $(QUEST_SETTINGS_CONFIG),$(SETTINGS_CONFIG),$(MOTIONAI_SETTINGS),$(if $(wildcard $(HOME)/Downloads/MotionAI-settings.json),$(HOME)/Downloads/MotionAI-settings.json,settings.json))
endif
TTS_CONFIG ?=
export ANDROID_SETTINGS_CONFIG TTS_CONFIG
SETTINGS_CONFIG ?= $(if $(MOTIONAI_SETTINGS),$(MOTIONAI_SETTINGS),settings.json)
MIC ?= default
export SETTINGS_CONFIG MIC
export MOTIONAI_SETTINGS := $(abspath $(SETTINGS_CONFIG))
ASSETS := samples/Shared/assets
VRM ?= $(ASSETS)/milo.vrm
VRMA ?= $(ASSETS)/wave.vrma
ANDROID_HOME ?= $(HOME)/Android/Sdk
JAVA_HOME ?= $(HOME)/Android/jdk
APK_PROJECT := samples/MotionTester.Android/MotionTester.Android.csproj
APK := samples/MotionTester.Android/bin/Release/net10.0-android/android-arm64/publish/jp.takago.motionai.motiontester-Signed.apk
export VRM VRMA ANDROID_HOME JAVA_HOME
.PHONY: audit build test unity unity-audit stereokit demo run xr sample pack release clean help setup-android android-check android-deps apk doctor-android
.PHONY: voiceengine-check
voiceengine-check:
	@test -f "external/VoiceEngine-DotNet/src/VoiceEngine.Core/VoiceEngine.Core.csproj" || { echo "Initialize VoiceEngine: git submodule update --init --recursive" >&2; exit 1; }

build: sdk-check voiceengine-check
	"$(DOTNET)" build "$(CORE)" -c "$(CONFIGURATION)"
stereokit: sdk-check voiceengine-check
	"$(DOTNET)" build "$(STEREO)" -c "$(CONFIGURATION)"
demo: sdk-check
	"$(DOTNET)" build "$(DEMO)" -c "$(CONFIGURATION)"
sample: sdk-check
	"$(DOTNET)" build "$(SAMPLE)" -c "$(CONFIGURATION)"
run xr: sdk-check
	"$(DOTNET)" run -c "$(CONFIGURATION)" --project "$(DEMO)" -- "$$VRM" "$$VRMA" --$(if $(filter xr,$@),xr,simulator) --config "$$SETTINGS_CONFIG"

.PHONY: simple-motion continuous-motion voice-motion motion-tester
motion-tester: run
simple-motion continuous-motion: sdk-check
	"$(DOTNET)" run -c "$(CONFIGURATION)" --project "$(SAMPLE)" -- "$$VRM" "$$SETTINGS_CONFIG" --$(if $(filter continuous-motion,$@),continuous,single) --$(if $(filter 1,$(XR)),xr,simulator)
voice-motion: sdk-check
	"$(DOTNET)" run -c "$(CONFIGURATION)" --project "$(VOICE_SAMPLE)" -- "$$VRM" "$$SETTINGS_CONFIG" "$$MIC" --$(if $(filter 1,$(XR)),xr,simulator)
# Standalone AEC test before loading any audio device or renderer.
.PHONY: test-aec test-audio-parity
test-aec: sdk-check voiceengine-check
	"$(DOTNET)" run -c "$(CONFIGURATION)" --project external/VoiceEngine-DotNet/tests/AecSmoke
test-audio-parity: sdk-check voiceengine-check
	"$(DOTNET)" run -c "$(CONFIGURATION)" --project external/VoiceEngine-DotNet/tests/AudioParity
.PHONY: test-interaction
test-interaction: sdk-check
	"$(DOTNET)" run -c "$(CONFIGURATION)" --project tests/InteractionSmoke
test: sdk-check voiceengine-check
	python3 tools/test-chat-settings.py
	python3 tools/test-android-tts-config.py
	"$(DOTNET)" build MotionAI-DotNet.slnx -c "$(CONFIGURATION)"
	"$(DOTNET)" run --no-build -c "$(CONFIGURATION)" --project external/VoiceEngine-DotNet/tests/AecSmoke
	"$(DOTNET)" run --no-build -c "$(CONFIGURATION)" --project external/VoiceEngine-DotNet/tests/AudioParity
	"$(DOTNET)" run --no-build -c "$(CONFIGURATION)" --project tests/InteractionSmoke
	"$(DOTNET)" run --no-build -c "$(CONFIGURATION)" --project external/VoiceEngine-DotNet/tests/VoiceSmoke
	"$(DOTNET)" run --no-build -c "$(CONFIGURATION)" --project external/VoiceEngine-DotNet/tests/RealtimeSmoke
	"$(DOTNET)" run --no-build -c "$(CONFIGURATION)" --project tests/AvatarViewSmoke
	"$(DOTNET)" run --no-build -c "$(CONFIGURATION)" --project tests/PerformanceSmoke
	"$(DOTNET)" run --no-build -c "$(CONFIGURATION)" --project tests/SettingsSmoke
	"$(DOTNET)" run --no-build -c "$(CONFIGURATION)" --project tests/RecoverySmoke -- "$$VRMA"
	"$(DOTNET)" run --no-build -c "$(CONFIGURATION)" --project tests/BehaviorV2Smoke -- "$$VRMA"
	"$(DOTNET)" run --no-build -c "$(CONFIGURATION)" --project tests/UnityBridgeSmoke -- "$$VRMA"
	"$(DOTNET)" run --no-build -c "$(CONFIGURATION)" --project tests/MotionAI.Core.Smoke -- "$$VRM" "$$VRMA"
	"$(DOTNET)" run --no-build -c "$(CONFIGURATION)" --project tests/MotionAI.Core.ApiSmoke -- "$$VRMA"
	"$(DOTNET)" run --no-build -c "$(CONFIGURATION)" --project tests/MotionAI.Core.PoseSmoke -- "$$VRMA"
.PHONY: voiceengine-unity
voiceengine-unity: sdk-check voiceengine-check
	$(MAKE) -C external/VoiceEngine-DotNet unity
unity: sdk-check voiceengine-check voiceengine-unity
	python3 tools/unity_package.py build
unity-audit:
	UNITY_PROJECT="$(UNITY_PROJECT)" python3 tools/unity_package.py audit
.PHONY: voiceengine-pack
voiceengine-pack: sdk-check voiceengine-check
	"$(DOTNET)" pack "external/VoiceEngine-DotNet/src/VoiceEngine.Core/VoiceEngine.Core.csproj" -c Release -o dist/nuget
	"$(DOTNET)" pack "external/VoiceEngine-DotNet/adapters/StereoKit/VoiceEngine.StereoKit.csproj" -c Release -o dist/nuget
pack: sdk-check voiceengine-check
	"$(DOTNET)" pack "$(CORE)" -c Release -o dist/nuget
	"$(DOTNET)" pack "$(STEREO)" -c Release -o dist/nuget
audit:
	python3 tools/release_audit.py
release: audit pack voiceengine-unity
	python3 tools/unity_package.py pack
clean: sdk-check
	"$(DOTNET)" clean MotionAI-DotNet.slnx -c "$(CONFIGURATION)"
setup-android: setup
	"$(DOTNET)" workload install android
	@echo 'Set up JDK and Android SDK (see docs/StereoKit/ANDROID.md), then run make doctor-android.'
android-check: sdk-check
	@test -d "$$ANDROID_HOME" && test -x "$$JAVA_HOME/bin/java" || { echo 'Set ANDROID_HOME and JAVA_HOME (see docs/StereoKit/ANDROID.md).' >&2; exit 1; }
android-deps: android-check
	@test "$(ACCEPT_ANDROID_LICENSES)" = yes || { echo 'Review Android SDK licenses, then make android-deps ACCEPT_ANDROID_LICENSES=yes' >&2; exit 1; }
	"$(DOTNET)" build "$(APK_PROJECT)" -t:InstallAndroidDependencies -f net10.0-android -p:AndroidSdkDirectory="$$ANDROID_HOME" -p:JavaSdkDirectory="$$JAVA_HOME" -p:AcceptAndroidSDKLicenses=True
apk: android-check
	"$(DOTNET)" publish "$(APK_PROJECT)" -c Release -p:AndroidSdkDirectory="$$ANDROID_HOME" -p:JavaSdkDirectory="$$JAVA_HOME"
	python3 tools/check-apk.py "$(APK)"
doctor-android: doctor
	@printf 'ANDROID_HOME=%s\nJAVA_HOME=%s\n' "$$ANDROID_HOME" "$$JAVA_HOME"
	"$(DOTNET)" workload list
	"$$JAVA_HOME/bin/java" -version
	@test -d "$$ANDROID_HOME"
help:
	@printf '%s\n' 'make setup | build | test | test-aec | test-interaction | unity | stereokit | sample | demo | run | xr | simple-motion | continuous-motion | voice-motion' 'make audit | pack | release (local packages only) | apk | llmchat-apk' 'make unity-audit UNITY_PROJECT=/path/to/project' 'make setup-android; make android-deps ACCEPT_ANDROID_LICENSES=yes (after license review)' 'make llmchat-stereokit | llmchat-xr | llmchat-unity | llmchat-install | llmchat-config | doctor | doctor-android | clean'

include mk/llmchat.mk

.PHONY: motiontester-apk motiontester-install
motiontester-apk: apk
motiontester-install:
	"$(ADB)" install -r "$(APK)"
