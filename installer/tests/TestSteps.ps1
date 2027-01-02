# What Test-Installer.ps1 also runs as administrator: the steps that install and uninstall for every user and put
# back what belongs to everyone, and what they need. The script reads this file once, as it starts, and hands that text
# to the PowerShell that runs as administrator (Invoke-AsAdministrator).
#
# Any program the user runs can change the user's own files, the temporary folder's among them, and must not get
# administrator rights by changing one this test uses. So what is installed for every user, its uninstaller, the
# installer's copy, the saved PATH and the logs are in $machineFolder, which only administrators can write to, and what
# comes from elsewhere is read once and used only with the hash it had as the test started.
#
# It needs $testName, $appId and $TimeoutSeconds, and the type RegistryBytes.

$uninstallKey = "Software\Microsoft\Windows\CurrentVersion\Uninstall\${appId}_is1"
$menuKeys = "*", "Directory", "Directory\Background", "Drive" | ForEach-Object { "Software\Classes\$_\shell\Stilion" }
$openWithKey = "Software\Classes\Applications\stilion.exe"
# The ProgID of each kind of file Stilion can be made to open.
$kindKeys = "PlainText", "Markup", "Data", "Xml", "SqlAndPatches", "CSharp", "FSharpAndVisualBasic", "CAndCpp",
    "JavaKotlinAndScala", "RustAndGo", "Php", "WebStylesAndScripts", "WebTemplates", "Scripts", "OtherLanguages",
    "OtherExtensions" | ForEach-Object { "Software\Classes\Oire.Stilion.$_" }
# Where Stilion lists the types of files the user had it registered for, and types made up for the test.
$capabilitiesKey = "Software\Oire\Stilion\Capabilities"
$testExtensions = ".stilion-installer-test", ".stilion-installer-test-shared"

# Windows' own answer: the user can give the environment variable another value.
$programFiles = [Environment]::GetFolderPath("ProgramFiles")
if (-not $programFiles) { throw "Windows doesn't say where Program Files is." }
# Beside the real programs, never in Oire's folder, which has the user's own Stilion and Oire's other applications.
$machineFolder = "$programFiles\$testName"

# What differs between an install for this user and one for every user. TestFolder holds everything the test makes;
# this user's isn't known here.
$scopes = @{
    CurrentUser = @{
        Name = "CurrentUser"
        Option = "/CURRENTUSER"
        Elevated = $false
        Hive = [Microsoft.Win32.Registry]::CurrentUser
        EnvironmentKey = "Environment"
        Programs = [Environment]::GetFolderPath("Programs")
        DefaultFolder = "$([Environment]::GetFolderPath("LocalApplicationData"))\Programs\Oire\Stilion"
    }
    AllUsers = @{
        Name = "AllUsers"
        Option = "/ALLUSERS"
        Elevated = $true
        Hive = [Microsoft.Win32.Registry]::LocalMachine
        EnvironmentKey = "SYSTEM\CurrentControlSet\Control\Session Manager\Environment"
        Programs = [Environment]::GetFolderPath("CommonPrograms")
        DefaultFolder = "$programFiles\Oire\Stilion"
        TestFolder = $machineFolder
        InstallFolder = "$machineFolder\Stilion"
    }
}

# What a step ends with when it didn't get as far as the installer, whose own exit codes are small.
$stepFailed = 100
$fileChanged = 101

function Get-RegistryValue($Scope, [string]$Key, [string]$Name) {
    $opened = $Scope.Hive.OpenSubKey($Key)
    if ($opened) {
        try { $opened.GetValue($Name) } finally { $opened.Dispose() }
    }
}

function Get-RegistryValueNames($Scope, [string]$Key) {
    $opened = $Scope.Hive.OpenSubKey($Key)
    if ($opened) {
        try { $opened.GetValueNames() } finally { $opened.Dispose() }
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
    foreach ($key in $menuKeys + $openWithKey + $kindKeys) {
        if (Test-RegistryKey $Scope $key) {
            $commandKey = $key -in $menuKeys ? "$key\command" : "$key\shell\open\command"
            $command = "$(Get-RegistryValue $Scope $commandKey '')".TrimStart('"')
            [pscustomobject]@{ Kind = "key"; Place = $key; Owner = $command }
        }
    }
    $shortcut = "$($Scope.Programs)\Oire\Stilion.lnk"
    if (Test-Path $shortcut) {
        [pscustomobject]@{ Kind = "shortcut"; Place = $shortcut; Owner = (Get-ShortcutProperty $shortcut "System.Link.TargetParsingPath") }
    }
}

# What a scope has registered for each extension, its default program and the others that open it, and the programs that
# tell Windows of extensions in their Capabilities: an install changes none of it, or Windows would ask about files that
# opened without a question before. No step needs it, but it's tested with them.
function Get-Associations($Scope, [string[]]$Extensions) {
    $lines = foreach ($extension in $Extensions) {
        $key = "Software\Classes\$extension"
        $others = @(Get-RegistryValueNames $Scope "$key\OpenWithProgids" | Sort-Object) -join ","
        "$extension $(Test-RegistryKey $Scope $key) $(Get-RegistryValue $Scope $key '') [$others]"
    }
    $programs = @(Get-RegistryValueNames $Scope "Software\RegisteredApplications" | Sort-Object) -join ","
    (@($lines) + "capabilities: $programs") -join "`n"
}

# Opens a key, or makes it when it isn't there, and sets a value. It's never New-Item, which empties a key that is there,
# with whatever other programs have in it.
function Set-RegistryValue($Scope, [string]$Key, [string]$Name, [string]$Value) {
    $opened = $Scope.Hive.CreateSubKey($Key)
    try { $opened.SetValue($Name, $Value) } finally { $opened.Dispose() }
}

# Registers Stilion for the test's types, as Stilion does for those the user chose (WindowsAssociationRegistry), the second
# beside another program. They are always the user's, whoever Stilion is installed for, so $Scope is this user's.
function Add-TestAssociations($Scope) {
    Set-RegistryValue $Scope "Software\Classes\$($testExtensions[1])\OpenWithProgids" "Other.File" ""
    foreach ($extension in $testExtensions) {
        Set-RegistryValue $Scope "$capabilitiesKey\FileAssociations" $extension "Oire.Stilion.OtherExtensions"
        Set-RegistryValue $Scope "Software\Classes\$extension\OpenWithProgids" "Oire.Stilion.OtherExtensions" ""
    }
    Set-RegistryValue $Scope $capabilitiesKey "ApplicationDescription" "A light, fast, accessible code editor."
    Set-RegistryValue $Scope "Software\RegisteredApplications" "Stilion" $capabilitiesKey
}

# What is there of them, and of Stilion's list: a line for each key.
function Get-TestAssociations($Scope) {
    foreach ($extension in $testExtensions) {
        if (Test-RegistryKey $Scope "Software\Classes\$extension") {
            "$extension [$(@(Get-RegistryValueNames $Scope "Software\Classes\$extension\OpenWithProgids" | Sort-Object) -join ",")]"
        }
    }
    if (Test-RegistryKey $Scope $capabilitiesKey) {
        "list [$(@(Get-RegistryValueNames $Scope "$capabilitiesKey\FileAssociations" | Sort-Object) -join ",")]"
    }
    if (Get-RegistryValue $Scope "Software\RegisteredApplications" "Stilion") { "registered" }
}

# Takes the test's types away, and Stilion's list with them when it has no others. Gives a line for each that was there.
function Remove-TestAssociations($Scope, [switch]$ListOnly) {
    $listed = @(Get-RegistryValueNames $Scope "$capabilitiesKey\FileAssociations")
    $left = @($testExtensions | Where-Object { $_ -in $listed -or (Test-RegistryKey $Scope "Software\Classes\$_") })
    $left | ForEach-Object { "Deleted what was left of the test's type of file: $_" }
    if ($ListOnly -or $left.Count -eq 0) { return }

    foreach ($extension in $left) { $Scope.Hive.DeleteSubKeyTree("Software\Classes\$extension", $false) }
    if (-not $listed) { return }
    if ($listed | Where-Object { $_ -notin $testExtensions }) {
        $list = $Scope.Hive.OpenSubKey("$capabilitiesKey\FileAssociations", $true)
        try { $left | ForEach-Object { $list.DeleteValue($_, $false) } } finally { $list.Dispose() }
        return
    }
    $Scope.Hive.DeleteSubKeyTree($capabilitiesKey, $false)
    $programs = $Scope.Hive.OpenSubKey("Software\RegisteredApplications", $true)
    if ($programs) {
        try { $programs.DeleteValue("Stilion", $false) } finally { $programs.Dispose() }
    }
    $parent = Split-Path $capabilitiesKey -Parent
    $opened = $Scope.Hive.OpenSubKey($parent)
    $isEmpty = $opened -and $opened.SubKeyCount -eq 0 -and $opened.ValueCount -eq 0
    if ($opened) { $opened.Dispose() }
    if ($isEmpty) { $Scope.Hive.DeleteSubKey($parent) }
}

function Get-ShortcutProperty([string]$Path, [string]$Property) {
    $folder = (New-Object -ComObject Shell.Application).NameSpace((Split-Path $Path -Parent))
    $folder.ParseName((Split-Path $Path -Leaf)).ExtendedProperty($Property)
}

# Takes out of a scope what an uninstaller left there, if it is this test's, and puts its PATH back if it differs.
# Gives a line for each thing it had to do. With -ListOnly, only the lines.
function Restore-Scope($Scope, $State, [switch]$ListOnly) {
    if (-not $Scope.TestFolder) { throw "The test's folder isn't known, so nothing can be told to be the test's." }
    foreach ($trace in @(Get-Traces $Scope)) {
        if (-not "$($trace.Owner)".StartsWith("$($Scope.TestFolder)\", [StringComparison]::OrdinalIgnoreCase)) { continue }
        if ($ListOnly) {
            # Said below.
        } elseif ($trace.Kind -eq "key") {
            $Scope.Hive.DeleteSubKeyTree($trace.Place, $false)
        } else {
            Remove-Item -LiteralPath $trace.Place
            $folder = Split-Path $trace.Place -Parent
            if (-not (Get-ChildItem -LiteralPath $folder -Force)) { Remove-Item -LiteralPath $folder }
        }
        "Deleted what was left of the test's install: $($trace.Place)"
    }
    Remove-TestAssociations $Scope -ListOnly:$ListOnly
    $saved = $State.($Scope.Name)
    $now = Read-Path $Scope
    if (-not (Test-SameValue $saved $now)) {
        if (-not $ListOnly) {
            Write-StoredValue $Scope.Hive $Scope.EnvironmentKey "Path" $saved
            [RegistryBytes]::AnnounceEnvironmentChange()
        }
        "PATH ($($Scope.Name)) was different and is as it was before again. It was: $(Get-Text $now)"
    }
}

# Runs a program to its end and gives its exit code. The verb RunAs has Windows give it administrator rights.
function Invoke-Program([string]$Path, [string[]]$Arguments, [string]$Verb, [int]$Seconds = $TimeoutSeconds) {
    $options = @{ FilePath = $Path; ArgumentList = $Arguments; PassThru = $true; WindowStyle = "Hidden" }
    if ($Verb) { $options.Verb = $Verb }
    $process = Start-Process @options
    # Opening the handle now keeps the exit code readable after the process has gone.
    $null = $process.Handle
    if (-not $process.WaitForExit($Seconds * 1000)) {
        throw "$(Split-Path $Path -Leaf) didn't end within $Seconds seconds. It may still be running (process $($process.Id))."
    }
    $process.ExitCode
}

function Invoke-Setup([string]$Setup, $Scope, [string]$Folder, [string]$Tasks, [string]$Log) {
    Invoke-Program $Setup @(
        "/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/SP-", $Scope.Option, "/LANG=en",
        "/DIR=`"$Folder`"", "/MERGETASKS=`"$Tasks`"", "/LOG=`"$Log`""
    )
}

function Invoke-Uninstaller([string]$Folder, [string]$Log, [string[]]$Options = @()) {
    Invoke-Program "$Folder\unins000.exe" (@("/VERYSILENT", "/SUPPRESSMSGBOXES", "/NORESTART", "/LOG=`"$Log`"") + $Options)
    # A copy of the uninstaller deletes the last files just after the uninstaller itself has ended.
    for ($i = 0; $i -lt 100 -and (Test-Path "$Folder\unins000.exe"); $i++) { Start-Sleep -Milliseconds 100 }
    # The user's settings go after those, when they go; the last thing it does is to close its log.
    for ($i = 0; $i -lt 100 -and (Test-Path $Log) -and -not (Test-LogClosed $Log); $i++) { Start-Sleep -Milliseconds 100 }
}

# Whether the program that writes the log of Inno Setup at $Log is done with it.
function Test-LogClosed([string]$Log) {
    $stream = [IO.File]::Open($Log, "Open", "Read", "ReadWrite, Delete")
    $reader = [IO.StreamReader]::new($stream)
    try { $reader.ReadToEnd().TrimEnd().EndsWith("Log closed.") } finally { $reader.Dispose() }
}

# --- The steps that run as administrator; each gives an exit code ---

# Installs for every user from a copy of $Setup, which is what $Hash says: read once, so nobody can change it between.
function Install-ForEveryUser([string]$Setup, [string]$Hash, [string]$Tasks) {
    $scope = $scopes.AllUsers
    $bytes = [IO.File]::ReadAllBytes($Setup)
    if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)) -ne $Hash) { return $fileChanged }

    # Fails when it's there already.
    New-Item -ItemType Directory $scope.TestFolder | Out-Null
    New-Item -ItemType Directory "$($scope.TestFolder)\logs" | Out-Null
    @{ $scope.Name = Read-Path $scope } | ConvertTo-Json | Set-Content "$($scope.TestFolder)\state.json"
    [IO.File]::WriteAllBytes("$($scope.TestFolder)\setup.exe", $bytes)
    Invoke-Setup "$($scope.TestFolder)\setup.exe" $scope $scope.InstallFolder $Tasks "$($scope.TestFolder)\logs\install.log"
}

function Uninstall-ForEveryUser {
    $scope = $scopes.AllUsers
    $state = Get-Content "$($scope.TestFolder)\state.json" -Raw | ConvertFrom-Json
    $exitCode = Invoke-Uninstaller $scope.InstallFolder "$($scope.TestFolder)\logs\uninstall.log"
    # With nothing left to put back, the folder goes now, and Windows doesn't ask once more for that alone.
    if ($exitCode -eq 0 -and -not (Test-Path $scope.InstallFolder) -and -not (Restore-Scope $scope $state -ListOnly)) {
        Remove-Item -LiteralPath $scope.TestFolder -Recurse -Force
    }
    $exitCode
}

# Uninstalls what the test installed for every user, puts back what still differs, and deletes the test's folder.
function Restore-ForEveryUser {
    $scope = $scopes.AllUsers
    if (Test-Path "$($scope.InstallFolder)\unins000.exe") {
        # What it can't do is done below.
        try { $null = Invoke-Uninstaller $scope.InstallFolder "$($scope.TestFolder)\logs\restore.log" } catch { Write-Warning "$_" }
    }
    # Saved before anything was installed, so without it nothing was.
    if (Test-Path "$($scope.TestFolder)\state.json") {
        $null = Restore-Scope $scope (Get-Content "$($scope.TestFolder)\state.json" -Raw | ConvertFrom-Json)
    }
    Remove-Item -LiteralPath $scope.TestFolder -Recurse -Force
    0
}

# Runs one of these steps, and gives its exit code. What went wrong is in error.txt, since no one sees this window.
function Invoke-Step([scriptblock]$Step) {
    try {
        & $Step
    } catch {
        if (Test-Path $scopes.AllUsers.TestFolder) { "$_" | Set-Content "$($scopes.AllUsers.TestFolder)\error.txt" }
        $stepFailed
    }
}

# --- How they are handed over ---

function ConvertTo-Literal([string]$Text) { "'$($Text.Replace("'", "''"))'" }

# The options that have a new PowerShell run $Step, with $Steps, this file's text, and $RegistryBytes, the type's. They
# are too long for a command line, so they go into $File, which any program could change before it's read: the command
# line, which none can, says what its hash must be, and what is run is what was hashed. No module of the user's own is
# loaded.
function New-AdministratorArguments([string]$Step, [string]$File, [string]$Steps, [string]$RegistryBytes) {
    $bytes = [Text.Encoding]::UTF8.GetBytes((@(
        "`$testName = $(ConvertTo-Literal $testName)"
        "`$appId = $(ConvertTo-Literal $appId)"
        "`$TimeoutSeconds = $TimeoutSeconds"
        "Add-Type -TypeDefinition @'`n$RegistryBytes`n'@"
        $Steps
        "exit (Invoke-Step { $Step })"
    ) -join "`n"))
    [IO.File]::WriteAllBytes($File, $bytes)
    $hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes))
    $command = @(
        '$ErrorActionPreference = "Stop"'
        '$env:PSModulePath = "$PSHOME\Modules"'
        "`$bytes = [IO.File]::ReadAllBytes($(ConvertTo-Literal $File))"
        "if ([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData(`$bytes)) -ne '$hash') { exit $fileChanged }"
        '. ([scriptblock]::Create([Text.Encoding]::UTF8.GetString($bytes)))'
    ) -join "`n"
    "-NoProfile", "-NonInteractive", "-EncodedCommand", [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($command))
}
