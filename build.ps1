# Publishes AudioSwitch into .\dist
# Requires the .NET 10 Desktop Runtime (included with the .NET 10 SDK).
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$dotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = 'dotnet' }

& $dotnet publish (Join-Path $root 'src\AudioSwitch\AudioSwitch.csproj') `
    -c Release `
    -o (Join-Path $root 'dist')
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$launcher = Join-Path $root 'dist\AudioSwitch.cmd'
@'
@echo off
if exist "%LOCALAPPDATA%\Microsoft\dotnet\dotnet.exe" (
  set "DOTNET_ROOT=%LOCALAPPDATA%\Microsoft\dotnet"
  set "PATH=%LOCALAPPDATA%\Microsoft\dotnet;%PATH%"
)
start "" "%~dp0AudioSwitch.exe"
'@ | Set-Content -Path $launcher -Encoding ASCII

Write-Host ""
Write-Host "Published to $(Join-Path $root 'dist')"
Write-Host "Run AudioSwitch.cmd, or AudioSwitch.exe when the .NET 10 Desktop Runtime is installed."
