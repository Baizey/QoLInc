#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
rehearse=false
build=false
wallet=false
managed="$HOME/.local/share/Steam/steamapps/common/Software Inc/Software Inc_Data/Managed"
if [[ ${1:-} == --wallet-test ]]; then
    wallet=true
    shift
    managed="${1:-$managed}"
elif [[ ${1:-} == --build ]]; then
    build=true
    shift
    managed="${1:-$managed}"
elif [[ ${1:-} == --rehearse ]]; then
    rehearse=true
    shift
elif [[ -n ${1:-} ]]; then
    managed="$1"
fi
if [[ ! -f "$managed/Assembly-CSharp.dll" ]]; then
    echo 'Usage: bash check.sh "/path/to/Software Inc_Data/Managed"' >&2
    exit 1
fi
mkdir -p "$HOME/pi-tmp"
work=$(mktemp -d "$HOME/pi-tmp/qolinc-check.XXXXXXXX")
trap 'rm -rf -- "$work"' EXIT
export TMPDIR="$work" DOTNET_CLI_HOME="$work" DOTNET_NOLOGO=1 DOTNET_CLI_TELEMETRY_OPTOUT=1
sdk=$(dotnet --list-sdks | tail -1 | awk '{gsub(/[][]/,"",$2);print $2"/"$1}')
compiler=(dotnet "$sdk/Roslyn/bincore/csc.dll" -nologo -nostdlib -langversion:3 -warnaserror)
base=("-r:$managed/mscorlib.dll" "-r:$managed/System.dll" "-r:$managed/System.Core.dll")
prompt="-resource:QoLInc/ExecutivePrompt.json,QoLInc.ExecutivePrompt.json"
refs=()
for lib in Assembly-CSharp Assembly-CSharp-firstpass UnityEngine UnityEngine.CoreModule \
           UnityEngine.UI UnityEngine.UIModule UnityEngine.TextRenderingModule UnityEngine.IMGUIModule; do
    refs+=("-r:$managed/$lib.dll")
done
"${compiler[@]}" "${base[@]}" "${refs[@]}" -target:library "$prompt" -out:"$work/QoLInc.dll" QoLInc/*.cs
printf 'Game API compile passed.\n'
if $wallet; then
    "${compiler[@]}" "${base[@]}" -out:"$work/wallet.exe" QoLInc/{CodexHttp,TokenVault,KdeWallet}.cs tests/wallet/Smoke.cs
    python3 tests/wallet/mock.py dotnet exec --runtimeconfig "$sdk/dotnet.runtimeconfig.json" "$work/wallet.exe"
    exit
fi
if $build; then
    mkdir -p build
    cp "$work/QoLInc.dll" build/QoLInc.dll
    printf 'Built %s/build/QoLInc.dll\n' "$PWD"
    exit
fi
"${compiler[@]}" "${base[@]}" "$prompt" -out:"$work/tests.exe" QoLInc/{ShiftClock,Arrivals,StaffPlan,StaffChanges,PatchQueue,Portfolio,StoreAccounts,Executive,BoardRecord,Meeting,ProductDesk,DevelopmentOrder,Operations,ResearchOrder,Appointment,RivalCouncil,Json,TokenVault,KdeWallet,CodexLogin,CodexHttp,CodexApi,Briefing,ExecutiveEconomics,ExecutivePrompt,ExecutiveTurn,BoardSession,BoardJournal,ChatAccount}.cs tests/*.cs
runner=(dotnet exec --runtimeconfig "$sdk/dotnet.runtimeconfig.json" "$work/tests.exe")
if $rehearse; then
    node tests/rehearse.mjs "$@" -- "${runner[@]}" --rehearse
    exit
fi
"${runner[@]}"
node tests/bridge.mjs "${runner[@]}" --bridge
