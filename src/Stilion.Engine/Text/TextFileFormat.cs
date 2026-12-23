namespace Oire.Stilion.Engine.Text;

/// <summary>
/// How a text file's text is stored as bytes: what <see cref="TextFileEncoder"/> needs to write the
/// text back as it was read.
/// </summary>
/// <param name="CodePage">
/// The encoding's code page, as .NET numbers it (65001 for UTF-8, 1200 and 1201 for UTF-16 LE and
/// BE, 1251 for Windows-1251; see <see cref="Utils.Constants.CodePage"/>).
/// </param>
/// <param name="HasByteOrderMark">
/// Whether the file starts with a byte order mark. Only UTF-8 and UTF-16 have one.
/// </param>
/// <param name="LineEnding">The line ending every line break is written with.</param>
public sealed record TextFileFormat(int CodePage, bool HasByteOrderMark, LineEnding LineEnding);
