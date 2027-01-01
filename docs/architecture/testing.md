# Tests

Part of the repository's conventions: `CLAUDE.md` holds the rules that apply everywhere and the index of
these files.

The two test projects, and what every change's tests cover, are in `CLAUDE.md`, "Tests".

- **Temporary folders** go through `FolderDeleter.Delete` (`tests/Shared`, compiled into both test projects), never
  `Directory.Delete`: it takes read-only files too, tries again for 5 seconds while something holds a file, and then fails
  the test with the files held and the programs that hold them. "This test run itself" there is a file the test or Stilion
  never closed: find it, rather than wait longer. What a test starts and doesn't await may still read a file as its window
  goes, such as the check of a file changed on disk, so a test that causes one waits for it (`DiskChangeWatcher.ChecksDone`).
- **Nothing counts on time.** CI's runner is slow and shared: anything may take a second longer there than here, and whatever
  has a time may come before what usually beats it. So a test makes the order certain:
  - What the app waits a while for is an `IDelayTimer`, and the test gives it a `ManualDelayTimer` and fires it. A search page
    has two (`SearchWindow.Typing`, and its progress's).
  - The dialog of a file that opens slowly never shows in a window of `MainWindowBuilder`, unless the test sets
    `Openings.Delay`. Then it may come before the workspace was even asked to read.
  - What must not be over yet is held: a `GatedWorkspace`'s reads and writes, a `SearchRun`'s results.
  - A fixed wait (`Task.Delay`) only gives something that must not come the time to come. Never wait that way for
    something that must.
  - A limit on how long the GUI thread may take counts its processor time (`Gui.ReadProcessorTime`), not the clock's.
  - Before a change to such a test is done, run its class a few times held to one processor, which a process's children
    inherit: `(Get-Process -Id $PID).ProcessorAffinity = 1` in a PowerShell of its own, then `Test-App.ps1`.
- **On hidden desktops.** `./scripts/Test-App.ps1` builds the app's tests and runs them in parallel parts,
  each a process on a Windows desktop of its own (`CreateDesktop`), so none of their windows shows
  on the user's. `-Class Ui.MainWindowTests` runs only the classes named, `-NoBuild` skips the build, and
  the logs are in `TestResults/app/`, with each test's time in an `.xml` file beside its part's. A test that failed is shown with
  its message and its stack; a part that ended before its time, with the end of its log. Don't count on a screen reader following a hidden desktop: a
  change to the editor, coloring or what is announced also runs
  `./scripts/Test-App.ps1 -Class Accessibility.ColoringSilenceTests -OnDesktop` once, with JAWS running.
- **The parts.** The script names the classes of each, and "rest" runs every class it doesn't name, so a new one always
  runs. The parts take about the same time, so that none runs on alone at the end, but for `windows`:
  - Several processes that open main windows at the same time slow each other down, whatever desktop they are on: two that
    do nothing else take three times as long as one, and four thirteen times. So the tests that do little else are in
    `windows`, twice as long as the others, and those that mostly wait, or start other programs, run beside it.
  - Four parts at once is the fastest here, about 80 seconds in all on a computer with 16 GB, and leaves over 4 GB of
    memory free. With more, tests that wait for the disk began to fail, and with little memory left, Windows makes no more
    windows, which fails whatever opens one. `-AtOnce` changes it.
  - On CI, `windows` takes 144 seconds, and the others, three beside it, as long all together. So splitting it gains
    nothing there with four at once, which was tried on 2027-01-01.
  - When a part grows, look at the times in its `.xml` file and move its longest classes: those that open main windows into
    `windows`, the others into a shorter part. Compare times from a part that ran alone, since the others slow it down.
- **Away from the user's clipboard.** Those desktops are in a window station apart
  (`DesktopRunner.RunApart`), which has its own clipboard, so no test there can change the user's, not even
  one that hangs and is stopped. Windows gives a logon session one such station, so the parts share its
  clipboard, and a new test class that uses it goes in the script's `clipboard` part.
  - Windows takes that station to have no screen: a window is shown but never visible
    (`IsWindowVisible`) nor drawn, and controls have no visual styles. Ask `NativeMethods.IsShown` in a test.
  - Three things need more: a tree takes a new name only from a visible field, RichEdit tells of its
    scroll bar only on a visible window, and so does a list box of an item selected from code. Classes that check them
    are in the `visible` part, on a hidden desktop beside the user's, whose clipboard is the user's. A class goes there
    only when it fails without, and never one that uses the clipboard.
  - `-OnDesktop` has the user's desktop, drawn and with visual styles, and the user's clipboard.
- **On CI** (`.github/workflows/dotnet.yml`) the script runs on `windows-latest` with `-AtOnce 4`, as many parts as that
  runner has processors, and no screen reader. Its first line names the window station it was started from: in any but
  `WinSta0` there is no screen, and the tests of the `visible` part fail. A failure also shows on the pull request, and its
  logs are kept with the run, as `app-tests`. The Engine's tests, the format and the translations have jobs of their own.
  A change to documents alone (`docs/`, and the `.md` files beside `README.md`) skips them all; a test that reads another
  document than `THIRD-PARTY-NOTICES.md` adds it to the workflow's `changes` job.
  - **What `passed` promises.** It's green only when `changes` said what changed and the other jobs then all passed, or were
    all skipped. What a pull request names, such as its files, its branch and its title, is never printed there nor put into
    a script: GitHub's runner takes some lines of a log for commands.
  - **What it can't promise of a fork.** GitHub runs the workflow as the pull request has it, so a fork can change this file,
    `passed` included, or a script or a test, and be green. The runs of a fork have a read-only token and no secret, but
    their result is worth what was reviewed: read its changes to `.github`, `scripts` and the project files before approving
    its runs, and again before merging.
- **GUI tests.** Show frames at a fixed size,
  use a few hundred lines rather than 5,000, scroll with `ShowPosition` or `EM_LINESCROLL`, and
  wait with `Gui.WaitUntil`: scrolling this way raises no `SizeChanged`, so the coloring comes
  on `Idle`, as it does after a key or a wheel turn. Every wait fits inside `Gui.Timeout` (20
  seconds) in a Debug build, and a wait that may time out without failing the test (one that
  skips) takes a shorter timeout of its own, so it ends before the test does. All of these limits need the GUI
  thread to take work: when it stops, waiting in a loop that isn't wxWidgets', `GuiThreadGuard` closes the menu or the
  dialog it waits in and fails the test after a minute, saying how the thread was found and which windows it shows, or
  ends the run.
- **wxWidgets' own error dialogs.** What it logs as an error, such as a clipboard another program has open, it shows
  in a dialog at the next idle time, which nobody closes in a test. `WxErrorCollector`, the app's own, takes these
  for the whole run, and `Gui.Run` writes them to the log with the test's name. "OpenClipboard Failed" there is right in the tests
  of a clipboard in use (`ClipboardInUseTests`, `SearchResultCopyTests`), and a fault in any other.
- **A clipboard in use** is a `ClipboardHolder`'s, which keeps it open from another thread. It goes in the `clipboard`
  part (above), never where the clipboard is the user's: other programs would wait for it.
- **Never the foreground.** A test shows its windows with `ShowWithoutActivating`
  (`MainWindowBuilder.ShowInBackground` for a main window), never `Show` or `Raise`, which can take
  the foreground: the user would lose their place, and their keys and clicks would reach the test.
  The focus a test checks is the window's own (`Window.FindFocus`), which `SetFocus` gives a window
  in the background too. Keys go as messages to the test's own windows (`KeyPresser`,
  `DialogCloser`), never through `SendInput`. A modal dialog's test starts `DialogCloser` just
  before showing it: it takes only a window that came after, since a dialog an earlier test
  destroyed can stay on screen until the next idle time, and it fails the test rather than wait
  for ever. A dialog of Windows' own can take seconds to come, the font dialog above all: one that comes too late, or loses
  the key, is closed all the same, and fails its test alone. A popup menu's test does the same with `PopupMenuCloser`, which ends a menu its key
  left open, or didn't find (`WM_CANCELMODE` to the owner), and fails the test. A menu of the menu bar is opened for real
  (`MenuBarOpener`, its window with the focus): `WM_INITMENUPOPUP` alone is what Windows sends for a
  shortcut, whose item stays enabled. The harness gives every top-level
  window of the run `WS_EX_NOACTIVATE` (`ForegroundBlocker`), so the system never hands a test's
  window the foreground when the user closes theirs. `KeyPresser` sets the GUI thread's keyboard
  state whole for each key, the keys the test holds down and every other up, never added to what
  the thread had, and `Gui.Run` sets every key up before each body: the thread keeps a key the user
  held when it last had the foreground, and RichEdit reads it.
- **Never a real Windows notification.** wxWidgets would leave a Start menu shortcut to the test program. A
  test gives its `NotificationCenter` a `FakeToastPresenter`, and says through `IsAppActive` whether Stilion is
  in use, since a test's window never is.
- **The `stilion` command.** `BinCommandTests` start real shells with no window, through `TestInstallation`, which
  puts a stub in place of `stilion.exe`. A batch file whose `start` can't find its program shows a Windows
  message box, so run them on the hidden desktop only. `AppCommandTests` have the app itself behind the command;
  `PseudoConsole` gives them a terminal without a window, whose screen they read.
- **The installer.** `InstallerScriptTests` compare `installer/stilion.iss` and its message files with the app.
  `./installer/Test-Installer.ps1` really installs Stilion on the computer it runs on, for everyone too, and edits
  both `PATH`s (`installer/README.md` says what it changes): run it only when that computer's user has agreed.
  `InstallerTestStepsTests` run the steps it takes as administrator (`installer/tests/TestSteps.ps1`), without those
  rights, on a folder and a registry file of the test's own. Whatever a script runs as administrator comes from a
  folder only administrators can write to, or is read once and has its hash checked.
- **The release scripts.** `AppcastScriptTests` run the functions of `installer/Release.psm1` and `AppcastNotes.psm1` on
  files and keys of the test's own, never `Build-Installer.ps1` itself, which could upload once there is a
  `deploy.json`, nor the repository's `keys/`. Those that need `netsparkle-generate-appcast` are skipped without it, as
  on CI.
- **Updates and downloaded tools.** No test starts an installer, nor asks a server but its own on this computer
  (`UpdateServer`; `docs/architecture/updates.md`). A window from `MainWindowBuilder` can download nothing: its
  `RipgrepController` is refused every address.
- **Keys through `CharHook`.** wxWidgets raises it for no key posted to a window but Escape, so a chord's keys
  and the Notifications page's Enter and Delete are given to `MainWindow.HandleKey`, which `CharHook` calls and which
  asks each handler in turn.
- **The clipboard is the user's** with `-OnDesktop`, and with `dotnet test`, which the app's tests are never run with. So a test that pastes, cuts or copies goes
  through `TestClipboard.With`, which retries while another program holds the clipboard and puts back
  everything it held (`ClipboardSnapshot`: every format in global memory; a metafile, a bitmap
  handle, a private format or OLE's `DataObject`, which would point at an object that's gone and
  stall every OLE reader, JAWS among them, for minutes, isn't put back). Each
  step times out within `TestClipboard.Timeout`, and an edit through the clipboard is tried until
  the text changes.
- **With JAWS running.** On the developer's machine, the silence tests
  (`-OnDesktop`, above) and measurements run with JAWS
  running: the maintainer always has it on, so that's the real case, and some findings only show
  with a screen reader there (it was JAWS that reached RichEdit's own UI Automation provider). Don't
  stop it for cleaner numbers; say whether it ran when recording results. CI has no screen reader,
  so its runs are the reference for a sighted user.
- **Silence is checked on both channels** a screen reader hears an edit control through: MSAA
  WinEvents (`WinEventRecorder`, an out-of-context `SetWinEventHook`, created and disposed on the
  GUI thread) and UI Automation events (`UiaEventRecorder`, the managed client, which comes in
  through `<UseWPF>` in the test project only). The UI Automation client never runs on the GUI
  thread: it calls into that thread, so it would deadlock; create, use and dispose it on the test
  thread while the GUI thread runs its loop. Every silence test has control tests beside it that
  prove the recorders hear typing, and hear coloring with RichEdit's own provider handed back
  (`UiaProviderBlocker.Dispose`), so a deaf recorder can't make silence pass. With the provider
  refused, the managed client hears nothing from UI Automation's proxy, typing included, so only
  the WinEvent recorder has a control there (`docs/spikes/coloring.md`). A tree has `UiaTreeEventRecorder`, which hears
  the focus, the selection and new names of its items, or a list's. With JAWS running, the managed client can wait for itself
  for 20 seconds as it raises an event, and hears nothing meanwhile (the recorder's remarks say why), so a silence test calls
  its `PrepareClient` before its window opens, and `CatchUp` before it reads or clears the events: it fails if the client is
  deaf. Only that client in the test's own process is held up: one in another process that uses Windows' own UI Automation
  hears each item at once. Stop a UI Automation recorder before its window goes:
  the client takes in the events of the window's end too, and on a desktop apart it needs six seconds more to stop.
- **Languages.** A test in another language opens an `InterfaceLanguageScope` before its first window, which
  puts English back after the last. `SampleCatalogs` hold small catalogs of the tests' own, one of them in
  Hebrew, for what must work whatever the real catalogs say. `WindowCatalog` makes every menu and window, the side bar and
  the panel shown, on each of its pages, for `MnemonicTests`, `TextDirectionTests` and `LabelFitTests`: a new dialog, page or menu joins it, and
  `MnemonicTests` fails until each dialog and each label with a mnemonic is there. Questions join by themselves, since
  their labels are all in `QuestionButtons`. It reads each catalog from its
  `.po` file, not from `stilion.exe`, so `Test-App.ps1 -Language <code> -NoBuild` checks one after an edit with no
  build. `StockLabelTests` prove that wxWidgets' own buttons take their text from Stilion's catalog.
- **One colorer at a time.** An `EditorPage` with a language runs its own `ColoringController`. A test that colors through a `TextColorizer` of its
  own, or listens to typing, turns the page's coloring off first (`IsColoringOn = false`) or uses a
  bare `Frame` with a `TextCtrl`. Text goes into a page through `ShowText` or `SetText`: text put in
  with the control's `ChangeValue` goes behind the page's tracker, and its next edit then takes
  everything that differs for changed.
