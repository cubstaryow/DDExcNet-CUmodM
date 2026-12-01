# 打包 DDEN 1.9.0：三个 GitHub 包 + 两个 Nexus 包
# 用法：pwsh scripts/package-suite.ps1 -Version 1.9.0
param(
    [string]$Version = '',
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
Push-Location $Root
try {
    if (-not $Version) { $Version = '1.9.0' }
    $dist = Join-Path $Root 'dist'
    New-Item -ItemType Directory -Force -Path $dist | Out-Null

    # ---------- 组件分组 ----------
    $suite = [ordered]@{
        'DDEN.Shared.dll'      = 'src/DDEN.Shared/bin/Release/DDEN.Shared.dll'
        'DDExcNet-CUmodM.dll'  = 'src/DDExcNet.CUmodM/bin/Release/DDExcNet-CUmodM.dll'
        'DDEN.MPfix.dll'       = 'src/DDEN.MPfix/bin/Release/DDEN.MPfix.dll'
        'DDEN.UnitListMgr.dll' = 'src/DDEN.UnitListMgr/bin/Release/DDEN.UnitListMgr.dll'
        'DDEN.SaveEditor.dll'  = 'src/DDEN.SaveEditor/bin/Release/DDEN.SaveEditor.dll'
        'DDEN.LoongNova.dll'   = 'src/DDEN.LoongNova/bin/Release/DDEN.LoongNova.dll'
    }
    $suiteNexus = [ordered]@{
        'DDEN.Shared.dll'      = $suite['DDEN.Shared.dll']
        'DDExcNet-CUmodM.dll'  = $suite['DDExcNet-CUmodM.dll']
        'DDEN.MPfix.dll'       = $suite['DDEN.MPfix.dll']
        'DDEN.UnitListMgr.dll' = $suite['DDEN.UnitListMgr.dll']
        'DDEN.SaveEditor.dll'  = $suite['DDEN.SaveEditor.dll']
    }
    $nova = [ordered]@{ 'DDEN.LoongNova.dll' = $suite['DDEN.LoongNova.dll'] }
    $perf = [ordered]@{
        'DDEN.NetPerfTracker.dll'          = 'src/DDEN.NetPerfTracker/bin/Release/DDEN.NetPerfTracker.dll'
        'DDEN.NetPerfTracker.Enhanced.dll' = 'src/DDEN.NetPerfTracker.Enhanced/bin/Release/DDEN.NetPerfTracker.Enhanced.dll'
        'DDEN.MPreducer.dll'               = 'src/DDEN.MPreducer/bin/Release/DDEN.MPreducer.dll'
    }

    # ---------- 构建 ----------
    if (-not $SkipBuild) {
        $projects = @(
            'src/DDEN.Shared/DDEN.Shared.csproj',
            'src/DDExcNet.CUmodM/DDExcNet.CUmodM.csproj',
            'src/DDEN.MPfix/DDEN.MPfix.csproj',
            'src/DDEN.UnitListMgr/DDEN.UnitListMgr.csproj',
            'src/DDEN.SaveEditor/DDEN.SaveEditor.csproj',
            'src/DDEN.LoongNova/DDEN.LoongNova.csproj',
            'src/DDEN.NetPerfTracker/DDEN.NetPerfTracker.csproj',
            'src/DDEN.NetPerfTracker.Enhanced/DDEN.NetPerfTracker.Enhanced.csproj',
            'src/DDEN.MPreducer/DDEN.MPreducer.csproj',
            'src/DDEN.ExAPP/DDEN.ServerManager/DDEN.ServerManager.csproj'
        )
        foreach ($p in $projects) {
            Write-Host "== 构建 $p" -ForegroundColor Cyan
            dotnet build (Join-Path $Root $p) -c Release -v quiet -m:1 -nodeReuse:false -p:NuGetAudit=false | Out-Null
            if ($LASTEXITCODE -ne 0) { throw "构建失败：$p" }
        }
    }

    foreach ($pair in $suite.GetEnumerator()) {
        if (-not (Test-Path (Join-Path $Root $pair.Value))) { throw "缺少产物：$($pair.Value)" }
    }
    foreach ($pair in $perf.GetEnumerator()) {
        if (-not (Test-Path (Join-Path $Root $pair.Value))) { throw "缺少产物：$($pair.Value)" }
    }

    # ServerManager：取项目自己输出的文件夹（版本号来自 csproj）
    [xml]$smProject = [IO.File]::ReadAllText((Join-Path $Root 'src/DDEN.ExAPP/DDEN.ServerManager/DDEN.ServerManager.csproj'))
    $smVersion = @($smProject.SelectNodes('/Project/PropertyGroup/Version') | ForEach-Object { $_.InnerText.Trim() })[0]
    $smDir = Join-Path $dist "ServerManager-v$smVersion"
    if (-not (Test-Path $smDir)) { throw "缺少 ServerManager 输出目录：$smDir" }

    function Stage([string]$tag) {
        $p = Join-Path $dist ".stage-$tag"
        if (Test-Path $p) { Remove-Item $p -Recurse -Force }
        New-Item -ItemType Directory -Force -Path $p | Out-Null
        return $p
    }
    function Docs([string]$stage) {
        foreach ($doc in @('LICENSE', 'LICENSE-ASSETS', 'NOTICE')) {
            if (Test-Path (Join-Path $Root $doc)) { Copy-Item (Join-Path $Root $doc) $stage -Force }
        }
    }
    function Zip([string]$stage, [string]$name) {
        $zip = Join-Path $dist $name
        if (Test-Path $zip) { Remove-Item $zip -Force }
        Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -CompressionLevel Optimal
        $size = [math]::Round((Get-Item $zip).Length / 1KB, 1)
        $hash = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
        Write-Host ("== {0}  {1} KB  SHA256 {2}" -f $name, $size, $hash) -ForegroundColor Green
        Remove-Item $stage -Recurse -Force
        return @{ Name = $name; Size = $size; Hash = $hash }
    }

    # ---------- GitHub：三个包，dll 平铺 ----------
    $s = Stage 'suite'
    foreach ($pair in $suite.GetEnumerator()) { Copy-Item (Join-Path $Root $pair.Value) (Join-Path $s $pair.Key) -Force }
    Docs $s
    $r1 = Zip $s "DDEN-Suite-v$Version.zip"

    $s = Stage 'perf'
    foreach ($pair in $perf.GetEnumerator()) { Copy-Item (Join-Path $Root $pair.Value) (Join-Path $s $pair.Key) -Force }
    Docs $s
    $r2 = Zip $s "DDEN-Perf-v$Version.zip"

    $s = Stage 'server'
    foreach ($f in Get-ChildItem $smDir -File) { Copy-Item $f.FullName (Join-Path $s $f.Name) -Force }
    Copy-Item (Join-Path $Root 'docs/release/INSTALL.md') (Join-Path $s 'README.md') -Force
    Docs $s
    $r3 = Zip $s "DDEN-ServerManager-v$Version.zip"

    # ---------- Nexus：套件（不含龙域武库）+ 龙域武库单独包 ----------
    $s = Stage 'nexus-suite'
    $dden = Join-Path $s 'BepInEx/plugins/DDEN'
    New-Item -ItemType Directory -Force -Path $dden | Out-Null
    foreach ($pair in $suiteNexus.GetEnumerator()) { Copy-Item (Join-Path $Root $pair.Value) (Join-Path $dden $pair.Key) -Force }
    $r4 = Zip $s "DDEN-Suite-v$Version-Nexus.zip"

    $s = Stage 'nexus-nova'
    $dden = Join-Path $s 'BepInEx/plugins/DDEN'
    New-Item -ItemType Directory -Force -Path $dden | Out-Null
    foreach ($pair in $nova.GetEnumerator()) { Copy-Item (Join-Path $Root $pair.Value) (Join-Path $dden $pair.Key) -Force }
    $r5 = Zip $s "DDEN-LoongNova-v$Version-Nexus.zip"

    # ---------- 清单 ----------
    $lines = @(
        "DDEN $Version 打包清单（ServerManager $smVersion）",
        '',
        'GitHub 附件：',
        "  $($r1.Name)  $($r1.Size) KB  SHA256 $($r1.Hash)",
        "  $($r2.Name)  $($r2.Size) KB  SHA256 $($r2.Hash)",
        "  $($r3.Name)  $($r3.Size) KB  SHA256 $($r3.Hash)",
        '',
        'Nexus 附件：',
        "  $($r4.Name)  $($r4.Size) KB  SHA256 $($r4.Hash)",
        "  $($r5.Name)  $($r5.Size) KB  SHA256 $($r5.Hash)"
    )
    Set-Content -LiteralPath (Join-Path $dist 'MANIFEST-v1.9.0.txt') -Value ($lines -join "`r`n") -Encoding UTF8
    Write-Host '清单：dist/MANIFEST-v1.9.0.txt' -ForegroundColor Green
}
finally { Pop-Location }
