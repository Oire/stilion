namespace Oire.Punctum.Coloring;

/// <summary>
/// How long one coloring by <see cref="ColoringController"/> took, and where the time went: what
/// .NET spends of its own, against what the tokenizer (Oniguruma underneath) and RichEdit spend.
/// </summary>
/// <param name="Total">From the start of the work (a load, an edit, a look at the view) to the last color set.</param>
/// <param name="Reading">
/// After an edit, reading the control's <c>Value</c> and finding the change
/// (<see cref="Engine.Text.TextChangeTracker.Update"/>); on a load, finding the change tracker's and
/// the tokenizer's lines. Nothing for a look at the view.
/// </param>
/// <param name="Tokenizing">
/// <see cref="LineTokenizer.Apply"/> after an edit, and <see cref="LineTokenizer.GetRuns"/> for the
/// lines colored, which tokenizes lines not tokenized yet.
/// </param>
/// <param name="Applying">
/// The <see cref="WxKit.TextCtrl.SetStyles"/> calls: <see cref="TextColorizer.Apply"/>, and on a
/// load <see cref="TextColorizer.SetDefaultColor"/>.
/// </param>
/// <param name="RunCount">How many runs were colored: each one a color set.</param>
/// <param name="RetokenizedLineCount">
/// After an edit, how many lines were tokenized again until the state settled; otherwise 0.
/// </param>
internal readonly record struct ColoringTimes(
    TimeSpan Total,
    TimeSpan Reading,
    TimeSpan Tokenizing,
    TimeSpan Applying,
    int RunCount,
    int RetokenizedLineCount
);
