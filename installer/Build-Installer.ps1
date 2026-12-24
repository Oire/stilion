# Builds Stilion's installer, installer/Output/stilion-v<version>-setup.exe: publishes stilion.exe with
# ./scripts/Test-Publish.ps1, which also runs its smoke check, gets the ripgrep that ships beside it with
# ./scripts/Get-Ripgrep.ps1, and compiles installer/stilion.iss with Inno Setup.
# Modeled on Ondine's (https://github.com/Oire/ondine). installer/README.md says what it needs.
#
#   ./installer/Build-Installer.ps1               from a clean working tree
#   ./installer/Build-Installer.ps1 -AllowDirty   a trial build, with uncommitted changes
#   ./installer/Build-Installer.ps1 -NoPublish    with the stilion.exe already in artifacts/publish
#   ./installer/Build-Installer.ps1 -Appcast      also the signed appcast that offers it to installed copies
#   ./installer/Build-Installer.ps1 -Deploy       the same, and uploads both to the server
#
# stilion.exe, the installer and its uninstaller are signed with Azure Artifact Signing when
# installer/signing.json exists (copy signing.example.json). Without it, or with -NoSign, they aren't; an appcast
# is made for an unsigned installer only with -NoSign.
#
# The appcast is signed with Stilion's update key, in keys/, and has the release notes of changelogs/ in every
# interface language. docs/architecture/releasing.md has the steps of a release.
[CmdletBinding(PositionalBinding = $false)]
param(
    [switch]$AllowDirty,
    [switch]$NoPublish,
    [switch]$NoSign,
    [switch]$Appcast,
    [switch]$Deploy,
    # The release notes, when they aren't in changelogs, as for a trial.
    [string]$NotesPath,
    # The update key's folder, when it isn't keys, as for a trial built in another working tree.
    [string]$KeyPath,
    # signtool.exe and the Artifact Signing plugin, when they aren't where their installers put them.
    [string]$SignToolPath,
    [string]$SigningPluginPath
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$executable = Join-Path $root "artifacts\publish\stilion.exe"
$output = Join-Path $PSScriptRoot "Output"
$signingConfiguration = Join-Path $PSScriptRoot "signing.json"
$projectUrl = "https://github.com/Oire/stilion"
$constants = Join-Path $root "src\Stilion\Utils\Constants\App.cs"
Import-Module (Join-Path $PSScriptRoot "InnoSetup.psm1") -Force
Import-Module (Join-Path $PSScriptRoot "Release.psm1") -Force
if (-not $NotesPath) { $NotesPath = Join-Path $root "changelogs" }
if (-not $KeyPath) { $KeyPath = Join-Path $root "keys" }

# Whatever is missing is said now, not after minutes of publishing.
$null = Find-InnoSetup
if ($Deploy) {
    if ($AllowDirty -or $NoPublish) {
        throw "What is uploaded is built from what is committed: -Deploy goes with neither -AllowDirty nor -NoPublish."
    }
    $Appcast = $true
    $target = Get-DeployTarget (Join-Path $PSScriptRoot "deploy.json")
    if (-not (Get-Command scp -ErrorAction Ignore)) { throw "scp isn't installed. It comes with Windows' OpenSSH client." }
}
if ($Appcast) {
    if (-not $NoSign -and -not (Test-Path $signingConfiguration)) {
        throw "There is no installer/signing.json, so the installer wouldn't be signed. Pass -NoSign if that is what you want."
    }
    Assert-UpdateKey $KeyPath (Get-AppConstant $constants "UpdatePublicKey")
}

# An installer is built from what is committed: anything else would ship under the commit's version number, and
# nobody could build it again.
$changes = @(git -C $root status --porcelain)
if ($LASTEXITCODE -ne 0) { throw "git status failed in $root." }
if ($changes.Count -gt 0) {
    $list = $changes -join "`n"
    if (-not $AllowDirty) {
        throw "The working tree has changes that aren't committed. Commit them, or pass -AllowDirty for a trial build:`n$list"
    }
    Write-Warning "Trial build: the working tree has changes that aren't committed:`n$list"
}

$sign = -not $NoSign -and (Test-Path $signingConfiguration)
if ($sign) {
    if (-not $SignToolPath) {
        $SignToolPath = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\bin\*\x64\signtool.exe" |
            Where-Object { $_.Directory.Parent.Name -as [version] } |
            Sort-Object { [version]$_.Directory.Parent.Name } -Descending |
            Select-Object -First 1 -ExpandProperty FullName
    }
    if (-not $SignToolPath -or -not (Test-Path $SignToolPath)) {
        throw "signtool.exe isn't installed. Install the Windows SDK's signing tools, or pass -SignToolPath."
    }
    if (-not $SigningPluginPath) {
        $SigningPluginPath = Join-Path $env:LOCALAPPDATA `
            "Microsoft\MicrosoftArtifactSigningClientTools\Azure.CodeSigning.Dlib.dll"
    }
    if (-not (Test-Path $SigningPluginPath)) {
        throw "The Artifact Signing plugin isn't installed. Install it with: " +
            "winget install --id Microsoft.Azure.ArtifactSigningClientTools --exact, or pass -SigningPluginPath."
    }
    # The plugin signs in as the service principal in the environment, or else as the Azure CLI's user.
    if ($env:AZURE_CLIENT_ID) {
        if (-not $env:AZURE_CLIENT_CERTIFICATE_PATH -or -not (Test-Path $env:AZURE_CLIENT_CERTIFICATE_PATH)) {
            throw "AZURE_CLIENT_CERTIFICATE_PATH doesn't name a certificate file."
        }
    } else {
        if (-not (Get-Command az -ErrorAction Ignore)) {
            throw "There are no signing credentials: set the service principal's variables or install the Azure CLI."
        }
        $null = az account show 2>&1
        if ($LASTEXITCODE -ne 0) { throw "There are no signing credentials: run az login." }
    }
} else {
    Write-Warning "The installer won't be signed$($NoSign ? '' : ': there is no installer/signing.json')."
}

function Assert-Signed([string]$Path) {
    $signature = Get-AuthenticodeSignature $Path
    if ($signature.Status -ne "Valid") {
        throw "$(Split-Path $Path -Leaf) has no valid signature: $($signature.StatusMessage)"
    }
}

# Before publishing, since it may need the network. It downloads nothing when the pinned version is there already.
& (Join-Path $root "scripts\Get-Ripgrep.ps1")

if (-not $NoPublish) { & (Join-Path $root "scripts\Test-Publish.ps1") }
if (-not (Test-Path $executable)) { throw "There is no $executable. Run this without -NoPublish." }

if ($Appcast) {
    # Before anything is signed. The version is known only now.
    $version = (Get-Item $executable).VersionInfo.FileVersionRaw
    $languages = (Get-ChildItem (Join-Path $root "src\Stilion\po\*.po")).BaseName
    $notes = Get-ReleaseNotes $NotesPath $version $languages
}

$signOptions = "sign", "/fd", "SHA256", "/tr", "http://timestamp.acs.microsoft.com", "/td", "SHA256",
    "/d", "Stilion", "/du", $projectUrl, "/dlib", $SigningPluginPath, "/dmdf", $signingConfiguration
if ($sign -and (Get-AuthenticodeSignature $executable).Status -ne "Valid") {
    & $SignToolPath @signOptions $executable
    if ($LASTEXITCODE -ne 0) { throw "Signing stilion.exe failed (exit code $LASTEXITCODE)." }
    Assert-Signed $executable
}

# The installers and appcasts of earlier builds go, so what is left is this build's.
New-Item -ItemType Directory -Force $output | Out-Null
Remove-Item (Join-Path $output "*") -Include "stilion-v*-setup.exe", "appcast.xml", "appcast.xml.signature"

$options = @()
if ($sign) {
    # Inno Setup signs the installer and the uninstaller in it. $q is its quote, and $f the file it signs.
    $quoted = @($SignToolPath) + $signOptions | ForEach-Object { $_ -match '\s' ? "`$q$_`$q" : $_ }
    $options = "/DSign", "/Sazure=$($quoted -join ' ') `$f"
}
Invoke-InnoSetup (Join-Path $PSScriptRoot "stilion.iss") $options

$installer = Get-Item (Join-Path $output "stilion-v*-setup.exe")
if ($sign) { Assert-Signed $installer.FullName }
Write-Host "The installer is $($installer.FullName), $([math]::Round($installer.Length / 1MB, 1)) MB, $($sign ? 'signed' : 'not signed')."

if ($Appcast) {
    # Last, since Authenticode signing changes the installer's bytes.
    $address = Get-AppConstant $constants "AppcastUrl"
    $file = New-Appcast $installer.FullName $version $address $KeyPath $notes
    Write-Host "The appcast is $file, with its signature beside it and release notes in: $($notes.Keys -join ', ')."
}
if ($Deploy) {
    $arguments = Get-UploadArguments $installer.FullName $file $target
    & scp @arguments
    if ($LASTEXITCODE -ne 0) { throw "Uploading to $target failed (exit code $LASTEXITCODE)." }
    Write-Host "Uploaded for $address. Now tag this commit v$version (docs/architecture/releasing.md)."
}
