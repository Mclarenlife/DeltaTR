param(
    [string]$DashboardFolder = (Join-Path $PSScriptRoot '../src/DeltaTR.Hardware.Moza/Assets/DeltaTR KS Pro'),
    [string]$PitHouseData = (Join-Path $env:LOCALAPPDATA 'MOZA Pit House')
)
$ErrorActionPreference = 'Stop'
if (Get-Process -Name 'MOZA Pit House' -ErrorAction SilentlyContinue) {
    throw '请先退出 Pit House。此脚本更新本地仪表库；重新启动后仍需在仪表库点击上传。'
}
$source = (Resolve-Path -LiteralPath $DashboardFolder).Path
$json = [IO.File]::ReadAllText((Join-Path $source 'DeltaTR KS Pro.mzdash'))
$dashboard = $json | ConvertFrom-Json
if ($dashboard.name -ne 'DeltaTR KS Pro Fullscreen Radio') { throw '仪表名称不匹配' }
$resources = @($dashboard.imageResources | ForEach-Object {
    if ($_ -notmatch '^MD5/[0-9a-f]{32}\.(png|gif)$') { throw '非法资源路径' }
    $file = Join-Path $source "Resource/$_"
    if ((Get-FileHash -LiteralPath $file -Algorithm MD5).Hash -ne [IO.Path]::GetFileNameWithoutExtension($file)) {
        throw "资源校验失败：$_"
    }
    Get-Item -LiteralPath $file
})
$library = Join-Path $PitHouseData '_dashes/dashes/DeltaTR KS Pro Fullscreen Radio'
$target = Join-Path $library 'DeltaTR KS Pro Fullscreen Radio.mzdash'
$shared = Join-Path $PitHouseData '_dashes/images/MD5'
# Validate every destination before modifying the library. GIF upload resolves via this shared store.
foreach ($file in $resources) {
    $existing = Join-Path $shared $file.Name
    if ((Test-Path -LiteralPath $existing) -and
        (Get-FileHash -LiteralPath $existing -Algorithm MD5).Hash -ne $file.BaseName) { throw "共享资源冲突：$($file.Name)" }
}
if (Test-Path -LiteralPath $target) {
    $previous = Get-Content -LiteralPath $target -Raw | ConvertFrom-Json
    if ($previous.name -ne $dashboard.name) { throw '目标不是 DeltaTR 仪表' }
    $backup = Join-Path $env:LOCALAPPDATA ('DeltaTR/MozaBridge/dashboard-backups/' + [Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Path $backup -Force | Out-Null
    Copy-Item -LiteralPath $library -Destination $backup -Recurse
    $dashboard.window.GUID = $previous.window.GUID
    Write-Host "旧仪表备份：$backup"
}
New-Item -ItemType Directory -Path $library,$shared,(Join-Path $library 'Resource/MD5') -Force | Out-Null
foreach ($file in $resources) {
    Copy-Item -LiteralPath $file.FullName -Destination (Join-Path $library "Resource/MD5/$($file.Name)") -Force
    if (-not (Test-Path -LiteralPath (Join-Path $shared $file.Name))) {
        Copy-Item -LiteralPath $file.FullName -Destination $shared
    }
}
$dashboard | ConvertTo-Json -Depth 100 | Set-Content -LiteralPath $target -Encoding utf8NoBOM
Write-Host '本地仪表和共享动画资源已更新。启动 Pit House，在 KS Pro 仪表库上传同名仪表。'
