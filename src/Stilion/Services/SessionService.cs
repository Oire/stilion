using System.Text;
using System.Text.Json;
using Oire.Stilion.Documents;
using Oire.Stilion.Engine.Utils;
using Oire.Stilion.Services.Session;
using Oire.Stilion.Ui;
using Oire.Stilion.Utils;
using Serilog;
using WxKit;
using CodePage = Oire.Stilion.Engine.Utils.Constants.CodePage;

namespace Oire.Stilion.Services;

/// <summary>
/// Hot exit and session restore: keeps every main window's folder, place and tabs in
/// <c>session.json</c>, and each tab's unsaved text in a backup beside it, in the session folder
/// (<see cref="AppFolders.Session"/>), so exiting never asks to save and the next start opens it all
/// again, still unsaved.
/// </summary>
/// <remarks>
/// <para>
/// Every <see cref="BackupInterval"/> the session is written in the background: each tab changed
/// since its last backup gets a new one, then <c>session.json</c>, then the backups the session no
/// longer names (a tab saved or closed since) are deleted. The text is read on the GUI thread and
/// written on a thread of its own, one write after the other, so typing never waits. A tab there's too
/// little memory to back up, as a large one may be, keeps the backup before, and the others get theirs.
/// </para>
/// <para>
/// A backup and what its text was made against, the file, what it held and its format, are kept as one
/// (<see cref="PageBackup"/>): a tab that keeps the backup before keeps those of that moment too, so when its
/// file was saved since, the next start asks, rather than have the older text saved over it.
/// </para>
/// <para>
/// Exiting writes it all at once, on the GUI thread, and writes nothing after: File, Exit
/// (<see cref="ExitAllAsync"/>), closing the last window (<see cref="Exit"/>), and Windows ending the
/// session (<see cref="EndSession"/>), when nothing may be shown and little time is left. As Windows asks
/// whether the session may end (<see cref="Application.SessionEnding"/>), it's written too, and every
/// window stays open: when another program refuses, the app goes on as it was.
/// </para>
/// <para>
/// Every file goes through a temporary file in the same folder, flushed to the disk, then renamed
/// over the old one, so a crash, or a write that fails, leaves the previous file whole. A session
/// file that doesn't parse is set aside as <c>session.json.bad</c>, with its backups as
/// <c>backups.bad</c>, logged, and the app starts with nothing to restore; one that can't be read is
/// never overwritten in that run. It shows no interface: problems are logged. Every member that
/// touches a window must be called on the GUI thread.
/// </para>
/// </remarks>
internal sealed class SessionService: IDisposable {
    /// <summary>The session's file name, in <see cref="AppFolders.Session"/>.</summary>
    public const string FileName = "session.json";

    /// <summary>The folder of the backups, in <see cref="AppFolders.Session"/>.</summary>
    public const string BackupsFolderName = "backups";

    /// <summary>What a session that doesn't parse, and its backups folder, are renamed with.</summary>
    public const string BrokenSuffix = SafeFileWriter.BrokenSuffix;

    /// <summary>A backup's extension: it's plain UTF-8 text.</summary>
    public const string BackupExtension = ".txt";

    /// <summary>
    /// The tallest a bottom pane can have been, in device-independent pixels: the last coordinate a
    /// window's messages carry. A height past it in the session file is no height.
    /// </summary>
    private const int MaximumPaneHeight = Int16.MaxValue;

    /// <summary>How often the changed tabs are backed up, with the session.</summary>
    public static readonly TimeSpan BackupInterval = TimeSpan.FromSeconds(30);

    /// <summary>The backups' encoding: UTF-8 without a byte order mark.</summary>
    private static readonly UTF8Encoding BackupEncoding = new(encoderShouldEmitUTF8Identifier: false);

    private readonly ILogger logger;
    private readonly List<MainWindow> windows = [];
    private readonly Dictionary<MainWindow, string> windowIds = [];

    /// <summary>The windows being restored, each with how far it has come. GUI thread only.</summary>
    private readonly Dictionary<MainWindow, RestoreProgress> restoring = [];

    /// <summary>Each modified page's backup, kept while it stays modified. GUI thread only.</summary>
    private readonly Dictionary<EditorPage, PageBackup> pageBackups = [];

    /// <summary>
    /// Guards <see cref="deletableBackups"/> and <see cref="keptBackups"/>, which the writes, off the GUI thread, use.
    /// </summary>
    private readonly Lock gate = new();

    /// <summary>
    /// The backups the session file on disk names, and those written since: the ones a later write may delete.
    /// </summary>
    private readonly HashSet<string> deletableBackups = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The backups that didn't come back (<see cref="KeepForLater"/>): no write of this run deletes them, so the unsaved
    /// text they hold is still there for a later start.
    /// </summary>
    private readonly HashSet<string> keptBackups = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The tabs whose unsaved text didn't come back (<see cref="KeepForLater"/>), with the window each was in. GUI thread
    /// only.
    /// </summary>
    private readonly List<(MainWindow Window, TabState Tab)> keptTabs = [];

    private IDelayTimer timer;
    private Task writing = Task.CompletedTask;
    private int backupsWritten;
    private bool writesBlocked;
    private bool isEnded;
    private bool isDisposed;

    /// <summary>Keeps the session in <paramref name="folders"/>' session folder.</summary>
    /// <param name="folders">Where the session lives: <see cref="AppFolders.Session"/>.</param>
    /// <param name="logger">Where problems are logged; Serilog's shared logger when null.</param>
    /// <exception cref="IOException">The session folder couldn't be created.</exception>
    /// <exception cref="UnauthorizedAccessException">The session folder may not be created.</exception>
    public SessionService(AppFolders folders, ILogger? logger = null) {
        ArgumentNullException.ThrowIfNull(folders);

        Folder = folders.Session;
        FilePath = Path.Combine(Folder, FileName);
        BackupsFolder = Path.Combine(Folder, BackupsFolderName);
        this.logger = (logger ?? Log.Logger).ForContext<SessionService>();
        timer = new DelayTimer();
        timer.Elapsed += OnTimerElapsed;
        Application.SessionEnding += OnSessionEnding;
        Application.SessionEnded += OnSessionEnded;
    }

    /// <summary>Raised once Windows ends the session, just before the process ends.</summary>
    public event EventHandler? SessionEnded;

    /// <summary>The session folder.</summary>
    public string Folder { get; }

    /// <summary>The session file.</summary>
    public string FilePath { get; }

    /// <summary>The folder the backups are written to.</summary>
    public string BackupsFolder { get; }

    /// <summary>The windows whose session is kept, in the order they were opened.</summary>
    internal IReadOnlyList<MainWindow> Windows => windows;

    /// <summary>
    /// Whether the app is exiting or Windows is ending the session: the session is written, closing a
    /// window asks nothing and writes nothing more.
    /// </summary>
    internal bool IsExiting => isEnded;

    /// <summary>
    /// Whether the windows are being restored from the session: nothing is backed up in the background
    /// meanwhile, and a write, as when the user exits or Windows ends the session, deletes no backup,
    /// and keeps the tabs and windows not back yet as the session kept them (<see cref="ExpectRestore"/>),
    /// since they still need their backups. The app sets it around the restore. A window whose restore
    /// failed keeps those tabs from then on too.
    /// </summary>
    internal bool IsRestoring { get; set; }

    /// <summary>How many backups were written, for tests to tell a backup written from one left alone.</summary>
    internal int BackupsWritten => Volatile.Read(ref backupsWritten);

    /// <summary>Called before a page's text is taken for its backup, for tests to have it fail.</summary>
    internal Action<EditorPage>? BeforeCapture { get; set; }

    /// <summary>
    /// Called before a file of the session is written, with its path, for tests to have it fail; on any thread.
    /// </summary>
    internal Action<string>? BeforeWrite { get; set; }

    /// <summary>
    /// What starts each backup after <see cref="BackupInterval"/>: WxKit's timer, or one tests fire
    /// themselves. Setting it disposes the one before.
    /// </summary>
    internal IDelayTimer Timer {
        get => timer;
        set {
            ArgumentNullException.ThrowIfNull(value);
            var wasRunning = timer.IsRunning;
            timer.Elapsed -= OnTimerElapsed;
            timer.Dispose();
            timer = value;
            timer.Elapsed += OnTimerElapsed;
            if (wasRunning) {
                timer.Start(BackupInterval);
            }
        }
    }

    /// <summary>
    /// Reads the session file: the windows to open again, or null when there's none, it can't be
    /// read, or it doesn't parse, which sets it aside with its backups (<see cref="BrokenSuffix"/>).
    /// Leftover temporary files from a write that never finished are deleted.
    /// </summary>
    public SessionState? Load() {
        DeleteTemporaryFiles();
        byte[] bytes;
        try {
            bytes = File.ReadAllBytes(FilePath);
        } catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException) {
            logger.Information("No session at {Path}; starting with nothing to restore", FilePath);
            return null;
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Error(error, "Couldn't read the session {Path}; starting with nothing to restore, and it won't be overwritten", FilePath);
            writesBlocked = true;
            return null;
        }

        SessionState? read;
        try {
            read = JsonSerializer.Deserialize(bytes, SessionJsonContext.Readable.SessionState);
        } catch (JsonException error) {
            logger.Error(error, "The session {Path} doesn't parse", FilePath);
            read = null;
        }

        if (read is null) {
            SetBrokenSessionAside();
            return null;
        }

        var state = Normalize(read);
        lock (gate) {
            foreach (var tab in state.Windows.SelectMany(window => window.Tabs)) {
                if (tab.Backup is { } backup) {
                    deletableBackups.Add(backup);
                }
            }
        }

        logger.Information("Read the session {Path}: {Windows} windows", FilePath, state.Windows.Count);
        return state;
    }

    /// <summary>
    /// The text of the backup <paramref name="name"/>, as the session names it; null when it isn't
    /// there or can't be read, which is logged.
    /// </summary>
    /// <exception cref="OutOfMemoryException">It's a large one, and there's too little memory.</exception>
    public string? ReadBackup(string name) {
        ArgumentException.ThrowIfNullOrEmpty(name);

        if (!IsBackupName(name)) {
            logger.Warning("Not reading the backup {Name}: it isn't a backup's name", name);
            return null;
        }

        var path = Path.Combine(BackupsFolder, name);
        try {
            return File.ReadAllText(path, BackupEncoding);
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Warning(error, "Couldn't read the backup {Path}", path);
            return null;
        }
    }

    /// <summary>
    /// Whether the backup <paramref name="name"/>, as the session names it, is on disk, read or not, or may be: false only
    /// when Windows says that it, or its folder, isn't there. One that didn't come back is kept
    /// (<see cref="KeepForLater"/>), or the next write would name it no more, and delete it once it can be reached again.
    /// </summary>
    public bool HasBackup(string name) =>
        IsBackupName(name) && PathPresence.MayBeThere(Path.Combine(BackupsFolder, name));

    /// <summary>
    /// Keeps the session of <paramref name="window"/>, until it's destroyed: its tabs are backed up
    /// with the others, and File, New Window gives the new window to the session too. Starts the
    /// backups' timer.
    /// </summary>
    internal void Attach(MainWindow window) {
        ArgumentNullException.ThrowIfNull(window);
        if (windows.Contains(window)) {
            return;
        }

        windows.Add(window);
        windowIds[window] = NewId();
        window.Session = this;
        window.Disposed += (_, _) => Forget(window);
        if (!isEnded && !timer.IsRunning) {
            timer.Start(BackupInterval);
        }
    }

    /// <summary>
    /// <paramref name="window"/>, which the session keeps, is to be restored as <paramref name="state"/>:
    /// until it's done (<see cref="FinishRestore"/>), the session written keeps what isn't back yet as
    /// the session kept it, and a window whose tabs haven't begun coming back as it was.
    /// </summary>
    /// <returns>Where the window tells how far its restore has come.</returns>
    internal RestoreProgress ExpectRestore(MainWindow window, WindowState state) {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(state);

        RestoreProgress progress = new(state);
        restoring[window] = progress;
        return progress;
    }

    /// <summary>How far <paramref name="window"/>'s restore has come; null when it isn't being restored.</summary>
    internal RestoreProgress? RestoreProgressOf(MainWindow window) => restoring.GetValueOrDefault(window);

    /// <summary><paramref name="window"/> is restored: the session written keeps it as it shows.</summary>
    internal void FinishRestore(MainWindow window) => restoring.Remove(window);

    /// <summary>
    /// <paramref name="page"/> holds the text of the backup of <paramref name="tab"/>, restored and still
    /// unsaved: it keeps that backup until its text changes.
    /// </summary>
    internal void Adopt(EditorPage page, TabState tab) {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(tab);
        var name = tab.Backup ?? throw new ArgumentException("The tab has no backup.", nameof(tab));

        PageBackup backup = new() { Written = new WrittenBackup(tab, page.EditCount) };
        backup.Name(name, FileBehind.Of(page.Document));
        pageBackups[page] = backup;
    }

    /// <summary>
    /// The unsaved text of <paramref name="tab"/>, of <paramref name="window"/>, didn't come back: its backup couldn't be
    /// read, there was too little memory, or a tab has its file already. The backup is never deleted in this run, and every
    /// session written has the tab as it was, so the next start tries it again (<see cref="AddKeptTabs"/>).
    /// </summary>
    /// <param name="window">The window the tab was in.</param>
    /// <param name="tab">The tab as the session kept it, with its backup.</param>
    internal void KeepForLater(MainWindow window, TabState tab) {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(tab);
        var name = tab.Backup ?? throw new ArgumentException("The tab has no backup.", nameof(tab));

        lock (gate) {
            keptBackups.Add(name);
        }

        keptTabs.Add((window, tab));
        logger.Warning("Keeping the backup {Name}, which didn't come back, for a later start", name);
    }

    /// <summary>Whether <paramref name="window"/> is the only window left open.</summary>
    internal bool IsLastWindow(MainWindow window) =>
        windows.TrueForAll(other => ReferenceEquals(other, window) || !other.IsOpen);

    /// <summary>
    /// Writes the session in the background now, after any write under way: the tabs changed since
    /// their last backup, then the session file, then deletes the backups it no longer names.
    /// </summary>
    /// <returns>A task that completes once it's written, or at once when the app is exiting.</returns>
    internal Task BackUpAsync() {
        if (isEnded || isDisposed || writesBlocked || IsRestoring) {
            return Task.CompletedTask;
        }

        var (state, backups, _) = Capture();
        var previous = writing;
        writing = Task.Run(async () => {
            await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            Write(state, backups, deletesStale: true);
        });
        return writing;
    }

    /// <summary>
    /// Writes the session now, on the GUI thread, once any write under way is done: what exiting
    /// needs, and nothing after it must wait.
    /// </summary>
    /// <returns>
    /// Whether every backup and the session file were written, or were already as exiting wrote them;
    /// false when the session may not be written in this run (one that couldn't be read, or set
    /// aside), a file couldn't be written, or there was too little memory for a tab's text.
    /// </returns>
    internal bool WriteNow() {
        if (isEnded) {
            return true;
        }

        if (isDisposed || writesBlocked) {
            return false;
        }

        WaitForWriting();
        var (state, backups, isComplete) = Capture();
        return Write(state, backups, deletesStale: !IsRestoring) && isComplete;
    }

    /// <summary>
    /// Exiting, as the last window closes: writes every backup and the session at once, without
    /// asking, and nothing after; the backups' timer stops. When they couldn't all be written, nothing
    /// ends: the window must ask about its unsaved tabs, which wouldn't come back.
    /// </summary>
    /// <returns>Whether the session, every unsaved tab's backup with it, is kept.</returns>
    internal bool Exit() {
        if (isEnded) {
            return true;
        }

        if (!WriteNow()) {
            logger.Warning("Couldn't keep the session on exiting; the windows ask about their unsaved tabs");
            return false;
        }

        isEnded = true;
        timer.Stop();
        logger.Information("Exiting: the session and {Backups} backups are kept", pageBackups.Count);
        return true;
    }

    /// <summary>
    /// File, Exit: <see cref="Exit"/>, then closes every window, none asking. When the session couldn't
    /// be kept, each window asks about its unsaved tabs instead, one after the other, as closing it
    /// alone does (<see cref="MainWindow.ConfirmCloseAsync"/>); Cancel in one keeps it and every window
    /// after it open.
    /// </summary>
    /// <returns>A task that completes once every window closed, or one stayed open.</returns>
    internal async Task ExitAllAsync() {
        if (Exit()) {
            foreach (var window in windows.ToList()) {
                if (!window.IsDisposed) {
                    window.Close(force: true);
                }
            }

            return;
        }

        foreach (var window in windows.ToList()) {
            if (window.IsOpen && !await window.ConfirmCloseAsync()) {
                return;
            }
        }
    }

    /// <summary>
    /// Windows asks whether the session may end: the session is written at once, and the end allowed
    /// with every window left open, since wxWidgets would close them otherwise, and another program may
    /// still refuse. Shows nothing.
    /// </summary>
    private void OnSessionEnding(object? sender, SessionEndingEventArgs e) {
        if (windows.Count == 0) {
            return;
        }

        e.Handled = true;
        if (!isEnded) {
            logger.Information("Windows asks to end the session");
            WriteNow();
        }
    }

    /// <summary>Windows ends the session: the process ends as soon as every handler returned.</summary>
    private void OnSessionEnded(object? sender, SessionEndedEventArgs e) => EndSession();

    /// <summary>
    /// Writes the session as Windows ends it, with what was typed since it asked, or all of it when it
    /// ends without asking, as a forced shutdown may, and nothing after; shows nothing.
    /// </summary>
    internal void EndSession() {
        if (isEnded) {
            return;
        }

        WriteNow();
        isEnded = true;
        timer.Stop();
        logger.Information("Windows ends the session");
        SessionEnded?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>Stops the backups' timer and waits for a write under way.</summary>
    public void Dispose() {
        if (isDisposed) {
            return;
        }

        timer.Stop();
        timer.Elapsed -= OnTimerElapsed;
        timer.Dispose();
        WaitForWriting();
        isDisposed = true;
        Application.SessionEnding -= OnSessionEnding;
        Application.SessionEnded -= OnSessionEnded;
    }

    /// <summary>
    /// <paramref name="state"/> as the app can use it: every null list empty, every null window or tab
    /// left out, numbers out of range put back, an unknown line ending LF, and a backup whose name
    /// isn't a plain file name in the backups folder dropped.
    /// </summary>
    internal static SessionState Normalize(SessionState state) {
        ArgumentNullException.ThrowIfNull(state);

        List<WindowState> windowStates = [];
        foreach (var window in state.Windows ?? []) {
            if (window is null) {
                continue;
            }

            List<TabState> tabs = [];
            foreach (var tab in window.Tabs ?? []) {
                if (tab is null || (tab.Path is null && String.IsNullOrWhiteSpace(tab.UntitledName) && tab.Backup is null)) {
                    continue;
                }

                tabs.Add(tab with {
                    Path = String.IsNullOrWhiteSpace(tab.Path) ? null : tab.Path,
                    UntitledName = String.IsNullOrWhiteSpace(tab.UntitledName) ? null : tab.UntitledName,
                    CodePage = tab.CodePage > 0 ? tab.CodePage : CodePage.Utf8,
                    LineEnding = Enum.IsDefined(tab.LineEnding) ? tab.LineEnding : default,
                    Language = String.IsNullOrWhiteSpace(tab.Language) ? null : tab.Language,
                    SelectionStart = Math.Max(0, tab.SelectionStart),
                    SelectionLength = Math.Max(0, tab.SelectionLength),
                    FirstVisibleLine = Math.Max(0, tab.FirstVisibleLine),
                    Backup = tab.Backup is { } backup && IsBackupName(backup) ? backup : null,
                });
            }

            windowStates.Add(window with {
                Folder = String.IsNullOrWhiteSpace(window.Folder) ? null : window.Folder,
                Geometry = String.IsNullOrWhiteSpace(window.Geometry) ? null : window.Geometry,
                ExplorerWidth = window.ExplorerWidth is > 0 ? window.ExplorerWidth : null,
                // A page no longer there is the window's to put right, which knows its pages.
                BottomPaneHeight = window.BottomPaneHeight is > 0 and <= MaximumPaneHeight ? window.BottomPaneHeight : null,
                BottomPanePage = String.IsNullOrWhiteSpace(window.BottomPanePage) ? null : window.BottomPanePage,
                Search = window.Search is { } search
                    ? search with {
                        Text = search.Text ?? String.Empty,
                        Include = search.Include ?? String.Empty,
                        Exclude = search.Exclude ?? String.Empty,
                    }
                    : null,
                Tabs = tabs,
                ActiveTab = window.ActiveTab >= 0 && window.ActiveTab < tabs.Count ? window.ActiveTab : tabs.Count - 1,
                RecentlyUsed = [
                    .. (window.RecentlyUsed ?? []).Where(index => index >= 0 && index < tabs.Count).Distinct(),
                ],
            });
        }

        return state with { Windows = windowStates };
    }

    /// <summary>
    /// Whether <paramref name="name"/> can be a backup's name: a plain file name, with the backups'
    /// extension, so a session edited by hand can't point outside the backups folder.
    /// </summary>
    internal static bool IsBackupName(string name) =>
        !String.IsNullOrWhiteSpace(name)
        && String.Equals(Path.GetFileName(name), name, StringComparison.Ordinal)
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && name.EndsWith(BackupExtension, StringComparison.OrdinalIgnoreCase)
        && name.Length > BackupExtension.Length;

    /// <summary>A new short ID for a window's or a tab's backups.</summary>
    private static string NewId() => Guid.NewGuid().ToString("N")[..12];

    /// <summary>
    /// Takes the session as the windows show it now, on the GUI thread: each window's state, and the
    /// text of each modified tab whose backup isn't up to date. A tab there's too little memory for keeps
    /// the backup before.
    /// </summary>
    /// <returns>
    /// The session, what to keep for each modified tab, by the backup's name the session gives it, and whether every text
    /// that needs a backup is there.
    /// </returns>
    private (SessionState State, Dictionary<string, BackupText> Backups, bool IsComplete) Capture() {
        var isComplete = true;
        List<WindowState> states = [];
        List<MainWindow> captured = [];
        Dictionary<string, BackupText> backups = new(StringComparer.OrdinalIgnoreCase);
        HashSet<EditorPage> modified = [];

        foreach (var window in windows) {
            if (window.IsDisposed) {
                continue;
            }

            var windowId = windowIds[window];
            captured.Add(window);
            states.Add(window.CaptureState(restoring.GetValueOrDefault(window), page => {
                if (!page.Document.IsModified || !page.Document.CanSave) {
                    return null;
                }

                modified.Add(page);
                if (!pageBackups.TryGetValue(page, out var backup)) {
                    backup = new PageBackup();
                    pageBackups[page] = backup;
                }

                // Saved, renamed or loaded again since: the backup on disk stays with what it was made against.
                var file = FileBehind.Of(page.Document);
                if (backup.File != file) {
                    backup.Name($"{windowId}-{NewId()}{BackupExtension}", file);
                }

                string? text = null;
                if (!backup.IsWritten(backup.FileName, page.EditCount)) {
                    try {
                        BeforeCapture?.Invoke(page);
                        text = page.Text;
                    } catch (OutOfMemoryException error) {
                        logger.Error(error, "Not backing up {Tab}: too little memory; its backup before stays", page.DocumentName);
                        isComplete = false;
                    }
                }

                backups.Add(backup.FileName, new BackupText(backup, text, page.EditCount));
                return backup.FileName;
            }));
        }

        // A page saved, or closed, since: its backup goes with the next write, and a new change gets a new one.
        foreach (var page in pageBackups.Keys.Where(page => !modified.Contains(page)).ToList()) {
            pageBackups.Remove(page);
        }

        AddKeptTabs(states, captured);
        return (new SessionState { Windows = states }, backups, isComplete);
    }

    /// <summary>
    /// Puts the tabs whose unsaved text didn't come back into <paramref name="states"/>, each in its window, or in the
    /// first once that is gone: in the place of a tab that shows the same document with no unsaved text, which would have
    /// its file at the next start, or else after the others. With no window left, as after the last closed because the
    /// session couldn't all be written, they get one of their own, or the session written then would name them nowhere.
    /// </summary>
    /// <param name="states">The windows as they show now.</param>
    /// <param name="captured">The window of each.</param>
    private void AddKeptTabs(List<WindowState> states, List<MainWindow> captured) {
        if (keptTabs.Count == 0) {
            return;
        }

        if (states.Count == 0) {
            states.Add(new WindowState { ActiveTab = 0 });
        }

        foreach (var (window, tab) in keptTabs) {
            var index = Math.Max(0, captured.IndexOf(window));
            List<TabState> tabs = [.. states[index].Tabs];
            var stand = tabs.FindIndex(shown => shown.Backup is null
                && String.Equals(shown.Path, tab.Path, StringComparison.OrdinalIgnoreCase)
                && String.Equals(shown.UntitledName, tab.UntitledName, StringComparison.Ordinal));
            if (stand >= 0) {
                tabs[stand] = tab;
            } else {
                tabs.Add(tab);
            }

            states[index] = states[index] with { Tabs = tabs };
        }
    }

    /// <summary>
    /// Writes <paramref name="backups"/>, then the session file for <paramref name="state"/>, then,
    /// when <paramref name="deletesStale"/>, deletes the backups the session file before named and
    /// this one doesn't. A tab whose backup fails keeps the one before, with what that was made against
    /// (<see cref="KeepBackup"/>); a session file that fails keeps the one before, and every backup it names.
    /// </summary>
    /// <returns>Whether every backup and the session file were written.</returns>
    private bool Write(SessionState state, Dictionary<string, BackupText> backups, bool deletesStale) {
        if (backups.Values.Any(backup => backup.Text is not null)) {
            try {
                Directory.CreateDirectory(BackupsFolder);
            } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
                logger.Error(error, "Couldn't create the backups folder {Folder}", BackupsFolder);
            }
        }

        var isEveryBackupWritten = true;
        List<WindowState> written = [];
        foreach (var window in state.Windows) {
            List<TabState> tabs = [];
            foreach (var tab in window.Tabs) {
                if (tab.Backup is { } name && backups.TryGetValue(name, out var backup)) {
                    var (kept, isWritten) = KeepBackup(tab, backup);
                    tabs.Add(kept);
                    isEveryBackupWritten &= isWritten;
                } else {
                    tabs.Add(tab);
                }
            }

            written.Add(window with { Tabs = tabs });
        }

        state = state with { Windows = written };
        if (!WriteFile(FilePath, () => JsonSerializer.SerializeToUtf8Bytes(state, SessionJsonContext.Readable.SessionState))) {
            return false;
        }

        HashSet<string> referenced = new(
            state.Windows.SelectMany(window => window.Tabs).Select(tab => tab.Backup).OfType<string>(),
            StringComparer.OrdinalIgnoreCase
        );
        List<string> stale;
        lock (gate) {
            stale = deletesStale
                ? [.. deletableBackups.Where(name => !referenced.Contains(name) && !keptBackups.Contains(name))]
                : [];
            if (deletesStale) {
                deletableBackups.Clear();
            }

            deletableBackups.UnionWith(referenced);
        }

        foreach (var name in stale) {
            var path = Path.Combine(BackupsFolder, name);
            try {
                File.Delete(path);
            } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
                logger.Warning(error, "Couldn't delete the backup {Path}, no longer needed", path);
            }
        }

        return isEveryBackupWritten;
    }

    /// <summary>
    /// Writes <paramref name="backup"/> as <paramref name="tab"/> names it, unless it's on disk already.
    /// </summary>
    /// <returns>
    /// The tab for the session file: as it is once its text is kept; otherwise with the backup before, and what the document
    /// knew of its file, its format and the selection in that text then; or with none when there's none before. And whether
    /// no write failed.
    /// </returns>
    private (TabState Tab, bool IsWritten) KeepBackup(TabState tab, BackupText backup) {
        var name = tab.Backup!;
        if (backup.Backup.IsWritten(name, backup.EditCount)) {
            return (tab, true);
        }

        if (backup.Text is { } text && WriteFile(Path.Combine(BackupsFolder, name), () => BackupEncoding.GetBytes(text))) {
            lock (gate) {
                deletableBackups.Add(name);
            }

            backup.Backup.Written = new WrittenBackup(tab, backup.EditCount);
            Interlocked.Increment(ref backupsWritten);
            return (tab, true);
        }

        var kept = backup.Backup.Written is { Tab: var before }
            // Its path stays: renamed, the file is still the one; saved elsewhere, the other file isn't what's kept here,
            // so the user is asked.
            ? tab with {
                CodePage = before.CodePage,
                ByteOrderMark = before.ByteOrderMark,
                LineEnding = before.LineEnding,
                SelectionStart = before.SelectionStart,
                SelectionLength = before.SelectionLength,
                FirstVisibleLine = before.FirstVisibleLine,
                Backup = before.Backup,
                DiskContent = before.DiskContent,
                Lossy = before.Lossy,
            }
            : tab with { Backup = null };
        // A text that couldn't be taken was logged, and told of, as it was.
        return (kept, backup.Text is null);
    }

    /// <summary>
    /// Writes what <paramref name="content"/> makes to <paramref name="path"/> through a temporary file
    /// (<see cref="SafeFileWriter"/>); a failure, too little memory included, leaves the file before whole.
    /// </summary>
    /// <returns>Whether it was written; a failure is logged.</returns>
    private bool WriteFile(string path, Func<byte[]> content) {
        try {
            BeforeWrite?.Invoke(path);
            SafeFileWriter.Write(path, content(), logger);
            return true;
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException or OutOfMemoryException) {
            logger.Error(error, "Couldn't write {Path}; the one before stays", path);
            return false;
        }
    }

    /// <summary>
    /// Renames a session file that doesn't parse to <c>session.json.bad</c>, and its backups folder to
    /// <c>backups.bad</c>, each replacing an older one, so the text they hold is kept for the user to
    /// find; nothing restores from them. Backups that can't be renamed now stay where they are, and the older ones too.
    /// </summary>
    private void SetBrokenSessionAside() {
        var brokenPath = FilePath + BrokenSuffix;
        try {
            File.Move(FilePath, brokenPath, overwrite: true);
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Error(error, "Couldn't rename the broken session {Path}; it won't be overwritten", FilePath);
            writesBlocked = true;
            return;
        }

        var brokenBackups = BackupsFolder + BrokenSuffix;
        try {
            if (PathPresence.MayBeThere(BackupsFolder)) {
                // Out of the way first, and deleted only once others are in its place.
                var older = PathPresence.MayBeThere(brokenBackups) ? $"{brokenBackups}.{NewId()}" : null;
                if (older is not null) {
                    Directory.Move(brokenBackups, older);
                }

                try {
                    Directory.Move(BackupsFolder, brokenBackups);
                } catch (Exception error) when (older is not null && error is IOException or UnauthorizedAccessException) {
                    Directory.Move(older, brokenBackups);
                    throw;
                }

                if (older is not null) {
                    Directory.Delete(older, recursive: true);
                }
            }
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
            logger.Error(error, "Couldn't set the backups of the broken session aside as {Folder}", brokenBackups);
        }

        logger.Warning(
            "The broken session is kept as {BrokenPath}, its backups as {BrokenBackups}; starting with nothing to restore",
            brokenPath,
            brokenBackups
        );
    }

    /// <summary>Deletes temporary files a write left when the app ended in the middle of it.</summary>
    private void DeleteTemporaryFiles() {
        foreach (var folder in new[] { Folder, BackupsFolder }) {
            if (!Directory.Exists(folder)) {
                continue;
            }

            try {
                foreach (var path in Directory.EnumerateFiles(folder, "*" + SafeFileWriter.TemporarySuffix)) {
                    File.Delete(path);
                }
            } catch (Exception error) when (error is IOException or UnauthorizedAccessException) {
                logger.Warning(error, "Couldn't delete the temporary files in {Folder}", folder);
            }
        }
    }

    /// <summary>Waits for the write under way, if any; what it failed with was logged there.</summary>
    private void WaitForWriting() {
        try {
            writing.Wait();
        } catch (AggregateException error) {
            logger.Error(error, "A backup of the session failed");
        }

        writing = Task.CompletedTask;
    }

    /// <summary>
    /// After <paramref name="window"/> was destroyed: its session is no longer kept, and, unless the
    /// app is exiting, the session is written without it.
    /// </summary>
    private void Forget(MainWindow window) {
        if (!windows.Remove(window)) {
            return;
        }

        windowIds.Remove(window);
        if (restoring.Remove(window, out var progress) && !IsExiting) {
            // Closing it asked about the changes of the tabs that were back, not about these.
            foreach (var tab in progress.NotBackYet.Where(tab => tab.Backup is { } backup && HasBackup(backup))) {
                KeepForLater(window, tab);
            }
        }

        if (isDisposed) {
            return;
        }

        if (!IsExiting) {
            _ = BackUpAsync();
        }

        if (windows.Count == 0) {
            timer.Stop();
        }
    }

    /// <summary>The backups' timer: the changed tabs are backed up, and it starts again.</summary>
    private void OnTimerElapsed(object? sender, EventArgs e) {
        if (IsExiting || isDisposed) {
            return;
        }

        try {
            _ = BackUpAsync();
        } finally {
            // Whatever failed: the timer runs once, and nothing else would start it again.
            timer.Start(BackupInterval);
        }
    }
}
