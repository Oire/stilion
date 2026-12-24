# Files and the session

Part of the repository's conventions: `CLAUDE.md` holds the rules that apply everywhere and the index of
these files.

- **The user's folders and files go through `IWorkspace`**, even locally, so Phase 5's
  `RemoteWorkspace` slots in: opening, saving, the explorer's listing, renaming, new files and
  folders, deleting, watching (`IWorkspace.Watch(folder, includeSubfolders)`), and searching the files and listing
  them all (`SearchAsync`, `ListFilesAsync`), which ripgrep does on the workspace's machine. A document keeps
  the workspace it was read through, to save through: the open folder's, or a `LocalWorkspace` on
  its own folder (`MainWindow.WorkspaceOf`). Paths are strings in the workspace's own form, and a
  workspace's path is joined and split by the workspace (`Combine`, `GetParent`, `GetName`), since a
  remote one is a Linux path. `LocalWorkspace` gets the Recycle Bin through `IRecycleBin`
  (`WindowsRecycleBin`). The Engine writes no log: what a search went on without, such as a file it couldn't read,
  reaches the app's through the callback `LocalWorkspace` is given. The app's own files, below, are local and use
  `File` directly.
- **Where the app's files live** (`AppFolders`; the user's decision: what the user chose roams,
  what belongs to the machine stays): `settings.json` (`SettingsService`, System.Text.Json source
  generation), and the imported `themes\` and `grammars\`, in `%APPDATA%\Oire\Stilion`; `logs\` and
  `session\` (`session.json` and `backups\`), `updates\` (`docs/architecture/updates.md`), and `tools\`, in
  `%LOCALAPPDATA%\Oire\Stilion`. Help, Open Settings
  Folder and Open Log Folder open them. The settings, the session and imported themes are written
  through a temporary file in the same folder and a rename (`SafeFileWriter`); a settings or session file that doesn't parse
  is set aside with `.bad` and logged, and the app starts with the defaults or nothing to restore. A check run
  (`--smoke`, `--measure-coloring`, `--measure-search`) and a copy run apart (`--instance <name>`) keep everything under `%TEMP%` (`AppFolders.ForCheckRun`), never in the
  user's folders. Tests use a folder of their run's own (`TestFolders`), never the check runs'.
- **Downloaded tools** (`ToolDownloader`, `AppFolders.GetToolFolder`) are in `tools\<tool>\<version>`, at the version
  `src/Stilion/Tools/tools.json` pins, which `stilion.exe` embeds. Only the user's own action downloads one, over HTTPS,
  and nothing of an archive is extracted before its size and SHA-256 were checked. It's made in a temporary folder
  beside its place and renamed, so half a tool is never found and two copies of Stilion don't meet; then the tool's
  other versions go, except one in use. Every window shares one `RipgrepController`: a search or a list of files that
  ends in `WorkspaceError.ToolMissing` calls its `TellMissing`, which posts the notification with the download, and one
  that worked calls `NoteFound`.
- **Quick Open's files** (`QuickOpenController`, `ProjectFileList`) are those ripgrep lists (`ListFilesAsync`), so they agree
  with what a search finds. Never add a file to the list, or take one off, for a change the watch tells of: only ripgrep
  knows what its ignore rules hide. It lists them again, in the background, each time Quick Open opens and, while that
  is open, half a second after a batch of changes; the old list stays until the new one is whole. So an overflowed
  watch, a renamed folder and a changed `.gitignore` need nothing of their own, and a build costs nothing while Quick Open
  is closed. Another folder and other excludes empty the list at once.
  - First come the files opened lately: the open ones, wherever they are and ignored or not, since choosing one only goes to
    its tab, then those of Open Recent, the current file last. With a folder open, only its own recent files are there,
    never another folder's, and only those ripgrep lists. When it can't list any, those still on the disk are there, and the
    user hears why the others aren't, once each time.
  - A dialog open while the window's folder changes closes, and a file still being read then doesn't open.
- **Hot exit** (`SessionService`): exiting never asks. File, Exit, closing the last window and
  Windows ending the session back up every unsaved tab and write the session,
  which the next start restores, still unsaved; tabs changed since are backed up every 30 seconds in
  the background. As Windows asks whether the session may end (`Application.SessionEnding`), the
  session is written and every window stays open (`Handled`; wxWidgets would close them), so when
  another program refuses, Stilion goes on as it was; as it ends (`SessionEnded`), it's written
  again, with what was typed since. Closing a tab asks to save, and so does closing a window while another stays open,
  since its session isn't kept. When a backup or `session.json` can't be written, or the session
  couldn't be read at startup, the last window and File, Exit ask instead, as without a session
  (only Windows ending the session goes on regardless). A backup the restore can't read is never
  deleted in that run, and stays named for its tab while the tab is unchanged. A tab keeps its
  `Lossy` flag through the session. The window shows once its place, folder and current tab are back;
  the other tabs come back behind it, never taking the focus.
- **The command line and the single instance.** `Program.Main` claims WxKit's `SingleInstance`
  before anything else; a copy started later hands over its current folder and paths
  (`CommandLineRouter.CreateMessage`) and exits once the first's GUI thread took them. The instance is
  disposed as the last window goes, not once `Application.Run` returns: a command line taken in
  between would be lost, and the copy that sent it would exit with success. `CommandLineRouter` opens `<folder>` or
  `<file>[:line[:column]]` (`StartupOptions.ResolvePath`) in the window that has it, or else as the
  master plan says, only once the session is restored, and brings that window to the front: the
  user asked for it. A check run never claims the instance nor keeps a session. A Debug build is
  the same instance as the Stilion in use and uses the user's folders; run it with
  `--instance <name>` while Stilion is open.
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
  asks), nor saves a tab restored from its backup before that tab's file is checked.
- **Changes on disk.** The explorer (`ExplorerPane`) loads a folder on its first expansion
  (`IWorkspace.ListAsync`) and follows its watch item by item: never rebuilding the tree nor moving
  the expansion, the selection or the focus, except a selected item gone, whose neighbor is said.
  `DiskChangeWatcher` reloads an open file changed on disk, silently, or asks when its tab has
  unsaved changes, only once the tab is current and its window active.
