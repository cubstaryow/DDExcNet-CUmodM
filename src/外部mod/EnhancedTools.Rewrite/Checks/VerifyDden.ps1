param([string]$GameDir='L:/SteamLibrary/steamapps/common/Casualties Unknown')
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
Add-Type -Path "$GameDir/BepInEx/core/Mono.Cecil.dll"
[Reflection.Assembly]::LoadFrom("$GameDir/BepInEx/core/BepInEx.dll") | Out-Null
$dll = Join-Path $root 'bin/Release/EnhancedTools.Rewrite.dll'
$assembly = [Reflection.Assembly]::LoadFrom($dll)
$bridge = $assembly.GetType('EnhancedTools.Rewrite.DdenBridge', $true)
$module = [Mono.Cecil.ModuleDefinition]::ReadModule($dll)
try {
    if ($module.AssemblyReferences | Where-Object Name -Like 'DDEN*') { throw 'Unexpected DDEN hard dependency' }
    if (!$bridge.IsPublic) { throw 'DDEN bridge must be public' }
    if ($bridge.GetProperty('DdenConfig').PropertyType.FullName -ne 'BepInEx.Configuration.ConfigFile') { throw 'Wrong config contract' }
    foreach ($name in @('DdenTitle','DdenSummary')) {
        $getter = $bridge.GetProperty($name).GetMethod
        if (!$getter.IsPublic -or !$getter.IsStatic -or $getter.ReturnType -ne [string]) { throw "Wrong $name contract" }
    }
    foreach ($name in @('DdenSetLanguage','DdenLocalize','DdenUnavailable','DdenConfigMetadata')) {
        $method = $bridge.GetMethod($name)
        if (!$method.IsPublic -or !$method.IsStatic) { throw "Wrong $name contract" }
    }
    $translate = $bridge.GetMethod('DdenLocalize')
    $settings = $module.Types | Where-Object FullName -EQ 'EnhancedTools.Fixes.FixSettings'
    $bind = $settings.Methods | Where-Object Name -EQ 'Bind'
    $calls = @($bind.Body.Instructions | Where-Object { $_.OpCode.Name -eq 'callvirt' -and $_.Operand.Name -eq 'Bind' })
    if ($calls.Count -ne 2) { throw 'Expected parent and child settings only' }
    $strings = @($bind.Body.Instructions | Where-Object { $_.OpCode.Name -eq 'ldstr' -and $_.Operand -match '[\p{IsCJKUnifiedIdeographs}]' } | ForEach-Object Operand | Sort-Object -Unique)
    foreach ($value in $strings) {
        if ($translate.Invoke($null, @([string]$value, 'en')) -eq $value) { throw "Missing English: $value" }
        if ($translate.Invoke($null, @([string]$value, 'zh-CN')) -ne $value) { throw "Chinese changed: $value" }
    }
    if ($translate.Invoke($null, @('unknown-key', 'en')) -ne 'unknown-key') { throw 'Unknown text lost' }
    if ($null -ne $translate.Invoke($null, @($null, 'en'))) { throw 'Null text changed' }
    "PASS DDEN public contracts, no DDEN dependency, $($strings.Count) configuration translations, fallback"
} finally { $module.Dispose() }
