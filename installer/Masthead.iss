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
en.DeleteData=Do you also want to delete your settings and plugins?%n%nIf you choose No, they're still there when you install Masthead again.
tr.DeleteData=Ayarların ve eklentilerin de silinsin mi?%n%nHayır dersen Masthead'i yeniden kurduğunda yerinde olurlar.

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
  if DirExists(Data) and (SuppressibleMsgBox(CustomMessage('DeleteData'), mbConfirmation, MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES) then
    DelTree(Data, True, True, True);
end;
