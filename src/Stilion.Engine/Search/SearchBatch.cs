namespace Oire.Stilion.Engine.Search;

/// <summary>What a search found since its last batch.</summary>
/// <param name="Files">The files and their new matches. A file whose matches went on is here again.</param>
/// <param name="Summary">What the whole search found, in its last batch; null in every other.</param>
public sealed record SearchBatch(IReadOnlyList<SearchFileResult> Files, SearchSummary? Summary = null);
