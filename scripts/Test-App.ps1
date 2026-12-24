# Runs the app's tests on hidden Windows desktops, so their windows never show on the desktop someone is
# working on. The tests open hundreds of real windows, which makes the screen flash and disturbs a screen
# reader. They run in parallel parts, each a process with a desktop of its own.
#
# The desktops are in a window station apart, which has its own clipboard: a test can't reach what the user copied,
# even when it hangs and is stopped. Windows takes that station to have no screen, so the few classes that need
# visible windows run on a hidden desktop beside the user's instead, where the clipboard is the user's.
#
#   ./scripts/Test-App.ps1                                     every test
#   ./scripts/Test-App.ps1 -Class Ui.MainWindowTests           only these classes
#   ./scripts/Test-App.ps1 -Class Accessibility.ColoringSilenceTests -OnDesktop
#                                                              on the current desktop, with the screen reader and
#                                                              the user's clipboard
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

# The long classes, in parts of about the same length. Every test that uses the clipboard is in one part, because
# all the parts apart from the user share one. Whatever isn't named here runs in a part of its own, "rest".
$parts = [ordered]@{
    clipboard = "Ui.EditorPageTests", "Ui.EditorContextMenuTests", "Ui.ClipboardSnapshotTests",
        "Ui.ClipboardInUseTests", "Editing.PlainTextDropTests"
    window = "Ui.MainWindowTests", "Ui.PaneNavigatorTests", "Ui.EditorTabsTests", "Ui.ThemeMenuTests",
        "Ui.WordWrapTests"
    coloring = "Coloring.ColoringControllerTests", "Coloring.ColoringLeavesEditingAloneTests",
        "Coloring.UiaProviderBlockerTests", "Coloring.ViewportTests", "Accessibility.ColoringSilenceTests"
    # Only what fails where no window is visible, and never a class that uses the clipboard: it would be the
    # user's. A tree takes no new name from a field that isn't visible, a scroll bar tells no change, and a list box
    # doesn't tell of an item selected from code.
    visible = "Ui.Panes.ExplorerPaneTests", "Editing.SidewaysScrollerTests", "Accessibility.FilterListSilenceTests"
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
    $chosen = [ordered]@{ chosen = $Class }
    if (-not $OnDesktop) {
        $chosen["chosen"] = @($Class | Where-Object { $_ -notin $parts["visible"] })
        $chosen["visible"] = @($Class | Where-Object { $_ -in $parts["visible"] })
    }
    foreach ($part in $chosen.Keys | Where-Object { $chosen[$_].Count -gt 0 }) {
        $runs[$part] = ($chosen[$part] | ForEach-Object { "-class $namespace.$_" }) -join " "
    }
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
        $desktop = "StilionTests-$PID-$($_.Name)"
        $command = "cmd.exe /d /s /c `"`"$using:executable`" -noColor $($_.Filter) > `"$log`" 2>&1`""
        $timeout = $using:TimeoutSeconds * 1000
        $exitCode = if ($using:OnDesktop) {
            [DesktopRunner]::Run("", $command, $using:root, $timeout)
        } elseif ($_.Name -eq "visible") {
            [DesktopRunner]::Run($desktop, $command, $using:root, $timeout)
        } else {
            [DesktopRunner]::RunApart($desktop, $command, $using:root, $timeout)
        }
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
