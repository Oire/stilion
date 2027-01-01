using System.Globalization;
using System.Text;
using Oire.Stilion.Engine.EditorConfig;
using Oire.Stilion.Engine.Ignoring;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Interop;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Session;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils;
using Serilog;
using WxKit;
using static Oire.Stilion.Utils.Translation;
using App = Oire.Stilion.Utils.Constants.App;
using FileLimit = Oire.Stilion.Engine.Utils.Constants.FileLimit;

namespace Oire.Stilion.Documents;

/// <summary>
/// Opens files into a window's tabs and saves them, through each document's workspace: the
/// encoding and the line endings a file was read with are the ones it's written back with, and
/// what the decoder found wrong is said or asked about.
/// </summary>
/// <remarks>
/// <para>
/// Opening reads and decodes off the GUI thread, and puts a large text into a page of its own, in pieces, before that
/// page shows (<see cref="EditorPage.FillAsync"/>); once it takes over a second, a dialog shows how far it has come, and
/// can cancel it (<see cref="Openings"/>). A binary file asks first, then opens read-only and
/// is never saved; a file over the large-file limit opens without coloring; a file over
/// <see cref="FileLimit.UnaskedMegabytes"/> asks first, and one over <see cref="MaximumFileMegabytes"/> doesn't open and
/// says why; a guessed encoding, and mixed line
/// endings, are said once. The file's <c>.editorconfig</c> files are read with it: they set its
/// indentation, and an empty file's line ending and encoding.
/// </para>
/// <para>
/// Saving clears the modified flag only once the write succeeded, and only if the text didn't
/// change meanwhile. Access denied offers Save As; any other failure is told in one sentence, and
/// the text stays. Text read with bytes its encoding couldn't hold, or holding characters the
/// encoding can't write, asks before it's saved. The text is written tidied as its
/// <c>.editorconfig</c> files, read again, say (<c>trim_trailing_whitespace</c>,
/// <c>insert_final_newline</c>), and once it's written the editor takes the same change, in one edit
/// Undo takes back; a failed save leaves the text as it was. An untitled document's first save takes
/// their line ending and encoding. A save by hand of a document whose file another program changed
/// since the app read it, a tab in the background included, shows that tab and asks before writing
/// over the file.
/// </para>
/// <para>
/// A save of its own, from <see cref="AutoSaver"/> (<see cref="SaveAutomaticallyAsync"/>), never asks
/// and never shows a message: it skips what would need a question, and gives back what failed. One
/// save of a document writes at a time: Save waits for an automatic save of the same document to
/// end, and an automatic save doesn't start while Save, Save As or a question of theirs is under way
/// (<see cref="IsSaving"/>). Reopen with Encoding waits for a save writing the document to end, and a
/// save begun while it reads the file waits for it. The modified flag is cleared only when no edit
/// came while the file was written (<see cref="EditorPage.EditCount"/>).
/// </para>
/// <para>
/// The questions, the messages and the file dialogs go through delegates tests replace, since the
/// dialogs wait for the user. Every member must be called on the GUI thread.
/// </para>
/// </remarks>
internal sealed class DocumentService {
    /// <summary>
    /// The largest file that opens, in megabytes: past it, RichEdit and the editor's change tracking may need more memory
    /// than there is (<see cref="FileLimit.MaximumMegabytes"/>).
    /// </summary>
    public const int MaximumFileMegabytes = FileLimit.MaximumMegabytes;

    /// <summary>A megabyte, in bytes.</summary>
    private const long Megabyte = 1024 * 1024;

    /// <summary>
    /// The fewest characters a text has to be put into its editor in pieces: a shorter one goes in whole in under half a
    /// second.
    /// </summary>
    private const int DefaultPiecewiseLength = 4 * 1024 * 1024;

    /// <summary>How long the GUI thread puts pieces in at once while the user may type in another tab.</summary>
    private static readonly TimeSpan BackgroundTurn = TimeSpan.FromMilliseconds(40);

    private readonly Window parent;
    private readonly EditorTabs tabs;
    private readonly IAnnouncer announcer;
    private readonly SettingsService settings;

    /// <summary>
    /// The pages Save, Save As, Save with Encoding or Reopen with Encoding is working on, with how
    /// many of them are (Save As runs inside Save), from their first question to their end.
    /// </summary>
    private readonly Dictionary<EditorPage, int> busy = [];

    /// <summary>The pages an automatic save is writing, each with the task that ends with it.</summary>
    private readonly Dictionary<EditorPage, Task> automaticWrites = [];

    /// <summary>
    /// The pages a save, by hand or automatic, is writing, or Reopen with Encoding is reading and
    /// showing, each with the task that ends with it: one at a time for each document
    /// (<see cref="WriteAsync"/>, <see cref="TakeTurn"/>).
    /// </summary>
    private readonly Dictionary<EditorPage, Task> writes = [];

    private ILogger logger = Log.ForContext<DocumentService>();

    /// <summary>Opens and saves the documents of <paramref name="tabs"/>, asking over <paramref name="parent"/>.</summary>
    /// <param name="parent">The window the questions and the file dialogs are shown over, and whose end cancels reading and writing.</param>
    /// <param name="tabs">The window's documents.</param>
    /// <param name="announcer">What the window announces through.</param>
    /// <param name="settings">The settings, read as they're needed: the large-file limit.</param>
    public DocumentService(Window parent, EditorTabs tabs, IAnnouncer announcer, SettingsService settings) {
        ArgumentNullException.ThrowIfNull(parent);
        ArgumentNullException.ThrowIfNull(tabs);
        ArgumentNullException.ThrowIfNull(announcer);
        ArgumentNullException.ThrowIfNull(settings);

        this.parent = parent;
        this.tabs = tabs;
        this.announcer = announcer;
        this.settings = settings;
        Openings = new FileOpenings(parent);
        ShowError = message => MessageBox.Show(
            message,
            App.Name,
            MessageDialogStyle.Ok | MessageDialogStyle.IconError,
            parent
        );
        Ask = question => QuestionDialog.Ask(parent, question);
        ChooseSavePath = ChooseSavePathInDialog;
        ChooseEncoding = (title, withByteOrderMarks, current) =>
            EncodingDialog.Ask(parent, title, withByteOrderMarks, current);
    }

    /// <summary>
    /// Raised after a document's file, format, language or modified flag changed other than by an
    /// edit, with its page: after it opened, was saved, reopened, or given other line endings.
    /// </summary>
    public event EventHandler<EditorPage>? DocumentChanged;

    /// <summary>Raised after a document's file was written, by any save, with its page.</summary>
    public event EventHandler<EditorPage>? Saved;

    /// <summary>Tells the user something went wrong; tests replace it, since it waits for the user.</summary>
    internal Action<string> ShowError { get; set; }

    /// <summary>
    /// What the service logs to: the app's log, or a test's own, so a test that fails on an error
    /// shown can say what was logged with it (a failed write's step and HRESULT).
    /// </summary>
    internal ILogger Logger {
        get => logger;
        set {
            ArgumentNullException.ThrowIfNull(value);
            logger = value;
        }
    }

    /// <summary>Puts a message in the status bar; the window sets it.</summary>
    internal Action<string> ShowMessage { get; set; } = static _ => { };

    /// <summary>
    /// Has a page's file checked on disk, as a change touching it would, so the user is told or
    /// asked: an automatic save found it changed or gone since the app last read or wrote it, and
    /// wrote nothing. The window sets it to its <see cref="DiskChangeWatcher"/>'s check.
    /// </summary>
    internal Action<EditorPage> CheckOnDisk { get; set; } = static _ => { };

    /// <summary>
    /// Whether the user has a question to answer about a page's file changed on disk while its
    /// document had unsaved changes: a save by hand asks before writing over that file. The window
    /// sets it to its <see cref="DiskChangeWatcher"/>'s <see cref="DiskChangeWatcher.HasQuestion"/>.
    /// </summary>
    internal Func<EditorPage, bool> HasDiskQuestion { get; set; } = static _ => false;

    /// <summary>Asks a question, saying whether the answer was yes; tests replace it, since it waits for the user.</summary>
    internal Func<Question, bool> Ask { get; set; }

    /// <summary>
    /// Asks where to save the document named so, starting in the folder given (null for none),
    /// and returns the path, or null when the user canceled; tests replace it, since the dialog
    /// waits for the user.
    /// </summary>
    internal Func<string?, string, string?> ChooseSavePath { get; set; }

    /// <summary>
    /// Asks for an encoding, with the dialog's title, whether UTF-8 with a byte order mark is listed
    /// apart, and the document's format, and returns it, or null when the user canceled; tests
    /// replace it, since the dialog waits for the user.
    /// </summary>
    internal Func<string, bool, TextFileFormat, EncodingChoice?> ChooseEncoding { get; set; }

    /// <summary>The files being opened, and the dialog that shows how far one that takes long has come.</summary>
    internal FileOpenings Openings { get; }

    /// <summary>The largest file that opens, in bytes; tests lower it.</summary>
    internal long MaximumFileBytes { get; set; } = MaximumFileMegabytes * Megabyte;

    /// <summary>The largest file that opens without asking first, in bytes; tests lower it.</summary>
    internal long UnaskedFileBytes { get; set; } = FileLimit.UnaskedMegabytes * Megabyte;

    /// <summary>The fewest characters a text has to be put into its editor in pieces; tests lower it.</summary>
    internal int PiecewiseLength { get; set; } = DefaultPiecewiseLength;

    /// <summary>
    /// How long the GUI thread puts pieces in at once while the user waits for the file: after it Cancel works, and a screen
    /// reader gets the answer when it asks how far the dialog's bar is. A file takes no longer with this than with turns of
    /// 200 ms, and a tenth longer with 50. Tests shorten it.
    /// </summary>
    internal TimeSpan WaitingTurn { get; set; } = TimeSpan.FromMilliseconds(100);

    /// <summary>The memory free now, in bytes, null when nobody knows; tests replace it.</summary>
    internal Func<long?> ReadFreeMemory { get; set; } = MemoryStatus.ReadFree;

    /// <summary>
    /// Opens the file <paramref name="path"/> of <paramref name="workspace"/>, or switches to its tab
    /// when it's open already. It goes on a tab of its own, unless the current tab holds an untitled
    /// document still empty and unchanged, which it takes the place of; the focus goes to its editor.
    /// </summary>
    /// <param name="workspace">The workspace the file is read, and later written, through.</param>
    /// <param name="path">The file, in the workspace's own path form.</param>
    /// <param name="isWanted">
    /// Whether the user still waits for the file, asked once it's read, which may take time: one they went on from
    /// doesn't open over what they went on to, and nothing is said or asked about it. Null when they always wait.
    /// </param>
    /// <returns>
    /// The file's page, or null when it didn't open: the user said no, canceled or went on, or it couldn't be read.
    /// </returns>
    public async Task<EditorPage?> OpenAsync(IWorkspace workspace, string path, Func<bool>? isWanted = null) {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentException.ThrowIfNullOrEmpty(path);

        if (tabs.Find(workspace.Kind, path) is { } open) {
            tabs.Select(open);
            return open;
        }

        var name = workspace.GetName(path);
        using var opening = Openings.Start(name, isWanted);
        if (await ReadAsync(opening, workspace, path, codePage: null, agreedSize: 0, isWanted) is not { } read) {
            return null;
        }

        var editorConfig = await ReadEditorConfigAsync(workspace, path, opening.Token);

        // Asked last while the dialog, if there is one, still has the focus: it comes back to the editor by itself then.
        bool MayGoOn() {
            if (parent.IsDisposed || opening.IsCanceled) {
                return false;
            }

            if (isWanted?.Invoke() == false) {
                logger.Information("Not opening {Path}: the user went on meanwhile", path);
                return false;
            }

            return true;
        }

        if (!MayGoOn()) {
            return null;
        }

        if (read.IsBinary && !await AskToOpenAsync(opening, new Question(
            // TRANSLATORS: {0} is a file's name. The buttons are Open and Don't Open.
            _("{0} looks like a binary file. Open it anyway?", name),
            QuestionButtons.Open,
            IsNoDefault: true
        ))) {
            return null;
        }

        var file = read.File;
        // An empty file is as good as new: it takes the line ending and encoding its .editorconfig gives.
        var format = read.Size == 0 ? editorConfig.ApplyToNewFile(file.Format) : file.Format;
        var shown = read.ShownText;
        EditorPage? filled = null;
        var isKept = true;
        if (shown.Length >= PiecewiseLength) {
            try {
                (filled, isKept) = await FillPageAsync(shown, name, page => {
                    GiveFile(page, read, format, workspace, path);
                    page.ApplyEditorConfig(editorConfig);
                }, WaitingTurn, opening.ReportShown, opening.Token);
            } catch (OperationCanceledException) {
                return null;
            } catch (OutOfMemoryException error) {
                await TellOutOfMemoryAsync(opening, path, error);
                return null;
            }

            if (!MayGoOn()) {
                Discard(filled);
                return null;
            }
        }

        await opening.CloseAsync();
        if (parent.IsDisposed || opening.IsCanceled) {
            Discard(filled);
            return null;
        }

        // Opened meanwhile, by a second Open of the same file.
        if (tabs.Find(workspace.Kind, path) is { } opened) {
            Discard(filled);
            tabs.Select(opened);
            return opened;
        }

        var untouched = tabs.Current is { } current && IsUntouched(current) ? current : null;
        var page = filled ?? untouched ?? tabs.Add();
        var document = page.Document;
        if (filled is null) {
            // Before the text is shown and colored: the screen reader reads the title when the window
            // comes back to the front, which may be before then.
            GiveFile(page, read, format, workspace, path);
            tabs.ShowLabel(page);
            tabs.Select(page);
            try {
                isKept = ShowOrClose(page, shown, name);
            } catch (OutOfMemoryException error) {
                await TellOutOfMemoryAsync(opening, path, error);
                return null;
            }

            page.ApplyEditorConfig(editorConfig);
        } else if (untouched is not null) {
            tabs.Replace(untouched, page);
        } else {
            tabs.Insert(tabs.Count, page);
            tabs.Select(page);
        }

        document.DiskContent = read.Content;
        document.IsReadOnly = read.IsBinary;
        ShowMessage(String.Empty);
        DocumentChanged?.Invoke(this, page);
        FollowChangeSince(page, read);
        logger.Information(
            "Opened {Path}: {Size} bytes, code page {CodePage}, {LineEnding}, problems {Problems}",
            path,
            read.Size,
            file.Format.CodePage,
            file.Format.LineEnding,
            file.Problems
        );

        List<string> notes = [];
        if (file.Has(TextFileProblem.InvalidUtf8)) {
            // TRANSLATORS: {0} is a file's name, {1} an encoding's, such as Windows-1251. Name the menu and the
            // command, "Reopen with Encoding...", as you translated them.
            notes.Add(_(
                "{0} isn't UTF-8, so Stilion opened it as {1}. To choose another encoding, use Reopen with Encoding on the File menu.",
                name,
                FormatNames.OfEncoding(file.Format)
            ));
        }

        if (file.Has(TextFileProblem.MixedLineEndings)) {
            // TRANSLATORS: {0} is a file's name. LF is a kind of line ending, and stays as it is.
            notes.Add(_("{0} had mixed line endings. They're all LF now.", name));
        }

        // Bytes that couldn't be read are said already.
        if (!isKept && !file.Has(TextFileProblem.Lossy)) {
            notes.Add(ChangedByTheEditorNote(name));
        }

        if (notes.Count > 0) {
            Tell(String.Join(" ", notes));
        }

        return page;
    }

    /// <summary>
    /// Opens a new, empty document for the file <paramref name="path"/> of <paramref name="workspace"/>,
    /// which isn't there yet, as the command line opens a file that doesn't exist, or switches to its
    /// tab when it's open already. It's unmodified, in the format its <c>.editorconfig</c> gives a new
    /// file, and saving creates the file; nothing is written before then. It goes on a tab as
    /// <see cref="OpenAsync"/> does, with the focus in its editor.
    /// </summary>
    /// <returns>The document's page, or null when the window went away meanwhile.</returns>
    public async Task<EditorPage?> OpenNewAsync(IWorkspace workspace, string path) {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentException.ThrowIfNullOrEmpty(path);

        if (tabs.Find(workspace.Kind, path) is { } open) {
            tabs.Select(open);
            return open;
        }

        var editorConfig = await ReadEditorConfigAsync(workspace, path);
        if (parent.IsDisposed) {
            return null;
        }

        // Opened meanwhile.
        if (tabs.Find(workspace.Kind, path) is { } opened) {
            tabs.Select(opened);
            return opened;
        }

        var name = workspace.GetName(path);
        var page = tabs.Current is { } current && IsUntouched(current) ? current : tabs.Add();
        var document = page.Document;
        document.Format = editorConfig.ApplyToNewFile(Document.UntitledFormat);
        // No file holds anything yet.
        document.DiskContent = null;
        page.SetFile(workspace, path);
        tabs.ShowLabel(page);
        tabs.Select(page);
        page.ShowText(String.Empty, name);
        page.ApplyEditorConfig(editorConfig);
        ShowMessage(String.Empty);
        DocumentChanged?.Invoke(this, page);
        logger.Information("Opened {Path} as a new file", path);
        return page;
    }

    /// <summary>
    /// Opens a tab of the session again (<see cref="SessionService"/>), on a tab of its own after the
    /// others, or in <paramref name="spare"/>'s place, an untitled page still empty and unchanged.
    /// Asks nothing and shows nothing: a file that was opened once opens as it did, binary or not.
    /// </summary>
    /// <remarks>
    /// With <paramref name="backup"/>, the tab gets the backup's text, marked modified, its undo history
    /// empty, in the format the session kept; a file whose backup is what the file holds now is
    /// unmodified. Its file needn't be there: a backup whose file is gone still comes back as unsaved
    /// text, and the window's <see cref="DiskChangeWatcher"/> then finds it deleted, or changed since
    /// (<see cref="TabState.DiskContent"/>), and says so or asks; it's never written over on its own.
    /// Without a backup, an untitled tab comes back empty, and a file is read again in the code page
    /// the session kept.
    /// </remarks>
    /// <param name="spare">The page to take the place of, if it's still empty and unchanged; null for none.</param>
    /// <param name="workspace">The workspace of the tab's file; null for an untitled tab.</param>
    /// <param name="tab">The tab as the session kept it.</param>
    /// <param name="backup">The backup's text; null when the tab had no backup, or it couldn't be read.</param>
    /// <param name="behindAt">
    /// Where to put the tab behind the current one, neither made current nor given the focus, with
    /// <paramref name="spare"/> left alone: for the tabs restored with the window shown. Null puts it
    /// after the others, or in <paramref name="spare"/>'s place, and makes it current.
    /// </param>
    /// <returns>
    /// The tab's page, or null when it couldn't come back: its file, with no backup, is gone, unreadable or too large; and
    /// whether it's one that was there already, or opened meanwhile, which has nothing of the backup.
    /// </returns>
    /// <exception cref="OutOfMemoryException">There was too little memory; nothing of the tab is left.</exception>
    internal async Task<(EditorPage? Page, bool IsAnothers)> RestoreAsync(
        EditorPage? spare,
        IWorkspace? workspace,
        TabState tab,
        string? backup,
        int? behindAt = null
    ) {
        ArgumentNullException.ThrowIfNull(tab);

        var format = RestoredFormat(tab);
        var token = parent.DisposedToken;

        // Puts a text on its tab: a large one in pieces, into a page of its own, so the window goes on working meanwhile.
        // Gives no page when the window went away, or the tab's file was opened, meanwhile.
        async Task<(EditorPage? Page, bool IsKept)> ShowAsync(string text, string name, Action<EditorPage> prepare) {
            EditorPage? filled = null;
            var isKept = true;
            if (text.Length >= PiecewiseLength) {
                var turn = behindAt is null ? WaitingTurn : BackgroundTurn;
                try {
                    (filled, isKept) = await FillPageAsync(text, name, prepare, turn, filled: null, token);
                } catch (OperationCanceledException) {
                    return (null, false);
                }

                if (parent.IsDisposed || (filled.Document.Path is { } path && tabs.Find(filled.Document.Workspace!.Kind, path) is not null)) {
                    Discard(filled);
                    return (null, false);
                }
            }

            var taken = behindAt is null && spare is not null && tabs.Pages.Contains(spare) && IsUntouched(spare) ? spare : null;
            var index = behindAt is { } at ? Math.Clamp(at, 0, tabs.Count) : tabs.Count;
            if (filled is not null) {
                if (taken is not null) {
                    tabs.Replace(taken, filled);
                } else {
                    tabs.Insert(index, filled);
                    if (behindAt is null) {
                        tabs.Select(filled);
                    }
                }

                return (filled, isKept);
            }

            var page = taken ?? tabs.Insert(index);
            prepare(page);
            if (behindAt is null) {
                tabs.Select(page);
            }

            return (page, ShowOrClose(page, text, name, takeFocus: behindAt is null));
        }

        if (workspace is null || tab.Path is not { } path) {
            var (untitled, _) = await ShowAsync(backup ?? String.Empty, tab.UntitledName ?? tabs.NextUntitledName(), page => {
                if (tab.UntitledName is { } untitledName && !tabs.Pages.Any(other =>
                    !ReferenceEquals(other, page) && other.Document.IsUntitled
                        && String.Equals(other.UntitledName, untitledName, StringComparison.Ordinal))) {
                    page.UntitledName = untitledName;
                }

                page.Document.Format = format;
            });
            if (untitled is null) {
                return (null, false);
            }

            if (backup is not null) {
                untitled.Editor.IsModified = true;
            }

            tabs.ShowLabel(untitled);
            DocumentChanged?.Invoke(this, untitled);
            return (untitled, false);
        }

        if (tabs.Find(workspace.Kind, path) is { } open) {
            return (open, true);
        }

        var name = workspace.GetName(path);
        var (maximum, unasked) = (MaximumFileBytes, UnaskedFileBytes);
        // The file, decoded only when its text is what comes back, and whether a backup is what it holds now.
        LoadedFile? read = null;
        ContentFingerprint? onDisk = null;
        var isBackupOnDisk = false;
        try {
            await Task.Run(
                async () => {
                    var info = await workspace.GetInfoAsync(path, token).ConfigureAwait(false);
                    if (info is null || IgnoreRules.IsFolder(info.Kind) || info.Size > maximum) {
                        return;
                    }

                    // Nobody is asked now, so a file that could take the computer's last memory stays closed.
                    if (backup is null && info.Size > unasked && ReadFreeMemory() is { } free && free < OpeningCost.Of(info.Size).Memory) {
                        logger.Warning("Not restoring {Path}, of {Size} bytes: only {Free} bytes of memory are free", path, info.Size, free);
                        return;
                    }

                    var bytes = await workspace.ReadFileAsync(path, token).ConfigureAwait(false);
                    if (bytes.Length > maximum) {
                        return;
                    }

                    onDisk = ContentFingerprint.Of(bytes);
                    if (backup is null) {
                        read = new LoadedFile(Decode(bytes, format.CodePage), onDisk, info.LastWriteTime);
                    } else {
                        isBackupOnDisk = TextFileEncoder.TryEncodeExactly(backup, format) is { } encoded
                            && encoded.AsSpan().SequenceEqual(bytes);
                    }
                },
                token
            );
        } catch (WorkspaceException error) {
            logger.Warning(error, "Unable to read {Path} to restore it", path);
        } catch (OutOfMemoryException error) when (backup is not null) {
            logger.Error(error, "Unable to read {Path} to compare it with its backup: too little memory", path);
        } catch (OperationCanceledException) {
            return (null, false);
        }

        if (parent.IsDisposed || tabs.Find(workspace.Kind, path) is not null) {
            return FindAnothers();
        }

        if (backup is null && read is null) {
            logger.Warning("Not restoring {Path}: it isn't there, can't be read, or is too large, and it had no backup", path);
            return (null, false);
        }

        var editorConfig = await ReadEditorConfigAsync(workspace, path);
        if (parent.IsDisposed || tabs.Find(workspace.Kind, path) is not null) {
            return FindAnothers();
        }

        var (shown, isKept) = await ShowAsync(backup ?? read!.ShownText, name, page => {
            if (read is not null) {
                var file = read.File;
                GiveFile(page, read, read.Size == 0 ? editorConfig.ApplyToNewFile(file.Format) : file.Format, workspace, path);
            } else {
                var given = page.Document;
                given.Format = format;
                given.IsLargeFile = (onDisk?.Length ?? Encoding.UTF8.GetByteCount(backup!)) > LargeFileLimitBytes;
                // Until the text is in.
                given.DiskContent = null;
                // Characters that couldn't be read are in the backup too: Save still asks before writing them.
                given.IsLossy = tab.Lossy;
                page.SetFile(workspace, path);
            }

            page.ApplyEditorConfig(editorConfig);
        });
        if (shown is not { } page) {
            return FindAnothers();
        }

        var document = page.Document;
        if (read is not null) {
            document.DiskContent = read.Content;
            document.IsReadOnly = read.IsBinary;
        } else if (isBackupOnDisk && isKept) {
            // A backup the file holds already, as when a save ended just as the app did, has no changes.
            document.DiskContent = onDisk;
            document.IsLossy = false;
        } else {
            page.Editor.IsModified = true;
            document.DiskContent = tab.DiskContent;
        }

        tabs.ShowLabel(page);
        DocumentChanged?.Invoke(this, page);
        if (read is not null) {
            FollowChangeSince(page, read);
        }

        logger.Information(
            "Restored {Path}: code page {CodePage}, {LineEnding}, from {Source}",
            path,
            document.Format.CodePage,
            document.Format.LineEnding,
            backup is null ? "the file" : "its backup"
        );
        return (page, false);

        // The page the user opened the file on meanwhile; none in a window that went away.
        (EditorPage? Page, bool IsAnothers) FindAnothers() =>
            parent.IsDisposed || tabs.Find(workspace.Kind, path) is not { } another ? (null, false) : (another, true);
    }

    /// <summary>
    /// Whether the file <paramref name="path"/> of <paramref name="workspace"/> is one the user is asked about before it opens
    /// (<see cref="UnaskedFileBytes"/>), so its tab comes back after the others; false for one that isn't there or can't be
    /// asked.
    /// </summary>
    internal async Task<bool> IsLargeAsync(IWorkspace workspace, string path) {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentException.ThrowIfNullOrEmpty(path);

        try {
            return await workspace.GetInfoAsync(path, parent.DisposedToken) is { } info && info.Size > UnaskedFileBytes;
        } catch (Exception error) when (error is WorkspaceException or OperationCanceledException) {
            logger.Debug(error, "Unable to ask how large {Path} is", path);
            return false;
        }
    }

    /// <summary>
    /// The format a tab of the session kept, or UTF-8 with no byte order mark, in its line endings,
    /// when this build has no encoding of its code page.
    /// </summary>
    private TextFileFormat RestoredFormat(TabState tab) {
        try {
            // Throws when there's no encoding of the code page.
            TextFileDecoder.Decode([], tab.CodePage);
            return new TextFileFormat(tab.CodePage, tab.ByteOrderMark, tab.LineEnding);
        } catch (Exception error) when (error is ArgumentException or NotSupportedException) {
            logger.Warning(error, "The session's code page {CodePage} has no encoding; using UTF-8", tab.CodePage);
            return Document.UntitledFormat with { LineEnding = tab.LineEnding };
        }
    }

    /// <summary>Decodes a restored file's bytes in <paramref name="codePage"/>, or finds the encoding when it has none.</summary>
    private static DecodedTextFile Decode(byte[] bytes, int codePage) {
        try {
            return TextFileDecoder.Decode(bytes, codePage);
        } catch (Exception error) when (error is ArgumentException or NotSupportedException) {
            return TextFileDecoder.Decode(bytes);
        }
    }

    /// <summary>
    /// Saves <paramref name="page"/>'s document in its format, through its workspace, or, while it's
    /// untitled, where the user chooses (<see cref="SaveAsAsync"/>).
    /// </summary>
    /// <returns>Whether it was saved: false when the user canceled or said no, or the write failed.</returns>
    public async Task<bool> SaveAsync(EditorPage page) {
        ArgumentNullException.ThrowIfNull(page);

        var document = page.Document;
        if (!document.CanSave) {
            return false;
        }

        Hold(page);
        try {
            if (!await WaitForAutomaticWriteAsync(page)) {
                return false;
            }

            return document.IsUntitled ? await SaveAsAsync(page) : (await WriteOwnFileAsync(page)).IsSaved;
        } finally {
            Release(page);
        }
    }

    /// <summary>
    /// Asks where to save <paramref name="page"/>'s document, starting in its file's folder, and
    /// saves it there in <paramref name="format"/>, or its own format; the document then holds that
    /// file, and its language follows the file's extension.
    /// </summary>
    /// <returns>Whether it was saved.</returns>
    public async Task<bool> SaveAsAsync(EditorPage page, TextFileFormat? format = null) {
        ArgumentNullException.ThrowIfNull(page);

        var document = page.Document;
        if (!document.CanSave) {
            return false;
        }

        Hold(page);
        try {
            return await WaitForAutomaticWriteAsync(page) && await SaveElsewhereAsync(page, format);
        } finally {
            Release(page);
        }
    }

    /// <summary>
    /// Save As itself: asks where, starting in the document's folder, and writes there in
    /// <paramref name="format"/>, or the document's format, or what the new file's
    /// <c>.editorconfig</c> files give an untitled document. A file open in another tab is one tab's
    /// alone: unmodified, that tab closes, which is said; modified, nothing is saved, and the user is
    /// told to save or close it first.
    /// </summary>
    private async Task<bool> SaveElsewhereAsync(EditorPage page, TextFileFormat? format) {
        var document = page.Document;
        var folder = document.Workspace is { } own && document.Path is { } ownPath ? own.GetParent(ownPath) : null;
        // A file still being read may have come in the place of an empty page while the dialog was open.
        if (ChooseSavePath(folder, document.Name) is not { } chosen || page.IsDisposed) {
            return false;
        }

        var path = Path.GetFullPath(chosen);
        if (tabs.Find(WorkspaceKind.Local, path) is { } other && !ReferenceEquals(other, page)) {
            if (other.Document.IsModified) {
                // TRANSLATORS: {0} is the name of the file the user wants to save this tab's text as.
                ShowError(_("{0} is open in another tab, with unsaved changes. Save or close it first.", other.DocumentName));
                return false;
            }

            // Its tab would hold the same file as this one, and their saves would write over each other's.
            var name = other.DocumentName;
            tabs.CloseKeepingFocus(other);
            // TRANSLATORS: Said once the text of this tab is saved as a file that was open in another tab, too; {0}
            // is the file's name.
            Tell(_("{0} is in this tab now. Its other tab was closed.", name));
        }

        // A local workspace holds nothing to dispose; Task 22 gives files under the open folder its workspace.
        LocalWorkspace workspace = new(Path.GetDirectoryName(path) ?? path);
        var editorConfig = await ReadEditorConfigAsync(workspace, path);
        // A new file takes the line ending and encoding its .editorconfig gives, unless the user chose
        // others: an encoding to save with, or line endings from the File menu.
        var isNewFormat = format is null && document.IsUntitled && document.Format == Document.UntitledFormat;
        var chosenFormat = isNewFormat ? editorConfig.ApplyToNewFile(document.Format) : format ?? document.Format;
        return (await WriteAsync(page, workspace, path, chosenFormat, editorConfig)).IsSaved;
    }

    /// <summary>
    /// Saves every modified document that may be saved, in the order of their tabs; an untitled one
    /// is made current first, then asks where.
    /// </summary>
    /// <returns>Whether every one was saved.</returns>
    public async Task<bool> SaveAllAsync() {
        var isEverySaved = true;
        foreach (var page in tabs.Pages.ToList()) {
            // A page closed while an earlier one saved.
            if (!tabs.Pages.Contains(page) || !page.Document.IsModified || !page.Document.CanSave) {
                continue;
            }

            if (page.Document.IsUntitled) {
                tabs.Select(page);
            }

            isEverySaved &= await SaveAsync(page);
        }

        return isEverySaved;
    }

    /// <summary>
    /// Asks for an encoding and reads <paramref name="page"/>'s file again in it, after asking
    /// whether to discard the changes when the document is modified.
    /// </summary>
    /// <returns>Whether the file was read again.</returns>
    public async Task<bool> ReopenWithEncodingAsync(EditorPage page) {
        ArgumentNullException.ThrowIfNull(page);

        Hold(page);
        try {
            return await WaitForAutomaticWriteAsync(page) && await ReopenAsync(page);
        } finally {
            Release(page);
        }
    }

    /// <summary>Reopen with Encoding itself: asks for the encoding, and whether to discard the changes, then reads the file.</summary>
    private async Task<bool> ReopenAsync(EditorPage page) {
        var document = page.Document;
        if (document.Workspace is not { } workspace || document.Path is not { } path) {
            return false;
        }

        var name = document.Name;
        // TRANSLATORS: The title of the dialog the command of the same name opens.
        if (ChooseEncoding(_("Reopen with Encoding"), false, document.Format) is not { } choice
            // One reopened before may have come in its place while the dialog was open.
            || page.IsDisposed) {
            return false;
        }

        bool IsDiscardingAllowed() => Ask(new Question(
            // TRANSLATORS: {0} is a file's name. Reopening reads the file again in another encoding. The buttons are
            // Reopen and Don't Reopen.
            _("Reopen {0} and lose your changes?", name),
            QuestionButtons.Reopen,
            IsNoDefault: true
        ));

        if (document.IsModified && !IsDiscardingAllowed()) {
            return false;
        }

        var editsBefore = page.EditCount;
        // A save writing the document ends first, and none starts until the file is read and shown:
        // a save ending after the text went in would mark the old text it shows as saved.
        await WaitForTurnAsync(page);
        if (page.IsDisposed) {
            return false;
        }

        var done = TakeTurn(page);
        try {
            return await ReopenInTurnAsync(page, workspace, path, name, choice.CodePage, editsBefore, IsDiscardingAllowed);
        } finally {
            EndWrite(page, done);
        }
    }

    /// <summary>
    /// Reopen with Encoding once it has <paramref name="page"/>'s turn to write: reads the file in
    /// <paramref name="codePage"/> and shows it, unless the file changed meanwhile, or the user, asked
    /// again after typing into the document meanwhile, keeps the changes.
    /// </summary>
    private async Task<bool> ReopenInTurnAsync(
        EditorPage page,
        IWorkspace workspace,
        string path,
        string name,
        int codePage,
        int editsBefore,
        Func<bool> isDiscardingAllowed
    ) {
        var document = page.Document;
        var knownBefore = document.DiskContent;
        using var opening = Openings.Start(name, () => !page.IsDisposed);
        // The user agreed to its size as it opened.
        if (await ReadAsync(opening, workspace, path, codePage, knownBefore?.Length ?? 0) is not { File: var file } read
            || page.IsDisposed) {
            return false;
        }

        var shown = read.ShownText;
        EditorPage? filled = null;
        var isKept = true;
        if (shown.Length >= PiecewiseLength) {
            try {
                (filled, isKept) = await FillPageAsync(shown, name, another => {
                    GiveFile(another, read, file.Format, workspace, path);
                    another.ApplyEditorConfig(document.EditorConfig);
                    another.IsWordWrapped = page.IsWordWrapped;
                }, WaitingTurn, opening.ReportShown, opening.Token);
            } catch (OperationCanceledException) {
                return false;
            } catch (OutOfMemoryException error) {
                await TellOutOfMemoryAsync(opening, path, error);
                return false;
            }
        }

        await opening.CloseAsync();
        if (page.IsDisposed || opening.IsCanceled) {
            Discard(filled);
            return false;
        }

        while (true) {
            // The file was renamed, saved elsewhere, saved or reloaded while it was read, or while the
            // question below waited, as a save under way may end then: what was read may not be what
            // the document's file holds now.
            if (!document.IsFile(workspace.Kind, path) || document.DiskContent != knownBefore) {
                // TRANSLATORS: {0} is a file's name.
                Tell(_("{0} changed while it was read, so it wasn't reopened. Try again.", name));
                Discard(filled);
                return false;
            }

            // Typed into while it was read: those changes would go too.
            if (page.EditCount == editsBefore || !document.IsModified) {
                break;
            }

            if (!isDiscardingAllowed() || page.IsDisposed) {
                Discard(filled);
                return false;
            }

            editsBefore = page.EditCount;
        }

        if (filled is not null) {
            tabs.Replace(page, filled);
            page = filled;
            document = page.Document;
        } else {
            // Editable while its text goes in.
            document.IsReadOnly = false;
            GiveFile(page, read, file.Format, workspace, path);
            tabs.Select(page);
            try {
                isKept = ShowOrClose(page, shown, name);
            } catch (OutOfMemoryException error) {
                await TellOutOfMemoryAsync(opening, path, error);
                return false;
            }
        }

        document.DiskContent = read.Content;
        document.IsReadOnly = read.IsBinary;
        ShowMessage(String.Empty);
        tabs.ShowLabel(page);
        DocumentChanged?.Invoke(this, page);
        FollowChangeSince(page, read);
        logger.Information("Reopened {Path} with code page {CodePage}", path, file.Format.CodePage);
        if (!isKept && !file.Has(TextFileProblem.Lossy)) {
            Tell(ChangedByTheEditorNote(name));
        } else if (document.IsLossy) {
            // TRANSLATORS: {0} is a file's name, {1} an encoding's, such as UTF-8.
            Tell(_(
                "{0} has bytes that aren't valid in {1}. Saving will change them.",
                name,
                FormatNames.OfEncoding(file.Format)
            ));
        }

        return true;
    }

    /// <summary>
    /// Asks for an encoding and saves <paramref name="page"/>'s document in it, its line endings
    /// kept; an untitled document asks where first. The document takes the encoding once it's saved.
    /// </summary>
    /// <returns>Whether it was saved.</returns>
    public async Task<bool> SaveWithEncodingAsync(EditorPage page) {
        ArgumentNullException.ThrowIfNull(page);

        var document = page.Document;
        if (!document.CanSave) {
            return false;
        }

        Hold(page);
        try {
            // TRANSLATORS: The title of the dialog the command of the same name opens.
            if (ChooseEncoding(_("Save with Encoding"), true, document.Format) is not { } choice
                || !await WaitForAutomaticWriteAsync(page)) {
                return false;
            }

            TextFileFormat InChoice(TextFileFormat format) =>
                format with { CodePage = choice.CodePage, HasByteOrderMark = choice.HasByteOrderMark };
            return document.IsUntitled
                ? await SaveAsAsync(page, InChoice(document.Format))
                : (await WriteOwnFileAsync(page, InChoice)).IsSaved;
        } finally {
            Release(page);
        }
    }

    /// <summary>
    /// Whether Save, Save As, Save with Encoding or Reopen with Encoding is working on
    /// <paramref name="page"/>, a question or a file dialog of theirs included, or an automatic save
    /// is writing it: then an automatic save of it doesn't start.
    /// </summary>
    internal bool IsSaving(EditorPage page) => busy.ContainsKey(page) || automaticWrites.ContainsKey(page);

    /// <summary>
    /// Whether <paramref name="page"/>'s document may save itself: it has a file, is modified, may be
    /// saved and edited, its text encodes back into what was read (<see cref="Document.IsLossy"/>),
    /// its file wasn't deleted, and no save is working on it (<see cref="IsSaving"/>). An untitled
    /// document is left to hot exit.
    /// </summary>
    internal bool CanSaveAutomatically(EditorPage page) {
        ArgumentNullException.ThrowIfNull(page);

        return !page.IsDisposed
            && page.Document is {
                IsUntitled: false, IsModified: true, CanSave: true, IsReadOnly: false, IsLossy: false,
                IsDeletedFromDisk: false,
            }
            && !IsSaving(page);
    }

    /// <summary>
    /// Saves <paramref name="page"/>'s document to its file, in its format, through its workspace,
    /// without a question or a message: a document that may not save itself
    /// (<see cref="CanSaveAutomatically"/>), or whose text its encoding can't hold, is skipped. The
    /// text is tidied as its <c>.editorconfig</c> files say only when <paramref name="tidies"/>: a
    /// save after a delay leaves it alone, so the text doesn't change under the caret while the user
    /// types.
    /// </summary>
    /// <returns>Whether it was saved, and, when the write failed, the sentence that says why.</returns>
    internal async Task<SaveOutcome> SaveAutomaticallyAsync(EditorPage page, bool tidies) {
        ArgumentNullException.ThrowIfNull(page);

        if (!CanSaveAutomatically(page) || page.Document is not { Workspace: { } workspace, Path: { } path } document) {
            return SaveOutcome.NotSaved;
        }

        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        automaticWrites[page] = done.Task;
        try {
            return await WriteAsync(page, workspace, path, document.Format, isAutomatic: true, tidies: tidies);
        } finally {
            automaticWrites.Remove(page);
            done.SetResult();
        }
    }

    /// <summary>Marks <paramref name="page"/> as being saved by hand (<see cref="IsSaving"/>), until <see cref="Release"/>.</summary>
    private void Hold(EditorPage page) => busy[page] = busy.GetValueOrDefault(page) + 1;

    /// <summary>Takes back one <see cref="Hold"/> of <paramref name="page"/>.</summary>
    private void Release(EditorPage page) {
        if (busy.TryGetValue(page, out var count) && count > 1) {
            busy[page] = count - 1;
        } else {
            busy.Remove(page);
        }
    }

    /// <summary>
    /// Waits for an automatic save writing <paramref name="page"/> to end, so two saves of one
    /// document never write at once.
    /// </summary>
    /// <returns>Whether the page is still there to save.</returns>
    private async Task<bool> WaitForAutomaticWriteAsync(EditorPage page) {
        while (automaticWrites.TryGetValue(page, out var writing)) {
            await writing;
        }

        return !page.IsDisposed;
    }

    /// <summary>
    /// Gives <paramref name="page"/>'s document <paramref name="lineEnding"/>, which its next save
    /// writes; the document becomes modified, unless it has that line ending already.
    /// </summary>
    public void SetLineEnding(EditorPage page, LineEnding lineEnding) {
        ArgumentNullException.ThrowIfNull(page);

        var document = page.Document;
        if (!document.CanSave || document.Format.LineEnding == lineEnding) {
            return;
        }

        document.Format = document.Format with { LineEnding = lineEnding };
        page.Editor.IsModified = true;
        tabs.ShowLabel(page);
        DocumentChanged?.Invoke(this, page);
    }

    /// <summary>
    /// After the explorer renamed or moved <paramref name="oldPath"/> to <paramref name="newPath"/> in
    /// <paramref name="workspace"/>: the document of that file, or of every file under that folder,
    /// takes its new path and name, on its tab and in the title, and the language of its new name
    /// when its old name gave it its language. Each keeps its text, selection, undo history and
    /// modified flag.
    /// </summary>
    public void FollowRename(IWorkspace workspace, string oldPath, string newPath) {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentException.ThrowIfNullOrEmpty(oldPath);
        ArgumentException.ThrowIfNullOrEmpty(newPath);

        foreach (var page in tabs.Pages.ToList()) {
            var document = page.Document;
            if (document.Workspace is not { } own || document.Path is not { } path) {
                continue;
            }

            string movedPath;
            if (document.IsFile(workspace.Kind, oldPath)) {
                movedPath = newPath;
            } else if (own.Kind == workspace.Kind && workspace.IsUnder(path, oldPath)) {
                // The part under the folder, without the separator after the folder's path.
                movedPath = workspace.Combine(newPath, path[(oldPath.Length + 1)..]);
            } else {
                continue;
            }

            // Its own workspace: a file opened from outside the folder has one of its own.
            page.FollowRename(own, movedPath);
            tabs.ShowLabel(page);
            DocumentChanged?.Invoke(this, page);
            logger.Information("Document {Path} follows its file to {NewPath}", path, movedPath);
        }
    }

    /// <summary>
    /// After the explorer sent <paramref name="deletedPath"/> in <paramref name="workspace"/> to the
    /// Recycle Bin: the tab of that file, or of every file under that folder, closes when its text has
    /// no changes, without moving the focus; one with changes stays open, its text kept, marked
    /// "(deleted)" on its tab and in the title (<see cref="Document.IsDeletedFromDisk"/>), until it's saved.
    /// </summary>
    public void FollowDelete(IWorkspace workspace, string deletedPath) {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentException.ThrowIfNullOrEmpty(deletedPath);

        foreach (var page in tabs.Pages.ToList()) {
            var document = page.Document;
            if (document.Workspace is not { } own || document.Path is not { } path
                || !(document.IsFile(workspace.Kind, deletedPath)
                    || (own.Kind == workspace.Kind && workspace.IsUnder(path, deletedPath)))) {
                continue;
            }

            if (!document.IsModified) {
                tabs.CloseKeepingFocus(page);
                continue;
            }

            document.IsDeletedFromDisk = true;
            tabs.ShowLabel(page);
            DocumentChanged?.Invoke(this, page);
        }
    }

    /// <summary>
    /// Shows <paramref name="file"/>, what <paramref name="page"/>'s file holds now on disk, in place of
    /// its text (<see cref="EditorPage.ReloadText"/>): the caret stays on its text line and column, the
    /// view on its first line, and only what differs is replaced, as one edit Undo takes back. The
    /// document takes the file's format and is unmodified, its file there; it goes uncolored once the
    /// file is over the large-file limit, or colored again once it's under it, and mixed line endings
    /// are said, as opening it says them.
    /// </summary>
    /// <remarks>
    /// The text first, then what the document knows of the file: when the text doesn't go in, as when the memory runs out,
    /// the document stays as it was, so a save finds the file changed and asks before it writes over it.
    /// </remarks>
    /// <param name="page">The page whose file changed on disk.</param>
    /// <param name="file">The file as it's read and decoded now.</param>
    /// <param name="content">The fingerprint of its bytes.</param>
    internal void Reload(EditorPage page, DecodedTextFile file, ContentFingerprint content) {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(content);

        var document = page.Document;
        var isBinary = file.Has(TextFileProblem.Binary);
        var shown = isBinary ? ShowNulCharacters(file.Text) : file.Text;
        page.ReloadText(shown);
        var isKept = KeepsShownText(page, shown);
        document.Format = file.Format;
        document.IsLossy = !isKept || file.Has(TextFileProblem.Lossy);
        document.DiskContent = content;
        document.IsDeletedFromDisk = false;
        var wasBinary = document.IsBinary;
        var wasLarge = document.IsLargeFile;
        document.IsBinary = isBinary;
        // A log that grew past the limit goes uncolored, as it would opened anew; one that shrank is colored.
        document.IsLargeFile = content.Length > LargeFileLimitBytes;
        if (isBinary != wasBinary) {
            // Binary now, or no longer: read-only, colored and saved as a file opened anew would be.
            document.IsReadOnly = isBinary;
        }

        if (isBinary != wasBinary || document.IsLargeFile != wasLarge) {
            // Not through ShowText, which would give the editor the focus.
            page.SetLanguage(document.Name);
        }

        if (file.Has(TextFileProblem.MixedLineEndings)) {
            // TRANSLATORS: {0} is a file's name. LF is a kind of line ending, and stays as it is.
            Tell(_("{0} had mixed line endings. They're all LF now.", document.Name));
        }

        page.Editor.IsModified = false;
        tabs.ShowLabel(page);
        DocumentChanged?.Invoke(this, page);
        logger.Information(
            "Reloaded {Path}, changed on disk: code page {CodePage}, {LineEnding}",
            document.Path,
            file.Format.CodePage,
            file.Format.LineEnding
        );
    }

    /// <summary>
    /// Loads <paramref name="page"/>'s file again because the user asked for it, after a change on disk that wasn't loaded by
    /// itself: like <see cref="Reload"/>, but asking first whether to lose the document's changes, and, as opening it does,
    /// before a file over <see cref="UnaskedFileBytes"/> (<see cref="MayBeThisLargeAsync"/>), and saying why it failed. Its
    /// tab is then the current one, with the focus.
    /// </summary>
    /// <returns>Whether the document shows the file as it is on disk.</returns>
    internal async Task<bool> ReloadAsync(EditorPage page) {
        ArgumentNullException.ThrowIfNull(page);

        Hold(page);
        try {
            if (!await WaitForAutomaticWriteAsync(page)) {
                return false;
            }

            // Nor does another save start until the text is in, whose end would mark the old text as saved.
            await WaitForTurnAsync(page);
            if (page.IsDisposed) {
                return false;
            }

            var done = TakeTurn(page);
            try {
                return await ReloadInTurnAsync(page);
            } finally {
                EndWrite(page, done);
            }
        } finally {
            Release(page);
        }
    }

    /// <summary><see cref="ReloadAsync"/> once it has <paramref name="page"/>'s turn to write.</summary>
    private async Task<bool> ReloadInTurnAsync(EditorPage page) {
        var document = page.Document;
        if (document.Workspace is not { } workspace || document.Path is not { } path || !MayLoseChanges()) {
            return false;
        }

        var name = document.Name;
        var (known, editsBefore) = (document.DiskContent, page.EditCount);
        using var opening = Openings.Start(name, () => !page.IsDisposed);
        if (await ReadAsync(opening, workspace, path, DiskChangeWatcher.ReloadCodePage(document.Format), known?.Length ?? 0)
            is not { } read) {
            return false;
        }

        await opening.CloseAsync();
        if (page.IsDisposed || opening.IsCanceled) {
            return false;
        }

        // Typed into while it was read: those changes would go too. The checks below come after the question, which may wait long.
        if (page.EditCount != editsBefore && (!MayLoseChanges() || page.IsDisposed)) {
            return false;
        }

        // Renamed, or saved elsewhere, meanwhile, or loaded again by itself once it could be.
        if (!document.IsFile(workspace.Kind, path) || document.DiskContent != known) {
            // TRANSLATORS: {0} is a file's name.
            Tell(_("{0} changed while it was read, so it wasn't reopened. Try again.", name));
            return false;
        }

        try {
            Reload(page, read.File, read.Content);
        } catch (OutOfMemoryException error) {
            await TellOutOfMemoryAsync(opening, path, error);
            return false;
        }

        tabs.Select(page);
        FollowChangeSince(page, read);
        return true;

        // The question is about the document shown.
        bool MayLoseChanges() {
            if (!document.IsModified) {
                return true;
            }

            tabs.Select(page);
            return Ask(new Question(
                // TRANSLATORS: {0} is a file's name. The buttons are Reload and Keep My Changes.
                _("{0} changed on disk. Reload it and lose your changes?", document.Name),
                QuestionButtons.Reload,
                IsNoDefault: true
            ));
        }
    }

    /// <summary>
    /// After <paramref name="page"/>'s file was deleted on disk by another program: the tab stays, its
    /// text kept and marked modified, so closing it asks to save, and "(deleted)" after its name
    /// (<see cref="Document.IsDeletedFromDisk"/>) until it's saved or the file comes back.
    /// </summary>
    internal void MarkDeletedOnDisk(EditorPage page) {
        ArgumentNullException.ThrowIfNull(page);

        var document = page.Document;
        document.IsDeletedFromDisk = true;
        // A binary file opened anyway is never saved, so it's never modified either.
        if (document.CanSave) {
            page.Editor.IsModified = true;
        }

        tabs.ShowLabel(page);
        DocumentChanged?.Invoke(this, page);
        logger.Information("{Path} was deleted on disk; its document keeps its text", document.Path);
    }

    /// <summary>
    /// After <paramref name="page"/>'s file, deleted on disk, came back: "(deleted)" goes, and the
    /// document is unmodified again when its text is still what the file held when the app last read
    /// or wrote it (<see cref="Document.DiskContent"/>), the user having changed nothing.
    /// </summary>
    internal void FollowReturn(EditorPage page) {
        ArgumentNullException.ThrowIfNull(page);

        var document = page.Document;
        document.IsDeletedFromDisk = false;
        if (document.IsModified && document.DiskContent is { } known
            && TextFileEncoder.TryEncodeExactly(page.Text, document.Format) is { } bytes
            && ContentFingerprint.Of(bytes) == known) {
            page.Editor.IsModified = false;
        }

        tabs.ShowLabel(page);
        DocumentChanged?.Invoke(this, page);
        logger.Information("{Path} is back on disk", document.Path);
    }

    /// <summary>
    /// What the user is told when a file isn't saved, for <paramref name="error"/>; access denied
    /// asks instead (<see cref="WriteAsync"/>).
    /// </summary>
    internal static string SaveFailureMessage(string name, WorkspaceError error) => error switch {
        // TRANSLATORS: {0} is a file's name.
        WorkspaceError.NotFound => _("Stilion couldn't save {0}: its folder isn't there.", name),
        // TRANSLATORS: {0} is a file's name.
        WorkspaceError.AccessDenied => _("Stilion couldn't save {0}: you don't have permission to write there.", name),
        WorkspaceError.InUse => FailureMessages.InUse(name),
        // TRANSLATORS: {0} is a file's name.
        _ => _("Stilion couldn't save {0}. The log has the details.", name),
    };

    /// <summary>What the user is told when a file doesn't open, for <paramref name="error"/>.</summary>
    internal static string OpenFailureMessage(string name, WorkspaceError error) => error switch {
        // TRANSLATORS: {0} is a file's name.
        WorkspaceError.NotFound => _("Stilion couldn't open {0}: the file isn't there.", name),
        // TRANSLATORS: {0} is a file's name.
        WorkspaceError.AccessDenied => _("Stilion couldn't open {0}: you don't have permission to read it.", name),
        WorkspaceError.InUse => FailureMessages.InUse(name),
        // TRANSLATORS: {0} is a file's name.
        _ => _("Stilion couldn't open {0}. The log has the details.", name),
    };

    /// <summary><paramref name="text"/> with each NUL character as U+2400, the symbol for NUL, which a screen reader can say.</summary>
    internal static string ShowNulCharacters(string text) => text.Replace('\0', '\u2400');

    /// <summary>
    /// Whether <paramref name="page"/> holds an untitled document still empty and unchanged, which a
    /// file opened takes the place of.
    /// </summary>
    internal static bool IsUntouched(EditorPage page) =>
        page.Document.IsUntitled && !page.Document.IsModified && page.Editor.LastPosition == 0;

    /// <summary>
    /// The largest <paramref name="document"/>'s file may be, in bytes, to be read again by itself once it changed on disk:
    /// what opens without asking, or anything that opens once the user agreed to more. So a log that grows past
    /// <see cref="UnaskedFileBytes"/> doesn't take the computer's memory while nobody asked for it.
    /// </summary>
    internal long ReloadLimitOf(Document document) {
        ArgumentNullException.ThrowIfNull(document);

        return document.DiskContent?.Length > UnaskedFileBytes ? MaximumFileBytes : Math.Min(UnaskedFileBytes, MaximumFileBytes);
    }

    /// <summary>The large-file limit, in bytes, as the settings say now.</summary>
    private long LargeFileLimitBytes => settings.Current.Editor.LargeFileLimitMegabytes * Megabyte;

    /// <summary>
    /// Reads and decodes the file off the GUI thread, telling <paramref name="opening"/> how far it has come, and says why
    /// when it can't: it's over the largest size that opens, or the workspace failed. One over
    /// <see cref="UnaskedFileBytes"/> asks first. It says and asks nothing of a file <paramref name="isWanted"/> says no to.
    /// </summary>
    /// <param name="opening">The opening, which the dialog shows.</param>
    /// <param name="workspace">The workspace the file is in.</param>
    /// <param name="path">The file.</param>
    /// <param name="codePage">The code page to read it in; null to find it.</param>
    /// <param name="agreedSize">The size, in bytes, the user opened the file at before, which isn't asked about again.</param>
    /// <param name="isWanted">Whether the user still waits for the file; null when they always do.</param>
    /// <returns>The file, or null when it didn't open: the user said no or canceled, or it couldn't be read.</returns>
    private async Task<LoadedFile?> ReadAsync(
        FileOpening opening,
        IWorkspace workspace,
        string path,
        int? codePage,
        long agreedSize,
        Func<bool>? isWanted = null
    ) {
        var token = opening.Token;
        try {
            // The size first, so a file too large to open isn't read.
            var info = await BackgroundWork.RunAsync(() => workspace.GetInfoAsync(path, token), token);
            var size = info?.Size ?? 0;
            if (!await MayBeThisLargeAsync(opening, path, size, agreedSize, isWanted)) {
                return null;
            }

            var progress = opening.StartReading(size);
            var bytes = await BackgroundWork.RunAsync(() => workspace.ReadFileAsync(path, token, progress), token);
            opening.EndReading();
            // It grew, or nobody knew its size.
            if (!await MayBeThisLargeAsync(opening, path, bytes.LongLength, Math.Max(agreedSize, size), isWanted)) {
                return null;
            }

            return await BackgroundWork.RunAsync(
                () => Task.FromResult(
                    new LoadedFile(TextFileDecoder.Decode(bytes, codePage), ContentFingerprint.Of(bytes), info?.LastWriteTime)
                ),
                token
            );
        } catch (WorkspaceException error) {
            logger.Warning(error, "Unable to open {Path}", path);
            if (parent.IsDisposed || isWanted?.Invoke() == false) {
                return null;
            }

            await opening.CloseAsync();
            ShowError(OpenFailureMessage(opening.Name, error.Error));
            tabs.FocusCurrent();
            return null;
        } catch (OutOfMemoryException error) {
            await TellOutOfMemoryAsync(opening, path, error);
            return null;
        } catch (OperationCanceledException) {
            // The user canceled, or the window went away while the file was read.
            return null;
        }
    }

    /// <summary>
    /// Whether the file <paramref name="path"/>, of <paramref name="size"/> bytes, may open: not over the largest size, which
    /// is said, and otherwise as the user answers, unless it's small enough not to ask, or no larger than
    /// <paramref name="agreedSize"/>, which they agreed to.
    /// </summary>
    private async Task<bool> MayBeThisLargeAsync(
        FileOpening opening,
        string path,
        long size,
        long agreedSize,
        Func<bool>? isWanted
    ) {
        var maximum = MaximumFileBytes;
        if (size <= maximum && size <= Math.Max(UnaskedFileBytes, agreedSize)) {
            return true;
        }

        if (parent.IsDisposed || opening.IsCanceled || isWanted?.Invoke() == false) {
            return false;
        }

        if (size <= maximum) {
            return await AskToOpenAsync(opening, new Question(DescribeCost(opening.Name, size), QuestionButtons.OpenLarge, IsNoDefault: true));
        }

        logger.Warning("Not opening {Path}: {Size} bytes is over {Maximum}", path, size, maximum);
        await opening.CloseAsync();
        // TRANSLATORS: {0} is a file's name, {1} its size, {2} the largest size, both in megabytes.
        ShowError(_("{0} is {1} MB. Stilion opens files up to {2} MB.", opening.Name, InMegabytes(size), maximum / Megabyte));
        tabs.FocusCurrent();
        return false;
    }

    /// <summary>
    /// What the user is asked before a file named <paramref name="name"/>, of <paramref name="size"/> bytes, opens: about how
    /// long it takes and how much memory it needs, and how much is free when that is less.
    /// </summary>
    private string DescribeCost(string name, long size) {
        var cost = OpeningCost.Of(size);
        var seconds = Math.Max(1, (long)Math.Round(cost.Time.TotalSeconds));
        static string InGigabytes(long bytes) =>
            (bytes / (1024.0 * Megabyte)).ToString("0.0", CultureInfo.CurrentCulture);

        if (ReadFreeMemory() is { } free && free < cost.Memory) {
            // TRANSLATORS: {0} is a file's name, {1} its size in megabytes, {2} a number of seconds, which the plural counts, {3}
            // the memory it needs and {4} the memory free, both in gigabytes, such as 1.5. The buttons are Open and Cancel.
            return _n(
                "{0} is {1} MB. Opening it takes about {2} second and {3} GB of memory. Only {4} GB is free, so the computer may run out of memory. Open it anyway?",
                "{0} is {1} MB. Opening it takes about {2} seconds and {3} GB of memory. Only {4} GB is free, so the computer may run out of memory. Open it anyway?",
                seconds,
                name,
                InMegabytes(size),
                seconds,
                InGigabytes(cost.Memory),
                InGigabytes(free)
            );
        }

        // TRANSLATORS: {0} is a file's name, {1} its size in megabytes, {2} a number of seconds, which the plural counts, {3}
        // the memory it needs in gigabytes, such as 1.5. The buttons are Open and Cancel.
        return _n(
            "{0} is {1} MB. Opening it takes about {2} second and {3} GB of memory. Open it?",
            "{0} is {1} MB. Opening it takes about {2} seconds and {3} GB of memory. Open it?",
            seconds,
            name,
            InMegabytes(size),
            seconds,
            InGigabytes(cost.Memory)
        );
    }

    /// <summary>A size in bytes in megabytes, a part of one counted whole.</summary>
    private static long InMegabytes(long size) => (size + Megabyte - 1) / Megabyte;

    /// <summary>
    /// Asks <paramref name="question"/> about the file being opened, with its dialog, if it's shown, closed first; it may show
    /// again a while after. Answered no, the focus goes back to what had it.
    /// </summary>
    private async Task<bool> AskToOpenAsync(FileOpening opening, Question question) {
        await opening.CloseAsync();
        if (parent.IsDisposed || opening.IsCanceled) {
            return false;
        }

        var focused = opening.FocusedBefore ?? MainWindow.FindFocusToGiveBack();
        if (!Ask(question)) {
            Openings.GiveFocusBack(focused);
            return false;
        }

        opening.Resume();
        return true;
    }

    /// <summary>Says that there's too little memory to open the file <paramref name="path"/>.</summary>
    private async Task TellOutOfMemoryAsync(FileOpening opening, string path, OutOfMemoryException error) {
        logger.Error(error, "Not opening {Path}: too little memory", path);
        await opening.CloseAsync();
        if (!parent.IsDisposed && !opening.IsCanceled) {
            // TRANSLATORS: {0} is a file's name.
            ShowError(_("Stilion couldn't open {0}: there isn't enough memory free.", opening.Name));
            tabs.FocusCurrent();
        }
    }

    /// <summary>
    /// Has <paramref name="page"/>'s file checked on disk (<see cref="CheckOnDisk"/>) when it was written since
    /// <paramref name="read"/> was read. A large one takes many seconds to show, and nothing watches it until then.
    /// </summary>
    /// <remarks>What it throws is reported as any event handler's.</remarks>
    private async void FollowChangeSince(EditorPage page, LoadedFile read) {
        if (read.File.Text.Length < PiecewiseLength || page.Document is not { Workspace: { } workspace, Path: { } path }) {
            return;
        }

        WorkspaceFileInfo? now = null;
        try {
            now = await workspace.GetInfoAsync(path, parent.DisposedToken);
        } catch (WorkspaceException error) {
            logger.Debug(error, "Unable to ask when {Path} was written", path);
        } catch (OperationCanceledException) {
            return;
        }

        if (!page.IsDisposed && (now is null || now.LastWriteTime != read.WrittenAt || now.Size != read.Size)) {
            CheckOnDisk(page);
        }
    }

    /// <summary>
    /// Gives <paramref name="page"/>'s document the file read, before its text goes in. Until that is in, nobody has seen
    /// what the file holds (<see cref="Document.DiskContent"/>), so a save would ask first: whoever puts the text in sets it.
    /// </summary>
    private void GiveFile(EditorPage page, LoadedFile read, TextFileFormat format, IWorkspace workspace, string path) {
        var document = page.Document;
        document.Format = format;
        document.IsBinary = read.IsBinary;
        document.IsLossy = read.File.Has(TextFileProblem.Lossy);
        document.IsLargeFile = read.Size > LargeFileLimitBytes;
        document.DiskContent = null;
        page.SetFile(workspace, path);
    }

    /// <summary>
    /// Makes a page that is on no tab yet and puts <paramref name="text"/> into it, in pieces
    /// (<see cref="EditorPage.FillAsync"/>).
    /// </summary>
    /// <param name="text">The file's text.</param>
    /// <param name="name">The file's name.</param>
    /// <param name="prepare">Gives the page its document, first.</param>
    /// <param name="turn">How long the GUI thread may be taken at once.</param>
    /// <param name="filled">Told what share of the text is in; null to tell nobody.</param>
    /// <param name="token">Stops it.</param>
    /// <returns>The page, and whether its editor holds the text as it is (<see cref="KeepsShownText"/>).</returns>
    /// <exception cref="OperationCanceledException">It was stopped; the page is gone.</exception>
    private async Task<(EditorPage Page, bool IsKept)> FillPageAsync(
        string text,
        string name,
        Action<EditorPage> prepare,
        TimeSpan turn,
        Action<double>? filled,
        CancellationToken token
    ) {
        token.ThrowIfCancellationRequested();
        var page = tabs.CreatePage();
        var isDone = false;
        try {
            // Before the text, which would be laid out again.
            page.IsWordWrapped = settings.Current.Editor.WordWrap;
            prepare(page);
            var isKept = await page.FillAsync(text, name, turn, filled, token);
            if (!isKept) {
                NoteChangedByTheEditor(page);
            }

            isDone = true;
            return (page, isKept);
        } finally {
            if (!isDone) {
                Discard(page);
            }
        }
    }

    /// <summary>
    /// Shows <paramref name="text"/>, a file's or a backup's, in <paramref name="page"/>, which is on its tab
    /// (<see cref="EditorPage.ShowText"/>). When that fails, as when the memory runs out, the tab closes before anything
    /// else runs, since its text isn't there: the file, or the backup, still has it.
    /// </summary>
    /// <returns>Whether the editor holds the text as it is (<see cref="KeepsShownText"/>).</returns>
    /// <exception cref="OutOfMemoryException">The memory ran out; the page is gone.</exception>
    private bool ShowOrClose(EditorPage page, string text, string name, bool takeFocus = true) {
        var isShown = false;
        try {
            page.ShowText(text, name, takeFocus);
            var isKept = KeepsShownText(page, text);
            isShown = true;
            return isKept;
        } finally {
            if (!isShown) {
                tabs.CloseKeepingFocus(page);
            }
        }
    }

    /// <summary>Destroys <paramref name="page"/>, filled for a file that doesn't open after all; null for none.</summary>
    private static void Discard(EditorPage? page) {
        // The window's end takes it along.
        if (page is { IsDisposed: false }) {
            page.Destroy();
        }
    }

    /// <summary>
    /// Writes <paramref name="page"/>'s text to <paramref name="path"/> of <paramref name="workspace"/>
    /// in <paramref name="format"/>, asking first when the save would change characters, after tidying
    /// it as the file's <c>.editorconfig</c> files say (read again unless
    /// <paramref name="editorConfig"/> gives them); then the document holds that file in that format,
    /// unmodified unless the text changed meanwhile, indented as the files say. An automatic save
    /// (<paramref name="isAutomatic"/>) asks nothing and shows nothing: what would ask is skipped, and
    /// a failure is given back; and the text is tidied only when <paramref name="tidies"/>.
    /// </summary>
    /// <remarks>
    /// A document's writes run one at a time: one begun while another writes, as when the user saves,
    /// edits and saves again before the first write ends, waits for it, so an older text never lands
    /// on disk after a newer one with the document marked unmodified.
    /// </remarks>
    private Task<SaveOutcome> WriteAsync(
        EditorPage page,
        IWorkspace workspace,
        string path,
        TextFileFormat format,
        EditorConfigProperties? editorConfig = null,
        bool isAutomatic = false,
        bool tidies = true
    ) => WriteInTurnAsync(page, () => (workspace, path, format), editorConfig, isAutomatic, tidies);

    /// <summary>
    /// Saves <paramref name="page"/>'s document to its own file, as <see cref="WriteAsync"/> does, in
    /// its format, or what <paramref name="formatOf"/> makes of it: both as they are once no other
    /// write of the document runs, so a Save waiting for a Save As writes the file Save As gave it,
    /// and a line ending chosen meanwhile is kept.
    /// </summary>
    private Task<SaveOutcome> WriteOwnFileAsync(EditorPage page, Func<TextFileFormat, TextFileFormat>? formatOf = null) =>
        WriteInTurnAsync(
            page,
            () => page.Document is { Workspace: { } workspace, Path: { } path } document
                ? (workspace, path, formatOf?.Invoke(document.Format) ?? document.Format)
                : null,
            editorConfig: null,
            isAutomatic: false,
            tidies: true
        );

    /// <summary>
    /// <see cref="WriteAsync"/> once no other write of <paramref name="page"/> runs, to where and in the
    /// format <paramref name="destination"/> gives then; nothing is written when it gives none.
    /// </summary>
    private async Task<SaveOutcome> WriteInTurnAsync(
        EditorPage page,
        Func<(IWorkspace Workspace, string Path, TextFileFormat Format)?> destination,
        EditorConfigProperties? editorConfig,
        bool isAutomatic,
        bool tidies
    ) {
        await WaitForTurnAsync(page);
        // Reopen with Encoding may have had the turn, and shown a file that can't be saved.
        if (page.IsDisposed || !page.Document.CanSave || destination() is not { } target) {
            return SaveOutcome.NotSaved;
        }

        var (workspace, path, format) = target;

        var done = TakeTurn(page);
        try {
            return await WriteNowAsync(page, workspace, path, format, editorConfig, isAutomatic, tidies, done);
        } finally {
            EndWrite(page, done);
        }
    }

    /// <summary>
    /// Waits until no write of <paramref name="page"/> runs, nor Reopen with Encoding's read of it
    /// (<see cref="TakeTurn"/>).
    /// </summary>
    private async Task WaitForTurnAsync(EditorPage page) {
        while (writes.TryGetValue(page, out var writing)) {
            WritesWaiting++;
            try {
                await writing;
            } finally {
                WritesWaiting--;
            }
        }
    }

    /// <summary>
    /// Takes <paramref name="page"/>'s turn to write, once <see cref="WaitForTurnAsync"/> has waited
    /// for it: writes begun meanwhile wait until <see cref="EndWrite"/> ends what's returned.
    /// </summary>
    private TaskCompletionSource TakeTurn(EditorPage page) {
        TaskCompletionSource done = new(TaskCreationOptions.RunContinuationsAsynchronously);
        writes[page] = done.Task;
        return done;
    }

    /// <summary>How many writes wait for another write of their document to end, for tests to wait on.</summary>
    internal int WritesWaiting { get; private set; }

    /// <summary>Ends the write <paramref name="done"/> stands for, of <paramref name="page"/>, unless it's ended already.</summary>
    private void EndWrite(EditorPage page, TaskCompletionSource done) {
        if (writes.TryGetValue(page, out var writing) && writing == done.Task) {
            writes.Remove(page);
        }

        done.TrySetResult();
    }

    /// <summary>
    /// <see cref="WriteAsync"/> itself, once no other write of <paramref name="page"/> runs;
    /// <paramref name="done"/> ends this one (<see cref="EndWrite"/>) before Save As is offered,
    /// whose own write would wait for it.
    /// </summary>
    private async Task<SaveOutcome> WriteNowAsync(
        EditorPage page,
        IWorkspace workspace,
        string path,
        TextFileFormat format,
        EditorConfigProperties? editorConfig,
        bool isAutomatic,
        bool tidies,
        TaskCompletionSource done
    ) {
        var document = page.Document;
        var name = workspace.GetName(path);
        var encodingName = FormatNames.OfEncoding(format);
        var isOtherFile = !document.IsFile(workspace.Kind, path);
        var token = parent.DisposedToken;

        if (document.IsLossy && (isAutomatic || !Ask(new Question(
            // TRANSLATORS: {0} is a file's name, {1} an encoding's, such as UTF-8.
            _("Saving {0} as {1} will change characters that couldn't be read. Save anyway?", name, encodingName),
            QuestionButtons.Save,
            IsNoDefault: true
        )))) {
            return SaveOutcome.NotSaved;
        }

        // Any edit from here on, even one undone, leaves the document modified once it's written, and
        // so does a line ending chosen meanwhile.
        var editsBefore = page.EditCount;
        var formatBefore = document.Format;
        TidiedText? tidied;
        ContentFingerprint written;

        try {
            var original = page.Editor.Value;
            editorConfig ??= await ReadEditorConfigAsync(workspace, path);
            if (page.IsDisposed) {
                return SaveOutcome.NotSaved;
            }

            // The file gets the text tidied; the editor, once it's written, as one edit Undo takes back.
            tidied = tidies ? SaveTidier.Tidy(original, editorConfig) : null;
            var text = tidied?.ApplyTo(original) ?? original;
            var bytes = await Task.Run(() => TextFileEncoder.TryEncodeExactly(text, format), token);
            if (bytes is null && isAutomatic) {
                logger.Information("Not saving {Path} automatically: {CodePage} can't hold its text", path, format.CodePage);
                return SaveOutcome.NotSaved;
            }

            if (bytes is null) {
                if (!document.IsLossy && !Ask(new Question(
                    // TRANSLATORS: {0} is a file's name, {1} an encoding's, such as Windows-1251.
                    _("{0} has characters that {1} can't store. Saving will change them. Save anyway?", name, encodingName),
                    QuestionButtons.Save,
                    IsNoDefault: true
                ))) {
                    return SaveOutcome.NotSaved;
                }

                bytes = await Task.Run(() => TextFileEncoder.Encode(text, format), token);
            }

            // A save of its own never writes over what the user hasn't seen: a file changed or gone
            // since the app last read or wrote it, which the watch hasn't reported yet, or never will.
            if (isAutomatic) {
                var known = document.DiskContent;
                var state = await ReadDiskStateAsync(workspace, path, known, token, isAutomatic: true);
                if (state is not DiskState.AsKnown && !(state is DiskState.Missing && known is null)) {
                    logger.Information("Not saving {Path} automatically: it changed on disk, or went, since it was read", path);
                    if (!page.IsDisposed) {
                        CheckOnDisk(page);
                    }

                    return SaveOutcome.NotSaved;
                }
            } else if (!isOtherFile && !await MaySaveOverDiskAsync(page, workspace, path, name, token)) {
                return SaveOutcome.NotSaved;
            }

            written = ContentFingerprint.Of(bytes);
            // The watch may report the save before it's done; what it brings is the app's own.
            document.WritingContent = written;

            await workspace.WriteFileAsync(path, bytes, token);
        } catch (WorkspaceException error) when (error.Error == WorkspaceError.AccessDenied && !isAutomatic) {
            logger.Warning(error, "Unable to save {Path}", path);
            // Save As's own write would wait for this one.
            EndWrite(page, done);
            if (page.IsDisposed || !Ask(new Question(
                // TRANSLATORS: {0} is a file's name. The buttons are Save As and Cancel.
                _("Stilion couldn't save {0}: you don't have permission to write there. Save it somewhere else?", name),
                QuestionButtons.SaveElsewhere
            ))) {
                return SaveOutcome.NotSaved;
            }

            return await SaveAsAsync(page, format) ? SaveOutcome.Saved : SaveOutcome.NotSaved;
        } catch (WorkspaceException error) {
            return Fail(error, SaveFailureMessage(name, error.Error));
        } catch (OutOfMemoryException error) {
            // A large file takes several times its size to save. The file is as it was: its new content goes in whole.
            // TRANSLATORS: {0} is a file's name.
            return Fail(error, _("Stilion couldn't save {0}: there isn't enough memory free.", name));
        } catch (OperationCanceledException) {
            return SaveOutcome.NotSaved;
        } finally {
            document.WritingContent = null;
        }

        if (page.IsDisposed) {
            return SaveOutcome.Saved;
        }

        // The explorer renamed or moved its file while it was written: what was written isn't
        // the document's file now, so the document keeps its changes for the next save.
        if (!isOtherFile && !document.IsFile(workspace.Kind, path)) {
            logger.Information("{Path} moved while it was saved; the document stays modified", path);
            if (!isAutomatic) {
                // TRANSLATORS: {0} is a file's name.
                Tell(_("{0} was moved or renamed while it was saved. Save it again.", name));
            }

            return SaveOutcome.NotSaved;
        }

        if (isOtherFile) {
            page.SetFile(workspace, path);
            page.SetLanguage(name);
        }

        // Unless the text changed while it was written, as it may meanwhile.
        var isUnchanged = page.EditCount == editsBefore;
        if (tidied is not null && isUnchanged) {
            try {
                page.ApplyTidied(tidied);
            } catch (OutOfMemoryException error) {
                // The file has it all the same; the document stays modified, since it shows something else.
                logger.Warning(error, "Unable to tidy the text of {Path} in the editor as in the file", path);
                isUnchanged = false;
            }
        }

        // The document takes the format written, but a line ending chosen while it was written, which
        // its next save writes.
        document.Format = document.Format == formatBefore
            ? format
            : format with { LineEnding = document.Format.LineEnding };
        var isFormatWritten = document.Format == format;

        document.IsLossy = false;
        document.DiskContent = written;
        // The file is there again.
        document.IsDeletedFromDisk = false;
        page.ApplyEditorConfig(editorConfig);
        // The editor shows what was written, tidied as the file is.
        if (isUnchanged && isFormatWritten) {
            page.Editor.IsModified = false;
        }

        tabs.ShowLabel(page);
        DocumentChanged?.Invoke(this, page);
        Saved?.Invoke(this, page);
        logger.Information(
            isAutomatic ? "Saved {Path} automatically: code page {CodePage}, {LineEnding}" : "Saved {Path}: code page {CodePage}, {LineEnding}",
            path,
            format.CodePage,
            format.LineEnding
        );
        return SaveOutcome.Saved;

        // Says why nothing was written, or, for an automatic save, gives it back.
        SaveOutcome Fail(Exception error, string failure) {
            logger.Warning(error, isAutomatic ? "Unable to save {Path} automatically" : "Unable to save {Path}", path);
            if (isAutomatic) {
                return SaveOutcome.Failed(failure);
            }

            ShowError(failure);
            return SaveOutcome.NotSaved;
        }
    }

    /// <summary>
    /// Whether <paramref name="page"/>'s editor holds <paramref name="shown"/>, the file's text just
    /// put in, as it is, its line breaks aside. RichEdit turns LINE SEPARATOR into VT and PARAGRAPH
    /// SEPARATOR into a line break by itself, so a save would change them: when it doesn't, the
    /// document is <see cref="Document.IsLossy"/>, and Save asks first, as for bytes that couldn't be read.
    /// </summary>
    private bool KeepsShownText(EditorPage page, string shown) {
        if (String.Equals(page.Text, EditorPage.ToControlLineBreaks(shown), StringComparison.Ordinal)) {
            return true;
        }

        NoteChangedByTheEditor(page);
        return false;
    }

    /// <summary>The editor doesn't hold <paramref name="page"/>'s text as it was read: Save asks first.</summary>
    private void NoteChangedByTheEditor(EditorPage page) {
        page.Document.IsLossy = true;
        logger.Information("The editor changed characters of {Path} as it took them; saving asks first", page.Document.Path);
    }

    /// <summary>What is said of a file whose characters the editor changed as it took them (<see cref="KeepsShownText"/>).</summary>
    private static string ChangedByTheEditorNote(string name) =>
        // TRANSLATORS: {0} is a file's name.
        _("{0} has characters the editor can't keep as they are, such as line separators. Saving will change them.", name);

    /// <summary>
    /// Whether a save by hand of <paramref name="page"/>'s document may write over its own file,
    /// <paramref name="path"/> of <paramref name="workspace"/>, named <paramref name="name"/>: yes,
    /// unless another program changed the file since the app last read or wrote it, whether the
    /// watcher has a question waiting about it (<see cref="HasDiskQuestion"/>), as for a tab in the
    /// background that Save All or closing the window saves, or hasn't heard of it yet; or unless it
    /// can't be told, since the file couldn't be read. Then its tab is made current, and the user is
    /// asked first (Escape is No). A file gone is written again.
    /// </summary>
    /// <remarks>
    /// Answered no, the document stays modified, and the question about the file waits still;
    /// answered yes, the save's end forgets it (<see cref="Saved"/>).
    /// </remarks>
    private async Task<bool> MaySaveOverDiskAsync(
        EditorPage page,
        IWorkspace workspace,
        string path,
        string name,
        CancellationToken token
    ) {
        // A question waiting says enough: the file needn't be read.
        var state = HasDiskQuestion(page)
            ? DiskState.Changed
            : await ReadDiskStateAsync(workspace, path, page.Document.DiskContent, token);
        if (state is not (DiskState.Changed or DiskState.Unreadable)) {
            return true;
        }

        if (page.IsDisposed || !tabs.Pages.Contains(page)) {
            return false;
        }

        logger.Information("Asking before saving over {Path}: what is on disk is {DiskState}", path, state);
        // The question is about the document shown.
        if (!ReferenceEquals(tabs.Current, page)) {
            tabs.Select(page);
        }

        return Ask(new Question(
            state == DiskState.Unreadable
                // TRANSLATORS: {0} is a file's name. Another program has the file open, or its disk doesn't answer.
                // The buttons are Save and Don't Save.
                ? _("Stilion couldn't check whether {0} changed on disk. Save over it?", name)
                // TRANSLATORS: {0} is a file's name. The buttons are Save and Don't Save.
                : _("{0} changed on disk since Stilion read it. Save over it?", name),
            QuestionButtons.Save,
            IsNoDefault: true
        )) && !page.IsDisposed;
    }

    /// <summary>
    /// What <paramref name="path"/> of <paramref name="workspace"/> holds next to what the app last
    /// read from it or wrote to it (<paramref name="known"/>, null when no file held anything yet, as
    /// for a new file), read off the GUI thread.
    /// </summary>
    /// <remarks>
    /// Before an automatic save (<paramref name="isAutomatic"/>), one that can't be looked at, as when its share doesn't
    /// answer, throws, so the user is told that nothing is saved; one another program has open for a moment doesn't.
    /// Before a save by hand, one another program has open is tried again for as long as a write waits for it
    /// (<see cref="LocalWorkspace.HeldFileRetryDelays"/>): that program may be writing it.
    /// </remarks>
    private async Task<DiskState> ReadDiskStateAsync(
        IWorkspace workspace,
        string path,
        ContentFingerprint? known,
        CancellationToken token,
        bool isAutomatic = false
    ) {
        var delays = LocalWorkspace.HeldFileRetryDelays;
        for (var waits = 0; ; waits++) {
            try {
                return await Task.Run(
                    async () => {
                        var info = await workspace.GetInfoAsync(path, token).ConfigureAwait(false);
                        if (info is null) {
                            return DiskState.Missing;
                        }

                        if (IgnoreRules.IsFolder(info.Kind)) {
                            return DiskState.Folder;
                        }

                        // Another size says enough, however large the file is.
                        if (known is null || info.Size != known.Length) {
                            return DiskState.Changed;
                        }

                        var bytes = await workspace.ReadFileAsync(path, token).ConfigureAwait(false);
                        return ContentFingerprint.Of(bytes) == known ? DiskState.AsKnown : DiskState.Changed;
                    },
                    token
                );
            } catch (WorkspaceException error) when (error.Error == WorkspaceError.NotFound) {
                return DiskState.Missing;
            } catch (WorkspaceException error) when (
                error.Error == WorkspaceError.InUse && !isAutomatic && waits < delays.Count
            ) {
                logger.Debug(error, "{Path} is in use; trying again to check it before saving it", path);
            } catch (WorkspaceException error) when (!isAutomatic || error.Error == WorkspaceError.InUse) {
                logger.Debug(error, "Unable to read {Path} to check it before saving it", path);
                return DiskState.Unreadable;
            }

            await Task.Delay(delays[waits], token);
        }
    }

    /// <summary>
    /// What the <c>.editorconfig</c> files say about <paramref name="path"/> of
    /// <paramref name="workspace"/>; nothing when they can't be read, the window went away, or
    /// <paramref name="token"/> is canceled.
    /// </summary>
    private async Task<EditorConfigProperties> ReadEditorConfigAsync(
        IWorkspace workspace,
        string path,
        CancellationToken? token = null
    ) {
        try {
            return await EditorConfigReader.ReadAsync(workspace, path, token ?? parent.DisposedToken);
        } catch (OperationCanceledException) {
            return EditorConfigProperties.None;
        } catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException) {
            // The reader treats a file it can't read as none; anything else is a path it can't search.
            logger.Warning(error, "Unable to read the .editorconfig files of {Path}", path);
            return EditorConfigProperties.None;
        }
    }

    /// <summary>Says <paramref name="message"/> through the announcer, and shows it in the status bar.</summary>
    internal void Tell(string message) {
        announcer.Announce(message, AnnouncementPriority.Medium);
        ShowMessage(message);
    }

    /// <summary>Asks with the native file dialog where to save the document <paramref name="name"/>, starting in <paramref name="folder"/>.</summary>
    private string? ChooseSavePathInDialog(string? folder, string name) {
        using FileDialog dialog = new(
            parent,
            // TRANSLATORS: The title of Windows' dialog for saving a file.
            _("Save As"),
            defaultDirectory: folder ?? String.Empty,
            defaultFileName: name,
            wildcard: FileFilter.AllFiles,
            style: FileDialogStyle.Save | FileDialogStyle.OverwritePrompt
        );
        return dialog.ShowModal() == StandardId.Ok ? dialog.Path : null;
    }
}
