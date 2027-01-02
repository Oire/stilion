# Files and the session

Part of the repository's conventions: `CLAUDE.md` holds the rules that apply everywhere and the index of
these files.

- **The user's folders and files go through `IWorkspace`**, even locally, so Phase 5's
  `RemoteWorkspace` slots in: opening, saving, the explorer's listing, renaming, new files and
  folders, deleting, watching (`IWorkspace.Watch(folder, includeSubfolders)`), and searching the files and listing
  them all (`SearchAsync`, `ListFilesAsync`), which ripgrep does on the workspace's machine (`search.md`, which has
  Quick Open's list of files too). A document keeps
  the workspace it was read through, to save through: the open folder's, or a `LocalWorkspace` on
  its own folder (`MainWindow.WorkspaceOf`). Paths are strings in the workspace's own form, and a
  workspace's path is joined and split by the workspace (`Combine`, `GetParent`, `GetName`), since a
  remote one is a Linux path. `GetInfoAsync` gives null only for what the system says isn't there; what can't be looked at throws
  ("What isn't there", below). `LocalWorkspace` gets the Recycle Bin through `IRecycleBin`
  (`WindowsRecycleBin`). The Engine writes no log: what a search went on without, such as a file it couldn't read,
  reaches the app's through the callback `LocalWorkspace` is given. The app's own files, below, are local and use
  `File` directly.
- **What isn't there and what can't be looked at are two things.** `File.Exists` and `Directory.Exists` say false for both: for
  a folder that denies access, a share that doesn't answer, a drive that isn't ready. So nothing of the user's is taken for gone
  by them alone: `PathPresence` (Engine) says that something is missing only when the system does (file or path not found), and
  whatever else it answers is "couldn't be read". A backup is then kept, a file open isn't marked deleted, a recent file
  or folder stays on its list, a path from the command line isn't opened as a new file, and no message says "isn't there anymore".
  An automatic save of such a file is a failure, which is told. A save by hand asks before it writes over a file it
  couldn't read to check it, once it has waited for another program that has it open as long as a write does: the write
  may succeed just after, over what nobody saw.
- **A save goes through a temporary file** beside its target (`TemporaryFileName`), which neither a watch nor a listing
  ever shows. A save on a slow disk spans several of the watch's batches, so what is told must not depend on hearing
  all of it in one.
- **A file held for a moment** doesn't fail a save or a rename: `LocalWorkspace` tries both again for a second
  (`HeldFileRetryDelays`), and `SafeFileWriter` the app's own files for 150 ms. Windows renames no folder while anything in
  it is open, and Stilion itself reads a file there whenever something on the disk changed (`DiskChangeWatcher`).
- **Opening a file** (`DocumentService.OpenAsync`). It's read and decoded off the GUI thread, then shown (`editor.md`).
  - **Slow files.** Once it takes over a second, a dialog shows how far it has come (`FileOpenings`, `FileOpening`,
    `OpeningDialog`), with Cancel, which works at every stage and leaves no tab. One percentage stands for reading and
    showing, by how long each takes; while the file is decoded, and before anything arrives, there's none. Its title names the
    file, and its bar tells how far it has come, which the screen reader reads by itself, so nothing else says either.
  - **The dialog comes by itself, so nothing may take it for something the user did.** Auto save waits while it's shown, and
    the save on leaving a document also for a question or a message that follows it: then it's saved only if the focus
    isn't back in it ("Auto save", below). Close it (`CloseAsync`) before any question, message or change of focus: what
    awaits that goes on in the same turn as the window comes back. Ask `isWanted` before that, while the dialog still has
    the focus: `SearchController` notes there whether the editor has it, and the screen reader reads an editor the focus
    comes back to by itself.
  - **What a document knows of its file never runs ahead of the text shown.** A save writes without asking over a file that
    still holds `Document.DiskContent`, so that is set only once the text is in, for a file opened, reopened, restored or
    loaded again. Until then it's null, or for a file loaded again what the text shown was read from. Whatever fails in
    between, a save asks first and an automatic one writes nothing.
  - **A page may go while another dialog is open for it.** A file still being read opens behind it, in the place of an empty
    page, and Reopen with Encoding puts a new page in the old one's place. Whoever showed the dialog looks at
    `page.IsDisposed` before using its answer.
  - **The memory may run out anywhere a whole text is held**: opening, saving, backing up, loading again. `Program` only logs
    what an event handler throws, so whatever holds one catches `OutOfMemoryException` itself, for each file or tab on its
    own, tells the user as for any other failure, and goes on with the others. An edit's own event is such a handler:
    `EditorPage` counts an edit it couldn't find and stays `IsBehind` until it does (`editor.md`), so a backup, and a text
    loaded again or tidied, fail rather than go by the text before.
  - **Large files.** `FileLimit` has both limits: over 100 MB it asks first, with the time and the memory it takes
    (`OpeningCost`) and how much is free when that is less; over the largest size that was tried, it says why it
    doesn't open. A file already open that grows past 100 MB isn't loaded again by itself, unless the user agreed to
    a size like that (`DocumentService.ReloadLimitOf`); a notification says so ("Changes on disk", below). Saving has no
    limit. `009-large-files.md` replaces all of this but the dialog.
- **Where the app's files live** (`AppFolders`; the user's decision: what the user chose roams,
  what belongs to the machine stays): `settings.json` (`SettingsService`, System.Text.Json source
  generation), and the imported `themes\` and `grammars\`, in `%APPDATA%\Oire\Stilion`; `logs\` and
  `session\` (`session.json` and `backups\`), `updates\` (`updates.md`), and `tools\`, the downloaded tools
  (`search.md`), in `%LOCALAPPDATA%\Oire\Stilion`. Help, Open Settings
  Folder and Open Log Folder open them. The settings, the session and imported themes are written
  through a temporary file in the same folder and a rename (`SafeFileWriter`); a settings or session file that doesn't parse
  is set aside with `.bad` and logged, and the app starts with the defaults or nothing to restore. A check run
  (`--smoke`, `--measure-coloring`, `--measure-search`) and a copy run apart (`--instance <name>`) keep everything under `%TEMP%` (`AppFolders.ForCheckRun`), never in the
  user's folders. Tests use a folder of their run's own (`TestFolders`), never the check runs'.
- **Hot exit** (`SessionService`): exiting never asks. File, Exit, closing the last window and
  Windows ending the session back up every unsaved tab and write the session,
  which the next start restores, still unsaved; tabs changed since are backed up every 30 seconds in
  the background. As Windows asks whether the session may end (`Application.SessionEnding`), the
  session is written and every window stays open (`Handled`; wxWidgets would close them), so when
  another program refuses, Stilion goes on as it was; as it ends (`SessionEnded`), it's written
  again, with what was typed since. Closing a tab asks to save, and so does closing a window while another stays open,
  since its session isn't kept. When a backup or `session.json` can't be written, too little memory included, or the session
  couldn't be read at startup, the last window and File, Exit ask instead, as without a session
  (only Windows ending the session goes on regardless). A tab whose backup fails keeps the one before, and the other tabs
  and `session.json` are written all the same. **A backup and the file it was made against are kept as one**
  (`PageBackup`, `FileBehind`): the path, the format, `Lossy` and `DiskContent`, which a save goes by to write without
  asking. So a tab that keeps the backup before keeps those of that moment, but the path it has now, and when its file was
  saved or loaded again since, the next start asks, as for any file changed on disk. A backup's name stands for one such
  file: once any of it changed, the text goes to a backup of a new name, and the old one goes only once `session.json` names
  the new one, so an app killed in between leaves the older text with its own file. **Unsaved text that doesn't come back is
  never lost** (`SessionService.KeepForLater`): when its backup can't be read or reached, the memory runs out, or a tab has its file
  already, no write of that run deletes the backup, and every session written, even once the last window is gone, has the tab as it was, in
  the place of a tab that shows the same file unchanged or after the others, so the next start tries again. The same goes for
  the tabs still to come when their window is closed while another stays open, which then has them, or when restoring it fails.
  Only a backup Windows says isn't there, or whose folder isn't (`HasBackup`), is dropped, without a word. **A backup is deleted
  only once this run read or wrote it as the session's, and a `session.json` written after doesn't name it**: with a session
  that couldn't be read nothing is written or deleted, and after one set aside, the backups that couldn't be renamed to
  `backups.bad` stay where they are, and so do those set aside before. A tab keeps its
  `Lossy` flag through the session. The window shows once its place, folder and current tab are back;
  the other tabs come back behind it, never taking the focus. A file over 100 MB comes back without a question, since the user
  agreed to it, but last, after every window's other tabs, and neither the window nor the command line waits for it: were
  it the current tab, the window shows with an empty untitled one, says what is opening, and goes to the file once it's
  there, unless the user typed or went elsewhere. With too little memory free it stays closed, which is said, unless it
  has unsaved changes.
- **The command line and the single instance.** `Program.Main` claims WxKit's `SingleInstance`
  before anything else; a copy started later hands over its current folder and paths
  (`CommandLineRouter.CreateMessage`) and exits once the first's GUI thread took them. The instance is
  disposed as the last window goes, not once `Application.Run` returns: a command line taken in
  between would be lost, and the copy that sent it would exit with success. `CommandLineRouter` opens `<folder>` or
  `<file>[:line[:column]]` (`StartupOptions.ResolvePath`) in the window that has it, or else as the
  master plan says, only once the session is restored, and brings that window to the front: the
  user asked for it. `--file-associations` opens Settings on its File Associations page (`associations.md`), in the
  window active last, after the paths. Its message has a format of its own, so an older copy, which can't read it, only
  comes forward; the format of the others never changes for a new option. The dialog is posted rather than waited for,
  or every command line handed over until it's closed would wait with it. **A window with a dialog open comes forward
  through the dialog** (`MainWindow.Foremost`): made the foreground window itself, it would take the focus where no key
  does anything. A check run never claims the instance nor keeps a session. A Debug build is the same instance as the
  Stilion in use and uses the user's folders; run it with `--instance <name>` while Stilion is open.
- **The `stilion` command** (`installer/bin`, which the installer puts on `PATH`): `stilion.cmd` for cmd.exe and
  PowerShell, `stilion` for Git Bash and MSYS2. They start `..\stilion.exe` with the arguments as typed and
  don't wait, except for `--version` as the first argument, which they wait for so that its output comes before
  the prompt. In `stilion.cmd`, nothing goes after `%*` on its line, since a quote left open would swallow it,
  and `%~dp0` is read in a subroutine, since it's wrong when the command was typed in quotes. An argument that
  ends in a quote was a folder typed as `"C:\my folder\"`, and `StartupOptions` gives it its backslash back.
  `StandardStreams` prints `--version` to the caller's file or pipe, or else to its terminal, which a GUI program
  has to attach to. For everything else, `Program.Main` first closes the output handles Stilion was given
  (`StandardStreams.Release`), or a caller that reads the command's output would wait until Stilion exits: nothing
  can be printed after that.
- **Auto save** (`AutoSaver`, off by default): after a delay or when the focus leaves the editor. It
  never asks and shows no dialog: it skips an untitled document (hot exit keeps it) and anything that
  would need a question, holds off while the user is asked something or an input method composes,
  and a failure is told once, on the status bar and in a notification (`NotificationCenter`), which goes once
  the file is saved or its tab closes. It reads the file first
  and never writes over one changed or gone since the app read or wrote it (the disk check then
  asks), nor saves a tab restored from its backup before that tab's file is checked. **A lost focus isn't a document left**:
  as a dialog closes, its window gives the focus back, takes it and gives it again in one step, and the user may be back
  while a slow save of another document is written. So where the focus is counts as the document's own save begins, and one
  the user is in by then stays modified, to be saved as they leave it. A save after a delay comes while they type, and
  leaves the text untidied for that. Whatever shows a dialog that comes by itself, rather than at once after a command,
  calls `BeginInterruption` before making it and `EndInterruption` once it's gone, as the update's, the one of a file
  that opens slowly and the Settings that `--file-associations` opens do. **The focus is given back before
  `EndInterruption`**: Windows may do it only once wxWidgets deletes the dialog, at the next idle time, and the document would
  be saved meanwhile. `MainWindow.ShowUnasked` does all of it for a dialog. The question about a file changed on disk
  holds that file's document by itself.
- **Changes on disk.** The explorer (`ExplorerPane`) loads a folder on its first expansion
  (`IWorkspace.ListAsync`) and follows its watch item by item: never rebuilding the tree nor moving
  the expansion, the selection or the focus, except a selected item gone, whose neighbor is said.
  `DiskChangeWatcher` reloads an open file changed on disk, silently, or asks when its tab has
  unsaved changes, only once the tab is current and its window active. A file it can't load again, too large or with too
  little memory free, leaves its tab with an older text, so a notification says it, once for each document
  (`DiskChangeWatcher.TellOutdated`), until the document has its file's text again; its Reload
  (`DocumentService.ReloadAsync`) asks what opening the file would.
