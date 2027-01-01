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
#   ./scripts/Test-App.ps1 -AtOnce 3                           fewer parts at the same time, on a busy or a small computer
#   ./scripts/Test-App.ps1 -Language fr -NoBuild               one catalog's mnemonics, read from its .po file;
#                                                              several languages can run at the same time
param(
    [string[]]$Class,
    [string]$Language,
    [switch]$OnDesktop,
    [switch]$NoBuild,
    [int]$AtOnce = 4,
    [int]$TimeoutSeconds = 540
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$project = Join-Path $root "tests/Stilion.Tests"
$executable = Join-Path $root "tests\Stilion.Tests\bin\Debug\Stilion.Tests.exe"
$logs = Join-Path $root "TestResults\app"
$namespace = "Oire.Stilion.Tests"

# The long classes, in parts that start in this order, $AtOnce of them at the same time. Every test that uses the
# clipboard is in one part, because all the parts apart from the user share one. Whatever isn't named here runs in the
# part "rest". Each takes 12 to 45 seconds when it runs alone, but for "windows", which takes twice that: several processes that
# open main windows at the same time slow each other down in Windows, on any desktop, and two such parts take longer
# together than one after the other. So the tests that do little else are in that one part, while the others run beside
# it. docs/architecture/testing.md says how to keep the parts even.
$parts = [ordered]@{
    windows = "Ui.MainWindowTests", "Ui.PaneNavigatorTests", "Ui.EditorTabsTests", "Ui.TabSwitcherTests",
        "Ui.ThemeMenuTests", "Ui.WordWrapTests", "Ui.FindReplaceControllerTests", "Ui.UpdateControllerTests",
        "Ui.RipgrepControllerTests", "Ui.LanguageImportTests", "Ui.Panes.BottomPaneTests",
        "Ui.Panes.NotificationsPaneTests", "Ui.Panes.SearchPaneTests", "Ui.Panes.SearchResultRestTests", "Ui.Panes.SearchResultTreeTests",
        "Ui.Dialogs.SettingsDialogTests",
        "Ui.Dialogs.CommandPaletteDialogTests", "Search.SearchControllerTests", "Search.SearchProgressTests", "Search.SearchResultOpeningTests",
        "Documents.DocumentServiceTests", "Services.CommandLineRouterTests", "Localization.KeyNamesTests",
        "Localization.LabelFitTests", "Localization.MnemonicTests", "Localization.TextDirectionTests",
        "Localization.RightToLeftNamesTests", "Localization.StockLabelTests", "Localization.SpokenTextTests"
    # This part and "installer" start other programs: the shells, PowerShell, and stilion.exe itself.
    commands = "Installer.BinCommandTests", "Installer.InstallerTestStepsTests", "Tools.ToolScriptTests"
    installer = "Installer.AppcastScriptTests", "Installer.AppCommandTests"
    # Whatever no other part names.
    rest = @()
    coloring = "Coloring.ColoringControllerTests", "Coloring.ColoringLeavesEditingAloneTests",
        "Coloring.UiaProviderBlockerTests", "Coloring.ViewportTests", "Coloring.GrammarCatalogTests",
        "Coloring.TokenizerCompatibilityTests", "Measuring.ColoringMeasurerTests", "Measuring.SearchMeasurerTests",
        # They open main windows too, but wait most of the time for what goes on in them.
        "Documents.LargeFileOpeningTests", "SmokeTests"
    # Each of these tests waits a second in all for events, or a search, that shouldn't come.
    silence = "Accessibility.ColoringSilenceTests", "Accessibility.SearchResultsSilenceTests", "Search.SearchAsYouTypeTests"
    clipboard = "Ui.FieldClipboardTests", "Ui.EditorPageTests", "Ui.EditorContextMenuTests", "Ui.ClipboardSnapshotTests",
        "Ui.ClipboardInUseTests", "Editing.PlainTextDropTests", "Search.SearchResultCopyTests"
    # These wait for the disk.
    files = "Documents.DiskChangeWatcherTests", "Documents.AutoSaverTests", "Search.QuickOpenControllerTests",
        "Services.SessionServiceTests"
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
        $runs[$part] = $part -eq "rest" ? (($named | ForEach-Object { "-class- $namespace.$_" }) -join " ") :
            (($parts[$part] | ForEach-Object { "-class $namespace.$_" }) -join " ")
    }
}

Add-Type -Path (Join-Path $PSScriptRoot "DesktopRunner.cs")

# A part whose tests need visible windows fails where the station has no screen: this says so first.
Write-Host "$($runs.Count) parts, $AtOnce at once, on $([Environment]::ProcessorCount) processors, from window station $([DesktopRunner]::Station)."
New-Item -ItemType Directory -Force $logs | Out-Null
$watch = [Diagnostics.Stopwatch]::StartNew()
$results = $runs.GetEnumerator() | ForEach-Object { @{ Name = $_.Key; Filter = $_.Value } } |
    ForEach-Object -ThrottleLimit $AtOnce -Parallel {
        $partWatch = [Diagnostics.Stopwatch]::StartNew()
        $log = Join-Path $using:logs "$($_.Name).log"
        # How long each test took, for keeping the parts even.
        $times = [IO.Path]::ChangeExtension($log, "xml")
        # An earlier run's, which a run that ends before its time would leave there as its own.
        Remove-Item $log, $times -ErrorAction Ignore
        $desktop = "StilionTests-$PID-$($_.Name)"
        $command = "cmd.exe /d /s /c `"`"$using:executable`" -noColor $($_.Filter) -result-xml `"$times`" > `"$log`" 2>&1`""
        $timeout = $using:TimeoutSeconds * 1000
        $exitCode = if ($using:OnDesktop) {
            [DesktopRunner]::Run("", $command, $using:root, $timeout)
        } elseif ($_.Name -eq "visible") {
            [DesktopRunner]::Run($desktop, $command, $using:root, $timeout)
        } else {
            [DesktopRunner]::RunApart($desktop, $command, $using:root, $timeout)
        }
        $text = (Test-Path $log) ? @(Get-Content $log) : @()
        $summary = $text | Select-String "Total: (\d+), Errors: \d+, Failed: \d+, Skipped: \d+" | Select-Object -Last 1
        [pscustomobject]@{
            Name = $_.Name
            ExitCode = $exitCode
            Seconds = [int]$partWatch.Elapsed.TotalSeconds
            Summary = $summary ? $summary.Matches[0].Value : "no summary"
            Total = $summary ? [int]$summary.Matches[0].Groups[1].Value : 0
            Log = $log
            Times = $times
        }
    }

# What each test that failed says, and its stack, as "dotnet test" shows them; on GitHub, also where the run and the pull
# request list what went wrong. A part that ended before its time has written no results, so the end of its log says why.
function Show-Failures($Part) {
    $failures = (Test-Path $Part.Times) ?
        @(Select-Xml -Path $Part.Times -XPath "//test[@result='Fail'] | //errors/error" | ForEach-Object Node) : @()
    if ($failures.Count -eq 0) {
        Write-Host "No test of $($Part.Name) failed by itself. The end of its log:"
        if (Test-Path $Part.Log) { Get-Content $Part.Log -Tail 40 | Write-Host }
        Show-OnGitHub "The app's tests, $($Part.Name)" "The part failed, and none of its tests by itself: the log has its end."
    }
    foreach ($failure in $failures) {
        # xunit writes quotes there as C# does.
        $message = $failure.SelectSingleNode("failure/message").InnerText.Replace('\"', '"')
        Write-Host "`nfailed $($failure.name)`n$message`n$($failure.SelectSingleNode("failure/stack-trace").InnerText)"
        Show-OnGitHub $failure.name $message
    }
}

function Show-OnGitHub([string]$Title, [string]$Message) {
    if (-not $env:GITHUB_ACTIONS) { return }
    $escape = { param($text) $text.Replace("%", "%25").Replace("`r", "%0D").Replace("`n", "%0A") }
    $name = (& $escape $Title).Replace(":", "%3A").Replace(",", "%2C")
    Write-Host "::error title=$name::$(& $escape $Message)"
}

$failed = $false
foreach ($result in $results) {
    $outcome = $null -eq $result.ExitCode ? "stopped after $TimeoutSeconds seconds" : "exit code $($result.ExitCode)"
    Write-Host "$($result.Name): $($result.Summary), $outcome, $($result.Seconds) seconds."
    if ($result.ExitCode -ne 0 -or $result.Total -eq 0) {
        $failed = $true
        Show-Failures $result
        Write-Host "The full log is $($result.Log)."
    }
    if (Test-Path $result.Times) {
        Select-Xml -Path $result.Times -XPath "//test[@result='Skip']" | ForEach-Object Node |
            ForEach-Object { Write-Host "  skipped $($_.name): $($_.SelectSingleNode("reason").InnerText)" }
    }
}

$total = ($results | Measure-Object Total -Sum).Sum
if ($failed) { throw "The app's tests failed." }
Write-Host "The app's tests passed: $total in $([int]$watch.Elapsed.TotalSeconds) seconds."
