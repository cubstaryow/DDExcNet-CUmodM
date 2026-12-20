#!/usr/bin/env bash
# Git Bash build entry. Ordinary builds never modify the game installation.
# ./scripts/build.sh Release
# ./scripts/build.sh Release --servermanager-only
# ./scripts/build.sh Release --deploy [--no-saveeditor]
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
GAME_DIR="${GAME_DIR:-L:/SteamLibrary/steamapps/common/Casualties Unknown}"
CONFIG=Release
SERVER_ONLY=0
DEPLOY=0
WITH_SAVEEDITOR=1

usage() {
  cat <<'HELP'
Usage: ./scripts/build.sh [Debug|Release] [options]
  --servermanager-only  Build ServerManager and its four DDEN dependencies only
  --deploy              Explicitly deploy the five core DDEN DLLs after a full build
  --no-saveeditor       Skip SaveEditor deployment; leave installed files untouched
  --with-saveeditor     Include SaveEditor deployment (default)
  --no-deploy           Build only (default)
  --help                Show this help
GAME_DIR overrides the game dependency location. Run with Git Bash on Windows.
ServerManager output: dist/ServerManager-v<project version>/
HELP
}
for arg in "$@"; do
  case "$arg" in
    Debug|Release) CONFIG="$arg" ;;
    --servermanager-only) SERVER_ONLY=1 ;;
    --deploy) DEPLOY=1 ;;
    --no-deploy) DEPLOY=0 ;;
    --with-saveeditor) WITH_SAVEEDITOR=1 ;;
    --no-saveeditor) WITH_SAVEEDITOR=0 ;;
    --help|-h) usage; exit 0 ;;
    *) echo "Unknown argument: $arg" >&2; usage >&2; exit 2 ;;
  esac
done
if [[ "$SERVER_ONLY" == 1 && "$DEPLOY" == 1 ]]; then
  echo '--servermanager-only cannot be combined with --deploy; use the manager to configure its plugins.' >&2
  exit 2
fi
command -v dotnet >/dev/null || { echo 'dotnet SDK is required.' >&2; exit 1; }

# Git Bash understands POSIX and Windows paths; MSBuild receives Windows paths.
native_path() { if command -v cygpath >/dev/null; then cygpath -am "$1"; else echo "$1"; fi; }
GAME_NATIVE="$(native_path "$GAME_DIR")"
PROJECT="$ROOT/DDEN.Build.slnf"
if [[ "$SERVER_ONLY" == 1 ]]; then PROJECT="$ROOT/src/DDEN.ExAPP/DDEN.ServerManager/DDEN.ServerManager.csproj"; fi
echo "== Build: $CONFIG  Game dependencies: $GAME_NATIVE"
MSYS_NO_PATHCONV=1 dotnet build "$(native_path "$PROJECT")" -c "$CONFIG" -v minimal -m:1 -nodeReuse:false \
  -p:DeployOnBuild=false -p:NuGetAudit=false "-p:GameDir=$GAME_NATIVE"
echo '== ServerManager is collected automatically into dist/ServerManager-v<version>/.'

if [[ "$DEPLOY" == 1 ]]; then
  # Do not stop games or delete old/third-party plugins. Deployment is opt-in.
  if ! command -v tasklist.exe >/dev/null; then echo 'Cannot check running games; deployment refused.' >&2; exit 1; fi
  tasks="$(MSYS_NO_PATHCONV=1 tasklist.exe /FI 'IMAGENAME eq CasualtiesUnknown.exe' /FO CSV /NH)"
  if [[ "${tasks,,}" == *'"casualtiesunknown.exe"'* ]]; then echo 'Exit the game before deploying.' >&2; exit 1; fi
  DDEN_DIR="$GAME_DIR/BepInEx/plugins/DDEN"
  [[ -d "$GAME_DIR/BepInEx/core" ]] || { echo 'BepInEx game directory not found.' >&2; exit 1; }
  projects=(DDEN.Shared DDExcNet.CUmodM DDEN.MPfix DDEN.tools/DDEN.NetPerfTracker)
  files=(DDEN.Shared.dll DDExcNet-CUmodM.dll DDEN.MPfix.dll DDEN.NetPerfTracker.dll)
  if [[ "$WITH_SAVEEDITOR" == 1 ]]; then projects+=(DDEN.SaveEditor); files+=(DDEN.SaveEditor.dll); fi
  for i in "${!files[@]}"; do [[ -f "$ROOT/src/${projects[$i]}/bin/$CONFIG/${files[$i]}" ]] || { echo "Missing ${files[$i]}" >&2; exit 1; }; done
  mkdir -p "$DDEN_DIR"
  for i in "${!files[@]}"; do cp -v "$ROOT/src/${projects[$i]}/bin/$CONFIG/${files[$i]}" "$DDEN_DIR/${files[$i]}"; done
fi
echo '== Build complete. ServerManager files are separate from game plugin deployment.'
