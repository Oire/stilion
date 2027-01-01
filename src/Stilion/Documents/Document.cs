using Oire.Stilion.Engine.EditorConfig;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Workspaces;
using WxKit;
using static Oire.Stilion.Utils.Translation;
using CodePage = Oire.Stilion.Engine.Utils.Constants.CodePage;

namespace Oire.Stilion.Documents;

/// <summary>
/// What one <see cref="Ui.EditorPage"/> holds: its file, through the workspace it came from (none
/// while untitled), how the file stores its text, its language, and whether the text was changed
/// since it was opened or saved, read from the editor itself.
/// </summary>
/// <remarks>
/// The workspace isn't the document's to dispose: a folder's is shared by its documents (Task 22).
/// Every member must be called on the GUI thread.
/// </remarks>
internal sealed class Document {
    /// <summary>
    /// The format of an untitled document, which the status bar shows until it's saved: UTF-8 with no
    /// byte order mark, LF, which a new file is saved as unless its <c>.editorconfig</c> says otherwise.
    /// </summary>
    public static readonly TextFileFormat UntitledFormat = new(CodePage.Utf8, false, LineEnding.Lf);

    private readonly TextCtrl editor;
    private string untitledName;

    /// <summary>Creates an untitled document shown in <paramref name="editor"/>.</summary>
    /// <param name="editor">The control the text is shown and edited in.</param>
    /// <param name="untitledName">Its name until it has a file, such as "Untitled 1".</param>
    public Document(TextCtrl editor, string untitledName) {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentException.ThrowIfNullOrEmpty(untitledName);

        this.editor = editor;
        this.untitledName = untitledName;
    }

    /// <summary>The workspace the file is read and written through; null while untitled.</summary>
    public IWorkspace? Workspace { get; private set; }

    /// <summary>The file, in the workspace's own path form; null while untitled.</summary>
    public string? Path { get; private set; }

    /// <summary>Whether the document has no file yet.</summary>
    public bool IsUntitled => Path is null;

    /// <summary>The name it goes by until it has a file, such as "Untitled 1".</summary>
    public string UntitledName {
        get => untitledName;
        set {
            ArgumentException.ThrowIfNullOrEmpty(value);
            untitledName = value;
        }
    }

    /// <summary>The name shown and said for it: the file's name, or <see cref="UntitledName"/>.</summary>
    public string Name => Workspace is { } workspace && Path is { } path ? workspace.GetName(path) : untitledName;

    /// <summary>
    /// Whether its file was sent to the Recycle Bin from the explorer while its text had changes, or
    /// was deleted on disk by another program, which the document keeps: saving writes the file
    /// again. A save, another file, or the file back on disk clears it.
    /// </summary>
    public bool IsDeletedFromDisk { get; set; }

    /// <summary>
    /// What its file held when the app last read it or wrote it: a change on disk that brings the
    /// same bytes is no change, as the app's own save isn't. Set only once the editor shows that text, since a save
    /// writes over a file that holds this without asking. Null while untitled, and until then.
    /// </summary>
    public ContentFingerprint? DiskContent { get; set; }

    /// <summary>
    /// What a save is writing to its file now, which the change on disk it makes may bring before the
    /// save is done; null when no save is writing.
    /// </summary>
    public ContentFingerprint? WritingContent { get; set; }

    /// <summary>
    /// Whether <paramref name="content"/> is what the app last read from its file or wrote to it, or is
    /// writing now (<see cref="DiskContent"/>, <see cref="WritingContent"/>).
    /// </summary>
    public bool IsKnownContent(ContentFingerprint content) {
        ArgumentNullException.ThrowIfNull(content);

        return content == DiskContent || content == WritingContent;
    }

    /// <summary>
    /// The name its tab and the window's title show: <see cref="Name"/>, and "(deleted)" after it
    /// while <see cref="IsDeletedFromDisk"/>.
    /// </summary>
    // TRANSLATORS: {0} is a file's name, on its tab and in the window's title: the file is gone from the disk.
    public string ShownName => IsDeletedFromDisk ? _("{0} (deleted)", Name) : Name;

    /// <summary>How its file stores the text, which saving writes it back as.</summary>
    public TextFileFormat Format {
        get;
        set {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = UntitledFormat;

    /// <summary>
    /// The name of the text's language, as VS Code shows it, such as "C#", or "Plain Text" with no
    /// grammar.
    /// </summary>
    public string LanguageName {
        get;
        set {
            ArgumentException.ThrowIfNullOrEmpty(value);
            field = value;
        }
    } = _("Plain Text");

    /// <summary>
    /// Whether the text was changed since it was opened or saved: the editor's own modified flag,
    /// <c>EM_GETMODIFY</c>, which wxWidgets' <see cref="TextCtrl.IsModified"/> reads.
    /// </summary>
    public bool IsModified => editor.IsModified;

    /// <summary>
    /// Whether the file looked binary (<see cref="TextFileProblem.Binary"/>) and was opened anyway:
    /// read-only, its NUL characters shown as U+2400, and never saved, since saving would write
    /// those symbols over the bytes.
    /// </summary>
    public bool IsBinary { get; set; }

    /// <summary>
    /// Whether the text, as read, doesn't encode back into the bytes it came from
    /// (<see cref="TextFileProblem.Lossy"/>): saving it changes the characters that couldn't be read,
    /// so it asks first. A save clears it, since the file then holds the text.
    /// </summary>
    public bool IsLossy { get; set; }

    /// <summary>
    /// Whether the file is over the large-file limit (<c>editor.largeFileLimitMegabytes</c>): it's
    /// shown without coloring.
    /// </summary>
    public bool IsLargeFile { get; set; }

    /// <summary>
    /// What the <c>.editorconfig</c> files say about the document's file, read when it opened and
    /// again each time it's saved; nothing while it's untitled.
    /// </summary>
    public EditorConfigProperties EditorConfig {
        get;
        set {
            ArgumentNullException.ThrowIfNull(value);
            field = value;
        }
    } = EditorConfigProperties.None;

    /// <summary>
    /// Whether the editor doesn't hold the document's whole text: it's going in now, or didn't go in, as when the memory ran
    /// out. What the editor holds is then never saved over the file, nor backed up as its text.
    /// </summary>
    public bool IsIncomplete { get; set; }

    /// <summary>
    /// Whether the document may be saved: anything but a binary file opened anyway, or a text that isn't all there
    /// (<see cref="IsIncomplete"/>).
    /// </summary>
    public bool CanSave => !IsBinary && !IsIncomplete;

    /// <summary>Whether the text may not be edited. Setting it makes the editor read-only, or editable again.</summary>
    public bool IsReadOnly {
        get => !editor.IsEditable;
        set => editor.IsEditable = !value;
    }

    /// <summary>Gives the document its file: <paramref name="path"/> in <paramref name="workspace"/>.</summary>
    public void SetFile(IWorkspace workspace, string path) {
        ArgumentNullException.ThrowIfNull(workspace);
        ArgumentException.ThrowIfNullOrEmpty(path);

        Workspace = workspace;
        Path = path;
        IsDeletedFromDisk = false;
    }

    /// <summary>
    /// Whether the document's file is <paramref name="path"/> in a workspace of
    /// <paramref name="kind"/>, compared as its workspace's file system compares paths
    /// (<see cref="IWorkspace.PathComparison"/>): without letter case on Windows.
    /// </summary>
    public bool IsFile(WorkspaceKind kind, string path) {
        ArgumentNullException.ThrowIfNull(path);

        if (Workspace is not { } workspace || Path is not { } own || workspace.Kind != kind) {
            return false;
        }

        return String.Equals(own, path, workspace.PathComparison);
    }
}
