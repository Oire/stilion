# What the scripts and the workflows do with src/Stilion/Tools/tools.json, the one list of the tools Stilion or its
# build downloads. Each tool there has:
#
# - id: what the scripts and the code call it; name: what a person reads;
# - version: the release's tag, without the "v" some projects put before it;
# - github: the repository whose releases it comes from;
# - heldBack: only for a tool that must stay at its version, the reason. Update-Tool then leaves it alone;
# - archives: for each platform (a .NET runtime identifier), the address of its archive, the size in bytes and the
#   SHA-256, and in "asset" the regular expression that finds the same archive's name in a later release.
#
# Runs in PowerShell 7 on Windows and Linux.

# A module doesn't take it from the script that imports it.
$ErrorActionPreference = "Stop"
# Drawing the progress bar makes a download many times slower.
$ProgressPreference = "SilentlyContinue"

# How many seconds a download that failed waits before it's tried again; the tests', which fail on purpose, wait less.
$retryInterval = 15

$manifestPath = Join-Path (Split-Path $PSScriptRoot -Parent) "src/Stilion/Tools/tools.json"

function Get-ToolManifest {
    <#
    .SYNOPSIS
    The list of tools, as tools.json has it.
    #>
    param([string]$Path = $manifestPath)
    Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json
}

function Set-ToolManifest {
    <#
    .SYNOPSIS
    Writes the list of tools back, in the layout it is committed in.
    #>
    param(
        [Parameter(Mandatory)]$Manifest,
        [string]$Path = $manifestPath
    )
    $json = ($Manifest | ConvertTo-Json -Depth 10) -replace "`r`n", "`n"
    [IO.File]::WriteAllText($Path, "$json`n")
}

function Get-Tool {
    <#
    .SYNOPSIS
    One tool of the list, by its id.
    #>
    param([Parameter(Mandatory)][string]$Id)
    $tool = (Get-ToolManifest).tools | Where-Object id -EQ $Id
    if (-not $tool) { throw "tools.json has no tool named $Id." }
    $tool
}

function Save-Download {
    <#
    .SYNOPSIS
    Downloads a file, and tells its size and SHA-256.
    #>
    param(
        [Parameter(Mandatory)][string]$Url,
        [Parameter(Mandatory)][string]$Path
    )
    try {
        Invoke-WebRequest -Uri $Url -OutFile $Path -MaximumRetryCount 3 -RetryIntervalSec $retryInterval
    } catch {
        throw "$Url couldn't be downloaded: $_"
    }
    [pscustomobject]@{
        Size = (Get-Item -LiteralPath $Path).Length
        Sha256 = (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash.ToLowerInvariant()
    }
}

function Install-ToolArchive {
    <#
    .SYNOPSIS
    Downloads a tool's archive for a platform, checks it, and extracts it into a folder, which it creates. Fails, with
    nothing extracted, when the archive isn't the one tools.json names.
    #>
    param(
        [Parameter(Mandatory)]$Tool,
        [Parameter(Mandatory)][string]$Platform,
        [Parameter(Mandatory)][string]$Destination
    )
    $archive = $Tool.archives | Where-Object platform -EQ $Platform
    if (-not $archive) { throw "tools.json has no archive of $($Tool.name) for $Platform." }

    $file = Join-Path ([IO.Path]::GetTempPath()) "stilion-tool-$([guid]::NewGuid().ToString('N'))"
    try {
        $got = Save-Download $archive.url $file
        if ($got.Size -ne $archive.size) {
            throw "$($archive.url) has $($got.Size) bytes, not the $($archive.size) tools.json says."
        }
        if ($got.Sha256 -ne $archive.sha256) {
            throw "$($archive.url) has the SHA-256 $($got.Sha256), not the $($archive.sha256) tools.json says."
        }

        New-Item -ItemType Directory -Force $Destination | Out-Null
        if ($archive.url.EndsWith(".zip")) {
            [IO.Compression.ZipFile]::ExtractToDirectory($file, $Destination)
        } elseif ($archive.url.EndsWith(".tar.gz")) {
            # .NET's own: the tar on PATH may be one that takes C: for the name of a computer.
            $compressed = [IO.File]::OpenRead($file)
            $content = [IO.Compression.GZipStream]::new($compressed, [IO.Compression.CompressionMode]::Decompress)
            try {
                [Formats.Tar.TarFile]::ExtractToDirectory($content, $Destination, $false)
            } finally {
                $content.Dispose()
                $compressed.Dispose()
            }
        } else {
            throw "$($archive.url) is neither a .zip nor a .tar.gz file."
        }
    } finally {
        if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
    }
}

function Update-Tool {
    <#
    .SYNOPSIS
    Moves a tool of the list to a release: its version and, from archives it downloads, their addresses, sizes and
    SHA-256. The tool changes only once every archive is there, and one with "heldBack" never does. Gives whether it
    moved.
    #>
    param(
        [Parameter(Mandatory)]$Tool,
        # What GitHub's API says of the release.
        [Parameter(Mandatory)]$Release
    )
    if ($Tool.heldBack) { return $false }
    $version = $Release.tag_name -replace "^v(?=\d)"
    if ($version -ceq $Tool.version) { return $false }

    $found = @(foreach ($archive in $Tool.archives) {
        $assets = @($Release.assets | Where-Object name -CMatch $archive.asset)
        if ($assets.Count -ne 1) {
            throw "$($Tool.name) $version has $($assets.Count) files whose name matches $($archive.asset), not one."
        }
        $file = Join-Path ([IO.Path]::GetTempPath()) "stilion-tool-$([guid]::NewGuid().ToString('N'))"
        try {
            $got = Save-Download $assets[0].browser_download_url $file
        } finally {
            if (Test-Path -LiteralPath $file) { Remove-Item -LiteralPath $file }
        }
        # GitHub's own, from when the file was uploaded. Old releases have none.
        if ($assets[0].digest -and $assets[0].digest -ne "sha256:$($got.Sha256)") {
            throw "$($assets[0].name) has the SHA-256 $($got.Sha256), but GitHub says $($assets[0].digest)."
        }
        [pscustomobject]@{ Url = $assets[0].browser_download_url; Size = $got.Size; Sha256 = $got.Sha256 }
    })

    $Tool.version = $version
    for ($index = 0; $index -lt $found.Count; $index++) {
        $archive = @($Tool.archives)[$index]
        $archive.url = $found[$index].Url
        $archive.size = $found[$index].Size
        $archive.sha256 = $found[$index].Sha256
    }
    $true
}

Export-ModuleMember -Function Get-ToolManifest, Set-ToolManifest, Get-Tool, Install-ToolArchive, Update-Tool
