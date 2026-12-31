# Phase 3a: large files in parts

## Overview

Stilion loads a whole file into its text control and keeps a copy of the text to follow changes. That costs
about 7 MB of memory and 85 ms for each megabyte of the file (Phase 1's measurements), so a 500 MB SQL dump
would take some 45 seconds and 3.7 GB.

This phase opens large files in parts. A document layer in the Engine leaves the file on disk and keeps only
what the user changed; the text control holds one part at a time, and screen readers read it as they do any
other text. Down Arrow on a part's last line goes on to the next part. Find, Go to Line, search results and
saving work on the whole file.

It comes before language servers (Phase 4), which then know that a file in parts gets no server. The later phases
keep their numbers.

See `docs/plans/000-master-plan.md` for the whole design; its "Decisions already made" are binding.

**Before Task 1**, check this plan against what Phase 3 (`completed/004-navigation-and-search.md`) built: its last tasks add a
warning before a file over 100 MB opens and a progress dialog for slow files, which this phase uses. Where a name differs,
follow the code, and mark the change with "➕".

## Done when

- [ ] a file up to the part size (a setting) opens whole and colored; a larger one opens in parts, 500 MB and 2 GB files
  included, with memory that depends on the part size and not on the file's
- [ ] a 500 MB UTF-8 file shows its first part in under 5 seconds on the maintainer's computer, with a progress dialog that
  Escape cancels; going from one part to the next takes under 500 ms at the default part size
- [ ] Down and Up Arrow, Page Down and Page Up, Right and Left Arrow go over a part's edge; Ctrl+Home and Ctrl+End go to
  the file's start and end; what's heard was agreed with the user by ear (Task 1), once and not twice; the status bar
  shows the part, and the line counted from the file's start
- [ ] Find, Replace, Replace All, Go to Line, `name:line` and search results work across the whole file, can be
  canceled, and say what they did
- [ ] parts can be edited; saving writes the whole file with every change, through a temporary file, and a canceled or
  failed save leaves the file as it was
- [ ] exiting, or a crash at any moment, loses no more than for a whole file; no change is ever lost, and no file is ever
  mixed from two versions, because the file changed on disk
- [ ] Undo goes back past a change of parts
- [ ] text from a marked place to the cursor can be copied, across parts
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
  `files-and-session.md` before any task; `search.md` before Tasks 13 and 14; `notifications.md`, `localization.md` and
  `testing.md` before any task with an interface.
- `docs/plans/completed/002-local-editor-core.md`, Tasks 11 and 13a: what large files cost, and how it was measured.

### How it works before this phase

➕ What Phase 3's last task built (`completed/004-navigation-and-search.md`, Task 12a), checked on 2026-12-24:

- The progress dialog is `OpeningDialog`, shown by `FileOpenings` and `FileOpening`, which work out the percentage; close it
  with `CloseAsync` before anything else is shown (`docs/architecture/files-and-session.md`). Its bar can go without a
  percentage. A scan that can tell how far it is needs only `Report`.
- The warning is `DocumentService.MayBeThisLargeAsync`, `DescribeCost` and `OpeningCost`, `FileLimit.UnaskedMegabytes`,
  `QuestionButtons.OpenLarge`, `DocumentService.ReloadLimitOf` with the "too large" half of
  `DiskChangeWatcher.TellOutdated`, and the restore's part for large files
  (`IsLargeAsync`, and what is about `large` in `MainWindow.RestoreAsync` and `WindowStarter`). These go with it.
- `IWorkspace.ReadFileAsync` tells its progress now.
- `TextFiller` puts a text into the editor in pieces, in its font from the start, at 80 to 100 ms a megabyte: what Task 1
  should measure the swap of parts with. Before it, a megabyte of Russian took over a minute.

- `IWorkspace` reads and writes whole files as one `byte[]` (`ReadFileAsync`, `WriteFileAsync`): no ranges, no
  streams, no progress. `LocalWorkspace` writes a temporary file beside the target, then replaces the target.
- `DocumentService` opens (`OpenAsync`, `ReadAsync`), restores, reloads and saves (`WriteNowAsync`, which writes
  `page.Editor.Value`). `TextFileDecoder` decides the encoding, line endings, lossiness and "binary" from the whole
  content.
- `EditorPage` holds a `TextChangeTracker` (a `TextRope`) and a `LineMap` of the control's text. `EditorPage.ShowText`
  empties the undo history and clears the modified flag, which is the control's own. RichEdit changes some characters it
  takes (U+2028, U+2029, U+FFFD): `DocumentService.KeepsShownText` finds that and marks the document `Lossy`.
- What takes the control's text for the whole document:
  - positions: `LineMap` and the status bar, `GoToLineDialog`, `CommandLineRouter.PositionOf`, `QuickOpenController.GoTo`,
    `SearchController.FindRange` and what Copy reads there, `FindReplaceController` (in `src/Stilion/Ui/`) and
    `TextSearcher`, Select All, `MainWindow.CaptureTab`
  - saving: `WriteNowAsync`, Save As, Reopen and Save with Encoding, Line Endings, `SaveTidier`, `AutoSaver`,
    `EditorPage.ApplyTidied`
  - the disk: `ContentFingerprint` (in the app), `DocumentService.ReadDiskStateAsync`, `FollowReturn`, `FollowDelete`,
    `FollowRename` and `MarkDeletedOnDisk` (which promises that the text stays open), `DiskChangeWatcher`,
    `EditorPage.ReloadText`
  - the session: hot exit's `BackupText`, `TabState`, `SessionService.Capture` and `RestoreAsync`
  - every place that sets `Editor.IsModified`
- `Document.IsLargeFile` turns coloring and Change Language off, from `editor.largeFileLimitMegabytes` ("Color files up
  to this size"). `FileLimit.MaximumMegabytes` limits what opens and what project search looks into.
- `UTF.Unknown` guesses a legacy code page from bytes, a stream or a file, not block by block.

### Decisions already made (do not revisit)

The user's, of 2026-12-24:

- **The three known ways combined.** Small files stay whole in memory. Large ones stay on disk, with only the changes
  kept, and the control shows one part. No control of our own: RichEdit reads well with JAWS and NVDA, and a new control
  would have to earn that from nothing. The document layer knows nothing of the control.
- **One setting, "Part size"**, replaces "Color files up to this size". Files up to it open whole and colored; larger
  ones open in parts of it, without coloring. 10 MB by default, if Task 1's measurement allows it.
- **Going over a part's edge happens by itself** with the arrow keys, and is said ("Part 3 of 50"); commands exist too.
- **Parts can be edited from the start**, and saving writes the whole file.
- **This phase comes before language servers.**

This plan's, to be changed only with the user:

- **A part ends at a line break**, the last one within the part size, so a line is never in two parts. **That line break
  belongs to the layer and isn't in the control**, but for the last part's: otherwise the control would show an empty
  line that isn't in the file, and what is typed there would run into the next part's first line. Only a line longer
  than the part size is cut, between two characters; the next part goes on with the same line, and columns count from the
  line's real start.
- **The file is scanned whole before its first part shows**, off the GUI thread: the encoding, the line endings,
  whether it's binary, where each part starts, its number of lines, its SHA-256 and the whole content's. The progress
  dialog shows it in percentages, since the size is known. A guess from the first part alone could be wrong about
  the encoding, and a wrong one damages a file when it's saved. One pass does for UTF-8 and files with a byte order
  mark; a legacy file takes a guess and a second pass that checks it.
- **A part is changed only by an edit**, judged against the text the control held once it was filled, never against the
  file's: RichEdit changes some characters by itself, and looking at a part must not change it. Each part has its own
  `Lossy` flag; saving asks only when a changed part has it, and unchanged parts keep their bytes.
- **A changed part is kept as text, an unchanged one is only a range of the file.** A changed part that isn't shown is a
  file in the backup folder. **Such a file is never written to again**: each change of a part makes a new file, and an
  old one is deleted only once a session file that doesn't name it was written, and no undo step needs it. So a crash
  finds a session whose files are all as it knew them.
- **Every range is checked against its part's SHA-256** before it's shown, and as it's copied by a save: size and time
  alone can miss a change. The file isn't locked while it's open; a copy refuses new writers while it runs.
- **When the content on disk changed, the old ranges are gone, and the document can never be saved over the new
  file.** Reload shows the new file and keeps the changed parts' text elsewhere. Leave Open keeps the changed parts to read
  and copy, says that the others are gone, and Save says why it can't. The stamp is never replaced without a new scan.
- **Changed parts kept elsewhere**: one opens as an untitled tab; more are kept as files in a folder that Stilion
  doesn't delete, with a notification that opens it. Fifty tabs would cost the memory this phase saves.
- **Saving is a list of pieces**: ranges to copy from the source file, and new bytes. `LocalWorkspace` writes them to the
  temporary file and replaces the target as now. Over a remote workspace (Phase 5) only the new bytes travel.
- **A save works on a snapshot.** Parts have versions; after the save, a part edited meanwhile stays changed, over its new
  range. `LargeDocument` belongs to the GUI thread, and background work gets snapshots.
- **A file in parts keeps two formats**: the one its ranges are read in, and the one chosen for saving. When they differ, a
  save goes through every part. Mixed line endings stay as they are in unchanged parts; a changed part is written with
  LF, and the message says so.
- **Undo goes back a visit at a time past a change of parts.** While a part is shown, Undo works as ever. When the control
  has nothing left to undo, Ctrl+Z goes back to the part changed last, puts back its text from before that visit,
  and says so. Replace All is one such step. Redo does the opposite.
- **Select All selects the part**, and says so. Copying across parts is done from a mark, which only files in parts have.
- **Find reads some text over a cut line's cut**, so words and anchors are right there. What spans two lines at a part's
  edge isn't found, and the README says so.
- **Tidying on save** (trailing spaces, the final line break) touches changed parts only, never the last line of a part
  that is cut inside a line, and the final line break only the last part.
- **A file in parts never saves itself**, whatever the auto save setting: each save writes the whole file. Hot exit keeps
  its changes, as for an untitled document, and the setting's description says so.
- **No language server and no coloring** for a file in parts, whatever the part's size.

## Development approach

- One task at a time; the validation commands pass before the next task starts.
- Code changes come with tests for the new and changed behavior, success and error paths. Engine code is tested on
  Windows and Linux. Interface changes add `AccessibilityInfo` checks and captured announcements.
- **Tests on damage come first.** A mistake here can ruin a large file. Each task that writes compares the whole result
  with an independent, simple way of making it (the same edits on one string in memory), on generated files with
  random edits from a fixed seed, in every encoding and line ending the app offers.
- **A file in parts can't be damaged halfway through this phase**: until Task 9 is done it is read-only (Task 7), so no
  commit in between can write one part over a whole file.
- Tests use a small part size (some kilobytes), so they stay fast. Files over 100 MB are generated only by the
  measurements, in the temporary folder, and deleted.
- A test that can't pass until a later task is written anyway, with `Skip = "Until Task N"`.
- A task that adds or changes a string translates it in every catalog in the same task.
- When scope changes, update this plan: new tasks get a "➕" prefix, blockers a "⚠️" prefix.

## Implementation steps

### Task 1: Hear a change of parts, and measure one

Whether this is pleasant to use is settled by ear, before anything is built on it.

#### Files
- Create: a trial outside the product (a scratch project, or a hidden option that this task takes out again)
- Modify: this plan

#### Steps
- [ ] a window with a RichEdit as `EditorPage` makes it, two texts of 10 MB, and Down and Up Arrow that swap them at the edge,
  in three versions: with no announcement, with "Part 2 of 2." alone, and with the part and the line
- [ ] measure the swap for parts of 2, 5, 10 and 20 MB, as `EditorPage.ShowText` does it (the control, the tracker, the line
  map, the font), and where the time goes; look for what can be done ahead or left out
- [ ] ⚠️ with the user: they listen with JAWS and NVDA, and braille, once they have agreed to a window on their desktop, and
  choose the version; if 10 MB takes over 500 ms, they choose a smaller default, a lower maximum or another target
- [ ] record the numbers and what was heard here and in the Decisions; the trial isn't kept in the product

### Task 2: Read ranges of a file, and write a file from pieces

#### Files
- Modify: `src/Stilion.Engine/Workspaces/IWorkspace.cs`, `LocalWorkspace.cs`, `WorkspaceError.cs`, the tests' workspaces, and
  the app's sentences for errors (`DocumentService.OpenFailureMessage`, `SaveFailureMessage`)
- Create: `src/Stilion.Engine/Workspaces/FilePiece.cs`, `FileStamp.cs`, `WrittenFile.cs`
- Create: `tests/Stilion.Engine.Tests/Workspaces/LocalWorkspaceRangeTests.cs`, `LocalWorkspacePiecesTests.cs`

#### Steps
- [ ] `ReadRangeAsync(path, long offset, int length, FileStamp? expected, token)`: the bytes, fewer at the end of the
  file; `WorkspaceError.Changed` (new) when size or time aren't the expected stamp's, checked on the handle that reads
- [ ] `WritePiecesAsync(path, IAsyncEnumerable<FilePiece> pieces, long length, SourceFile? source, progress, token)`: a
  piece is a range of the source, which may be another file than the target (Save As), with the SHA-256 it must have, or
  new bytes, asked for one at a time. It shares the temporary file, checks, retries and replacing with `WriteFileAsync`,
  and returns the new stamp and SHA-256
- [ ] the source is opened so that nobody else can start writing it during the copy; a piece with another SHA-256 stops the
  save with `Changed` before the target is replaced
- [ ] too little room on the disk is said before writing (`WorkspaceError.DiskFull`, new); both errors get their
  sentence in the app, in every catalog
- [ ] tests: ranges at the start, middle, end and past it, and over 4 GB on a sparse file where the file system has them;
  copying from the file being replaced and from another; the stamp returned is the one the file then has
- [ ] tests: canceling and failing at each step leave the target as it was and no temporary file; a source changed with its
  size and time put back is refused; symbolic links and permissions as with a whole write
- [ ] validation commands pass, on Linux too

### Task 3: Scan a file into parts

#### Files
- Create: `src/Stilion.Engine/LargeFiles/FileScanner.cs`, `FileScan.cs`, `PartRange.cs`
- Modify: `src/Stilion.Engine/Text/TextFileDecoder.cs`
- Create: `tests/Stilion.Engine.Tests/LargeFiles/FileScannerTests.cs`

#### Steps
- [ ] `FileScanner.ScanAsync(workspace, path, partSize, codePage?, progress, token)` gives a `FileScan`: the stamp, the format,
  the problems (invalid UTF-8, mixed line endings, binary), the SHA-256, and the parts (byte offset and length, the
  line break that ends it, first line and number of lines as `long`, whether it starts inside a line, its SHA-256)
- [ ] the same answers as `TextFileDecoder.Decode` for the whole content: move its rules into something both use, fed block
  by block. A legacy file takes `UTF.Unknown`'s guess from a stream, then a second pass that finds what the code page
  can't hold; measure the guess on 500 MB and bound what it reads if it's slow
- [ ] parts end at line breaks in the file's encoding, UTF-16 included; a longer line is cut between characters, never
  inside one, nor between the halves of a surrogate pair or of CRLF
- [ ] tests: for each encoding and line ending the app offers, the parts and their line breaks joined give the file, byte
  for byte; the scan agrees with `Decode` over random texts and block sizes; an empty file, no line break, no last
  line break, a line longer than several parts
- [ ] tests: canceling; a file that changes while it's scanned
- [ ] validation commands pass, on Linux too

### Task 4: The document layer: parts, changes and their files

#### Files
- Create: `src/Stilion.Engine/LargeFiles/LargeDocument.cs`, `LargeDocumentSnapshot.cs`, `DocumentPart.cs`, `PartStore.cs`
- Create: `tests/Stilion.Engine.Tests/LargeFiles/LargeDocumentTests.cs`, `PartStoreTests.cs`

#### Steps
- [ ] `LargeDocument`: made from a `FileScan`; reads a part's text (from the file, checked, or from its own file when
  changed), takes a changed text back, keeps the line numbers after it right, splits a part grown past twice the
  part size, joins the lines at an edge, and has a version of its own that says whether anything is unsaved
- [ ] maps a line and column of the file to a part and a position in it, and back; past the last line it gives the last
- [ ] `PartStore` writes each changed part to a new file, through a temporary one, and deletes nothing by itself: it says
  which files are no longer needed. The Engine gets its own safe way of writing, as `SafeFileWriter` is the app's
- [ ] a snapshot can be read from other threads while the document goes on changing
- [ ] tests: random edits over random parts, joins and splits compared with the same edits on one string; line mapping
  after them; a part put back to its first text counts as unchanged
- [ ] tests: a part's file that is missing or damaged is reported, never taken for an empty part; no file is ever written twice
- [ ] validation commands pass, on Linux too

### Task 5: Save a document in parts

#### Files
- Create: `src/Stilion.Engine/LargeFiles/LargeDocumentWriter.cs`
- Modify: `src/Stilion.Engine/EditorConfig/SaveTidier.cs`
- Create: `tests/Stilion.Engine.Tests/LargeFiles/LargeDocumentWriterTests.cs`

#### Steps
- [ ] saves a snapshot as pieces: unchanged neighbors joined into one range, changed parts encoded, the byte order mark kept.
  Afterwards the parts are ranges of the new file, with their SHA-256 and a new stamp, without another scan; a part
  edited since the snapshot stays changed
- [ ] another encoding or line ending goes through every part, one at a time, and reports the characters it can't hold before
  anything is written
- [ ] tidying as the Decisions say
- [ ] tests: the saved file equals the reference string encoded whole, for random edits in every format, mixed line endings
  included; saving twice; edits between the snapshot and the end
- [ ] tests: a save canceled or failing at each step leaves the file and the changes as they were; a cut line's spaces stay
- [ ] validation commands pass, on Linux too

### Task 6: The Part size setting

#### Files
- Modify: `src/Stilion/Services/Configuration/EditorSettings.cs`, `src/Stilion/Services/SettingsService.cs`,
  `src/Stilion/Ui/SettingsPages/EditorSettingsPage.cs`, `src/Stilion/Documents/DocumentService.cs`, and their tests

#### Steps
- [ ] `editor.partSizeMegabytes` in place of `largeFileLimitMegabytes`, with the default and the maximum Task 1 settled; the
  label says what it does in few words, such as "&Part size for large files, in megabytes, 1 to {0}:"; an old
  value isn't carried over, since its meaning differs and nothing is distributed yet
- [ ] until Task 7, a file over it opens whole and uncolored, as over the old limit
- [ ] tests: loading, saving, values out of range, the messages, MSAA name of the field; a file of the default size opened
  whole and colored
- [ ] validation commands pass

### Task 7: Open large files in parts, to read

#### Files
- Modify: `src/Stilion/Documents/DocumentService.cs`, `Document.cs`, `src/Stilion/Ui/EditorPage.cs`, `src/Stilion/Ui/MainWindow.cs`,
  `StatusBarField.cs`, `src/Stilion/Ui/Commands/CommandId.cs`, `src/Stilion.Engine/Utils/Constants/FileLimit.cs`
- Create: `src/Stilion/Documents/PartPager.cs`, `tests/Stilion.Tests/Documents/PartPagerTests.cs`

#### Steps
- [ ] a file over the part size is scanned with Phase 3's progress dialog and its Cancel, then shows its first part; the
  warning and the 100 MB limit go
- [ ] `PartPager` fills the control with a part, silently, places the caret, and keeps the text the control held then, for
  the Decisions' "changed" and `Lossy`
- [ ] Go menu: Next Part, Previous Part and Go to Part, with free shortcuts and letters in every language, disabled for a
  file that isn't in parts, and in the command palette; one announcement, as Task 1 settled
- [ ] the status bar's position counts the file's lines, its field is wide enough for them, and a new field shows "Part 3 of
  50"
- [ ] **the guard**: a file in parts is read-only until Task 9; Save, Save As, Save with Encoding, Line Endings and auto save
  refuse it in a sentence, it gets no backup, and the session keeps only its path. A test holds each
- [ ] tests: opening over and under the size, in each encoding; binary files, invalid UTF-8 and mixed line endings; canceling
  leaves no tab; what is said, once; silence on MSAA and UI Automation
- [ ] validation commands pass

### Task 8: Edit parts and save them

#### Files
- Modify: `src/Stilion/Documents/DocumentService.cs`, `PartPager.cs`, `AutoSaver.cs`, `src/Stilion/Ui/EditorPage.cs`, and their
  tests

#### Steps
- [ ] behind the guard, which tests lift: the editor takes edits, a part's changes go to the document before another shows,
  and the modified flag comes from the document, wherever `Editor.IsModified` is read or set now
- [ ] Save, Save As, Save All, Save with Encoding, Reopen with Encoding and Line Endings, with the progress dialog over a
  second; the caret and the part stay; typing goes on during a save and isn't lost
- [ ] a file in parts never saves itself, and the auto save setting's description says so
- [ ] tests: each command, compared with the reference string; edits in several parts and during a save; `Lossy` asked of
  changed parts alone; a part only looked at stays unchanged, with U+2028, U+2029 and U+FFFD in it; closing asks
- [ ] validation commands pass

### Task 9: Hot exit and the session, and the guard goes

#### Files
- Modify: `src/Stilion/Services/SessionService.cs` and its state records, `src/Stilion/Documents/DocumentService.cs`,
  `src/Stilion/Ui/MainWindow.cs`, and their tests

#### Steps
- [ ] the session keeps the stamp and SHA-256, both formats, the parts with their SHA-256, the changed parts' files and
  `Lossy` flags, the part shown and the caret; leaving a changed part asks for a session to be written
- [ ] before a save, the session is written with the SHA-256 the file will have, so that the next start after a crash
  knows its own save from someone else's change
- [ ] a part's file is deleted only once a session file that doesn't name it was written, and never one that couldn't be read
- [ ] at the next start, a file with the same stamp opens without a scan, each part checked as it's shown; otherwise it's
  scanned, and if its content changed, the changed parts are kept as the Decisions say. Restoring doesn't hold back the
  window or the other tabs, and "it isn't there anymore" is never said of a file that's there
- [ ] tests: exit and start with changes in several parts; the file changed, gone or unreadable in between; a crash after
  each of: a part written, a part split, the file replaced, the session written, old files deleted
- [ ] the guard goes, with its tests turned into tests of what works now
- [ ] validation commands pass

### Task 10: Changes on disk, deleting and renaming

#### Files
- Modify: `src/Stilion/Documents/DiskChangeWatcher.cs`, `DocumentService.cs`, `src/Stilion/Services/SessionService.cs`, and
  their tests

#### Steps
- [ ] a change is looked at by its stamp first, by a scan only when that differs; the same content is silent
- [ ] changed content reloads silently when nothing is edited, at the same line; when something is, it asks with Reload and
  Leave Open, as the Decisions say
- [ ] a file deleted or shortened never gives wrong text: parts not read yet are said to be gone, and
  `MarkDeletedOnDisk`'s sentence is true for a file in parts; deleting it from the explorer while it has changes warns
  that it can't be saved again whole
- [ ] renaming, and Save As, make the document read from the new path
- [ ] tests: Leave Open, then Save, Save All and closing; the file changed again and again; changed with the same size and
  time; the words and choices of each question; what is said
- [ ] validation commands pass

### Task 11: Go over a part's edge

#### Files
- Modify: `src/Stilion/Ui/EditorPage.cs`, `src/Stilion/Documents/PartPager.cs`
- Create: `tests/Stilion.Tests/Ui/PartNavigationTests.cs`, `tests/Stilion.Tests/Accessibility/PartSilenceTests.cs`

#### Steps
- [ ] Down, Page Down, Right and Ctrl+Right at a part's end go to the next part, Up, Page Up, Left and Ctrl+Left at its start
  to the one before, keeping the column as the control does; with word wrap on, the edge is the last display line. With
  Shift they stop at the edge and say "End of part 3." once
- [ ] Ctrl+Home and Ctrl+End go to the file's start and end
- [ ] Delete at a part's end and Backspace at its start join the two lines, through the document
- [ ] holding Down doesn't skip a part or pile up loads; the next part is read ahead in the background, a snapshot at a time
- [ ] tests: each key at each edge, first and last parts, word wrap, a cut line; typing, Enter, Delete and Backspace at
  both edges, compared with one string; the announcements, silence
- [ ] validation commands pass

### Task 12: Undo past a change of parts

#### Files
- Create: `src/Stilion.Engine/LargeFiles/PartHistory.cs`, `PartStep.cs` and their tests
- Modify: `src/Stilion/Ui/EditorPage.cs`, `src/Stilion/Documents/PartPager.cs`, and their tests

#### Steps
- [ ] `PartHistory`: a bounded list of steps, each naming the parts' files before and after a visit that changed something;
  a new change drops what could be redone
- [ ] Undo with nothing left in the control goes to the last changed part, puts back its text from before the visit, and
  says "Undid the changes to part 3."; Redo the opposite. With no step left: "Nothing to undo."
- [ ] splits, joins and a save in between keep the steps right; the steps aren't kept in the session
- [ ] tests: random edits, visits, undos and redos compared with one string and its history; the files a step needs aren't
  deleted; the words
- [ ] validation commands pass

### Task 13: Go to Line, search results and Quick Open in the whole file

#### Files
- Modify: `src/Stilion/Ui/Dialogs/GoToLineDialog.cs`, `src/Stilion/Services/CommandLineRouter.cs`,
  `src/Stilion/Search/SearchController.cs`, `QuickOpenController.cs`,
  `src/Stilion.Engine/Search/RipgrepArguments.cs`, `RipgrepLineReader.cs`, and their tests

#### Steps
- [ ] Go to Line takes the file's lines, up to the file's last; `name:line` and Quick Open's `:line` too
- [ ] opening a search result goes to its part and selects the match; F4 over parts of one file speaks as in one text; copying
  a result reads its line by range, never the whole file
- [ ] project search looks into files of any size: `--max-filesize` goes. One enormous line can't exhaust the memory: over a
  limit, the result keeps its file and line number without the text if they can be had, or else the pane shows and says
  "Some lines were too long to search."
- [ ] tests: lines in the first, a middle and the last part, after unsaved changes that move lines; a match in a cut line; a
  message over the limit
- [ ] validation commands pass

### Task 14: Find and Replace in the whole file

#### Files
- Create: `src/Stilion.Engine/LargeFiles/LargeDocumentSearcher.cs`
- Modify: `src/Stilion.Engine/Text/TextSearcher.cs` (a search that doesn't wrap), `src/Stilion/Ui/FindReplaceController.cs`,
  `src/Stilion/Ui/Dialogs/FindDialog.cs`
- Create: `tests/Stilion.Engine.Tests/LargeFiles/LargeDocumentSearcherTests.cs`

#### Steps
- [ ] Find Next and Previous look in the shown part first, then in a snapshot of the others off the GUI thread, by
  `TextSearcher`'s own rules, wrapping once around the file; over a second a progress dialog shows, and Escape stops it
- [ ] at a cut line's cut, some text of the neighbor is read on both sides, so that `^`, `$` and `\b` are right and a match
  over the cut is found
- [ ] Replace works on the shown match. Replace All goes over every part off the GUI thread, says how many it replaced, and is
  one step for Undo; canceled, or stopped by a pattern that takes too long, it changes nothing
- [ ] tests: the matches equal those of one string, but for ones over a line break at a part's edge; wrapping and its words;
  canceling; Replace All over many parts, then Undo, then saving; an edit in the shown part before Find
- [ ] validation commands pass

### Task 15: Copy from a mark

#### Files
- Modify: `src/Stilion/Ui/MainWindow.cs`, `src/Stilion/Ui/EditorPage.cs`, `src/Stilion/Ui/Commands/CommandId.cs`
- Create: `src/Stilion.Engine/LargeFiles/PartMark.cs` and its tests

#### Steps
- [ ] Edit menu, for files in parts: Set Mark, and Copy from Mark, which copies from the mark to the caret in either
  direction, across parts, as plain text. Each says what it did ("Mark set at line 12.", "Copied 5,300 lines.")
- [ ] the mark moves with edits before it, and is gone when its text is
- [ ] over 100 MB, it asks before filling the clipboard; the text goes through `SystemClipboard`
- [ ] Select All in a file in parts says "Part 3 selected."
- [ ] tests: both directions, one part and several, edits between, no mark set, the clipboard held by another program
- [ ] validation commands pass

### Task 16: Measure large files

#### Files
- Create: `src/Stilion/Measuring/LargeFileMeasurer.cs`, `LargeFileMeasurements.cs`, `SampleDump.cs`
- Modify: `scripts/Measure-Performance.ps1`, `src/Stilion/StartupOptions.cs`, `src/Stilion/Program.cs`, and the document
  that holds the measurements
- Create: `tests/Stilion.Tests/Measuring/LargeFileMeasurerTests.cs`

#### Steps
- [ ] `--measure-large-files --out <file>`: a generated SQL dump of 500 MB with long INSERT lines; times to the first part,
  over a part's edge, Go to Line at the end, Find of a word near the end, one changed part saved; the process's peak
  memory; the same for a legacy encoding, to the first part
- [ ] it checks for room on the disk before it starts, and deletes the file whatever happens; the script runs it only when
  asked (`-LargeFiles`), since it takes long and writes gigabytes
- [ ] tests: a short run on a small file writes every field
- [ ] ⚠️ run it with JAWS running, once the user has agreed, and record the numbers beside the targets
- [ ] validation commands pass

### Task 17: Update documentation

#### Steps
- [ ] README: large files, the Part size setting, the keys and commands, what Select All, Undo, Find and auto save do in a
  file in parts; `CHANGELOG.md`, `[Unreleased]`
- [ ] `docs/architecture/large-files.md`, new and listed in CLAUDE.md: the document layer, the scan, pieces, the parts'
  files, and what must never happen to a file; what `editor.md`, `files-and-session.md` and `search.md` say otherwise is
  corrected
- [ ] the later plans: `005-language-servers.md` (a file in parts gets no server), `006-agent-and-wsl.md` (`fs/readRange` and
  `fs/writePieces`, and the scan run by the agent beside the file), `008-release.md` (the manual)
- [ ] Phase 3a ticked in `docs/plans/000-master-plan.md`, and its lines on the large-file limit corrected
- [ ] validation commands pass

## Technical details

### Opening

1. `DocumentService` asks the file's size. Up to the part size, everything is as before.
2. `FileScanner` reads the file in blocks of about 1 MB, off the GUI thread, and reports the bytes read.
3. `LargeDocument` is made from the scan; `PartPager` shows part 1.
4. The next part is read ahead.

### Leaving a part

1. If the user edited the part since it was shown, its text goes to `LargeDocument`, which writes it to a new file.
2. The parts after it get their new first lines, and a session is asked for.
3. The new part's text, without the line break that ends it, goes into the control in one step; the caret is placed, the
   change tracker and `LineMap` start anew, and what Task 1 settled is said.

### Saving

1. The shown part's changes are taken back, and a snapshot is made.
2. The session is written with the SHA-256 the file will have. (It's known only by reading everything once; if that costs
   too much, the session names the temporary file's content instead. Task 9 decides by measuring.)
3. Pieces: neighbors that are unchanged become one range; changed parts become encoded bytes, read one at a time.
4. `WritePiecesAsync` writes the temporary file, checks each range's SHA-256 as it copies, then replaces the file.
5. Parts whose version is the snapshot's become ranges of the new file. The old files of parts go by Task 9's rule.

## Post-completion

- **By the user, with JAWS and NVDA**: read a real SQL dump over a part's edge with the arrow keys and Page Down; what
  Say All does at a part's end; braille at the edge; Find to a far match; edit in two parts, undo over the edge, save,
  and compare.
- Say All stops at a part's end, because it reads what the control holds. If that proves a burden, think of a
  command that goes on reading.
