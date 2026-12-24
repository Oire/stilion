namespace Oire.Stilion.Engine.Tests.Search;

/// <summary>A file, a search in it with ripgrep, and what is found, for <see cref="RipgrepJsonParserTests"/>.</summary>
/// <param name="Name">
/// The file's name, without its <c>.txt</c>, and that of ripgrep's recorded output, without its <c>.jsonl</c>.
/// </param>
/// <param name="Content">The file's bytes.</param>
/// <param name="Arguments">ripgrep's arguments after <c>--no-config --json</c>, before the file's name.</param>
/// <param name="Matches">The line, column, length and preview of each match.</param>
internal sealed record RipgrepSample(
    string Name,
    byte[] Content,
    string[] Arguments,
    (int Line, int Column, int Length, string Preview)[] Matches
) {
    /// <summary>The file's name.</summary>
    public string FileName => Name + ".txt";
}
