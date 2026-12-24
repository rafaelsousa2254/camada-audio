; Camada Audio — script do instalador (Inno Setup 6).
; Pré-condição: rode scripts\package.ps1 (ou build-exe.ps1) para gerar dist\CamadaAudio.exe.
; Compilar: "C:\Program Files (x86)\Inno Setup 6\ISCC.exe" installer\CamadaAudio.iss
; Saída: dist\CamadaAudio-Setup-1.0.0.exe

#define MyAppName "Camada Audio"
#define MyAppVersion "1.0.0"
#define MyAppPublisher "Camada Audio"
#define MyAppURL "https://github.com/rafaelsousa2254/camada-audio"
#define MyAppExeName "CamadaAudio.exe"

[Setup]
AppId={{9C4F1D2A-7E5B-4C8F-A3D6-51B9E0C7F2A8}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
UninstallDisplayIcon={app}\{#MyAppExeName}
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
PrivilegesRequired=admin
OutputDir=..\dist
OutputBaseFilename=CamadaAudio-Setup-{#MyAppVersion}

[Languages]
Name: "portugues"; MessagesFile: "compiler:Languages\Portuguese.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\dist\CamadaAudio.exe"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
