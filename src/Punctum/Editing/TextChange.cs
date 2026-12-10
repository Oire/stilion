namespace Oire.Punctum.Editing;

/// <summary>
/// One edit of the text, as a single changed range: <paramref name="RemovedLength"/> characters at
/// <paramref name="Start"/> were replaced with <paramref name="InsertedText"/>.
/// </summary>
/// <param name="Start">Where the change starts, as a position in the text before and after it.</param>
/// <param name="RemovedLength">How many characters of the old text were removed.</param>
/// <param name="InsertedText">The text put in their place; empty for a pure deletion.</param>
/// <param name="FirstLine">The line, counted from 0, that <paramref name="Start"/> is on.</param>
/// <param name="RemovedLineCount">How many line breaks the removed text held.</param>
/// <param name="InsertedLineCount">How many line breaks <paramref name="InsertedText"/> holds.</param>
internal sealed record TextChange(
    int Start,
    int RemovedLength,
    string InsertedText,
    int FirstLine,
    int RemovedLineCount,
    int InsertedLineCount
);
