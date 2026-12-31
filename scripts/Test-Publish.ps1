# Publishes stilion.exe as the project file says (Native AOT, or single-file if AOT was dropped) and
# runs it with --smoke from a folder holding nothing else. This catches what a normal build can't: a
# trim or AOT warning, a native library missing from the link or still needed beside the
# executable, and a grammar or theme that loads under the JIT but not in the published build.
# Modeled on WxKit's scripts/test-aot.ps1 (https://github.com/trypsynth/wxkit).
param(
    [string]$Runtime = "win-x64",
    [int]$TimeoutSeconds = 60
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root "src/Stilion"
$output = Join-Path $root "artifacts/publish"
$name = "stilion"
Add-Type -Path (Join-Path $PSScriptRoot "DesktopRunner.cs")

# Native AOT finds the linker through vcvarsall.bat, which in the Visual Studio 2026 Build Tools
# runs vswhere.exe by name, so the installer's folder has to be on PATH.
$installer = Join-Path ${env:ProgramFiles(x86)} "Microsoft Visual Studio/Installer"
if ((Test-Path $installer) -and -not ($env:PATH -split ";" -contains $installer)) {
    $env:PATH = "$installer;$env:PATH"
}

Remove-Item -Recurse -Force $output -ErrorAction SilentlyContinue
$log = dotnet publish $project -c Release -r $Runtime -o $output -nologo 2>&1
$log | Write-Host
if ($LASTEXITCODE -ne 0) { throw "Publishing $name failed." }

# A trim or AOT warning says the published app may not work as it does under the JIT. A linker
# warning can say the same of the native code: a C runtime mismatch between static libraries linked
# in (WxKit's wxWidgets, prism) shows up as LNK4098 or LNK2038.
$warnings = @($log | Select-String "warning (IL|LNK)\d+" | Select-Object -ExpandProperty Line -Unique)
if ($warnings.Count -gt 0) { throw "Publishing $name gave warnings:`n$($warnings -join "`n")" }

# One executable with nothing beside it but its symbols. A stray native DLL would hide a failed
# static link, since the executable would load it from beside itself.
$extras = @(Get-ChildItem $output -Force | Where-Object { $_.Name -notin "$name.exe", "$name.pdb" })
if ($extras.Count -gt 0) { throw "The publish folder holds more than $name.exe: $($extras.Name -join ', ')" }

# What Windows calls the program: Open with, Task Manager and its warnings show the description.
$details = (Get-Item (Join-Path $output "$name.exe")).VersionInfo
if ($details.FileDescription -cne "Stilion Code Editor" -or $details.ProductName -cne "Stilion") {
    throw "The published $name.exe describes itself as '$($details.FileDescription)', of the product '$($details.ProductName)'."
}

# Windows shows a program's first icon, which must be Stilion's own and not one of those wxWidgets brings
# (docs/architecture/icon.md).
Add-Type -AssemblyName System.Drawing.Common
$pictures = foreach ($file in (Join-Path $output "$name.exe"), (Join-Path $project "Icon/stilion.ico")) {
    $icon = [Drawing.Icon]::ExtractIcon((Resolve-Path $file).Path, 0, 48)
    $bitmap = $icon.ToBitmap()
    (0..47 | ForEach-Object { $y = $_; 0..47 | ForEach-Object { $bitmap.GetPixel($_, $y).ToArgb() } }) -join " "
    $bitmap.Dispose()
    $icon.Dispose()
}
if ($pictures[0] -ne $pictures[1]) { throw "The first icon of the published $name.exe isn't Stilion's." }

# Run the executable alone, from a new empty folder, so nothing it needs can come from elsewhere.
$runFolder = Join-Path ([IO.Path]::GetTempPath()) "$name-publish-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory $runFolder | Out-Null
try {
    $executable = Join-Path $runFolder "$name.exe"
    Copy-Item (Join-Path $output "$name.exe") $executable
    $failureFile = Join-Path ([IO.Path]::GetTempPath()) "$name-smoke.txt"
    Remove-Item $failureFile -ErrorAction SilentlyContinue
    # On a desktop of its own: the check opens a window, which would take the user's focus.
    $exitCode = [DesktopRunner]::Run("StilionPublish-$PID", "`"$executable`" --smoke", $runFolder, $TimeoutSeconds * 1000)
    if ($null -eq $exitCode) { throw "The published $name did not exit within $TimeoutSeconds seconds." }
    if ($exitCode -ne 0) {
        $failure = (Test-Path $failureFile) ? "`n$(Get-Content $failureFile -Raw)" : ""
        throw "The published $name exited with $exitCode.$failure"
    }
} finally {
    Remove-Item -Recurse -Force $runFolder -ErrorAction SilentlyContinue
}

$size = [math]::Round((Get-Item (Join-Path $output "$name.exe")).Length / 1MB, 1)
Write-Host "The published $name.exe for $Runtime passed the smoke run. It is $size MB."
