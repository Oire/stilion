# Publishes stilion.exe with ./scripts/Test-Publish.ps1 (which also runs its smoke check), then
# measures the published build against the budgets of the master plan (docs/plans/000-master-plan.md):
#
# - Startup: the window appears in under 300 ms. The executable is started until its process has a
#   main window, a visible one, 10 times each: with an empty session (the budget's measure, the first
#   run cold, just after publishing), with a session of several tabs and a folder to restore, and as a
#   second copy handing a file to the one running (no budget of its own). Each copy runs apart from
#   the Stilion in use (--instance), with its temporary folder, and so its settings, session and logs,
#   in a folder of the script's own, deleted after.
# - Coloring: the published executable runs with --measure-coloring against the coloring budgets: the
#   lines in view colored within 300 ms of opening, and a keystroke colored in under 16 ms at the 95th
#   percentile, judged on keystrokes sent as WM_CHAR, as the keyboard types (WriteText and
#   EM_REPLACESEL are printed for comparison).
# - Search: the published executable runs with --measure-search, which opens no window, and searches a
#   sample project of 10,000 files with the ripgrep ./scripts/Get-Ripgrep.ps1 downloads: the first
#   result within 200 ms, for a common word, a word in one file alone, a regular expression and a
#   case-sensitive whole word, 10 times each. Listing the files, as Quick Open does, has no budget.
#
# The JSON stays in artifacts/startup.json, artifacts/measurements.json and artifacts/search.json.
# Windows open and take the focus throughout startup and coloring. Not run in CI: the numbers depend on
# the machine; run it with JAWS running, and record them in docs/measurements.md.
param(
    [string]$Runtime = "win-x64",
    [int]$TimeoutSeconds = 1800,
    # How many times each startup is measured.
    [int]$StartupRuns = 10,
    # Measures the build already in artifacts/publish instead of publishing again.
    [switch]$NoPublish,
    # Measures startup only, not coloring, which takes about ten minutes, nor search.
    [switch]$StartupOnly
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$name = "stilion"
$executable = Join-Path $root "artifacts/publish/$name.exe"
$output = Join-Path $root "artifacts/measurements.json"
$startupOutput = Join-Path $root "artifacts/startup.json"
$searchOutput = Join-Path $root "artifacts/search.json"
# Where Get-Ripgrep.ps1 puts the ripgrep of this platform.
$ripgrep = Join-Path $root "artifacts/tools/ripgrep/$Runtime/rg.exe"
$startupBudget = 300
$openBudget = 300
$keystrokeBudget = 16
$searchBudget = 200
# How long a window may take to appear, or a copy to exit, before the run gives up.
$waitSeconds = 30
# The files the session of several tabs restores, copied from the repository into a folder that the
# session opens in the explorer too: code, Markdown and PowerShell, the plan the longest.
$sessionFiles = @(
    "src/Stilion/Ui/MainWindow.cs",
    "src/Stilion/Smoke.cs",
    "src/Stilion/Measuring/ColoringMeasurer.cs",
    "src/Stilion/Coloring/ColoringController.cs",
    "src/Stilion/Coloring/LineTokenizer.cs",
    "README.md",
    "scripts/Test-Publish.ps1",
    "docs/spikes/coloring.md"
)

if (-not $NoPublish) {
    & (Join-Path $PSScriptRoot "Test-Publish.ps1") -Runtime $Runtime
}
if (-not (Test-Path $executable)) { throw "There is no $executable to measure." }
if (-not $StartupOnly) {
    # Before the long part, so a download that fails doesn't end it.
    & (Join-Path $PSScriptRoot "Get-Ripgrep.ps1")
    if (-not (Test-Path $ripgrep)) { throw "There is no $ripgrep to search with." }
}

function Format-Ms([double]$value) { "{0:0.0} ms" -f $value }

# "met" or "missed by N ms" for a value against its budget.
function Format-Budget([double]$value, [double]$budget) {
    if ($value -le $budget) { "met" } else { "missed by $(Format-Ms ($value - $budget))" }
}

# The value at a percentile of $values by nearest rank, as the measurer's Percentiles takes it.
function Get-Percentile([double[]]$values, [double]$percentile) {
    $sorted = @($values | Sort-Object)
    $rank = [math]::Max(1, [math]::Ceiling($percentile / 100 * $sorted.Count))
    $sorted[$rank - 1]
}

# A new empty folder under the temporary folder, which a copy takes for its own temporary folder.
function New-RunFolder {
    $folder = Join-Path ([IO.Path]::GetTempPath()) "$name-measure-$([guid]::NewGuid().ToString('N'))"
    New-Item -ItemType Directory $folder | Out-Null
    $folder
}

# Starts the published executable with $arguments, its temporary folder (where --instance keeps the
# settings, the session and the logs) being $folder, and $environment its other variables. The handle is
# opened at once, so the exit code stays readable after the process has gone.
function Start-Stilion([string]$folder, [string[]]$arguments, [hashtable]$environment = @{}) {
    $info = [Diagnostics.ProcessStartInfo]::new($executable)
    foreach ($argument in $arguments) { $info.ArgumentList.Add($argument) }
    $info.UseShellExecute = $false
    $info.WorkingDirectory = $folder
    $info.Environment["TEMP"] = $folder
    $info.Environment["TMP"] = $folder
    foreach ($variable in $environment.Keys) { $info.Environment[$variable] = $environment[$variable] }
    # wxWidgets' debug messages would come to this console; they're read and dropped.
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $process = [Diagnostics.Process]::Start($info)
    $process.BeginOutputReadLine()
    $process.BeginErrorReadLine()
    $null = $process.Handle
    $process
}

# Waits until $condition, given the process refreshed, holds; throws when the process exits first or
# $waitSeconds pass.
function Wait-Until([Diagnostics.Process]$process, [scriptblock]$condition, [string]$what) {
    $deadline = [Diagnostics.Stopwatch]::StartNew()
    while ($true) {
        $process.Refresh()
        if (& $condition $process) { return }
        if ($process.HasExited) { throw "The published $name exited with $($process.ExitCode) before $what." }
        if ($deadline.Elapsed.TotalSeconds -gt $waitSeconds) { throw "The published $name took over $waitSeconds seconds before $what." }
        [Threading.Thread]::Yield() | Out-Null
    }
}

# Closes the copy's window, as Alt+F4 does, and waits for it to exit cleanly: the session is written then.
function Stop-Stilion([Diagnostics.Process]$process) {
    $null = $process.CloseMainWindow()
    if (-not $process.WaitForExit($waitSeconds * 1000)) {
        Stop-Process -Id $process.Id
        throw "The published $name didn't exit within $waitSeconds seconds of its window closing."
    }
    if ($process.ExitCode -ne 0) { throw "The published $name exited with $($process.ExitCode) after its window closed." }
}

# Starts a copy with $arguments in $folder and returns the milliseconds until its main window is
# shown, leaving it running.
function Measure-Window([string]$folder, [string[]]$arguments, [ref]$started) {
    $stopwatch = [Diagnostics.Stopwatch]::StartNew()
    $process = Start-Stilion $folder $arguments
    Wait-Until $process { param($p) $p.MainWindowHandle -ne [IntPtr]::Zero } "showing its window"
    $elapsed = $stopwatch.Elapsed.TotalMilliseconds
    $started.Value = $process
    $elapsed
}

# Starts and closes a copy $StartupRuns times, each with a new instance name, timing each to its
# window; $prepare gives each run's folder, $finish takes it after the copy has closed.
function Measure-Startup([scriptblock]$prepare, [scriptblock]$finish, [string[]]$arguments) {
    $timings = @()
    for ($run = 0; $run -lt $StartupRuns; $run++) {
        $folder = & $prepare
        $process = $null
        try {
            $timings += Measure-Window $folder $arguments ([ref]$process)
            # Let the window settle, as a user would look at it, before closing it.
            Start-Sleep -Milliseconds 500
            Stop-Stilion $process
        } finally {
            if ($process -and -not $process.HasExited) { Stop-Process -Id $process.Id }
            & $finish $folder
        }
    }
    , $timings
}

# One line for a series of runs: the first, then the others' median and slowest.
function Write-Runs([string]$title, [double[]]$timings, [double]$budget) {
    $rest = @($timings | Select-Object -Skip 1)
    $median = Get-Percentile $rest 50
    $verdict = $budget -gt 0 ? ", budget $budget ms: the first $(Format-Budget $timings[0] $budget), the median $(Format-Budget $median $budget)" : ""
    Write-Host ("  {0}: the first run {1}, then median {2}, slowest {3}{4}." -f $title,
        (Format-Ms $timings[0]), (Format-Ms $median), (Format-Ms ($rest | Measure-Object -Maximum).Maximum), $verdict)
    Write-Host ("    Every run: {0}." -f (($timings | ForEach-Object { "{0:0}" -f $_ }) -join ", "))
}

# Runs the published executable with --measure-search and returns what it measured. The sample project is in
# a temporary folder of the script's own, so it goes even when the run is stopped.
function Measure-Search {
    Remove-Item $searchOutput -ErrorAction SilentlyContinue
    $folder = New-RunFolder
    try {
        $process = Start-Stilion $folder @("--measure-search", "--out", $searchOutput) @{ STILION_RG = $ripgrep }
        if (-not $process.WaitForExit($TimeoutSeconds * 1000)) {
            # With the ripgrep it started, which would keep the folder from being deleted.
            $process.Kill($true)
            $process.WaitForExit()
            throw "The published $name did not finish measuring search within $TimeoutSeconds seconds."
        }
        if ($process.ExitCode -ne 0) {
            $failureFile = Join-Path $folder "$name-measure-search.txt"
            $failure = (Test-Path $failureFile) ? "`n$(Get-Content $failureFile -Raw)" : ""
            throw "The published $name exited with $($process.ExitCode).$failure"
        }
        $search = Get-Content $searchOutput -Raw | ConvertFrom-Json
        # Stilion looks elsewhere when STILION_RG names nothing.
        if ($search.ripgrep -ne [IO.Path]::GetFullPath($ripgrep)) { throw "Search ran with $($search.ripgrep), not $ripgrep." }
        $search
    } finally {
        Remove-Item -Recurse -Force $folder -ErrorAction SilentlyContinue
    }
}

# Prints what Measure-Search returned, and counts the budgets missed.
function Write-Search($search) {
    $version = (& $ripgrep --version | Select-Object -First 1)
    $build = $search.isDebugBuild ? " Debug build: these numbers say nothing about the budget." : ""
    Write-Host ""
    Write-Host "Search in a project of $($search.fileCount) files, with $version, from its start, $($search.listingMs.Count) runs each.$build"
    foreach ($series in $search.searches) {
        $what = switch ($series.kind) {
            "CommonWord" { "A common word" }
            "RareWord" { "A word in one file alone" }
            "RegularExpression" { "A regular expression" }
            "CaseSensitiveWholeWord" { "A case-sensitive whole word" }
            default { $series.kind }
        }
        $limit = $series.isLimitReached ? ", where search stops" : ""
        Write-Host ""
        Write-Host "$what, $($series.text). Results: $($series.resultCount)$limit."
        $firstResults = [double[]]$series.firstResultMs
        Write-Runs "The first result" $firstResults $searchBudget
        Write-Runs "The end, no budget of its own" $series.endMs 0
        if ($firstResults[0] -gt $searchBudget) { $script:missed++ }
        if ((Get-Percentile @($firstResults | Select-Object -Skip 1) 50) -gt $searchBudget) { $script:missed++ }
    }
    Write-Host ""
    Write-Runs "Listing the files, as Quick Open does, no budget of its own" $search.listingMs 0
}

$missed = 0
$instance = "Oire.Stilion.Measuring-$([guid]::NewGuid().ToString('N'))"
$screenReaders = @(Get-Process jfw, nvda -ErrorAction SilentlyContinue | ForEach-Object {
    @{ jfw = "JAWS"; nvda = "NVDA" }[$_.ProcessName]
} | Select-Object -Unique)
$processor = (Get-CimInstance Win32_Processor | Select-Object -First 1).Name.Trim()
$windows = [Environment]::OSVersion.Version
$size = [math]::Round((Get-Item $executable).Length / 1MB, 1)
Write-Host ""
Write-Host "Machine: $processor, Windows $windows. The published $name.exe is $size MB."
Write-Host "Screen readers running: $(($screenReaders.Count -gt 0) ? ($screenReaders -join ', ') : 'none')."
$load = (Get-CimInstance Win32_Processor | Measure-Object -Property LoadPercentage -Average).Average
Write-Host "Processor load before measuring: $load%."

Write-Host ""
Write-Host "Measuring startup. Windows open and close $($StartupRuns * 3) times, taking the focus."

# An empty session: a new temporary folder each run, so no setting, session or log is there yet.
$empty = Measure-Startup { New-RunFolder } { param($folder) Remove-Item -Recurse -Force $folder } @("--instance", $instance)

# A session of several tabs and a folder: a first copy opens them, and its window closing keeps them.
$sessionFolder = New-RunFolder
$handOver = @()
$handOverShown = @()
try {
    $project = Join-Path $sessionFolder "project"
    New-Item -ItemType Directory $project | Out-Null
    $paths = @($sessionFiles | ForEach-Object {
        $target = Join-Path $project (Split-Path $_ -Leaf)
        Copy-Item (Join-Path $root $_) $target
        $target
    })
    $process = $null
    $null = Measure-Window $sessionFolder (@("--instance", $instance, $project) + $paths) ([ref]$process)
    $last = Split-Path $paths[-1] -Leaf
    Wait-Until $process { param($p) $p.MainWindowTitle.StartsWith($last) } "opening $last"
    # Long enough for the tabs to color and the explorer to fill, before the session is kept.
    Start-Sleep -Seconds 2
    Stop-Stilion $process
    $withSession = Measure-Startup { $sessionFolder } { param($folder) } @("--instance", $instance)

    # A second copy handing a file to the running one: timed until it exits, and until the running
    # window shows the file. Two files not shown at first, in turn, so the window changes each time.
    $process = $null
    $null = Measure-Window $sessionFolder @("--instance", $instance) ([ref]$process)
    try {
        Start-Sleep -Seconds 1
        for ($run = 0; $run -lt $StartupRuns; $run++) {
            $file = $paths[$run % 2]
            $fileName = Split-Path $file -Leaf
            $stopwatch = [Diagnostics.Stopwatch]::StartNew()
            $second = Start-Stilion $sessionFolder @("--instance", $instance, $file)
            if (-not $second.WaitForExit($waitSeconds * 1000)) {
                Stop-Process -Id $second.Id
                throw "The second copy didn't hand over $fileName within $waitSeconds seconds."
            }
            $handOver += $stopwatch.Elapsed.TotalMilliseconds
            if ($second.ExitCode -ne 0) { throw "The second copy exited with $($second.ExitCode)." }
            Wait-Until $process { param($p) $p.MainWindowTitle.StartsWith($fileName) } "showing $fileName"
            $handOverShown += $stopwatch.Elapsed.TotalMilliseconds
            Start-Sleep -Milliseconds 500
        }
        Stop-Stilion $process
    } finally {
        if ($process -and -not $process.HasExited) { Stop-Process -Id $process.Id }
    }
} finally {
    Remove-Item -Recurse -Force $sessionFolder -ErrorAction SilentlyContinue
}

Write-Host ""
Write-Host "Startup, from starting the process until its window is shown, $StartupRuns runs each:"
Write-Runs "An empty session" $empty $startupBudget
$emptyMedian = Get-Percentile @($empty | Select-Object -Skip 1) 50
if ($empty[0] -gt $startupBudget) { $missed++ }
if ($emptyMedian -gt $startupBudget) { $missed++ }
Write-Runs "A session of $($sessionFiles.Count) tabs and a folder, no budget of its own" $withSession 0
Write-Runs "A second copy handing over a file, until it exits, no budget of its own" $handOver 0
Write-Runs "  Until the running window shows the file" $handOverShown 0
[ordered]@{
    measuredAt = (Get-Date).ToString("o")
    processor = $processor
    windows = "Windows $windows"
    screenReaders = $screenReaders
    sizeMb = $size
    emptySessionMs = $empty
    sessionTabs = $sessionFiles.Count
    sessionMs = $withSession
    handOverExitMs = $handOver
    handOverShownMs = $handOverShown
} | ConvertTo-Json | Set-Content $startupOutput

if (-not $StartupOnly) {
    Remove-Item $output -ErrorAction SilentlyContinue
    $failureFile = Join-Path ([IO.Path]::GetTempPath()) "$name-measure-coloring.txt"
    Remove-Item $failureFile -ErrorAction SilentlyContinue
    Write-Host ""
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

    function Format-Pair($percentiles) { "{0:0.0} and {1:0.0} ms" -f $percentiles.p50, $percentiles.p95 }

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

    $build = $measurements.isNativeAot ? "Native AOT" : "JIT"
    if ($measurements.isDebugBuild) { $build += ", Debug build: these numbers say nothing about the budgets" }
    Write-Host ""
    Write-Host "Coloring measurements, $($measurements.lineCount) lines per sample."
    Write-Host "Machine: $($measurements.processor), $($measurements.windows), $($measurements.runtime), $build."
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
    Write-Host "Measuring search. This takes under a minute, with no window."
    Write-Search (Measure-Search)
}

Write-Host ""
Write-Host ($missed -eq 0 ? "Every budget is met." : "Budgets missed: $missed.")
Write-Host "The measurements are in $($StartupOnly ? $startupOutput : "$startupOutput, $output and $searchOutput")."
