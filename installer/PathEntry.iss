; Puts a folder on PATH and takes it off again, for stilion.iss. Everything else in PATH stays exactly as it was,
; its registry type included. tests\PathEntryTests.iss runs this code on a registry key of its own.

[Code]
const
  // Registry value types (winnt.h).
  TypeString = 1;
  TypeExpandString = 2;
  // RegGetValueW's flags (winreg.h): any type, and variables such as %SystemRoot% left as they are.
  AnyTypeUnexpanded = $1000FFFF;
  Success = 0;
  ValueNotFound = 2;
  // Windows' limit for an environment variable, its closing null character left out (32,767 with it).
  LongestPath = 32766;
  PathValue = 'Path';

// Inno Setup's own functions read a value without saying its type.
function RegGetValue(Root: Cardinal; SubKey, ValueName: String; Flags: Cardinal; var ValueType: Cardinal;
  Data: Cardinal; var DataSize: Cardinal): Integer;
external 'RegGetValueW@advapi32.dll stdcall';

// Whether an entry of PATH is Folder, however it's written: in quotes, with a backslash at its end, in capitals.
function IsFolder(const Entry, Folder: String): Boolean;
begin
  Result := CompareText(RemoveBackslash(RemoveQuotes(Trim(Entry))), RemoveBackslash(Folder)) = 0;
end;

// Value without Folder, wherever it is in it, and with every other entry, empty ones too, as it was.
function PathWithout(const Value, Folder: String): String;
var
  Start, Finish: Integer;
begin
  Result := Value;
  Start := 1;
  while Start <= Length(Result) do begin
    Finish := Start;
    while (Finish <= Length(Result)) and (Result[Finish] <> ';') do
      Finish := Finish + 1;

    if not IsFolder(Copy(Result, Start, Finish - Start), Folder) then
      Start := Finish + 1
    else if Finish <= Length(Result) then
      Delete(Result, Start, Finish - Start + 1)
    else begin
      // The last entry goes with the semicolon before it.
      if Start > 1 then
        Start := Start - 1;
      Delete(Result, Start, Length(Result) - Start + 1);
    end;
  end;
end;

// Value with Folder at its end, so that PathWithout gives Value back.
function PathWith(const Value, Folder: String): String;
begin
  if PathWithout(Value, Folder) <> Value then
    Result := Value
  else if Value = '' then
    Result := Folder
  else if Value[Length(Value)] = ';' then
    Result := Value + Folder + ';'
  else
    Result := Value + ';' + Folder;
end;

// Adds Folder to the PATH in Key, or takes it off, for every user or for this one. False when it can't, and then
// PATH is as it was: it would be longer than Windows allows, or it's no text.
function SetOnPath(const ForEveryone: Boolean; const Key, Folder: String; const IsOn: Boolean): Boolean;
var
  Root: Integer;
  Predefined, ValueType, DataSize: Cardinal;
  Found: Integer;
  Value, Changed: String;
begin
  if ForEveryone then begin
    Root := HKEY_LOCAL_MACHINE;
    Predefined := $80000002;
  end else begin
    Root := HKEY_CURRENT_USER;
    Predefined := $80000001;
  end;

  Result := False;
  Value := '';
  DataSize := 0;
  Found := RegGetValue(Predefined, Key, PathValue, AnyTypeUnexpanded, ValueType, 0, DataSize);
  if Found = ValueNotFound then
    ValueType := TypeExpandString
  else if (Found <> Success) or ((ValueType <> TypeString) and (ValueType <> TypeExpandString))
    or not RegQueryStringValue(Root, Key, PathValue, Value) then begin
    Log(Format('PATH: left alone, since it can''t be read (error %d, type %d).', [Found, ValueType]));
    exit;
  end;

  if IsOn then
    Changed := PathWith(Value, Folder)
  else
    Changed := PathWithout(Value, Folder);

  if Changed = Value then begin
    Log('PATH: nothing to change.');
    Result := True;
    exit;
  end;

  // A semicolon in the folder's name would make two entries of it.
  if IsOn and ((Length(Changed) > LongestPath) or (Pos(';', Folder) > 0)) then begin
    Log(Format('PATH: left alone, since %s can''t be added to its %d characters.', [Folder, Length(Value)]));
    exit;
  end;

  if Changed = '' then
    Result := RegDeleteValue(Root, Key, PathValue)
  else if ValueType = TypeString then
    Result := RegWriteStringValue(Root, Key, PathValue, Changed)
  else
    Result := RegWriteExpandStringValue(Root, Key, PathValue, Changed);

  Log(Format('PATH: %d characters before, %d after, written: %d.', [Length(Value), Length(Changed), Ord(Result)]));
end;
