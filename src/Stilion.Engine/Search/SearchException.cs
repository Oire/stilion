namespace Oire.Stilion.Engine.Search;

/// <summary>
/// ripgrep couldn't search at all: the regular expression or one of the file patterns is wrong, or it didn't run. The
/// message is one line, ripgrep's own words where it has any, in English: the interface says first, in its own
/// language, that the search failed.
/// </summary>
/// <param name="message">What went wrong.</param>
/// <param name="innerException">The exception starting ripgrep failed with, if any.</param>
public sealed class SearchException(string message, Exception? innerException = null)
    : Exception(message, innerException);
