# Fortrek Plus: compila e instala para o usuário atual (sem administrador).
#   - executável único em %LOCALAPPDATA%\Programs\FortrekPlus
#   - atalho no Menu Iniciar
#   - opcional: iniciar com o Windows (-Startup)
param([switch]$Startup, [switch]$NoBuild)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$publishDir = Join-Path $root 'publish'
$target = Join-Path $env:LOCALAPPDATA 'Programs\FortrekPlus'
$exe = Join-Path $target 'FortrekPlus.exe'

if (-not $NoBuild) {
    Write-Host 'Compilando (Release, executável único)...' -ForegroundColor Cyan
    dotnet publish (Join-Path $root 'src\Fortrek.App\Fortrek.App.csproj') -c Release -r win-x64 -o $publishDir --nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'Falha na compilação.' }
}

Get-Process FortrekPlus -ErrorAction SilentlyContinue | ForEach-Object {
    Write-Host 'Fechando o Fortrek Plus em execução...'
    $_.CloseMainWindow() | Out-Null
    if (-not $_.WaitForExit(3000)) { $_ | Stop-Process -Force }
}

New-Item -ItemType Directory -Force $target | Out-Null
Copy-Item (Join-Path $publishDir 'FortrekPlus.exe') $exe -Force

$shell = New-Object -ComObject WScript.Shell
$lnk = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Programs')) 'Fortrek Plus.lnk'))
$lnk.TargetPath = $exe
$lnk.WorkingDirectory = $target
$lnk.IconLocation = "$exe,0"
$lnk.Description = 'Configurador do mouse Fortrek'
$lnk.Save()

if ($Startup) {
    Set-ItemProperty 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run' -Name 'FortrekPlus' -Value "`"$exe`" --tray"
}

Write-Host "Instalado em $target" -ForegroundColor Green
Start-Process $exe
