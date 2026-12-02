param([string]$GameDir='L:/SteamLibrary/steamapps/common/Casualties Unknown')
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$out=Join-Path $PSScriptRoot 'bin/NetFx'
New-Item -ItemType Directory -Force $out | Out-Null
$sdk=Join-Path (Split-Path (Get-Command dotnet).Source) ('sdk/'+(& dotnet --version).Trim())
$fac=Join-Path $sdk 'TestHostNetFramework'
$fw=Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$core=Join-Path $GameDir 'BepInEx/core'
$plugins=Join-Path $GameDir 'BepInEx/plugins/Together'
$refs=@('/nologo','/noconfig','/langversion:10','/optimize+','/unsafe+',"/reference:$fw/mscorlib.dll","/reference:$fw/System.dll","/reference:$fw/System.Core.dll")
foreach($n in @('netstandard','System.Runtime','System.Memory','System.Runtime.CompilerServices.Unsafe')){$refs+="/reference:$fac/$n.dll";Copy-Item "$fac/$n.dll" $out -Force}
$refs+="/reference:$core/0Harmony.dll"
foreach($n in @('0Harmony','Mono.Cecil','MonoMod.Utils','MonoMod.RuntimeDetour')){Copy-Item "$core/$n.dll" $out -Force}
$exe=Join-Path $out 'DedicatedLesTests.exe'
& dotnet "$sdk/Roslyn/bincore/csc.dll" @refs /target:exe "/out:$exe" "$PSScriptRoot/Program.cs" "$root/src/DDEN.ExAPP/DDEN.ServerManager.Support/DedicatedLesOrder.cs"
if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
[IO.File]::WriteAllText("$exe.config",'<configuration><startup><supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.8" /></startup></configuration>')
& $exe
exit $LASTEXITCODE

