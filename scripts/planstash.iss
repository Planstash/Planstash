#ifndef Version
  #error Pass /DVersion=x.y.z
#endif

[Setup]
AppId={{6F1B8C3E-8C5A-4C0E-9E0B-2F6C1B7D4A51}
AppName=Planstash
AppVersion={#Version}
AppPublisher=Planstash
AppPublisherURL=https://github.com/Planstash/Planstash
DefaultDirName={autopf}\Planstash
DisableProgramGroupPage=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
LicenseFile=..\LICENSE
SetupIconFile=..\src\Planstash.Desktop\Assets\planstash.ico
UninstallDisplayIcon={app}\PlanstashDesktop.exe
OutputDir=..
OutputBaseFilename=Planstash-v{#Version}-win-x64-setup
Compression=lzma2
SolidCompression=yes
WizardStyle=modern
ChangesEnvironment=yes

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked
Name: "addtopath"; Description: "Add the planstash command to PATH"

[Files]
Source: "..\out\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Planstash"; Flags: dontcreatekey uninsdeletevalue
; planstash://plan/PL-<n> links open the app.
Root: HKCU; Subkey: "Software\Classes\planstash"; ValueType: string; ValueData: "URL:Planstash"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\planstash"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\planstash\DefaultIcon"; ValueType: string; ValueData: "{app}\PlanstashDesktop.exe,0"
Root: HKCU; Subkey: "Software\Classes\planstash\shell\open\command"; ValueType: string; ValueData: """{app}\PlanstashDesktop.exe"" ""%1"""

[Icons]
Name: "{autoprograms}\Planstash"; Filename: "{app}\PlanstashDesktop.exe"
Name: "{autodesktop}\Planstash"; Filename: "{app}\PlanstashDesktop.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\PlanstashDesktop.exe"; Description: "{cm:LaunchProgram,Planstash}"; Flags: nowait postinstall skipifsilent

[Code]
procedure CurStepChanged(CurStep: TSetupStep);
var
  Paths, Folder: string;
begin
  if (CurStep <> ssPostInstall) or not WizardIsTaskSelected('addtopath') then
    exit;
  if not RegQueryStringValue(HKCU, 'Environment', 'Path', Paths) then
    Paths := '';
  Folder := ExpandConstant('{app}');
  if Pos(';' + Uppercase(Folder) + ';', ';' + Uppercase(Paths) + ';') > 0 then
    exit;
  if (Paths <> '') and (Paths[Length(Paths)] <> ';') then
    Paths := Paths + ';';
  RegWriteExpandStringValue(HKCU, 'Environment', 'Path', Paths + Folder);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Paths, Folder: string;
  Found: Integer;
begin
  if (CurUninstallStep <> usPostUninstall) or not RegQueryStringValue(HKCU, 'Environment', 'Path', Paths) then
    exit;
  Folder := ExpandConstant('{app}');
  Paths := ';' + Paths + ';';
  Found := Pos(';' + Uppercase(Folder) + ';', Uppercase(Paths));
  if Found = 0 then
    exit;
  Delete(Paths, Found, Length(Folder) + 1);
  RegWriteExpandStringValue(HKCU, 'Environment', 'Path', Copy(Paths, 2, Length(Paths) - 2));
end;
