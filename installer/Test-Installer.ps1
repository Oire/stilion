# Tests the installer that Build-Installer.ps1 built, by installing and uninstalling it for real, silently, in
# folders of its own: under the temporary folder, and for every user in Program Files\Stilion.InstallerTest, which only
# administrators can change. It takes a minute or two. In parts, in this order:
#
#   PathCode     the code that edits PATH, on registry keys made for the test, before it touches the real PATH
#   CurrentUser  a whole install for this user alone: files, PATH, shortcut, File Explorer's menu, Open with, the
#                kinds of files, the installed program's smoke check and --version, installing again, uninstalling, with
#                what Stilion registered for types of files
#   AllUsers     the same for every user, which needs administrator rights: Windows may ask for them several times
#   Settings     "Remove your settings too?", with a second installer that knows only folders made for the test
#
# It is safe on a computer someone works on. It doesn't start when Stilion is installed or running. It saves both
# PATHs, byte for byte, and the user's Stilion settings before it changes anything, and at the end, or as soon as
# something fails, it uninstalls what it installed, compares them and puts back what differs. It deletes nothing
# it didn't make.
#
# Start it from an ordinary PowerShell, not as administrator: it asks Windows for those rights where it needs them, and
# never gives them to a file that another program could have changed meanwhile (tests\TestSteps.ps1).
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
    [int]$TimeoutSeconds = 120
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$testName = "Stilion.InstallerTest"
Add-Type -Path (Join-Path $root "scripts\DesktopRunner.cs")
Import-Module (Join-Path $PSScriptRoot "InnoSetup.psm1") -Force

$script = Get-Content (Join-Path $PSScriptRoot "stilion.iss") -Raw
$appId = [regex]::Match($script, 'AppId=\{(\{[0-9A-F-]+\})').Groups[1].Value
if (-not $appId) { throw "stilion.iss has no AppId." }
# The extensions that have Stilion in their Open with.
$openWithTypes = [regex]::Matches([regex]::Match($script, '(?s)#define OpenWithTypes (.+?)\r?\n\r?\n').Value, '\.\w+').Value
if (-not $openWithTypes) { throw "stilion.iss has no OpenWithTypes." }
# What File Explorer calls a file of each kind, in English, the language the test installs in.
$typeNames = @{}
foreach ($line in Get-Content (Join-Path $PSScriptRoot "Languages\Custom.en.isl")) {
    if ($line -match '^FileType(\w+)=(.+)$') { $typeNames[$Matches[1]] = $Matches[2] }
}
# Read once: what runs here is what runs as administrator too.
$registryBytes = Get-Content (Join-Path $PSScriptRoot "tests\RegistryBytes.cs") -Raw
$steps = Get-Content (Join-Path $PSScriptRoot "tests\TestSteps.ps1") -Raw
Add-Type -TypeDefinition $registryBytes
. ([scriptblock]::Create($steps))

if ([Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "This PowerShell runs as administrator, and so would every program the test starts. Use an ordinary one."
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

function ConvertTo-StoredText([int]$Type, [string]$Text) {
    [pscustomobject]@{ Type = $Type; Data = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes("$Text`0")) }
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

# Runs a step of tests\TestSteps.ps1 as administrator, and gives its exit code.
function Invoke-AsAdministrator([string]$Step) {
    if (-not (Test-IsPowerShellProtected)) { throw "Any program could change the PowerShell in $PSHOME, so it isn't run as administrator." }
    # Longer than the installer may take.
    $exitCode = Invoke-Program "$PSHOME\pwsh.exe" (
        New-AdministratorArguments $Step "$work\administrator.ps1" $steps $registryBytes
    ) -Verb "RunAs" -Seconds ($TimeoutSeconds + 60)
    if ($exitCode -eq $fileChanged) { throw "A file of the test changed while it ran, so nothing was done with it as administrator." }
    if ($exitCode -eq $stepFailed) {
        throw "A step that runs as administrator failed: $(Get-Content "$machineFolder\error.txt" -Raw -ErrorAction Ignore)"
    }
    $exitCode
}

# Whether only administrators can change the PowerShell that runs this.
function Test-IsPowerShellProtected { $PSHOME.StartsWith("$programFiles\", [StringComparison]::OrdinalIgnoreCase) }

$script:logNumber = 0
function New-LogPath {
    $script:logNumber++
    "$work\logs\$script:logNumber.log"
}

function Install-Stilion([string]$Setup, $Scope, [string]$Folder, [string]$Tasks) {
    $exitCode = if ($Scope.Elevated) {
        Invoke-AsAdministrator "Install-ForEveryUser $(ConvertTo-Literal $Setup) '$installerHash' '$Tasks'"
    } else {
        Invoke-Setup $Setup $Scope $Folder $Tasks (New-LogPath)
    }
    if ($exitCode -ne 0) { throw "The installer ended with $exitCode. Its log is in $work\logs." }
}

function Uninstall-Stilion($Scope, [string]$Folder, [string[]]$Options = @()) {
    if ($Scope.Elevated) { Invoke-AsAdministrator "Uninstall-ForEveryUser" } else { Invoke-Uninstaller $Folder (New-LogPath) $Options }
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

# Where this run keeps everything of the test but what is for every user.
function Set-WorkFolder([string]$Folder) {
    $script:work = $Folder
    $scopes.CurrentUser.TestFolder = $Folder
    $scopes.CurrentUser.InstallFolder = "$Folder\CurrentUser install\Stilion"
}

function Save-State {
    New-Item -ItemType Directory -Force "$work\logs", "$work\settings" | Out-Null
    # Windows itself makes this key once the user has chosen Stilion's file in Open with, and it stays when Stilion is
    # uninstalled. An install for this user alone writes over it, and its uninstaller deletes it.
    if (Test-RegistryKey $scopes.CurrentUser $openWithKey) {
        $null = & "$env:SystemRoot\System32\reg.exe" export "HKCU\$openWithKey" "$work\open-with.reg" /y
        if ($LASTEXITCODE -ne 0) { throw "What Windows keeps of Stilion in Open with couldn't be saved." }
    }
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

# Uninstalls what is still installed, then puts back whatever still differs. Gives a line for each thing that
# shouldn't have been necessary.
function Restore-Everything($State) {
    foreach ($uninstaller in @(Get-ChildItem "$work\CurrentUser*\*\unins000.exe" -ErrorAction Ignore)) {
        "Uninstalled what was still installed in $($uninstaller.DirectoryName)."
        try {
            $exitCode = Uninstall-Stilion $scopes.CurrentUser $uninstaller.DirectoryName
            if ($exitCode -ne 0) { "Its uninstaller ended with $exitCode." }
        } catch {
            "Its uninstaller failed: $_"
        }
    }
    Restore-Scope $scopes.CurrentUser $State
    if ((Test-Path "$work\open-with.reg") -and -not (Test-RegistryKey $scopes.CurrentUser $openWithKey)) {
        $null = & "$env:SystemRoot\System32\reg.exe" import "$work\open-with.reg" 2>&1
        if ($LASTEXITCODE -ne 0) { "What Windows kept of Stilion in Open with couldn't be put back. It is in $work\open-with.reg" }
    }
    Restore-AllUsers $State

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

# The same for what belongs to every user. All of it is the test's only while the test's folder is there, whose own copy
# of PATH is the one put back.
function Restore-AllUsers($State) {
    $scope = $scopes.AllUsers
    if (Test-Path $machineFolder) {
        try {
            New-Item -ItemType Directory -Force "$work\logs\AllUsers" | Out-Null
            Copy-Item "$machineFolder\logs\*" "$work\logs\AllUsers" -Force
            if (Test-Path "$($scope.InstallFolder)\unins000.exe") {
                "Uninstalled what was still installed in $($scope.InstallFolder)."
            } elseif (Test-Path "$machineFolder\state.json") {
                Restore-Scope $scope (Get-Content "$machineFolder\state.json" -Raw | ConvertFrom-Json) -ListOnly
            }
            $null = Invoke-AsAdministrator "Restore-ForEveryUser"
        } catch {
            "Putting back what belongs to every user failed: $_"
        }
        if (Test-Path $machineFolder) {
            "This is still there, and maybe what was installed from it: $machineFolder. Run: ./installer/Test-Installer.ps1 -Restore `"$work`""
            return
        }
    }
    if (-not (Test-SameValue $State.AllUsers (Read-Path $scope))) {
        "PATH (AllUsers) isn't what it was when the test began, and it isn't the test that changed it, so it stays. It was: $(Get-Text $State.AllUsers)"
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
        $null = Invoke-Program "$work\PathEntryTests.exe" @(
            "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/KEY=`"$key\$Group`"", "/FOLDER=`"$folder`"", "/ON=$On", "/LOG=`"$(New-LogPath)`""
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
    $folder = $Scope.InstallFolder
    $executable = "$folder\stilion.exe"
    $other = $scopes[$Scope.Name -eq "AllUsers" ? "CurrentUser" : "AllUsers"]
    $before = Read-Path $Scope
    $otherBefore = Read-Path $other
    $associations = Get-Associations $Scope $openWithTypes

    Install-Stilion $Installer $Scope $folder "path,explorermenu"
    Confirm-That (-not (Get-Process stilion -ErrorAction Ignore)) "a silent installation starts no Stilion, nor its page for choosing files"

    # Later phases add their files here.
    $expected = "bin\stilion", "bin\stilion.cmd", "LICENSE", "rg.exe", "stilion.exe", "THIRD-PARTY-NOTICES.md", "unins000.dat", "unins000.exe"
    $files = @((Get-FileHashes $folder).Keys)
    Confirm-That (-not (Compare-Object $expected $files)) "the installed files are $($files -join ', ')"
    Confirm-That ((Get-Item $executable).VersionInfo.FileVersion -eq $version) "stilion.exe is version $version"
    Confirm-That ((Get-FileHash "$folder\rg.exe").Hash -eq (Get-FileHash $ripgrep).Hash) "rg.exe is the ripgrep that Get-Ripgrep.ps1 checked"
    Confirm-That (Test-IsOnPath $before (Read-Path $Scope) "$folder\bin") "bin is on PATH once, and PATH keeps its other entries and its type"
    Confirm-That (Test-SameValue $otherBefore (Read-Path $other)) "the other PATH ($($other.Name)) is untouched"
    Confirm-That ((Get-RegistryValue $Scope $uninstallKey "DisplayName") -eq "Stilion $version" -and
        (Get-RegistryValue $Scope $uninstallKey "DisplayVersion") -eq $version) "Windows' list of installed apps has Stilion $version, the version in its name too"
    $shortcut = "$($Scope.Programs)\Oire\Stilion.lnk"
    Confirm-That ((Get-ShortcutProperty $shortcut "System.Link.TargetParsingPath") -eq $executable -and
        (Get-ShortcutProperty $shortcut "System.AppUserModel.ID") -eq "Oire.Stilion") "the Start menu's shortcut has the identity Windows notifications need"
    foreach ($key in $menuKeys) {
        $argument = $key -like "*Background*" ? "%V" : "%1"
        Confirm-That ((Get-RegistryValue $Scope $key "") -eq "Open with Stilion" -and
            (Get-RegistryValue $Scope "$key\command" "") -eq "`"$executable`" `"$argument`"") "File Explorer's menu has the command: $key"
    }
    Confirm-That ((Get-RegistryValue $Scope $openWithKey "FriendlyAppName") -eq "Stilion Code Editor" -and
        (Get-RegistryValue $Scope "$openWithKey\DefaultIcon" "") -eq "$executable,0" -and
        (Get-RegistryValue $Scope "$openWithKey\shell\open\command" "") -eq "`"$executable`" `"%1`"") "Open with has Stilion, with its name, its icon and its command"
    $types = @(Get-RegistryValueNames $Scope "$openWithKey\SupportedTypes")
    Confirm-That (-not (Compare-Object $openWithTypes $types)) "Open with has it for the $($openWithTypes.Count) kinds of files of stilion.iss"
    foreach ($key in $kindKeys) {
        $typeName = $typeNames[$key.Substring($key.LastIndexOf(".") + 1)]
        Confirm-That ($typeName -and (Get-RegistryValue $Scope $key "") -ceq $typeName -and
            (Get-RegistryValue $Scope "$key\DefaultIcon" "") -eq "$executable,0" -and
            (Get-RegistryValue $Scope "$key\shell\open\command" "") -eq "`"$executable`" `"%1`"") "Windows knows Stilion's kind of file, with its name, its icon and its command: $key"
    }
    Confirm-That ((Get-Associations $Scope $openWithTypes) -ceq $associations) "no extension has Stilion registered, so files open as before"

    # On a desktop of its own, since it opens a window. With rg.exe beside stilion.exe, the check also searches with it.
    $exitCode = [DesktopRunner]::Run("StilionInstaller-$PID", "`"$executable`" --smoke", $work, $TimeoutSeconds * 1000)
    Confirm-That ($exitCode -eq 0) "the installed stilion.exe passes its smoke check, and finds the rg.exe beside it"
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

    # What the user had Stilion open, as Stilion registers it. Installed for everyone, it stays when another installation
    # opens it, which is pretended here: a ProgID for this user alone.
    $user = $scopes.CurrentUser
    if ($Scope.Name -eq "AllUsers") {
        Set-RegistryValue $user "$($kindKeys[-1])\shell\open\command" "" "`"$($user.TestFolder)\stilion.exe`" `"%1`""
    }
    Add-TestAssociations $user
    $registered = @(Get-TestAssociations $user) -join "; "

    $exitCode = Uninstall-Stilion $Scope $folder
    Confirm-That ($exitCode -eq 0) "the uninstaller ends with success"
    Confirm-That (-not (Test-Path $folder)) "the installed folder is gone"
    Confirm-That (Test-SameValue $before (Read-Path $Scope)) "PATH is byte for byte as before"
    Confirm-That (-not (Get-Traces $Scope)) "the shortcut, the menu's commands, Open with's, the kinds of files and the entry among the installed apps are gone"
    $left = @(Get-TestAssociations $user) -join "; "
    if ($Scope.Name -eq "AllUsers") {
        Confirm-That ($left -ceq $registered) "what another installation of Stilion opens stays registered"
        $user.Hive.DeleteSubKeyTree($kindKeys[-1])
    } else {
        Confirm-That ($left -ceq "$($testExtensions[1]) [Other.File]") "what Stilion registered for types of files is gone, and another program's is still there"
    }
    $null = Remove-TestAssociations $user
    Confirm-That ((Get-Associations $Scope $openWithTypes) -ceq $associations) "files open in the programs they did before"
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
    Set-WorkFolder (Resolve-Path $Restore).Path
    $state = Get-Content "$work\state.json" -Raw | ConvertFrom-Json
    $script:logNumber = 100
    Restore-Everything $state | Write-Host
    if (Test-Path $machineFolder) { throw "Not everything is as it was before the test: see above." }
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
$ripgrep = Join-Path $root "artifacts\tools\ripgrep\win-x64\rg.exe"
if (-not (Test-Path $ripgrep)) { throw "There is no $ripgrep. Run ./installer/Build-Installer.ps1 first." }
$installerHash = (Get-FileHash $Installer -Algorithm SHA256).Hash
$null = Find-InnoSetup

if ("Settings" -in $Part) {
    $published = Get-Item (Join-Path $root "artifacts\publish\stilion.exe") -ErrorAction Ignore
    if ($published.VersionInfo.FileVersion -ne $version) {
        throw "artifacts/publish has no stilion.exe of version $version. Run ./installer/Build-Installer.ps1 first."
    }
}

$obstacles = @(
    foreach ($scope in $scopes.Values) {
        # What Windows made of the user's own choice in Open with has no name. It's saved, and put back.
        $isNamed = [bool](Get-RegistryValue $scope $openWithKey "FriendlyAppName")
        Get-Traces $scope | Where-Object { $_.Place -ne $openWithKey -or $isNamed } | ForEach-Object { "Stilion is installed ($($scope.Name)): $($_.Place)" }
        if (Test-Path $scope.DefaultFolder) { "Stilion is installed ($($scope.Name)): $($scope.DefaultFolder)" }
    }
    # The uninstaller would take them away.
    if (Test-RegistryKey $scopes.CurrentUser $capabilitiesKey) {
        "Stilion is registered for some of your files: HKEY_CURRENT_USER\$capabilitiesKey. Its uninstaller takes that away, when it isn't run with another account's password."
    }
    if (Get-Process stilion -ErrorAction Ignore) { "Stilion is running." }
    if (Test-Path $machineFolder) { "An earlier test was cut short and left $machineFolder. Run -Restore with the folder it named." }
    if ("AllUsers" -in $Part -and -not (Test-IsPowerShellProtected)) {
        "The part AllUsers runs PowerShell as administrator, and any program could change the one in $PSHOME. Install PowerShell for every user, or leave that part out with -Part."
    }
    $settingsFolders.Values | ForEach-Object { "$_\$testName" } | Where-Object { Test-Path $_ } |
        ForEach-Object { "An earlier test was cut short and left $_. Run -Restore with the folder it named." }
    if (Test-RegistryKey $scopes.CurrentUser "Software\Oire\$testName") {
        "An earlier test was cut short and left the registry key HKEY_CURRENT_USER\Software\Oire\$testName. Run -Restore with the folder it named."
    }
)
if ($obstacles.Count -gt 0) { throw "The test can't run, and has changed nothing:`n$($obstacles -join "`n")" }

Set-WorkFolder (Join-Path ([IO.Path]::GetTempPath().TrimEnd("\")) "stilion-installer-test-$([guid]::NewGuid().ToString('N').Substring(0, 8))")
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
    throw ($failure ? "$failure" : "Not everything was as it was before once the parts had ended: see above.")
}
Remove-Item -LiteralPath $work -Recurse -Force
Write-Host "Both PATHs and the user's settings are byte for byte as they were."
Write-Host ($CheckOnly ? "Checked in $([int]$watch.Elapsed.TotalSeconds) seconds. Nothing was installed." :
    "The installer passed: $($Part -join ', '), in $([int]$watch.Elapsed.TotalSeconds) seconds.")
