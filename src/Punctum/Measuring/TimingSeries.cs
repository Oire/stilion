using Oire.Punctum.Coloring;

namespace Oire.Punctum.Measuring;

/// <summary>
/// Repeated timings of one action, such as a keystroke, and where the time went, each as
/// percentiles. Times are in milliseconds.
/// </summary>
/// <param name="Count">How many times the action was timed.</param>
/// <param name="TotalMs">From the action (a write, a scroll) to the last color set.</param>
/// <param name="ControllerMs">
/// The controller's part of it (<see cref="ColoringTimes.Total"/>); the rest is RichEdit taking the
/// write or the scroll, a repaint it does at once included.
/// </param>
/// <param name="ReadingMs">
/// Reading the control's text and finding the change (<see cref="ColoringTimes.Reading"/>).
/// </param>
/// <param name="TokenizingMs">The tokenizer (<see cref="ColoringTimes.Tokenizing"/>).</param>
/// <param name="ApplyingMs">The <c>SetStyles</c> calls (<see cref="ColoringTimes.Applying"/>).</param>
/// <param name="RunsSet">How many colors were set.</param>
/// <param name="LinesRetokenized">How many lines were tokenized again after an edit; 0 for a scroll.</param>
internal sealed record TimingSeries(
    int Count,
    Percentiles TotalMs,
    Percentiles ControllerMs,
    Percentiles ReadingMs,
    Percentiles TokenizingMs,
    Percentiles ApplyingMs,
    Percentiles RunsSet,
    Percentiles LinesRetokenized
) {
    /// <summary>
    /// The series of <paramref name="samples"/>, each the action's total time and the controller's
    /// times.
    /// </summary>
    /// <param name="samples">At least one sample.</param>
    public static TimingSeries Of(IReadOnlyCollection<(TimeSpan Total, ColoringTimes Times)> samples) {
        ArgumentNullException.ThrowIfNull(samples);

        return new TimingSeries(
            samples.Count,
            Percentiles.Of(samples.Select(sample => sample.Total.TotalMilliseconds)),
            Percentiles.Of(samples.Select(sample => sample.Times.Total.TotalMilliseconds)),
            Percentiles.Of(samples.Select(sample => sample.Times.Reading.TotalMilliseconds)),
            Percentiles.Of(samples.Select(sample => sample.Times.Tokenizing.TotalMilliseconds)),
            Percentiles.Of(samples.Select(sample => sample.Times.Applying.TotalMilliseconds)),
            Percentiles.Of(samples.Select(sample => (double)sample.Times.RunCount)),
            Percentiles.Of(samples.Select(sample => (double)sample.Times.RetokenizedLineCount))
        );
    }
}
