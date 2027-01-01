; Masthead's installer. Built by build.ps1; needs Inno Setup 6.7 or later.
; It asks nothing, installs for the current user only and doesn't need administrator rights.
; "Test*" defines build a separate copy for trying it out, next to an installed Masthead.

#ifndef Source
  #define Source "..\artifacts\app"
#endif
#ifndef Output
  #define Output "..\artifacts"
#endif
#ifdef Test
  #define Id "Masthead.Test"
  #define Name "Masthead Test"
#else
  #define Id "Masthead"
  #define Name "Masthead"
#endif
#ifndef TestRun
  #define TestRun ""
#endif
#ifndef TestData
  #define TestData ""
#endif
; What a suppressed question of the test copy answers.
#ifndef Answer
  #define Answer "IDNO"
#endif
; The test copy can't write where the temperature service's setup registers itself.
#ifdef Test
  #define SensorRoot "HKCU"
#else
  #define SensorRoot "HKLM64"
#endif
#ifndef Level
  #define Level "lzma2/ultra64"
#endif
#define Version GetVersionNumbersString(Source + "\Masthead.exe")
#define Short Copy(Version, 1, RPos(".", Version) - 1)

[Setup]
AppId={#Id}
AppName={#Name}
AppVersion={#Short}
AppVerName={#Name}
AppPublisher=Ahmet Elçin
AppPublisherURL=https://github.com/ahmetelcin/Masthead
AppSupportURL=https://github.com/ahmetelcin/Masthead/issues
VersionInfoVersion={#Version}
VersionInfoProductTextVersion={#Short}
VersionInfoCopyright=Copyright (c) 2026 Ahmet Elçin
DefaultDirName={autopf}\{#Name}
PrivilegesRequired=lowest
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.22000
OutputDir={#Output}
OutputBaseFilename=Masthead-Setup
SetupIconFile=..\src\Masthead.App\Assets\Masthead.ico
UninstallDisplayIcon={app}\Masthead.exe
Compression={#Level}
SolidCompression=yes
WizardStyle=modern dynamic
WizardSmallImageFile=..\docs\logo.png
WizardSmallImageFileDynamicDark=..\docs\logo.png
ShowLanguageDialog=no
DisableWelcomePage=yes
DisableDirPage=yes
DisableProgramGroupPage=yes
DisableReadyPage=yes
DisableFinishedPage=yes
; The island is closed below, so that it saves its settings first.
CloseApplications=no

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"
Name: "tr"; MessagesFile: "compiler:Languages\Turkish.isl"

[CustomMessages]
en.StillOpen=Masthead couldn't be closed. Close it from the tray icon, then try again.
tr.StillOpen=Masthead kapatılamadı. Tray simgesinden kapatıp yeniden dene.
en.Newer=A newer version of Masthead (%1) is already installed.%n%nDo you want to go back to %2? Some of your settings may be lost.
tr.Newer=Masthead'in daha yeni bir sürümü (%1) zaten kurulu.%n%n%2 sürümüne dönmek istiyor musun? Bazı ayarların kaybolabilir.
en.DeleteData=Do you also want to delete your settings and plugins?%n%nIf you choose No, they're still there when you install Masthead again.
tr.DeleteData=Ayarların ve eklentilerin de silinsin mi?%n%nHayır dersen Masthead'i yeniden kurduğunda yerinde olurlar.
en.RemoveSensor=Do you also want to remove Masthead Sensor, the service that reads the processor's temperature?%n%nOnly Masthead uses it. Windows will ask for administrator approval.
tr.RemoveSensor=İşlemci sıcaklığını okuyan Masthead Sensor hizmeti de kaldırılsın mı?%n%nOnu yalnızca Masthead kullanır. Windows yönetici onayı ister.
en.RemoveKeys=Do you also want to remove Masthead Keys, the helper for shortcuts in administrator games?%n%nOnly Masthead uses it. Windows will ask for administrator approval.
tr.RemoveKeys=Yönetici oyunlarda kısayolları dinleyen Masthead Keys yardımcısı da kaldırılsın mı?%n%nOnu yalnızca Masthead kullanır. Windows yönetici onayı ister.

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs
Source: "..\LICENSE"; DestDir: "{app}"; DestName: "LICENSE.txt"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#Name}"; Filename: "{app}\Masthead.exe"

[Run]
Filename: "{app}\Masthead.exe"; Parameters: "{#TestRun}"; Flags: nowait; Check: ShouldStart

[Code]
const
  EVENT_MODIFY_STATE = 2;
  BM_CLICK = $F5;

var
  Installed, WasInstalled: Boolean;

function OpenEvent(Access: LongWord; Inherit: BOOL; Name: String): THandle;
  external 'OpenEventW@kernel32.dll stdcall';
function SetEvent(Event: THandle): BOOL;
  external 'SetEvent@kernel32.dll stdcall';
function CloseHandle(Handle: THandle): BOOL;
  external 'CloseHandle@kernel32.dll stdcall';

function ShouldStart: Boolean;
var
  I: Integer;
begin
  Result := True;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), '/NOSTART') = 0 then
      Result := False;
end;

{ The mutex is held until the island's process ends. }
function CloseIsland: Boolean;
var
  Event: THandle;
  I: Integer;
begin
  Event := OpenEvent(EVENT_MODIFY_STATE, False, 'Local\{#Id}.Quit');
  if Event <> 0 then begin
    SetEvent(Event);
    CloseHandle(Event);
  end;
  I := 0;
  while CheckForMutexes('Local\{#Id}') and (I < 150) do begin
    Sleep(100);
    I := I + 1;
  end;
  Result := not CheckForMutexes('Local\{#Id}');
  if Result and (I > 0) then
    Sleep(300);
end;

{ An old installer that was still in the downloads folder must not replace a newer version unnoticed. }
function InitializeSetup: Boolean;
var
  Folder, Shown: String;
  Own, Found: Int64;
begin
  Result := True;
  if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{#Id}_is1', 'InstallLocation', Folder)
    and GetPackedVersion(AddBackslash(Folder) + 'Masthead.exe', Found) and StrToVersion('{#Version}', Own) and (ComparePackedVersion(Found, Own) > 0) then begin
    Shown := VersionToStr(Found);
    { 1.0.4.0 is written as 1.0.4 }
    if Copy(Shown, Length(Shown) - 1, 2) = '.0' then
      Shown := Copy(Shown, 1, Length(Shown) - 2);
    Result := SuppressibleMsgBox(FmtMessage(CustomMessage('Newer'), [Shown, '{#Short}']), mbConfirmation, MB_YESNO or MB_DEFBUTTON2, {#Answer}) = IDYES;
  end;
end;

function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  WasInstalled := FileExists(ExpandConstant('{app}\Masthead.exe'));
  if not CloseIsland then
    Result := CustomMessage('StillOpen');
end;

{ Inno Setup shows this page even when it's disabled and there's no page before it. Nothing is asked, so go on. }
procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID = wpReady) and not WizardSilent then
    PostMessage(WizardForm.NextButton.Handle, BM_CLICK, 0, 0);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  if CurStep = ssPostInstall then
    Installed := True;
end;

{ If an update can't be installed, the version that was closed for it opens again. }
procedure DeinitializeSetup;
var
  Code: Integer;
begin
  if WasInstalled and not Installed and ShouldStart then
    Exec(ExpandConstant('{app}\Masthead.exe'), '{#TestRun}', '', SW_SHOWNORMAL, ewNoWait, Code);
end;

{ The temperature service and the key helper are programs of their own; without Masthead they would only be left behind. }
procedure RemoveProgram(Id, Question: String);
var
  Folder: String;
  Code: Integer;
begin
  if not RegQueryStringValue({#SensorRoot}, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\' + Id, 'InstallLocation', Folder) then
    Exit;
  if SuppressibleMsgBox(CustomMessage(Question), mbConfirmation, MB_YESNO, {#Answer}) = IDYES then
    ShellExec('', AddBackslash(Folder) + Id + '.exe', 'uninstall', '', SW_SHOWNORMAL, ewWaitUntilTerminated, Code);
end;

function InitializeUninstall: Boolean;
begin
  Result := CloseIsland;
  if not Result then
    SuppressibleMsgBox(CustomMessage('StillOpen'), mbError, MB_OK, IDOK);
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Code: Integer;
  Data: String;
begin
  if CurUninstallStep <> usUninstall then
    Exit;
  { Puts back the Windows sounds, windows and microphones the island changed. }
  Exec(ExpandConstant('{app}\Masthead.exe'), '--reset-windows {#TestData}', '', SW_HIDE, ewWaitUntilTerminated, Code);
#ifdef Test
  Data := '{#TestData}';
#else
  Data := ExpandConstant('{localappdata}\Masthead');
#endif
  if DirExists(Data) and (SuppressibleMsgBox(CustomMessage('DeleteData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2, {#Answer}) = IDYES) then
    DelTree(Data, True, True, True);
  RemoveProgram('MastheadSensor', 'RemoveSensor');
  RemoveProgram('MastheadKeys', 'RemoveKeys');
end;
