# Tests the installer that Build-Installer.ps1 built, by installing and uninstalling it for real, silently, in
# folders of its own under the temporary folder. It takes a minute or two. In parts, in this order:
#
#   PathCode     the code that edits PATH, on registry keys made for the test, before it touches the real PATH
#   CurrentUser  a whole install for this user alone: files, PATH, shortcut, File Explorer's menu, the installed
#                program's smoke check and --version, installing again, uninstalling
#   AllUsers     the same for every user, which needs administrator rights: Windows may ask for them several times
#   Settings     "Remove your settings too?", with a second installer that knows only folders made for the test
#
# It is safe on a computer someone works on. It doesn't start when Stilion is installed or running. It saves both
# PATHs, byte for byte, and the user's Stilion settings before it changes anything, and at the end, or as soon as
# something fails, it uninstalls what it installed, compares them and puts back what differs. It deletes nothing
# it didn't make.
#
#   ./installer/Test-Installer.ps1
#   ./installer/Test-Installer.ps1 -Part PathCode          only this part
#   ./installer/Test-Installer.ps1 -Verbose                each check as it passes
#   ./installer/Test-Installer.ps1 -CheckOnly              only says whether it could run, and installs nothing
#   ./installer/Test-Installer.ps1 -Restore <folder>       puts everything back after a run that was cut short,
#                                                          such as by a power cut; the run says the folder's name
#Requires -Version 7
[CmdletBinding(PositionalBinding = $false)]
param(
    # An empty value, as from a variable that isn't set, is refused: it must never mean the whole test.
    [ValidateNotNullOrEmpty()][string]$Installer,
    [ValidateSet("PathCode", "CurrentUser", "AllUsers", "Settings")]
    [string[]]$Part = @("PathCode", "CurrentUser", "AllUsers", "Settings"),
    [switch]$CheckOnly,
    [ValidateNotNullOrEmpty()][string]$Restore,
    # With -Restore, puts back only what belongs to every user. The script starts itself so, as administrator.
    [switch]$MachineOnly,
    [int]$TimeoutSeconds = 120
)
$ErrorActionPreference = "Stop"
if ($MachineOnly -and -not $Restore) { throw "-MachineOnly goes with -Restore." }
$root = Split-Path $PSScriptRoot -Parent
$testName = "Stilion.InstallerTest"
Add-Type -Path (Join-Path $PSScriptRoot "tests\RegistryBytes.cs")
Add-Type -Path (Join-Path $root "scripts\DesktopRunner.cs")
Import-Module (Join-Path $PSScriptRoot "InnoSetup.psm1") -Force

$appId = [regex]::Match((Get-Content (Join-Path $PSScriptRoot "stilion.iss") -Raw), 'AppId=\{(\{[0-9A-F-]+\})').Groups[1].Value
if (-not $appId) { throw "stilion.iss has no AppId." }
$uninstallKey = "Software\Microsoft\Windows\CurrentVersion\Uninstall\${appId}_is1"
$menuKeys = "*", "Directory", "Directory\Background", "Drive" | ForEach-Object { "Software\Classes\$_\shell\Stilion" }
$isElevated = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)

# What differs between an install for this user and one for every user.
$scopes = @{
    CurrentUser = @{
        Name = "CurrentUser"
        Option = "/CURRENTUSER"
        Elevated = $false
        Hive = [Microsoft.Win32.Registry]::CurrentUser
        EnvironmentKey = "Environment"
        Programs = [Environment]::GetFolderPath("Programs")
        DefaultFolder = "$env:LOCALAPPDATA\Programs\Oire\Stilion"
    }
    AllUsers = @{
        Name = "AllUsers"
        Option = "/ALLUSERS"
        Elevated = $true
        Hive = [Microsoft.Win32.Registry]::LocalMachine
        EnvironmentKey = "SYSTEM\CurrentControlSet\Control\Session Manager\Environment"
        Programs = [Environment]::GetFolderPath("CommonPrograms")
        DefaultFolder = "$env:ProgramFiles\Oire\Stilion"
    }
}
# The user's settings: roaming, then local.
$settingsFolders = [ordered]@{
    roaming = "$([Environment]::GetFolderPath("ApplicationData"))\Oire"
    local = "$([Environment]::GetFolderPath("LocalApplicationData"))\Oire"
}

$script:checks = 0
function Confirm-That($Condition, [string]$Claim) {
    if (-not $Condition) { throw "This isn't so: $Claim" }
    $script:checks++
    Write-Verbose $Claim
}

function Get-RegistryValue($Scope, [string]$Key, [string]$Name) {
    $opened = $Scope.Hive.OpenSubKey($Key)
    if ($opened) {
        try { $opened.GetValue($Name) } finally { $opened.Dispose() }
    }
}

function Test-RegistryKey($Scope, [string]$Key) {
    $opened = $Scope.Hive.OpenSubKey($Key)
    if ($opened) { $opened.Dispose() }
    [bool]$opened
}

# A value as it is stored: its type and its bytes, in a form that JSON keeps. $null when there is none.
function Read-StoredValue($Hive, [string]$Key, [string]$Name) {
    $opened = $Hive.OpenSubKey($Key)
    if (-not $opened) { return }
    try {
        $type = 0
        $bytes = [RegistryBytes]::Read($opened, $Name, [ref]$type)
        if ($null -ne $bytes) { [pscustomobject]@{ Type = $type; Data = [Convert]::ToBase64String($bytes) } }
    } finally {
        $opened.Dispose()
    }
}

function Write-StoredValue($Hive, [string]$Key, [string]$Name, $Value) {
    $opened = $Hive.OpenSubKey($Key, $true)
    try {
        if ($null -eq $Value) {
            $opened.DeleteValue($Name, $false)
        } else {
            [RegistryBytes]::Write($opened, $Name, $Value.Type, [Convert]::FromBase64String($Value.Data))
        }
    } finally {
        $opened.Dispose()
    }
}

function Read-Path($Scope) { Read-StoredValue $Scope.Hive $Scope.EnvironmentKey "Path" }

function Get-Text($Value) {
    if ($null -eq $Value) { return "" }
    [Text.Encoding]::Unicode.GetString([Convert]::FromBase64String($Value.Data)).TrimEnd([char]0)
}

function ConvertTo-StoredText([int]$Type, [string]$Text) {
    [pscustomobject]@{ Type = $Type; Data = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes("$Text`0")) }
}

function Test-SameValue($First, $Second) {
    if ($null -eq $First -or $null -eq $Second) { return $null -eq $First -and $null -eq $Second }
    $First.Type -eq $Second.Type -and $First.Data -ceq $Second.Data
}

# What an install leaves in a scope outside its folder, each with what says whose it is: a path in the folder it
# was installed in.
function Get-Traces($Scope) {
    if (Test-RegistryKey $Scope $uninstallKey) {
        $location = Get-RegistryValue $Scope $uninstallKey "InstallLocation"
        [pscustomobject]@{ Kind = "key"; Place = $uninstallKey; Owner = $location }
    }
    foreach ($key in $menuKeys) {
        if (Test-RegistryKey $Scope $key) {
            $command = "$(Get-RegistryValue $Scope "$key\command" '')".TrimStart('"')
            [pscustomobject]@{ Kind = "key"; Place = $key; Owner = $command }
        }
    }
    $shortcut = "$($Scope.Programs)\Oire\Stilion.lnk"
    if (Test-Path $shortcut) {
        [pscustomobject]@{ Kind = "shortcut"; Place = $shortcut; Owner = (Get-ShortcutProperty $shortcut "System.Link.TargetParsingPath") }
    }
}

function Get-ShortcutProperty([string]$Path, [string]$Property) {
    $folder = (New-Object -ComObject Shell.Application).NameSpace((Split-Path $Path -Parent))
    $folder.ParseName((Split-Path $Path -Leaf)).ExtendedProperty($Property)
}

# Each file under a folder with its hash.
function Get-FileHashes([string]$Folder) {
    $hashes = @{}
    if (Test-Path -LiteralPath $Folder) {
        foreach ($file in Get-ChildItem -LiteralPath $Folder -Recurse -File -Force) {
            $hashes[[IO.Path]::GetRelativePath($Folder, $file.FullName)] = (Get-FileHash -LiteralPath $file.FullName).Hash
        }
    }
    $hashes
}

# Runs a program to its end and gives its exit code.
function Invoke-Program([string]$Path, [string[]]$Arguments, [bool]$Elevated) {
    $options = @{ FilePath = $Path; ArgumentList = $Arguments; PassThru = $true; WindowStyle = "Hidden" }
    if ($Elevated -and -not $isElevated) { $options.Verb = "RunAs" }
    $process = Start-Process @options
    # Opening the handle now keeps the exit code readable after the process has gone.
    $null = $process.Handle
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        throw "$(Split-Path $Path -Leaf) didn't end within $TimeoutSeconds seconds. It may still be running (process $($process.Id))."
    }
    $process.ExitCode
}

$script:logNumber = 0
function New-LogOption {
    $script:logNumber++
    "/LOG=`"$work\logs\$script:logNumber.log`""
}

function Install-Stilion([string]$Setup, $Scope, [string]$Folder, [string]$Tasks) {
    $exitCode = Invoke-Program $Setup -Elevated $Scope.Elevated -Arguments @(
        "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/SP-", $Scope.Option, "/LANG=en",
        "/DIR=`"$Folder`"", "/MERGETASKS=`"$Tasks`"", (New-LogOption)
    )
    if ($exitCode -ne 0) { throw "The installer ended with $exitCode. Its log is the last one in $work\logs." }
}

function Uninstall-Stilion($Scope, [string]$Folder, [string[]]$Options = @()) {
    Invoke-Program "$Folder\unins000.exe" -Elevated $Scope.Elevated -Arguments (
        @("/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", (New-LogOption)) + $Options
    )
    # A copy of the uninstaller deletes the last files just after the uninstaller itself has ended.
    for ($i = 0; $i -lt 100 -and (Test-Path "$Folder\unins000.exe"); $i++) { Start-Sleep -Milliseconds 100 }
}

# Runs a program without a window, with the PATH that Windows gives programs started from now on.
function Invoke-WithNewPath([string]$Program, [string]$Arguments) {
    $start = [Diagnostics.ProcessStartInfo]::new($Program, $Arguments)
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.WorkingDirectory = $work
    $start.Environment["PATH"] = @($scopes.AllUsers, $scopes.CurrentUser | ForEach-Object {
        [Environment]::ExpandEnvironmentVariables((Get-Text (Read-Path $_)))
    }) -join ";"
    $process = [Diagnostics.Process]::Start($start)
    try {
        $output = $process.StandardOutput.ReadToEndAsync()
        if (-not $process.WaitForExit(30000)) {
            $process.Kill($true)
            throw "$Program $Arguments didn't end within 30 seconds."
        }
        $output.GetAwaiter().GetResult().Trim()
    } finally {
        $process.Dispose()
    }
}

# --- Saving, comparing and putting back ---

function Save-State {
    New-Item -ItemType Directory -Force "$work\logs", "$work\settings" | Out-Null
    $state = [ordered]@{ Folders = @{} }
    foreach ($scope in $scopes.Values) { $state[$scope.Name] = Read-Path $scope }
    foreach ($name in $settingsFolders.Keys) {
        $state.Folders[$name] = Test-Path $settingsFolders[$name]
        $own = "$($settingsFolders[$name])\Stilion"
        if (Test-Path $own) { Copy-Item -LiteralPath $own "$work\settings\$name" -Recurse -Force }
    }
    $state.RegistryCompanyKey = Test-RegistryKey $scopes.CurrentUser "Software\Oire"
    $state | ConvertTo-Json -Depth 4 | Set-Content "$work\state.json"
}

# Takes out of a scope what an uninstaller left there, if it is this test's, and puts its PATH back if it differs.
# Gives a line for each thing it had to do.
function Restore-Scope($Scope, $State) {
    foreach ($trace in @(Get-Traces $Scope)) {
        if (-not "$($trace.Owner)".StartsWith("$work\", [StringComparison]::OrdinalIgnoreCase)) { continue }
        if ($trace.Kind -eq "key") {
            $Scope.Hive.DeleteSubKeyTree($trace.Place, $false)
        } else {
            Remove-Item -LiteralPath $trace.Place
            $folder = Split-Path $trace.Place -Parent
            if (-not (Get-ChildItem -LiteralPath $folder -Force)) { Remove-Item -LiteralPath $folder }
        }
        "Deleted what was left of the test's install: $($trace.Place)"
    }
    $saved = $State.($Scope.Name)
    $now = Read-Path $Scope
    if (-not (Test-SameValue $saved $now)) {
        Write-StoredValue $Scope.Hive $Scope.EnvironmentKey "Path" $saved
        [RegistryBytes]::AnnounceEnvironmentChange()
        "PATH ($($Scope.Name)) was different and is as it was before again. It was: $(Get-Text $now)"
    }
}

# Uninstalls what is still installed, then puts back whatever still differs. Gives a line for each thing that
# shouldn't have been necessary.
function Restore-Everything($State) {
    foreach ($scope in $scopes.Values) {
        foreach ($uninstaller in @(Get-ChildItem "$work\$($scope.Name)*\*\unins000.exe" -ErrorAction Ignore)) {
            "Uninstalled what was still installed in $($uninstaller.DirectoryName)."
            try {
                $exitCode = Uninstall-Stilion $scope $uninstaller.DirectoryName
                if ($exitCode -ne 0) { "Its uninstaller ended with $exitCode." }
            } catch {
                "Its uninstaller failed: $_"
            }
        }
    }

    Restore-Scope $scopes.CurrentUser $State
    $machine = $scopes.AllUsers
    $isMachineDifferent = -not (Test-SameValue $State.AllUsers (Read-Path $machine)) -or
        @(Get-Traces $machine | Where-Object { "$($_.Owner)".StartsWith("$work\", [StringComparison]::OrdinalIgnoreCase) })
    if ($isMachineDifferent) {
        if ($isElevated) {
            Restore-Scope $machine $State
        } else {
            $exitCode = Invoke-Program (Get-Process -Id $PID).Path -Elevated $true -Arguments @(
                "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", "`"$PSCommandPath`"", "-Restore", "`"$work`"", "-MachineOnly"
            )
            Get-Content "$work\machine.txt" -ErrorAction Ignore
            if ($exitCode -ne 0) { "Putting back what belongs to every user failed." }
        }
    }

    $users = $scopes.CurrentUser.Hive
    if (Test-RegistryKey $scopes.CurrentUser "Software\Oire\$testName") { $users.DeleteSubKeyTree("Software\Oire\$testName") }
    if (-not $State.RegistryCompanyKey) {
        $company = $users.OpenSubKey("Software\Oire")
        $isEmpty = $company -and $company.SubKeyCount -eq 0 -and $company.ValueCount -eq 0
        if ($company) { $company.Dispose() }
        if ($isEmpty) { $users.DeleteSubKey("Software\Oire") }
    }

    foreach ($name in $settingsFolders.Keys) {
        $parent = $settingsFolders[$name]
        if (Test-Path "$parent\$testName") { Remove-Item -LiteralPath "$parent\$testName" -Recurse -Force }
        if (-not $State.Folders.$name -and (Test-Path $parent) -and -not (Get-ChildItem $parent -Force)) { Remove-Item $parent }
        $saved = "$work\settings\$name"
        $before = Get-FileHashes $saved
        $after = Get-FileHashes "$parent\Stilion"
        foreach ($file in $before.Keys | Where-Object { $before[$_] -ne $after[$_] }) {
            $target = "$parent\Stilion\$file"
            New-Item -ItemType Directory -Force (Split-Path $target -Parent) | Out-Null
            Copy-Item -LiteralPath "$saved\$file" $target -Force
            "Put back a file of your settings that was changed or gone: $target"
        }
        foreach ($file in $after.Keys | Where-Object { -not $before.ContainsKey($_) }) {
            "New in your settings, and left there: $parent\Stilion\$file"
        }
    }
}

# --- The parts ---

function Test-PathCode {
    $folder = "C:\Stilion test\bin"
    $key = "Software\Oire\$testName"
    $text = 1
    $expandable = 2
    $longest = 32766
    # What each PATH is before the folder is added, and after. "After" is left out when it must not change.
    $added = [ordered]@{
        "variables" = @{ Before = ConvertTo-StoredText $expandable "%SystemRoot%\system32;C:\A"; After = "%SystemRoot%\system32;C:\A;$folder" }
        "plain text" = @{ Before = ConvertTo-StoredText $text "C:\A;C:\B"; After = "C:\A;C:\B;$folder" }
        "semicolon at the end" = @{ Before = ConvertTo-StoredText $expandable "C:\A;"; After = "C:\A;$folder;" }
        "empty entries" = @{ Before = ConvertTo-StoredText $expandable ";;C:\A;;C:\B"; After = ";;C:\A;;C:\B;$folder" }
        "quotes" = @{ Before = ConvertTo-StoredText $expandable '"C:\A;B";C:\C'; After = "`"C:\A;B`";C:\C;$folder" }
        "similar names" = @{ Before = ConvertTo-StoredText $expandable "${folder}2;$folder\x;C:\Stilion test"; After = "${folder}2;$folder\x;C:\Stilion test;$folder" }
        "other scripts" = @{ Before = ConvertTo-StoredText $expandable "C:\Привет;C:\שלום"; After = "C:\Привет;C:\שלום;$folder" }
        "none" = @{ Before = $null; After = $folder }
        "long" = @{ Before = ConvertTo-StoredText $expandable ("C:\A" * 8000); After = ("C:\A" * 8000) + ";$folder" }
        "longest" = @{ Before = ConvertTo-StoredText $expandable ("x" * ($longest - $folder.Length - 1)); After = ("x" * ($longest - $folder.Length - 1)) + ";$folder" }
        "too long" = @{ Before = ConvertTo-StoredText $expandable ("x" * ($longest - $folder.Length)) }
        "not text" = @{ Before = [pscustomobject]@{ Type = 3; Data = "AQID" } }
        "there already" = @{ Before = ConvertTo-StoredText $expandable "C:\A;$folder\;C:\B"; After = "C:\A;$folder\;C:\B"; Off = "C:\A;C:\B" }
    }
    # What is left once the folder is taken off a PATH that others changed since.
    $removed = [ordered]@{
        "first" = @{ Before = ConvertTo-StoredText $expandable "$folder;C:\A;"; After = "C:\A;" }
        "between others" = @{ Before = ConvertTo-StoredText $text "C:\A;$folder;%X%"; After = "C:\A;%X%" }
        "twice, in quotes and capitals" = @{ Before = ConvertTo-StoredText $expandable "$($folder.ToUpperInvariant());C:\A;`"$folder\`""; After = "C:\A" }
        "not there" = @{ Before = ConvertTo-StoredText $expandable "C:\A;;${folder}2;"; After = "C:\A;;${folder}2;" }
    }

    Invoke-InnoSetup (Join-Path $PSScriptRoot "tests\PathEntryTests.iss") "/Q", "/O$work", "/FPathEntryTests"
    $users = $scopes.CurrentUser.Hive
    $run = {
        param([string]$Group, [string]$On)
        # It installs nothing, so it ends as a canceled installer does.
        $null = Invoke-Program "$work\PathEntryTests.exe" -Elevated $false -Arguments @(
            "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/KEY=`"$key\$Group`"", "/FOLDER=`"$folder`"", "/ON=$On", (New-LogOption)
        )
    }
    $create = {
        param([string]$Group, $Cases)
        foreach ($name in $Cases.Keys) {
            $users.CreateSubKey("$key\$Group\$name").Dispose()
            if ($Cases[$name].Before) { Write-StoredValue $users "$key\$Group\$name" "Path" $Cases[$name].Before }
        }
    }
    $check = {
        param([string]$Group, [string]$Name, $Expected, [string]$Result, [string]$Claim)
        $now = Read-StoredValue $users "$key\$Group\$Name" "Path"
        $isDone = Get-RegistryValue $scopes.CurrentUser "$key\$Group\$Name" "Result"
        Confirm-That ((Test-SameValue $Expected $now) -and $isDone -eq $Result) "$Claim ($Name)"
    }
    $expect = { param($Case) $null -eq $Case.After ? $Case.Before : (ConvertTo-StoredText ($Case.Before ? $Case.Before.Type : $expandable) $Case.After) }

    & $create "added" $added
    # Twice: installing again doesn't add the folder again.
    foreach ($time in "PATH gets the folder, and keeps the rest and its type", "PATH gets it only once") {
        & $run "added" "yes"
        foreach ($name in $added.Keys) {
            & $check "added" $name (& $expect $added[$name]) ($null -eq $added[$name].After ? "no" : "yes") $time
        }
    }
    & $run "added" "no"
    foreach ($name in $added.Keys) {
        $case = $added[$name]
        $before = $case.Off ? (ConvertTo-StoredText $case.Before.Type $case.Off) : $case.Before
        & $check "added" $name $before ($name -eq "not text" ? "no" : "yes") "PATH is as before once the folder is taken off"
    }

    & $create "removed" $removed
    & $run "removed" "no"
    foreach ($name in $removed.Keys) { & $check "removed" $name (& $expect $removed[$name]) "yes" "only the folder goes" }
}

# Whether PATH is what it was before with the folder at its end, once, and of the same type.
function Test-IsOnPath($Before, $Now, [string]$Folder) {
    $text = Get-Text $Before
    $expected = $text -eq "" ? $Folder : ($text.EndsWith(";") ? "$text$Folder;" : "$text;$Folder")
    $Now.Type -eq ($Before ? $Before.Type : 2) -and (Get-Text $Now) -ceq $expected
}

function Test-Scope($Scope) {
    $folder = "$work\$($Scope.Name) install\Stilion"
    $executable = "$folder\stilion.exe"
    $other = $scopes[$Scope.Name -eq "AllUsers" ? "CurrentUser" : "AllUsers"]
    $before = Read-Path $Scope
    $otherBefore = Read-Path $other

    Install-Stilion $Installer $Scope $folder "path,explorermenu"

    # Later phases add their files here.
    $expected = "bin\stilion", "bin\stilion.cmd", "LICENSE", "stilion.exe", "THIRD-PARTY-NOTICES.md", "unins000.dat", "unins000.exe"
    $files = @((Get-FileHashes $folder).Keys)
    Confirm-That (-not (Compare-Object $expected $files)) "the installed files are $($files -join ', ')"
    Confirm-That ((Get-Item $executable).VersionInfo.FileVersion -eq $version) "stilion.exe is version $version"
    Confirm-That (Test-IsOnPath $before (Read-Path $Scope) "$folder\bin") "bin is on PATH once, and PATH keeps its other entries and its type"
    Confirm-That (Test-SameValue $otherBefore (Read-Path $other)) "the other PATH ($($other.Name)) is untouched"
    Confirm-That ((Get-RegistryValue $Scope $uninstallKey "DisplayVersion") -eq $version) "Windows' list of installed apps has Stilion $version"
    $shortcut = "$($Scope.Programs)\Oire\Stilion.lnk"
    Confirm-That ((Get-ShortcutProperty $shortcut "System.Link.TargetParsingPath") -eq $executable -and
        (Get-ShortcutProperty $shortcut "System.AppUserModel.ID") -eq "Oire.Stilion") "the Start menu's shortcut has the identity Windows notifications need"
    foreach ($key in $menuKeys) {
        $argument = $key -like "*Background*" ? "%V" : "%1"
        Confirm-That ((Get-RegistryValue $Scope $key "") -eq "Open with Stilion" -and
            (Get-RegistryValue $Scope "$key\command" "") -eq "`"$executable`" `"$argument`"") "File Explorer's menu has the command: $key"
    }

    # On a desktop of its own, since it opens a window.
    $exitCode = [DesktopRunner]::Run("StilionInstaller-$PID", "`"$executable`" --smoke", $work, $TimeoutSeconds * 1000)
    Confirm-That ($exitCode -eq 0) "the installed stilion.exe passes its smoke check"
    $shells = [ordered]@{
        "cmd.exe" = "/d /s /c `"stilion --version`"", "/d /s /c `"stilion --version > version.txt & type version.txt`""
        "powershell.exe" = "-NoProfile -Command `"stilion --version`"", "-NoProfile -Command `"stilion --version > version.txt; Get-Content version.txt`""
        "$env:ProgramFiles\Git\bin\bash.exe" = "-c `"stilion --version`"", "-c `"stilion --version > version.txt && cat version.txt`""
    }
    foreach ($shell in $shells.Keys) {
        if ([IO.Path]::IsPathRooted($shell) -and -not (Test-Path $shell)) {
            Write-Host "Skipped: $shell isn't installed."
            continue
        }
        foreach ($arguments in $shells[$shell]) {
            Confirm-That ((Invoke-WithNewPath $shell $arguments) -eq $version) "$(Split-Path $shell -Leaf) $arguments prints the version"
        }
    }

    if ($Scope.Name -eq "CurrentUser") {
        Install-Stilion $Installer $Scope $folder "path,explorermenu"
        Confirm-That (Test-IsOnPath $before (Read-Path $Scope) "$folder\bin") "installed again, bin is still on PATH only once"
        Install-Stilion $Installer $Scope $folder "!path,!explorermenu"
        Confirm-That (Test-SameValue $before (Read-Path $Scope)) "installed again without the tasks, PATH is byte for byte as before"
        Confirm-That (-not ($menuKeys | Where-Object { Test-RegistryKey $Scope $_ })) "and File Explorer's menu has no command"
        Install-Stilion $Installer $Scope $folder "path,explorermenu"

        # Windows refuses to write to a running program's file. A file held open for reading alone is the same.
        $running = [IO.File]::Open($executable, "Open", "Read", "Read")
        try { $exitCode = Uninstall-Stilion $Scope $folder } finally { $running.Dispose() }
        Confirm-That ($exitCode -ne 0 -and (Test-Path $executable) -and (Test-IsOnPath $before (Read-Path $Scope) "$folder\bin")) "the uninstaller changes nothing while Stilion is running"
    }

    $exitCode = Uninstall-Stilion $Scope $folder
    Confirm-That ($exitCode -eq 0) "the uninstaller ends with success"
    Confirm-That (-not (Test-Path $folder)) "the installed folder is gone"
    Confirm-That (Test-SameValue $before (Read-Path $Scope)) "PATH is byte for byte as before"
    Confirm-That (-not (Get-Traces $Scope)) "the shortcut, the menu's commands and the entry among the installed apps are gone"
}

# With an installer built for the test, whose uninstaller knows the settings under another name than Stilion's: the
# user's own can't be reached, whatever goes wrong.
function Test-Settings {
    $scope = $scopes.CurrentUser
    $folder = "$work\CurrentUser settings\Stilion"
    Invoke-InnoSetup (Join-Path $PSScriptRoot "stilion.iss") "/Q", "/DSettingsFolder=$testName", "/O$work", "/Fsettings-test"
    $settings = $settingsFolders.Values | ForEach-Object { "$_\$testName" }
    foreach ($path in $settings) {
        New-Item -ItemType Directory "$path\session\backups" -Force | Out-Null
        Set-Content "$path\settings.json" "{}"
        Set-Content "$path\session\backups\1.txt" "Not saved yet"
        Set-ItemProperty "$path\session\backups\1.txt" IsReadOnly $true
    }

    Install-Stilion "$work\settings-test.exe" $scope $folder "!path,!explorermenu"
    Confirm-That ((Uninstall-Stilion $scope $folder) -eq 0) "the uninstaller ends with success"
    foreach ($path in $settings) { Confirm-That ((Get-FileHashes $path).Count -eq 2) "the settings stay when the answer is No: $path" }

    Install-Stilion "$work\settings-test.exe" $scope $folder "!path,!explorermenu"
    Confirm-That ((Uninstall-Stilion $scope $folder "/REMOVESETTINGS") -eq 0) "the uninstaller ends with success"
    foreach ($path in $settings) { Confirm-That (-not (Test-Path $path)) "the settings go when the answer is Yes: $path" }
}

# --- The run ---

if ($Restore) {
    $work = (Resolve-Path $Restore).Path
    $state = Get-Content "$work\state.json" -Raw | ConvertFrom-Json
    if ($MachineOnly) {
        Restore-Scope $scopes.AllUsers $state | Set-Content "$work\machine.txt"
        exit 0
    }
    $script:logNumber = 100
    Restore-Everything $state | Write-Host
    Write-Host "Everything is as it was before the test. The saved PATHs and settings are still in $work; delete it once you have checked."
    exit 0
}

if (-not $Installer) {
    $built = @(Get-ChildItem (Join-Path $PSScriptRoot "Output\stilion-v*-setup.exe") -ErrorAction Ignore)
    if ($built.Count -ne 1) { throw "There is no installer to test. Run ./installer/Build-Installer.ps1 first." }
    $Installer = $built[0].FullName
}
$Installer = (Resolve-Path $Installer).Path
$version = (Get-Item $Installer).VersionInfo.FileVersion.Trim()
$null = Find-InnoSetup

if ("Settings" -in $Part) {
    $published = Get-Item (Join-Path $root "artifacts\publish\stilion.exe") -ErrorAction Ignore
    if ($published.VersionInfo.FileVersion -ne $version) {
        throw "artifacts/publish has no stilion.exe of version $version. Run ./installer/Build-Installer.ps1 first."
    }
}

$obstacles = @(
    foreach ($scope in $scopes.Values) {
        Get-Traces $scope | ForEach-Object { "Stilion is installed ($($scope.Name)): $($_.Place)" }
        if (Test-Path $scope.DefaultFolder) { "Stilion is installed ($($scope.Name)): $($scope.DefaultFolder)" }
    }
    if (Get-Process stilion -ErrorAction Ignore) { "Stilion is running." }
    $settingsFolders.Values | ForEach-Object { "$_\$testName" } | Where-Object { Test-Path $_ } |
        ForEach-Object { "An earlier test was cut short and left $_. Run -Restore with the folder it named." }
    if (Test-RegistryKey $scopes.CurrentUser "Software\Oire\$testName") {
        "An earlier test was cut short and left the registry key HKEY_CURRENT_USER\Software\Oire\$testName. Run -Restore with the folder it named."
    }
)
if ($obstacles.Count -gt 0) { throw "The test can't run, and has changed nothing:`n$($obstacles -join "`n")" }

$work = Join-Path ([IO.Path]::GetTempPath().TrimEnd("\")) "stilion-installer-test-$([guid]::NewGuid().ToString('N').Substring(0, 8))"
$watch = [Diagnostics.Stopwatch]::StartNew()
Save-State
$state = Get-Content "$work\state.json" -Raw | ConvertFrom-Json
Write-Host "Both PATHs and the user's settings are saved in $work."

$failure = $null
$repairs = @()
try {
    if ($CheckOnly) {
        Write-Host "Nothing stands in the way of testing $Installer (version $version)."
    } else {
        Write-Host "If the test is cut short, run: ./installer/Test-Installer.ps1 -Restore `"$work`""
        foreach ($name in "PathCode", "CurrentUser", "AllUsers", "Settings" | Where-Object { $_ -in $Part }) {
            $script:checks = 0
            $started = $watch.Elapsed
            switch ($name) {
                "PathCode" { Test-PathCode }
                "Settings" { Test-Settings }
                default { Test-Scope $scopes[$name] }
            }
            Write-Host "${name}: $script:checks checks passed in $([int]($watch.Elapsed - $started).TotalSeconds) seconds."
        }
    }
} catch {
    $failure = $_
} finally {
    # Also after Ctrl+C.
    $repairs = @(Restore-Everything $state)
    $repairs | Write-Host
}

if ($failure -or $repairs.Count -gt 0) {
    Write-Host "The logs, and the PATHs and settings as they were, are in $work."
    throw ($failure ? "$failure" : "The test left something behind, which has been put right: see above.")
}
Remove-Item -LiteralPath $work -Recurse -Force
Write-Host "Both PATHs and the user's settings are byte for byte as they were."
Write-Host ($CheckOnly ? "Checked in $([int]$watch.Elapsed.TotalSeconds) seconds. Nothing was installed." :
    "The installer passed: $($Part -join ', '), in $([int]$watch.Elapsed.TotalSeconds) seconds.")
