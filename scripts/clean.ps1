#requires -Version 7.2
<#
.SYNOPSIS
Preview generated output cleanup. Pass -Apply to remove the listed directories.
.PARAMETER Scope
Debug removes only bin/Debug and obj/Debug. Tools removes tool build outputs
and reports. All also removes bin and obj in the repository's DDEN projects.
.EXAMPLE
pwsh -File scripts/clean.ps1 -Scope Debug -Apply
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [ValidateSet('Debug','Tools','All')][string]$Scope = 'Debug',
    [switch]$Apply
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath (Split-Path $PSScriptRoot)).Path
$tracked = @(git -C $root -c core.quotepath=false ls-files -- src tools)
if ($LASTEXITCODE -or !$tracked.Count) { throw 'Cannot verify tracked files in this checkout.' }

# Use project files as the allowlist. Exclude submodules, external mods and release trees.
$projects = foreach ($path in $tracked) {
    if ($path -notmatch '^tools/[^/]+/(Fixture/)?([^/]+\.csproj|run-[^/]*netfx\.ps1)$' -and
        ($Scope -eq 'Tools' -or $path -notmatch '^src/(DDEN\.tools/|DDEN\.ExAPP/)?(DDEN\.[^/]+|DDExcNet\.CUmodM)/[^/]+\.csproj$')) { continue }
    if (Test-Path -LiteralPath (Join-Path $root $path) -PathType Leaf) { Split-Path $path }
}
$candidates = @(
    foreach ($project in ($projects | Sort-Object -Unique)) {
        foreach ($folder in 'bin','obj') {
            $relative = Join-Path $project $folder
            if ($Scope -eq 'Debug') { $relative = Join-Path $relative 'Debug' }
            $relative
        }
    }
    if ($Scope -ne 'Debug') { 'tools/obj' }
)
$plan = foreach ($relative in $candidates) {
    $dir = $root
    foreach ($part in ($relative -split '[/\\]')) {
        if ($part -in '','.','..') { throw "Unexpected path $relative" }
        $dir = Join-Path $dir $part
        if (!(Test-Path -LiteralPath $dir -PathType Container)) { break }
        if ((Get-Item -LiteralPath $dir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Refusing to follow a link at $dir"
        }
    }
    if (!(Test-Path -LiteralPath $dir -PathType Container)) { continue }
    $dir = (Resolve-Path -LiteralPath $dir).Path
    $name = [IO.Path]::GetRelativePath($root,$dir).Replace('\','/')
    if ($name -ne $relative.Replace('\','/') -or $name -notmatch '^(src|tools)/' -or
        ($tracked | Where-Object { $_.StartsWith("$name/", [StringComparison]::OrdinalIgnoreCase) })) {
        throw "Unsafe or tracked output $dir"
    }
    $items = @(Get-ChildItem -LiteralPath $dir -Recurse -Force)
    if ($items | Where-Object { $_.Attributes -band [IO.FileAttributes]::ReparsePoint }) { throw "Link inside $dir" }
    $size = ($items | Where-Object { !$_.PSIsContainer } | Measure-Object Length -Sum).Sum
    [pscustomobject]@{ Path=$dir; Bytes=$size }
}
$plan = @($plan)
$plan | Select-Object Path,@{Name='MiB';Expression={[math]::Round($_.Bytes/1MB,2)}} | Format-Table
$total = ($plan | Measure-Object Bytes -Sum).Sum
Write-Host ('{0} directories, {1:N2} MiB' -f $plan.Count,($total/1MB))
if (!$Apply) { Write-Host 'Preview only. Use -Apply to clean.'; return }
foreach ($item in $plan) {
    if ($PSCmdlet.ShouldProcess($item.Path,'Remove generated output')) {
        Remove-Item -LiteralPath $item.Path -Recurse -Force
    }
}
