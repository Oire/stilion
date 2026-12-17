# Publishes punctum.exe with ./scripts/Test-Publish.ps1 (which also runs its smoke check), runs it
# with --measure-coloring, and prints the measurements against the coloring spike's budgets
# (docs/plans/completed/001-coloring-spike.md): the lines in view colored within 300 ms of opening, and a
# keystroke colored in under 16 ms at the 95th percentile, judged on keystrokes sent as WM_CHAR, as
# the keyboard types (WriteText and EM_REPLACESEL are printed for comparison). The JSON stays in
# artifacts/measurements.json. Not run in CI: the numbers depend on the machine.
param(
    [string]$Runtime = "win-x64",
    [int]$TimeoutSeconds = 1800,
    # Measures the build already in artifacts/publish instead of publishing again.
    [switch]$NoPublish
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$name = "punctum"
$executable = Join-Path $root "artifacts/publish/$name.exe"
$output = Join-Path $root "artifacts/measurements.json"
$openBudget = 300
$keystrokeBudget = 16

if (-not $NoPublish) {
    & (Join-Path $PSScriptRoot "Test-Publish.ps1") -Runtime $Runtime
}
if (-not (Test-Path $executable)) { throw "There is no $executable to measure." }

Remove-Item $output -ErrorAction SilentlyContinue
$failureFile = Join-Path ([IO.Path]::GetTempPath()) "punctum-measure-coloring.txt"
Remove-Item $failureFile -ErrorAction SilentlyContinue
Write-Host "Measuring coloring. This takes about ten minutes, with a window opening and closing."
$process = Start-Process $executable -ArgumentList "--measure-coloring", "--out", "`"$output`"" -PassThru
# Opening the handle now keeps the exit code readable after the process has gone.
$null = $process.Handle
if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
    Stop-Process -Id $process.Id
    throw "The published $name did not finish measuring within $TimeoutSeconds seconds."
}
if ($process.ExitCode -ne 0) {
    $failure = (Test-Path $failureFile) ? "`n$(Get-Content $failureFile -Raw)" : ""
    throw "The published $name exited with $($process.ExitCode).$failure"
}

$measurements = Get-Content $output -Raw | ConvertFrom-Json

function Format-Ms([double]$value) { "{0:0.0} ms" -f $value }

# "met" or "missed by N ms" for a value against its budget.
function Format-Budget([double]$value, [double]$budget) {
    if ($value -le $budget) { "met" } else { "missed by $(Format-Ms ($value - $budget))" }
}

# One line for a series of timings: the median and 95th percentile against the budget, then where
# the time went, each as its median and 95th percentile: RichEdit taking the write or the scroll
# is the total less the controller's part.
function Write-Series([string]$title, $series, [double]$budget) {
    $verdict = $budget -gt 0 ? ", budget $budget ms at the 95th percentile: $(Format-Budget $series.totalMs.p95 $budget)" : ""
    Write-Host ("  {0}: median {1}, 95th percentile {2}, slowest {3}{4}." -f $title,
        (Format-Ms $series.totalMs.p50), (Format-Ms $series.totalMs.p95), (Format-Ms $series.totalMs.max), $verdict)
    Write-Host ("    Where the time went, median and 95th percentile: the controller {0}, of which reading the text {1}, tokenizing {2}, SetStyles {3}." -f
        (Format-Pair $series.controllerMs), (Format-Pair $series.readingMs), (Format-Pair $series.tokenizingMs), (Format-Pair $series.applyingMs))
    Write-Host ("    Colors set: median {0}, at most {1}. Lines tokenized again: median {2}, at most {3}." -f
        $series.runsSet.p50, $series.runsSet.max, $series.linesRetokenized.p50, $series.linesRetokenized.max)
}

function Format-Pair($percentiles) { "{0:0.0} and {1:0.0} ms" -f $percentiles.p50, $percentiles.p95 }

$build = $measurements.isNativeAot ? "Native AOT" : "JIT"
if ($measurements.isDebugBuild) { $build += ", Debug build: these numbers say nothing about the budgets" }
Write-Host ""
Write-Host "Coloring measurements, $($measurements.lineCount) lines per sample."
Write-Host "Machine: $($measurements.processor), $($measurements.windows), $($measurements.runtime), $build."
$missed = 0
foreach ($sample in $measurements.samples) {
    Write-Host ""
    Write-Host "$($sample.language):"
    if ($sample.openToVisibleColoredMs -gt $openBudget) { $missed++ }
    Write-Host ("  Open to the lines in view colored: {0}, budget $openBudget ms: {1}." -f
        (Format-Ms $sample.openToVisibleColoredMs), (Format-Budget $sample.openToVisibleColoredMs $openBudget))
    Write-Host ("    Where the time went: the controller {0}, of which finding the lines {1}, tokenizing {2}, SetStyles {3}; the rest is putting the text into the control." -f
        (Format-Ms $sample.openControllerMs), (Format-Ms $sample.openReadingMs), (Format-Ms $sample.openTokenizingMs), (Format-Ms $sample.openApplyingMs))
    Write-Host ("  Every line tokenized, in steps while idle: {0} after opening. Tokenizing every line at once takes {1}." -f
        (Format-Ms $sample.openToFullyTokenizedMs), (Format-Ms $sample.fullLoadMs))
    # Each keystroke is measured three ways (see KeystrokeMethod). The budget is judged on WM_CHAR,
    # the way a key typed on the keyboard reaches the control; the other two are for comparison.
    foreach ($keystrokes in $sample.keystrokes) {
        $judged = $keystrokes.method -eq "CharMessage"
        $how = switch ($keystrokes.method) {
            "CharMessage" { "typed as WM_CHAR, as the keyboard types" }
            "WriteText" { "written with WriteText, for comparison" }
            "ReplaceSelection" { "written with EM_REPLACESEL, for comparison" }
            default { $keystrokes.method }
        }
        Write-Host "  Keystrokes $($how):"
        $series = [ordered]@{
            "Typing near the start" = $keystrokes.typingAtStart
            "Typing in the middle" = $keystrokes.typingInMiddle
            "Typing near the end" = $keystrokes.typingAtEnd
            "Typing /* near the top, to the next */" = $keystrokes.commentOpened
            "Closing it with */" = $keystrokes.commentClosed
            "Typing /* near the top, to the end of the file" = $keystrokes.commentOpenedToEnd
            "Closing that one with */" = $keystrokes.commentClosedToEnd
        }
        foreach ($title in $series.Keys) {
            if ($judged -and $series[$title].totalMs.p95 -gt $keystrokeBudget) { $missed++ }
            Write-Series "  $title" $series[$title] ($judged ? $keystrokeBudget : 0)
        }
    }
    # Page Down has no budget of its own; a keystroke's is the nearest.
    Write-Series "Page Down to colored, no budget of its own" $sample.pageDown 0
}

Write-Host ""
Write-Host ($missed -eq 0 ? "Every budget is met." : "Budgets missed: $missed.")
Write-Host "The measurements are in $output."
