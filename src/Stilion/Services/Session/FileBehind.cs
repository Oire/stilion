using Oire.Stilion.Documents;
using Oire.Stilion.Engine.Text;

namespace Oire.Stilion.Services.Session;

/// <summary>
/// The file an unsaved text was made against, as its document knew it: what a backup must be kept with, or the next start
/// would take an older text for one made against a file saved since, and a save would write over that file without asking.
/// </summary>
/// <param name="Path">The file; null while untitled.</param>
/// <param name="Format">How it stores its text.</param>
/// <param name="Content">What it held when the app last read or wrote it (<see cref="Document.DiskContent"/>).</param>
/// <param name="IsLossy">Whether the text doesn't encode back into that (<see cref="Document.IsLossy"/>).</param>
internal sealed record FileBehind(string? Path, TextFileFormat Format, ContentFingerprint? Content, bool IsLossy) {
    /// <summary>The file behind <paramref name="document"/> now.</summary>
    public static FileBehind Of(Document document) {
        ArgumentNullException.ThrowIfNull(document);

        return new FileBehind(document.Path, document.Format, document.DiskContent, document.IsLossy);
    }
}
