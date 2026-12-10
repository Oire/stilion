using Oire.Punctum.Coloring;
using Oire.Punctum.Coloring.Tom;

namespace Oire.Punctum.Measuring;

/// <summary>
/// The measurements of one sample file, from <see cref="SampleSources"/>, colored with one
/// <see cref="Coloring.Tom.RangeMode"/>. Times are in milliseconds.
/// </summary>
/// <param name="Language">The sample's language.</param>
/// <param name="RangeMode">How the colorizer reached each run's text.</param>
/// <param name="OpenToVisibleColoredMs">
/// From showing the file in the window (<c>SpikeWindow.ShowText</c>) until the lines in view and
/// their margin are colored.
/// </param>
/// <param name="FullLoadMs">Tokenizing every line at once (<see cref="LineTokenizer.Load"/>), outside the window.</param>
/// <param name="OpenToFullyTokenizedMs">
/// From showing the file until every line is tokenized, in steps when the application is idle
/// (<see cref="ColoringController.LoadTokenizedIn"/>).
/// </param>
/// <param name="TypingAtStart">Keystrokes near the start of the file.</param>
/// <param name="TypingInMiddle">Keystrokes in the middle of the file.</param>
/// <param name="TypingAtEnd">Keystrokes on the last line.</param>
/// <param name="CommentOpened">
/// The <c>*</c> of a <c>/*</c> typed near the top: the comment runs to the next <c>*/</c> in the
/// sample, and the lines up to it are tokenized again.
/// </param>
/// <param name="CommentClosed">The <c>/</c> of the <c>*/</c> that closes that comment on the same line.</param>
/// <param name="CommentOpenedToEnd">
/// As <paramref name="CommentOpened"/>, in the sample with its block comments made line comments,
/// so the comment runs to the end of the file and every line after it is tokenized again.
/// </param>
/// <param name="CommentClosedToEnd">As <paramref name="CommentClosed"/>, in that sample.</param>
/// <param name="PageDown">Scrolling down by a screen from the top, until the lines come into view and their margin are colored.</param>
internal sealed record SampleMeasurements(
    SampleLanguage Language,
    RangeMode RangeMode,
    double OpenToVisibleColoredMs,
    double FullLoadMs,
    double OpenToFullyTokenizedMs,
    TimingSeries TypingAtStart,
    TimingSeries TypingInMiddle,
    TimingSeries TypingAtEnd,
    TimingSeries CommentOpened,
    TimingSeries CommentClosed,
    TimingSeries CommentOpenedToEnd,
    TimingSeries CommentClosedToEnd,
    TimingSeries PageDown
);
