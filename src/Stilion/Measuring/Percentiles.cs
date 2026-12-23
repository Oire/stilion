namespace Oire.Stilion.Measuring;

/// <summary>The 50th and 95th percentiles and the largest of a series of values.</summary>
/// <param name="P50">The median: half the values are at most this.</param>
/// <param name="P95">95 values in 100 are at most this.</param>
/// <param name="Max">The largest value.</param>
internal sealed record Percentiles(double P50, double P95, double Max) {
    /// <summary>The percentiles of <paramref name="values"/>, by nearest rank.</summary>
    /// <param name="values">At least one value.</param>
    public static Percentiles Of(IEnumerable<double> values) {
        ArgumentNullException.ThrowIfNull(values);

        double[] sorted = [.. values.Order()];
        if (sorted.Length == 0) {
            throw new ArgumentException("There are no values.", nameof(values));
        }

        return new Percentiles(Rank(sorted, 0.50), Rank(sorted, 0.95), sorted[^1]);
    }

    /// <summary>The value at <paramref name="percentile"/> of <paramref name="sorted"/>, by nearest rank.</summary>
    private static double Rank(double[] sorted, double percentile) =>
        sorted[Math.Max(0, (int)Math.Ceiling(percentile * sorted.Length) - 1)];
}
