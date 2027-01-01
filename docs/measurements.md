# Measurements of the published build

What `./scripts/Measure-Performance.ps1` measured on the published `stilion.exe`, the latest first, against the budgets of
the [roadmap](plans/000-master-plan.md): the window appears in under 300 ms, a keystroke is colored in under 16 ms (the
95th percentile, in a 5,000-line file), a file opens to the lines in view colored within 300 ms, and a search in a project
of 10,000 files gives its first result in under 200 ms. How coloring is measured, and what was found before there was a
published build to measure, is in [the coloring spike's results](spikes/coloring.md).

- **A budget is about the usual run**, the median of the runs after the first (the user's decision in Phase 1). The first
  run comes just after publishing, when Windows still has to load the files from the disk.
- **JAWS runs throughout**, since the maintainer always has it on.
- **The numbers depend on the machine and on what else it does**, so each part says how busy it was.

## Phase 3: startup, coloring and search

Measured on 2026-12-31, on the published 1.0.0.65 (32.6 MB, ripgrep 16.0.0), with JAWS running, on a 12th Gen Intel Core
i7-1270P. **Every budget is met**, startup's on the quieter of two runs.

### Startup

Ten starts each, in milliseconds. The processor's load just before was 37% for the first run and 11% for the second:

- **An empty session**, the budget's measure: at 11%, the first 233, then a median of 236 and at most 250. At 37%, the first
  377, then a median of 463 and at most 506: missed.
- **A session of eight tabs and a folder:** at 11%, 541, then 534 and 539. At 37%, 746, then 801 and 976.
- **A second copy handing over a file**, until it exits: at 11%, 46, then 42 and 51. At 37%, 47, then 41 and 46. Until the
  running window shows the file: 49, then 48 and 54; and 58, then 60 and 68.

To see whether Phase 3 made startup slower, 1.0.0.18, from before it, and 1.0.0.65 were started in turns on the same quiet
computer, 14 times each: medians of 254 and 267 ms. So it costs about 13 ms, within the budget.

### Coloring

With the load at about 8% before. Keystrokes are typed as `WM_CHAR`, their 95th percentiles in milliseconds: typing near the
start, in the middle, near the end; `/*` to the next `*/` and closing it; `/*` to the end of the file and closing it:

- **C#:** 6.0, 5.9, 5.8; 4.6, 6.6; 6.4, 6.3. Opening 99.3 ms.
- **PHP:** 5.6, 5.8, 6.9; 6.0, 6.0; 4.5, 6.3. Opening 95.6 ms.
- **C++:** 6.8, 8.7, 12.2; 8.5, 12.2; 4.3, 6.3. Opening 85.1 ms.
- **JavaScript:** 6.7, 7.9, 5.8; 5.3, 5.4; 4.1, 6.4. Opening 47.7 ms.

A few single keystrokes took longer, up to 66 ms, in C++ and JavaScript. Tokenizing took 2.3 ms or less at the 95th
percentile, and `SetStyles` 4.1 ms or less.

### Search

The first result, from the start of the search, ten runs each, in milliseconds; the first run, then the other nine's median
and slowest:

- **A common word** (`return`, 20,000 results, where a search stops): 103, then 25 and 28.
- **A word in one file alone** (`quokka`): 227, then 168 and 276.
- **A regular expression** (`const \w+ = \d+`, 20,000 results): 40, then 30 and 33.
- **A case-sensitive whole word** (`Task`, 11,922 results): 33, then 29 and 38.

The rare word is the closest to the budget: its first run and two of the other nine (263 and 276 ms) took over 200 ms.
Most of its time goes into opening every file, which an antivirus program checks. Its usual run is within the budget.

A whole search took 250 to 351 ms at the median, and listing the files, as Quick Open does, 39 ms; neither has a budget.

## Phase 1: startup and coloring

Task 29 renamed `Measure-Coloring.ps1` to `./scripts/Measure-Performance.ps1` and added startup to it:
the published executable, started until its process has a visible main window, 10 times each, with
an empty session (the budget's measure, the first run cold, just after publishing), with a session
of eight tabs and a folder to restore (five C# files, two Markdown files, a PowerShell script, the
longest about 2,900 lines: Phase 1's plan, since replaced by the coloring spike's results, which won't
move when the plan does), and as a second copy handing a file to the copy running, timed until
it exits and until the running window's title names the file. Each copy runs apart from the
Stilion in use (`--instance`), its temporary folder, and so its settings, session and logs, a
folder of the script's own. Coloring is measured as before, in a real `MainWindow`.

**The machine was busy.** A 12th Gen Intel Core i7-1270P, on 2026-12-18, the published build (28.4 MB),
**with JAWS running** throughout and NVDA not. A Zoom call ran, and another build (nine MSBuild
processes) ran on the machine for much of the day; the processor's load, sampled before the run,
was 30 to 50%. The parts the tokenizer has nothing to do with were slower than in Task 14's quiet
run (reading the text 0.6 to 1.1 ms at the median where it took 0.3 to 0.5, ordinary keystrokes
up to 43 ms at the median), as in Task 16a's run.

Startup, from starting the process until its window is shown (milliseconds; the first run, then
the other nine's median and slowest):

- **An empty session:** 365, then 381 and 778: the 300 ms budget missed. An earlier run the same
  day, before the change below, with the load at about 30% and no call: 439, then 241 and 300.
- **A session of eight tabs and a folder:** 719, then 805 and 930. Before the change, on the
  quieter machine: 1,197, then 1,395 and 2,260.
- **A second copy handing over a file:** it exits after 95, then 226 and 397, and the running window
  shows the file after 128, then 306 and 1,109. On the quieter machine: 58, then 59 and 65, and 72,
  then 68 and 100.

Where startup goes, from timestamps a build written for the purpose sent to the standard error
(not kept; it ran slower than the plain build, 450 to 600 ms to the window with an empty session, so
these are shares, not budgets): the runtime and the executable's loading until `Main`, 50 to 60
ms; claiming the single instance, about 10 ms; logging, the settings and the appearance, about 10
ms; prism, 7 to 14 ms; then `MainWindow`'s constructor, most of the rest: the frame 35 to 50 ms, the
grammar and theme catalogs 15 to 20 ms, the explorer pane 50 to 70 ms, the tabs 40 to 60 ms, the
menus 25 to 45 ms, the status bar about 100 ms (a status bar of seven fields created in a test,
after other controls, takes 18 to 26 ms, about 3 ms a field; the rest is the frame's first
controls), and the first editor page 160 to 230 ms, of which creating its RichEdit control 50 to 70
ms; showing the window 40 to 50 ms. None of it is one thing to defer: the window's controls are the
window.

Restoring a session cost about a quarter of a second a tab on the GUI thread (the page and its
RichEdit control 25 to 60 ms, decoding the file and making it current 20 to 35 ms, putting the
text in and coloring the view 100 to 340 ms, the first file of a language loading its grammar), and
Task 27 restored every tab before showing the window. **Task 29 shows the window once its place, its
folder and its current tab are back** (`MainWindow.RestoreAsync` with a callback, which `Program`
gives): the other tabs come back behind it, each on its tab in order (`EditorTabs.Insert`), never
made current nor given the focus (`EditorPage.ShowText` with `takeFocus` false), and once the
window is shown its current tab is the user's: nothing selects the restored one again. A current tab
that can't come back restores every tab first, as before. The folder stays before the window: the
tabs of files in it are read and saved through its workspace. Not deferred: prism (7 to 14 ms), and
the grammars, whose warm-up Task 16a found unneeded with TextMateSharp 3.0.2.

Coloring, the 95th percentiles of keystrokes typed as `WM_CHAR`, in milliseconds: typing near the
start, in the middle, near the end; `/*` to the next `*/` and closing it; `/*` to the end of the
file and closing it:

- **C#:** 13.3, 13.3, 13.6; 9.9, 10.6; 10.2, 11.0: every budget met. Opening 258.1 ms.
- **PHP:** 23.3, 20.4, 20.1; 22.8, 21.8; 16.3, 17.2. Opening 151.3 ms.
- **C++:** 16.3, 33.9, 40.0; 18.9, 20.0; 16.6, 11.4. Opening 301.1 ms, missed by 1.1 ms.
- **JavaScript:** 15.4, 70.0, 74.4; 13.3, 13.1; 47.9, 44.4. Opening 72.7 ms.

The tokenizing in every comment case was 4.0 ms or less at the 95th percentile (C++'s `/*` the
most), and `SetStyles` 2.5 to 9.6 ms; the misses are RichEdit's, `SetStyles`' and the busy machine's,
as in Task 16a's run, and C# met every budget in the same run.

**The Done-when line stays open:** on this busy machine the window missed 300 ms with an empty
session (381 ms at the median) and some keystrokes missed 16 ms. The quieter run before met the
empty session's median (241 ms) but not its cold first run (439 ms). A run on a quiet machine
decides it.

### On a quiet machine, before the pull request

Measured on 19 December 2026 with `./scripts/Measure-Performance.ps1` on the published build
(28.5 MB), with JAWS running and NVDA not, nothing else building, on the same i7-1270P, processor
load mostly between 1 and 40% from OneDrive and audio:

- **Startup, the window shown:** with an empty session, warm starts had a median of 238 to 248 ms
  over two runs (13 starts), within the 300 ms budget; the first, cold start took 314 and 419 ms. The
  user's decision: the budget is about the usual, warm start, so it counts as met; the cold start's
  extra time is Windows loading the executable from disk. With a session of 8 tabs and a folder, the
  window showed in 525 to 755 ms (median about 600), once its current tab was back. A second copy
  handing over a file exited in 43 to 73 ms, and the running window showed the file 52 to 138 ms
  after the second copy started.
- **Coloring, keystrokes typed as `WM_CHAR`, 95th percentile:** typing `/*` near the top and closing
  it with `*/`, to the next `*/` and to the end of the file, took 4.6 to 9.1 ms in C#, PHP, C++ and
  JavaScript, within the 16 ms budget; ordinary typing near the start, the middle and the end took 8.2
  to 12.1 ms. Tokenizing was 2.5 ms or less in every case; the rest was reading the text and
  `SetStyles`.
- **Opening a 5,000-line file to the lines in view colored:** C# 47.9 ms, JavaScript 64.4 ms, C++ 117.7
  ms, PHP 145.1 ms, within the 300 ms budget.
