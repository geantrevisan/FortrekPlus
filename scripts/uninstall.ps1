# Remove o Fortrek Plus do usuário atual. Os perfis em %APPDATA%\FortrekPlus são mantidos (use -RemoveData para apagar).
param([switch]$RemoveData)

$ErrorActionPreference = 'Stop'
Get-Process FortrekPlus -ErrorAction SilentlyContinue | Stop-Process -Force
Remove-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'FortrekPlus' -ErrorAction SilentlyContinue
Remove-Item (Join-Path ([Environment]::GetFolderPath('Programs')) 'Fortrek Plus.lnk') -ErrorAction SilentlyContinue
Remove-Item (Join-Path $env:LOCALAPPDATA 'Programs\FortrekPlus') -Recurse -Force -ErrorAction SilentlyContinue
if ($RemoveData) { Remove-Item (Join-Path $env:APPDATA 'FortrekPlus') -Recurse -Force -ErrorAction SilentlyContinue }
Write-Host 'Fortrek Plus removido.' -ForegroundColor Green
