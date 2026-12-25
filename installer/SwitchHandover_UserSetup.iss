; Inno Setup Script for Switch Handover Generator (Non-Admin / Per-User Installation)
#define MyAppName "Switch Handover Generator"
#define MyAppVersion "2.3.0"
#define MyAppPublisher "Yash Nalawde"
#define MyAppURL "https://github.com/LazyAutomatar/Switch-Handover-Generator"
#define MyAppExeName "SwitchHandover.Desktop.exe"

[Setup]
AppId={{A94E68B2-1B35-4F8A-9D27-E8C94B3F7102}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={localappdata}\Programs\SwitchHandoverGenerator
DefaultGroupName={#MyAppName}
DisableProgramGroupPage=yes
; PrivilegesRequired=lowest configures per-user installation without requiring UAC administrator elevation
PrivilegesRequired=lowest
OutputBaseFilename=SwitchHandoverGenerator_UserSetup_v{#MyAppVersion}
SetupIconFile=..\assets\app.ico
LicenseFile=..\EULA.txt
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#MyAppExeName}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\artifacts\packages\win-x64\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\EULA.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent
