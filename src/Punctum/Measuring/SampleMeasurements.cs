using Oire.Punctum.Coloring;

namespace Oire.Punctum.Measuring;

/// <summary>
/// The measurements of one sample file, from <see cref="SampleSources"/>. Times are in
/// milliseconds.
/// </summary>
/// <param name="Language">The sample's language.</param>
/// <param name="OpenToVisibleColoredMs">
/// From showing the file in the window (<c>SpikeWindow.ShowText</c>) until the lines in view and
/// their margin are colored.
/// </param>
/// <param name="OpenControllerMs">
/// The controller's part of <paramref name="OpenToVisibleColoredMs"/>
/// (<see cref="ColoringTimes.Total"/>): the rest is the window putting the text into the control.
/// </param>
/// <param name="OpenReadingMs">
/// Of the controller's part, finding the lines (<see cref="ColoringTimes.Reading"/>).
/// </param>
/// <param name="OpenTokenizingMs">
/// Of the controller's part, tokenizing the lines colored (<see cref="ColoringTimes.Tokenizing"/>).
/// </param>
/// <param name="OpenApplyingMs">
/// Of the controller's part, the <c>SetStyles</c> calls: the default color for the whole text, then the runs
/// (<see cref="ColoringTimes.Applying"/>).
/// </param>
/// <param name="FullLoadMs">
/// Tokenizing every line at once (<see cref="LineTokenizer.Load"/>), outside the window.
/// </param>
/// <param name="OpenToFullyTokenizedMs">
/// From showing the file until every line is tokenized, in steps when the application is idle
/// (<see cref="ColoringController.LoadTokenizedIn"/>).
/// </param>
/// <param name="Keystrokes">The keystrokes, once for each <see cref="KeystrokeMethod"/> measured.</param>
/// <param name="PageDown">
/// Scrolling down by a screen from the top, until the lines come into view and their margin are
/// colored.
/// </param>
internal sealed record SampleMeasurements(
    SampleLanguage Language,
    double OpenToVisibleColoredMs,
    double OpenControllerMs,
    double OpenReadingMs,
    double OpenTokenizingMs,
    double OpenApplyingMs,
    double FullLoadMs,
    double OpenToFullyTokenizedMs,
    IReadOnlyList<KeystrokeMeasurements> Keystrokes,
    TimingSeries PageDown
);
