namespace Oire.Stilion.Engine.Text;

/// <summary>
/// Finds the names a few typed letters stand for: the letters in order, others between them or not, such as "mw" for
/// "MainWindow.cs", the likeliest name first. For Quick Open, the command palette and other lists with a filter.
/// </summary>
/// <remarks>
/// <para>
/// Letters match whatever their case, by .NET's ordinal rules, so the same in every culture. <c>/</c> and <c>\</c>
/// are the same character, and what's before the last one is the folders. Spaces typed in the pattern are left out.
/// </para>
/// <para>
/// A match within the file name comes before any that needs the folders. Otherwise letters count for more side by
/// side, and at the start of the name, of a folder, of a word or of a hump such as "Window" in "MainWindow".
/// </para>
/// </remarks>
public static class FuzzyMatcher {
    /// <summary>How many texts are matched between two looks at whether to go on.</summary>
    private const int CancellationInterval = 1_024;

    /// <summary>
    /// How well <paramref name="pattern"/> matches <paramref name="candidate"/>, a name or a path, or null when its
    /// characters aren't all there in order. An empty pattern matches everything, with a score of 0.
    /// </summary>
    public static FuzzyMatch? Match(string pattern, string candidate) {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(candidate);

        FuzzyScorer scorer = new(pattern);
        return scorer.Score(candidate) is { } score ? new FuzzyMatch(score, scorer.FindRanges()) : null;
    }

    /// <summary>
    /// Those of <paramref name="items"/> whose text matches <paramref name="pattern"/>, the best match first; of two as
    /// good, the shorter text first, then the one that came first. An empty pattern gives every item, in its order.
    /// </summary>
    /// <param name="pattern">What was typed.</param>
    /// <param name="items">The items, which must not change meanwhile.</param>
    /// <param name="textOf">Gives an item's name or path.</param>
    /// <param name="cancellationToken">Stops it, such as when more was typed.</param>
    /// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> stopped it.</exception>
    public static IReadOnlyList<T> Rank<T>(
        string pattern,
        IReadOnlyList<T> items,
        Func<T, string> textOf,
        CancellationToken cancellationToken = default
    ) {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(textOf);

        FuzzyScorer scorer = new(pattern);
        if (scorer.IsEmpty) {
            return items;
        }

        List<(int Score, int Length, int Index)> matches = [];
        for (var index = 0; index < items.Count; index++) {
            if (index % CancellationInterval == 0) {
                cancellationToken.ThrowIfCancellationRequested();
            }

            var text = textOf(items[index]);
            if (scorer.Score(text) is { } score) {
                matches.Add((score, text.Length, index));
            }
        }

        cancellationToken.ThrowIfCancellationRequested();
        matches.Sort(static (first, second) =>
            first.Score != second.Score ? second.Score.CompareTo(first.Score)
            : first.Length != second.Length ? first.Length.CompareTo(second.Length)
            : first.Index.CompareTo(second.Index));
        return matches.ConvertAll(match => items[match.Index]);
    }
}
