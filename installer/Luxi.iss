#define LuxiVersion "1.0.1"

[Setup]
AppId={{E076C3AC-93E2-4DE7-8DA3-8FE16E9009FA}
AppName=Luxi Browser
AppVersion={#LuxiVersion}
AppVerName=Luxi Browser {#LuxiVersion}
VersionInfoVersion=1.0.1.0
DefaultDirName={localappdata}\Programs\Luxi Browser
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
MinVersion=10.0.19041
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=setup
SetupIconFile=..\Assets\Luxi.ico
UninstallDisplayIcon={app}\LuxiBrowser.exe
CloseApplications=yes
Compression=lzma2
SolidCompression=yes
WizardStyle=modern

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "..\dist\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\Assets\Luxi.ico"; DestDir: "{app}"; DestName: "Luxi-Taskbar.ico"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Luxi Browser"; Filename: "{app}\LuxiBrowser.exe"; IconFilename: "{app}\Luxi-Taskbar.ico"
Name: "{userdesktop}\Luxi Browser"; Filename: "{app}\LuxiBrowser.exe"; IconFilename: "{app}\Luxi-Taskbar.ico"; Tasks: desktopicon

[Run]
Filename: "{app}\LuxiBrowser.exe"; Description: "Launch Luxi Browser"; Flags: nowait postinstall skipifsilent

[Code]
const
  RuntimeKey = 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';

function RuntimeAtRoot(Root: Integer): Boolean;
var
  Version: String;
begin
  Result := RegQueryStringValue(Root, RuntimeKey, 'pv', Version) and
    (Trim(Version) <> '') and (Version <> '0.0.0.0');
end;

function HasRuntime: Boolean;
begin
  Result := RuntimeAtRoot(HKLM32) or RuntimeAtRoot(HKCU32);
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  ExitCode: Integer;
begin
  Result := '';
  if HasRuntime then Exit;
  Result := 'Install the Microsoft Edge WebView2 Evergreen Runtime and run Luxi Browser setup again.';
  if not WizardSilent then
    if MsgBox(Result + #13#10 + #13#10 + 'Open the official Microsoft download page?', mbConfirmation, MB_YESNO) = IDYES then
      ShellExec('open', 'https://developer.microsoft.com/microsoft-edge/webview2/', '', '',
        SW_SHOWNORMAL, ewNoWait, ExitCode);
end;
