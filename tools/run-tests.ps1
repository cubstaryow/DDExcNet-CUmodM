#requires -Version 7.2
<#
.SYNOPSIS
Run offline Release checks from any working directory. No deployment.
.EXAMPLE
pwsh -File tools/run-tests.ps1 -List
.EXAMPLE
pwsh -File tools/run-tests.ps1 -Filter 'LoongNova*' -Suite Core
.EXAMPLE
pwsh -File tools/run-tests.ps1 -NoBuild -SkipLoopback -Jobs 1
.PARAMETER Full
Include optional module regressions. An explicit -Filter also selects optional checks by name.
.EXAMPLE
pwsh -File tools/run-tests.ps1 -Full -Offline
.PARAMETER NoBuild
Reuse existing Release DLLs. NetFx scripts always compile their own fixtures.
.PARAMETER Offline
Disable NuGet vulnerability audit for this build only. Dependencies must already be available.
.PARAMETER Filter
Wildcard matched against the displayed test name.
#>
param(
    [ValidateSet('All','Core','NetFx')] [string]$Suite = 'All',
    [string]$Filter = '*',
    [string]$GameDir = ($env:CUMOD_GAME_DIR ?? 'L:\SteamLibrary\steamapps\common\Casualties Unknown'),
    [string]$QolPath,
    [ValidateRange(1,32)] [int]$Jobs = 4,
    [ValidateRange(1,86400)] [int]$TimeoutSeconds = 300,
    [switch]$Full, [switch]$Offline, [switch]$List, [switch]$NoBuild, [switch]$SkipLoopback
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$GameDir = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($GameDir)
if (!$QolPath) {
    foreach ($file in 'QoL.Unknown.dll','QoL Unknown.dll','QoL Unknown 1.1.5 - 实验剪切版.dll','QoLUnknown.dll') {
        $QolPath = Join-Path $GameDir "BepInEx/plugins/$file"
        if (Test-Path -LiteralPath $QolPath -PathType Leaf) { break }
    }
}
$QolPath = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($QolPath)
$nova = Join-Path $root 'src/DDEN.LoongNova/bin/Release'

# Only run installed assembly, API and hook compatibility checks by default.
$coreChecks = @(
    'DualProcessTests', 'LoongNovaExoTests.Assembly', 'LoongNovaExoTests.NetFx',
    'LoongNovaFluidCheck', 'ModInterceptionTests', 'MPfixSafetyTests',
    'ThreadControlTests', 'ModInterceptionTests.NetFx', 'ModManagerTests', 'PerfTrackerTests', 'SaveCodecTests',
    'QolContractCheck', 'RuntimeReadinessTests', 'SteamBridgeTests', 'ServerSupportTests.NetFx'
)
# The character library is an optional, separately versioned submodule.
$cooldownTests = Join-Path $root 'CUCharacterLib/tests/CooldownTests/CooldownTests.csproj'
if (Test-Path -LiteralPath $cooldownTests -PathType Leaf) { $coreChecks += 'CooldownTests' }
$onlyCoreChecks = !$Full -and !$PSBoundParameters.ContainsKey('Filter')
function New-Check($Name, $Runtime, $Project, [string[]]$Arguments) {
    if ($onlyCoreChecks -and $Name -notin $coreChecks) { return }
    if (($Suite -eq 'All' -or $Suite -eq $Runtime) -and $Name -like $Filter) {
        [pscustomobject]@{ Name=$Name; Runtime=$Runtime; Project=$Project; Arguments=$Arguments }
    }
}

$checks = @(
    $testProjects = @(Get-ChildItem "$PSScriptRoot/*/*.csproj")
    if ('CooldownTests' -in $coreChecks) { $testProjects += Get-Item -LiteralPath $cooldownTests }
    foreach ($project in $testProjects) {
        $name = $project.BaseName
        if ($name -notmatch '(Tests|Check)$') { continue }
        $dll = Join-Path $project.DirectoryName "bin/Release/$name.dll"
        $cli = @($dll)
        switch ($name) {
            DualProcessTests { $cli += $GameDir }
            SteamBridgeTests { $cli += $GameDir; if ($SkipLoopback) { $cli += '--skip-loopback' } }
            QolContractCheck { $cli += $QolPath }
            LoongNovaFluidCheck { $cli += $nova }
            LoongNovaExoTests {
                New-Check "$name.Assembly" Core $project @($dll,'--assembly-checks',
                    "$GameDir/CasualtiesUnknown_Data/Managed/Assembly-CSharp.dll","$nova/DDEN.LoongNova.dll")
            }
        }
        New-Check $name Core $project $cli
    }
    foreach ($scriptFile in Get-ChildItem "$PSScriptRoot/*/run-*netfx.ps1") {
        $name = $scriptFile.Directory.Name
        $cli = @('-NoProfile','-NonInteractive','-File',$scriptFile.FullName,'-GameDir',$GameDir)
        New-Check "$name.NetFx" NetFx $null $cli
    }
)
if ($onlyCoreChecks -and $Suite -eq 'All') {
    foreach ($required in $coreChecks) {
        if ($required -notin $checks.Name) { throw "Missing compatibility check: $required" }
    }
}
if (!$checks.Count) { throw "No tests matched $Suite / $Filter" }
if ($List) { $checks | Select-Object Name,Runtime; return }

$logs = Join-Path $PSScriptRoot 'obj/test-results'
New-Item -ItemType Directory -Force -Path $logs | Out-Null
$projects = @($checks | Where-Object Project | ForEach-Object { $_.Project.FullName } | Sort-Object -Unique)
if ($projects.Count -and !$NoBuild) {
    # Build one graph so project references and shared dependencies are built once.
    $solution = Join-Path $logs 'Offline.slnx'
    $components = (Get-Content "$root/DDEN.Build.slnf" -Raw | ConvertFrom-Json).solution.projects
    if (($components -match 'DDEN\.reducer') -or (Test-Path "$root/src/DDEN.tools/DDEN.reducer/DDEN.reducer.csproj")) {
        throw 'Thread controls must be compiled into NetPerfTracker only.'
    }
    $paths = @($components | ForEach-Object { Join-Path $root $_ }) + $projects
    @(
        '<Solution><Configurations><BuildType Name="Release" /></Configurations>'
        foreach ($path in $paths) {
            $relative = [IO.Path]::GetRelativePath($logs,$path)
            '  <Project Path="' + [Security.SecurityElement]::Escape($relative) + '" />'
        }
        '</Solution>'
    ) | Set-Content $solution
    $options = @()
    if ($Offline) {
        # Avoid compiler server connections and online audit lookups on isolated hosts.
        $options += '-p:NuGetAudit=false','-p:UseSharedCompilation=false'
    }
    & dotnet build $solution -c Release -m:1 -nodeReuse:false -p:DeployOnBuild=false "-p:GameDir=$GameDir" -v:q @options *> "$logs/build.log"
    if ($LASTEXITCODE) {
        Get-Content "$logs/build.log" -Tail 12
        throw "Release build failed. See $logs/build.log"
    }
    $server = 'src/DDEN.ExAPP/DDEN.ServerManager'
    [xml]$app = Get-Content "$root/$server/App/DDEN.ServerManager.csproj" -Raw
    $version = $app.SelectSingleNode("/Project/PropertyGroup/Version").InnerText
    $output = Join-Path $root "dist/ServerManager-v$version"
    foreach ($assembly in 'DDEN.ServerManager.exe','DDEN.ServerManager.dll','DDEN.ServerManager.Support.dll',
        'DDEN.DualProcess.Isolation.dll','DDEN.SteamBridge.dll','DDEN.Shared.dll') {
        if (!(Test-Path -LiteralPath (Join-Path $output $assembly) -PathType Leaf)) {
            throw "Missing ServerManager output: $assembly"
        }
    }
}

Write-Host "Running $($checks.Count) checks. Logs in $logs"
$results = @($checks | ForEach-Object -ThrottleLimit $Jobs -Parallel {
    $test = $_
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $log = Join-Path $using:logs "$($test.Name).log"
    $process = [Diagnostics.Process]::new()
    $info = $process.StartInfo
    $info.FileName = if ($test.Runtime -eq 'Core') { 'dotnet' } else { Join-Path $PSHOME 'pwsh.exe' }
    $info.WorkingDirectory = $using:root
    $info.Environment['CUMOD_GAME_DIR'] = $using:GameDir
    $info.Environment['CUMOD_QOL_PATH'] = $using:QolPath
    $info.UseShellExecute = $false
    $info.RedirectStandardOutput = $info.RedirectStandardError = $true
    foreach ($arg in $test.Arguments) { $info.ArgumentList.Add($arg) }
    $status = 'FAIL'
    try {
        $null = $process.Start()
        $stdout = $process.StandardOutput.ReadToEndAsync()
        $stderr = $process.StandardError.ReadToEndAsync()
        if (!$process.WaitForExit($using:TimeoutSeconds * 1000)) {
            $process.Kill($true)
            $process.WaitForExit()
            $status = 'TIMEOUT'
        } elseif ($process.ExitCode -eq 0) { $status = 'PASS' }
        $output = $stdout.Result + $stderr.Result
    } catch { $output = $_.Exception.Message }
    finally { $process.Dispose() }
    $output | Set-Content -LiteralPath $log -ErrorAction Stop
    $seconds = [math]::Round($watch.Elapsed.TotalSeconds,2)
    $notes = @($output -split '\r?\n' | Where-Object { $_ -match '\bSKIP(PED)?\b|QoL contract fallback|^跳过' })
    if ($status -ne 'PASS' -or $notes.Count) { Write-Host "[$status] $($test.Name) ($seconds s)" }
    foreach ($note in $notes) { Write-Host "  $note" }
    if ($status -ne 'PASS') { Get-Content -LiteralPath $log -Tail 8 | ForEach-Object { Write-Host $_ } }
    [pscustomobject]@{ Name=$test.Name; Status=$status; Seconds=$seconds; Log=$log; Notes=$notes }
})
$results | Sort-Object Name | ConvertTo-Json -Depth 4 -AsArray | Set-Content "$logs/results.json"
$passed = @($results | Where-Object Status -eq PASS).Count
Write-Host "$passed/$($checks.Count) passed"
if ($passed -ne $checks.Count) { exit 1 }
