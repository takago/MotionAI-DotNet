include mk/dotnet.mk
PROJECT := src/MotionAI.DotNet/MotionAI.DotNet.csproj
VRMA ?=
export VRMA
.PHONY: build test recovery-test pack clean help
build: sdk-check
	"$(DOTNET)" build "$(PROJECT)" -c "$(CONFIGURATION)"
test: sdk-check
	"$(DOTNET)" run -c "$(CONFIGURATION)" --project tests/VoiceSmoke
	"$(DOTNET)" run -c "$(CONFIGURATION)" --project tests/SettingsSmoke
	@if [[ -n "$$VRMA" ]]; then $(MAKE) recovery-test; else echo 'RecoverySmoke needs a VRMA fixture: make recovery-test VRMA=/path/to/wave.vrma'; fi
recovery-test: sdk-check
	@test -f "$$VRMA" || { echo 'Set VRMA to a known-good VRMA file.' >&2; exit 1; }
	"$(DOTNET)" run -c "$(CONFIGURATION)" --project tests/RecoverySmoke -- "$$VRMA"
pack: sdk-check
	"$(DOTNET)" pack "$(PROJECT)" -c "$(CONFIGURATION)"
clean: sdk-check
	"$(DOTNET)" clean "$(PROJECT)" -c "$(CONFIGURATION)"
help:
	@printf '%s\n' 'make setup     Install .NET 10 into ~/.dotnet if needed' 'make           Build library' 'make test      Voice/settings checks (+ recovery if VRMA is supplied)' 'make recovery-test VRMA=/path/to/wave.vrma' 'make pack      Create local NuGet package (no publication)' 'make clean     Clean library build' 'make doctor    Diagnose SDK' 'make help'
