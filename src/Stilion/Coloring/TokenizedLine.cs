using TextMateSharp.Grammars;

namespace Oire.Stilion.Coloring;

/// <summary>
/// What <see cref="LineTokenizer"/> keeps for one line of the document.
/// </summary>
internal sealed class TokenizedLine {
    /// <summary>Where the line starts in the document.</summary>
    public int Start { get; set; }

    /// <summary>
    /// Whether <see cref="Runs"/> and <see cref="EndState"/> were found from the line's text as it
    /// is now. An edit of the line clears it; they may still be out of date when it's set, if the
    /// line before now ends in a state other than <see cref="StartState"/>.
    /// </summary>
    public bool IsTokenized { get; set; }

    /// <summary>
    /// The tokenizer state the line was tokenized from: null for the first line, or until it's
    /// tokenized.
    /// </summary>
    public IStateStack? StartState { get; set; }

    /// <summary>
    /// The tokenizer state at the end of the line, which the next line starts from; null until the
    /// line is tokenized.
    /// </summary>
    public IStateStack? EndState { get; set; }

    /// <summary>The line's colors, relative to <see cref="Start"/>, with neighbors of the same color merged.</summary>
    public ColorRun[] Runs { get; set; } = [];
}
