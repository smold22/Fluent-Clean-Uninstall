; Inno Setup script for FluentCleaner 26.11.123 (self-contained WinUI 3, x64).
; Build with: ISCC.exe installer\FluentCleaner.iss
#define AppName "FluentCleaner"
#define AppVersion "26.11.123"
#define AppPublisher "smold22"
#define AppExeName "FCleaner.exe"
#define SourcePath "E:\FluentCleaner\FluentCleaner\bin\x64\Release\net10.0-windows10.0.19041.0\win-x64"
#define OutputPath "E:\FluentCleaner\installer\output"

[Setup]
AppId={{B3B21F00-5001-4BCD-A076-059A6050C2C2}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher={#AppPublisher}
AppPublisherURL=https://github.com/smold22/FluentCleaner
AppSupportURL=https://github.com/smold22/FluentCleaner/issues
AppUpdatesURL=https://github.com/smold22/FluentCleaner/releases
DefaultDirName={autopf}\{#AppName}
DefaultGroupName={#AppName}
AllowNoIcons=yes
LicenseFile=E:\FluentCleaner\LICENSE
OutputDir={#OutputPath}
OutputBaseFilename=FluentCleaner-Setup-v{#AppVersion}
SetupIconFile=E:\FluentCleaner\FluentCleaner\Assets\AppIcon.ico
UninstallDisplayIcon={app}\{#AppExeName}
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesAllowed=x64os
ArchitecturesInstallIn64BitMode=x64os
CloseApplications=force
RestartApplications=no

[Languages]
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourcePath}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#AppName}"; Filename: "{app}\{#AppExeName}"
Name: "{group}\{cm:UninstallProgram,{#AppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExeName}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExeName}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent
