# VoiceAvatar is optional. It does not change the existing SDK build targets.
AVATAR_CONFIG ?= avatar.json
UNITY_EDITOR ?=
UNIVRM_VERSION ?= v0.125.0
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
