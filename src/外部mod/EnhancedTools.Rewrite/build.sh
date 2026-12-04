#!/usr/bin/env bash
set -euo pipefail

# Git Bash: ./build.sh [all|standard|single] [game-directory]
module_dir="$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)"
repo_dir="$(cd -- "$module_dir/../../.." && pwd)"
mode="${1:-all}"
game_dir="${2:-${GAME_DIR:-L:/SteamLibrary/steamapps/common/Casualties Unknown}}"
pwsh_bin="${PWSH:-pwsh}"
case "$mode" in all|standard|single) ;; *) echo "Usage: $0 [all|standard|single] [game-directory]" >&2; exit 2;; esac
command -v dotnet >/dev/null || { echo 'Requires .NET SDK 10 or later.' >&2; exit 2; }
command -v "$pwsh_bin" >/dev/null || { echo 'Requires PowerShell 7 (pwsh), or set PWSH to its executable.' >&2; exit 2; }

project="$module_dir/EnhancedTools.Rewrite.csproj"
common=(-c Release "-p:GameDir=$game_dir" -p:DeployOnBuild=false -p:NuGetAudit=false)
dotnet run --project "$module_dir/Checks/RecipeTests/Check.csproj" "${common[@]}"
"$pwsh_bin" -NoProfile -File "$module_dir/Checks/ActivationTests/run-netfx.ps1" -GameDir "$game_dir"

if [[ "$mode" == all || "$mode" == standard ]]; then
    dotnet build "$project" "${common[@]}" -p:SingleFile=false
    "$pwsh_bin" -NoProfile -File "$module_dir/Checks/Verify.ps1" -GameDir "$game_dir"
    "$pwsh_bin" -NoProfile -File "$module_dir/Checks/VerifyDden.ps1" -GameDir "$game_dir"
    destination="$repo_dir/dist/EnhancedTools.Rewrite/EnhancedTools.Rewrite"
    mkdir -p -- "$destination"
    cp -- "$module_dir/bin/Release/EnhancedTools.Rewrite.dll" "$destination/"
    cp -R -- "$module_dir/Resources/Original/images" "$module_dir/Resources/Original/assets" "$destination/"
    cp -- "$module_dir/Resources/Original/"*.json "$destination/"
    cmp -- "$module_dir/bin/Release/EnhancedTools.Rewrite.dll" "$destination/EnhancedTools.Rewrite.dll"
    echo "Standard: $destination"
fi

if [[ "$mode" == all || "$mode" == single ]]; then
    dotnet build "$project" "${common[@]}" -p:SingleFile=true
    "$pwsh_bin" -NoProfile -File "$module_dir/Checks/VerifySingleFile.ps1" -GameDir "$game_dir"
    destination="$repo_dir/dist/EnhancedTools.Rewrite-SingleFile"
    mkdir -p -- "$destination"
    cp -- "$module_dir/bin/SingleFile/EnhancedTools.Rewrite.dll" "$destination/"
    cmp -- "$module_dir/bin/SingleFile/EnhancedTools.Rewrite.dll" "$destination/EnhancedTools.Rewrite.dll"
    echo "Single file: $destination"
fi
