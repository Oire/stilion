# What Build-Installer.ps1 does for a release besides building it: what must be there before it starts, the appcast,
# and where everything is uploaded. Nothing here connects to a server.
Import-Module (Join-Path $PSScriptRoot "AppcastNotes.psm1") -Force

function Get-AppConstant {
    <#
    .SYNOPSIS
    The text of a constant in Stilion's Utils/Constants/App.cs.
    #>
    param(
        [Parameter(Mandatory)][string]$Path,
        [Parameter(Mandatory)][string]$Name
    )
    $found = [regex]::Match((Get-Content -LiteralPath $Path -Raw), "public const string $Name = `"([^`"]*)`";")
    if (-not $found.Success) { throw "$Path has no constant named $Name." }
    $found.Groups[1].Value
}

function Assert-UpdateKey {
    <#
    .SYNOPSIS
    Fails unless a folder has the key pair whose public half is in Stilion: installed copies refuse every update
    signed with another. Never shows or copies the private half.
    #>
    param(
        [Parameter(Mandatory)][string]$KeyPath,
        # App.UpdatePublicKey.
        [Parameter(Mandatory)][AllowEmptyString()][string]$PublicKey
    )
    if (-not (Get-Command netsparkle-generate-appcast -ErrorAction Ignore)) {
        throw "netsparkle-generate-appcast isn't installed. Install it with: " +
            "dotnet tool install --global NetSparkleUpdater.Tools.AppCastGenerator"
    }
    # The tool would take these before the files.
    $overrides = "SPARKLE_PRIVATE_KEY", "SPARKLE_PUBLIC_KEY" | Where-Object { Test-Path "env:$_" }
    if ($overrides) { throw "Remove from the environment, since it takes the place of the key in ${KeyPath}: $($overrides -join ', ')." }

    $private = Join-Path $KeyPath "NetSparkle_Ed25519.priv"
    $public = Join-Path $KeyPath "NetSparkle_Ed25519.pub"
    $missing = @($private, $public | Where-Object { -not (Test-Path -LiteralPath $_ -PathType Leaf) })
    if ($missing.Count -gt 0) {
        throw "The update key isn't there: $($missing -join ', '). Restore it from its backup. " +
            "Never make a new one: installed copies would refuse every update."
    }
    if (-not $PublicKey -or (Get-Content -LiteralPath $public -Raw).Trim() -cne $PublicKey) {
        throw "The key in $KeyPath isn't App.UpdatePublicKey: installed copies would refuse what it signs."
    }
    # Any file will do to see that the private half is of the same pair.
    $null = Get-FileSignature $public $KeyPath
}

function Get-DeployTarget {
    <#
    .SYNOPSIS
    Where installer/deploy.json says to upload to, as scp writes it: host:folder.
    #>
    param([Parameter(Mandatory)][string]$Path)
    if (-not (Test-Path -LiteralPath $Path -PathType Leaf)) {
        throw "There is no $Path, which says where to upload to. Copy deploy.example.json and fill it in."
    }
    $configuration = Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
    foreach ($name in "SshHost", "RemotePath") {
        $value = "$($configuration.$name)"
        if ([string]::IsNullOrWhiteSpace($value) -or $value.StartsWith("-")) { throw "$Path has no usable $name." }
    }
    "$($configuration.SshHost):$($configuration.RemotePath)"
}

function Get-UploadArguments {
    <#
    .SYNOPSIS
    What scp is started with: the installer first and the appcast last, so it never offers a file that isn't there yet.
    #>
    param(
        [Parameter(Mandatory)][string]$Installer,
        [Parameter(Mandatory)][string]$Appcast,
        [Parameter(Mandatory)][string]$Target
    )
    # It never asks for a password: there may be nobody to answer.
    "-o", "BatchMode=yes", $Installer, "$Appcast.signature", $Appcast, $Target
}

function New-Appcast {
    <#
    .SYNOPSIS
    Writes appcast.xml, which offers one installer, and its signature beside the installer, and checks both.
    Gives the appcast's path.
    #>
    param(
        # As it will be downloaded: its Ed25519 signature covers its Authenticode signature too.
        [Parameter(Mandatory)][string]$Installer,
        [Parameter(Mandatory)][version]$Version,
        # App.AppcastUrl. The installer will be beside it.
        [Parameter(Mandatory)][uri]$Address,
        [Parameter(Mandatory)][string]$KeyPath,
        # What Get-ReleaseNotes gave.
        [Parameter(Mandatory)][Collections.IDictionary]$Notes
    )
    if ([IO.Path]::GetFileName($Address.AbsolutePath) -cne "appcast.xml") { throw "$Address doesn't end with appcast.xml." }
    $file = Get-Item -LiteralPath $Installer
    $appcast = Join-Path $file.DirectoryName "appcast.xml"
    $folderAddress = [uri]::new($Address, ".").AbsoluteUri

    # The generator wants the notes in a file named after the whole version.
    $staged = Join-Path ([IO.Path]::GetTempPath()) "stilion-notes-$([guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory $staged | Out-Null
    try {
        [IO.File]::WriteAllText((Join-Path $staged "$Version.md"), $Notes["en"])
        $said = (netsparkle-generate-appcast --single-file $file.FullName --file-version "$Version" --os windows `
            --product-name Stilion --base-url $folderAddress --change-log-path $staged `
            --appcast-output-directory $file.DirectoryName --key-path $KeyPath 2>&1) -join "`n"
        if ($LASTEXITCODE -ne 0 -or -not (Test-Path -LiteralPath $appcast)) { throw "The appcast couldn't be made:`n$said" }
    } finally {
        Remove-Item -LiteralPath $staged -Recurse
    }
    Add-ReleaseNotes $appcast $Notes
    Update-AppcastSignature $appcast $KeyPath

    # What Stilion will read. The generator says what went wrong, but goes on, and exits with 0.
    $offer = ([xml](Get-Content -LiteralPath $appcast -Raw)).rss.channel.item.enclosure
    $expected = [ordered]@{
        url = "$folderAddress$($file.Name)"
        version = "$Version"
        length = "$($file.Length)"
        os = "windows"
        signature = Get-FileSignature $file.FullName $KeyPath
    }
    foreach ($name in $expected.Keys) {
        if ("$($offer.$name)" -cne $expected[$name]) {
            throw "$appcast has '$($offer.$name)' as the installer's $name, not '$($expected[$name])'."
        }
    }
    $appcast
}

Export-ModuleMember -Function Get-AppConstant, Assert-UpdateKey, Get-DeployTarget, Get-UploadArguments, New-Appcast,
    Get-ReleaseNotes
