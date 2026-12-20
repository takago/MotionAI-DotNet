# VoiceAvatar is optional. It does not change the existing SDK build targets.
AVATAR_CONFIG ?= avatar.json
UNITY_EDITOR ?=
UNIVRM_VERSION ?= v0.131.4
VOICEAVATAR_SAMPLE := samples/StereoKit/VoiceAvatar/VoiceAvatar.csproj
export AVATAR_CONFIG UNITY_EDITOR UNIVRM_VERSION
.PHONY: voiceavatar-stereokit voiceavatar-xr voiceavatar-unity-prepare voiceavatar-unity-build voiceavatar-unity
voiceavatar-stereokit voiceavatar-xr: sdk-check
	"$(DOTNET)" run -c "$(CONFIGURATION)" --project "$(VOICEAVATAR_SAMPLE)" -- "$$VRM" "$$AVATAR_CONFIG" "$$MIC" --$(if $(filter voiceavatar-xr,$@),xr,simulator)
voiceavatar-unity-prepare: unity
	python3 tools/unity/voiceavatar.py prepare --vrm "$$VRM"
voiceavatar-unity-build: unity
	python3 tools/unity/voiceavatar.py build --vrm "$$VRM"
voiceavatar-unity: unity
	python3 tools/unity/voiceavatar.py run --vrm "$$VRM"

# Android VoiceAvatar is separate from the existing MotionAI StereoKit Demo APK.
VOICEAVATAR_ANDROID := samples/StereoKit/VoiceAvatar.Android/VoiceAvatar.Android.csproj
VOICEAVATAR_APK := samples/StereoKit/VoiceAvatar.Android/bin/Release/net10.0-android/android-arm64/publish/jp.takagolab.voiceavatar-Signed.apk
ADB ?= $(ANDROID_HOME)/platform-tools/adb
.PHONY: voiceavatar-apk voiceavatar-android-deps voiceavatar-install voiceavatar-config voiceavatar-quest
voiceavatar-android-deps: android-check
	@test "$(ACCEPT_ANDROID_LICENSES)" = yes || { echo 'Review Android SDK licenses, then make voiceavatar-android-deps ACCEPT_ANDROID_LICENSES=yes' >&2; exit 1; }
	"$(DOTNET)" build "$(VOICEAVATAR_ANDROID)" -t:InstallAndroidDependencies -f net10.0-android -p:AndroidSdkDirectory="$$ANDROID_HOME" -p:JavaSdkDirectory="$$JAVA_HOME" -p:AcceptAndroidSDKLicenses=True
voiceavatar-apk: android-check
	@test -f "$$VRM" || { echo 'VRM file missing; set VRM=/path/to/avatar.vrm' >&2; exit 1; }
	"$(DOTNET)" publish "$(VOICEAVATAR_ANDROID)" -c Release -p:AndroidSdkDirectory="$$ANDROID_HOME" -p:JavaSdkDirectory="$$JAVA_HOME" -p:VoiceAvatarVrm="$(abspath $(VRM))"
	python3 tools/check-voiceavatar-apk.py "$(VOICEAVATAR_APK)"
voiceavatar-install:
	"$(ADB)" install -r "$(VOICEAVATAR_APK)"
voiceavatar-config:
	python3 tools/quest-voiceavatar-config.py --adb "$(ADB)" --config "$$AVATAR_CONFIG"
voiceavatar-quest: voiceavatar-apk
	$(MAKE) voiceavatar-install
	$(MAKE) voiceavatar-config
