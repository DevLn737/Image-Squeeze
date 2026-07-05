# Build script for image-squeeze MSI installer.
# Publishes the NativeAOT binary and packages it into an MSI via WiX v4.
#
# Usage (PowerShell):
#   ./build.ps1
#   ./build.ps1 -Version 0.2.0
#
# Output: installer/build/image-squeeze.msi

[CmdletBinding()]
param(
    [string]$Version = "0.1.0",
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$publishDir = Join-Path $repoRoot "src\ImageSqueeze.Cmd\bin\x64\Release\net8.0\win-x64\publish"
$msiOutputDir = Join-Path $repoRoot "installer\build"
$wxsFile = Join-Path $repoRoot "installer\ImageSqueeze.wxs"

Write-Host "==> Publishing NativeAOT binary (win-x64)..." -ForegroundColor Cyan
& dotnet publish (Join-Path $repoRoot "src\ImageSqueeze.Cmd\ImageSqueeze.Cmd.csproj") `
    -r win-x64 -c $Configuration
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

if (-not (Test-Path (Join-Path $publishDir "image-squeeze.exe"))) {
    throw "Expected publish output not found: $publishDir\image-squeeze.exe"
}

Write-Host "==> Building MSI with WiX v4..." -ForegroundColor Cyan
New-Item -ItemType Directory -Force -Path $msiOutputDir | Out-Null

& wix build $wxsFile `
    -platform x64 `
    -acceptEula wix7 `
    -o (Join-Path $msiOutputDir "image-squeeze.msi") `
    -d "BuildVersion=$Version" `
    -d "PublishDir=$publishDir"
if ($LASTEXITCODE -ne 0) { throw "wix build failed" }

$msi = Join-Path $msiOutputDir "image-squeeze.msi"
$size = [math]::Round((Get-Item $msi).Length / 1MB, 2)
Write-Host "==> MSI built: $msi ($size MB)" -ForegroundColor Green
