# Builds Targem (Release, single file) and installs it for the current user:
#   %LOCALAPPDATA%\Programs\Targem\Targem.exe  + Start Menu shortcut.
# "Start with Windows" is handled by the app itself (setting, on by default).
# Requires the .NET 10 SDK (winget install Microsoft.DotNet.SDK.10).
param([switch]$NoLaunch)

$ErrorActionPreference = 'Stop'
$root   = Split-Path -Parent $PSScriptRoot
$dist   = Join-Path $root 'dist'
$target = Join-Path $env:LOCALAPPDATA 'Programs\Targem'

$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
$dotnetPath = if ($dotnet) { $dotnet.Source } else { 'C:\Program Files\dotnet\dotnet.exe' }
if (-not (Test-Path $dotnetPath)) { throw '.NET SDK not found. Install: winget install Microsoft.DotNet.SDK.10' }

Write-Output 'Stopping running instance (if any)...'
Get-Process -Name Targem -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400

Write-Output 'Publishing...'
& $dotnetPath publish (Join-Path $root 'src\Targem\Targem.csproj') -c Release -r win-x64 --self-contained false `
    -p:PublishSingleFile=true -p:DebugType=none -o $dist -nologo -v q
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed ($LASTEXITCODE)" }

New-Item -ItemType Directory -Force -Path $target | Out-Null
Copy-Item (Join-Path $dist 'Targem.exe') $target -Force

$shortcut = Join-Path ([Environment]::GetFolderPath('Programs')) 'Targem.lnk'
$shell = New-Object -ComObject WScript.Shell
$lnk = $shell.CreateShortcut($shortcut)
$lnk.TargetPath = Join-Path $target 'Targem.exe'
$lnk.WorkingDirectory = $target
$lnk.Description = 'Targem - selection translator'
$lnk.Save()

Write-Output "Installed: $target\Targem.exe"
Write-Output "Start Menu: $shortcut"
if (-not $NoLaunch) { Start-Process (Join-Path $target 'Targem.exe') }
