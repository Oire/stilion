namespace Oire.Stilion.Ui.Dialogs;

/// <summary>One encoding <see cref="EncodingDialog"/> lists.</summary>
/// <param name="Name">What the list shows, such as "UTF-8 with BOM" or "Windows-1251, Cyrillic".</param>
/// <param name="CodePage">The encoding's code page, as .NET numbers it.</param>
/// <param name="HasByteOrderMark">Whether a file saved in it starts with a byte order mark.</param>
internal sealed record EncodingChoice(string Name, int CodePage, bool HasByteOrderMark);
