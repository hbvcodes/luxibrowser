#define LuxiVersion "0.1.10"

[Setup]
AppId={{E076C3AC-93E2-4DE7-8DA3-8FE16E9009FA}
AppName=Luxi Browser
AppPublisher=Luxi
AppVersion={#LuxiVersion}-beta
AppVerName=Luxi Beta {#LuxiVersion}
VersionInfoVersion={#LuxiVersion}
VersionInfoDescription=Luxi Browser Setup
VersionInfoProductName=Luxi Browser
VersionInfoOriginalFileName=luxibrowsersetup.exe
DefaultDirName={localappdata}\Programs\Luxi Browser
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
MinVersion=10.0.19041
DisableProgramGroupPage=yes
OutputDir=..\dist
OutputBaseFilename=luxibrowsersetup
SetupIconFile=..\Assets\Luxi.ico
UninstallDisplayIcon={app}\LuxiBrowser.exe
CloseApplications=yes
AppMutex=LuxiBrowser.Running.E076C3AC
ChangesAssociations=yes
Compression=lzma2
SolidCompression=yes
WizardStyle=modern dark includetitlebar
WizardImageFile=LuxiWizardSide.png
WizardSmallImageFile=LuxiWizardHeader.png

[Tasks]
Name: "desktopicon"; Description: "Create a desktop shortcut"; Flags: unchecked

[Files]
Source: "..\dist\publish\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\Assets\Luxi.ico"; DestDir: "{app}"; DestName: "Luxi-Taskbar.ico"; Flags: ignoreversion

[Icons]
Name: "{userprograms}\Luxi Browser"; Filename: "{app}\LuxiBrowser.exe"; IconFilename: "{app}\Luxi-Taskbar.ico"
Name: "{userdesktop}\Luxi Browser"; Filename: "{app}\LuxiBrowser.exe"; IconFilename: "{app}\Luxi-Taskbar.ico"; Tasks: desktopicon

[Registry]
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\LuxiBrowser"; ValueType: string; ValueName: ""; ValueData: "Luxi Browser"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\LuxiBrowser\DefaultIcon"; ValueType: string; ValueData: """{app}\LuxiBrowser.exe"",0"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\LuxiBrowser\shell\open\command"; ValueType: string; ValueData: """{app}\LuxiBrowser.exe"""
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\LuxiBrowser\Capabilities"; ValueType: string; ValueName: "ApplicationName"; ValueData: "Luxi Browser"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\LuxiBrowser\Capabilities"; ValueType: string; ValueName: "ApplicationDescription"; ValueData: "Browse websites and open HTML documents with Luxi."
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\LuxiBrowser\Capabilities"; ValueType: string; ValueName: "ApplicationIcon"; ValueData: """{app}\LuxiBrowser.exe"",0"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\LuxiBrowser\Capabilities\Startmenu"; ValueType: string; ValueName: "StartMenuInternet"; ValueData: "LuxiBrowser"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\LuxiBrowser\Capabilities\URLAssociations"; ValueType: string; ValueName: "http"; ValueData: "LuxiBrowserHTML"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\LuxiBrowser\Capabilities\URLAssociations"; ValueType: string; ValueName: "https"; ValueData: "LuxiBrowserHTML"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\LuxiBrowser\Capabilities\FileAssociations"; ValueType: string; ValueName: ".htm"; ValueData: "LuxiBrowserHTML"
Root: HKCU; Subkey: "Software\Clients\StartMenuInternet\LuxiBrowser\Capabilities\FileAssociations"; ValueType: string; ValueName: ".html"; ValueData: "LuxiBrowserHTML"
Root: HKCU; Subkey: "Software\Classes\LuxiBrowserHTML"; ValueType: string; ValueData: "Luxi HTML Document"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\LuxiBrowserHTML"; ValueType: string; ValueName: "URL Protocol"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\LuxiBrowserHTML\Application"; ValueType: string; ValueName: "ApplicationName"; ValueData: "Luxi Browser"
Root: HKCU; Subkey: "Software\Classes\LuxiBrowserHTML\Application"; ValueType: string; ValueName: "ApplicationIcon"; ValueData: """{app}\LuxiBrowser.exe"",0"
Root: HKCU; Subkey: "Software\Classes\LuxiBrowserHTML\DefaultIcon"; ValueType: string; ValueData: """{app}\LuxiBrowser.exe"",0"
Root: HKCU; Subkey: "Software\Classes\LuxiBrowserHTML\shell\open\command"; ValueType: string; ValueData: """{app}\LuxiBrowser.exe"" ""%1"""
Root: HKCU; Subkey: "Software\RegisteredApplications"; ValueType: string; ValueName: "Luxi Browser"; ValueData: "Software\Clients\StartMenuInternet\LuxiBrowser\Capabilities"; Flags: uninsdeletevalue

[Run]
Filename: "{app}\LuxiBrowser.exe"; Description: "Launch Luxi Browser"; Flags: nowait postinstall skipifsilent

[Code]
const
  RuntimeKey = 'Software\Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}';

var
  RemoveLocalData: Boolean;

function RemoveDataDirectory(const DataPath: String): Boolean;
begin
  Result := not DirExists(DataPath) or DelTree(DataPath, True, True, True);
  if not Result then Log('Could not fully remove Luxi data directory: ' + DataPath);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  ProfileRemoved, PrivateRemoved: Boolean;
begin
  if CurUninstallStep = usUninstall then
    RemoveLocalData := not UninstallSilent and
      (SuppressibleMsgBox(
        'Also permanently remove all local Luxi Browser data?' + #13#10 + #13#10 +
        'This removes profiles, bookmarks, history, extensions, saved sign-ins, cookies, settings and cache. ' +
        'Files saved outside Luxi''s data folder are kept.',
        mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES)
  else if (CurUninstallStep = usPostUninstall) and RemoveLocalData then
  begin
    ProfileRemoved := RemoveDataDirectory(ExpandConstant('{localappdata}\Luxi Browser'));
    PrivateRemoved := RemoveDataDirectory(ExpandConstant('{localappdata}\Temp\LuxiPrivate'));
    if not (ProfileRemoved and PrivateRemoved) then
      SuppressibleMsgBox('Some Luxi Browser data could not be removed. See the uninstall log for details.',
        mbError, MB_OK, IDOK);
  end;
end;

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
  Result := 'Luxi needs the WebView2 Runtime.';
  if not WizardSilent then
    if MsgBox(Result + #13#10 + 'Open the Microsoft download page?', mbConfirmation, MB_YESNO) = IDYES then
      ShellExec('open', 'https://developer.microsoft.com/microsoft-edge/webview2/', '', '',
        SW_SHOWNORMAL, ewNoWait, ExitCode);
end;
