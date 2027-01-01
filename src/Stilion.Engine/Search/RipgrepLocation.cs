namespace Oire.Stilion.Engine.Search;

/// <summary>Where <see cref="RipgrepLocator"/> found ripgrep, or that it didn't.</summary>
/// <param name="Path">The full path of ripgrep's executable; null when none was found.</param>
/// <param name="LookedAt">Every path looked at, in order, the last one being <paramref name="Path"/> when it was found.</param>
public sealed record RipgrepLocation(string? Path, IReadOnlyList<string> LookedAt);
