; Inno Setup Script for Switch Handover Generator (Non-Admin / Per-User Installation)
#define MyAppName "Switch Handover Generator"
#ifndef MyAppVersion
  #define MyAppVersion "2.1.0"
#endif
#ifndef MyAppNumericVersion
  #define MyAppNumericVersion "2.1.0"
#endif
#ifndef MyAppSourceDir
  #define MyAppSourceDir "dist\win-x64"
#endif
#ifndef MyAppOutputDir
  #define MyAppOutputDir "dist"
#endif
#define MyAppPublisher "Yash Nalawde"
#define MyAppURL "https://github.com/LazyAutomatar/Switch-Handover-Generator"
#define MyAppExeName "SwitchHandover.Desktop.exe"

[Setup]
AppId={{A94E68B2-1B35-4F8A-9D27-E8C94B3F7102}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={localappdata}\Programs\SwitchHandoverGenerator
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
DisableProgramGroupPage=yes
; PrivilegesRequired=lowest configures per-user installation without requiring UAC elevation
PrivilegesRequired=lowest
PrivilegesRequiredOverridesAllowed=dialog
OutputDir={#MyAppOutputDir}
OutputBaseFilename=SwitchHandoverGenerator_Setup_v{#MyAppVersion}
SetupIconFile=SwitchHandover.Desktop\Assets\app.ico
LicenseFile=EULA.txt
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
CloseApplications=yes
RestartApplications=no
ArchitecturesInstallIn64BitMode=x64compatible
UninstallDisplayIcon={app}\{#MyAppExeName}
VersionInfoVersion={#MyAppNumericVersion}.0
VersionInfoProductVersion={#MyAppNumericVersion}.0
VersionInfoCompany={#MyAppPublisher}
VersionInfoDescription={#MyAppName} Setup Wizard
VersionInfoProductName={#MyAppName}

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#MyAppSourceDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\Uninstall {#MyAppName}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall; Check: ShouldLaunchInteractive
Filename: "{app}\{#MyAppExeName}"; Flags: nowait; Check: ShouldLaunchSilent

[Code]
function ShouldLaunchSilent: Boolean;
begin
  Result := WizardSilent and (Pos('/RELAUNCH', Uppercase(GetCmdTail)) > 0);
end;

function ShouldLaunchInteractive: Boolean;
begin
  Result := not WizardSilent;
end;
