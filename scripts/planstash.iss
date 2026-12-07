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

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "..\out\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\Planstash"; Filename: "{app}\PlanstashDesktop.exe"
Name: "{autodesktop}\Planstash"; Filename: "{app}\PlanstashDesktop.exe"; Tasks: desktopicon

[Run]
Filename: "{app}\PlanstashDesktop.exe"; Description: "{cm:LaunchProgram,Planstash}"; Flags: nowait postinstall skipifsilent
