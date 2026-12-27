; The installer of OpalShell, for Inno Setup. "dev.ps1 publish" compiles it and gives it Version, Source, the pictures Small and Large, and Terms, the start of the names of the texts to accept.
; It installs for the current user only and never asks for administrator rights.

; "dev.ps1 publish -TestData" makes one with its own name and settings folder, to try it without touching the real OpalShell.
#ifdef Test
  #define Name "OpalShell Test"
  #define Id "OpalShell.Test"
#else
  #define Name "OpalShell"
  #define Id "OpalShell"
#endif

[Setup]
; Never change AppId: it is how a newer version finds the older one.
AppId={#Id}
AppName={#Name}
AppVersion={#Version}
AppVerName={#Name} {#Version}
AppPublisher=OpalShell contributors
AppCopyright=Copyright (c) 2026 OpalShell contributors
VersionInfoVersion={#Version}
PrivilegesRequired=lowest
MinVersion=10.0.22000
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
DefaultDirName={localappdata}\Programs\{#Name}
DisableDirPage=yes
DisableProgramGroupPage=yes
; It asks a running OpalShell to quit by itself, see PrepareToInstall.
CloseApplications=no
; Stopping halfway through an update would leave a mixture of two versions.
AllowCancelDuringInstall=no
ShowLanguageDialog=auto
WizardStyle=modern dynamic
WizardImageFile={#Large}
WizardSmallImageFile={#Small}
SetupIconFile=..\logo\opalshell.ico
UninstallDisplayIcon={app}\OpalShell.exe
UninstallDisplayName={#Name}
Compression=lzma2/max
SolidCompression=yes

[Languages]
Name: "en"; MessagesFile: "compiler:Default.isl"; LicenseFile: "{#Terms}-en.txt"
Name: "es"; MessagesFile: "compiler:Languages\Spanish.isl"; LicenseFile: "{#Terms}-es.txt"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl"; LicenseFile: "{#Terms}-fr.txt"

[CustomMessages]
StillOpen=OpalShell is still open. Right-click the Dock, choose Quit OpalShell, then try again.
es.StillOpen=OpalShell sigue abierto. Haz clic derecho en el Dock, elige Salir de OpalShell e inténtalo de nuevo.
fr.StillOpen=OpalShell est encore ouvert. Faites un clic droit sur le Dock, choisissez Quitter OpalShell, puis réessayez.
KeepSettings=Do you want to keep your OpalShell settings?%n%nThey include your pinned apps, and any themes, icon packs and translations you added. Choose Yes if you may install OpalShell again. No deletes them for good.
es.KeepSettings=¿Quieres conservar tu configuración de OpalShell?%n%nIncluye tus aplicaciones ancladas y los temas, paquetes de iconos y traducciones que hayas añadido. Elige Sí si quizá vuelvas a instalar OpalShell. No los elimina para siempre.
fr.KeepSettings=Voulez-vous conserver vos paramètres d'OpalShell ?%n%nIls comprennent vos applications épinglées, ainsi que les thèmes, packs d'icônes et traductions que vous avez ajoutés. Choisissez Oui si vous pensez réinstaller OpalShell. Non les supprime définitivement.

[InstallDelete]
; What an older version had and this one doesn't would still be offered. The user's own are in the settings folder.
Type: filesandordirs; Name: "{app}\fonts"
Type: filesandordirs; Name: "{app}\icons\opalshell"
Type: filesandordirs; Name: "{app}\languages"
Type: filesandordirs; Name: "{app}\licences"
Type: filesandordirs; Name: "{app}\themes"

[Files]
Source: "{#Source}\*"; DestDir: "{app}"; Excludes: "*.pdb"; Flags: ignoreversion recursesubdirs

[Icons]
Name: "{userprograms}\{#Name}"; Filename: "{app}\OpalShell.exe"

[Run]
#ifdef Test
  #define Arguments '--data ""{userappdata}\' + Name + '""'
#else
  #define Arguments ""
#endif
Filename: "{app}\OpalShell.exe"; Parameters: "{#Arguments}"; Description: "{cm:LaunchProgram,{#Name}}"; Flags: nowait postinstall skipifsilent
; A silent update has no last page to start it from.
Filename: "{app}\OpalShell.exe"; Parameters: "{#Arguments}"; Flags: nowait skipifnotsilent; Check: WasRunning

[Code]
const
  { Give this another number when Microsoft's terms change, so that an update asks again. }
  Terms = '1';
  Run = 'Software\Microsoft\Windows\CurrentVersion\Run';
  Approved = 'Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run';

var
  Running: Boolean;

{ An update doesn't ask again for what was accepted before. }
function ShouldSkipPage(PageID: Integer): Boolean;
begin
  Result := (PageID = wpLicense) and (GetPreviousData('Terms', '') = Terms);
end;

procedure RegisterPreviousData(PreviousDataKey: Integer);
begin
  SetPreviousData(PreviousDataKey, 'Terms', Terms);
end;

function DockOpen: Boolean;
begin
  Result := FindWindowByClassName('OpalShell.Dock') <> 0;
end;

function WasRunning: Boolean;
begin
  Result := Running;
end;

{ Whether any process still runs from this file. Windows lets nobody write to it until the last one ends. }
function InUse(Exe: String): Boolean;
var
  F: TFileStream;
begin
  Result := False;
  if not FileExists(Exe) then exit;
  try
    F := TFileStream.Create(Exe, fmOpenReadWrite or fmShareExclusive);
    F.Free;
  except
    Result := True;
  end;
end;

{ Asks OpalShell to close, the same way as "Quit OpalShell", and waits for it. It is never forced.
  A Dock that is still starting can't hear the first request, so it is asked again every second. }
function Quit(AnyCopy: Boolean): Boolean;
var
  Exe: String;
  Attempt, Code: Integer;
begin
  Exe := ExpandConstant('{app}\OpalShell.exe');
  for Attempt := 0 to 59 do
  begin
    Result := not InUse(Exe) and not (AnyCopy and DockOpen);
    if Result then exit;
    if Attempt mod 4 = 0 then
    begin
      if FileExists(Exe) then
        Exec(Exe, '--quit', '', SW_HIDE, ewWaitUntilTerminated, Code)
      else
        PostMessage(FindWindowByClassName('OpalShell.Dock'), 16, 0, 0); { WM_CLOSE }
    end;
    Sleep(250);
  end;
end;

{ Also a copy from another folder, because two can't run at once. }
function PrepareToInstall(var NeedsRestart: Boolean): String;
begin
  Running := DockOpen;
  if not Quit(True) then Result := CustomMessage('StillOpen');
end;

function InitializeUninstall: Boolean;
begin
  Result := Quit(False);
  if not Result then
    SuppressibleMsgBox(CustomMessage('StillOpen'), mbError, MB_OK, IDOK);
end;

{ "Start with Windows", unless it is about another copy. }
procedure RemoveStartup;
var
  Command: String;
begin
  if RegQueryStringValue(HKCU, Run, 'OpalShell', Command)
    and (CompareText(Command, '"' + ExpandConstant('{app}\OpalShell.exe') + '"') = 0) then
  begin
    RegDeleteValue(HKCU, Run, 'OpalShell');
    RegDeleteValue(HKCU, Approved, 'OpalShell');
  end;
end;

procedure CurUninstallStepChanged(Step: TUninstallStep);
var
  Settings, Local: String;
  Code: Integer;
begin
  if Step <> usUninstall then exit;
  RemoveStartup;
  Settings := ExpandConstant('{userappdata}\{#Name}');
  Local := ExpandConstant('{localappdata}\{#Name}');
  if not DockOpen then { another copy would still use these }
  begin
    { Still there only if OpalShell was stopped by force while it hid the taskbar. }
    if FileExists(Local + '\taskbar.txt') then
      Exec(ExpandConstant('{app}\OpalShell.exe'), '--restore-taskbar', '', SW_HIDE, ewWaitUntilTerminated, Code);
    DelTree(Local, True, True, True);
    { A silent uninstall keeps the settings. }
    if not UninstallSilent and DirExists(Settings) and (MsgBox(CustomMessage('KeepSettings'), mbConfirmation, MB_YESNO) = IDNO) then
      DelTree(Settings, True, True, True);
  end;
end;
