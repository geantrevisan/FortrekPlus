; Instalador do Fortrek Plus para Windows (Inno Setup 6): https://jrsoftware.org/isinfo.php
; Compilado pelo GitHub Actions (.github/workflows/release.yml) a partir do executável publicado.
; A atualização automática do app roda este instalador com /SILENT.
; Uso manual: iscc /DAppVersion=1.2.0 /DSourceDir=..\publish\win-x64 installer\FortrekPlus.iss

#ifndef AppVersion
  #define AppVersion "1.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish\win-x64"
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif

#define AppName "Fortrek Plus"
#define AppPublisher "geantrevisan"
#define AppURL "https://github.com/geantrevisan/FortrekPlus"
#define AppExe "FortrekPlus.exe"

[Setup]
AppId={{B7E4C1A2-5D3F-4E8B-9A6C-2F1D0E7B8C35}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL={#AppURL}
AppSupportURL={#AppURL}/issues
AppUpdatesURL={#AppURL}/releases
; por usuário: %LOCALAPPDATA%\Programs\Fortrek Plus (o mesmo lugar do scripts\install.ps1); para todos: Arquivos de Programas
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
DisableProgramGroupPage=yes
; Instala sem pedir administrador; quem quiser pode instalar para todos os usuários.
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
OutputDir={#OutputDir}
OutputBaseFilename=FortrekPlus-Setup-{#AppVersion}
SetupIconFile=..\src\Fortrek.App\Assets\app.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=force
RestartApplications=no

[Languages]
Name: "brazilianportuguese"; MessagesFile: "compiler:Languages\BrazilianPortuguese.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "startup"; Description: "Iniciar o Fortrek Plus com o Windows (fica na bandeja)"; GroupDescription: "Opções:"

[Files]
Source: "{#SourceDir}\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; Comment: "Configurador do mouse Fortrek"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Registry]
; Mesmo valor que o app grava em Ajustes e backup > Iniciar com o sistema.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "FortrekPlus"; ValueData: """{app}\{#AppExe}"" --tray"; Tasks: startup; Flags: uninsdeletevalue

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
; Atualização automática (o app roda o instalador com /SILENT): reabre o Fortrek Plus ao terminar.
Filename: "{app}\{#AppExe}"; Flags: nowait runasoriginaluser; Check: WizardSilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/im {#AppExe} /f"; Flags: runhidden; RunOnceId: "KillFortrekPlus"

[UninstallDelete]
; restos da atualização de uma cópia portátil (os perfis em %APPDATA%\FortrekPlus são mantidos)
Type: files; Name: "{app}\FortrekPlus.new.exe"
Type: files; Name: "{app}\FortrekPlus.exe.tmp"

[Code]
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  // remove a inicialização automática mesmo se ela foi ligada pelo próprio app
  if CurUninstallStep = usPostUninstall then
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\Microsoft\Windows\CurrentVersion\Run', 'FortrekPlus');
end;
