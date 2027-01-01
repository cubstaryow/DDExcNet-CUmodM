# SPDX-License-Identifier: MPL-2.0
# Run after a Release build. No game process or installed plugins required.
$ErrorActionPreference = 'Stop'
$assembly = [Reflection.Assembly]::LoadFile((Resolve-Path "$PSScriptRoot/bin/Release/WhiteDragon.dll").Path)
$growth = $assembly.GetType('WhiteDragon.Growth', $true)
$flags = [Reflection.BindingFlags]'NonPublic,Static'
$count = 0
function Assert-GrowthValue([string]$name, [double]$expected, [object[]]$values) {
    $method = $growth.GetMethod($name, $flags)
    $parameters = $method.GetParameters()
    for ($i = 0; $i -lt $values.Length; $i++) {
        $values[$i] = [Convert]::ChangeType($values[$i], $parameters[$i].ParameterType)
    }
    $actual = $method.Invoke($null, $values)
    if (!([Math]::Abs($expected - $actual) -lt .00001)) { throw "$name($values) expected $expected, got $actual" }
    $script:count++
}
foreach ($level in 10..24) {
    $tier = [Math]::Clamp($level - 19, 0, 3)
    Assert-GrowthValue Tier $tier $level
    Assert-GrowthValue Cooldown (300 - 30 * $tier) @(300, $tier)
    Assert-GrowthValue Cooldown (90 - 9 * $tier) @(90, $tier)
    Assert-GrowthValue Decay ($level -lt 12 ? 1 : .9) $level
    Assert-GrowthValue Shot ($level -lt 15 ? .01 : .009) $level
    Assert-GrowthValue Light ($level -lt 18 ? 1 : 1.15) $level
}
Assert-GrowthValue Regen 30 @(300, $false)
Assert-GrowthValue Regen 30 @(100, $true)
Assert-GrowthValue Reserve 100 120
Assert-GrowthValue Reserve 0 -5
Assert-GrowthValue Meat 0 0
Assert-GrowthValue Meat 7 7
Assert-GrowthValue Meat 15 30
Assert-GrowthValue Cocoa 2 20
Assert-GrowthValue Cocoa 1.2 12
foreach ($language in 'zh-CN','EN') {
    $reader = [IO.StreamReader]::new($assembly.GetManifestResourceStream("WhiteDragon.Locales.$language.json"))
    try { $text = $reader.ReadToEnd() | ConvertFrom-Json } finally { $reader.Dispose() }
    if (!$text.breath -or !$text.exhausted -or !$text.flameName -or !(($text.traits -join ' ') -match '22')) {
        throw "Incomplete locale $language"
    }
}
"$count growth checks passed. Both embedded locales loaded."
