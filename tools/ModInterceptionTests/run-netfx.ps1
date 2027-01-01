param([string]$GameDir = 'L:\SteamLibrary\steamapps\common\Casualties Unknown')
$ErrorActionPreference = 'Stop'
# The real installed HarmonyX runs only against these owned Unity/BepInEx fixtures.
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
$common = @('/nologo', '/noconfig', '/langversion:10', '/optimize+', '/debug:portable', '/deterministic+', '/define:NETFX_RUNTIME',
    "/reference:$framework/mscorlib.dll", "/reference:$framework/System.dll", "/reference:$framework/System.Core.dll",
    "/reference:$facades/netstandard.dll", "/reference:$facades/System.Runtime.dll", "/reference:$facades/Newtonsoft.Json.dll",
    "/reference:$core/0Harmony.dll", "/reference:$core/Mono.Cecil.dll", "/reference:$core/MonoMod.Utils.dll")
$sources = @('Program.cs', 'BudgetTests.cs', 'ScannerTests.cs', 'CatalogFixture.cs', 'CatalogRuntimeTests.cs', 'MetadataTests.cs', 'UnityFixture.cs', 'RuntimeTests.cs', 'RuntimeStub.cs', 'EntryPointTests.cs', 'LoadingProgressTests.cs', 'LoadingUiStub.cs') | ForEach-Object { Join-Path $PSScriptRoot $_ }
$production = @('Bootstrap.cs', 'Catalog/EntryPointInjector.cs', 'Loading/LoadingProgress.cs', 'Loading/LoadingLogListener.cs', 'Runtime/LoaderTelemetry.cs', 'Runtime/RuntimeConflictMonitor.cs', 'Runtime/RuntimeBridge.cs', 'Runtime/RuntimeHooks.cs', 'Catalog/CapabilityScanner.cs', 'Runtime/InterceptBudget.cs') | ForEach-Object { Join-Path $repoRoot ('src/DDEN.tools/DDEN.ModLoader/' + $_) }
$executable = Join-Path $outputPath 'ModInterceptionTests.exe'
& $dotnetPath $compiler @common '/target:exe' "/out:$executable" @sources @production
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
foreach ($dependency in @('0Harmony.dll', 'Mono.Cecil.dll', 'MonoMod.RuntimeDetour.dll', 'MonoMod.Utils.dll'))
{ Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination (Join-Path $outputPath $dependency) -Force }
foreach ($facade in @('netstandard.dll', 'System.Runtime.dll', 'Newtonsoft.Json.dll'))
{ Copy-Item -LiteralPath (Join-Path $facades $facade) -Destination (Join-Path $outputPath $facade) -Force }
[IO.File]::WriteAllText("$executable.config", '<configuration><startup><supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.8" /></startup></configuration>')
$previousGameDir = $env:CUMOD_GAME_DIR
try
{
    $env:CUMOD_GAME_DIR = $GameDir
    & $executable -nographics
    $testExitCode = $LASTEXITCODE
}
finally { $env:CUMOD_GAME_DIR = $previousGameDir }
exit $testExitCode
