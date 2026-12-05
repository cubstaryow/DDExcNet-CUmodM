param([string]$GameDir = 'L:\SteamLibrary\steamapps\common\Casualties Unknown')
$ErrorActionPreference = 'Stop'
# Exercise real terrain batching patches with the game's HarmonyX on owned mocks, never Unity/game assemblies.
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$outputPath = Join-Path $PSScriptRoot 'bin/NetFx'
New-Item -ItemType Directory -Force -Path $outputPath | Out-Null
$dotnetPath = (Get-Command dotnet).Source
$sdkVersion = (& $dotnetPath --version).Trim()
$sdkRoot = Join-Path (Split-Path $dotnetPath) "sdk/$sdkVersion"
$compiler = Join-Path $sdkRoot 'Roslyn/bincore/csc.dll'
$facades = Join-Path $sdkRoot 'TestHostNetFramework'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$core = Join-Path $GameDir 'BepInEx/core'
$common = @('/nologo', '/noconfig', '/langversion:10', '/optimize+', '/deterministic+',
    "/reference:$framework/mscorlib.dll", "/reference:$framework/System.dll", "/reference:$framework/System.Core.dll",
    "/reference:$facades/netstandard.dll", "/reference:$facades/System.Runtime.dll")
$executable = Join-Path $outputPath 'LoongNovaRelicTests.exe'
$sources = @((Join-Path $PSScriptRoot 'Fixture.cs'),
    (Join-Path $repoRoot 'src/DDEN.LoongNova/Structures/RelicPlan.cs'),
    (Join-Path $repoRoot 'src/DDEN.LoongNova/Structures/RelicPlan.Maintenance.cs'),
    (Join-Path $repoRoot 'src/DDEN.LoongNova/Structures/RelicPlacementBatch.cs'))
& $dotnetPath $compiler @common '/target:exe' "/out:$executable" "/reference:$core/0Harmony.dll" "/reference:$facades/Newtonsoft.Json.dll" @sources
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
foreach ($dependency in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll'))
{ Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination (Join-Path $outputPath $dependency) -Force }
Copy-Item -LiteralPath (Join-Path $facades 'Newtonsoft.Json.dll') -Destination (Join-Path $outputPath 'Newtonsoft.Json.dll') -Force
foreach ($facade in @('netstandard.dll', 'System.Runtime.dll'))
{ Copy-Item -LiteralPath (Join-Path $facades $facade) -Destination (Join-Path $outputPath $facade) -Force }
[IO.File]::WriteAllText("$executable.config", '<configuration><startup><supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.8" /></startup></configuration>')
& $executable
exit $LASTEXITCODE
