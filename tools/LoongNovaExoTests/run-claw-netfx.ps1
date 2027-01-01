param([string]$GameDir = 'L:\SteamLibrary\steamapps\common\Casualties Unknown')
$ErrorActionPreference = 'Stop'
# HarmonyX uses Exception.PrepForRemoting, available in .NET Framework but absent in CoreCLR.
# The executable patches only owned fixture methods. It never starts Unity or loads game assemblies.
$repoRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$outputPath = Join-Path $PSScriptRoot 'bin/ClawNetFx'
New-Item -ItemType Directory -Force -Path $outputPath | Out-Null
$dotnetPath = (Get-Command dotnet).Source
$sdkVersion = (& $dotnetPath --version).Trim()
$sdkRoot = Join-Path (Split-Path $dotnetPath) "sdk/$sdkVersion"
$compiler = Join-Path $sdkRoot 'Roslyn/bincore/csc.dll'
$facades = Join-Path $sdkRoot 'TestHostNetFramework'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$core = Join-Path $GameDir 'BepInEx/core'
$common = @('/nologo', '/noconfig', '/langversion:10', '/optimize+', '/debug:portable', '/deterministic+',
    "/reference:$framework/mscorlib.dll", "/reference:$framework/System.dll", "/reference:$framework/System.Core.dll",
    "/reference:$facades/netstandard.dll", "/reference:$facades/System.Runtime.dll")
$executable = Join-Path $outputPath 'ExoClawWearTests.exe'
$sources = @((Join-Path $PSScriptRoot 'ClawNetFx/Fixture.cs'),
    (Join-Path $PSScriptRoot 'ClawNetFx/ActualIlChecks.cs'),
    (Join-Path $repoRoot 'src/DDEN.LoongNova/Multiplayer/Together/TogetherSymbols.cs'),
    (Join-Path $repoRoot 'src/DDEN.LoongNova/Modules/Experimental/PoweredExoskeleton/ExoClawWear.cs'))
& $dotnetPath $compiler @common '/target:exe' "/out:$executable" "/reference:$core/0Harmony.dll" "/reference:$core/Mono.Cecil.dll" @sources
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
foreach ($dependency in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll'))
{ Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination (Join-Path $outputPath $dependency) -Force }
foreach ($facade in @('netstandard.dll', 'System.Runtime.dll'))
{ Copy-Item -LiteralPath (Join-Path $facades $facade) -Destination (Join-Path $outputPath $facade) -Force }
[IO.File]::WriteAllText("$executable.config", '<configuration><startup><supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.8" /></startup></configuration>')
& $executable $GameDir
exit $LASTEXITCODE
