# Phase 2: navigation and search

## Overview

Phase 1 made Punctum a local editor. This phase lets the user find things in a project without
leaving the keyboard: the search pane (Ctrl+Shift+F) searches every file with ripgrep and streams its
results into a tree; Quick Open (Ctrl+P) finds a file by typing part of its name; the command palette
(Ctrl+Shift+P) runs any command by name. Go to Symbol needs a language server and comes in Phase 3,
on the filter-and-list dialog this phase builds.

Search goes through `IWorkspace`, so Phase 4's remote workspaces search on the remote machine with
the same ripgrep JSON, and the app's side doesn't change.

See `docs/plans/000-master-plan.md` for the whole design; its "Decisions already made" are binding.

**Written before Phase 1 landed.** This plan names types Phase 1's plan
(`002-local-editor-core.md`, or `completed/002-local-editor-core.md` once it has landed) creates:
`IWorkspace`, `LocalWorkspace`, `CommandCatalog`, `MainWindow`, `EditorTabs`, `PaneNavigator`,
`DocumentService`, `IAnnouncer`, `CapturingAnnouncer`, `SettingsService`, `IgnoreRules`, `LineMap`,
`LanguageDialog`. Before Task 1, check each against the code, and update this plan where Phase 1
named or built something differently (mark the changes with "➕").

## Done when

- [ ] Ctrl+Shift+F shows the search pane with the query, Match case, Whole word, Regular expression,
  and include and exclude patterns, each labeled; the pane is hidden until then
- [ ] results stream into a tree, files as roots with their counts and matches one level down, without
  moving the focus or the tree's selection; a new search cancels the running one; results stop at
  20,000; the end is announced once as "N results in M files"
- [ ] Enter on a match, or F4 and Shift+F4 from anywhere, open the match with it selected
- [ ] Ctrl+P opens Quick Open, which finds files by fuzzy name, respecting `.gitignore` and the exclude
  settings, and opens one at a line with `name:line`
- [ ] Ctrl+Shift+P opens the command palette, which lists every enabled command with its shortcut and
  runs the one chosen
- [ ] the first search result arrives in under 200 ms in a 10,000-file project, in the published
  build's measurements
- [ ] all validation commands pass

## Validation commands

- build: `dotnet build Punctum.slnx`
- test: `dotnet test --project tests/Punctum.Tests`
- Engine tests: `dotnet test --project tests/Punctum.Engine.Tests`
- format check: `dotnet format Punctum.slnx --verify-no-changes`
- ripgrep for tests (from Task 1, once per machine): `./scripts/Get-Ripgrep.ps1`
- publish and smoke run: `./scripts/Test-Publish.ps1`
- measurements (not in CI, with JAWS running): `./scripts/Measure-Performance.ps1`

## Context

### Read first

- `CLAUDE.md`, and the Phase 1 plan's Decisions (the workspace, the command catalog, the announcer).
- ripgrep's JSON output: `rg --json` writes one JSON object per line, of type `begin`, `match`,
  `context`, `end` and `summary`; paths and lines come as `{"text": ...}` when they're valid UTF-8 and
  `{"bytes": <base64>}` otherwise; submatch offsets are byte offsets into the line. See ripgrep's
  `GUIDE.md` and `crates/printer/src/json.rs` (`github.com/BurntSushi/ripgrep`).

### The code this phase builds on

- `src/Punctum.Engine/Workspaces/`: `IWorkspace` and `LocalWorkspace` get `SearchAsync` and
  `ListFilesAsync`.
- `src/Punctum/Ui/MainWindow.cs`, `PaneNavigator.cs` (F6 order), `Ui/Commands/CommandCatalog.cs`.
- `src/Punctum/Ui/Dialogs/LanguageDialog.cs` (Phase 1's filter-and-list dialog for Change Language),
  which moves onto this phase's `FilterListDialog`.
- `src/Punctum/Measuring/` and `scripts/Measure-Performance.ps1`.

### Decisions already made (do not revisit)

- **Search is ripgrep with `--json`** (master plan). `rg.exe` ships in the installer beside
  `punctum.exe` (Phase 6); the publish output stays one executable, so `./scripts/Test-Publish.ps1`'s
  check is unchanged. In development and tests, `./scripts/Get-Ripgrep.ps1` downloads a pinned
  release, checked against its SHA-256, into `artifacts/tools/ripgrep/<rid>/`. The Linux build it
  also fetches (`x86_64-unknown-linux-musl`, static) is what Phase 4 uploads with the agent.
- **Where `rg` is found**: the `PUNCTUM_RG` environment variable, then `rg.exe` beside `punctum.exe`,
  then `artifacts/tools/ripgrep/win-x64/rg.exe` above the executable (development), then `PATH`. When
  none is found, search says "Search needs ripgrep, which wasn't found." once, and logs where it
  looked.
- **What search searches**: the files ripgrep would, respecting `.gitignore` (ripgrep's own rules, not
  Phase 1's `IgnoreRules`), plus hidden files, minus `.git` and the exclude settings
  (`--glob !pattern`). Results come from the files on disk; matches in an open file with unsaved
  changes may be on other lines, and the pane says so when such a file is in the results.
- **The search pane** is in the bottom pane, a `Notebook` under the editor tabs, which Phase 3 also
  uses for Problems and References. Hidden by default; F6 includes it while it's shown.
- **Filter-and-list dialogs** (Quick Open, the command palette, Change Language, Phase 3's Go to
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

## Development approach

- One task at a time; the validation commands pass before the next task starts.
- Code changes come with tests for the new and changed behavior, success and error paths. Interface
  changes add `AccessibilityInfo` checks and captured announcements (`CapturingAnnouncer`).
- A test that can't pass until a later task is written anyway, with `Skip = "Until Task N"`.
- Tests that run ripgrep fail with a message naming `./scripts/Get-Ripgrep.ps1` when it's missing;
  they never skip silently. CI runs the script before the tests, on Windows and Linux.
- Follow CLAUDE.md throughout. Every dialog closes with Escape; focus moves only when the user asked.
- When scope changes, update this plan: new tasks get a "➕" prefix, blockers a "⚠️" prefix.

## Implementation steps

### Task 1: Get ripgrep for development, tests and CI

#### Files
- Create: `scripts/Get-Ripgrep.ps1`, `src/Punctum.Engine/Search/RipgrepLocator.cs`
- Modify: `.github/workflows/dotnet.yml`, `.gitignore` (if `artifacts/` isn't ignored already)
- Create: `tests/Punctum.Engine.Tests/Search/RipgrepLocatorTests.cs`

#### Steps
- [ ] `Get-Ripgrep.ps1`: downloads the ripgrep release pinned in the script (the latest stable when this
  task starts; write its version and the SHA-256 of each archive into the script) for
  `x86_64-pc-windows-msvc` and `x86_64-unknown-linux-musl` from
  `github.com/BurntSushi/ripgrep/releases`, checks each archive's SHA-256 before extracting, and puts
  `rg.exe` and `rg` under `artifacts/tools/ripgrep/<rid>/`. It does nothing when the right version is
  already there, and fails loudly on a checksum mismatch. PowerShell 7, runs on Windows and Linux.
- [ ] `RipgrepLocator`: finds `rg` in the order the Decisions give, for the platform it runs on
  (`rg.exe` or `rg`), and says where it looked when it finds nothing.
- [ ] CI: both jobs run `./scripts/Get-Ripgrep.ps1` (with `shell: pwsh`) before the tests.
- [ ] tests: the environment variable wins; beside the executable next; the development path; `PATH`;
  none found gives the places looked at
- [ ] validation commands pass

### Task 2: Parse ripgrep's JSON into search results

#### Files
- Create: `src/Punctum.Engine/Search/SearchQuery.cs`, `SearchMatch.cs`, `SearchFileResult.cs`,
  `SearchBatch.cs`, `SearchSummary.cs`, `RipgrepJsonParser.cs`, `RipgrepJsonContext.cs`, and the
  message records ripgrep's JSON needs, one per file under `Search/Ripgrep/`
- Create: `tests/Punctum.Engine.Tests/Search/RipgrepJsonParserTests.cs`, sample outputs under
  `tests/Punctum.Engine.Tests/Search/Samples/`

#### Steps
- [ ] `SearchQuery`: text, match case, whole word, regular expression, include and exclude patterns.
  `SearchMatch`: the path, the 1-based line, the 1-based column and the length in UTF-16 code units
  (what the editor counts), and the line's text for the preview. `SearchFileResult`: a path and its
  matches. `SearchBatch`: the files and matches since the last batch. `SearchSummary`: results, files,
  whether it stopped at the limit, elapsed time.
- [ ] `RipgrepJsonParser`: reads `rg --json` line by line through `RipgrepJsonContext` (System.Text.Json
  source generation), keeps `match` messages, turns each submatch's byte offsets into UTF-16 columns
  on the line's UTF-8 bytes, decodes `{"bytes": ...}` paths and lines (base64) as UTF-8 with
  replacement, and strips the line's ending from the preview.
- [ ] Record real outputs with the pinned `rg` into the samples: plain text, several matches on one
  line, emoji before a match, CRLF files, a UTF-16 file, a file name that isn't valid UTF-8 (Linux
  only; write the sample by hand on Windows), a line longer than the preview limit.
- [ ] tests: every sample gives the expected matches, columns and previews; an unknown message type is
  ignored; a malformed line is logged and skipped, not fatal
- [ ] validation commands pass

### Task 3: Run ripgrep, stream, cancel and stop at the limit

#### Files
- Create: `src/Punctum.Engine/Search/RipgrepSearcher.cs`, `RipgrepArguments.cs`
- Create: `tests/Punctum.Engine.Tests/Search/RipgrepSearcherTests.cs`, `RipgrepArgumentsTests.cs`

#### Steps
- [ ] `RipgrepArguments`: builds the argument list from a query and the excludes: `--json`,
  `--fixed-strings` unless it's a regular expression, `--case-sensitive` or `--ignore-case`,
  `--word-regexp`, `--hidden`, `--glob` for each include and `--glob !` for each exclude and `.git`,
  `--max-columns` with `--max-columns-preview` for long lines, then `--` and the query, so a query
  starting with `-` isn't taken for an option. Arguments go through `ProcessStartInfo.ArgumentList`,
  never a joined string.
- [ ] `RipgrepSearcher.SearchAsync(root, query, excludes, cancellationToken)`: an
  `IAsyncEnumerable<SearchBatch>`, a batch every 50 ms or 200 matches, whichever comes first, then
  the summary. Canceling kills the process tree. At 20,000 results it stops reading, kills the
  process and marks the summary as stopped at the limit.
- [ ] ripgrep's errors: exit code 1 is no match, not an error; exit code 2 with a bad regular
  expression gives a `SearchException` carrying ripgrep's message, shortened to its first line; files
  ripgrep couldn't read are logged, not shown.
- [ ] tests, against a temporary folder of generated files: matches found and batched; case and whole
  word; a regular expression; includes and excludes; `.gitignore` respected (with `git init` or a
  `.ignore` file, which ripgrep reads without git); a query starting with `-`; canceling stops the
  process; the limit with a generated folder of more than 20,000 matches; a bad regular expression
- [ ] validation commands pass, on Linux too

### Task 4: Search and list files through the workspace

#### Files
- Modify: `src/Punctum.Engine/Workspaces/IWorkspace.cs`, `LocalWorkspace.cs`, `WorkspaceError.cs`
- Create: `tests/Punctum.Engine.Tests/Workspaces/LocalWorkspaceSearchTests.cs`

#### Steps
- [ ] `IWorkspace.SearchAsync(SearchQuery, IReadOnlyList<string> excludes, CancellationToken)` returning
  `IAsyncEnumerable<SearchBatch>`, with the summary in the last batch (Phase 4 sends the same over the
  wire).
- [ ] `IWorkspace.ListFilesAsync(IReadOnlyList<string> excludes, CancellationToken)`: the project's
  files, as `rg --files` lists them with the same `.gitignore`, hidden-file and exclude rules, in
  batches, paths relative to the root.
- [ ] `LocalWorkspace` implements both with `RipgrepSearcher` and `RipgrepLocator`; a missing `rg`
  gives `WorkspaceException` with a new `WorkspaceError.ToolMissing` and the message from the
  Decisions.
- [ ] tests: search and list in a temporary folder; excludes apply to both; a missing `rg`
  (`PUNCTUM_RG` pointing nowhere and an empty `PATH` for the test) gives `ToolMissing`
- [ ] validation commands pass

### Task 5: Add the bottom pane

#### Files
- Create: `src/Punctum/Ui/Panes/BottomPane.cs`
- Modify: `src/Punctum/Ui/MainWindow.cs`, `src/Punctum/Ui/PaneNavigator.cs`, `CommandCatalog.cs`,
  the session state (`src/Punctum/Services/Session/WindowState.cs`: its visibility and height)
- Create: `tests/Punctum.Tests/Ui/Panes/BottomPaneTests.cs`

#### Steps
- [ ] `BottomPane`: a `Notebook` in the splitter under the editor tabs, hidden by default, its pages
  added by their owners (Search here; Problems and References in Phase 3). Its visibility, height and
  current page are kept in the session.
- [ ] `PaneNavigator`: F6 and Shift+F6 include the bottom pane while it's shown, landing on the current
  page's first control; Escape in it returns to the editor. View, Panel (Ctrl+J, as VS Code) toggles
  it; the sash has keyboard equivalents beside Phase 1's Wider and Narrower Side Bar (Ctrl+K Right
  and Ctrl+K Left): View, Taller Panel and Shorter Panel. ➕ Their shortcuts can't be Ctrl+Alt with
  an arrow, which the catalog refuses; choose them before this task.
- [ ] tests: hidden at first; F6 order with it shown; Escape; toggling it while it has the focus moves
  the focus to the editor; the height commands
- [ ] validation commands pass

### Task 6: Build the search pane

#### Files
- Create: `src/Punctum/Ui/Panes/SearchPane.cs`, `src/Punctum/Ui/Panes/SearchResultNode.cs`,
  `src/Punctum/Search/SearchController.cs`
- Modify: `src/Punctum/Ui/MainWindow.cs`, `CommandCatalog.cs`
- Create: `tests/Punctum.Tests/Ui/Panes/SearchPaneTests.cs`, `tests/Punctum.Tests/Search/SearchControllerTests.cs`

#### Steps
- [ ] `SearchPane`, a page of the bottom pane: labeled fields created in reading order, each label
  immediately before its control: "Search for" (text), Match case, Whole word, Regular expression
  (check boxes with mnemonics), "Files to include" and "Files to exclude" (comma-separated globs), a
  Search button, and the results `TreeCtrl` labeled "Results" (`SetAccessibleName` too). Enter in any
  field searches.
- [ ] Ctrl+Shift+F shows the bottom pane on the search page and focuses "Search for", filled with the
  selection when it's on one line, all of it selected. The fields' values are kept in the session.
- [ ] `SearchController` runs the search through the window's workspace on a background task and posts
  each batch to the GUI thread. A new search cancels the running one. The tree fills as batches come:
  files as roots ("Program.cs, src\App, 3 results"), matches as children ("Line 12: the line's text",
  the preview trimmed of its leading whitespace), file roots collapsed. Filling the tree never moves
  the focus or the tree's selection (insert with `AppendItem`, never select, `Freeze` and `Thaw` per
  batch).
- [ ] When the search ends, announce once: "N results in M files.", "No results.", or "Stopped at
  20,000 results in M files."; a bad regular expression announces ripgrep's message and shows it beside
  the field; a missing `rg` says the Decisions' message. While it runs, a line in the pane says
  "Searching..." (shown, not announced).
- [ ] tests: the fields' MSAA names and roles in order; batches fill the tree without the selection or
  the focus moving (the focus in "Search for" stays there); a second search cancels the first; each
  end announcement through `CapturingAnnouncer`; the session keeps the fields
- [ ] validation commands pass

### Task 7: Open search results

#### Files
- Modify: `src/Punctum/Ui/Panes/SearchPane.cs`, `src/Punctum/Search/SearchController.cs`,
  `CommandCatalog.cs`, `src/Punctum/Ui/Commands/CommandMenu.cs`, `src/Punctum/Ui/MainWindow.cs` (Go to Line's menu)
- Modify: `tests/Punctum.Tests/Ui/Panes/SearchPaneTests.cs`

#### Steps
- [ ] Enter on a match opens its file (or switches to its tab) and selects the match, the line scrolled
  into view, the focus in the editor; Enter on a file root expands or collapses it. A double click does
  the same, for mouse users.
- [ ] ➕ Add the Go menu (`CommandMenu.Go`, after View) and move Go to Line (Ctrl+G) onto it from
  the Edit menu, as the Decisions say.
- [ ] Go, Next Search Result (F4) and Previous Search Result (Shift+F4), from anywhere in the window:
  open the next or previous match in results order, wrapping with "Wrapped to the first result.", and
  select it in the tree without taking the focus there. With no results, "No search results."
- [ ] Columns and lengths are UTF-16, as the editor's are; the line goes through `LineMap`, so word wrap
  doesn't matter. A match whose file is open with unsaved changes opens at the same line and column,
  clamped to the line's length, and the pane's note from the Decisions shows.
- [ ] tests: Enter opens and selects (selection start and length in the editor); F4 and Shift+F4 walk the
  results and wrap; a match with emoji before it selects the right characters; with word wrap on, the
  right line
- [ ] validation commands pass

### Task 8: Build the filter-and-list dialog and fuzzy matching

#### Files
- Create: `src/Punctum.Engine/Text/FuzzyMatcher.cs`, `FuzzyMatch.cs`
- Create: `src/Punctum/Ui/Dialogs/FilterListDialog.cs`, `src/Punctum/Ui/Dialogs/FilterListItem.cs`
- Modify: `src/Punctum/Ui/Dialogs/LanguageDialog.cs` (built on the new dialog)
- Create: `tests/Punctum.Engine.Tests/Text/FuzzyMatcherTests.cs`, `tests/Punctum.Tests/Ui/Dialogs/FilterListDialogTests.cs`

#### Steps
- [ ] `FuzzyMatcher.Match(pattern, candidate)`: the pattern's characters in order, case-insensitive,
  scoring consecutive characters, word and path-segment starts, camel-case humps, and matches in the
  file name over matches in the folders; returns the score and the matched ranges, or none. Fast
  enough to rank 50,000 paths in under 50 ms (a test with a generous bound, as CI is slower).
- [ ] `FilterListDialog`: the behavior in the Decisions; items with a primary text, a secondary text
  (a path, a shortcut) and a tag; the list shows both texts, so the screen reader reads both; the
  filter re-ranks as the user types, keeping the first item selected; after typing settles for 300 ms
  it announces the count once ("12 matches."), low priority, never per keystroke. Sized with
  `FromDip`, centered on its parent.
- [ ] `LanguageDialog` becomes a `FilterListDialog`.
- [ ] tests: fuzzy ranking cases (file name beats folder, word starts beat the middle, exact beats
  fuzzy, no match); the dialog's MSAA names; Down moves into the list; typing in the list returns to
  the box with the character; Enter and Escape; the count announced once after a burst of typing
- [ ] validation commands pass

### Task 9: Quick Open

#### Files
- Create: `src/Punctum/Ui/Dialogs/QuickOpenDialog.cs`, `src/Punctum/Search/ProjectFileList.cs`
- Modify: `CommandCatalog.cs`, `src/Punctum/Ui/MainWindow.cs`
- Create: `tests/Punctum.Tests/Search/ProjectFileListTests.cs`, `tests/Punctum.Tests/Ui/Dialogs/QuickOpenDialogTests.cs`

#### Steps
- [ ] `ProjectFileList`: the window's files from `IWorkspace.ListFilesAsync`, loaded on the first Quick
  Open and kept up to date from the workspace watch (Phase 1's), reloaded when the excludes change.
  While it's loading, the dialog shows what it has and fills in.
- [ ] Go, Go to File (Ctrl+P): a `FilterListDialog` labeled "File name" and "Files"; with an empty
  filter, recently opened files first, then the rest; each item is the file name with its folder as
  the secondary text. Enter opens the file. `name:line` and `name:line:column` open at that line, as
  the command line does; `:line` alone goes to a line in the current file. ➕ Lines and columns are
  the text's, through `LineMap`, as Go to Line's are.
- [ ] With no folder open, it lists the open and recent files only.
- [ ] tests: the list loads and follows a file created on disk; excludes apply; recent files first;
  `name:12` opens at line 12; `:5` moves in the current file
- [ ] validation commands pass

### Task 10: The command palette

#### Files
- Create: `src/Punctum/Ui/Dialogs/CommandPaletteDialog.cs`
- Modify: `src/Punctum/Ui/Commands/CommandCatalog.cs` (recently used commands)
- Create: `tests/Punctum.Tests/Ui/Dialogs/CommandPaletteDialogTests.cs`

#### Steps
- [ ] View, Command Palette (Ctrl+Shift+P only; F1 stays free for Help, User Manual, in Phase 6): a
  `FilterListDialog` labeled "Command" and "Commands", listing every command enabled right now as "Menu: Label" ("File: Save
  As") with its shortcut as the secondary text; recently used first with an empty filter.
- [ ] Choosing a command closes the dialog, returns the focus to where it was, then runs the command,
  so a command that opens a dialog or moves the focus starts from the right place.
- [ ] The palette doesn't list itself.
- [ ] tests: every enabled catalog command is listed with its shortcut; disabled ones aren't; running
  one from the palette has the same effect as its menu item; recently used order
- [ ] validation commands pass

### Task 11: Measure search against its budget

#### Files
- Create: `src/Punctum/Measuring/SearchMeasurer.cs`, `SearchMeasurements.cs`, `src/Punctum/Measuring/SampleProject.cs`
- Modify: `src/Punctum/StartupOptions.cs`, `src/Punctum/Program.cs`, `MeasurementsJsonContext.cs`,
  `scripts/Measure-Performance.ps1`, `src/Punctum/Utils/Constants/CommandLine.cs`
- Create: `tests/Punctum.Tests/Measuring/SearchMeasurerTests.cs`

#### Steps
- [ ] `SampleProject.Create(folder, fileCount)`: a deterministic project of `fileCount` source files in
  nested folders, built from `SampleSources`' four languages, with a `.gitignore` hiding one folder.
- [ ] `SearchMeasurer`, reached with `--measure-search --out <file>`: in a 10,000-file sample project,
  times from `SearchAsync`'s start to the first batch, and to the end, for a common word, a rare word,
  a regular expression and a case-sensitive whole word, 10 times each, the first cold; and the time to
  list the files for Quick Open.
- [ ] `Measure-Performance.ps1` runs it after the coloring measurements, with the downloaded `rg`
  (`PUNCTUM_RG`), and prints the first result against the 200 ms budget.
- [ ] Run it with JAWS running and record the numbers beside Phase 1's (in `docs/spikes/coloring.md`, or
  in a new `docs/measurements.md` that takes Phase 1's numbers along, if that reads better).
- [ ] tests: a short run on a small sample project writes every field
- [ ] validation commands pass, including `./scripts/Measure-Performance.ps1`

### Task 12: Update documentation

#### Steps
- [ ] README: the search pane, Quick Open and the command palette with their shortcuts;
  `./scripts/Get-Ripgrep.ps1` under building and testing; ➕ the "Regular expressions" section's
  note on Find in files ("which comes later") now in the present, linking ripgrep's syntax.
- [ ] CLAUDE.md: ripgrep (where it's found, `Get-Ripgrep.ps1` for tests, tests never skip without it);
  `FilterListDialog` for every filter-and-list dialog; the bottom pane's pages; search results never
  move the focus.
- [ ] Tick Phase 2 in `docs/plans/000-master-plan.md`, and change later phases if this one changed
  them.
- [ ] validation commands pass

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
2. `RipgrepSearcher` starts `rg`, parses its output, and yields a batch every 50 ms or 200 matches.
3. Each batch is posted to the GUI thread and appended to the tree inside one `Freeze` and `Thaw`.
4. The summary ends it: one announcement, the "Searching..." line replaced by the result.

### The pane's layout

The fields sit in one row when the pane is wide enough and wrap otherwise (a `WrapSizer`), the results
tree under them taking the rest. Labels come before their fields in reading and tab order, so JAWS
and NVDA read "Search for, edit", "Match case, check box, not checked", and so on.

## Post-completion

- **Manual check with JAWS and NVDA, by the user**: search a real project, move through the results
  tree while results still arrive (the selection doesn't jump), F4 and Shift+F4, Quick Open and the
  command palette (Down into the list, typing back into the box, the count announced once).
- Phase 3's plan (`004-language-servers.md`) was written before this phase landed: check its names
  against what this phase built, and update it before it starts.
