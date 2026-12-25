; Inno Setup Script for Switch Handover Generator (Non-Admin / Per-User Installation)
#ifdef BetaBuild
  ; Local lab beta: own AppId, name and folder so it installs next to the stable release.
  #define MyAppName "Switch Handover Generator (Local Beta)"
  #define MyAppIdGuid "{{6D2B7E41-9C3A-4F58-B1E6-2A7D90C4E5F3}"
  #define MyAppInstallFolder "SwitchHandoverGeneratorBeta"
#else
  #define MyAppName "Switch Handover Generator"
  #define MyAppIdGuid "{{A94E68B2-1B35-4F8A-9D27-E8C94B3F7102}"
  #define MyAppInstallFolder "SwitchHandoverGenerator"
#endif
#ifndef MyAppVersion
  #define MyAppVersion "2.2.2"
#endif
#ifndef MyAppNumericVersion
  #define MyAppNumericVersion "2.2.2"
#endif
#ifndef MyAppSourceDir
  #define MyAppSourceDir "dist\win-x64"
#endif
#ifndef MyAppOutputDir
  #define MyAppOutputDir "dist"
#endif
#ifndef MyAppFileVersion
  ; Windows version resources must be numeric; prerelease builds pass e.g. 2.2.0.1.
  #define MyAppFileVersion MyAppNumericVersion + ".0"
#endif
#define MyAppPublisher "Yash Nalawde"
#define MyAppURL "https://github.com/LazyAutomatar/Switch-Handover-Generator"
#define MyAppExeName "SwitchHandover.Desktop.exe"

[Setup]
AppId={#MyAppIdGuid}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}
DefaultDirName={localappdata}\Programs\{#MyAppInstallFolder}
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
VersionInfoVersion={#MyAppFileVersion}
VersionInfoProductVersion={#MyAppFileVersion}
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
