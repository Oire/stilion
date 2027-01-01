using Oire.Stilion.Engine.Ignoring;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Notifications;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils;
using Serilog;
using WxKit;
using static Oire.Stilion.Utils.Translation;
using CodePage = Oire.Stilion.Engine.Utils.Constants.CodePage;

namespace Oire.Stilion.Documents;

/// <summary>
/// Follows the files of a window's documents on disk: a file another program changed is reloaded, or,
/// while its document has unsaved changes, the user is asked whether to reload it; a file deleted
/// keeps its tab and text.
/// </summary>
/// <remarks>
/// <para>
/// A file in the open folder is followed through the explorer's watch of the folder, whose batches
/// the window passes on (<see cref="ApplyChangesAsync"/>); any other file through a watch of its own
/// folder without its subfolders, one for all the documents in it, started when the first opens and
/// stopped when the last closes, whose changes touch only the files open there
/// (<see cref="ApplyFolderChangesAsync"/>), so a file opened from the root of a drive, or from a busy
/// folder such as Downloads, doesn't watch everything under it. A watch's <see cref="WorkspaceChangeKind.Changed"/> means only that something is at the
/// path now, and a rename or a rescan may touch a file too, so a document whose file a change touches
/// is checked on disk: nothing there is a deletion; anything else is read, and what the app last read
/// or wrote (<see cref="Document.DiskContent"/>), its own save above all, is no change. Checks run one
/// after the other, in the order the changes came.
/// </para>
/// <para>
/// A document with no unsaved changes is reloaded at once, without a word
/// (<see cref="DocumentService.Reload"/>): the caret stays on its text line and column, the view on its
/// first line, and Undo takes the reload back. A deleted file's document is marked modified and
/// "(deleted)" at once (<see cref="DocumentService.MarkDeletedOnDisk"/>). What the user must hear, a
/// deletion, or a change to a document with unsaved changes, which asks "X changed on disk. Reload it
/// and lose your changes?" (Escape and Enter are No), waits until the document's tab is current and
/// its window active (<see cref="CanTellNow"/>): it never comes while the user works in another tab,
/// another window, or a dialog. It's said or asked once; answered no, the file as it is now counts as
/// known, and a save writes the document's text over it. A save by hand while the question waits, as
/// Save All or closing the window makes of a tab in the background, shows the tab and asks whether to
/// save over the file first (<see cref="DocumentService.HasDiskQuestion"/>); the question waits on
/// while the save writes, and the save's end forgets it.
/// </para>
/// <para>
/// A file that can't be loaded again, because it's over <see cref="DocumentService.ReloadLimitOf"/> or there's too little
/// memory, leaves its tab with an older text, which nothing else would tell: a notification does, once for each document,
/// and has Reload to try again (<see cref="DocumentService.ReloadAsync"/>). It goes once the document is loaded again or
/// saved, its tab closes, or the file is gone or back as it was. The files after it are checked all the same.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class DiskChangeWatcher: IDisposable {
    private readonly EditorTabs tabs;
    private readonly DocumentService documents;
    private readonly NotificationCenter notifications;
    private readonly INotificationWindow window;
    private readonly ILogger logger = Log.ForContext<DiskChangeWatcher>();

    /// <summary>The watches of the folders of documents outside the open folder, by <see cref="KeyOf"/>.</summary>
    private readonly Dictionary<string, IWorkspaceWatch> watches = new(StringComparer.Ordinal);

    /// <summary>
    /// The folders, by <see cref="KeyOf"/>, whose watch couldn't start, so it isn't tried again at each
    /// change of the tabs.
    /// </summary>
    private readonly HashSet<string> unwatchable = new(StringComparer.Ordinal);

    /// <summary>What waits to be told or asked about, for each page.</summary>
    private readonly Dictionary<EditorPage, DiskNotice> notices = [];

    /// <summary>
    /// The pages whose file changed and couldn't be loaded again, each with the notification that says so, dismissed by the
    /// user or not, and what the document knew of its file then.
    /// </summary>
    private readonly Dictionary<EditorPage, (Notification Notification, ContentFingerprint? Known)> outdated = [];

    private readonly CancellationTokenSource stopping = new();
    private readonly SerialTasks checking = new();
    private IWorkspace? folder;
    private EditorPage? askingAbout;
    private bool isAsking;
    private bool isDisposed;

    /// <summary>
    /// Follows on disk the files of <paramref name="tabs"/>' documents, which <paramref name="documents"/>
    /// reloads, telling of one that can't be through <paramref name="notifications"/>, as one of
    /// <paramref name="window"/>, which the documents are in.
    /// </summary>
    public DiskChangeWatcher(
        EditorTabs tabs,
        DocumentService documents,
        NotificationCenter notifications,
        INotificationWindow window
    ) {
        ArgumentNullException.ThrowIfNull(tabs);
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(notifications);
        ArgumentNullException.ThrowIfNull(window);

        this.tabs = tabs;
        this.documents = documents;
        this.notifications = notifications;
        this.window = window;
        // A page added or closed, or its file given, renamed or saved elsewhere, changes what's watched.
        tabs.PagesChanged += OnPagesChanged;
        documents.DocumentChanged += OnDocumentChanged;
        documents.Saved += OnSaved;
        // A page with something to tell may have become current.
        tabs.CurrentChanged += OnCurrentChanged;
    }

    /// <summary>
    /// The open folder, whose files are followed through the explorer's watch of it
    /// (<see cref="ApplyChangesAsync"/>); null while no folder is open, or the explorer couldn't watch
    /// it, and then every file is followed through a watch of its own folder.
    /// </summary>
    internal IWorkspace? Folder {
        get => folder;
        set {
            folder = value;
            Refresh();
        }
    }

    /// <summary>
    /// Whether what waits for the current page may be said or asked now: the window sets it to whether
    /// it's the active window, which it isn't while a dialog of its own is shown, and calls
    /// <see cref="ShowNoticeLater"/> when it becomes active again. Tests, whose windows are never
    /// active, replace it.
    /// </summary>
    internal Func<bool> CanTellNow { get; set; } = static () => true;

    /// <summary>The folders watched for documents outside the open folder.</summary>
    internal IReadOnlyList<string> WatchedFolders => [.. watches.Values.Select(watch => watch.Folder)];

    /// <summary>The watches of the folders of documents outside the open folder, for tests to listen to.</summary>
    internal IReadOnlyList<IWorkspaceWatch> Watches => [.. watches.Values];

    /// <summary>How many times a document's file was checked on disk, for tests to wait on.</summary>
    internal int ChecksDone { get; private set; }

    /// <summary>Whether something waits to be told or asked about <paramref name="page"/>.</summary>
    internal bool HasNotice(EditorPage page) => notices.ContainsKey(page);

    /// <summary>
    /// Whether the user has a question about <paramref name="page"/>'s file changed on disk to answer,
    /// waiting or asked now: the answer decides what its file holds, so it doesn't save itself meanwhile.
    /// </summary>
    internal bool HasQuestion(EditorPage page) =>
        ReferenceEquals(askingAbout, page) || (notices.TryGetValue(page, out var notice) && !notice.IsDeleted);

    /// <summary>
    /// Checks on disk, after the checks before them, the files of the documents
    /// <paramref name="changes"/>, from a watch of <paramref name="workspace"/>, touch: those
    /// at a changed path, the old path of a rename included, or under one, a rescanned folder above all.
    /// </summary>
    /// <returns>A task that completes once they're checked.</returns>
    internal Task ApplyChangesAsync(IWorkspace workspace, IReadOnlyList<WorkspaceChange> changes) {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentNullException.ThrowIfNull(changes);

        return CheckInOrderAsync(PagesTouched(workspace, changes));
    }

    /// <summary>
    /// Checks on disk, after the checks before them, the files of the documents directly in
    /// <paramref name="folder"/>, of <paramref name="workspace"/>, that
    /// <paramref name="changes"/> from a watch of that folder without its subfolders touch: a file
    /// at a changed path, or every one of them for a rescan. A subfolder's own change touches no file
    /// under it: those have a watch of their own folder.
    /// </summary>
    /// <returns>A task that completes once they're checked.</returns>
    internal Task ApplyFolderChangesAsync(IWorkspace workspace, string folder, IReadOnlyList<WorkspaceChange> changes) {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(changes);

        var key = KeyOf(workspace, folder);
        return CheckInOrderAsync([
            .. PagesTouched(workspace, changes).Where(page =>
                page.Document is { Workspace: { } own, Path: { } path }
                    && own.GetParent(path) is { } parent
                    && KeyOf(workspace, parent) == key
            ),
        ]);
    }

    /// <summary>
    /// Checks on disk, after the checks before them, the files of <paramref name="pages"/>, as a change
    /// touching them would: for tabs the session restored from their backups, whose files may have
    /// changed, or gone, since.
    /// </summary>
    /// <returns>A task that completes once they're checked.</returns>
    internal Task CheckFilesAsync(IEnumerable<EditorPage> pages) {
        ArgumentNullException.ThrowIfNull(pages);

        return CheckInOrderAsync([.. pages.Where(page => page.Document is { IsUntitled: false })]);
    }

    /// <summary>Checks <paramref name="pages"/>' files on disk, one after the other, after the checks before them.</summary>
    private Task CheckInOrderAsync(List<EditorPage> pages) {
        if (pages.Count == 0) {
            return Task.CompletedTask;
        }

        return checking.Run(async () => {
            foreach (var page in pages) {
                await CheckAsync(page);
            }
        });
    }

    /// <summary>
    /// Says or asks what waits for the current page, if anything does and <see cref="CanTellNow"/>
    /// lets it: that its file was deleted, or, for a file changed while the document had unsaved
    /// changes, whether to reload it.
    /// </summary>
    internal void ShowNotice() {
        // Nor while a save writes the page's file, as after the user chose to save over the change:
        // its end decides what the file holds, and forgets the notice, or, failed, leaves it for later.
        if (isDisposed || isAsking || tabs.IsDisposed || tabs.Current is not { } page
            || !notices.ContainsKey(page) || page.Document.WritingContent is not null || !CanTellNow()) {
            return;
        }

        notices.Remove(page, out var notice);
        var document = page.Document;
        if (notice!.IsDeleted) {
            // Unless it was saved, or came back, since.
            if (document.IsDeletedFromDisk) {
                // TRANSLATORS: {0} is a file's name, here and wherever a sentence says what happened to a file.
                documents.Tell(_("{0} was deleted on disk. Its text stays open, unsaved.", document.Name));
            }

            return;
        }

        if (notice is not { File: { } file, Content: { } content } || document.IsKnownContent(content)) {
            return;
        }

        if (!document.IsModified) {
            Reload(page, file, content);
            return;
        }

        // Checked again once the user answers: a save under way may end while the question waits.
        var (workspace, path, known) = (document.Workspace, document.Path, document.DiskContent);
        bool isYes;
        isAsking = true;
        askingAbout = page;
        try {
            isYes = documents.Ask(new Question(
                // TRANSLATORS: {0} is a file's name. The buttons are Reload and Keep My Changes.
                _("{0} changed on disk. Reload it and lose your changes?", document.Name),
                QuestionButtons.Reload,
                IsNoDefault: true
            ));
        } finally {
            isAsking = false;
            askingAbout = null;
        }

        // Closed, saved, renamed or reloaded while the question waited: what it asked about is over.
        if (page.IsDisposed || !tabs.Pages.Contains(page) || document.IsKnownContent(content)
            || document.DiskContent != known || workspace is null || path is null
            || !document.IsFile(workspace.Kind, path)) {
            return;
        }

        if (isYes) {
            Reload(page, file, content);
        } else {
            // Not asked again for the same file; a save writes the document's text over it.
            document.DiskContent = content;
            logger.Information("Keeping the changes to {Path} over the file changed on disk", document.Path);
        }
    }

    /// <summary>
    /// <see cref="ShowNotice"/> once the event being handled is done: after the current page changed,
    /// or the window became active.
    /// </summary>
    internal void ShowNoticeLater() {
        if (isDisposed || notices.Count == 0) {
            return;
        }

        // Not posted when the application is exiting.
        Application.TryPost(ShowNotice);
    }

    /// <summary>Stops every watch and every check.</summary>
    public void Dispose() {
        if (isDisposed) {
            return;
        }

        isDisposed = true;
        tabs.PagesChanged -= OnPagesChanged;
        tabs.CurrentChanged -= OnCurrentChanged;
        documents.DocumentChanged -= OnDocumentChanged;
        documents.Saved -= OnSaved;
        stopping.Cancel();
        stopping.Dispose();
        foreach (var watch in watches.Values) {
            watch.Dispose();
        }

        watches.Clear();
        notices.Clear();
        // The window's notifications go with it.
        outdated.Clear();
    }

    /// <summary>
    /// The code page a reloaded file is read in: a legacy one the document has, chosen or guessed,
    /// which the bytes can't tell; for a UTF-8 or UTF-16 document none, so the file's own byte order
    /// mark, or the lack of one, says it, as when it opened.
    /// </summary>
    internal static int? ReloadCodePage(TextFileFormat format) {
        ArgumentNullException.ThrowIfNull(format);

        return format.CodePage is CodePage.Utf8 or CodePage.Utf16LittleEndian or CodePage.Utf16BigEndian
            ? null
            : format.CodePage;
    }

    /// <summary>
    /// The key of <paramref name="path"/>, a folder, in <paramref name="workspace"/>: letter case left
    /// out where its file system ignores it (<see cref="IWorkspace.PathComparison"/>), a local one on
    /// Windows.
    /// </summary>
    private static string KeyOf(IWorkspace workspace, string path) =>
        $"{workspace.Kind}|{(workspace.PathComparison == StringComparison.OrdinalIgnoreCase ? path.ToUpperInvariant() : path)}";

    /// <summary>
    /// The pages whose files <paramref name="changes"/> touch: at a changed path, or under one, each
    /// page once, in the order of the tabs.
    /// </summary>
    private List<EditorPage> PagesTouched(IWorkspace watched, IReadOnlyList<WorkspaceChange> changes) {
        HashSet<string> changed = new(StringComparer.Ordinal);
        foreach (var change in changes) {
            changed.Add(KeyOf(watched, change.Path));
            if (change.OldPath is { } oldPath) {
                changed.Add(KeyOf(watched, oldPath));
            }
        }

        List<EditorPage> touched = [];
        foreach (var page in tabs.Pages) {
            if (page.Document is not { Workspace: { } workspace, Path: { } path } || workspace.Kind != watched.Kind) {
                continue;
            }

            // The file itself, or a folder it's in, at any depth.
            for (string? at = path; at is not null; at = workspace.GetParent(at)) {
                if (changed.Contains(KeyOf(watched, at))) {
                    touched.Add(page);
                    break;
                }
            }
        }

        return touched;
    }

    /// <summary>
    /// Checks <paramref name="page"/>'s file on disk: deleted, back, changed by someone else, or what
    /// the app last read or wrote; does what that calls for.
    /// </summary>
    private async Task CheckAsync(EditorPage page) {
        try {
            await CheckFileAsync(page);
        } catch (OutOfMemoryException error) {
            // Decoding it, above all. The files after it are checked still.
            TellOutdated(page, isTooLarge: false, error);
        } finally {
            ChecksDone++;
        }
    }

    private async Task CheckFileAsync(EditorPage page) {
        if (isDisposed || page.IsDisposed || page.Document is not { Workspace: { } workspace, Path: { } path } document) {
            return;
        }

        var codePage = ReloadCodePage(document.Format);
        DiskRead? read;
        ContentFingerprint? known;
        do {
            // Read here, on the GUI thread, which alone changes it; checked again once the file is read.
            known = document.DiskContent;
            var maximum = documents.ReloadLimitOf(document);
            read = await ReadAsync(workspace, path, maximum, codePage, known, document.WritingContent);
            // Closed, renamed or saved elsewhere meanwhile.
            if (read is null || isDisposed || page.IsDisposed || !document.IsFile(workspace.Kind, path)) {
                return;
            }

            // A save, a reload or an answer changed what the file is known to hold while it was read:
            // what was read may be older than that save, so it's read again.
        } while (document.DiskContent != known);

        if (read.IsGone) {
            ForgetOutdated(page);
            FollowDeletion(page);
            return;
        }

        if (read is not { Content: { } fingerprint, Bytes: { } bytes }) {
            // While a save writes the file, which takes the most memory, the change is most likely its own.
            if (read.IsOutOfMemory && document.WritingContent is not null) {
                return;
            }

            // What a question waiting would load is older than what's there now, and a file said to be deleted is back.
            notices.Remove(page);
            if (document.IsDeletedFromDisk) {
                documents.FollowReturn(page);
            }

            TellOutdated(page, isTooLarge: !read.IsOutOfMemory);
            return;
        }

        if (document.IsKnownContent(fingerprint)) {
            // Back as the app knew it, or the app's own save: nothing to reload, nothing to tell.
            notices.Remove(page);
            ForgetOutdated(page);
            if (document.IsDeletedFromDisk) {
                documents.FollowReturn(page);
            }

            return;
        }

        // Not decoded yet when it was known as it was read: a save since has written other bytes.
        var file = read.File ?? TextFileDecoder.Decode(bytes, codePage);
        if (document.IsDeletedFromDisk) {
            // Unmodified again when the user changed nothing since it went.
            documents.FollowReturn(page);
        }

        if (!document.IsModified) {
            notices.Remove(page);
            Reload(page, file, fingerprint);
            return;
        }

        logger.Information("{Path} changed on disk while its document had unsaved changes", path);
        // The question says it now, and can load the file.
        ForgetOutdated(page);
        notices[page] = new DiskNotice(file, fingerprint);
        ShowNotice();
    }

    /// <summary><see cref="DocumentService.Reload"/>, telling the user when there's too little memory for it.</summary>
    private void Reload(EditorPage page, DecodedTextFile file, ContentFingerprint content) {
        try {
            documents.Reload(page, file, content);
        } catch (OutOfMemoryException error) {
            TellOutdated(page, isTooLarge: false, error);
        }
    }

    /// <summary>
    /// <paramref name="page"/>'s file changed on disk and couldn't be loaded again, because it's too large
    /// (<paramref name="isTooLarge"/>) or there was too little memory: a notification says so, once until the document shows
    /// its file again, so a log that goes on growing isn't told of each time.
    /// </summary>
    internal void TellOutdated(EditorPage page, bool isTooLarge, OutOfMemoryException? error = null) {
        logger.Warning(
            error,
            isTooLarge
                ? "Not reloading {Path}, changed on disk: it's too large to load again by itself"
                : "Not reloading {Path}, changed on disk: too little memory",
            page.Document.Path
        );
        if (isDisposed || page.IsDisposed || !tabs.Pages.Contains(page) || outdated.ContainsKey(page)) {
            return;
        }

        Notification notification = new() {
            Message = isTooLarge
                // TRANSLATORS: {0} is a file's name. The notification has a button, Reload.
                ? _("{0} changed on disk, but it's too large to load again by itself, so its tab isn't up to date.", page.Document.Name)
                // TRANSLATORS: {0} is a file's name. The notification has a button, Reload.
                : _("{0} changed on disk, but there isn't enough memory to load it again, so its tab isn't up to date.", page.Document.Name),
            Severity = NotificationSeverity.Warning,
            Window = window,
            // It stays until the file is loaded: the user may cancel, and there may be too little memory still.
            Actions = [
                new NotificationAction(
                    // TRANSLATORS: Button: reads the file from the disk again.
                    _p("notifications page", "&Reload"),
                    async () => await documents.ReloadAsync(page),
                    dismisses: false
                ),
            ],
        };
        outdated.Add(page, (notification, page.Document.DiskContent));
        notifications.Post(notification);
    }

    /// <summary><paramref name="page"/>'s document has its file's text again, or the user is told otherwise: what said it hadn't goes.</summary>
    private void ForgetOutdated(EditorPage page) {
        if (outdated.Remove(page, out var told)) {
            notifications.Dismiss(told.Notification);
        }
    }

    /// <summary>
    /// Reads <paramref name="path"/> of <paramref name="workspace"/> on a thread pool thread, decoded
    /// in <paramref name="codePage"/> unless it's <paramref name="known"/> or
    /// <paramref name="writing"/>, as the app last read or is writing it.
    /// </summary>
    /// <returns>What's there, or null when it couldn't be read, or the watcher stopped.</returns>
    private async Task<DiskRead?> ReadAsync(
        IWorkspace workspace,
        string path,
        long maximum,
        int? codePage,
        ContentFingerprint? known,
        ContentFingerprint? writing
    ) {
        var token = stopping.Token;
        try {
            return await Task.Run(
                async () => {
                    var info = await workspace.GetInfoAsync(path, token).ConfigureAwait(false);
                    if (info is null || IgnoreRules.IsFolder(info.Kind)) {
                        return DiskRead.Gone;
                    }

                    // Too large to reload: the size alone says so, unless it may be the app's own save, which has no limit.
                    bool IsTooLarge(long size) => size > maximum && size != known?.Length && size != writing?.Length;
                    if (IsTooLarge(info.Size)) {
                        return DiskRead.TooLarge;
                    }

                    var bytes = await workspace.ReadFileAsync(path, token).ConfigureAwait(false);
                    if (IsTooLarge(bytes.LongLength)) {
                        return DiskRead.TooLarge;
                    }

                    var content = ContentFingerprint.Of(bytes);
                    // Decoded only when it's news: the app's own save is read back and left at that.
                    var isNews = content != known && content != writing;
                    if (isNews && bytes.LongLength > maximum) {
                        return DiskRead.TooLarge;
                    }

                    return new DiskRead(content, isNews ? TextFileDecoder.Decode(bytes, codePage) : null, bytes);
                },
                token
            );
        } catch (WorkspaceException error) when (error.Error == WorkspaceError.NotFound) {
            // Gone between asking and reading.
            return DiskRead.Gone;
        } catch (WorkspaceException error) {
            // Held by its writer, as it may be while it's written: the end of the write is a change too.
            logger.Debug(error, "Unable to read {Path} to check it on disk", path);
            return null;
        } catch (OutOfMemoryException error) {
            logger.Warning(error, "Too little memory to read {Path} to check it on disk", path);
            return DiskRead.OutOfMemory;
        } catch (OperationCanceledException) {
            return null;
        }
    }

    /// <summary>
    /// After <paramref name="page"/>'s file was found gone: the document keeps its text, marked
    /// modified and "(deleted)", and it's said once its tab is current; nothing more when it's marked
    /// already, as after the explorer deleted it.
    /// </summary>
    private void FollowDeletion(EditorPage page) {
        if (page.Document.IsDeletedFromDisk) {
            return;
        }

        documents.MarkDeletedOnDisk(page);
        notices[page] = DiskNotice.Deleted;
        ShowNotice();
    }

    /// <summary>
    /// Starts a watch of the folder of each document outside the open folder, one for all the
    /// documents in it, and stops those no document needs any more; forgets what waits for a page
    /// that closed.
    /// </summary>
    private void Refresh() {
        if (isDisposed) {
            return;
        }

        Dictionary<string, (IWorkspace Workspace, string Folder)> needed = new(StringComparer.Ordinal);
        foreach (var page in tabs.Pages) {
            if (page.Document is not { Workspace: { } workspace, Path: { } path }
                || (folder is { } open && open.Kind == workspace.Kind && open.IsUnder(path, open.Root))
                || workspace.GetParent(path) is not { } parent) {
                continue;
            }

            needed.TryAdd(KeyOf(workspace, parent), (workspace, parent));
        }

        foreach (var key in watches.Keys.Where(key => !needed.ContainsKey(key)).ToList()) {
            watches.Remove(key, out var watch);
            watch!.Dispose();
        }

        unwatchable.IntersectWith(needed.Keys);
        foreach (var (key, (workspace, parent)) in needed) {
            if (watches.ContainsKey(key) || unwatchable.Contains(key)) {
                continue;
            }

            try {
                // The folder's own entries alone: the files open there are all it's for.
                var watch = workspace.Watch(parent, includeSubfolders: false);
                watch.Changed += (sender, e) => OnWatchChanged(watch, workspace, parent, e);
                watches.Add(key, watch);
            } catch (WorkspaceException error) {
                unwatchable.Add(key);
                logger.Warning(error, "Unable to watch {Folder}; its open files won't follow changes on disk", parent);
            }
        }

        foreach (var page in notices.Keys.Where(page => !tabs.Pages.Contains(page)).ToList()) {
            notices.Remove(page);
        }

        foreach (var page in outdated.Keys.Where(page => !tabs.Pages.Contains(page)).ToList()) {
            ForgetOutdated(page);
        }
    }

    /// <summary>A batch from a watch of this watcher's own, on a thread pool thread: checked on the GUI thread.</summary>
    private void OnWatchChanged(IWorkspaceWatch watch, IWorkspace workspace, string parent, WorkspaceChangesEventArgs e) {
        var changes = e.Changes;
        // Not posted when the application is exiting.
        Application.TryPost(async () => {
            // Stopped since the batch was raised.
            if (!isDisposed && watches.ContainsValue(watch)) {
                await ApplyFolderChangesAsync(workspace, parent, changes);
            }
        });
    }

    private void OnPagesChanged(object? sender, EventArgs e) => Refresh();

    private void OnDocumentChanged(object? sender, EditorPage e) {
        // Loaded again, whoever did it.
        if (outdated.TryGetValue(e, out var told) && e.Document.DiskContent != told.Known) {
            ForgetOutdated(e);
        }

        Refresh();
    }

    private void OnCurrentChanged(object? sender, EventArgs e) => ShowNoticeLater();

    /// <summary>
    /// A save wrote the document's text over its file: what waited to be told or asked about it, a
    /// change on disk or a deletion, or was told of it, is over, and the file it read is older than the save.
    /// </summary>
    private void OnSaved(object? sender, EditorPage e) {
        notices.Remove(e);
        ForgetOutdated(e);
    }
}
