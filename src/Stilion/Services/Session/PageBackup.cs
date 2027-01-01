namespace Oire.Stilion.Services.Session;

/// <summary>
/// The backup of one page's unsaved text, while it has some: the one its text goes to next, and the last one written.
/// </summary>
/// <remarks>
/// A backup's name stands for one <see cref="FileBehind"/> for good: once the document's file is another, or holds something
/// else, the text goes to a backup of another name, and the one before stays until a session file that names the new one is
/// written. So the session file on disk never gives a text a file it wasn't made against, whatever fails, or ends the app,
/// in between.
/// </remarks>
internal sealed class PageBackup {
    private volatile WrittenBackup? written;

    /// <summary>
    /// The name of the backup the page's text goes to next, in the session's <c>backups</c> folder; empty until it's given
    /// one. GUI thread only.
    /// </summary>
    public string FileName { get; private set; } = String.Empty;

    /// <summary>The file the text of <see cref="FileName"/> is made against. GUI thread only.</summary>
    public FileBehind? File { get; private set; }

    /// <summary>
    /// The page's last backup written, of <see cref="FileName"/> or of a name before; null while there's none. The writes,
    /// off the GUI thread, set it.
    /// </summary>
    public WrittenBackup? Written {
        get => written;
        set => written = value;
    }

    /// <summary>The page's text, made against <paramref name="file"/>, goes to the backup <paramref name="fileName"/> from now on.</summary>
    public void Name(string fileName, FileBehind file) => (FileName, File) = (fileName, file);

    /// <summary>
    /// Whether <paramref name="fileName"/>, one the page's text goes or went to, is on disk with the page's text at
    /// <paramref name="editCount"/>.
    /// </summary>
    public bool IsWritten(string fileName, int editCount) =>
        Written is { } last && last.EditCount == editCount
            && String.Equals(last.Tab.Backup, fileName, StringComparison.OrdinalIgnoreCase);
}
