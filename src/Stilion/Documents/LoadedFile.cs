using Oire.Stilion.Engine.Text;

namespace Oire.Stilion.Documents;

/// <summary>A file read and decoded, not shown yet.</summary>
/// <param name="File">Its text and format.</param>
/// <param name="Content">The fingerprint of its bytes.</param>
/// <param name="WrittenAt">When it was last written, as of just before it was read; null when nobody knows.</param>
internal sealed record LoadedFile(DecodedTextFile File, ContentFingerprint Content, DateTimeOffset? WrittenAt) {
    /// <summary>How many bytes it has.</summary>
    public long Size => Content.Length;

    /// <summary>Whether it's a binary file.</summary>
    public bool IsBinary => File.Has(TextFileProblem.Binary);

    /// <summary>Its text as the editor shows it: a NUL in a binary file as a character a screen reader can say.</summary>
    public string ShownText => IsBinary ? DocumentService.ShowNulCharacters(File.Text) : File.Text;
}
