; USBAnywhere Inno Setup Script
; Copyright (c) 2025-2026 SnakeFoxu (OscarLosu)

#define MyAppName "USBAnywhere"
#ifndef MyAppVersion
#define MyAppVersion "4.0.1"
#endif
#define MyAppPublisher "SnakeFoxu (OscarLosu)"
#define MyAppURL "https://github.com/oscarlosu-lab/USBAnywhere"
#define MyAppExeName "USBAnywhere.exe"

[Setup]
AppId={{7D9E4B2A-3C81-4F6E-9A1D-8E5B2C7F4A90}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}
AppUpdatesURL={#MyAppURL}/releases
DefaultDirName={autopf}\{#MyAppName}
DefaultGroupName={#MyAppName}
AllowNoIcons=yes
LicenseFile=LICENSE
OutputDir=installer
OutputBaseFilename=USBAnywhere_Setup_v{#MyAppVersion}
SetupIconFile=icon.ico
UninstallDisplayIcon={app}\{#MyAppExeName}
UninstallDisplayName={#MyAppName}
AppMutex=USBAnywhere_SingleInstance_Mutex
CloseApplications=yes
CloseApplicationsFilter=*.exe,*.dll
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern
PrivilegesRequired=admin
ArchitecturesInstallIn64BitMode=x64compatible
UsedUserAreasWarning=no
; WizardImageFile and WizardSmallImageFile removed - using Inno Setup defaults

[Languages]
Name: "spanish"; MessagesFile: "compiler:Languages\Spanish.isl"
Name: "english"; MessagesFile: "compiler:Default.isl"

[CustomMessages]
spanish.StartupTask=Iniciar con Windows
spanish.AdditionalOptionsGroup=Opciones adicionales:
spanish.InstallDriversTask=Instalar drivers USB/IP (requiere reinicio)
spanish.DriversConfigGroup=Configuración de drivers:
spanish.InstallingFilterMsg=Instalando filtro USB/IP...
spanish.CleaningNodesMsg=Limpiando nodos virtuales previos...
spanish.InstallingUdeMsg=Instalando controlador emulado USB/IP (UDE)...
spanish.RetireSnakeGroup=Cambio de SnakeUSBIP a USBAnywhere:
spanish.RetireSnakeTask=Desinstalar SnakeUSBIP, que ya no recibe versiones nuevas (tus ajustes se conservan)
spanish.RetiringSnake=Retirando SnakeUSBIP...
english.RetireSnakeGroup=Moving from SnakeUSBIP to USBAnywhere:
english.RetireSnakeTask=Uninstall SnakeUSBIP, which gets no new versions (your settings are kept)
english.RetiringSnake=Removing SnakeUSBIP...
english.StartupTask=Start with Windows
english.AdditionalOptionsGroup=Additional options:
english.InstallDriversTask=Install USB/IP drivers (requires reboot)
english.DriversConfigGroup=Driver configuration:
english.InstallingFilterMsg=Installing USB/IP filter driver...
english.CleaningNodesMsg=Cleaning previous virtual nodes...
english.InstallingUdeMsg=Installing emulated USB/IP controller (UDE)...

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"; Flags: unchecked
Name: "startupicon"; Description: "{cm:StartupTask}"; GroupDescription: "{cm:AdditionalOptionsGroup}"; Flags: unchecked
Name: "installdrivers"; Description: "{cm:InstallDriversTask}"; GroupDescription: "{cm:DriversConfigGroup}"; Flags: unchecked
Name: "retiresnake"; Description: "{cm:RetireSnakeTask}"; GroupDescription: "{cm:RetireSnakeGroup}"; Check: ShouldOfferSnakeRemoval

[Files]
Source: "Portable\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
Source: "Portable\usb.ids"; DestDir: "{app}"; Flags: ignoreversion
Source: "Portable\usb.ids.extra"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "Portable\CleanDrivers.ps1"; DestDir: "{app}"; Flags: ignoreversion skipifsourcedoesntexist
Source: "Portable\drivers\*"; DestDir: "{app}\drivers"; Flags: ignoreversion recursesubdirs createallsubdirs skipifsourcedoesntexist
Source: "Portable\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "Portable\README.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
Name: "{group}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"
Name: "{group}\{cm:UninstallProgram,{#MyAppName}}"; Filename: "{uninstallexe}"
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: desktopicon
; Keep the desktop shortcut for people who had one for SnakeUSBIP (its uninstaller removes the old one)
Name: "{autodesktop}\{#MyAppName}"; Filename: "{app}\{#MyAppExeName}"; Tasks: retiresnake and not desktopicon; Check: SnakeHasDesktopIcon

[Registry]
Root: HKCU; Subkey: "Software\Microsoft\Windows\CurrentVersion\Run"; ValueType: string; ValueName: "{#MyAppName}"; ValueData: """{app}\{#MyAppExeName}"" --minimized"; Flags: uninsdeletevalue; Tasks: startupicon

[Run]
; Install USB/IP drivers if selected (remove any previous UDE node first to prevent duplicates)
; Skip usbip2_filter on Windows To Go / USB-booted Windows (PortableOperatingSystem != 0) to prevent boot-hub veto BSOD
Filename: "pnputil.exe"; Parameters: "/add-driver ""{app}\drivers\usbip2_filter.inf"" /install"; StatusMsg: "{cm:InstallingFilterMsg}"; Tasks: installdrivers; Check: IsNotPortableOS; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Parameters: "--remove-ude-node"; StatusMsg: "{cm:CleaningNodesMsg}"; Tasks: installdrivers; Flags: runhidden waituntilterminated
Filename: "{app}\{#MyAppExeName}"; Parameters: "--install-ude-driver ""{app}\drivers\usbip2_ude.inf"""; StatusMsg: "{cm:InstallingUdeMsg}"; Tasks: installdrivers; Flags: runhidden waituntilterminated
; Automatically upgrade installed USB/IP drivers when bundled hashes change (no-op on app-only updates or fresh installs without the task)
Filename: "{app}\{#MyAppExeName}"; Parameters: "--ensure-ude-driver --upgrade-only"; Check: ShouldAutoUpdateDrivers; Flags: runhidden waituntilterminated
; Launch application
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#StringChange(MyAppName, '&', '&&')}}"; Flags: nowait postinstall skipifsilent runascurrentuser

[UninstallRun]
; Ensure tray process is terminated and clean up UDE device node before deleting files
Filename: "taskkill.exe"; Parameters: "/F /IM {#MyAppExeName}"; Flags: runhidden waituntilterminated; RunOnceId: "StopUSBAnywhere"
Filename: "{app}\{#MyAppExeName}"; Parameters: "--remove-ude-node"; Flags: runhidden waituntilterminated; RunOnceId: "RemoveUdeNode"

[UninstallDelete]
Type: filesandordirs; Name: "{app}\logs"
Type: filesandordirs; Name: "{app}\temp"
Type: filesandordirs; Name: "{app}\data"

[Code]
function IsNotPortableOS: Boolean;
var
  PortableVal: Cardinal;
begin
  Result := True;
  if RegQueryDWordValue(HKEY_LOCAL_MACHINE, 'SYSTEM\CurrentControlSet\Control', 'PortableOperatingSystem', PortableVal) then
  begin
    if PortableVal <> 0 then
      Result := False;
  end;
end;

function ShouldAutoUpdateDrivers: Boolean;
begin
  Result := not WizardIsTaskSelected('installdrivers');
end;

{ Only for machine-wide keys: every release has installed there, and any program of the user can write in HKCU,
  so a folder read from it must not decide which file this elevated setup deletes. }
procedure CleanupLegacyClientKey(RootKey: Integer);
var
  LegacyKey, DisplayName, OldDir, OldExe, CurDir: String;
  ResultCode: Integer;
begin
  LegacyKey := 'Software\Microsoft\Windows\CurrentVersion\Uninstall\{B8F3D2A1-5E7C-4D9A-8B2E-1F6C3A9D0E5B}_is1';
  if RegQueryStringValue(RootKey, LegacyKey, 'DisplayName', DisplayName) then
  begin
    if CompareText(Trim(DisplayName), 'USBAnywhere') = 0 then
    begin
      if RegQueryStringValue(RootKey, LegacyKey, 'InstallLocation', OldDir) then
      begin
        OldDir := RemoveBackslashUnlessRoot(Trim(OldDir));
        CurDir := RemoveBackslashUnlessRoot(ExpandConstant('{app}'));
        if (OldDir <> '') and (CompareText(OldDir, CurDir) <> 0) then
        begin
          OldExe := AddBackslash(OldDir) + 'USBAnywhere.exe';
          if FileExists(OldExe) then
          begin
            Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM USBAnywhere.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
            DeleteFile(OldExe);
          end;
        end;
      end;
      RegDeleteKeyIncludingSubkeys(RootKey, LegacyKey);
    end;
  end;
end;

{ SnakeUSBIP continues as USBAnywhere. Finds its uninstaller, whichever machine-wide registry view it used.
  HKCU is left out on purpose: this setup runs elevated and any program of the user can write there. }
function FindSnakeUninstaller(var RootKey: Integer; var Uninstaller: String): Boolean;
var
  Roots: array[0..1] of Integer;
  DisplayName: String;
  I: Integer;
begin
  Result := False;
  Roots[0] := HKLM64;
  Roots[1] := HKLM32;
  for I := 0 to 1 do
  begin
    if RegQueryStringValue(Roots[I], 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{B8F3D2A1-5E7C-4D9A-8B2E-1F6C3A9D0E5B}_is1', 'DisplayName', DisplayName) and
       (Pos('snakeusbip', Lowercase(DisplayName)) = 1) and
       RegQueryStringValue(Roots[I], 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{B8F3D2A1-5E7C-4D9A-8B2E-1F6C3A9D0E5B}_is1', 'UninstallString', Uninstaller) then
    begin
      Uninstaller := RemoveQuotes(Trim(Uninstaller));
      if FileExists(Uninstaller) then
      begin
        RootKey := Roots[I];
        Result := True;
        Exit;
      end;
    end;
  end;
end;

{ Silent installs cannot show the choice, so they never remove another program. }
function ShouldOfferSnakeRemoval: Boolean;
var
  RootKey: Integer;
  Uninstaller: String;
begin
  Result := (not WizardSilent) and FindSnakeUninstaller(RootKey, Uninstaller);
end;

function SnakeHasDesktopIcon: Boolean;
begin
  Result := FileExists(ExpandConstant('{autodesktop}\SnakeUSBIP.lnk'));
end;

{ Runs once USBAnywhere is already in place, so a failed install never leaves the PC without either program. }
procedure RetireSnakeUSBIP;
var
  RootKey, ResultCode, I: Integer;
  Uninstaller: String;
  RunVal: String;
  StartsWithWindows: Boolean;
  UdeNodes: Cardinal;
begin
  if not FindSnakeUninstaller(RootKey, Uninstaller) then
    Exit;
  WizardForm.StatusLabel.Caption := CustomMessage('RetiringSnake');
  Exec(ExpandConstant('{sys}\taskkill.exe'), '/F /IM SnakeUSBIP.exe', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
  StartsWithWindows := RegQueryStringValue(HKCU, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Run', 'SnakeUSBIP', RunVal);
  { Both programs share the virtual USB controller and the old uninstaller removes it. }
  if not RegQueryDWordValue(HKLM, 'SYSTEM\CurrentControlSet\Services\usbip2_ude\Enum', 'Count', UdeNodes) then
    UdeNodes := 0;

  if not Exec(Uninstaller, '/VERYSILENT /SUPPRESSMSGBOXES /NORESTART', '', SW_HIDE, ewWaitUntilTerminated, ResultCode) then
  begin
    Log('SnakeUSBIP uninstaller could not be started: ' + SysErrorMessage(ResultCode));
    Exit;
  end;
  { The uninstaller works from a temporary copy: its registry key goes away when it has finished. }
  for I := 1 to 120 do
  begin
    if not RegKeyExists(RootKey, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{B8F3D2A1-5E7C-4D9A-8B2E-1F6C3A9D0E5B}_is1') then
      Break;
    Sleep(500);
  end;
  { Only once it is gone: otherwise both programs would start with Windows. }
  if StartsWithWindows and not RegKeyExists(RootKey, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{B8F3D2A1-5E7C-4D9A-8B2E-1F6C3A9D0E5B}_is1') then
  begin
    RegWriteStringValue(HKCU, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Run', '{#MyAppName}', '"' + ExpandConstant('{app}\{#MyAppExeName}') + '" --minimized');
    RegDeleteValue(HKCU, 'SOFTWARE\Microsoft\Windows\CurrentVersion\Run', 'SnakeUSBIP');
  end;
  if UdeNodes > 0 then
  begin
    Exec(ExpandConstant('{app}\{#MyAppExeName}'), '--remove-ude-node', '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Exec(ExpandConstant('{app}\{#MyAppExeName}'), ExpandConstant('--install-ude-driver "{app}\drivers\usbip2_ude.inf"'), '', SW_HIDE, ewWaitUntilTerminated, ResultCode);
    Log('Virtual USB controller restored: ' + IntToStr(ResultCode));
  end;
end;

procedure CurStepChanged(CurStep: TSetupStep);
var
  RunVal: String;
begin
  if CurStep = ssPostInstall then
  begin
    CleanupLegacyClientKey(HKLM64);
    CleanupLegacyClientKey(HKLM32);
    if RegQueryStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#MyAppName}', RunVal) then
      RegWriteStringValue(HKCU, 'Software\Microsoft\Windows\CurrentVersion\Run', '{#MyAppName}', '"' + ExpandConstant('{app}\{#MyAppExeName}') + '" --minimized');
    if WizardIsTaskSelected('retiresnake') then
      RetireSnakeUSBIP;
  end;
end;
