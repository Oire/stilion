namespace Oire.Stilion.Engine.Search;

/// <summary>What a whole search found.</summary>
/// <param name="ResultCount">How many matches it gave.</param>
/// <param name="FileCount">How many files they are in.</param>
/// <param name="IsLimitReached">Whether it stopped at the most matches a search gives, so there may be more.</param>
/// <param name="Elapsed">How long it took.</param>
public sealed record SearchSummary(int ResultCount, int FileCount, bool IsLimitReached, TimeSpan Elapsed);
