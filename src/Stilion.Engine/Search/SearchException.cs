namespace Oire.Stilion.Engine.Search;

/// <summary>
/// ripgrep refused what it was asked for: the regular expression or one of the file patterns is wrong, which the user can
/// correct. The message is one line, ripgrep's own words, in English: the interface says first, in its own language,
/// that the search failed.
/// </summary>
/// <param name="message">What is wrong.</param>
public sealed class SearchException(string message): Exception(message);
