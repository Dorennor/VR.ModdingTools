; Universal Backup Tool - Inno Setup script.
; Built by installer\Build-Installer.ps1:  ISCC /DAppVersion=X.Y.Z /DSourceExe=<portable exe> /DOutputDir=<folder> UniversalBackupTool.iss
;
; The app is portable: settings.json, profiles.json, Snapshots, Logs and the other data live next to the .exe. So setup
; installs per user (no admin) into a folder the user can write to, and uninstall removes only the .exe and the
; shortcuts: the data stays, and a reinstall into the same folder finds it again.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceExe
  #define SourceExe "..\UniversalBackupTool.UI\bin\Publish\Portable\UniversalBackupTool.UI.exe"
#endif
#ifndef OutputDir
  #define OutputDir "..\dist"
#endif
#define AppName "Universal Backup Tool"
#define AppExe "UniversalBackupTool.UI.exe"

[Setup]
AppId={{7F35E57A-4008-4D17-A862-82D17E4B4423}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Dorennor
VersionInfoVersion={#AppVersion}.0
DefaultDirName={code:GetDefaultDir}
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
OutputDir={#OutputDir}
OutputBaseFilename=UniversalBackupToolSetup-{#AppVersion}
SetupIconFile=..\UniversalBackupTool.UI\Assets\AppIcon.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ShowLanguageDialog=auto
SetupLogging=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "ukrainian"; MessagesFile: "compiler:Languages\Ukrainian.isl"

[CustomMessages]
english.LaunchApp=Launch {#AppName}
ukrainian.LaunchApp=Запустити {#AppName}
english.DataNote=Settings, profiles and vanilla snapshots are kept next to the program, in this folder, and uninstalling leaves them there. To bring back data from another installation, use Settings > Import... in the app.
ukrainian.DataNote=Налаштування, профілі та ванільні знімки зберігаються поруч із програмою, у цій теці, і видалення програми їх не чіпає. Щоб повернути дані з іншої інсталяції, скористайтеся Settings > Import... у застосунку.

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; DestName: "{#AppExe}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; WorkingDir: "{app}"; Description: "{cm:LaunchApp}"; Flags: postinstall nowait skipifsilent

[Code]
{ The app writes its data next to the .exe, so the default folder must be writable without admin rights. }
function GetDefaultDir(Param: String): String;
begin
  if DirExists('D:\Programs') then
    Result := 'D:\Programs\{#AppName}'
  else
    Result := ExpandConstant('{localappdata}\Programs\{#AppName}');
end;

procedure CurPageChanged(CurPageID: Integer);
begin
  if CurPageID = wpFinished then
    WizardForm.FinishedLabel.Caption := WizardForm.FinishedLabel.Caption + #13#10#13#10 + CustomMessage('DataNote');
end;
