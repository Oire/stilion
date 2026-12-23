# Checks the gettext catalogs in src/Stilion/po, in CI before the build and by hand after a string changes:
#
# - the template, Stilion.pot, holds the strings the code marks now;
# - every catalog translates each of them, with no fuzzy entry and no empty one.
#
# WxKit's build leaves fuzzy and empty entries out without a word, as msgfmt does, so the interface would show
# English while the catalog looks translated. The build itself checks placeholders, mnemonics and shortcuts.
# Needs GNU gettext on PATH once there is a catalog (see README, "Building Stilion").
#
#   ./scripts/Check-Catalogs.ps1
#   ./scripts/Check-Catalogs.ps1 -Folder <folder>      other catalogs, against the same template
#   ./scripts/Check-Catalogs.ps1 -Language fr          one catalog, against the committed template: it builds
#                                                      nothing, so several can be checked at the same time
param([string]$Folder, [string]$Language)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root "src/Stilion"
$template = Join-Path $project "po/Stilion.pot"
if (-not $Folder) { $Folder = Split-Path $template }
$problems = [Collections.Generic.List[string]]::new()

if ($Language) {
    $catalog = Join-Path $Folder "$Language.po"
    if (-not (Test-Path $catalog)) { throw "There is no catalog $catalog." }
    # What the build checks of a catalog, and refuses: placeholders and mnemonics lost or added.
    $compiled = Join-Path ([IO.Path]::GetTempPath()) "stilion-$Language-$PID.mo"
    $output = msgfmt --check --check-accelerators --output-file=$compiled $catalog 2>&1
    if ($LASTEXITCODE -ne 0) { $problems.Add(($output -join "`n")) }
    if (Test-Path $compiled) { Remove-Item $compiled }
    $output = msgcmp $catalog $template 2>&1
    if ($LASTEXITCODE -ne 0) { $problems.Add(($output -join "`n")) }
    if ($problems.Count -gt 0) {
        $problems | Write-Host
        throw "The catalog has problems."
    }
    Write-Host "$Language.po is complete. Check its mnemonics: ./scripts/Test-App.ps1 -Language $Language -NoBuild"
    return
}

# Extracted to another file, so a check never changes the repository. A string that moved to another line of
# the code changes only its "#:" reference, which no translation depends on.
$fresh = Join-Path $root "artifacts/Stilion.pot"
$log = dotnet build $project -t:WxKitExtract "-p:WxKitTranslationTemplate=$fresh" -nologo -v quiet 2>&1
if ($LASTEXITCODE -ne 0) { throw "Extracting the strings failed.`n$($log -join "`n")" }
$committed, $extracted = $template, $fresh | ForEach-Object {
    ((Test-Path $_) ? @(Get-Content $_ | Where-Object { $_ -notmatch "^#:" }) : @()) -join "`n"
}
if ($committed -cne $extracted) {
    $problems.Add("src/Stilion/po/Stilion.pot is out of date with the code. Run: dotnet build src/Stilion -t:WxKitUpdateCatalogs")
}

# msgcmp fails for each string a catalog lacks, or has only fuzzy or empty.
$catalogs = @(Get-ChildItem $Folder -Filter *.po)
foreach ($catalog in $catalogs) {
    $output = msgcmp $catalog.FullName $fresh 2>&1
    if ($LASTEXITCODE -ne 0) { $problems.Add(($output -join "`n")) }
}

if ($problems.Count -gt 0) {
    $problems | Write-Host
    throw "The catalogs have problems."
}
Write-Host "The template is up to date, and every catalog is complete. Catalogs: $($catalogs.Count)."
