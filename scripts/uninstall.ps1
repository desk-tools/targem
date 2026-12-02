# Removes Targem for the current user. Settings (and encrypted API keys) are kept
# unless -RemoveSettings is passed.
param([switch]$RemoveSettings)

$ErrorActionPreference = 'Stop'
Get-Process -Name Targem -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400

Remove-ItemProperty -Path 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'Targem' -ErrorAction SilentlyContinue
Remove-Item (Join-Path ([Environment]::GetFolderPath('Programs')) 'Targem.lnk') -ErrorAction SilentlyContinue
Remove-Item (Join-Path $env:LOCALAPPDATA 'Programs\Targem') -Recurse -Force -ErrorAction SilentlyContinue

if ($RemoveSettings) {
    Remove-Item (Join-Path $env:APPDATA 'Targem') -Recurse -Force -ErrorAction SilentlyContinue
    Write-Output 'Targem removed, including settings.'
} else {
    Write-Output "Targem removed. Settings kept in $env:APPDATA\Targem"
}
