# Moves the tools in src/Stilion/Tools/tools.json to their latest stable releases: it asks GitHub for the latest one,
# downloads the new archives, and writes the new version, addresses, sizes and SHA-256. It changes nothing when nothing
# moved, and leaves a tool with "heldBack" alone. .github/workflows/tool-updates.yml runs it every week.
#
#   ./scripts/Update-Tools.ps1                 every tool
#   ./scripts/Update-Tools.ps1 -Tool ripgrep   one tool, by its id
#
# For each tool that moved, it gives an object: Id, Name, From, Version, and Notes, the address of the release's notes.
# With GH_TOKEN in the environment it asks GitHub with it, which allows more requests an hour.
param([string]$Tool)
$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot "Tools.psm1") -Force

$headers = @{ Accept = "application/vnd.github+json"; "X-GitHub-Api-Version" = "2022-11-28" }
if ($env:GH_TOKEN) { $headers.Authorization = "Bearer $env:GH_TOKEN" }

$manifest = Get-ToolManifest
$chosen = @($manifest.tools | Where-Object { -not $Tool -or $_.id -eq $Tool })
if ($chosen.Count -eq 0) { throw "tools.json has no tool named $Tool." }

foreach ($item in $chosen) {
    if ($item.heldBack) {
        Write-Host "$($item.name) stays at $($item.version): $($item.heldBack)"
        continue
    }

    # Never a draft or a prerelease.
    $release = Invoke-RestMethod "https://api.github.com/repos/$($item.github)/releases/latest" -Headers $headers `
        -MaximumRetryCount 3 -RetryIntervalSec 15
    $from = $item.version
    if (-not (Update-Tool $item $release)) {
        Write-Host "$($item.name) $from is the latest."
        continue
    }

    # After each tool, so a later one that fails doesn't lose it.
    Set-ToolManifest $manifest
    Write-Host "$($item.name) moved from $from to $($item.version)."
    [pscustomobject]@{ Id = $item.id; Name = $item.name; From = $from; Version = $item.version; Notes = $release.html_url }
}
