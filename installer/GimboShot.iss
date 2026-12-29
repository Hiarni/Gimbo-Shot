; Gimbo Shot Setup (Inno Setup 6): iscc /DAppVersion=<Version> /DSourceDir=..\publish installer\GimboShot.iss
; Je Benutzer ohne Adminrechte. AppId nie ändern, sonst kein Update.

#ifndef AppVersion
  #define AppVersion "0.0.0"
#endif
#ifndef SourceDir
  #define SourceDir "..\publish"
#endif
#define AppName "Gimbo Shot"
#define AppExe "Gimbo Shot.exe"
#define RepoUrl "https://github.com/Hiarni/Gimbo-Shot"
#if Pos("-", AppVersion) > 0
  #define NumVersion Copy(AppVersion, 1, Pos("-", AppVersion) - 1)
#else
  #define NumVersion AppVersion
#endif

[Setup]
AppId={{B7F2F802-D71F-40CD-AC55-5D2B8859C2E8}
AppName={#AppName}
AppVersion={#AppVersion}
AppVerName={#AppName} {#AppVersion}
AppPublisher=Hiarni
AppPublisherURL=https://github.com/Hiarni
AppSupportURL={#RepoUrl}/issues
AppUpdatesURL={#RepoUrl}/releases
AppCopyright=Copyright (c) 2026 Hiarni
VersionInfoVersion={#NumVersion}
VersionInfoProductVersion={#NumVersion}
VersionInfoProductTextVersion={#AppVersion}
VersionInfoProductName={#AppName}
VersionInfoDescription={#AppName} Setup
VersionInfoCompany=Hiarni
PrivilegesRequired=lowest
DefaultDirName={autopf}\{#AppName}
DisableProgramGroupPage=yes
DisableDirPage=auto
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.17763
WizardStyle=modern
WizardImageFile=installerWizard.bmp
WizardSmallImageFile=installerWizardSmall.bmp
ChangesAssociations=yes
SetupIconFile=..\src\GimboShot\Assets\GimboShot.ico
UninstallDisplayIcon={app}\{#AppExe}
UninstallDisplayName={#AppName}
LicenseFile=..\LICENSE
OutputDir=..\setup-out
OutputBaseFilename=Gimbo-Shot-Setup
Compression=lzma2/max
SolidCompression=yes
CloseApplications=force
RestartApplications=no
ShowLanguageDialog=auto
LanguageDetectionMethod=uilanguage

[Languages]
Name: "de"; MessagesFile: "compiler:Languages\German.isl"
Name: "en"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
de.Autostart=Mit Windows starten (still im Infobereich)
en.Autostart=Start with Windows (quietly in the tray)

[Tasks]
; Vorausgewählt: ohne laufendes Programm wirken die Tasten nicht
Name: "autostart"; Description: "{cm:Autostart}"
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked

[Files]
Source: "{#SourceDir}\{#AppExe}"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\LICENSE.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\THIRD-PARTY-NOTICES.txt"; DestDir: "{app}"; Flags: ignoreversion
Source: "{#SourceDir}\FFmpeg-GPL-3.0.txt"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\{#AppName}"; Filename: "{app}\{#AppExe}"
Name: "{autodesktop}\{#AppName}"; Filename: "{app}\{#AppExe}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#AppExe}"; Description: "{cm:LaunchProgram,{#AppName}}"; Flags: nowait postinstall skipifsilent

[Registry]
; Derselbe Eintrag wie „Mit Windows starten“ im Programm
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "Gimbo Shot"; ValueData: """{app}\{#AppExe}"" --tray"; Tasks: autostart; Check: AutostartAsked
; Haken weg heißt: auch ein früherer Eintrag kommt weg
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Gimbo Shot"; Flags: deletevalue; Tasks: not autostart; Check: AutostartAsked
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: none; ValueName: "Gimbo Shot"; Flags: uninsdeletevalue

; Projekte aus dem Editor mit Doppelklick öffnen
Root: HKCU; Subkey: "Software\Classes\.gimboshot"; ValueType: string; ValueName: ""; ValueData: "GimboShot.Project"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\GimboShot.Project"; ValueType: string; ValueName: ""; ValueData: "Gimbo Shot"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\GimboShot.Project\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"",0"
Root: HKCU; Subkey: "Software\Classes\GimboShot.Project\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""
; „Öffnen mit“ für Bilder, ohne die Standard-App zu ändern
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExe}"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "Gimbo Shot"; Flags: uninsdeletekey
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExe}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#AppExe}"" ""%1"""
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExe}\SupportedTypes"; ValueType: string; ValueName: ".png"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExe}\SupportedTypes"; ValueType: string; ValueName: ".jpg"; ValueData: ""
Root: HKCU; Subkey: "Software\Classes\Applications\{#AppExe}\SupportedTypes"; ValueType: string; ValueName: ".bmp"; ValueData: ""

[UninstallDelete]
; Legt das Programm selbst an: die beim Update getauschte EXE und ein halber Update-Download
Type: files; Name: "{app}\{#AppExe}.old"
Type: files; Name: "{app}\{#AppExe}.new"
Type: files; Name: "{app}\.gimbo-update-*"
; Entpacktes FFmpeg (rund 200 MB). Eine unterbrochene Videoaufnahme daneben bleibt liegen
Type: filesandordirs; Name: "{localappdata}\Gimbo Shot\ffmpeg"
Type: filesandordirs; Name: "{localappdata}\Gimbo Shot\ffmpeg-update"
Type: dirifempty; Name: "{localappdata}\Gimbo Shot\Aufnahme"
Type: dirifempty; Name: "{localappdata}\Gimbo Shot"

[Code]
var
  Known, Shown: Boolean;

function InitializeSetup(): Boolean;
begin
  Known := RegKeyExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{B7F2F802-D71F-40CD-AC55-5D2B8859C2E8}_is1');
  Result := True;
end;

{ Beim Aktualisieren gilt, was im Programm eingestellt ist, nicht der Haken von der ersten Installation }
procedure CurPageChanged(CurPageID: Integer);
begin
  if (CurPageID <> wpSelectTasks) or WizardSilent or Shown then
    Exit;
  Shown := True;
  if not Known then
    Exit;
  if RegValueExists(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', 'Gimbo Shot') then
    WizardSelectTasks('autostart')
  else
    WizardSelectTasks('!autostart');
end;

{ Ein stilles Update hat niemanden gefragt: Autostart bleibt, wie er ist }
function AutostartAsked(): Boolean;
begin
  Result := not (Known and WizardSilent);
end;

{ Laufende Prozesse, deren EXE in Dir liegt, als Argumente fuer taskkill; eine portable Kopie an anderem Ort zaehlt nicht (wie Gimbo Converter) }
function FindAppProcesses(const Dir: String): String;
var
  Locator, Service, Items, Item, Value: Variant;
  I, Pid: Integer;
  ProcPath: String;
begin
  Result := '';
  try
    Locator := CreateOleObject('WbemScripting.SWbemLocator');
    Service := Locator.ConnectServer('.', 'root\CIMV2');
    Items := Service.ExecQuery('SELECT ProcessId, ExecutablePath FROM Win32_Process WHERE Name = "{#AppExe}"');
    for I := 0 to Items.Count - 1 do
    begin
      Item := Items.ItemIndex(I);
      Value := Item.ExecutablePath;
      if (not VarIsNull(Value)) and (not VarIsEmpty(Value)) then
      begin
        ProcPath := Value;
        if CompareText(RemoveBackslashUnlessRoot(ExtractFileDir(ProcPath)), RemoveBackslashUnlessRoot(Dir)) = 0 then
        begin
          Pid := Item.ProcessId;
          Result := Result + ' /PID ' + IntToStr(Pid);
        end;
      end;
    end;
  except
    Result := '';
  end;
end;

{ Gimbo Shot laeuft meist im Infobereich: vor dem Entfernen beenden, sonst bliebe die gesperrte EXE liegen und liefe weiter }
procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
var
  Code: Integer;
  Pids: String;
begin
  if CurUninstallStep <> usUninstall then
    Exit;
  Pids := FindAppProcesses(ExpandConstant('{app}'));
  if Pids <> '' then
  begin
    Exec(ExpandConstant('{sys}\taskkill.exe'), '/F' + Pids, '', SW_HIDE, ewWaitUntilTerminated, Code);
    Sleep(1500);
  end;
end;
