namespace Oire.Stilion.Engine.Search;

/// <summary>Matches found in one file: some of them, when they came in several <see cref="SearchBatch"/>es.</summary>
/// <param name="Path">The file's path, as the search gave it.</param>
/// <param name="Matches">The matches, in the order they are in the file.</param>
public sealed record SearchFileResult(string Path, IReadOnlyList<SearchMatch> Matches);
