; Inno Setup script for the Windows installer. Built by scripts/package.sh:
;   ISCC.exe /DMyVersion=2.0.0 /DSourceExe=<path to ChristmasTree.exe> /DOutputDir=<dist> ChristmasTree.iss
#ifndef MyVersion
  #define MyVersion "2.0.0"
#endif

[Setup]
AppId={{6F3E2B1C-7A4D-4C1E-9B2A-5D8E0C3F7A61}
AppName=Desktop Christmas Tree
AppVersion={#MyVersion}
AppVerName=Desktop Christmas Tree {#MyVersion}
AppPublisher=Z098
AppPublisherURL=https://github.com/Z098/Christmas-Tree-App
AppSupportURL=https://github.com/Z098/Christmas-Tree-App/issues
; Per-user install: no administrator rights needed
PrivilegesRequired=lowest
DefaultDirName={localappdata}\Programs\Desktop Christmas Tree
DefaultGroupName=Desktop Christmas Tree
DisableProgramGroupPage=yes
OutputDir={#OutputDir}
OutputBaseFilename=ChristmasTree-v{#MyVersion}-windows-x64-setup
SetupIconFile=..\..\src\Assets\tree.ico
UninstallDisplayIcon={app}\ChristmasTree.exe
UninstallDisplayName=Desktop Christmas Tree
LicenseFile=..\..\LICENSE
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0
CloseApplications=yes
RestartApplications=no

[Tasks]
Name: "desktopicon"; Description: "Create a &desktop shortcut"; GroupDescription: "Shortcuts:"; Flags: unchecked
Name: "autostart"; Description: "Start the tree when I sign in to Windows"; GroupDescription: "Startup:"

[Files]
Source: "{#SourceExe}"; DestDir: "{app}"; DestName: "ChristmasTree.exe"; Flags: ignoreversion
Source: "..\..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"

[Icons]
Name: "{autoprograms}\Desktop Christmas Tree"; Filename: "{app}\ChristmasTree.exe"
Name: "{autodesktop}\Desktop Christmas Tree"; Filename: "{app}\ChristmasTree.exe"; Tasks: desktopicon

[Registry]
; Same value the app's own "Start with Windows" option uses, so the menu stays in sync.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "DesktopChristmasTree"; ValueData: """{app}\ChristmasTree.exe"""; Tasks: autostart; Flags: uninsdeletevalue
; Remove it on uninstall even if it was turned on later from inside the app.
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueName: "DesktopChristmasTree"; Flags: uninsdeletevalue dontcreatekey

[Run]
Filename: "{app}\ChristmasTree.exe"; Description: "Start the Christmas tree now"; Flags: nowait postinstall skipifsilent

[UninstallRun]
Filename: "{sys}\taskkill.exe"; Parameters: "/f /im ChristmasTree.exe"; Flags: runhidden; RunOnceId: "StopTree"
