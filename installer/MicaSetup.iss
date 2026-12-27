#ifndef AppVersion
  #define AppVersion "0.3.0"
#endif

[Setup]
AppId={{8E74A2C1-43D9-4E58-B7E2-91F5A8D60A21}
AppName=Mica
AppVersion={#AppVersion}
AppPublisher=Miraç Duran (Ohualtex)
AppPublisherURL=https://github.com/Ohualtex/Mica
AppSupportURL=https://github.com/Ohualtex/Mica
DefaultDirName={localappdata}\Programs\Mica
DefaultGroupName=Mica
AllowNoIcons=yes
PrivilegesRequired=lowest
OutputDir=..\artifacts
OutputBaseFilename=Mica-v{#AppVersion}-Setup
SetupIconFile=..\src\Mica.WinForms\Assets\mica.ico
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "turkish"; MessagesFile: "compiler:Languages\Turkish.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "..\publish\win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\Mica"; Filename: "{app}\Mica.WinForms.exe"; IconFilename: "{app}\Assets\mica.ico"
Name: "{group}\{cm:UninstallProgram,Mica}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\Mica"; Filename: "{app}\Mica.WinForms.exe"; IconFilename: "{app}\Assets\mica.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\Mica.WinForms.exe"; Description: "{cm:LaunchProgram,Mica}"; Flags: nowait postinstall skipifsilent
