using Oire.Punctum.Engine.Text;
using Oire.Punctum.Engine.Workspaces;
using Oire.Punctum.Services;
using Oire.Punctum.Ui;
using Oire.Punctum.Ui.Dialogs;
using Serilog;
using WxKit;
using static WxKit.Gettext;
using App = Oire.Punctum.Utils.Constants.App;

namespace Oire.Punctum.Documents;

/// <summary>
/// Opens files into a window's tabs and saves them, through each document's workspace: the
/// encoding and the line endings a file was read with are the ones it's written back with, and
/// what the decoder found wrong is said or asked about.
/// </summary>
/// <remarks>
/// <para>
/// Opening reads and decodes off the GUI thread. A binary file asks first, then opens read-only and
/// is never saved; a file over the large-file limit opens without coloring; a file over
/// <see cref="MaximumFileMegabytes"/> doesn't open and says why; a guessed encoding, and mixed line
/// endings, are said once.
/// </para>
/// <para>
/// Saving clears the modified flag only once the write succeeded, and only if the text didn't
/// change meanwhile. Access denied offers Save As; any other failure is told in one sentence, and
/// the text stays. Text read with bytes its encoding couldn't hold, or holding characters the
/// encoding can't write, asks before it's saved.
/// </para>
/// <para>
/// The questions, the messages and the file dialogs go through delegates tests replace, since the
/// dialogs wait for the user. Every member must be called on the GUI thread.
/// </para>
/// </remarks>
internal sealed class DocumentService {
    /// <summary>
    /// The largest file that opens, in megabytes: past it, RichEdit and the editor's change tracking
    /// grow too slow to type in (Task 11's measurements, in the plan).
    /// </summary>
    public const int MaximumFileMegabytes = 100;

    /// <summary>A megabyte, in bytes.</summary>
    private const long Megabyte = 1024 * 1024;

    /// <summary>How long a file may take to open before "Opening X." is said.</summary>
    internal static readonly TimeSpan DefaultOpeningNoticeDelay = TimeSpan.FromSeconds(1);

    private readonly Window parent;
    private readonly EditorTabs tabs;
    private readonly IAnnouncer announcer;
    private readonly SettingsService settings;
    private readonly ILogger logger = Log.ForContext<DocumentService>();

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

    /// <summary>Tells the user something went wrong; tests replace it, since it waits for the user.</summary>
    internal Action<string> ShowError { get; set; }

    /// <summary>Puts a message in the status bar; the window sets it.</summary>
    internal Action<string> ShowMessage { get; set; } = static _ => { };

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

    /// <summary>How long a file may take to open before "Opening X." is said; tests shorten it.</summary>
    internal TimeSpan OpeningNoticeDelay { get; set; } = DefaultOpeningNoticeDelay;

    /// <summary>The largest file that opens, in bytes; tests lower it.</summary>
    internal long MaximumFileBytes { get; set; } = MaximumFileMegabytes * Megabyte;

    /// <summary>
    /// Opens the file <paramref name="path"/> of <paramref name="workspace"/>, or switches to its tab
    /// when it's open already. It goes on a tab of its own, unless the current tab holds an untitled
    /// document still empty and unchanged, which it takes the place of; the focus goes to its editor.
    /// </summary>
    /// <param name="workspace">The workspace the file is read, and later written, through.</param>
    /// <param name="path">The file, in the workspace's own path form.</param>
    /// <returns>The file's page, or null when it didn't open: the user said no, or it couldn't be read.</returns>
    public async Task<EditorPage?> OpenAsync(IWorkspace workspace, string path) {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentException.ThrowIfNullOrEmpty(path);

        if (tabs.Find(workspace.Kind, path) is { } open) {
            tabs.Select(open);
            return open;
        }

        var name = workspace.GetName(path);
        if (await ReadAsync(workspace, path, name, codePage: null) is not { } read) {
            return null;
        }

        var (file, size) = read;

        var isBinary = file.Has(TextFileProblem.Binary);
        if (isBinary && !Ask(new Question(
            _("{0} looks like a binary file. Open it anyway?", name),
            _("&Open"),
            _("Do&n't Open"),
            IsNoDefault: true
        ))) {
            tabs.FocusCurrent();
            return null;
        }

        // Opened meanwhile, by a second Open of the same file.
        if (tabs.Find(workspace.Kind, path) is { } opened) {
            tabs.Select(opened);
            return opened;
        }

        var page = tabs.Current is { } current && IsUntouched(current) ? current : tabs.Add();
        var document = page.Document;
        document.Format = file.Format;
        document.IsBinary = isBinary;
        document.IsLossy = file.Has(TextFileProblem.Lossy);
        document.IsLargeFile = size > LargeFileLimitBytes;
        // Before the text is shown and colored: the screen reader reads the title when the window
        // comes back to the front, which may be before then.
        page.SetFile(workspace, path);
        tabs.ShowLabel(page);
        tabs.Select(page);
        page.ShowText(isBinary ? ShowNulCharacters(file.Text) : file.Text, Path.GetExtension(name));
        // Once its color is set: RichEdit's TOM styles no text of a read-only control.
        document.IsReadOnly = isBinary;
        ShowMessage(String.Empty);
        DocumentChanged?.Invoke(this, page);
        logger.Information(
            "Opened {Path}: {Size} bytes, code page {CodePage}, {LineEnding}, problems {Problems}",
            path,
            size,
            file.Format.CodePage,
            file.Format.LineEnding,
            file.Problems
        );

        List<string> notes = [];
        if (file.Has(TextFileProblem.InvalidUtf8)) {
            notes.Add(_(
                "{0} isn't UTF-8. Opened as {1}. Reopen with Encoding, on the File menu, chooses another.",
                name,
                FormatNames.OfEncoding(file.Format)
            ));
        }

        if (file.Has(TextFileProblem.MixedLineEndings)) {
            notes.Add(_("{0} had mixed line endings. They're all LF now.", name));
        }

        if (notes.Count > 0) {
            Tell(String.Join(" ", notes));
        }

        return page;
    }

    /// <summary>
    /// Saves <paramref name="page"/>'s document in its format, through its workspace, or, while it's
    /// untitled, where the user chooses (<see cref="SaveAsAsync"/>).
    /// </summary>
    /// <returns>Whether it was saved: false when the user canceled or said no, or the write failed.</returns>
    public Task<bool> SaveAsync(EditorPage page) {
        ArgumentNullException.ThrowIfNull(page);

        var document = page.Document;
        if (!document.CanSave) {
            return Task.FromResult(false);
        }

        return document.Workspace is { } workspace && document.Path is { } path
            ? WriteAsync(page, workspace, path, document.Format)
            : SaveAsAsync(page);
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

        var folder = document.Workspace is { } own && document.Path is { } ownPath ? own.GetParent(ownPath) : null;
        if (ChooseSavePath(folder, document.Name) is not { } chosen) {
            return false;
        }

        var path = Path.GetFullPath(chosen);
        // A local workspace holds nothing to dispose; Task 22 gives files under the open folder its workspace.
        LocalWorkspace workspace = new(Path.GetDirectoryName(path) ?? path);
        return await WriteAsync(page, workspace, path, format ?? document.Format);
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

        var document = page.Document;
        if (document.Workspace is not { } workspace || document.Path is not { } path) {
            return false;
        }

        var name = document.Name;
        if (ChooseEncoding(_("Reopen with Encoding"), false, document.Format) is not { } choice) {
            return false;
        }

        if (document.IsModified && !Ask(new Question(
            _("Reopening {0} discards your changes. Reopen it anyway?", name),
            _("&Reopen"),
            _("Do&n't Reopen"),
            IsNoDefault: true
        ))) {
            return false;
        }

        if (await ReadAsync(workspace, path, name, choice.CodePage) is not { File: var file } || page.IsDisposed) {
            return false;
        }

        document.Format = file.Format;
        document.IsBinary = file.Has(TextFileProblem.Binary);
        document.IsLossy = file.Has(TextFileProblem.Lossy);
        // Editable while its text goes in and its color is set, which TOM refuses a read-only control.
        document.IsReadOnly = false;
        tabs.Select(page);
        page.ShowText(document.IsBinary ? ShowNulCharacters(file.Text) : file.Text, Path.GetExtension(name));
        document.IsReadOnly = document.IsBinary;
        ShowMessage(String.Empty);
        tabs.ShowLabel(page);
        DocumentChanged?.Invoke(this, page);
        logger.Information("Reopened {Path} with code page {CodePage}", path, file.Format.CodePage);
        if (document.IsLossy) {
            Tell(_(
                "Some bytes of {0} aren't {1} characters. Saving will change them.",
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
        if (!document.CanSave
            || ChooseEncoding(_("Save with Encoding"), true, document.Format) is not { } choice) {
            return false;
        }

        var format = document.Format with { CodePage = choice.CodePage, HasByteOrderMark = choice.HasByteOrderMark };
        return document.Workspace is { } workspace && document.Path is { } path
            ? await WriteAsync(page, workspace, path, format)
            : await SaveAsAsync(page, format);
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
        page.Editor.MarkDirty();
        tabs.ShowLabel(page);
        DocumentChanged?.Invoke(this, page);
    }

    /// <summary>
    /// What the user is told when a file isn't saved, for <paramref name="error"/>; access denied
    /// asks instead (<see cref="WriteAsync"/>).
    /// </summary>
    internal static string SaveFailureMessage(string name, WorkspaceError error) => error switch {
        WorkspaceError.NotFound => _("Punctum couldn't save {0}: its folder isn't there.", name),
        WorkspaceError.AccessDenied => _("Punctum couldn't save {0}: you may not write there.", name),
        _ => _("Punctum couldn't save {0}. The log has the details.", name),
    };

    /// <summary>What the user is told when a file doesn't open, for <paramref name="error"/>.</summary>
    internal static string OpenFailureMessage(string name, WorkspaceError error) => error switch {
        WorkspaceError.NotFound => _("Punctum couldn't open {0}: the file isn't there.", name),
        WorkspaceError.AccessDenied => _("Punctum couldn't open {0}: you may not read it.", name),
        _ => _("Punctum couldn't open {0}. The log has the details.", name),
    };

    /// <summary><paramref name="text"/> with each NUL character as U+2400, the symbol for NUL, which a screen reader can say.</summary>
    internal static string ShowNulCharacters(string text) => text.Replace('\0', '\u2400');

    /// <summary>
    /// Whether <paramref name="page"/> holds an untitled document still empty and unchanged, which a
    /// file opened takes the place of.
    /// </summary>
    private static bool IsUntouched(EditorPage page) =>
        page.Document.IsUntitled && !page.Document.IsModified && page.Editor.LastPosition == 0;

    /// <summary>The large-file limit, in bytes, as the settings say now.</summary>
    private long LargeFileLimitBytes => settings.Current.Editor.LargeFileLimitMegabytes * Megabyte;

    /// <summary>
    /// Reads and decodes the file off the GUI thread, saying "Opening X." when it takes longer than
    /// <see cref="OpeningNoticeDelay"/>, and says why when it can't: it's over the largest size that
    /// opens, or the workspace failed.
    /// </summary>
    /// <returns>The decoded file and its size in bytes, or null when it didn't open.</returns>
    private async Task<(DecodedTextFile File, long Size)?> ReadAsync(
        IWorkspace workspace,
        string path,
        string name,
        int? codePage
    ) {
        var token = parent.DisposedToken;
        var maximum = MaximumFileBytes;
        var reading = Task.Run<(DecodedTextFile? File, long Size)>(
            async () => {
                // The size first, so a file too large to open isn't read.
                if (await workspace.GetInfoAsync(path, token).ConfigureAwait(false) is { Size: var listed }
                    && listed > maximum) {
                    return (null, listed);
                }

                var bytes = await workspace.ReadFileAsync(path, token).ConfigureAwait(false);
                if (bytes.Length > maximum) {
                    return (null, bytes.Length);
                }

                return (TextFileDecoder.Decode(bytes, codePage), bytes.Length);
            },
            token
        );

        try {
            if (await Task.WhenAny(reading, Task.Delay(OpeningNoticeDelay, CancellationToken.None)) != reading
                && !parent.IsDisposed) {
                Tell(_("Opening {0}.", name));
            }

            var (decoded, size) = await reading;
            if (decoded is null) {
                logger.Warning("Not opening {Path}: {Size} bytes is over {Maximum}", path, size, maximum);
                ShowError(_(
                    "{0} is {1} MB. Punctum opens files up to {2} MB.",
                    name,
                    (size + Megabyte - 1) / Megabyte,
                    maximum / Megabyte
                ));
                tabs.FocusCurrent();
                return null;
            }

            return (decoded, size);
        } catch (WorkspaceException error) {
            logger.Warning(error, "Unable to open {Path}", path);
            ShowError(OpenFailureMessage(name, error.Error));
            tabs.FocusCurrent();
            return null;
        } catch (OperationCanceledException) {
            // The window went away while the file was read.
            return null;
        }
    }

    /// <summary>
    /// Writes <paramref name="page"/>'s text to <paramref name="path"/> of <paramref name="workspace"/>
    /// in <paramref name="format"/>, asking first when the save would change characters; then the
    /// document holds that file in that format, unmodified unless the text changed meanwhile.
    /// </summary>
    private async Task<bool> WriteAsync(EditorPage page, IWorkspace workspace, string path, TextFileFormat format) {
        var document = page.Document;
        var name = workspace.GetName(path);
        var encodingName = FormatNames.OfEncoding(format);
        var isOtherFile = !document.IsFile(workspace.Kind, path);
        var text = page.Editor.Value;
        var token = parent.DisposedToken;

        if (document.IsLossy && !Ask(new Question(
            _("Saving {0} as {1} will change characters that couldn't be read. Save anyway?", name, encodingName),
            _("&Save"),
            _("Do&n't Save"),
            IsNoDefault: true
        ))) {
            return false;
        }

        try {
            var bytes = await Task.Run(() => TextFileEncoder.TryEncodeExactly(text, format), token);
            if (bytes is null) {
                if (!document.IsLossy && !Ask(new Question(
                    _("{0} has characters {1} can't hold. Saving will change them. Save anyway?", name, encodingName),
                    _("&Save"),
                    _("Do&n't Save"),
                    IsNoDefault: true
                ))) {
                    return false;
                }

                bytes = await Task.Run(() => TextFileEncoder.Encode(text, format), token);
            }

            await workspace.WriteFileAsync(path, bytes, token);
        } catch (WorkspaceException error) when (error.Error == WorkspaceError.AccessDenied) {
            logger.Warning(error, "Unable to save {Path}", path);
            if (page.IsDisposed || !Ask(new Question(
                _("Punctum couldn't save {0}: you may not write there. Save it somewhere else?", name),
                _("Save &As..."),
                _("Cancel")
            ))) {
                return false;
            }

            return await SaveAsAsync(page, format);
        } catch (WorkspaceException error) {
            logger.Warning(error, "Unable to save {Path}", path);
            ShowError(SaveFailureMessage(name, error.Error));
            return false;
        } catch (OperationCanceledException) {
            return false;
        }

        if (page.IsDisposed) {
            return true;
        }

        if (isOtherFile) {
            page.SetFile(workspace, path);
            page.SetLanguage(Path.GetExtension(name));
        }

        document.Format = format;
        document.IsLossy = false;
        if (String.Equals(page.Editor.Value, text, StringComparison.Ordinal)) {
            page.Editor.DiscardEdits();
        }

        tabs.ShowLabel(page);
        DocumentChanged?.Invoke(this, page);
        logger.Information("Saved {Path}: code page {CodePage}, {LineEnding}", path, format.CodePage, format.LineEnding);
        return true;
    }

    /// <summary>Says <paramref name="message"/> through the announcer, and shows it in the status bar.</summary>
    private void Tell(string message) {
        announcer.Announce(message, AnnouncementPriority.Medium);
        ShowMessage(message);
    }

    /// <summary>Asks with the native file dialog where to save the document <paramref name="name"/>, starting in <paramref name="folder"/>.</summary>
    private string? ChooseSavePathInDialog(string? folder, string name) {
        using FileDialog dialog = new(
            parent,
            _("Save As"),
            defaultDirectory: folder ?? String.Empty,
            defaultFileName: name,
            wildcard: _("All files (*.*)|*.*"),
            style: FileDialogStyle.Save | FileDialogStyle.OverwritePrompt
        );
        return dialog.ShowModal() == StandardId.Ok ? dialog.Path : null;
    }
}
