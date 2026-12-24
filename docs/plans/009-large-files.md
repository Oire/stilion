# Phase 3a: large files in parts

## Overview

Stilion loads a whole file into its text control and keeps a copy of the text to follow changes. That costs
about 7 MB of memory and 85 ms for each megabyte of the file (Phase 1's measurements), so a 500 MB SQL dump
would take some 45 seconds and 3.7 GB. Until this phase, files over 100 MB open only after a warning (Phase 3's
stopgap), if at all.

This phase opens large files in parts. A document layer in the Engine leaves the file on disk and keeps only
what the user changed; the text control holds one part at a time, and screen readers read it as they do any
other text. Down Arrow on a part's last line goes on to the next part. Find, Go to Line, search results and
saving work on the whole file.

It comes before language servers (Phase 4), which then know that a file in parts gets no server. The later phases
keep their numbers.

See `docs/plans/000-master-plan.md` for the whole design; its "Decisions already made" are binding.

## Done when

- [ ] a file up to the part size (a setting, 10 MB by default) opens whole and colored; a larger one opens in parts,
  500 MB and 2 GB files included, with memory that depends on the part size and not on the file's
- [ ] a 500 MB file shows its first part in under 5 seconds on the maintainer's computer, with a progress dialog that
  Escape cancels, and going from one part to the next takes under 500 ms
- [ ] Down and Up Arrow, Page Down and Page Up, Right and Left Arrow go over a part's edge; Ctrl+Home and Ctrl+End go to
  the file's start and end; "Part 3 of 50" and the line are said once, and the status bar shows the part and the line
  counted from the file's start
- [ ] Find, Replace, Replace All, Go to Line, `name:line` and search results work across the whole file, can be
  canceled, and say what they did
- [ ] parts can be edited; saving writes the whole file with every change, through a temporary file, and a canceled or
  failed save leaves the file as it was
- [ ] exiting with unsaved changes in parts keeps them, and the next start brings them back; no change is ever lost
  because the file changed on disk
- [ ] text from a marked place to the cursor can be copied, across parts too
- [ ] all validation commands pass

## Validation commands

- build: `dotnet build Stilion.slnx`
- test: `./scripts/Test-App.ps1`
- Engine tests, on Windows and Linux: `dotnet test --project tests/Stilion.Engine.Tests`
- format check: `dotnet format Stilion.slnx --verify-no-changes`
- catalogs: `./scripts/Check-Catalogs.ps1`
- publish and smoke run: `./scripts/Test-Publish.ps1`
- measurements (not in CI, with JAWS running, once the user has agreed): `./scripts/Measure-Performance.ps1`

## Context

### Read first

- `CLAUDE.md`, above all the accessibility rules, and from `docs/architecture/`: `editor.md` and
  `files-and-session.md` before any task; `search.md` before Task 7; `notifications.md`, `localization.md` and
  `testing.md` before any task with an interface.
- `docs/plans/completed/002-local-editor-core.md`, Tasks 11 and 13a: what large files cost, and how it was measured.

### How it works before this phase

- `IWorkspace` reads and writes whole files as one `byte[]` (`ReadFileAsync`, `WriteFileAsync`): no ranges, no
  streams, no progress. `LocalWorkspace` writes a temporary file beside the target, then replaces the target.
- `DocumentService` opens (`OpenAsync`, `ReadAsync`), restores, reloads and saves. `TextFileDecoder` decides the
  encoding, line endings, lossiness and "binary" from the whole content.
- `EditorPage` holds a `TextChangeTracker` (a `TextRope`) and a `LineMap` of the control's text. `EditorPage.ShowText`
  empties the undo history and clears the modified flag, which is the control's own.
- What takes the control's text for the whole document: `LineMap` and the status bar, `GoToLineDialog`,
  `CommandLineRouter.PositionOf`, `QuickOpenController.GoTo`, `SearchController.FindRange`, `FindReplaceController` and
  `TextSearcher`, Select All, `AutoSaver`, `DiskChangeWatcher` and `ContentFingerprint`, hot exit's `BackupText` and
  `TabState`, Reopen and Save with Encoding, Line Endings, Save As, `SaveTidier`.
- `Document.IsLargeFile` turns coloring and Change Language off, from `editor.largeFileLimitMegabytes` ("Color files up
  to this size"). `FileLimit.MaximumMegabytes` and Phase 3's stopgap decide what opens at all.

### Decisions already made (do not revisit)

The user's, of 2026-12-24:

- **The three known ways combined.** Small files stay whole in memory. Large ones stay on disk, with only the changes
  kept, and the control shows one part. No control of our own: RichEdit reads well with JAWS and NVDA, and a new control
  would have to earn that from nothing. The document layer knows nothing of the control.
- **One setting, "Part size"**, replaces "Color files up to this size". Files up to it open whole and colored; larger
  ones open in parts of it, without coloring. 10 MB by default.
- **Going over a part's edge happens by itself** with the arrow keys, and is said ("Part 3 of 50"); commands exist too.
- **Parts can be edited from the start**, and saving writes the whole file.
- **This phase comes before language servers.**

This plan's, to be changed only with the user:

- **A part ends at a line break**, the last one within the part size, so a line is never in two parts. Only a line
  longer than the part size is cut, between two characters; the next part then says that it goes on with the same
  line, and columns count from the line's real start.
- **The file is scanned once, whole, before its first part shows.** One pass off the GUI thread finds the encoding, the
  line endings, whether it's binary, where each part starts, its number of lines, and the content's SHA-256. The
  progress dialog shows it in percentages, since the size is known. A guess from the first part alone could be
  wrong about the encoding, and a wrong one damages a file when it's saved.
- **A changed part is kept as text; an unchanged one is only a range of the file.** A changed part that isn't shown is
  written to the backup folder rather than held in memory, so a Replace All over the whole file doesn't need its size
  in memory, and hot exit has most of its work done. A part that has grown to more than twice the part size is split
  when it's left.
- **Saving is a list of pieces**: ranges to copy from the file, and new bytes. `LocalWorkspace` writes them to the
  temporary file and replaces the target as now. Over a remote workspace (Phase 5) only the new bytes travel, and
  the agent copies the ranges where the file is.
- **The file isn't locked while it's open.** Every range read compares the file's size and time with those of the
  scan. When they differ, nothing more is read from it: Stilion scans it again, and if the content is the same it
  goes on silently. If not, it asks what to do, and changed parts are kept in either case.
- **Undo reaches back to when the part was last shown.** RichEdit drops its history with its text. The changes
  themselves stay.
- **Select All selects the part**, and says so. Copying across parts is done from a mark.
- **Find doesn't find what spans two parts**, which needs a pattern that spans lines, right at a part's edge. The README
  says so.
- **Tidying on save** (trailing spaces, the final line break) touches changed parts only, and the final line break only
  the last part, so a save never rewrites what the user didn't change.
- **No language server and no coloring** for a file in parts, whatever the part's size.

## Development approach

- One task at a time; the validation commands pass before the next task starts.
- Code changes come with tests for the new and changed behavior, success and error paths. Engine code is tested on
  Windows and Linux. Interface changes add `AccessibilityInfo` checks and captured announcements.
- **Tests on damage come first.** A mistake here can ruin a large file. Each task that writes compares the whole result
  with an independent, simple way of making it (the same edits on one string in memory), on generated files with
  random edits from a fixed seed, in every encoding and line ending.
- Tests use a small part size (some kilobytes), so they stay fast. Files over 100 MB are generated only by the
  measurements, in the temporary folder, and deleted.
- A test that can't pass until a later task is written anyway, with `Skip = "Until Task N"`.
- A task that adds or changes a string translates it in every catalog in the same task.
- When scope changes, update this plan: new tasks get a "➕" prefix, blockers a "⚠️" prefix.

## Implementation steps

### Task 1: Read ranges of a file, and write a file from pieces

#### Files
- Modify: `src/Stilion.Engine/Workspaces/IWorkspace.cs`, `LocalWorkspace.cs`, and the tests' workspaces
- Create: `src/Stilion.Engine/Workspaces/FilePiece.cs`, `FileStamp.cs`
- Create: `tests/Stilion.Engine.Tests/Workspaces/LocalWorkspaceRangeTests.cs`, `LocalWorkspacePiecesTests.cs`

#### Steps
- [ ] `ReadRangeAsync(path, long offset, int length, FileStamp? expected, token)`: gives the bytes, fewer at the end of the
  file, and throws a `WorkspaceException` with a new `WorkspaceError.Changed` when the file's size or time isn't the
  expected `FileStamp`'s, checked on the same handle that reads
- [ ] `WritePiecesAsync(path, pieces, FileStamp? source, progress, token)`: `FilePiece` is a range of the file as it is or
  new bytes; written through the same temporary file, checks, retries and replacing as `WriteFileAsync`, sharing its
  code
- [ ] before writing, a clear error when the disk lacks room (`WorkspaceError.DiskFull`, if there is none yet)
- [ ] tests: ranges at the start, middle, end and past it; offsets over 4 GB on a sparse file where the file system has
  them; pieces in any order, repeated, empty; copying from the file being replaced
- [ ] tests: canceling and failing in the middle leave the file as it was and no temporary file; a file changed since its
  stamp is refused; symbolic links and permissions as with a whole write
- [ ] validation commands pass

### Task 2: Scan a file into parts

#### Files
- Create: `src/Stilion.Engine/LargeFiles/FileScanner.cs`, `FileScan.cs`, `PartRange.cs`
- Modify: `src/Stilion.Engine/Text/TextFileDecoder.cs`
- Create: `tests/Stilion.Engine.Tests/LargeFiles/FileScannerTests.cs`

#### Steps
- [ ] `FileScanner.ScanAsync(workspace, path, partSize, codePage?, progress, token)`: one pass in blocks, giving a `FileScan`:
  the `FileStamp`, the format (encoding, byte order mark, line endings), problems (invalid UTF-8, mixed line endings,
  binary), the SHA-256, and the parts (byte offset, length, first line, number of lines, whether it starts inside a
  line)
- [ ] the format and the problems are the same as `TextFileDecoder.Decode` gives for the whole content: move its rules into
  something both use, fed block by block, rather than writing them twice
- [ ] parts end at line breaks in the file's encoding (UTF-16 and UTF-32 included); a longer line is cut between
  characters, never inside one, nor between the two halves of a surrogate pair or of CRLF
- [ ] tests: for each encoding and line ending, the parts joined give the file, byte for byte; lines counted as `LineMap`
  counts them; the scan agrees with `Decode` over random texts and block sizes; an empty file, one with no line break,
  one ending without one, one line longer than several parts
- [ ] tests: canceling; a file that changes while it's scanned
- [ ] validation commands pass, on Linux too

### Task 3: The document layer: parts, changes and their store

#### Files
- Create: `src/Stilion.Engine/LargeFiles/LargeDocument.cs`, `DocumentPart.cs`, `PartStore.cs`, `IPartStore.cs`
- Create: `tests/Stilion.Engine.Tests/LargeFiles/LargeDocumentTests.cs`, `PartStoreTests.cs`

#### Steps
- [ ] `LargeDocument`: made from a `FileScan`; reads a part's text (from the file, or from the store when changed), takes a
  part's changed text back, keeps line numbers of the parts after it right, splits a part that has grown past
  twice the part size, and knows whether anything is changed
- [ ] maps a line and column of the file to a part and a position in it, and back; past the last line it gives the last
- [ ] `PartStore` keeps changed parts as files in a folder the app gives, written through a temporary file, and in memory
  only the ones in use
- [ ] a changed part put back to its original text counts as unchanged
- [ ] tests: random edits over random parts, compared with the same edits on one string; line mapping after edits that add
  and remove lines; splitting; a store file that is missing or damaged is reported and never taken for an empty part
- [ ] validation commands pass, on Linux too

### Task 4: Save a document in parts

#### Files
- Create: `src/Stilion.Engine/LargeFiles/LargeDocumentWriter.cs`
- Create: `tests/Stilion.Engine.Tests/LargeFiles/LargeDocumentWriterTests.cs`

#### Steps
- [ ] saves in the same format as pieces: unchanged neighbors joined into one range, changed parts encoded, the byte order
  mark kept; afterwards the document's parts are ranges of the new file, with a new stamp and SHA-256, without
  a second scan
- [ ] Save As, Save with Encoding and another line ending go through every part, one at a time, and report characters the
  encoding can't hold before anything is written
- [ ] tidying as the Decisions say
- [ ] tests: the saved file equals the reference string encoded whole, for random edits in every format; saving twice; a
  save canceled or failing at each step leaves the file and the changes as they were; progress reaches its end
- [ ] validation commands pass, on Linux too

### Task 5: Open large files in parts

#### Files
- Modify: `src/Stilion/Documents/DocumentService.cs`, `Document.cs`, `src/Stilion/Ui/EditorPage.cs`,
  `src/Stilion/Services/Configuration/EditorSettings.cs`, `SettingsService.cs`,
  `src/Stilion/Ui/SettingsPages/EditorSettingsPage.cs`, `src/Stilion.Engine/Utils/Constants/FileLimit.cs`
- Create: `src/Stilion/Documents/PartPager.cs`
- Modify: their tests

#### Steps
- [ ] the setting `editor.partSizeMegabytes`, 10 by default, 1 to 100, labeled "&Part size, in megabytes: larger files open in
  parts of this size" (or shorter, if it reads better), in place of `largeFileLimitMegabytes`; an old value isn't
  carried over, since its meaning differs and nothing is distributed yet
- [ ] a file over the part size is scanned, with Phase 3's progress dialog and its Cancel, then shows its first part;
  Phase 3's warning and its ceiling go, and so does `FileLimit` where nothing needs it
- [ ] `PartPager` shows a part in the editor: takes the old part's changes back first, fills the control without a flash or
  an event a screen reader would speak, and gives the caret its place. The document's modified flag comes from the
  whole document, not from the control alone
- [ ] the status bar's position counts the file's lines, and a new field shows "Part 3 of 50"; the window's title and the
  editor's accessible name stay as they are
- [ ] binary files, invalid UTF-8 and mixed line endings ask and say what they do for a whole file
- [ ] tests: opening over and under the size; the encodings; canceling the scan leaves no tab; what's said, once; MSAA of
  the status bar's field and the settings field; memory isn't tested here but in Task 12
- [ ] validation commands pass

### Task 6: Move between parts

#### Files
- Modify: `src/Stilion/Ui/EditorPage.cs`, `src/Stilion/Ui/MainWindow.cs`, `src/Stilion/Documents/PartPager.cs`
- Create: `tests/Stilion.Tests/Ui/PartNavigationTests.cs`, `tests/Stilion.Tests/Accessibility/PartSilenceTests.cs`

#### Steps
- [ ] Down, Page Down and Right at a part's end go to the next part, Up, Page Up and Left at its start to the one before,
  keeping the column as the control does; with word wrap on, the edge is the last display line. Shift with them stops at
  the edge and says "End of part 3." once
- [ ] Ctrl+Home and Ctrl+End go to the file's start and end
- [ ] Go menu: Next Part, Previous Part and Go to Part, with free shortcuts and letters in every language, disabled for a
  file that isn't in parts, and listed in the command palette
- [ ] one announcement: "Part 3 of 50. Line 812345: the line's text", through the code Find Next uses; nothing else is
  spoken, on MSAA and UI Automation
- [ ] holding Down doesn't skip a part or pile up loads; the next part is read ahead in the background, so that the change
  takes under 500 ms
- [ ] tests: each key at each edge, first and last parts, word wrap, a line cut in two parts, changes kept when going away
  and back, the announcements, silence
- [ ] validation commands pass

### Task 7: Go to Line, search results and Quick Open in the whole file

#### Files
- Modify: `src/Stilion/Ui/Dialogs/GoToLineDialog.cs`, `src/Stilion/Services/CommandLineRouter.cs`,
  `src/Stilion/Search/SearchController.cs`, `QuickOpenController.cs`,
  `src/Stilion.Engine/Search/RipgrepArguments.cs`, `RipgrepLineReader.cs`
- Modify: their tests

#### Steps
- [ ] Go to Line takes the file's lines, up to the file's last; `name:line` and Quick Open's `:line` too
- [ ] opening a search result goes to its part and selects the match; F4 over parts of one file speaks as in one text
- [ ] project search looks into files of any size: `--max-filesize` goes, and one enormous line can't exhaust the memory (a
  message over a limit is skipped and logged); measure a search in a folder with a 500 MB file, and say what it costs
- [ ] tests: lines in the first, a middle and the last part, after unsaved changes that move lines; a match in a cut line;
  a skipped message
- [ ] validation commands pass

### Task 8: Find and Replace in the whole file

#### Files
- Create: `src/Stilion.Engine/LargeFiles/LargeDocumentSearcher.cs`
- Modify: `src/Stilion/Ui/Dialogs/FindReplaceController.cs` (where it is when this starts), `FindReplaceDialog.cs`
- Create: `tests/Stilion.Engine.Tests/LargeFiles/LargeDocumentSearcherTests.cs`

#### Steps
- [ ] Find Next and Previous look in the shown part first, then in the others off the GUI thread, by `TextSearcher`'s own
  rules, wrapping once around the file; over a second, "Searching..." shows with progress, and Escape stops it
- [ ] Replace works on the shown match; Replace All goes over every part, off the GUI thread, says how many it replaced, and
  can be canceled, which leaves everything as it was before it started
- [ ] an anchor such as `^` at a part's start means a line's start, also where a part starts inside a line (it isn't one)
- [ ] tests: the matches equal those of one string, but for ones over a part's edge; wrapping and its words; canceling;
  Replace All over many parts, then saving; an edit in the shown part before Find
- [ ] validation commands pass

### Task 9: Save from the app, and changes on disk

#### Files
- Modify: `src/Stilion/Documents/DocumentService.cs`, `AutoSaver.cs`, `DiskChangeWatcher.cs`, `ContentFingerprint.cs`
- Modify: their tests

#### Steps
- [ ] Save, Save As, Save All, Save with Encoding, Reopen with Encoding and Line Endings on a file in parts, with the
  progress dialog over a second; the caret and the part stay where they were
- [ ] auto save on a file in parts only when the window loses the focus or the tab closes, never on a delay: each save
  writes the whole file (say so in the setting's description)
- [ ] a change on disk: checked by size and time first, by a scan only if they differ; unchanged content is silent; changed
  content reloads silently when nothing is edited, and asks when something is, keeping the changed parts' text in
  new untitled tabs if the user takes the disk's version
- [ ] a file deleted or shortened under Stilion never gives wrong text: the parts not read yet are said to be gone, and
  the changed ones can still be saved elsewhere
- [ ] tests: each command; a save while the file changed; the questions' words and choices; what is said
- [ ] validation commands pass

### Task 10: Hot exit and the session

#### Files
- Modify: `src/Stilion/Services/SessionService.cs` and its state records, `src/Stilion/Documents/DocumentService.cs`
- Modify: their tests

#### Steps
- [ ] the session keeps the scan's stamp and SHA-256, the parts, which of them are changed and their files, the part shown
  and the caret; the changed part on screen is written like the others, on the session's usual schedule
- [ ] at the next start, a file with the same size and time opens at once without a new scan; otherwise it's scanned, and
  if its content changed, the changed parts open as untitled tabs and the user hears why
- [ ] a file too slow to restore doesn't hold back the window or the other tabs; the wrong message "it isn't there
  anymore" is never given for a file that's there
- [ ] parts' files that no session uses are deleted, with the care hot exit already takes: never one that couldn't be read
- [ ] tests: exit and start again with changes in several parts; the file changed, gone or unreadable in between; a store
  file missing; a crash while a part's file is written
- [ ] validation commands pass

### Task 11: Copy from a mark

#### Files
- Modify: `src/Stilion/Ui/MainWindow.cs`, `src/Stilion/Ui/EditorPage.cs`
- Create: `src/Stilion/Editing/TextMark.cs` and its tests

#### Steps
- [ ] Edit menu: Set Mark, and Copy from Mark, which copies from the mark to the caret in either direction, across parts,
  as plain text; both work in any file. Each says what it did ("Mark set at line 12.", "Copied 5,300 lines.")
- [ ] the mark moves with edits before it, and is gone when its text is
- [ ] over 100 MB, it asks before filling the clipboard; the text goes through `SystemClipboard`
- [ ] Select All in a file in parts says "Part 3 selected."
- [ ] tests: both directions, one part and several, edits between, no mark set, the clipboard held by another program
- [ ] validation commands pass

### Task 12: Measure large files

#### Files
- Create: `src/Stilion/Measuring/LargeFileMeasurer.cs`, `LargeFileMeasurements.cs`, `SampleDump.cs`
- Modify: `scripts/Measure-Performance.ps1`, `src/Stilion/StartupOptions.cs`, `src/Stilion/Program.cs`,
  `docs/measurements.md` (or where Phase 3 put the numbers)
- Create: `tests/Stilion.Tests/Measuring/LargeFileMeasurerTests.cs`

#### Steps
- [ ] `--measure-large-files --out <file>`: a generated SQL dump of 500 MB with long INSERT lines; times to the first part,
  over a part's edge, Go to Line at the end, Find of a word near the end, one changed part saved; the process's peak
  memory; a file of 10 MB opened whole and colored, beside today's 5
- [ ] it checks for room on the disk before it starts, and deletes the file whatever happens
- [ ] the script runs it only when asked (`-LargeFiles`), since it takes long and writes gigabytes
- [ ] run it with JAWS running, once the user has agreed; record the numbers, and correct the default part size if 10 MB
  is too slow to open or to color
- [ ] tests: a short run on a small file writes every field
- [ ] validation commands pass

### Task 13: Update documentation

#### Steps
- [ ] README: large files, the Part size setting, the keys and commands, what Select All, Undo and Find do in a part;
  `CHANGELOG.md`, `[Unreleased]`
- [ ] `docs/architecture/large-files.md`, new and listed in CLAUDE.md: the document layer, the scan, pieces, the store, what
  must never happen to a file; what `editor.md`, `files-and-session.md` and `search.md` say otherwise is corrected
- [ ] the later plans: `005-language-servers.md` (a file in parts gets no server), `006-agent-and-wsl.md` (`fs/readRange` and
  `fs/writePieces`, and the scan run by the agent beside the file), `008-release.md` (the manual)
- [ ] Phase 3a ticked in `docs/plans/000-master-plan.md`
- [ ] validation commands pass

## Technical details

### Opening

1. `DocumentService` asks the file's size. Up to the part size, everything is as before.
2. `FileScanner` reads the file once in blocks of about 1 MB, off the GUI thread, and reports the bytes read.
3. `LargeDocument` is made from the scan; `PartPager` shows part 1.
4. The next part is read ahead.

### Leaving a part

1. If the control's text changed since the part was shown, its text goes to `LargeDocument`, which gives it to the store.
2. The parts after it get their new first lines.
3. The new part's text goes into the control in one step, the caret is placed, the change tracker and `LineMap` start
   anew, and one announcement is made.

### Saving

1. The shown part's changes are taken back, and the file's stamp is checked.
2. Pieces: neighbors that are unchanged become one range; changed parts become encoded bytes, read from the store one at
   a time.
3. `WritePiecesAsync` writes the temporary file, computing the SHA-256 as it goes, checks the stamp again, then
   replaces the file.
4. The parts become ranges of the new file, and the store is emptied.

## Post-completion

- **By the user, with JAWS and NVDA**: read a real SQL dump over a part's edge with the arrow keys and Page Down; what
  Say All does at a part's end; braille at the edge; Find to a far match; edit in two parts, save, and compare.
- Say All stops at a part's end, because it reads what the control holds. If that proves a burden, think of a
  command that goes on reading.
