using TextMateSharp.Grammars;

namespace Oire.Punctum.Tests.Coloring;

/// <summary>
/// A grammar that tokenizes as <paramref name="grammar"/> does, but throws instead for the next
/// <see cref="FailuresLeft"/> lines, as a TextMateSharp or GregsEx failure would.
/// </summary>
/// <param name="grammar">The grammar that does the work.</param>
internal sealed class FailingGrammar(IGrammar grammar): IGrammar {
    /// <summary>How many of the next lines asked for throw.</summary>
    public int FailuresLeft { get; set; }

    /// <summary>How many lines have been asked for, the ones that threw included.</summary>
    public int TokenizedLineCount { get; private set; }

    /// <summary>The time limit the last line was asked for with.</summary>
    public TimeSpan? LastTimeLimit { get; private set; }

    public bool IsCompiling => grammar.IsCompiling;

    public string GetName() => grammar.GetName();

    public string GetScopeName() => grammar.GetScopeName();

    public ICollection<string> GetFileTypes() => grammar.GetFileTypes();

    public ITokenizeLineResult TokenizeLine(LineText lineText) => TokenizeLine(lineText, null, TimeSpan.MaxValue);

    public ITokenizeLineResult TokenizeLine(LineText lineText, IStateStack? prevState, TimeSpan timeLimit) {
        LastTimeLimit = timeLimit;
        Fail();
        return grammar.TokenizeLine(lineText, prevState, timeLimit);
    }

    public ITokenizeLineResult2 TokenizeLine2(LineText lineText) => TokenizeLine2(lineText, null, TimeSpan.MaxValue);

    public ITokenizeLineResult2 TokenizeLine2(LineText lineText, IStateStack? prevState, TimeSpan timeLimit) {
        LastTimeLimit = timeLimit;
        Fail();
        return grammar.TokenizeLine2(lineText, prevState, timeLimit);
    }

    /// <summary>Counts a line asked for, and throws if it's one to fail.</summary>
    private void Fail() {
        TokenizedLineCount++;
        if (FailuresLeft > 0) {
            FailuresLeft--;
            throw new InvalidOperationException("The grammar failed.");
        }
    }
}
