# Phase 3: navigation and search

## Overview

Phase 1 made Stilion a local editor. This phase lets the user find things in a project without
leaving the keyboard: the search pane (Ctrl+Shift+F) searches every file with ripgrep and streams its
results into a tree; Quick Open (Ctrl+P) finds a file by typing part of its name; the command palette
(Ctrl+Shift+P) runs any command by name. Go to Symbol needs a language server and comes in Phase 4,
on the filter-and-list dialog this phase builds.

Search goes through `IWorkspace`, so Phase 5's remote workspaces search on the remote machine with
the same ripgrep JSON, and the app's side doesn't change.

See `docs/plans/000-master-plan.md` for the whole design; its "Decisions already made" are binding.

**Written before Phase 1 landed.** This plan names types Phase 1's plan
(`002-local-editor-core.md`, or `completed/002-local-editor-core.md` once it has landed) creates:
`IWorkspace`, `LocalWorkspace`, `CommandCatalog`, `MainWindow`, `EditorTabs`, `PaneNavigator`,
`DocumentService`, `IAnnouncer`, `CapturingAnnouncer`, `SettingsService`, `IgnoreRules`, `LineMap`,
`LanguageDialog`. Before Task 1, check each against the code, and update this plan where Phase 1
named or built something differently (mark the changes with "➕"). ➕ Phase 2 (`completed/003-first-release.md`,
added on 2026-12-20, when the phases were renumbered) came in before this one: it builds the bottom
pane (`BottomPane`), notifications (`NotificationCenter`, the Notifications page) and the installer
(`installer/stilion.iss`, `Build-Installer.ps1`, `Test-Installer.ps1`), so this plan no longer builds
the bottom pane, and ships `rg.exe` in that installer.

➕ **What Phase 2 left for this one**, checked on 2026-12-23 as it ended:

- A page of the bottom pane is a `BottomPanePage` its owner gives `BottomPane.Add`, its controls made as it first
  shows; showing it is `BottomPane.Select`, then `PanelSplitter.ShowPane` (`docs/architecture/notifications.md`).
- A string goes through `Utils/Translation`, never WxKit's `Gettext`, and into all five catalogs. A shortcut named in
  a sentence goes in through `KeyNames.Show`. A new word goes into `docs/glossaries/` first.
- Every new menu, dialog and page joins the tests' `WindowCatalog`, or `MnemonicTests` fails. A page's letters share Alt
  with the menu bar.
- In Hebrew, fields that hold a query, a pattern or a path are made through `TextDirection.MakeLeftToRight`, and
  controls that list files or lines of code through `TextDirection.ReadLeftToRight`.
- Tests run where no window is visible. A class that fails for that alone goes in `Test-App.ps1`'s `visible` part, never
  one that uses the clipboard (`docs/architecture/testing.md`).

## Done when

- [x] Ctrl+Shift+F shows the search pane with the query, Match case, Whole word, Regular expression,
  and include and exclude patterns, each labeled; the pane is hidden until then
- [x] results stream into a tree, files as roots with their counts and matches one level down, without
  moving the focus or the tree's selection; a new search cancels the running one; results stop at
  20,000; the end is announced once as "N results in M files"
- [x] Enter on a match, or F4 and Shift+F4 from anywhere, open the match with it selected
- [x] Ctrl+P opens Quick Open, which finds files by fuzzy name, respecting `.gitignore` and the exclude
  settings, and opens one at a line with `name:line`
- [x] Ctrl+Shift+P opens the command palette, which lists every enabled command with its shortcut and
  runs the one chosen
- [x] the first search result arrives in under 200 ms in a 10,000-file project, in the published
  build's measurements
- [x] ➕ the installer ships `rg.exe`; when no `rg` is found, a notification offers to download the pinned
  release, checked against its SHA-256, and search works once it's there
- [x] ➕ the pinned tools (ripgrep, and gettext from Phase 2) are listed in one manifest, and a weekly
  workflow opens a pull request when a newer release of one comes out
- [x] all validation commands pass

## Validation commands

- build: `dotnet build Stilion.slnx`
- test: `./scripts/Test-App.ps1`
- Engine tests: `dotnet test --project tests/Stilion.Engine.Tests`
- format check: `dotnet format Stilion.slnx --verify-no-changes`
- ➕ catalogs: `./scripts/Check-Catalogs.ps1`
- ripgrep for tests (from Task 1, once per machine): `./scripts/Get-Ripgrep.ps1`
- publish and smoke run: `./scripts/Test-Publish.ps1`
- installer (it really installs on the computer, so only once its user has agreed): ➕
  `./installer/Build-Installer.ps1 -AllowDirty`, then `./installer/Test-Installer.ps1`
- measurements (not in CI, with JAWS running): `./scripts/Measure-Performance.ps1`

## Context

### Read first

- The conventions: `CLAUDE.md` (above all the accessibility rules on commands, focus and
  announcements), and from `docs/architecture/`:
  - `files-and-session.md`: before Tasks 3 to 5 (the workspace, and the `tools` folder among the app's
    own), and Tasks 7 and 9 (opening files).
  - `editor.md`: before Tasks 2 and 7 (columns, and where a match is in the text).
  - `notifications.md`: before Task 5 (the missing ripgrep); `releasing.md`: before Task 5 (the installer).
  - `localization.md`: before any task that adds a string the user sees.
  - `testing.md`: before writing any test in `tests/Stilion.Tests`.
- The Phase 1 plan's Decisions (the workspace, the command catalog, the announcer).
- ripgrep's JSON output: `rg --json` writes one JSON object per line, of type `begin`, `match`,
  `context`, `end` and `summary`; paths and lines come as `{"text": ...}` when they're valid UTF-8 and
  `{"bytes": <base64>}` otherwise; submatch offsets are byte offsets into the line. See ripgrep's
  `GUIDE.md` and `crates/printer/src/json.rs` (`github.com/BurntSushi/ripgrep`).

### The code this phase builds on

- `src/Stilion.Engine/Workspaces/`: `IWorkspace` and `LocalWorkspace` get `SearchAsync` and
  `ListFilesAsync`.
- `src/Stilion/Ui/MainWindow.cs`, `PaneNavigator.cs` (F6 order), `Ui/Commands/CommandCatalog.cs`.
- `src/Stilion/Ui/Dialogs/LanguageDialog.cs` (Phase 1's filter-and-list dialog for Change Language),
  which moves onto this phase's `FilterListDialog`.
- `src/Stilion/Measuring/` and `scripts/Measure-Performance.ps1`.

### Decisions already made (do not revisit)

- **Search is ripgrep with `--json`** (master plan). `rg.exe` ships in the installer beside
  `stilion.exe` (➕ Phase 2's installer; Task 5 adds it); the publish output stays one executable, so `./scripts/Test-Publish.ps1`'s
  check is unchanged. In development and tests, `./scripts/Get-Ripgrep.ps1` downloads a pinned
  release, checked against its SHA-256, into `artifacts/tools/ripgrep/<rid>/`. The Linux build it
  also fetches (`x86_64-unknown-linux-musl`, static) is what Phase 5 uploads with the agent.
  ➕ `rg.exe` is never inside `stilion.exe`: Windows runs an executable only from a file of its own, so
  an embedded one would have to be written out to disk at run time, which antivirus programs distrust,
  and would add about 6 MB to an executable that starts in under 300 ms. Beside it, the installer
  replaces it with each Stilion update.
- **Where `rg` is found**: the `STILION_RG` environment variable, then `rg.exe` beside `stilion.exe`,
  then ➕ the copy downloaded on request (`%LOCALAPPDATA%\Oire\Stilion\tools\ripgrep\<version>\rg.exe`,
  the pinned version only), then `artifacts/tools/ripgrep/win-x64/rg.exe` above the executable
  (development), then `PATH`. When none is found, search says "Search needs ripgrep, which wasn't
  found." once, and logs where it looked. ➕ It says it through a notification (Phase 2) with a
  Download Ripgrep action, which downloads the pinned release, checks its SHA-256, and puts `rg.exe`
  in the tools folder; nothing is downloaded without the user's action.
- ➕ **Pinned tools are listed in one manifest and kept current** (the user's decision, 2026-12-20: no
  four-year-old ripgrep at the end): `src/Stilion/Tools/tools.json` names each tool Stilion downloads
  (its version, and the URL and SHA-256 of each archive per platform). `Get-Ripgrep.ps1` reads it, and
  so do Phase 2's gettext step and Phase 4's language servers; `stilion.exe` embeds it, for the download
  on request. `./scripts/Update-Tools.ps1` finds each tool's latest release, downloads its archives,
  and writes the new version and checksums; a weekly workflow runs it and opens a pull request for each
  tool that moved, so CI tests the new version before anyone merges it. A tool held back gets its
  reason in the manifest. ➕ Each archive's size is there too, for Task 5's download.
- ➕ **Ctrl+P is Quick Open.** Stilion doesn't print, in v1 or later as far as anyone plans (the master
  plan's "Not in v1"), so nothing else wants Ctrl+P.
- **What search searches**: the files ripgrep would, respecting `.gitignore` (ripgrep's own rules, not
  Phase 1's `IgnoreRules`; ➕ 2027-01-01: outside a Git repository too, Task 14), plus hidden files, minus `.git` and the exclude settings
  (`--glob !pattern`). Results come from the files on disk; matches in an open file with unsaved
  changes may be on other lines, and the pane says so when such a file is in the results.
- **The search pane** is in the bottom pane, a `Notebook` under the editor tabs, which Phase 4 also
  uses for Problems and References. Hidden by default; F6 includes it while it's shown. ➕ Phase 2
  built the bottom pane, with its Notifications page.
- **Filter-and-list dialogs** (Quick Open, the command palette, Change Language, Phase 4's Go to
  Symbol) share one `FilterListDialog`: a labeled filter box above a labeled list. Typing filters;
  Down in the filter box moves the focus into the list, where the screen reader reads the items
  natively; typing a character in the list puts the focus back in the box with that character; Enter
  in either chooses the selected item; Escape closes. Never an announcement per item.
- ➕ **The search pane's regular expressions are ripgrep's syntax** (Rust's `regex` crate), beside
  the Find dialog's .NET syntax, which Phase 1 built; the README's "Regular expressions" section
  already says the two differ.
- ➕ **The Go menu.** Phase 1 left Go to Line (Ctrl+G) on the Edit menu until this phase: the first
  task that adds a Go command (Task 7) adds `CommandMenu.Go` after View and moves Go to Line there.
- ➕ **Shortcuts go through Phase 1's `CommandCatalog`**, which refuses a label without a mnemonic,
  an id or shortcut taken twice, Ctrl+Alt with a letter or an arrow, F1, Alt+1 to Alt+9, a menu
  with a single item, and chords of more than two keystrokes (two-keystroke chords, such as Ctrl+K
  then a key, go through `ChordHandler`).

### ➕ Waiting upstream

As Phase 1's plan keeps it (`completed/002-local-editor-core.md`, "Waiting upstream"): each gap this phase found, the
workaround, and what goes when the fix lands.

- **A tree takes the focus as it's emptied**, wxWidgets/wxWidgets#15556 (open since 2013), with a fix proposed in
  wxWidgets/wxWidgets#27624 (posted 2026-12-24). `DeleteAllItems` on a tree with a hidden root, with an item after the
  selected one, gives the tree the focus while another control has it. Until a release of WxKit carries the fix,
  `SearchResultTree.Clear` (➕ 2027-01-01, before `SearchPane.ClearAsync`) takes the selection off first (`Unselect`). That goes then before `DeleteAllItems`; the
  neighbors `DeleteItem` selects, which a screen reader reads, are another matter. The explorer's tree, whose root shows,
  doesn't take the focus (tried on 2026-12-24 with the root, a folder, and a file in the middle and at the end selected).
- **The character typed, in a key event**, trypsynth/wxkit#71 (posted 2026-12-24): `KeyEventArgs` gives no character.
  On Windows `RawKeyCode` holds the right one in the BMP, and only the second half of one outside it, such as an emoji.
  Fixed on WxKit's `master` on 2026-12-30; WxKit 0.2.0, of 2026-12-24, doesn't have it, so the pinned version stays. Until a release does, a character outside the
  BMP typed in the list of a `FilterListDialog` only takes the focus to the filter box. Then `HandleListCharacter` takes
  the character from there rather than from `RawKeyCode`, and types it.

## Development approach

- One task at a time; the validation commands pass before the next task starts.
- ➕ A task that adds or changes a string the user sees translates it in every catalog in the same task
  (Phase 2's Decisions), so no catalog falls behind.
- Code changes come with tests for the new and changed behavior, success and error paths. Interface
  changes add `AccessibilityInfo` checks and captured announcements (`CapturingAnnouncer`).
- A test that can't pass until a later task is written anyway, with `Skip = "Until Task N"`.
- Tests that run ripgrep fail with a message naming `./scripts/Get-Ripgrep.ps1` when it's missing;
  they never skip silently. CI runs the script before the tests, on Windows and Linux.
- CLAUDE.md's rules apply throughout. Before each task, read in full the `docs/architecture/` files that
  "Read first" gives for it; a task that makes one of them wrong updates it in the same change.
- Every dialog closes with Escape; focus moves only when the user asked.
- When scope changes, update this plan: new tasks get a "➕" prefix, blockers a "⚠️" prefix.

## Implementation steps

### Task 1: Get ripgrep for development, tests and CI, and keep it current

#### Files
- Create: `src/Stilion/Tools/tools.json`, `scripts/Get-Ripgrep.ps1`, `scripts/Update-Tools.ps1`,
  `.github/workflows/tool-updates.yml`, `src/Stilion.Engine/Search/RipgrepLocator.cs`
- Modify: `.github/workflows/dotnet.yml` (ripgrep, and Phase 2's gettext step reading the manifest),
  `.gitignore` (if `artifacts/` isn't ignored already)
- Create: `tests/Stilion.Engine.Tests/Search/RipgrepLocatorTests.cs`
- ➕ Create: `scripts/Tools.psm1` (what the scripts and CI's gettext step share, with the manifest's fields explained),
  `src/Stilion.Engine/Search/RipgrepLocation.cs` (what the locator gives: the path, and where it looked),
  `tests/Stilion.Tests/Tools/ToolScriptTests.cs`

#### Steps
- [x] ➕ `tools.json`: the manifest the Decisions describe, with ripgrep (the latest stable release when
  this task starts) for `x86_64-pc-windows-msvc` and `x86_64-unknown-linux-musl`, and Phase 2's gettext
  moved into it from the workflow, whose "Install gettext" step has its address and SHA-256.
- [x] `Get-Ripgrep.ps1`: downloads the ripgrep release the manifest pins from
  `github.com/BurntSushi/ripgrep/releases`, checks each archive's SHA-256 before extracting, and puts
  `rg.exe` and `rg` under `artifacts/tools/ripgrep/<rid>/`. It does nothing when the right version is
  already there, and fails loudly on a checksum mismatch. PowerShell 7, runs on Windows and Linux.
- [x] ➕ `Update-Tools.ps1 [-Tool <id>]`: for each tool in the manifest, finds its latest stable release
  (GitHub's releases API; Phase 4 adds npm's registry), skips one held back, downloads the new archives,
  computes their SHA-256 and rewrites the manifest's entry. `tool-updates.yml`, weekly (`schedule`, plus
  `workflow_dispatch`): runs it, and for each tool that moved opens a pull request ("Update ripgrep to
  X.Y.Z") with the release notes' link, on which CI runs as on any other; it never merges.
  ➕ It uses the repository's own token, so it needs no secret; GitHub then holds CI's run on such a pull request until
  someone with write access presses "Approve workflows to run". A version whose pull request was closed isn't offered
  again, and a newer version's pull request closes the older one.
- [x] `RipgrepLocator`: finds `rg` in the order the Decisions give, for the platform it runs on
  (`rg.exe` or `rg`), the downloaded copy's folder handed in by the app (the Engine knows no app
  folders), and says where it looked when it finds nothing. ➕ It never looks at `artifacts` in the root of a drive, where
  any user of the computer may put a file, nor in a folder of `PATH` that depends on the current one.
- [x] CI: both jobs run `./scripts/Get-Ripgrep.ps1` (with `shell: pwsh`) before the tests.
- [x] tests: the environment variable wins; beside the executable next; the downloaded copy; the
  development path; `PATH`; none found gives the places looked at; a downloaded copy of another version
  than the pinned one is passed over
- [x] validation commands pass, and `Update-Tools.ps1`, run locally, changes nothing when nothing moved
  (➕ the workflow itself is checked after the merge: see Post-completion)

### Task 2: Parse ripgrep's JSON into search results

#### Files
- Create: `src/Stilion.Engine/Search/SearchQuery.cs`, `SearchMatch.cs`, `SearchFileResult.cs`,
  `SearchBatch.cs`, `SearchSummary.cs`, `RipgrepJsonParser.cs`, `RipgrepJsonContext.cs`, and the
  message records ripgrep's JSON needs, one per file under `Search/Ripgrep/`
- Create: `tests/Stilion.Engine.Tests/Search/RipgrepJsonParserTests.cs`, sample outputs under
  `tests/Stilion.Engine.Tests/Search/Samples/`
- ➕ Create: `src/Stilion.Engine/Search/RipgrepLineCursor.cs` (from byte offsets to the editor's lines and columns),
  `tests/Stilion.Engine.Tests/Search/RipgrepSample.cs`, `TestRipgrep.cs` (runs the pinned `rg` in a test)

#### Steps
- [x] `SearchQuery`: text, match case, whole word, regular expression, include and exclude patterns.
  `SearchMatch`: the path, the 1-based line, the 1-based column and the length in UTF-16 code units
  (what the editor counts), and the line's text for the preview. `SearchFileResult`: a path and its
  matches. `SearchBatch`: the files and matches since the last batch. `SearchSummary`: results, files,
  whether it stopped at the limit, elapsed time (➕ left out after the review: nothing used it). ➕ `SearchBatch` holds the summary, null in every batch but the last
  (Task 4).
- [x] `RipgrepJsonParser`: reads `rg --json` line by line through `RipgrepJsonContext` (System.Text.Json
  source generation), keeps `match` messages, turns each submatch's byte offsets into UTF-16 columns
  on the line's UTF-8 bytes, decodes `{"bytes": ...}` paths and lines (base64) as UTF-8 with
  replacement, and strips the line's ending from the preview.
  ➕ `ParseAsync(Stream, Action<JsonException>, CancellationToken)`: the Engine has no log, so the caller logs a malformed
  line. A preview holds at most 250 characters: ripgrep's JSON gives a long line whole (see Task 3), so the parser cuts it
  around the match, with "…" at each cut end. The columns stay the whole line's.
  ➕ A line that isn't valid UTF-8 is read as one character a byte, those outside ASCII as U+FFFD, not as UTF-8 with
  replacement: the editor opens such a file in a legacy encoding, and only so are the columns its own.
  ➕ A `\r` alone ends a line in the editor and not in ripgrep: the parser counts those on the lines with a match. A match
  that spans lines is on its first line, each line break counting for one character. ripgrep writes an empty match at the
  end of a file with no line break there as a match without submatches, and it's kept.
- [x] Record real outputs with the pinned `rg` into the samples: plain text, several matches on one
  line, emoji before a match, CRLF files, a UTF-16 file, a file name that isn't valid UTF-8 (Linux
  only; write the sample by hand on Windows), a line longer than the preview limit. ➕ Also UTF-8 and UTF-16 with a byte
  order mark, Windows-1251, `\r` line endings, matches that span lines and empty ones; the file name's sample was
  recorded on Linux. A second test runs each search again with the pinned `rg`, so a newer ripgrep is checked too.
- [x] tests: every sample gives the expected matches, columns and previews; an unknown message type is
  ignored; a malformed line is logged and skipped, not fatal
- [x] validation commands pass

### Task 3: Run ripgrep, stream, cancel and stop at the limit

#### Files
- Create: `src/Stilion.Engine/Search/RipgrepSearcher.cs`, `RipgrepArguments.cs`
- Create: `tests/Stilion.Engine.Tests/Search/RipgrepSearcherTests.cs`, `RipgrepArgumentsTests.cs`
- ➕ Create: `src/Stilion.Engine/Search/SearchBatcher.cs` (when a batch goes), `SearchIncludes.cs` (the include
  patterns), `SearchException.cs`, and the tests of the first two
- ➕ Modify: `RipgrepJsonParser.cs` (tells of the summary, takes the `./` off the paths), `EditorConfigGlob.cs` (can
  ignore letter case)

#### Steps
- [x] `RipgrepArguments`: builds the argument list from a query and the excludes: `--json`,
  `--fixed-strings` unless it's a regular expression, `--case-sensitive` or `--ignore-case`,
  `--word-regexp`, `--hidden`, `--glob` for each include and `--glob !` for each exclude and `.git`,
  then `--` and the query, so a query starting with `-` isn't taken for an option. Arguments go through
  `ProcessStartInfo.ArgumentList`, never a joined string.
  ➕ Not `--max-columns` nor `--max-columns-preview`: with `--json`, ripgrep 16.0.0 ignores both and writes the whole line,
  so the parser cuts the preview (Task 2).
  ➕ `--crlf`: without it, `$` finds nothing at the end of a CRLF line, and `.*` takes the `\r` in. `--no-config`, or the
  user's own ripgrep settings would change the search. A folder to search, `.` (the results' paths then start with
  `./`, or `.\` on Windows): with none, `rg` may read its standard input instead, and wait for it without end.
  ➕ Includes don't go through `--glob`: in ripgrep 16.0.0 it overrides `.gitignore`, so `*.log` would find the ignored
  logs. They go through `--type-add` and `--type`, which only narrow what the ignore rules leave. A type sees a file's
  name alone, so `SearchIncludes` checks the paths of a pattern with a folder in it (`src/**/*.cs`) itself, with
  `EditorConfigGlob`. `src/` is every file in `src`; an include that starts with `!` is an exclude, as in ripgrep.
  ➕ Letter case in file names is ignored on Windows, as the explorer does with the same exclude settings: `--iglob`
  instead of `--glob`.
  ➕ After the review: `--max-filesize`, as large as a file the editor opens, for a search alone. An exclude setting that
  starts with `!` takes back what those before it exclude, as in the explorer: `SearchExcludes` gives ripgrep only the
  patterns after it, and holds the files found to all of them.
- [x] `RipgrepSearcher.SearchAsync(root, query, excludes, cancellationToken)`: an
  `IAsyncEnumerable<SearchBatch>`, a batch every 50 ms or 200 matches, whichever comes first, then
  the summary. Canceling kills the process tree. At 20,000 results it stops reading, kills the
  process and marks the summary as stopped at the limit.
  ➕ The 50 ms count from a batch's first match, and are over even when `rg` finds nothing more. The summary comes in a
  batch of its own, with no files. Leaving the results before their end kills the process too.
  ➕ Since Task 11 measured it, a search's first batch goes as soon as it has a match, with what else was read by then: it's
  what the user waits for. `ListFilesAsync`'s first batch still waits its 50 ms (Task 4): Quick Open shows it, then the
  next ones 100 ms later at the soonest, so a first list of one file would only be in the way.
  ➕ After the review: one line may have millions of matches, as in a minified file, so `RipgrepLineReader` holds no more of
  a message than the 20,000 a search gives.
- [x] ripgrep's errors: exit code 1 is no match, not an error; exit code 2 with a bad regular
  expression gives a `SearchException` carrying ripgrep's message, shortened to its first line; files
  ripgrep couldn't read are logged, not shown.
  ➕ Not its first line, which for a regular expression is only "regex parse error:", but the one line with the reason,
  as "unclosed group". Exit code 2 also comes when ripgrep searched and couldn't read some files, so what tells a refused
  search is that no `summary` message came. A bad include or exclude pattern is refused the same way.
- [x] tests, against a temporary folder of generated files: matches found and batched; case and whole
  word; a regular expression; includes and excludes; `.gitignore` respected (with `git init` or a
  `.ignore` file, which ripgrep reads without git); a query starting with `-`; canceling stops the
  process; the limit with a generated folder of more than 20,000 matches; a bad regular expression
- [x] validation commands pass, on Linux too

### Task 4: Search and list files through the workspace

#### Files
- Modify: `src/Stilion.Engine/Workspaces/IWorkspace.cs`, `LocalWorkspace.cs`, `WorkspaceError.cs`
- Create: `tests/Stilion.Engine.Tests/Workspaces/LocalWorkspaceSearchTests.cs`
- ➕ Create: `src/Stilion.Engine/Search/RipgrepRunner.cs` (starts, reads and stops ripgrep, for a search and for a
  list), `RipgrepPathParser.cs`, and its tests
- ➕ Modify: `RipgrepSearcher.cs`, `RipgrepArguments.cs`, `SearchBatcher.cs`, `SearchException.cs`;
  `src/Stilion/Ui/MainWindow.cs` (`Ripgrep`, and the log), `FailureMessages.cs`, the catalogs

#### Steps
- [x] `IWorkspace.SearchAsync(SearchQuery, IReadOnlyList<string> excludes, CancellationToken)` returning
  `IAsyncEnumerable<SearchBatch>`, with the summary in the last batch (Phase 5 sends the same over the
  wire).
  ➕ An exclude of the settings that ripgrep can't read, as `a[b`, is left out and logged, as the explorer ignores it:
  ripgrep names the first one it refuses, and is started again without it. One the user typed in the query is still a
  `SearchException`.
- [x] `IWorkspace.ListFilesAsync(IReadOnlyList<string> excludes, CancellationToken)`: the project's
  files, as `rg --files` lists them with the same `.gitignore`, hidden-file and exclude rules, in
  batches, paths relative to the root.
  ➕ With `--null`, since a name may have a line break in it on Linux. A batch has up to 1,000 paths. `rg --files` ends
  with code 2 both when it refuses its arguments and when it couldn't read a folder; its messages tell which.
- [x] `LocalWorkspace` implements both with `RipgrepSearcher` and `RipgrepLocator`; a missing `rg`
  gives `WorkspaceException` with a new `WorkspaceError.ToolMissing` and the message from the
  Decisions.
  ➕ The Decisions' sentence is `FailureMessages.RipgrepMissing`, translated; the exception's own message, for the log,
  says where ripgrep was looked for. A folder that isn't there is `NotFound`, one the user may not read
  `AccessDenied`, and a ripgrep that didn't start or broke off `Other`: a `SearchException` now only says that ripgrep
  refused the query.
- [x] tests: search and list in a temporary folder; excludes apply to both; a missing `rg`
  (`STILION_RG` pointing nowhere and an empty `PATH` for the test) gives `ToolMissing`
- [x] validation commands pass

### ➕ Task 5: Download ripgrep on request, and ship it in the installer

The bottom pane this task used to add came with Phase 2.

#### Files
- Create: `src/Stilion/Tools/ToolManifest.cs` (and its records, one per file), `ToolDownloader.cs`,
  `ToolsJsonContext.cs`
- Modify: `src/Stilion/Stilion.csproj` (`tools.json` embedded), `src/Stilion/Utils/AppFolders.cs` (the
  `tools` folder), `installer/stilion.iss`, `installer/Build-Installer.ps1`, `installer/Test-Installer.ps1`
- Create: `tests/Stilion.Tests/Tools/ToolDownloaderTests.cs`
- ➕ Create: `src/Stilion/Ui/RipgrepController.cs` (the notification, the download and how it ended, one for every window),
  `src/Stilion/Tools/ToolDownloadException.cs`, `ToolDownloadError.cs`; `tests/Stilion.Tests/Ui/RipgrepControllerTests.cs`,
  `tests/Stilion.Tests/Tools/ServedTool.cs`
- ➕ Modify: `MainWindow.cs`, `SharedServices.cs`, `Program.cs`, `FailureMessages.cs`, `Smoke.cs`, the catalogs and
  glossaries, `THIRD-PARTY-NOTICES.md`, `docs/architecture/`

#### Steps
- [x] `ToolDownloader`: downloads a tool's archive for this platform from the embedded manifest to a
  temporary file, checks its SHA-256 (a mismatch deletes it and says so), extracts it (zip, or tar.gz
  through `System.Formats.Tar`, both AOT-safe) into `%LOCALAPPDATA%\Oire\Stilion\tools\<tool>\<version>\`
  through a temporary folder and a rename, so a half-written tool is never found, and removes the
  tool's older versions there. It reports progress, can be canceled, and logs what it did.
  ➕ Phase 2's `UpdateDownloader` already downloads a file of a known size, over HTTPS alone, with progress, a limit on
  the server's silence and nothing said of the user: use it, and put each archive's size in the manifest.
  ➕ The one folder an archive holds everything in is left out. Two copies of Stilion may download at once: each has a
  temporary folder of its own, and one that finds the whole tool there already leaves it alone. An older version with a
  file open stays; one that runs is moved into the temporary folder, which a download at least a day later deletes.
- [x] ➕ `MainWindow.Ripgrep`, which every folder's workspace gets, knows no downloaded copy yet: give it a
  `RipgrepLocator` with `tools\ripgrep\<version>` in the local folder, the version being the embedded manifest's. The
  locator looks again at each search, so a copy downloaded meanwhile is found.
- [x] The missing-ripgrep notification's Download Ripgrep action runs it, with the progress on the status
  bar; when it's done, "Ripgrep is ready. Search again." is announced and the notification goes; a
  failure replaces the notification with one saying what went wrong in a sentence, with Try Again.
  ➕ `RipgrepController.TellMissing(window)` posts it, for the search pane (Task 6) and Quick Open (Task 9). While it's
  listed, it isn't posted again, but the sentence is said, and during the download how far that is: a second search never
  ends in silence. `NoteFound()`, after a search that worked, takes a notification that is no longer so away.
  ➕ Escape in the window that shows the download stops it, as it does Check for Updates; the notification then stays.
- [x] The installer ships `rg.exe` beside `stilion.exe`: `Build-Installer.ps1` runs `Get-Ripgrep.ps1`
  and takes `rg.exe` from `artifacts/tools/ripgrep/win-x64/`; `Test-Installer.ps1` checks it's
  installed and that the installed app finds it. The uninstaller's
  question about the settings, answered Yes, removes the downloaded tools with the rest of
  `%LOCALAPPDATA%\Oire\Stilion`, as it is now.
  ➕ The file goes into `[Files]` in `stilion.iss`, the list of installed files in `Test-Installer.ps1`, and
  `installer/README.md`; `THIRD-PARTY-NOTICES.md` credits ripgrep, the Rust libraries in it and PCRE2.
  ➕ `--smoke` reads the embedded manifest, and when there is an `rg.exe` beside `stilion.exe`, checks that it's the one
  found and searches with it: that is how `Test-Installer.ps1` checks the installed app.
- [x] tests: a download from a local test server (➕ the tests' `UpdateServer`, on the loopback address) checked and
  extracted into a temporary tools folder; a checksum mismatch leaves nothing behind; canceling leaves
  nothing behind; older versions removed; the notification's action and its announcement; the locator
  finds the downloaded copy
- [x] validation commands pass, including `./installer/Build-Installer.ps1 -AllowDirty` (➕
  `./installer/Test-Installer.ps1` waits for Task 13)

### Task 6: Build the search pane

#### Files
- Create: `src/Stilion/Ui/Panes/SearchPane.cs`, `src/Stilion/Ui/Panes/SearchResultNode.cs`,
  `src/Stilion/Search/SearchController.cs`
- Modify: `src/Stilion/Ui/MainWindow.cs`, `CommandCatalog.cs`
- Create: `tests/Stilion.Tests/Ui/Panes/SearchPaneTests.cs`, `tests/Stilion.Tests/Search/SearchControllerTests.cs`
- ➕ Create: `src/Stilion/Search/SearchPatterns.cs` (the patterns typed), `src/Stilion/Services/Session/SearchState.cs`;
  `tests/Stilion.Tests/Accessibility/SearchResultsSilenceTests.cs`, `UiaTreeEventRecorder.cs`,
  `tests/Stilion.Tests/Search/SearchPatternsTests.cs`, `SearchedWorkspace.cs`, `SearchRun.cs`, `SearchWindow.cs`
- ➕ Modify: `PaneNavigator.cs`, `FindReplaceController.cs`, `FailureMessages.cs`, `SessionService.cs`, `WindowState.cs`,
  `Utils/Translation.cs` (`_pn`), the catalogs and glossaries, `docs/architecture/`

#### Steps
- [x] `SearchPane`, a page of the bottom pane: labeled fields created in reading order, each label
  immediately before its control: "Search for" (text), Match case, Whole word, Regular expression
  (check boxes with mnemonics), "Files to include" and "Files to exclude" (comma-separated globs), a
  Search button, and the results `TreeCtrl` labeled "Results" (`AccessibleName` too). Enter in any
  field searches.
  ➕ The commas between braces belong to a pattern (`*.{cs,ts}`). In a local folder on Windows, `\` in a pattern becomes
  `/`: in a glob it only escapes the next character, so `src\*.cs` would find nothing.
  ➕ The labels end with a colon, as every field's. The strings Find has too are marked again in the context "search page",
  since the page's letters share Alt with the menu bar.
- [x] Ctrl+Shift+F shows the bottom pane on the search page and focuses "Search for", filled with the
  selection when it's on one line, all of it selected. The fields' values are kept in the session.
  ➕ It's View, Search. From the page itself the field keeps its text: once Task 7 selects matches in the editor, going back
  to change the query would replace it with the last match.
  ➕ Escape in a field goes back to the editor, and Edit's commands work on the field with the focus: wxWidgets gives the
  window Ctrl+Z when the field has nothing to undo, and always Ctrl+Y, which would change the editor's text unseen.
- [x] `SearchController` runs the search through the window's workspace on a background task and posts
  each batch to the GUI thread. A new search cancels the running one. The tree fills as batches come:
  files as roots ("Program.cs, src\App, 3 results"), matches as children ("Line 12: the line's text", ➕ until 2027-01-01, Task 14,
  the preview trimmed of its leading whitespace), file roots collapsed. Filling the tree never moves
  the focus or the tree's selection (insert with `AppendItem`, never select, `Freeze` and `Thaw` per
  batch).
  ➕ (Until Task 14) Files stay in the order ripgrep found them, which is the results' order. The next batch is asked for only once one is
  shown, so the window takes keys in between. The count of the file the user is on waits until they leave it, since a
  screen reader reads its new name. As a new search clears the tree, the selection goes first: wxWidgets would select the
  neighbors of the deleted item, and give the tree the focus. More than 500 files go in parts.
  ➕ Hiding the panel, opening another folder and closing the window stop the search too; the pane then says "The search
  was stopped." when it's shown again.
- [x] When the search ends, announce once: "N results in M files.", "No results.", or "Stopped at
  20,000 results in M files."; a bad regular expression announces ripgrep's message and shows it beside
  the field (➕ after a sentence of Stilion's own in the interface language, since ripgrep writes in
  English); a missing `rg` says the Decisions' message (➕ the notification from Task 5:
  `RipgrepController.TellMissing`, on `WorkspaceError.ToolMissing`, and `NoteFound` once a search worked). While it runs,
  a line in the pane says "Searching..." (shown, not announced).
  ➕ ripgrep's message may be about a file pattern too ("error parsing glob '...': ..."), so Stilion's own sentence can't
  blame the regular expression whenever a search fails.
  ➕ "N results in M files" is two strings, each with its own plurals: "{0} files", in a context of its own, goes in as a
  placeholder, so each catalog gives it the case it needs there.
- [x] tests: the fields' MSAA names and roles in order; batches fill the tree without the selection or
  the focus moving (the focus in "Search for" stays there); a second search cancels the first; each
  end announcement through `CapturingAnnouncer`; the session keeps the fields
- [x] validation commands pass

### Task 7: Open search results

#### Files
- Modify: `src/Stilion/Ui/Panes/SearchPane.cs`, `src/Stilion/Search/SearchController.cs`,
  `CommandCatalog.cs`, `src/Stilion/Ui/Commands/CommandMenu.cs`, `src/Stilion/Ui/MainWindow.cs` (Go to Line's menu)
- Modify: `tests/Stilion.Tests/Ui/Panes/SearchPaneTests.cs`
- ➕ Create: `tests/Stilion.Tests/Search/SearchResultOpeningTests.cs`
- ➕ Modify: `src/Stilion/Documents/DocumentService.cs` (a file the user no longer waits for doesn't open),
  `Ui/Panes/SearchResultNode.cs`, the catalogs and glossaries, `docs/architecture/notifications.md`, `README.md` (the
  menus); `SearchResultsSilenceTests.cs`, `UiaTreeEventRecorder.cs`

#### Steps
- [x] Enter on a match opens its file (or switches to its tab) and selects the match, the line scrolled
  into view, the focus in the editor; Enter on a file root expands or collapses it. A double click does
  the same, for mouse users.
- [x] ➕ Add the Go menu (`CommandMenu.Go`, after View) and move Go to Line (Ctrl+G) onto it from
  the Edit menu, as the Decisions say. The search page leaves it a letter in every language: G in English, G or Z in
  German, T or I in French (Atteindre), Х, Е or Д in Russian (Переход), Х or Й in Ukrainian (Перехід, Перейти), מ or ב in
  Hebrew (מעבר). In French the notifications' buttons have T, I and R, so one of them moves (➕ Clear All, "T&out effacer").
- [x] Go, Next Search Result (F4) and Previous Search Result (Shift+F4), from anywhere in the window:
  open the next or previous match in results order, wrapping with "Wrapped to the first result.", and
  select it in the tree without taking the focus there. With no results, "No search results."
  ➕ Backwards it's "Wrapped to the last result." An item the user selected in the tree since the last match opened is where
  it starts: a match opens itself, and from a file it's its first match, or, backwards, the one before.
  ➕ Windows' tree tells screen readers that the item it selects has the focus, wherever the focus is. So the match is only
  highlighted in the tree, silently, and selected as the tree takes the focus.
  ➕ In the editor that has the focus already, only the selection changes, so the match's line is announced as Find Next
  announces it, by the same code, the wrap message before it in one announcement. Nothing is when the focus moves or the tab
  changes: the screen reader reads the editor by itself.
  ➕ A match whose file is still being read doesn't open once the user went on to another match, file, line, search or tab.
- [x] ➕ Edit, Copy (Ctrl+C) in the tree copies the selected result, the user's decision (2026-12-24): a match's whole
  line, or a file's full path, and says "Copied line 12." or "Copied the path of a.cs." Cut and Paste do nothing there. A line
  the tree cuts, or can't show right, is read again from the file as it's copied, and one that changed since says so.
- [x] Columns and lengths are UTF-16, as the editor's are; the line goes through `LineMap`, so word wrap
  doesn't matter. A match whose file is open with unsaved changes opens at the same line and column,
  clamped to the line's length, and the pane's note from the Decisions shows.
  ➕ "Unsaved changes may have moved results." It's said after the number of results when it's so as the
  search ends; it shows and goes silently later.
  ➕ ripgrep can't tell the editor's place in two rare kinds of file: one that mixes a `\r` alone with other line endings
  (each on an earlier line may make a match's line number too low by one), and one in an East Asian legacy encoding
  (columns). So both the line and the column are clamped in every file, not only one with unsaved changes.
- [x] tests: Enter opens and selects (selection start and length in the editor); F4 and Shift+F4 walk the
  results and wrap; a match with emoji before it selects the right characters; with word wrap on, the
  right line
- [x] validation commands pass

### Task 8: Build the filter-and-list dialog and fuzzy matching

#### Files
- Create: `src/Stilion.Engine/Text/FuzzyMatcher.cs`, `FuzzyMatch.cs`
- Create: `src/Stilion/Ui/Dialogs/FilterListDialog.cs`, `src/Stilion/Ui/Dialogs/FilterListItem.cs`
- Modify: `src/Stilion/Ui/Dialogs/LanguageDialog.cs` (built on the new dialog)
- Create: `tests/Stilion.Engine.Tests/Text/FuzzyMatcherTests.cs`, `tests/Stilion.Tests/Ui/Dialogs/FilterListDialogTests.cs`
- ➕ Create: `src/Stilion.Engine/Text/FuzzyScorer.cs`, `src/Stilion/Ui/Dialogs/FilterListLabels.cs`,
  `tests/Stilion.Tests/Accessibility/FilterListSilenceTests.cs`
- ➕ Modify: `src/Stilion/Utils/Constants/EditStyle.cs`, `scripts/Test-App.ps1`, `docs/architecture/testing.md`, the
  catalogs and glossaries; `WindowCatalog.cs`, `TextDirectionTests.cs`, `RightToLeftNamesTests.cs`

#### Steps
- [x] `FuzzyMatcher.Match(pattern, candidate)`: the pattern's characters in order, case-insensitive,
  scoring consecutive characters, word and path-segment starts, camel-case humps, and matches in the
  file name over matches in the folders; returns the score and the matched ranges, or none. Fast
  enough to rank 50,000 paths in under 50 ms (a test with a generous bound, as CI is slower).
  ➕ Without the ranges, `Match` and `FuzzyMatch.cs`, after the review: nothing shows them, since Windows' list box can't
  highlight letters. `FuzzyScorer` gives the score alone.
  ➕ `FuzzyMatcher.Rank` ranks many: 5 to 23 ms for 50,000 paths in a Release build, once warm. Spaces typed are left out,
  and `/` and `\` are the same.
- [x] `FilterListDialog`: the behavior in the Decisions; items with a primary text, a secondary text
  (a path, a shortcut) and a tag; the list shows both texts, so the screen reader reads both; the
  filter re-ranks as the user types, keeping the first item selected; after typing settles for 300 ms
  it announces the count once ("12 matches."), low priority, never per keystroke. Sized with
  `FromDip`, centered on its parent.
  ➕ The list has the first 1,000 matches, and the number said is of all of them. More than 2,000 items are filtered away
  from the GUI thread, and Enter and Down have the filter as it is then applied first.
  ➕ Items that come later (`SetItems`) are silent. While the user is in the list, only rows after its last one are added;
  other changes wait until they are back in the filter box, and an item they went to stays selected.
  ➕ Backspace in the list goes back to the box too. An emoji typed there doesn't get into the box, only the focus does:
  WxKit gives half of it.
  ➕ Windows' list box, like its tree, tells screen readers that the row it selects has the focus, wherever the focus is,
  unless it's hidden, so its style says it is while the first item is selected.
- [x] `LanguageDialog` becomes a `FilterListDialog`. ➕ It keeps its list reading left to right in Hebrew ("C#").
  ➕ Its keys are those of every filter-and-list dialog, in place of Phase 1's (Up and Down in the box moved the selection,
  and a letter typed in the list went to a language that starts with it). It keeps the rest: names and ids that hold the
  filter are listed in their own order; the selected language stays selected while it's listed; the pause is 400 ms, and
  what's said names the selected language.
- [x] tests: fuzzy ranking cases (file name beats folder, word starts beat the middle, exact beats
  fuzzy, no match); the dialog's MSAA names; Down moves into the list; typing in the list returns to
  the box with the character; Enter and Escape; the count announced once after a burst of typing
- [x] validation commands pass

### Task 9: Quick Open

#### Files
- Create: `src/Stilion/Ui/Dialogs/QuickOpenDialog.cs`, `src/Stilion/Search/ProjectFileList.cs`
- Modify: `CommandCatalog.cs`, `src/Stilion/Ui/MainWindow.cs`
- Create: `tests/Stilion.Tests/Search/ProjectFileListTests.cs`, `tests/Stilion.Tests/Ui/Dialogs/QuickOpenDialogTests.cs`
- ➕ Create: `src/Stilion/Search/QuickOpenController.cs` (what is listed, and what opens), `QuickOpenQuery.cs` (the name and
  the line typed), `QuickOpenFile.cs`, `QuickOpenChoice.cs`; `tests/Stilion.Tests/Search/QuickOpenControllerTests.cs`,
  `QuickOpenQueryTests.cs`, `FileListRun.cs`
- ➕ Modify: `FilterListDialog.cs` (`ItemChosen`, and saying the number once more), the catalogs and glossaries,
  `docs/architecture/files-and-session.md`; `SearchedWorkspace.cs`, `WindowCatalog.cs`, `MnemonicTests.cs`

#### Steps
- [x] `ProjectFileList`: the window's files from `IWorkspace.ListFilesAsync`, loaded on the first Quick
  Open and kept up to date from the workspace watch (Phase 1's), reloaded when the excludes change.
  While it's loading, the dialog shows what it has and fills in.
  ➕ The watch doesn't know what ripgrep ignores, so ripgrep lists the files again, in the background: each time Quick Open
  opens, and half a second after a batch of changes while it's open. The list from before shows until then.
  ➕ A number of matches said before the files are all there is said once more at the end, if it has changed; "No matches
  so far. Stilion is still listing the files." when there's none yet.
- [x] Go, Go to File (Ctrl+P): a `FilterListDialog` labeled "File name" and "Files"; with an empty
  filter, recently opened files first, then the rest; each item is the file name with its folder as
  the secondary text. Enter opens the file. `name:line` and `name:line:column` open at that line, as
  the command line does; `:line` alone goes to a line in the current file. ➕ Lines and columns are
  the text's, through `LineMap`, as Go to Line's are.
  ➕ Only numbers at the end are a place, and a colon with nothing after it yet is left out. For `:line` the list holds one
  item, as "Program.cs:12", so Enter always does what is listed.
  ➕ The recently opened are the open files, the one used last first, then Open Recent's that are still there, and the current
  file after them, so Ctrl+P and Enter go back to the file before. With a folder open, Open Recent's files of other folders
  aren't listed, nor its own that ripgrep ignores; an open file always is.
  ➕ Without ripgrep, the open and recent files are listed, and `RipgrepController.TellMissing` tells the user, once each time
  Quick Open opens.
- [x] With no folder open, it lists the open and recent files only.
- [x] tests: the list loads and follows a file created on disk; excludes apply; recent files first;
  `name:12` opens at line 12; `:5` moves in the current file
- [x] validation commands pass

### Task 10: The command palette

#### Files
- Create: `src/Stilion/Ui/Dialogs/CommandPaletteDialog.cs`
- Modify: `src/Stilion/Ui/Commands/CommandCatalog.cs` (recently used commands)
- Create: `tests/Stilion.Tests/Ui/Dialogs/CommandPaletteDialogTests.cs`
- ➕ Modify: `MainWindow.cs` (what is listed, and running the one chosen), `CommandId.cs`, `MenuText.cs` (`NameOf`), the
  catalogs and glossaries; `WindowCatalog.cs`, `TextDirectionTests.cs`, `MainWindowTests.cs`, `CommandCatalogTests.cs`
- ➕ Create: `tests/Stilion.Tests/Ui/Commands/MenuTextTests.cs`

#### Steps
- [x] View, Command Palette (Ctrl+Shift+P only; F1 stays free for Help, User Manual, in Phase 7): a
  `FilterListDialog` labeled "Command" and "Commands", listing every command enabled right now as "Menu: Label" ("File: Save
  As") with its shortcut as the secondary text; recently used first with an empty filter.
  ➕ Without the three dots of "Save As...", and with the keys' names in the interface language. After the recently used,
  the order of the menus.
  ➕ A command in a submenu has the submenu's name too, "File: Line Endings: LF (Linux and macOS)", so typing "line
  endings" finds it (the user's decision, 2026-12-24).
  ➕ What is enabled is asked where the focus was, before the palette takes it: Edit's commands work on the field with the
  focus. The explorer's commands ("Explorer: Rename") are listed only when it was in the explorer: from the editor, they
  would act on a file the user isn't on.
  ➕ Recently used counts what was chosen in the palette, not in a menu or by a shortcut, and is kept as long as the window
  is open.
- [x] Choosing a command closes the dialog, returns the focus to where it was, then runs the command,
  so a command that opens a dialog or moves the focus starts from the right place.
  ➕ It is asked again there whether it can be done, and says why when it no longer can.
- [x] The palette doesn't list itself.
- [x] tests: every enabled catalog command is listed with its shortcut; disabled ones aren't; running
  one from the palette has the same effect as its menu item; recently used order
- [x] validation commands pass

### Task 11: Measure search against its budget

#### Files
- Create: `src/Stilion/Measuring/SearchMeasurer.cs`, `SearchMeasurements.cs`, `src/Stilion/Measuring/SampleProject.cs`
- Modify: `src/Stilion/StartupOptions.cs`, `src/Stilion/Program.cs`, `MeasurementsJsonContext.cs`,
  `scripts/Measure-Performance.ps1`, `src/Stilion/Utils/Constants/CommandLine.cs`
- Create: `tests/Stilion.Tests/Measuring/SearchMeasurerTests.cs`
- ➕ Create: `src/Stilion/Measuring/SearchKind.cs`, `SearchTimings.cs`, `RunEnvironment.cs` (the machine and the build,
  shared with `ColoringMeasurer`), `tests/Stilion.Tests/Measuring/SampleProjectTests.cs`, `MeasurementsJson.cs`
- ➕ Modify: `README.md`, `CLAUDE.md` and `docs/architecture/files-and-session.md`, where they name the measurements

#### Steps
- [x] `SampleProject.Create(folder, fileCount)`: a deterministic project of `fileCount` source files in
  nested folders, built from `SampleSources`' four languages, with a `.gitignore` hiding one folder.
  ➕ `fileCount` is what a search looks into; the hidden folder's files come on top. An empty `.git` folder makes ripgrep
  follow the `.gitignore` (until Task 14, which needs none), and the measurer fails when the hidden folder is searched all
  the same.
- [x] `SearchMeasurer`, reached with `--measure-search --out <file>`: in a 10,000-file sample project,
  times from `SearchAsync`'s start to the first batch, and to the end, for a common word, a rare word,
  a regular expression and a case-sensitive whole word, 10 times each, the first cold; and the time to
  list the files for Quick Open.
  ➕ It runs before the event loop, with no window. "Cold" is only the first run since the project was made: Windows
  has just written the files, so they're still in memory. The rare word is in one file alone, the hardest case: its first
  result may come only once most of the files were read.
- [x] `Measure-Performance.ps1` runs it after the coloring measurements, with the downloaded `rg`
  (`STILION_RG`), and prints the first result against the 200 ms budget.
- [x] tests: a short run on a small sample project writes every field
- [x] validation commands pass (➕ `./scripts/Measure-Performance.ps1` itself waits for Task 13)

### Task 12: Update documentation

#### Files
- ➕ Create: `docs/architecture/search.md`
- ➕ Modify: `README.md`, `CHANGELOG.md`, `CLAUDE.md`, `docs/architecture/files-and-session.md` and `notifications.md` (what was
  about search there moved), `docs/plans/000-master-plan.md`, `005-language-servers.md` and `006-agent-and-wsl.md`;
  comments in `SearchPane.cs` and `FilterListDialog.cs`
- ➕ Modify, for faster tests: `scripts/Test-App.ps1`, `docs/architecture/testing.md`; `TestFolders.cs`,
  `SearchResultsSilenceTests.cs`, `QuickOpenControllerTests.cs`, `ExplorerPaneTests.cs`

#### Steps
- [x] README: the search pane, Quick Open and the command palette with their shortcuts;
  `./scripts/Get-Ripgrep.ps1` under building and testing; ➕ the "Regular expressions" section's
  note on Find in files ("which comes later") now in the present, linking ripgrep's syntax; ➕ "What is still to
  come", and the panel's section, which says it has one page; the Go menu is there since Task 7. `CHANGELOG.md`, `[Unreleased]`.
- [x] `docs/architecture/search.md`, new and listed in CLAUDE.md's "Where the details are": ripgrep
  (where it's found, `Get-Ripgrep.ps1` for tests, tests never skip without it); ➕ `tools.json`,
  `Update-Tools.ps1` and the weekly pull requests; `ToolDownloader` (downloads only on the user's
  action, checked, never beside `stilion.exe`); `FilterListDialog` for every filter-and-list dialog;
  the bottom pane's pages; search results never move the focus.
  ➕ `docs/architecture/files-and-session.md` has the `tools` folder and the download since Task 5: what is about
  search there moves to the new file. ➕ So does the search page, from `notifications.md`.
- [x] ➕ This plan's "Waiting upstream" section.
- [x] ➕ `scripts/Test-App.ps1` runs nine parts, four at once (`-AtOnce`), in about 75 seconds instead of 275, and keeps each
  test's time; `testing.md` says how to keep the parts even. Two tests that failed under load are fixed.
- [x] Tick Phase 3 in `docs/plans/000-master-plan.md`, and change later phases if this one changed
  them. ➕ Its numbers and the installer's test were Task 13's, done on 2026-12-31.
- [x] validation commands pass

### ➕ Task 12a: Open files over 100 MB after a warning, and show progress when opening is slow

The user's decision of 2026-12-24: refusing files over 100 MB isn't acceptable, since SQL dumps of 500 MB are ordinary.
Phase 3a (`009-large-files.md`) opens them in parts; until then, this is a stopgap for them. The progress dialog stays
after it, for every slow file.

#### Files
- Modify: `src/Stilion/Documents/DocumentService.cs`, `src/Stilion.Engine/Utils/Constants/FileLimit.cs`,
  `src/Stilion.Engine/Workspaces/IWorkspace.cs` and `LocalWorkspace.cs` (progress while reading), `src/Stilion/Ui/EditorPage.cs`
- ➕ Modify: `src/Stilion/Ui/EditorTabs.cs`, `MainWindow.cs`, `src/Stilion/WindowStarter.cs` and
  `Services/Session/RestoreProgress.cs` (the session), `src/Stilion/Coloring/TextColorizer.cs`, `Coloring/Tom/`,
  `Documents/DiskChangeWatcher.cs`, `Ui/Dialogs/QuestionButtons.cs`; the catalogs, the glossaries ("memory"), the README, the
  changelog, `docs/architecture/` and `009-large-files.md`
- Create: ➕ `src/Stilion/Ui/Dialogs/OpeningDialog.cs` (WxKit has a `ProgressDialog`), `src/Stilion/Documents/FileOpenings.cs`,
  `FileOpening.cs`, `OpeningCost.cs` and `LoadedFile.cs`, `src/Stilion/Editing/TextFiller.cs`,
  `src/Stilion/Interop/MemoryStatus.cs`, `src/Stilion/Utils/BackgroundWork.cs`, and tests

#### Steps
- [x] ➕ measure where the time of an opening goes, first. 100 MB of ASCII, in a Release build with JAWS running: reading 0.04
  seconds, decoding 0.08, the fingerprint 0.06, **putting the text into RichEdit 6.6**, reading it back 0.54, the change
  tracker 0.16, the font 0.38, comparing 0.08, and 1.9 GB of memory at the most, a gigabyte of it for the font alone. A
  legacy encoding takes 5.6 seconds to guess and decode.
- [x] ➕ put the text in in pieces (`TextFiller`): in the same time as whole, with the GUI thread free in between, so there are
  true percentages and Cancel works; 0.7 GB at the most for 100 MB. Silent on MSAA, tested. Found on the way and fixed: with
  text of another script, setting the font afterwards took a time that grows with the square of the text, over a minute
  for a megabyte of Russian; now it goes in with its font, in 0.1 seconds.
- [x] a file over 100 MB asks before it opens: its size, about how long it takes and how much memory it needs, with
  Open and Cancel, Cancel by default and with Escape; it says so when the computer has too little free memory. Above
  the largest size that testing proves safe, it's refused in a sentence, as now
  ➕ The largest size is 120 MB, the largest that was opened, edited and saved (Release build, JAWS running): open in 9.5
  seconds with 0.8 GB at the most, 5 to 10 ms a key, saved in 1.4 seconds with 1.3 GB. 150 MB opened in 12.7 seconds with 1 GB
  and typed as well, but wasn't saved, since less than twice the memory that takes was free; 200 MB and more weren't tried
  for the same reason. To raise it (`FileLimit.MaximumMegabytes`), measure first, with 15 times the file's size in
  memory free.
- [x] opening that takes over a second shows a dialog with a labeled progress bar, percentages where they can be known, else
  an indeterminate bar, and Cancel (Escape too), which stops the opening and leaves no tab. It's said once as it
  opens, then at each quarter (➕ until Task 14); the focus is on Cancel, and goes to the file or back where it was
  ➕ Its title says it as it opens ("Opening dump.sql"), which screen readers read by themselves. There's no percentage
  before the first bytes come and while the file is decoded. Reopen with Encoding has the dialog too.
- [x] what accepts a file's size agrees: saving, reloading, the session, project search
  ➕ Project search looks into files up to the largest size that opens. A file open already that grows past 100 MB is
  loaded again by itself only if the user agreed to more than that; else a notification says so, with Reload, as it does
  when there's too little memory to load a file again. The session's files over 100 MB come back without a
  question, last, after every window's other tabs, and nothing waits for them, nor the command line; with too little
  memory free, one without unsaved changes stays closed, which is said.
- [x] the dialog doesn't trigger auto save on focus change, nor change what F4 and Quick Open say and do
  ➕ 2027-01-01: nor as it closes, when the focus comes back in two steps, nor through the question or the message that may
  follow it. The update's dialog, which comes once a server answers, doesn't either.
- [x] tests: under and over a second, percentages and the indeterminate bar, canceling at each stage, a failure while it
  shows, the warning's words and choices, MSAA names and values, announcements; the size refused
- [x] validation commands pass

### ➕ Task 13: The checks that need the user's agreement

These install on the user's computer or open windows on their desktop, so they run once, together, when the
user says so.

#### Steps
- [x] `./installer/Build-Installer.ps1 -AllowDirty`, then `./installer/Test-Installer.ps1`
  ➕ On 2026-12-31, on 1.0.0.65, unsigned: PathCode, CurrentUser, AllUsers and Settings passed, in 52 seconds. The user's own
  1.0.0.18 was uninstalled before and put back after.
- [x] `./scripts/Measure-Performance.ps1` with JAWS running: record the numbers beside Phase 1's (in
  `docs/spikes/coloring.md`, or in a new `docs/measurements.md` that takes Phase 1's numbers along, if that
  reads better), and say how busy the machine was
  ➕ Search's rare word, in one file of the 10,000, is the case most likely to miss the 200 ms: opening every file, which
  an antivirus program checks, takes most of its time. If it misses, ask the user whether the budget holds for it.
  ➕ In `docs/measurements.md`, with Phase 1's. Startup met its budget at 11% load (236 ms), not at 37% (463 ms); every
  coloring budget is met. The rare word's usual run took 168 ms, its first 227 ms and two others 263 and 276 ms. By the
  user's decision in Phase 1 a budget is about the usual run, so it counts as met.
- [x] the silence tests on the real desktop (`./scripts/Test-App.ps1 -OnDesktop`)
  ➕ With JAWS running. One control failed: with JAWS's hook in the test's process, the UI Automation client there waited for
  itself and heard nothing for 20 seconds. A client in another process heard the item at once, so only the test's recorder
  changed (`UiaTreeEventRecorder`).

### ➕ Task 14: What the JAWS checks asked for

The user's decisions of 2027-01-01, after walking through this phase with JAWS. Where an earlier task says otherwise, this
one counts.

- [x] ➕ 2027-01-01: the results' tree is quick with JAWS running. On the desktop, 20,000 results took 9 seconds to come, 86 ms at
  a time, and the window froze for 4 seconds as they went, since JAWS hears of every item. Now a file's matches get their
  items as the file is opened, work on the tree goes in turns of 15 ms, and an empty tree takes the place of one with many
  results, which goes out of sight. `SearchResultTree` has the tree, out of `SearchPane`. In a test with a listener as slow
  as JAWS, 20,000 results in one file take under 0.1 seconds, and those in 2,000 files under one.
- [x] ➕ 2027-01-01, after the user's check with JAWS: the arrows were slow in a file of 20,000 results, 1.6 seconds a key,
  since JAWS asks about every item beside the one it comes to. A file now shows 1,000 of its results at a time, and after
  them an item that shows 1,000 more and says how many are left. With 1,000, a key takes 0.15 seconds, as with 50. F4 still
  goes through all of them, and one not shown gets its item alone. Files have no such limit: 5,000 cost 0.3 seconds a key.
- [x] ➕ 2027-01-01, the user's decision after trying it with JAWS: a result has its text before its place, "var red = 1;, line 12,
  column 5", since "Line 12: " first slowed them down at every arrow. What F4 and Find Next announce stays "Line 12: ...".
- [x] ➕ 2027-01-01: files are in the order of their paths, as the explorer sorts, each put in its place as it comes, silently;
  F4 follows that order. Not through ripgrep's `--sort`, which searches on one thread.
- [x] ➕ 2027-01-01: a search that takes long shows it, without a dialog: the number of results so far, and from the first second
  on a moving bar, named and out of Tab's order, and Stop in the place of Search, with a line that says so. The number is said
  after three seconds, then at most every ten. Escape in the page still goes back to the editor.
- [x] ➕ 2027-01-01: a search starts as the user types, half a second after the last change, from two characters on, with a
  check box in Settings, Files, that turns it off. Nothing of an older text is said while they type on, and a pattern that
  may be unfinished is only shown until Enter or the button asks. ➕ 2027-01-01, after the review: the same text again
  starts another search after one that was stopped or failed, since the page doesn't have its results.
  ➕ 2027-01-01, after the review: taking the text away stops its search, silently, and a stopped search leaves only the
  files the tree shows, where up to a batch of them still came.
  ➕ 2027-01-01, the user's decision after trying it with JAWS: an empty field clears the search, as if there had been
  none, and "Search cleared." is said once if there was anything to clear. With the setting off, Enter in the empty field does
  it, and says "Type what to search for." A single character left still only stops the search, silently. Hiding the panel, or
  Stop, just after the field was emptied clears it too, and says so in the same announcement.
- [x] ➕ 2027-01-01: search and Quick Open follow `.gitignore` outside a Git repository too, as the explorer does: the files
  of the open folder and of those in it, none above (`--no-require-git`, `--no-ignore-parent`, `--no-ignore-global`). In a
  repository ripgrep's own rules stay, which end at its top.
- [x] ➕ 2027-01-01: Stilion no longer says the progress that a bar in the focused window shows: neither the quarters of a
  file being opened (Task 12a) nor those of an update being downloaded. JAWS reads such a bar by itself, and as the
  user heard, Stilion's words got in its way. The text of a large file now goes in in turns of 100 ms rather than 200, in the same
  time, so the bar answers a screen reader sooner; and the bar keeps its percentage while the file is decoded, where it told
  of 0%.

## Technical details

### ripgrep JSON, abridged

```json
{"type":"begin","data":{"path":{"text":"src/a.cs"}}}
{"type":"match","data":{"path":{"text":"src/a.cs"},"lines":{"text":"var x = \"red\";\n"},
  "line_number":12,"absolute_offset":340,
  "submatches":[{"match":{"text":"red"},"start":9,"end":12}]}}
{"type":"end","data":{"path":{"text":"src/a.cs"},"stats":{"matches":1}}}
{"type":"summary","data":{"elapsed_total":{"secs":0,"nanos":2000000},"stats":{"matched_lines":1}}}
```

`start` and `end` are byte offsets into `lines` as UTF-8. A path or line that isn't valid UTF-8 comes
as `{"bytes":"<base64>"}` instead of `{"text":...}`. Check the field names against the pinned
version's output, which the samples in Task 2 record.

### Flow of one search

1. Enter in the search pane: `SearchController` cancels any running search, clears the tree, and
   starts `IWorkspace.SearchAsync` on a background task.
2. `RipgrepSearcher` starts `rg`, parses its output, and yields a batch every 50 ms or 200 matches,
   ➕ but the first one as soon as it has a match.
3. Each batch is posted to the GUI thread and appended to the tree inside one `Freeze` and `Thaw`. ➕ 2027-01-01: in turns, a
   `Freeze` and `Thaw` each.
4. The summary ends it: one announcement, the "Searching..." line replaced by the result.

### The pane's layout

The fields sit in one row when the pane is wide enough and wrap otherwise (a `WrapSizer`), the results
tree under them taking the rest. Labels come before their fields in reading and tab order, so JAWS
and NVDA read "Search for, edit", "Match case, check box, not checked", and so on.

## Post-completion

- **Manual check with JAWS and NVDA, by the user**: search a real project, move through the results
  tree while results still arrive (the selection doesn't jump), F4 and Shift+F4, Quick Open and the
  command palette (Down into the list, typing back into the box, the count announced once); ➕ with
  `rg.exe` renamed away, the notification and its download.
- ➕ **After the merge**: in the repository's settings, Actions, General, turn on "Allow GitHub Actions to create and approve
  pull requests" (the organization may have to allow it first); a run that finds nothing to move doesn't show that it's
  off. Then run `tool-updates.yml` with `workflow_dispatch`, which GitHub allows only once the
  workflow is on `master`; it opens no pull request when nothing moved. On the first pull request it opens, check that
  "Approve workflows to run" starts CI.
- Phase 4's plan (`005-language-servers.md`) was written before this phase landed: check its names
  against what this phase built, and update it before it starts.
