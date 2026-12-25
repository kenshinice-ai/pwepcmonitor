; PWE PC MONITOR - the Windows x64 installer. Inno Setup 6.5 or later.
; Compile it with scripts\build-installer.ps1, which passes:
;   Payload     the published folder (artifacts\win-x64)
;   OutputDir   where the installer goes
;   OutputName  its file name, without .exe
; The version comes from PwePcMonitor.exe, so the two cannot differ.
;
; /DTestCopy makes a second, separate product that installs for the current account without a UAC
; prompt. It exists to test install, upgrade and uninstall, and is never published.

#if !Defined(Payload) || !Defined(OutputDir) || !Defined(OutputName)
  #error Compile with scripts\build-installer.ps1
#endif
#define AppExe "PwePcMonitor.exe"
#define Version GetStringFileInfo(AddBackslash(Payload) + AppExe, "ProductVersion")
#if Version == ""
  #error PwePcMonitor.exe has no product version
#endif
#ifdef TestVersion
  #undef Version
  #define Version TestVersion
#endif
#ifdef TestCopy
  #define Name "PWE PC MONITOR (installer test)"
  #define Id "{{0D4B7C52-9A0E-4C0B-8B7E-6E1F5C2A9D10}"
#else
  #define Name "PWE PC MONITOR"
  #define Id "{{6F0E3B8A-2C47-4D5B-9E1C-7A54D2B1C9E3}"
#endif

[Setup]
; The AppId ties upgrades and the uninstall entry together. Never change it.
AppId={#Id}
AppName={#Name}
AppVersion={#Version}
AppVerName={#Name} {#Version}
AppPublisher=PWE Group Pty Ltd
AppPublisherURL=https://github.com/kenshinice-ai/pwepcmonitor
AppSupportURL=https://github.com/kenshinice-ai/pwepcmonitor/issues
AppUpdatesURL=https://github.com/kenshinice-ai/pwepcmonitor/releases
VersionInfoVersion={#Version}
VersionInfoProductName={#Name}
VersionInfoProductVersion={#Version}
VersionInfoDescription={#Name} Setup
DefaultDirName={autopf}\{#Name}
DisableDirPage=yes
DisableProgramGroupPage=yes
; Program Files, because "Restart with sensor access" runs this program as administrator: a folder
; that any program of the person can write to would let them swap what gets elevated.
#ifdef TestCopy
PrivilegesRequired=lowest
#else
PrivilegesRequired=admin
#endif
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041
; [Code] asks the running copy to quit first; this only catches what is left.
CloseApplications=yes
RestartApplications=no
SetupLogging=yes
WizardStyle=modern
SetupIconFile=..\src\Pwe.PcMonitor\Resources\AppIcon.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#Name}
ShowLanguageDialog=no
OutputDir={#OutputDir}
OutputBaseFilename={#OutputName}
Compression=lzma2/max
SolidCompression=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
#if FileExists(CompilerPath + "Languages\ChineseSimplified.isl")
  #define Chinese
Name: "zh"; MessagesFile: "compiler:Languages\ChineseSimplified.isl"
#endif

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; Flags: unchecked

[Files]
Source: "{#Payload}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs

[Icons]
Name: "{autoprograms}\{#Name}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#Name}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
; As the person, not as the administrator who approved Setup.
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#Name}}"; Flags: postinstall nowait skipifsilent runasoriginaluser

[CustomMessages]
en.QuitFirst=PWE PC MONITOR is still running. Right-click its icon in the notification area, choose Quit PWE PC MONITOR, then click OK.
en.StillRunning=PWE PC MONITOR is still running, so nothing was changed. Quit it and run Setup again.
#ifdef Chinese
zh.QuitFirst=PWE PC MONITOR 还在运行。请在任务栏右下角它的图标上点右键，选“Quit PWE PC MONITOR”，再点“确定”。
zh.StillRunning=PWE PC MONITOR 还在运行，所以什么都没有改动。请退出它，再运行一次安装程序。
#endif

[Code]
const
  EventModifyState = $0002;
  QuitEvent = 'Local\PWE.PcMonitor.Quit';   (* Services\AppInstance.cs *)
  RunEntry = 'PWE PC MONITOR';              (* Services\StartupService.cs *)

function OpenEvent(Access: LongWord; Inherit: Integer; Name: String): LongWord;
  external 'OpenEventW@kernel32.dll stdcall';
function SetEvent(Handle: LongWord): Integer;
  external 'SetEvent@kernel32.dll stdcall';
function CloseHandle(Handle: LongWord): Integer;
  external 'CloseHandle@kernel32.dll stdcall';

procedure AskToQuit();
var
  Handle: LongWord;
begin
  Handle := OpenEvent(EventModifyState, 0, QuitEvent);
  if Handle = 0 then Exit;
  Log('asked the running copy to quit');
  SetEvent(Handle);
  CloseHandle(Handle);
end;

(* Copies of the program that run now. OnlyOurs: only the one in the install folder, which is the one
  that holds files Setup replaces. A copy from an extracted zip holds nothing, but would leave two
  icons in the notification area. *)
function RunningCopies(OnlyOurs: Boolean): Integer;
var
  Locator, Service, Found, Item: Variant;
  Path: String;
  I: Integer;
begin
  Result := 0;
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Service := Locator.ConnectServer('.', 'root\cimv2');
    Found := Service.ExecQuery('SELECT ExecutablePath FROM Win32_Process WHERE Name = "{#AppExe}"');
    for I := 0 to Found.Count - 1 do
    begin
      Path := '';
      Item := Found.ItemIndex(I);
      if not VarIsNull(Item.ExecutablePath) then
        Path := Item.ExecutablePath;
      if not OnlyOurs or (CompareText(Path, ExpandConstant('{app}\{#AppExe}')) = 0) then
        Result := Result + 1;
    end;
  except
    Log('could not list running programs: ' + GetExceptionMessage);
  end;
end;

(* The monitor finishes its current sample before it leaves, and the first one can take seconds. *)
function QuitAndWait(OnlyOurs: Boolean): Boolean;
var
  Tries: Integer;
begin
  Result := RunningCopies(OnlyOurs) = 0;
  if Result then Exit;
  AskToQuit();
  for Tries := 1 to 50 do
  begin
    Sleep(500);
    Result := RunningCopies(OnlyOurs) = 0;
    if Result then Exit;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Quiet: Boolean;
begin
  Result := '';
#ifdef TestCopy
  Quiet := True;
#else
  Quiet := WizardSilent;
#endif
  while not QuitAndWait(Quiet) do
    if Quiet or (MsgBox(CustomMessage('QuitFirst'), mbInformation, MB_OKCANCEL) <> IDOK) then
    begin
      Result := CustomMessage('StillRunning');
      Exit;
    end;
end;

function InitializeUninstall(): Boolean;
begin
  Result := True;
  while Result and not QuitAndWait(True) do
    Result := not UninstallSilent and (MsgBox(CustomMessage('QuitFirst'), mbInformation, MB_OKCANCEL) = IDOK);
end;

(* "Launch at Login" is an entry the app writes for the person, so no file list knows it. The
  uninstaller may run as another account: look at everybody signed in, and take away only an entry
  that starts the copy being removed. What Task Manager remembers about it goes too. *)
procedure RemoveLoginEntries();
var
  Accounts: TArrayOfString;
  Key, Entry: String;
  I: Integer;
begin
  if not RegGetSubkeyNames(HKEY_USERS, '', Accounts) then Exit;
  for I := 0 to GetArrayLength(Accounts) - 1 do
  begin
    Key := Accounts[I] + '\Software\Microsoft\Windows\CurrentVersion\';
    if RegQueryStringValue(HKEY_USERS, Key + 'Run', RunEntry, Entry) and
       (Pos(Lowercase('"' + ExpandConstant('{app}\{#AppExe}') + '"'), Lowercase(Entry)) = 1) then
    begin
      Log('removed Launch at Login for ' + Accounts[I]);
      RegDeleteValue(HKEY_USERS, Key + 'Run', RunEntry);
      RegDeleteValue(HKEY_USERS, Key + 'Explorer\StartupApproved\Run', RunEntry);
    end;
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then RemoveLoginEntries();
end;
