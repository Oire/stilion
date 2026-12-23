using Oire.Stilion.Coloring;

namespace Oire.Stilion.Measuring;

/// <summary>What <see cref="ColoringMeasurer"/> measures, and how many times.</summary>
/// <param name="Languages">The sample languages.</param>
/// <param name="KeystrokeMethods">The ways each keystroke is typed, each measured on its own.</param>
/// <param name="LineCount">How many lines each sample has.</param>
/// <param name="KeystrokeCount">How many characters are typed at the start, in the middle and at the end.</param>
/// <param name="CommentCount">How many times a comment is opened and closed, in each sample.</param>
/// <param name="PageDownCount">How many times the view scrolls down by a screen.</param>
internal sealed record MeasuringOptions(
    IReadOnlyList<SampleLanguage> Languages,
    IReadOnlyList<KeystrokeMethod> KeystrokeMethods,
    int LineCount,
    int KeystrokeCount,
    int CommentCount,
    int PageDownCount
) {
    /// <summary>
    /// How long the event loop runs between one series and the next, so the window repaints and
    /// pending events are handled before the next is timed: 50 ms, unless a short run in a test asks
    /// for less, down to the millisecond.
    /// </summary>
    public TimeSpan SettleTime { get; init; } = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// The measurements against the coloring spike's budgets: every language, every way of typing,
    /// 5,000 lines, 200 keystrokes in each place, 5 comments and 20 screens.
    /// </summary>
    public static MeasuringOptions Budgets { get; } = new(
        SampleSources.Languages,
        Enum.GetValues<KeystrokeMethod>(),
        LineCount: 5_000,
        KeystrokeCount: 200,
        CommentCount: 5,
        PageDownCount: 20
    );
}
