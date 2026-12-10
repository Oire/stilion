using TextMateSharp.Grammars;

namespace Oire.Punctum.Coloring;

/// <summary>
/// What <see cref="LineTokenizer"/> keeps for one line of the document.
/// </summary>
internal sealed class TokenizedLine {
    /// <summary>Where the line starts in the document.</summary>
    public int Start { get; set; }

    /// <summary>
    /// The tokenizer state at the end of the line, which the next line starts from; null until the
    /// line is tokenized.
    /// </summary>
    public IStateStack? EndState { get; set; }

    /// <summary>The line's colors, relative to <see cref="Start"/>, with neighbors of the same color merged.</summary>
    public ColorRun[] Runs { get; set; } = [];
}
