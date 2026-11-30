#define MyAppName "Fluent Clean & Uninstall"
#define MyAppVersion "1.4.0"
#define MyAppPublisher "smold22"
#define MyAppExeName "FCU.exe"
#define PublishDir "..\publish"

[Setup]
AppId={{D9A1C3E7-6F4B-4C8D-9A2E-1B7F5C0D8E64}}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL=https://github.com/smold22/Fluent-Clean-Uninstall
AppSupportURL=https://github.com/smold22/Fluent-Clean-Uninstall/issues
AppUpdatesURL=https://github.com/smold22/Fluent-Clean-Uninstall/releases/latest
DefaultDirName={localappdata}\Programs\FCU
DefaultGroupName={#MyAppName}
UninstallDisplayIcon={app}\{#MyAppExeName}
OutputDir=output
OutputBaseFilename=FCU-Setup-v{#MyAppVersion}
SetupIconFile=..\FCU\Assets\AppIcon.ico
Compression=lzma2/max
SolidCompression=yes
WizardStyle=modern
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
PrivilegesRequired=lowest
DisableProgramGroupPage=yes
AllowNoIcons=yes
CloseApplications=yes
RestartApplications=no

[Languages]
Name: "english"; MessagesFile: "compiler:Default.isl"
Name: "russian"; MessagesFile: "compiler:Languages\Russian.isl"

[CustomMessages]
english.TaskDesktopIcon=Create FCU desktop shortcut
english.TaskGroupDescription=Additional tasks:
english.RunProgram=Run Fluent Clean & Uninstall
russian.TaskDesktopIcon=Создать ярлык FCU на рабочем столе
russian.TaskGroupDescription=Дополнительные задачи:
russian.RunProgram=Запустить Fluent Clean & Uninstall

[Tasks]
Name: "desktopicon"; Description: "{cm:TaskDesktopIcon}"; GroupDescription: "{cm:TaskGroupDescription}"; Flags: unchecked

[Files]
Source: "{#PublishDir}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; IconFilename: "{app}\Assets\AppIcon.ico"
Name: "{autodesktop}\FCU"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon; IconFilename: "{app}\Assets\AppIcon.ico"

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:RunProgram}"; Flags: nowait postinstall skipifsilent
