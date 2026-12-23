namespace Oire.Stilion.Coloring;

/// <summary>
/// The grammars Stilion carries beyond <c>TextMateSharp.Grammars</c>'s, embedded in the executable
/// from <c>Coloring/Grammars</c>, each from its language's VS Code extension under MIT, Apache 2.0,
/// BSD or ISC; <c>THIRD-PARTY-NOTICES.md</c> says where each comes from, at which commit.
/// </summary>
internal static class ExtraGrammars {
    /// <summary>The prefix of each grammar's resource name, which the project gives it.</summary>
    private const string ResourcePrefix = "Grammars.";

    /// <summary>
    /// The languages, each as its extension declares it. A language another bundled language claims
    /// an extension of first keeps it: none does today.
    /// </summary>
    public static IReadOnlyList<BundledLanguage> Languages { get; } = [
        new("kotlin", "Kotlin", "source.kotlin", [".kt", ".kts"], []),
        new("d", "D", "source.d", [".d", ".di"], []),
        new("elixir", "Elixir", "source.elixir", [".ex", ".exs"], ["mix.lock"]),
        new("eex", "Embedded Elixir", "text.elixir", [".eex", ".leex"], []),
        new("html-eex", "HTML (Embedded Elixir)", "text.html.elixir", [".html.eex", ".html.leex"], []),
        new("erlang", "Erlang", "source.erlang", [".erl", ".escript", ".es", ".hrl", ".xrl", ".yrl"], []),
        new("haskell", "Haskell", "source.haskell", [".hs", ".hsig", ".hs-boot"], []),
        new("nim", "Nim", "source.nim", [".nim", ".nims", ".nimble", ".nim.cfg"], ["nim.cfg"]),
        new("ocaml", "OCaml", "source.ocaml", [".ml", ".eliom", ".ocamlinit"], []),
        new("ocaml.interface", "OCaml Interface", "source.ocaml.interface", [".mli", ".eliomi"], []),
        new("scala", "Scala", "source.scala", [".scala", ".sbt", ".sc", ".mill"], []),
        new("toml", "TOML", "source.toml", [".toml"], ["Cargo.lock", "uv.lock"]),
        new("zig", "Zig", "source.zig", [".zig", ".zon"], []),
    ];

    /// <summary>
    /// The file of each grammar, by its scope: the languages' own, and the ones they include, such
    /// as OCaml's documentation comments (<c>source.ocaml.ocamldoc</c>).
    /// </summary>
    private static readonly Dictionary<string, string> FileByScope = new(StringComparer.Ordinal) {
        ["source.kotlin"] = "kotlin.tmLanguage.json",
        ["source.d"] = "d.tmLanguage.json",
        ["source.elixir"] = "elixir.tmLanguage.json",
        ["text.elixir"] = "eex.tmLanguage.json",
        ["text.html.elixir"] = "html-eex.tmLanguage.json",
        ["source.erlang"] = "erlang.tmLanguage.json",
        ["source.haskell"] = "haskell.tmLanguage.json",
        ["source.nim"] = "nim.tmLanguage.json",
        ["source.ocaml"] = "ocaml.tmLanguage.json",
        ["source.ocaml.interface"] = "ocaml.interface.tmLanguage.json",
        ["source.ocaml.ocamldoc"] = "ocamldoc.tmLanguage.json",
        ["source.scala"] = "scala.tmLanguage.json",
        ["source.toml"] = "toml.tmLanguage.json",
        ["source.zig"] = "zig.tmLanguage.json",
    };

    /// <summary>The scopes of every grammar carried, the languages' and the ones they include.</summary>
    public static IEnumerable<string> Scopes => FileByScope.Keys;

    /// <summary>
    /// Opens the grammar with <paramref name="scope"/>, as TextMate JSON, or gives null when Stilion
    /// doesn't carry it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The grammar is listed but not embedded: a build mistake.</exception>
    public static Stream? Open(string scope) {
        ArgumentNullException.ThrowIfNull(scope);

        if (!FileByScope.TryGetValue(scope, out var file)) {
            return null;
        }

        return typeof(ExtraGrammars).Assembly.GetManifestResourceStream(ResourcePrefix + file)
            ?? throw new InvalidOperationException($"The grammar {file} isn't embedded in the executable.");
    }
}
