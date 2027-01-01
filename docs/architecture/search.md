# Search, Quick Open and the command palette

Part of the repository's conventions: `CLAUDE.md` holds the rules that apply everywhere and the index of
these files.

Three ways to find things: the search page of the panel (Ctrl+Shift+F), Quick Open (Ctrl+P) and the command palette
(Ctrl+Shift+P). The first two go through `IWorkspace` (`SearchAsync`, `ListFilesAsync`), and ripgrep does the work on the
workspace's machine.

## ripgrep

`src/Stilion.Engine/Search` runs it, a process for each search or list: `RipgrepSearcher` through `RipgrepRunner`.

- **Where it's found** (`RipgrepLocator`): the path in `STILION_RG`, then beside `stilion.exe`, where the installer puts
  `rg.exe`, then the copy downloaded on request, then `artifacts/tools/ripgrep/<platform>/` in a folder above the program,
  then `PATH`. Never in an `artifacts` folder in the root of a drive, where any user of the computer may put a file, nor in
  a folder of `PATH` that isn't a full path, which depends on the current folder. It looks again at each search.
- **Tests and development** use `./scripts/Get-Ripgrep.ps1`, run once and again when the pinned version moves. A test that
  needs ripgrep takes it from its project's `TestRipgrep`, which finds that copy alone; it fails without it, naming that
  script, and never skips.
- **`RipgrepArguments` has the options, and the reason for each.** The ones easily broken:
  - `--no-config`, or the user's own ripgrep settings would change the search.
  - `.` as the folder: with none, ripgrep may read its standard input, and wait for ever.
  - `--crlf`, or `$` finds nothing at the end of a CRLF line.
  - No `--max-columns`: ripgrep 16.0.0 ignores it with `--json`, so `RipgrepJsonParser` cuts the preview.
  - `--max-filesize`, the largest size the editor opens (`FileLimit.MaximumMegabytes`), those it asks about first included, for a
    search alone: Quick Open lists larger files, and the editor says why one doesn't open.
- **One line may have millions of matches**, as minified files do, in one JSON message far larger than the file.
  `RipgrepLineReader` never holds more of them than the 20,000 a search gives.
- **ripgrep reads UTF-8, and UTF-16 with a byte order mark.** In a file with a legacy encoding it finds ASCII text alone,
  and in UTF-16 without the mark nothing, though the editor opens both. Only the README says so: `--encoding` is for all the
  files of a search, so finding the rest would take a second one.
- **`.gitignore` counts in every folder**, in a Git repository or not, so a search, Quick Open and the explorer, which reads
  it itself (`IgnoreRules`), show the same files: `LocalWorkspaceSearchTests` compare them. Outside a repository, only the
  files of the open folder and of those in it count: `--no-require-git` alone would have ripgrep take those of every folder
  above too, such as one in the user's own folder, and git's for the user. So `--no-ignore-parent` and `--no-ignore-global`
  go with it, and a `.ignore` above the folder doesn't count there either. In a repository none of the three is given: with
  the first one, ripgrep wouldn't stop at the repository's top. All leave out what the exclude settings say, and take
  hidden files in; a search never looks into `.git`, whatever the settings say.
- **The exclude settings are git patterns, a `!` one taking back what those before it exclude** (`SearchExcludes`). ripgrep
  has nothing like it, so it gets only the patterns after the last `!`, and the files it finds are held to all of them. It
  then looks into the folders the first ones exclude too, which takes longer.
- **Include patterns never go through `--glob`**, which would bring back what `.gitignore` hides. `SearchIncludes` makes
  a file type of them, and checks the paths of those with a folder in them itself. One that isn't valid, such as `[z-a]`,
  goes to ripgrep as it was typed, which says what's wrong with it: it matches nothing here, so the search would only seem
  to have no results.
- An exclude of the settings that ripgrep can't read is left out and logged, as the explorer does. A bad pattern or
  regular expression of the user's own stops the search (`SearchException`), and ripgrep's reason is shown after a
  sentence of Stilion's.
- **Lines and columns are the editor's**: `RipgrepJsonParser` turns byte offsets into UTF-16 columns, and counts a `\r`
  alone as a line's end, as the editor does. ripgrep reads the file on disk, so the text may have changed: a match is taken
  to the nearest place there is (`SearchController.FindRange`).
- A search stops at 20,000 results. Canceling, or leaving the results before their end, kills the process.

## The tools list

`src/Stilion/Tools/tools.json` pins each tool Stilion or its build downloads: the version, and the address, size and
SHA-256 of each platform's archive. `scripts/Tools.psm1` explains its fields. `stilion.exe` embeds it, and
`Get-Ripgrep.ps1` and CI read it, so a version is never written anywhere else, but for `THIRD-PARTY-NOTICES.md`.

- `./scripts/Update-Tools.ps1` moves a tool to its latest stable release. The `tool-updates.yml` workflow runs it every
  week and opens a pull request for each tool that moved; it never merges. "Allow GitHub Actions to create and approve pull
  requests" has to be on in the repository's settings (Actions, General), or it fails once a tool moves. CI runs on that pull
  request once someone with write access presses "Approve workflows to run". Closing it refuses that version;
  `heldBack`, with the reason, keeps a tool where it is.
- When ripgrep moves, `THIRD-PARTY-NOTICES.md` gets the new version, and the libraries of its `Cargo.lock`, on that same
  pull request: a test fails until it names that version. The Engine's tests search again with the new version and compare it
  with the outputs recorded in `Search/Samples`.

## Downloading a tool

`ToolDownloader` puts one in `tools\<tool>\<version>` (`AppFolders.GetToolFolder`), never beside `stilion.exe`.

- **Only the user's own action downloads one**, over HTTPS, at the version `tools.json` pins. Nothing of an archive is
  extracted before its size and SHA-256 were checked.
- It's made in a temporary folder beside its place and renamed, so half a tool is never found and two copies of Stilion
  don't meet; then the tool's other versions go, except one in use.
- Every window shares one `RipgrepController`. A search or a list of files that ends in `WorkspaceError.ToolMissing` calls
  its `TellMissing`, which posts the notification with the download, and one that worked calls `NoteFound`. `TellMissing` always
  says something, so announce nothing beside it.

## The search page

`SearchPane` has the fields, `SearchResultTree` the results and their tree, and `SearchController` runs the search and says
how it ended, once. It's a page of the panel; `notifications.md` has the rules for those.

- **Results never move the focus or the selection.** Filling the tree is silent, wherever the focus is, and the item the
  user is on stays in sight as others come above it. `SearchResultsSilenceTests` listen on MSAA and UI Automation.
- **Files are in the order of their paths, as the explorer sorts** (`SearchResultNode.Compare`), which F4 follows. ripgrep
  finds them in any order, several at a time, so each goes into its place as it comes. Not with ripgrep's `--sort`, which
  makes it search on one thread.
- **A match's item has the line's text first, then its place**: "var red = 1;, line 12, column 5" (`SearchResultTree.TextOf`,
  the user's decision). A user who goes down the results hears what differs at once, and typing letters finds a line by its
  text. What is announced of a match stays "Line 12: var red = 1;" (`Sentences.DescribeLine`).
  MSAA gives a screen reader the first 255 characters of an item, so a long line loses its end rather than the place.
- **Take the selection off before emptying a tree** (`TreeCtrl.Unselect`). As the selected item goes, wxWidgets selects its
  neighbors one after the other, which a screen reader reads, and `DeleteAllItems` gives the tree the focus, wherever that
  was (wxWidgets/wxWidgets#15556).
- A new name of the item the user is on is read at once, so a file's new count waits until they leave it, and so does the
  number on the item for the rest of its matches (below).
- **The first match comes at once**, often alone, and the others in batches (`SearchBatcher`), so a file's count may grow.
- **Every item costs the user of a screen reader time**: JAWS hears of each one made or removed, about 0.34 ms and 0.19 ms
  of the GUI thread's, however that's done, `DeleteAllItems` and destroying the tree included. 20,000 items made the window
  freeze for four seconds as they went. So:
  - A file's matches get their items only as the file is opened, or as one is needed (`SearchResultTree.GetItem`): read
    `SearchResultNode.Item` only where it's sure to be there.
  - What is left goes in turns limited by time (`TurnRunner`, 15 ms), never by a number of items, with keys in between. Each
    batch is shown before the next is asked for.
  - With more than a few items, clearing puts an empty tree in the place of the old one, which is emptied out of sight. So
    `SearchPane.Tree` may be another one after a search: never keep it, and give it its handlers in
    `SearchResultTree.MakeTree`.
  - JAWS also asks about every item beside the one the user comes to, at each key, to say which of how many it is: about four
    `TVM_GETNEXTITEM` for each. A key kept the window for 0.1 to 0.16 s with 50 to 2,000 items side by side, 0.32 s with 5,000
    and 1.6 s with 20,000. So a file shows 1,000 of its matches at a time (`SearchResultTree.ShownAtOnce`).
    `PositionListener` asks the same in a test, which counts the questions. Files aren't limited: a search that finds 5,000 of
    them costs about 0.3 s a key among them, and more with more. That is known, and left so.
  - `SearchResultTreeTests` run with a `SlowListener`, which takes as long as JAWS over each item. Without one, what is slow
    for the user is quick in a test.
- **The item for the rest** of a file's matches ("Show 1,000 more results, 19,000 left", `SearchResultNode.Rest`) is the last
  under the file, and there only while some aren't shown. The file's own count, how the search ended, F4 and the checks for
  unsaved changes are always about all of them.
  - Enter or a double click on it puts as many more in, and takes the user to the first new line, which the screen reader reads
    by itself, before the item's number changes or the item goes. Right Arrow does nothing there, as on a line: nothing is
    under it. Copy has nothing to copy, and says that no result is selected.
  - A match past those shown that F4 went to gets its item alone, in its place by line, after the thousand and before the item
    for the rest, which counts it no more. Those between come with the thousands. So the tree has one item more for
    each such F4, rather than all the matches up to there. F4 from the item for the rest goes to the first match that isn't
    shown, and Shift+F4 to the one before that.
  - It never goes while it's selected, since wxWidgets would select a neighbor: it waits until the user leaves it.
- **A search starts by itself as the user types** (`files.searchAsYouType`, on unless they turn it off), half a second after
  the last change of a field or a check box, from two characters on. What they hear while typing comes first:
  - Nothing of a search is said once what it was for is no longer what the page asks for: neither its end, nor its number so
    far, nor a failure (`SearchController.CanSay`). Its end is said if they come back to the same. With the setting off, what
    they asked for is always said.
  - What may only be unfinished, a regular expression or a pattern, is shown, and said when Enter or the button asks. A
    failure, as with ripgrep missing, is told once.
  - No search comes twice for the same: Enter takes over the one under way, and typing something and taking it back starts
    none once the page has the results. Enter after the end searches again, since the files may have changed. A search
    that was stopped or failed left none, or not all, so the same text typed again, or the same selection with
    Ctrl+Shift+F, starts another (`SearchController.last` is only ever a search that ended well).
  - Only what the user changes counts (`SearchPane.FieldsChanged`), and the selection Ctrl+Shift+F puts in the field, never
    what the session brings back. So give a field its text with `ChangeValue`, which tells of no change.
- **How a search goes on** is `SearchProgress`'s. The line above the results counts them from the start. From the first
  second on, a bar moves beside it and the Search button is Stop, which has a letter of its own: a quick search changes
  neither, so the button never says two new names to a user who pressed it. The bar has no numbers, for nobody knows how
  much is left, and tells of no value while it shows. So the number is said, in one short sentence after three seconds and
  then at most every ten, only when it changed and only while Stilion is in use.
- Another search, another folder, Stop, hiding the panel and closing the window stop the search under way. Hiding the panel says
  so, since the page that shows it is hidden too.
- **An empty field clears the search** (`SearchController.Clear`), as if there had been none: the search under way stops, and
  the results, the line above them and what is said beside the field go (the user's decision).
  - When searches start as the user types, that comes after the pause in typing, and "Search cleared." is said once, only if
    the page showed something of a search. Enter in the empty field does it at once, with the setting on or off, and says
    only "Type what to search for."
  - Hiding the panel, or Stop, before the pause is over clears at once (`SearchController.Leave`), since the pause ends with it.
    One announcement says all of it: "The panel is hidden. Search cleared."
  - The focus stays where it is. A user who has gone to the tree by then hears the same sentence, and is in the empty tree.
  - A match asked for since the last change of a field still opens once its file is read, though its result has gone; one
    asked for before that doesn't (`openingsAsTyped`).
- With a single character left, on its way to another text, a pause in typing only stops the search under way, whoever asked
  for it. The page shows that it was stopped, and nothing says so. The results of a search that had ended stay.
- **A stopped search leaves what the tree shows**, and no item comes after (`SearchResultTree.DropComing`). Files of the last
  batch without an item yet, 200 at most, go out of `Files` too, so F4 and the counts agree with the tree. A match being
  opened gets its file's item first (`SearchController.OpenAsync`), so its file stays.
- Edit's commands work on the field with the focus, and on nothing from the tree, a check box or the button
  (`MainWindow.EditedText`): a match opened from the tree is the editor's selection, which Ctrl+X there would cut unseen.
  Copy alone works in the tree (`SearchController.CopyAsync`), and says what it copied: a match's whole line, a file's full
  path. The line is the preview the tree already holds, unless that isn't exact (`SearchMatch.IsPreviewExact`), as it is cut
  at 250 characters or the file is in a legacy encoding. Then the line is read from the file's tab, or else from the disk, and
  taken only if it still has what the preview shows (`SearchMatch.IsOn`), so no long line is ever kept.
  Reading takes time, so the line isn't put over anything copied meanwhile, in Stilion or elsewhere
  (`SystemClipboard.ChangeNumber`).
- Commas come between patterns, but for those in braces (`*.{cs,ts}`). In a local folder, `\` is taken for `/`
  (`SearchPatterns`).
- **Opening a match** (Enter in the tree, F4 and Shift+F4 from anywhere) goes through `MainWindow.OpenFileAsync`, as every
  file does. The screen reader reads the editor as the focus comes to it, or to another tab. In the editor that has the
  focus already only the selection changes, so the match's line is announced, by Find Next's own code and words
  (`FindReplaceController.AnnounceMatch`), after "Wrapped to the first result." in the same announcement.
  `IsMatchAnnouncedFromEditor` turns both off.
- **Never select an item of a tree that hasn't the focus** when that must be silent: Windows' tree raises
  `EVENT_OBJECT_FOCUS` for the item it selects, wherever the focus is, even in an invisible or frozen tree. `SearchResultTree.Select`
  highlights the match (`SetItemDropHighlight`, which raises nothing) and selects it once the tree has the focus.
- A file still being read when the user goes on to another match, file, line, search or tab doesn't open over it (`isWanted`
  of `DocumentService.OpenAsync`). The tab may be the same one all along, so whatever takes the user to a place they chose, a
  new command too, calls `MainWindow.NotePlaceChosen` before the caret moves.
- The page says when a file in the results is open with unsaved changes (`SearchController.ShowNote`), since the search
  read it on disk; it's said with how the search ended, when it's so already then.

## Filter-and-list dialogs

`FilterListDialog` is a filter box over a list. Every dialog of that kind derives from it, so they all have the same keys:
Quick Open, the command palette and Change Language.

- The focus starts in the box, and the first match is selected. Down, or Tab, goes into the list, where the screen reader
  reads the items by itself; a character typed there, or Backspace, goes back to the box with it. Enter in either chooses
  the selected item, and Escape cancels.
- **Nothing is announced for an item, nor for each key.** How many match is said once typing pauses. With nothing listed,
  Down stays in the box and Tab goes into an empty list, of which a screen reader reads the name alone, so each says that
  nothing matches.
- **The first match is selected silently.** Windows' list box raises `EVENT_OBJECT_FOCUS` for a row selected from code,
  wherever the focus is, unless the list is hidden: `SelectRow` takes `WS_VISIBLE` off its style meanwhile.
  `FilterListSilenceTests` listen.
- The list has the first 1,000 matches. More than 2,000 items are filtered away from the GUI thread, so `FindMatches`
  reads nothing of the dialog's.
- Items that come later (`SetItems`) are silent, and change nothing above the row of a user who is in the list. The list
  given must not change after.
- A character outside the BMP, such as an emoji, can't be typed from the list, only in the box: WxKit gives half of it
  (trypsynth/wxkit#71).
- `FuzzyMatcher`, in the Engine, finds and ranks: the letters in order, better at the start of a word or a folder and in a
  file's name. `FilterListItem.SearchedText` is what it looks in, and has no right-to-left mark in it.
- A dialog of names or code is left to right (`isLeftToRight`); the command palette, whose names are translated, isn't.

## Quick Open

- **Its files** (`QuickOpenController`, `ProjectFileList`) are those ripgrep lists (`ListFilesAsync`), so they agree
  with what a search finds, but for those too large for one. Never add a file to the list, or take one off, for a change the watch tells of: only ripgrep
  knows what its ignore rules hide. It lists them again, in the background, each time Quick Open opens and, while that
  is open, half a second after a batch of changes; the old list stays until the new one is whole. So an overflowed
  watch, a renamed folder and a changed `.gitignore` need nothing of their own, and a build costs nothing while Quick Open
  is closed. Another folder and other excludes empty the list at once.
- First come the files opened lately: the open ones, wherever they are and ignored or not, since choosing one only goes to
  its tab, then those of Open Recent, the current file last. With a folder open, only its own recent files are there,
  never another folder's, and only those ripgrep lists. When it can't list any, those still on the disk are there, and the
  user hears why the others aren't, once each time.
- `QuickOpenQuery` reads `name:line:column`, and `:line` alone for the current file. What Enter does is always what is
  listed.
- A dialog open while the window's folder changes closes, and a file still being read then doesn't open.

## The command palette

- It lists the catalog's commands that can be done (`CommandCatalog.ListEnabled`), so a new command is there by itself, as
  its menu and its name, with its shortcut. **A command in a submenu has that one's name too**, "File: Line Endings: LF
  (Linux and macOS)", from `AppCommand.Submenu`: set it as well for a command whose item another class puts in place, as
  `ThemeMenu` does.
- **What can be done is asked where the focus was**, before the dialog takes it, since Edit's commands work on the field with
  the focus. The command runs once the dialog is gone and the focus is back, and is asked again there.
- The explorer's commands act on the item selected in its tree, so they are listed only when the focus was in the explorer.
- Those chosen in the palette come first the next time, for as long as the window is open. What a menu or a shortcut runs
  doesn't count.

## Measuring

`stilion --measure-search` times searches in a sample project of 10,000 files (`SearchMeasurer`), and
`Measure-Performance.ps1` runs it against the budget: the first result within 200 ms
(`docs/measurements.md` has the numbers). A word in one file of them all is the
hardest case, since most of its time goes into opening every file, which an antivirus program checks. Measure before
changing how ripgrep is started: more threads, and mapping the files into memory, were tried and didn't help.
