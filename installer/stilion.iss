; Stilion's installer (Inno Setup).
;
; Build it with Build-Installer.ps1, which publishes stilion.exe and then runs Inno Setup's compiler on this file.
; Saved as UTF-8 with a byte order mark: without one, the compiler reads it in the ANSI code page.

#define MyAppName "Stilion"
#define MyAppPublisher "Oire Software"
#define MyAppCompany "Oire"
#define MyAppURL "https://github.com/Oire/stilion"
#define MyAppExeName "stilion.exe"
; What Windows calls the program where it lists several: the AssemblyTitle of src\Stilion\Stilion.csproj.
#define MyAppFriendlyName "Stilion Code Editor"

; The user's settings are in this folder of Oire's, in both of the user's AppData folders. Test-Installer.ps1 builds
; an installer with another name here, so that removing the settings never touches the user's own.
#ifndef SettingsFolder
  #define SettingsFolder MyAppName
#endif

; What Stilion and the installer it starts to update itself tell each other: App.UpdateParameter, App.UpdatingMutex
; and App.InstallerMutex (InstallerScriptTests compares them).
#define UpdateParameter "/UPDATE"
#define UpdatingMutex "Oire.Stilion.Updating"
#define InstallerMutex "Oire.Stilion.Installer"

; Where scripts\Test-Publish.ps1 puts the published stilion.exe, whose version GitVersion gave it.
#define PublishFolder "..\artifacts\publish"
#define MyAppVersion GetVersionNumbersString(PublishFolder + "\" + MyAppExeName)

; The kinds of files that have Stilion in their Open with: those it may be made the default for
; (docs/plans/010-file-associations.md), then those a double click runs, shows or opens as a project elsewhere, and .ts,
; which may be a video. Solutions (.sln, .slnx) are left to Visual Studio.
#define OpenWithTypes \
  ".txt .log " + \
  ".md .markdown .adoc .textile .om " + \
  ".json .jsonc .yaml .yml .toml .ini .cfg .conf .properties .editorconfig " + \
  ".xml .xsd .xsl .xslt .xaml .axaml .opml .xlf .xliff .wsdl .config .resx " + \
  ".sql .diff .patch " + \
  ".cs .csx " + \
  ".fs .fsx .vb " + \
  ".c .h .cpp .hpp .cc .cxx .hxx " + \
  ".java .kt .kts .scala " + \
  ".rs .go " + \
  ".php " + \
  ".css .scss .less .jsx .tsx .mjs .cjs " + \
  ".twig .latte .hbs .pug .ejs .cshtml .razor " + \
  ".sh .psm1 .psd1 .rb .lua .pl .r .pyi " + \
  ".swift .dart .hs .ml .ex .exs .erl .nim .zig " + \
  ".bat .cmd .reg .vbs .wsf .js .py .pyw .ps1 " + \
  ".html .htm .xhtml .svg .xspf " + \
  ".csproj .fsproj .vbproj .vcxproj " + \
  ".ts "

; The kinds of files the user can have Stilion open, in its Settings: FileKindCatalog has the same, with their extensions
; (InstallerScriptTests compares them). The last is for the extensions the user types, which no kind has.
#define FileKinds \
  "PlainText Markup Data Xml SqlAndPatches CSharp FSharpAndVisualBasic CAndCpp JavaKotlinAndScala RustAndGo Php " + \
  "WebStylesAndScripts WebTemplates Scripts OtherLanguages " + \
  "OtherExtensions "
; App.ProgIdPrefix
#define ProgIdPrefix "Oire.Stilion."
; App.CapabilitiesKey, where Stilion lists the types the user had it registered for.
#define CapabilitiesKey "Software\Oire\Stilion\Capabilities"

[Setup]
; What Windows knows Stilion by across every version: never change it.
AppId={{5090A553-DEF5-4B00-BD5F-7CF38FBB7D8F}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher={#MyAppPublisher}
AppPublisherURL={#MyAppURL}
AppSupportURL={#MyAppURL}/issues
AppUpdatesURL={#MyAppURL}/releases
AppCopyright=Copyright © 2026 {#MyAppPublisher}.
VersionInfoVersion={#MyAppVersion}
UninstallDisplayName={#MyAppName} {#MyAppVersion}
UninstallDisplayIcon={app}\{#MyAppExeName}

; For every user, into Program Files. Setup first asks whether to install for this user alone instead, which goes
; into %LOCALAPPDATA%\Programs and needs no administrator. The {auto...} constants and HKA follow the answer.
PrivilegesRequired=admin
PrivilegesRequiredOverridesAllowed=dialog
DefaultDirName={autopf}\{#MyAppCompany}\{#MyAppName}
; The Start menu's shortcut has a fixed place, which Windows notifications need (see [Icons]).
DisableProgramGroupPage=yes
LicenseFile=..\LICENSE

; x64 only. The minimum is the Windows version stilion.exe is built for (its TargetFramework).
ArchitecturesAllowed=x64compatible
ArchitecturesInstallIn64BitMode=x64compatible
MinVersion=10.0.19041

OutputDir=Output
OutputBaseFilename=stilion-v{#MyAppVersion}-setup
; Setup's and the uninstaller's. Everything else takes the icon from stilion.exe.
SetupIconFile=..\src\Stilion\Icon\stilion.ico
Compression=lzma2/ultra64
SolidCompression=yes
WizardStyle=modern

; Programs started after Setup or the uninstaller see the PATH they changed.
ChangesEnvironment=yes
; File Explorer reads again what programs open which files.
ChangesAssociations=yes

; Build-Installer.ps1 passes /DSign and the sign tool named azure when installer\signing.json exists.
#ifdef Sign
SignTool=azure
SignedUninstaller=yes
#endif

[Languages]
; The interface's languages. Hebrew.isl has Setup laid out right to left.
Name: "en"; MessagesFile: "compiler:Default.isl,Languages\Custom.en.isl"
Name: "de"; MessagesFile: "compiler:Languages\German.isl,Languages\Custom.de.isl"
Name: "fr"; MessagesFile: "compiler:Languages\French.isl,Languages\Custom.fr.isl"
Name: "he"; MessagesFile: "compiler:Languages\Hebrew.isl,Languages\Custom.he.isl"
Name: "ru"; MessagesFile: "compiler:Languages\Russian.isl,Languages\Custom.ru.isl"
Name: "uk"; MessagesFile: "compiler:Languages\Ukrainian.isl,Languages\Custom.uk.isl"

[Tasks]
; The code below does this one's work.
Name: "path"; Description: "{cm:AddToPath}"
Name: "explorermenu"; Description: "{cm:AddToExplorerMenu}"; Flags: unchecked

[Files]
; stilion.exe is a Native AOT build, with the .NET runtime and wxWidgets in it, so Setup installs no runtime.
Source: "{#PublishFolder}\{#MyAppExeName}"; DestDir: "{app}"; Flags: ignoreversion
; ripgrep, which searches the files: the release tools.json pins, put there by scripts\Get-Ripgrep.ps1. The folder's
; other file is that script's own mark. Its license is in THIRD-PARTY-NOTICES.md.
Source: "..\artifacts\tools\ripgrep\win-x64\rg.exe"; DestDir: "{app}"; Flags: ignoreversion
Source: "bin\stilion.cmd"; DestDir: "{app}\bin"; Flags: ignoreversion
Source: "bin\stilion"; DestDir: "{app}\bin"; Flags: ignoreversion
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\THIRD-PARTY-NOTICES.md"; DestDir: "{app}"; Flags: ignoreversion

[Icons]
; The shortcut Windows shows Stilion's notifications through: App.ToastShortcutPath in the Start menu's Programs
; folder, with App.AppUserModelId (InstallerScriptTests compares them).
Name: "{autoprograms}\Oire\Stilion"; Filename: "{app}\{#MyAppExeName}"; Comment: "{cm:AppDescription}"; AppUserModelID: "Oire.Stilion"

[Registry]
; Stilion in Open with, which changes no default: Windows reads all of it from this one key, and no extension's own key
; is touched. An extension that a newer version leaves out goes as the list is written again.
Root: HKA; Subkey: "Software\Classes\Applications"; Flags: uninsdeletekeyifempty
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}"; ValueType: string; ValueName: "FriendlyAppName"; ValueData: "{#MyAppFriendlyName}"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#MyAppExeName},0"
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: none; Flags: deletekey
#define Rest ""
#sub OpenWithType
Root: HKA; Subkey: "Software\Classes\Applications\{#MyAppExeName}\SupportedTypes"; ValueType: string; ValueName: "{#Copy(Rest, 1, Pos(" ", Rest) - 1)}"; ValueData: ""
#endsub
#for {Rest = OpenWithTypes; Rest != ""; Rest = Copy(Rest, Pos(" ", Rest) + 1)} OpenWithType
; Each kind's ProgID: its name in File Explorer's Type column, its icon and what opens it. Nothing here names an
; extension, neither in its OpenWithProgids nor in Capabilities: Windows would then ask about files that opened without a
; question before. Stilion registers the user's choices itself.
#sub RegisterFileKind
#define FileKind Copy(Rest, 1, Pos(" ", Rest) - 1)
Root: HKA; Subkey: "Software\Classes\{#ProgIdPrefix}{#FileKind}"; ValueType: string; ValueName: ""; ValueData: "{cm:FileType{#FileKind}}"; Flags: uninsdeletekey
Root: HKA; Subkey: "Software\Classes\{#ProgIdPrefix}{#FileKind}\DefaultIcon"; ValueType: string; ValueName: ""; ValueData: "{app}\{#MyAppExeName},0"
Root: HKA; Subkey: "Software\Classes\{#ProgIdPrefix}{#FileKind}\shell\open\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""
#endsub
#for {Rest = FileKinds; Rest != ""; Rest = Copy(Rest, Pos(" ", Rest) + 1)} RegisterFileKind
; A command in File Explorer's menu for files, folders, the inside of the open folder and drives. The keys above it
; come first, since they are uninstalled last: a per-user install may have made them, and they go once empty.
Root: HKA; Subkey: "Software\Classes\*"; Flags: uninsdeletekeyifempty; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Directory"; Flags: uninsdeletekeyifempty; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Drive"; Flags: uninsdeletekeyifempty; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\*\shell"; Flags: uninsdeletekeyifempty; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Directory\shell"; Flags: uninsdeletekeyifempty; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Directory\Background"; Flags: uninsdeletekeyifempty; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Drive\shell"; Flags: uninsdeletekeyifempty; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Directory\Background\shell"; Flags: uninsdeletekeyifempty; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\*\shell\{#MyAppName}"; ValueType: string; ValueName: ""; ValueData: "{cm:OpenWithStilion}"; Flags: uninsdeletekey; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\*\shell\{#MyAppName}"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\{#MyAppExeName}"; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\*\shell\{#MyAppName}\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Directory\shell\{#MyAppName}"; ValueType: string; ValueName: ""; ValueData: "{cm:OpenWithStilion}"; Flags: uninsdeletekey; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Directory\shell\{#MyAppName}"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\{#MyAppExeName}"; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Directory\shell\{#MyAppName}\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Directory\Background\shell\{#MyAppName}"; ValueType: string; ValueName: ""; ValueData: "{cm:OpenWithStilion}"; Flags: uninsdeletekey; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Directory\Background\shell\{#MyAppName}"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\{#MyAppExeName}"; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Directory\Background\shell\{#MyAppName}\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%V"""; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Drive\shell\{#MyAppName}"; ValueType: string; ValueName: ""; ValueData: "{cm:OpenWithStilion}"; Flags: uninsdeletekey; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Drive\shell\{#MyAppName}"; ValueType: string; ValueName: "Icon"; ValueData: "{app}\{#MyAppExeName}"; Tasks: explorermenu
Root: HKA; Subkey: "Software\Classes\Drive\shell\{#MyAppName}\command"; ValueType: string; ValueName: ""; ValueData: """{app}\{#MyAppExeName}"" ""%1"""; Tasks: explorermenu
; Installed again with the task unchecked: the command goes.
Root: HKA; Subkey: "Software\Classes\*\shell\{#MyAppName}"; ValueType: none; Flags: deletekey; Tasks: not explorermenu
Root: HKA; Subkey: "Software\Classes\Directory\shell\{#MyAppName}"; ValueType: none; Flags: deletekey; Tasks: not explorermenu
Root: HKA; Subkey: "Software\Classes\Directory\Background\shell\{#MyAppName}"; ValueType: none; Flags: deletekey; Tasks: not explorermenu
Root: HKA; Subkey: "Software\Classes\Drive\shell\{#MyAppName}"; ValueType: none; Flags: deletekey; Tasks: not explorermenu

[Run]
Filename: "{app}\{#MyAppExeName}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent
; Settings, File Associations, which alone changes what opens in Stilion. Both run as the user who started Setup, never as
; administrator, and with both checked the second copy hands over to the first. An update is silent (InstallerStarter), so it
; never offers this.
Filename: "{app}\{#MyAppExeName}"; Parameters: "--file-associations"; Description: "{cm:ChooseFiles}"; Flags: nowait postinstall skipifsilent runasoriginaluser unchecked

#include "PathEntry.iss"

const
  MachineEnvironment = 'SYSTEM\CurrentControlSet\Control\Session Manager\Environment';
  UserEnvironment = 'Environment';

// Adds the bin folder to the PATH of whoever Stilion is installed for, or takes it off.
function SetCommandOnPath(const IsOn: Boolean): Boolean;
var
  Key: String;
begin
  if IsAdminInstallMode then
    Key := MachineEnvironment
  else
    Key := UserEnvironment;

  Result := SetOnPath(IsAdminInstallMode, Key, ExpandConstant('{app}\bin'), IsOn);
end;

procedure CurStepChanged(CurStep: TSetupStep);
begin
  // Installed again with the task unchecked, the command goes from PATH.
  if (CurStep = ssPostInstall) and not SetCommandOnPath(WizardIsTaskSelected('path')) then
    SuppressibleMsgBox(CustomMessage('PathFailed'), mbError, MB_OK, IDOK);
end;

// Whether a copy of Stilion runs from this installation, for any user: Windows then lets nobody write to the file.
function IsRunning: Boolean;
var
  Executable: String;
begin
  Result := False;
  Executable := ExpandConstant('{app}\{#MyAppExeName}');
  if FileExists(Executable) then
    try
      TFileStream.Create(Executable, fmOpenReadWrite or fmShareDenyNone).Free;
    except
      Result := True;
    end;
end;

// Whether Setup or the uninstaller was started with Name, such as /REMOVESETTINGS.
function HasParameter(const Name: String): Boolean;
var
  I: Integer;
begin
  Result := False;
  for I := 1 to ParamCount do
    if CompareText(ParamStr(I), Name) = 0 then
      Result := True;
end;

var
  // Whether the Stilion that started this installer to update itself has closed since.
  IsStilionClosed: Boolean;

// Stilion started this installer to update itself: tells it that everything is ready, so it closes only now, and
// waits until it has. An update that can't be installed changes nothing.
function PrepareToInstall(var NeedsRestart: Boolean): String;
var
  Waited: Integer;
begin
  Result := '';
  if not HasParameter('{#UpdateParameter}') then
    exit;

  CreateMutex('{#InstallerMutex}');
  // It may ask about files it couldn't keep: two minutes, then the update waits for another day.
  Waited := 0;
  while CheckForMutexes('{#UpdatingMutex}') and (Waited < 120000) do begin
    Sleep(100);
    Waited := Waited + 100;
  end;
  IsStilionClosed := not CheckForMutexes('{#UpdatingMutex}');

  // Someone else on this computer may be using it too.
  Waited := 0;
  while IsStilionClosed and IsRunning and (Waited < 10000) do begin
    Sleep(100);
    Waited := Waited + 100;
  end;
  if IsRunning then
    Result := FmtMessage(SetupMessage(msgSetupAppRunningError), ['{#MyAppName}']);
end;

// After an update, installed or not, Stilion opens again, for the user who started it and without the installer's
// administrator rights.
procedure DeinitializeSetup;
var
  ResultCode: Integer;
begin
  if IsStilionClosed then
    try
      if not ExecAsOriginalUser(ExpandConstant('{app}\{#MyAppExeName}'), '', '', SW_SHOWNORMAL, ewNoWait, ResultCode) then
        Log('Update: Stilion did not start again: ' + SysErrorMessage(ResultCode));
    except
      Log('Update: Stilion did not start again: ' + GetExceptionMessage);
    end;
end;

// Windows can't delete a running program, so the uninstaller waits until Stilion is closed, or stops.
function InitializeUninstall: Boolean;
begin
  Result := True;
  while Result and IsRunning do
    Result := SuppressibleMsgBox(FmtMessage(SetupMessage(msgUninstallAppRunningError), ['{#MyAppName}']),
      mbError, MB_OKCANCEL, IDCANCEL) = IDOK;
end;

// Takes away what Stilion itself registered for types of files, as WindowsAssociationRegistry does: its own values, from
// its own list, so that a type a later version leaves out is there too, and a key only once it's empty. They are the
// associations of the account the uninstaller runs as, as the settings below are. A ProgID that another installation
// of Stilion has, for everyone or for this user alone, still opens its files there, so what names it stays.
procedure RemoveAssociations;
var
  Other, I: Integer;
  List, Extension, ProgId, Key: String;
  Extensions: TArrayOfString;
begin
  // This installation's own ProgIDs are still there.
  if IsAdminInstallMode then
    Other := HKEY_CURRENT_USER
  else
    Other := HKEY_LOCAL_MACHINE;

  List := '{#CapabilitiesKey}\FileAssociations';
  if not RegGetValueNames(HKEY_CURRENT_USER, List, Extensions) then
    exit;

  for I := 0 to GetArrayLength(Extensions) - 1 do begin
    Extension := Extensions[I];
    // What isn't an extension with a ProgID of Stilion's isn't from Stilion, and names nothing to delete.
    if (Length(Extension) < 2) or (Extension[1] <> '.') or (Pos('\', Extension) > 0)
      or not RegQueryStringValue(HKEY_CURRENT_USER, List, Extension, ProgId)
      or (CompareText(Copy(ProgId, 1, Length('{#ProgIdPrefix}')), '{#ProgIdPrefix}') <> 0) then begin
      Log('Associations: left alone, since it isn''t one of Stilion''s: ' + Extension);
      continue;
    end;
    if RegKeyExists(Other, 'Software\Classes\' + ProgId) then begin
      Log('Associations: left to the other installation of Stilion: ' + Extension);
      continue;
    end;

    Key := 'Software\Classes\' + Extension;
    if RegValueExists(HKEY_CURRENT_USER, Key + '\OpenWithProgids', ProgId)
      and not RegDeleteValue(HKEY_CURRENT_USER, Key + '\OpenWithProgids', ProgId) then begin
      Log('Associations: couldn''t be taken away: ' + Extension);
      continue;
    end;
    RegDeleteKeyIfEmpty(HKEY_CURRENT_USER, Key + '\OpenWithProgids');
    RegDeleteKeyIfEmpty(HKEY_CURRENT_USER, Key);
    RegDeleteValue(HKEY_CURRENT_USER, List, Extension);
  end;

  // The list goes with its last type, and then Stilion's page in Windows' settings.
  RegDeleteKeyIfEmpty(HKEY_CURRENT_USER, List);
  if RegKeyExists(HKEY_CURRENT_USER, List) then
    exit;
  if RegQueryStringValue(HKEY_CURRENT_USER, 'Software\RegisteredApplications', '{#MyAppName}', Key)
    and (CompareText(Key, '{#CapabilitiesKey}') = 0) then
    RegDeleteValue(HKEY_CURRENT_USER, 'Software\RegisteredApplications', '{#MyAppName}');
  RegDeleteValue(HKEY_CURRENT_USER, '{#CapabilitiesKey}', 'ApplicationDescription');
  RegDeleteKeyIfEmpty(HKEY_CURRENT_USER, '{#CapabilitiesKey}');
  RegDeleteKeyIfEmpty(HKEY_CURRENT_USER, 'Software\{#MyAppCompany}\{#MyAppName}');
  RegDeleteKeyIfEmpty(HKEY_CURRENT_USER, 'Software\{#MyAppCompany}');
end;

procedure DeleteSettingsFolder(const Parent: String);
begin
  if not DelTree(Parent + '\{#SettingsFolder}', True, True, True) then
    Log('Settings: something is left in ' + Parent + '\{#SettingsFolder}');
  // Only when no other application of Oire's has a folder there: RemoveDir takes empty folders alone.
  RemoveDir(Parent);
end;

// Asks whether the user's settings go too. No is the default, and a silent uninstall keeps them unless it was
// started with /REMOVESETTINGS. They are the settings of the account the uninstaller runs as: when someone else's
// administrator password was used, that isn't the person who asked, whose settings then stay.
procedure OfferToRemoveSettings;
var
  Roaming, Local: String;
begin
  Roaming := ExpandConstant('{userappdata}\{#MyAppCompany}');
  Local := ExpandConstant('{localappdata}\{#MyAppCompany}');
  if not DirExists(Roaming + '\{#SettingsFolder}') and not DirExists(Local + '\{#SettingsFolder}') then
    exit;

  if HasParameter('/REMOVESETTINGS') or (SuppressibleMsgBox(CustomMessage('RemoveSettings'), mbConfirmation,
    MB_YESNO or MB_DEFBUTTON2, IDNO) = IDYES) then begin
    DeleteSettingsFolder(Roaming);
    DeleteSettingsFolder(Local);
  end;
end;

procedure CurUninstallStepChanged(CurUninstallStep: TUninstallStep);
begin
  if CurUninstallStep = usUninstall then begin
    SetCommandOnPath(False);
    // Before File Explorer is told to read the associations again (ChangesAssociations).
    RemoveAssociations;
  end else if CurUninstallStep = usPostUninstall then
    OfferToRemoveSettings;
end;
