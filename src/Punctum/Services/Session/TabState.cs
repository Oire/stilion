using Oire.Punctum.Documents;
using Oire.Punctum.Engine.Text;
using CodePageNumber = Oire.Punctum.Engine.Utils.Constants.CodePage;

namespace Oire.Punctum.Services.Session;

/// <summary>One tab of a window of the session (<see cref="WindowState"/>).</summary>
internal sealed record TabState {
    /// <summary>
    /// What <see cref="Language"/> says for plain text chosen by hand, over a language the file's name
    /// gives: VS Code's id for plain text.
    /// </summary>
    public const string PlainTextLanguage = "plaintext";

    /// <summary>The file, a local path; null for an untitled document.</summary>
    public string? Path { get; set; }

    /// <summary>The name an untitled document went by, such as "Untitled 1"; null for a file.</summary>
    public string? UntitledName { get; set; }

    /// <summary>The code page its file is read and written in.</summary>
    public int CodePage { get; set; } = CodePageNumber.Utf8;

    /// <summary>Whether its file starts with a byte order mark.</summary>
    public bool ByteOrderMark { get; set; }

    /// <summary>The line endings its file is written with.</summary>
    public LineEnding LineEnding { get; set; }

    /// <summary>
    /// The id of the language it was colored as, only when chosen by hand (View, Change Language), or
    /// <see cref="PlainTextLanguage"/> for plain text chosen by hand; null when the file's name gave it.
    /// </summary>
    public string? Language { get; set; }

    /// <summary>Where the selection started, the caret's position with nothing selected.</summary>
    public int SelectionStart { get; set; }

    /// <summary>How many characters were selected.</summary>
    public int SelectionLength { get; set; }

    /// <summary>The first text line in view, counted from 0, as the file counts its lines.</summary>
    public int FirstVisibleLine { get; set; }

    /// <summary>
    /// The name of its backup in the session's <c>backups</c> folder, the unsaved text, while it had
    /// changes; null when it had none.
    /// </summary>
    public string? Backup { get; set; }

    /// <summary>
    /// What its file held when the app last read or wrote it, so a file changed on disk since the
    /// backup is told from one left alone; null for an untitled document.
    /// </summary>
    public ContentFingerprint? DiskContent { get; set; }

    /// <summary>
    /// Whether its text doesn't encode back into what its file held (<see cref="Document.IsLossy"/>):
    /// restored from its backup, it still asks before Save writes it, and never saves itself.
    /// </summary>
    public bool Lossy { get; set; }
}
