using TextMateSharp.Grammars;
using TextMateSharp.Internal.Grammars.Reader;
using TextMateSharp.Internal.Types;
using TextMateSharp.Registry;
using TextMateSharp.Themes;

namespace Oire.Punctum.Coloring;

/// <summary>
/// What TextMateSharp's <see cref="Registry"/> asks for grammars and themes through: the grammars
/// Punctum carries (<see cref="ExtraGrammars"/>) first, then <c>TextMateSharp.Grammars</c>'s.
/// </summary>
/// <remarks>
/// The registry asks for every grammar a grammar includes by scope, so a bundled grammar may include
/// a carried one (Markdown's Scala code blocks color through the carried Scala grammar), and a
/// carried one a bundled one (Erlang's documentation is Markdown). A scope neither has gives null,
/// and the registry leaves the include out: Nim's embedded assembler and GLSL stay uncolored.
/// </remarks>
internal sealed class GrammarLocator: IRegistryOptions {
    private readonly RegistryOptions bundled;

    /// <summary>Finds grammars in <paramref name="bundled"/> when Punctum doesn't carry them.</summary>
    public GrammarLocator(RegistryOptions bundled) {
        ArgumentNullException.ThrowIfNull(bundled);

        this.bundled = bundled;
    }

    /// <inheritdoc/>
    public IRawGrammar GetGrammar(string scopeName) {
        using var stream = ExtraGrammars.Open(scopeName);
        if (stream is null) {
            return bundled.GetGrammar(scopeName);
        }

        using StreamReader reader = new(stream);
        return GrammarReader.ReadGrammarSync(reader);
    }

    /// <inheritdoc/>
    public ICollection<string> GetInjections(string scopeName) => bundled.GetInjections(scopeName);

    /// <inheritdoc/>
    public IRawTheme GetTheme(string scopeName) => bundled.GetTheme(scopeName);

    /// <inheritdoc/>
    public IRawTheme GetDefaultTheme() => bundled.GetDefaultTheme();
}
