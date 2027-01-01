param([string]$GameDir = 'L:\SteamLibrary\steamapps\common\Casualties Unknown')
$ErrorActionPreference = 'Stop'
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
$arguments = @('/nologo','/noconfig','/langversion:10','/optimize+',
    "/reference:$framework/mscorlib.dll", "/reference:$framework/System.dll", "/reference:$framework/System.Core.dll",
    "/reference:$framework/System.Xml.dll", "/reference:$framework/System.Xml.Linq.dll",
    "/reference:$facades/netstandard.dll", "/reference:$facades/System.Runtime.dll", "/reference:$facades/Newtonsoft.Json.dll",
    "/reference:$core/0Harmony.dll", "/reference:$core/BepInEx.dll", "/reference:$core/Mono.Cecil.dll")
$executable = Join-Path $outputPath 'ServerSupportTests.exe'
$sources = @((Join-Path $PSScriptRoot 'Fixture.cs'),(Join-Path $repoRoot 'src/DDEN.ExAPP/DDEN.ServerManager/Support/QolDedicatedHooks.cs'),(Join-Path $repoRoot 'src/DDEN.ExAPP/DDEN.ServerManager/Support/QolBuildValidator.cs'),(Join-Path $repoRoot 'src/DDEN.ExAPP/DDEN.ServerManager/Support/SlotTransaction.cs'))
$sources += (Join-Path $PSScriptRoot 'RoleTests.cs'), (Join-Path $repoRoot 'src/DDEN.ExAPP/DDEN.ServerManager/Support/DedicatedRoleGuard.cs')
$sources += (Join-Path $repoRoot 'src/DDEN.ExAPP/DDEN.ServerManager/Isolation/Patcher.cs'), (Join-Path $repoRoot 'src/DDEN.ExAPP/DDEN.ServerManager/Isolation/ProfileRuntime.cs')
$sources += Join-Path $repoRoot 'src/DDEN.ExAPP/ExText.cs'
& $dotnetPath $compiler @arguments '/target:exe' "/out:$executable" @sources
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
foreach ($dependency in @('0Harmony.dll','BepInEx.dll','Mono.Cecil.dll','MonoMod.RuntimeDetour.dll','MonoMod.Utils.dll')) { Copy-Item -LiteralPath (Join-Path $core $dependency) -Destination $outputPath -Force }
foreach ($dependency in @('netstandard.dll','System.Runtime.dll','Newtonsoft.Json.dll')) { Copy-Item -LiteralPath (Join-Path $facades $dependency) -Destination $outputPath -Force }
[IO.File]::WriteAllText("$executable.config", '<configuration><startup><supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.8" /></startup></configuration>')
& $executable
exit $LASTEXITCODE
