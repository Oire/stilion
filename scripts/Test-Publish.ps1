# Publishes punctum.exe as the project file says (Native AOT, or single-file if AOT was dropped) and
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
$project = Join-Path $root "src/Punctum"
$output = Join-Path $root "artifacts/publish"
$name = "punctum"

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
# warning can say the same of the native code: a C runtime mismatch between the static Oniguruma
# library and WxKit's static libraries shows up as LNK4098 or LNK2038.
$warnings = @($log | Select-String "warning (IL|LNK)\d+" | Select-Object -ExpandProperty Line -Unique)
if ($warnings.Count -gt 0) { throw "Publishing $name gave warnings:`n$($warnings -join "`n")" }

# One executable with nothing beside it but its symbols. A stray libonigwrap.dll would hide a
# failed static link, since the executable would load it from beside itself.
$extras = @(Get-ChildItem $output -Force | Where-Object { $_.Name -notin "$name.exe", "$name.pdb" })
if ($extras.Count -gt 0) { throw "The publish folder holds more than $name.exe: $($extras.Name -join ', ')" }

# Run the executable alone, from a new empty folder, so nothing it needs can come from elsewhere.
$runFolder = Join-Path ([IO.Path]::GetTempPath()) "punctum-publish-$([guid]::NewGuid().ToString('N'))"
New-Item -ItemType Directory $runFolder | Out-Null
try {
    $executable = Join-Path $runFolder "$name.exe"
    Copy-Item (Join-Path $output "$name.exe") $executable
    $failureFile = Join-Path ([IO.Path]::GetTempPath()) "punctum-smoke.txt"
    Remove-Item $failureFile -ErrorAction SilentlyContinue
    $process = Start-Process $executable -ArgumentList "--smoke" -WorkingDirectory $runFolder -PassThru
    # Opening the handle now keeps the exit code readable after the process has gone.
    $null = $process.Handle
    if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
        Stop-Process -Id $process.Id
        throw "The published $name did not exit within $TimeoutSeconds seconds."
    }
    if ($process.ExitCode -ne 0) {
        $failure = (Test-Path $failureFile) ? "`n$(Get-Content $failureFile -Raw)" : ""
        throw "The published $name exited with $($process.ExitCode).$failure"
    }
} finally {
    Remove-Item -Recurse -Force $runFolder -ErrorAction SilentlyContinue
}

$size = [math]::Round((Get-Item (Join-Path $output "$name.exe")).Length / 1MB, 1)
Write-Host "The published $name.exe for $Runtime passed the smoke run. It is $size MB."
