# Downloads the ripgrep release src/Stilion/Tools/tools.json pins, for Windows and Linux, into
# artifacts/tools/ripgrep/<platform>/, where Stilion and the tests find it. Each archive's SHA-256 is checked before
# anything is extracted. Run it once, and again after the version in tools.json changed: it does nothing when the
# right version is there already. Needs PowerShell 7, on Windows or Linux.
#
#   ./scripts/Get-Ripgrep.ps1
$ErrorActionPreference = "Stop"
Import-Module (Join-Path $PSScriptRoot "Tools.psm1") -Force
$root = Split-Path $PSScriptRoot -Parent
$ripgrep = Get-Tool ripgrep

foreach ($archive in $ripgrep.archives) {
    $platform = $archive.platform
    $name = $platform.StartsWith("win-") ? "rg.exe" : "rg"
    $folder = Join-Path $root "artifacts/tools/ripgrep/$platform"
    $executable = Join-Path $folder $name
    # Which archive the executable came from. Written last, so a run that was stopped is done again.
    $mark = Join-Path $folder "archive.sha256"
    if ((Test-Path $executable) -and (Test-Path $mark) -and "$(Get-Content $mark)" -eq $archive.sha256) {
        Write-Host "ripgrep $($ripgrep.version) for $platform is there already."
        continue
    }

    $extracted = Join-Path ([IO.Path]::GetTempPath()) "stilion-ripgrep-$([guid]::NewGuid().ToString('N'))"
    try {
        Install-ToolArchive $ripgrep $platform $extracted
        $found = @(Get-ChildItem $extracted -Recurse -File | Where-Object Name -CEQ $name)
        if ($found.Count -ne 1) { throw "The archive for $platform has $($found.Count) files named $name, not one." }
        if (Test-Path $folder) { Remove-Item $folder -Recurse }
        New-Item -ItemType Directory $folder | Out-Null
        Move-Item $found[0].FullName $executable
        [IO.File]::WriteAllText($mark, "$($archive.sha256)`n")
    } finally {
        if (Test-Path $extracted) { Remove-Item $extracted -Recurse }
    }
    Write-Host "ripgrep $($ripgrep.version) for $platform is in $folder."
}
