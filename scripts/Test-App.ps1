# Runs the app's tests on hidden Windows desktops, so their windows never show on the desktop someone is
# working on. The tests open hundreds of real windows, which makes the screen flash and disturbs a screen
# reader. They run in parallel parts, each a process with a desktop of its own.
#
#   ./scripts/Test-App.ps1                                     every test
#   ./scripts/Test-App.ps1 -Class Ui.MainWindowTests           only these classes, in one part
#   ./scripts/Test-App.ps1 -Class Accessibility.ColoringSilenceTests -OnDesktop
#                                                              on the current desktop, with the screen reader
#   ./scripts/Test-App.ps1 -Language fr -NoBuild               one catalog's mnemonics, read from its .po file;
#                                                              several languages can run at the same time
param(
    [string[]]$Class,
    [string]$Language,
    [switch]$OnDesktop,
    [switch]$NoBuild,
    [int]$TimeoutSeconds = 540
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root "tests/Stilion.Tests"
$executable = Join-Path $root "tests\Stilion.Tests\bin\Debug\Stilion.Tests.exe"
$logs = Join-Path $root "TestResults\app"
$namespace = "Oire.Stilion.Tests"

# The long classes, in parts of about the same length. Every test that uses the clipboard is in one part,
# because all desktops share it. Whatever isn't named here runs in a part of its own, "rest".
$parts = [ordered]@{
    clipboard = "Ui.EditorPageTests", "Ui.EditorContextMenuTests", "Ui.ClipboardSnapshotTests",
        "Editing.PlainTextDropTests"
    window = "Ui.MainWindowTests", "Ui.PaneNavigatorTests", "Ui.EditorTabsTests", "Ui.ThemeMenuTests",
        "Ui.WordWrapTests"
    coloring = "Coloring.ColoringControllerTests", "Coloring.ColoringLeavesEditingAloneTests",
        "Coloring.UiaProviderBlockerTests", "Coloring.ViewportTests", "Accessibility.ColoringSilenceTests"
}

if (-not $NoBuild) {
    dotnet build $project -nologo -v quiet
    if ($LASTEXITCODE -ne 0) { throw "Building the app's tests failed." }
}

# A misspelled or renamed class would match no test, and a renamed clipboard class would run beside the others.
$known = & $executable -list classes
$named = $Class ? $Class : @($parts.Values | ForEach-Object { $_ })
$missing = @($named | Where-Object { "$namespace.$_" -notin $known.Trim() })
if ($missing.Count -gt 0) { throw "No test class has this name under ${namespace}: $($missing -join ', ')" }

$runs = [ordered]@{}
if ($Language) {
    # Without the option, a theory is one test, and its languages' traits aren't seen.
    $runs["language-$Language"] = "-preEnumerateTheories -trait Language=$Language"
} elseif ($Class) {
    $runs["chosen"] = ($Class | ForEach-Object { "-class $namespace.$_" }) -join " "
} elseif ($OnDesktop) {
    $runs["all"] = ""
} else {
    foreach ($part in $parts.Keys) {
        $runs[$part] = ($parts[$part] | ForEach-Object { "-class $namespace.$_" }) -join " "
    }
    $runs["rest"] = ($named | ForEach-Object { "-class- $namespace.$_" }) -join " "
}

Add-Type -Path (Join-Path $PSScriptRoot "DesktopRunner.cs")

New-Item -ItemType Directory -Force $logs | Out-Null
$watch = [Diagnostics.Stopwatch]::StartNew()
$results = $runs.GetEnumerator() | ForEach-Object { @{ Name = $_.Key; Filter = $_.Value } } |
    ForEach-Object -ThrottleLimit 4 -Parallel {
        $partWatch = [Diagnostics.Stopwatch]::StartNew()
        $log = Join-Path $using:logs "$($_.Name).log"
        $desktop = $using:OnDesktop ? "" : "StilionTests-$PID-$($_.Name)"
        $command = "cmd.exe /d /s /c `"`"$using:executable`" -noColor $($_.Filter) > `"$log`" 2>&1`""
        $exitCode = [DesktopRunner]::Run($desktop, $command, $using:root, $using:TimeoutSeconds * 1000)
        $text = @(Get-Content $log)
        $summary = $text | Select-String "Total: (\d+), Errors: \d+, Failed: \d+, Skipped: \d+" | Select-Object -Last 1
        [pscustomobject]@{
            Name = $_.Name
            ExitCode = $exitCode
            Seconds = [int]$partWatch.Elapsed.TotalSeconds
            Summary = $summary ? $summary.Matches[0].Value : "no summary"
            Total = $summary ? [int]$summary.Matches[0].Groups[1].Value : 0
            Failures = @($text | Select-String -SimpleMatch "[FAIL]" | ForEach-Object { $_.Line.Trim() })
            Log = $log
        }
    }

$failed = $false
foreach ($result in $results) {
    $outcome = $null -eq $result.ExitCode ? "stopped after $TimeoutSeconds seconds" : "exit code $($result.ExitCode)"
    Write-Host "$($result.Name): $($result.Summary), $outcome, $($result.Seconds) seconds."
    if ($result.ExitCode -ne 0 -or $result.Total -eq 0) {
        $failed = $true
        $result.Failures | Write-Host
        Write-Host "The full log is $($result.Log)."
    }
}

$total = ($results | Measure-Object Total -Sum).Sum
if ($failed) { throw "The app's tests failed." }
Write-Host "The app's tests passed: $total in $([int]$watch.Elapsed.TotalSeconds) seconds."
