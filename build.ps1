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
    [string]$Version = "0.1.0"
)

$ErrorActionPreference = "Stop"
$configuration = "Release"
$repoRoot = Split-Path -Parent $MyInvocation.MyCommand.Path
$publishDir = Join-Path $repoRoot "src\ImageSqueeze.Cmd\bin\x64\$configuration\net8.0\win-x64\publish"
$msiOutputDir = Join-Path $repoRoot "installer\build"
$wxsFile = Join-Path $repoRoot "installer\ImageSqueeze.wxs"

Write-Host "==> Running tests..." -ForegroundColor Cyan
& dotnet test (Join-Path $repoRoot "ImageSqueeze.sln") `
    -c $configuration
if ($LASTEXITCODE -ne 0) { throw "dotnet test failed" }

Write-Host "==> Publishing NativeAOT binary (win-x64)..." -ForegroundColor Cyan
& dotnet publish (Join-Path $repoRoot "src\ImageSqueeze.Cmd\ImageSqueeze.Cmd.csproj") `
    -r win-x64 -c $configuration
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

if (-not (Test-Path (Join-Path $publishDir "image-squeeze.exe"))) {
    throw "Expected publish output not found: $publishDir\image-squeeze.exe"
}

# Находим MSBuild.exe для сборки C++ проекта
$msbuild = Get-ChildItem -Path "C:\Program Files (x86)\Microsoft Visual Studio" -Filter "MSBuild.exe" -Recurse -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -match 'amd64\\MSBuild.exe$' } |
    Select-Object -First 1
if (-not $msbuild) {
    throw "MSBuild.exe (x64) not found. Visual Studio C++ build tools are required."
}

Write-Host "==> Building C++ ShellExtension (win-x64)..." -ForegroundColor Cyan
& $msbuild.FullName (Join-Path $repoRoot "src\ImageSqueeze.ShellExt\ImageSqueeze.ShellExt.vcxproj") `
    /restore /p:Configuration=$configuration /p:Platform=x64
if ($LASTEXITCODE -ne 0) { throw "MSBuild ShellExt failed" }

$shellExtDll = Join-Path $repoRoot "src\ImageSqueeze.ShellExt\x64\$configuration\ImageSqueeze.ShellExt.dll"
if (-not (Test-Path $shellExtDll)) {
    throw "Expected ShellExt DLL not found: $shellExtDll"
}
Copy-Item -Path $shellExtDll -Destination $publishDir -Force

Write-Host "==> Building MSI with WiX..." -ForegroundColor Cyan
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
