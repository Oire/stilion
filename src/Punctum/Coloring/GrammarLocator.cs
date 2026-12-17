using TextMateSharp.Grammars;
using TextMateSharp.Internal.Grammars.Reader;
using TextMateSharp.Internal.Types;
using TextMateSharp.Registry;
using TextMateSharp.Themes;

namespace Oire.Punctum.Coloring;

/// <summary>
/// What TextMateSharp's <see cref="Registry"/> asks for grammars and themes through: the grammars the
/// user imported first (<see cref="GrammarImporter"/>), then those Punctum carries
/// (<see cref="ExtraGrammars"/>), then <c>TextMateSharp.Grammars</c>'s.
/// </summary>
/// <remarks>
/// The registry asks for every grammar a grammar includes by scope, so a bundled grammar may include
/// a carried one (Markdown's Scala code blocks color through the carried Scala grammar), a carried
/// one a bundled one (Erlang's documentation is Markdown), and an imported one either. A scope none
/// has gives null, and the registry leaves the include out: Nim's embedded assembler and GLSL stay
/// uncolored. An imported grammar of a scope another has takes its place, as the user chose it. The
/// registry also asks which grammars inject themselves into each one it loads: only imported
/// grammars do (<c>injectTo</c>).
/// </remarks>
internal sealed class GrammarLocator: IRegistryOptions {
    private readonly RegistryOptions bundled;
    private readonly Func<string, Stream?> openImported;
    private readonly Func<string, IEnumerable<string>> importedInjections;

    /// <summary>Finds grammars in <paramref name="bundled"/> when Punctum doesn't carry them, and none imported.</summary>
    public GrammarLocator(RegistryOptions bundled)
        : this(bundled, static _ => null, static _ => []) { }

    /// <summary>
    /// Finds grammars through <paramref name="openImported"/> first, then those Punctum carries, then
    /// in <paramref name="bundled"/>.
    /// </summary>
    /// <param name="bundled">The grammars and themes of <c>TextMateSharp.Grammars</c>.</param>
    /// <param name="openImported">Opens the imported grammar of a scope, as JSON, or gives null when none has it.</param>
    /// <param name="importedInjections">The scopes of the imported grammars that inject themselves into a scope.</param>
    public GrammarLocator(
        RegistryOptions bundled,
        Func<string, Stream?> openImported,
        Func<string, IEnumerable<string>> importedInjections
    ) {
        ArgumentNullException.ThrowIfNull(bundled);
        ArgumentNullException.ThrowIfNull(openImported);
        ArgumentNullException.ThrowIfNull(importedInjections);

        this.bundled = bundled;
        this.openImported = openImported;
        this.importedInjections = importedInjections;
    }

    /// <inheritdoc/>
    public IRawGrammar GetGrammar(string scopeName) {
        using var stream = openImported(scopeName) ?? ExtraGrammars.Open(scopeName);
        if (stream is null) {
            return bundled.GetGrammar(scopeName);
        }

        using StreamReader reader = new(stream);
        return GrammarReader.ReadGrammarSync(reader);
    }

    /// <inheritdoc/>
    public ICollection<string> GetInjections(string scopeName) {
        List<string> injections = [.. bundled.GetInjections(scopeName) ?? [], .. importedInjections(scopeName)];
        // TextMateSharp takes null for none.
        return injections.Count == 0 ? null! : injections;
    }

    /// <inheritdoc/>
    public IRawTheme GetTheme(string scopeName) => bundled.GetTheme(scopeName);

    /// <inheritdoc/>
    public IRawTheme GetDefaultTheme() => bundled.GetDefaultTheme();
}
