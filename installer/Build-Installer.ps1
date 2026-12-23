# Builds Stilion's installer, installer/Output/stilion-v<version>-setup.exe: publishes stilion.exe with
# ./scripts/Test-Publish.ps1, which also runs its smoke check, and compiles installer/stilion.iss with Inno Setup.
# Modeled on Ondine's (https://github.com/Oire/ondine). installer/README.md says what it needs.
#
#   ./installer/Build-Installer.ps1               from a clean working tree
#   ./installer/Build-Installer.ps1 -AllowDirty   a trial build, with uncommitted changes
#   ./installer/Build-Installer.ps1 -NoPublish    with the stilion.exe already in artifacts/publish
#
# stilion.exe, the installer and its uninstaller are signed with Azure Artifact Signing when
# installer/signing.json exists (copy signing.example.json). Without it, or with -NoSign, they aren't.
[CmdletBinding(PositionalBinding = $false)]
param(
    [switch]$AllowDirty,
    [switch]$NoPublish,
    [switch]$NoSign,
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
Import-Module (Join-Path $PSScriptRoot "InnoSetup.psm1") -Force

# Whatever is missing is said now, not after minutes of publishing.
$null = Find-InnoSetup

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

if (-not $NoPublish) { & (Join-Path $root "scripts\Test-Publish.ps1") }
if (-not (Test-Path $executable)) { throw "There is no $executable. Run this without -NoPublish." }

$signOptions = "sign", "/fd", "SHA256", "/tr", "http://timestamp.acs.microsoft.com", "/td", "SHA256",
    "/d", "Stilion", "/du", $projectUrl, "/dlib", $SigningPluginPath, "/dmdf", $signingConfiguration
if ($sign -and (Get-AuthenticodeSignature $executable).Status -ne "Valid") {
    & $SignToolPath @signOptions $executable
    if ($LASTEXITCODE -ne 0) { throw "Signing stilion.exe failed (exit code $LASTEXITCODE)." }
    Assert-Signed $executable
}

# The installers of earlier builds go, so the one left is this build's.
New-Item -ItemType Directory -Force $output | Out-Null
Remove-Item (Join-Path $output "stilion-v*-setup.exe")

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
