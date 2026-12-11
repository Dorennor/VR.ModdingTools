# Builds the installer: <OutputDir>\UniversalBackupToolSetup-<version>.exe (Inno Setup, the portable single-file .exe inside).
# The version comes from Directory.Build.props.
#
# Usage: powershell -ExecutionPolicy Bypass -File installer\Build-Installer.ps1 [-OutputDir D:\Downloads]
# Needs the Inno Setup compiler (ISCC.exe). If it is missing:  winget install JRSoftware.InnoSetup --scope user
param(
    [string]$OutputDir
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot

if (-not $OutputDir) {
    $OutputDir = Join-Path $root 'dist'
}

$iscc = @(
    "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe",
    "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
    "$env:ProgramFiles\Inno Setup 6\ISCC.exe"
) | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1

if (-not $iscc) {
    throw 'Inno Setup compiler not found. Install it: winget install JRSoftware.InnoSetup --scope user'
}

$version = ([xml](Get-Content -LiteralPath (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version | Where-Object { $_ } | Select-Object -First 1

if (-not $version) {
    throw 'No <Version> found in Directory.Build.props.'
}

Write-Host "== publish $version"
& dotnet publish (Join-Path $root 'UniversalBackupTool.UI\UniversalBackupTool.UI.csproj') -p:PublishProfile=Portable

if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed ($LASTEXITCODE)"
}

$exe = Join-Path $root 'UniversalBackupTool.UI\bin\Publish\Portable\UniversalBackupTool.UI.exe'

Write-Host '== installer'
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
& $iscc /Q "/DAppVersion=$version" "/DSourceExe=$exe" "/DOutputDir=$OutputDir" (Join-Path $PSScriptRoot 'UniversalBackupTool.iss')

if ($LASTEXITCODE -ne 0) {
    throw "ISCC failed ($LASTEXITCODE)"
}

$setup = Join-Path $OutputDir "UniversalBackupToolSetup-$version.exe"
Write-Host "installer: $setup ($([Math]::Round((Get-Item -LiteralPath $setup).Length / 1MB, 1)) MB)"
