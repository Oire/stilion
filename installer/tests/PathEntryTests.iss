; Runs PathEntry.iss's code on registry keys made for the test, for Test-Installer.ps1. It installs nothing: it
; does its work before the wizard would open, and ends.
;
;   PathEntryTests.exe /VERYSILENT /KEY=<a key of HKEY_CURRENT_USER> /FOLDER=<folder> /ON=<yes or no>
;
; In every subkey of the key, the value Path gets the folder, or loses it, and the value Result says whether it
; could be done: yes or no.

[Setup]
AppName=Stilion's PATH test
AppVersion=1.0
CreateAppDir=no
Uninstallable=no
PrivilegesRequired=lowest
Compression=none

#include "..\PathEntry.iss"

function InitializeSetup: Boolean;
var
  Key, Folder: String;
  Cases: TArrayOfString;
  I: Integer;
begin
  Result := False;
  Key := ExpandConstant('{param:key}');
  Folder := ExpandConstant('{param:folder}');
  if (Key = '') or (Folder = '') or not RegGetSubkeyNames(HKEY_CURRENT_USER, Key, Cases) then
    exit;

  for I := 0 to GetArrayLength(Cases) - 1 do begin
    if SetOnPath(False, Key + '\' + Cases[I], Folder, ExpandConstant('{param:on|no}') = 'yes') then
      RegWriteStringValue(HKEY_CURRENT_USER, Key + '\' + Cases[I], 'Result', 'yes')
    else
      RegWriteStringValue(HKEY_CURRENT_USER, Key + '\' + Cases[I], 'Result', 'no');
  end;
end;
