using AwesomeAssertions;
using Oire.Punctum.Coloring;
using TextMateSharp.Grammars;

namespace Oire.Punctum.Tests.Coloring;

public sealed class GrammarCatalogTests {
    private static readonly GrammarCatalog Catalog = new();
    private static readonly ThemeColors LightPlus = Catalog.LoadTheme(ThemeName.LightPlus);

    [Theory]
    [InlineData(".cs", "source.cs")]
    [InlineData(".php", "text.html.php")]
    [InlineData(".cpp", "source.cpp")]
    // VS Code takes a header for C++, whose grammar colors C too.
    [InlineData(".h", "source.cpp")]
    [InlineData(".hpp", "source.cpp")]
    [InlineData(".c", "source.c")]
    [InlineData(".js", "source.js")]
    [InlineData(".ts", "source.ts")]
    [InlineData(".tsx", "source.tsx")]
    [InlineData(".json", "source.json")]
    [InlineData(".jsonc", "source.json.comments")]
    [InlineData(".md", "text.html.markdown")]
    [InlineData(".html", "text.html.derivative")]
    [InlineData(".css", "source.css")]
    [InlineData(".scss", "source.css.scss")]
    [InlineData(".xml", "text.xml")]
    [InlineData(".csproj", "text.xml")]
    [InlineData(".yaml", "source.yaml")]
    [InlineData(".py", "source.python")]
    [InlineData(".sh", "source.shell")]
    [InlineData(".bashrc", "source.shell")]
    [InlineData(".go", "source.go")]
    [InlineData(".rs", "source.rust")]
    [InlineData(".swift", "source.swift")]
    [InlineData(".dart", "source.dart")]
    [InlineData(".lua", "source.lua")]
    [InlineData(".jl", "source.julia")]
    [InlineData(".ps1", "source.powershell")]
    [InlineData(".sql", "source.sql")]
    [InlineData(".java", "source.java")]
    [InlineData(".rb", "source.ruby")]
    [InlineData(".fs", "source.fsharp")]
    [InlineData(".bat", "source.batchfile")]
    [InlineData(".ini", "source.ini")]
    [InlineData(".kt", "source.kotlin")]
    [InlineData(".kts", "source.kotlin")]
    [InlineData(".d", "source.d")]
    [InlineData(".ex", "source.elixir")]
    [InlineData(".exs", "source.elixir")]
    [InlineData(".eex", "text.elixir")]
    [InlineData(".erl", "source.erlang")]
    [InlineData(".hrl", "source.erlang")]
    [InlineData(".hs", "source.haskell")]
    [InlineData(".nim", "source.nim")]
    [InlineData(".ml", "source.ocaml")]
    [InlineData(".mli", "source.ocaml.interface")]
    [InlineData(".scala", "source.scala")]
    [InlineData(".sbt", "source.scala")]
    [InlineData(".toml", "source.toml")]
    [InlineData(".zig", "source.zig")]
    public void FindsTheGrammarForEachSupportedExtension(string extension, string scope) {
        Catalog.FindScope(extension).Should().Be(scope);

        var grammar = Catalog.FindGrammar(extension);

        grammar.Should().NotBeNull();
        grammar!.GetScopeName().Should().Be(scope);
    }

    [Theory]
    [InlineData("Makefile", "source.makefile")]
    [InlineData("makefile", "source.makefile")]
    [InlineData("GNUmakefile", "source.makefile")]
    [InlineData("Dockerfile", "source.dockerfile")]
    [InlineData("Dockerfile.dev", "source.dockerfile")]
    [InlineData("Containerfile", "source.dockerfile")]
    [InlineData("Jenkinsfile", "source.groovy")]
    [InlineData("Gemfile", "source.ruby")]
    [InlineData("Rakefile", "source.ruby")]
    [InlineData("PKGBUILD", "source.shell")]
    [InlineData("tsconfig.json", "source.json.comments")]
    [InlineData("Cargo.lock", "source.toml")]
    [InlineData("mix.lock", "source.elixir")]
    [InlineData("nim.cfg", "source.nim")]
    public void FindsTheGrammarForFilesKnownByName(string fileName, string scope) {
        Catalog.FindScope(fileName).Should().Be(scope);
        Catalog.FindScope(Path.Combine("project", "src", fileName)).Should().Be(scope, "the name alone counts");
    }

    [Theory]
    // The longest extension a language takes wins.
    [InlineData("page.html.eex", "text.html.elixir")]
    [InlineData("types.d.ts", "source.ts")]
    [InlineData("app.js.map", "source.json")]
    [InlineData("jquery.min.js", "source.js")]
    [InlineData("Program.CS", "source.cs")]
    public void FindsTheGrammarByTheLongestExtensionItTakes(string fileName, string scope) =>
        Catalog.FindScope(fileName).Should().Be(scope);

    [Fact]
    public void IgnoresTheExtensionsCase() => Catalog.FindScope(".CS").Should().Be("source.cs");

    [Theory]
    [InlineData(".xyz")]
    [InlineData("README")]
    [InlineData("notes.txt")]
    [InlineData("archive.tar.gz")]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("name.")]
    [InlineData("cs")]
    public void FindsNothingForAnUnknownExtension(string extension) {
        Catalog.FindScope(extension).Should().BeNull();
        Catalog.FindGrammar(extension).Should().BeNull();
        Catalog.FindLanguage(extension).Should().BeNull();
    }

    [Fact]
    public void RejectsANullName() {
        var scope = () => Catalog.FindScope(null!);
        var name = () => Catalog.FindLanguageName(null!);
        var language = () => Catalog.FindLanguage(null!);
        var byId = () => Catalog.FindLanguageById(null!);
        var grammar = () => Catalog.LoadGrammar(null!);

        scope.Should().Throw<ArgumentNullException>();
        name.Should().Throw<ArgumentNullException>();
        language.Should().Throw<ArgumentNullException>();
        byId.Should().Throw<ArgumentNullException>();
        grammar.Should().Throw<ArgumentNullException>();
    }

    [Theory]
    [InlineData(".cs", "C#")]
    [InlineData(".CS", "C#")]
    [InlineData(".php", "PHP")]
    [InlineData(".cpp", "C++")]
    [InlineData(".c", "C")]
    [InlineData(".js", "JavaScript")]
    [InlineData(".kt", "Kotlin")]
    [InlineData(".erl", "Erlang")]
    [InlineData(".toml", "TOML")]
    [InlineData("Makefile", "Makefile")]
    public void NamesTheLanguageAsVsCodeDoes(string extension, string name) =>
        Catalog.FindLanguageName(extension).Should().Be(name);

    [Theory]
    [InlineData(".xyz")]
    [InlineData("")]
    [InlineData(".")]
    [InlineData("cs")]
    public void NamesNoLanguageForAnUnknownExtension(string extension) =>
        Catalog.FindLanguageName(extension).Should().BeNull();

    [Fact]
    public void ListsEveryLanguageOnceByName() {
        var languages = Catalog.Languages;

        languages.Select(language => language.Id).Should().OnlyHaveUniqueItems();
        languages.Select(language => language.Name).Should().BeInAscendingOrder(StringComparer.OrdinalIgnoreCase);
        languages.Should().Contain(Catalog.FindLanguage(".cs")!).And.Contain(Catalog.FindLanguage(".kt")!);
        languages.Should().HaveCountGreaterThan(60, "TextMateSharp bundles 63 languages, and Punctum carries 13 more");
        Catalog.FindLanguageById("kotlin").Should().Be(new CodeLanguage("kotlin", "Kotlin", "source.kotlin"));
        Catalog.FindLanguageById("nothing").Should().BeNull();
    }

    // The language list holds what the dialog offers: every one of them must color.
    [Fact]
    public void LoadsTheGrammarOfEveryLanguage() {
        var failing = Catalog.Languages.Where(language => Catalog.LoadGrammar(language) is null).Select(language => language.Id);

        failing.Should().BeEmpty();
    }

    public static TheoryData<string> CarriedLanguageIds => [.. ExtraGrammars.Languages.Select(language => language.Id)];

    [Theory]
    [MemberData(nameof(CarriedLanguageIds))]
    public void FindsEachCarriedLanguageByEachOfItsExtensionsAndNames(string id) {
        var carried = ExtraGrammars.Languages.Single(language => language.Id == id);
        var language = Catalog.FindLanguageById(id);

        language.Should().Be(new CodeLanguage(carried.Id, carried.Name, carried.Scope));
        foreach (var fileName in carried.Extensions.Select(extension => "sample" + extension).Concat(carried.FileNames)) {
            Catalog.FindLanguage(fileName).Should().Be(language, $"{carried.Name} takes {fileName}");
        }

        Catalog.LoadGrammar(language!)!.GetScopeName().Should().Be(carried.Scope);
    }

    // Each grammar Punctum carries, and those they include, is embedded in the executable.
    [Fact]
    public void EmbedsEveryCarriedGrammar() {
        foreach (var scope in ExtraGrammars.Scopes) {
            using var stream = ExtraGrammars.Open(scope);

            stream.Should().NotBeNull(scope);
            stream!.Length.Should().BeGreaterThan(0, scope);
        }

        ExtraGrammars.Open("source.nothing").Should().BeNull();
        ExtraGrammars.Languages.Select(language => language.Scope).Should().BeSubsetOf(ExtraGrammars.Scopes);
    }

    /// <summary>Light+'s keyword blue, <c>#0000FF</c>, which also colors <c>storage</c> and <c>constant.language</c>.</summary>
    private const string KeywordBlue = "#0000FF";

    /// <summary>Light+'s control keyword purple, <c>#AF00DB</c>, for <c>keyword.control</c>.</summary>
    private const string ControlPurple = "#AF00DB";

    /// <summary>
    /// A line of each carried language, a word on it, and the color Light+ gives that word: a
    /// keyword's for every language that has one, a boolean's for TOML, which has none.
    /// </summary>
    public static TheoryData<string, string, string, string> CarriedSamples => new() {
        { "Sample.kt", "fun main() = println(\"hi\")", "fun", KeywordBlue },
        { "Sample.kts", "val x = 1", "val", KeywordBlue },
        { "sample.d", "import std.stdio;", "import", KeywordBlue },
        { "sample.ex", "defmodule Foo do", "defmodule", ControlPurple },
        { "sample.eex", "<%= if @x do %>", "if", ControlPurple },
        { "sample.html.eex", "<p><%= if @x do %></p>", "if", ControlPurple },
        { "sample.erl", "-module(foo).", "module", ControlPurple },
        { "Sample.hs", "module Main where", "module", KeywordBlue },
        { "sample.nim", "proc foo() = discard", "proc", KeywordBlue },
        { "sample.ml", "let x = 1", "let", KeywordBlue },
        { "sample.mli", "val x : int", "val", KeywordBlue },
        { "Sample.scala", "object Main", "object", KeywordBlue },
        { "Cargo.toml", "enabled = true", "true", KeywordBlue },
        { "sample.zig", "pub fn main() void {}", "pub", KeywordBlue },
    };

    [Theory]
    [MemberData(nameof(CarriedSamples))]
    public void ColorsEachCarriedLanguagesKeywordsInTheThemesKeywordColor(string fileName, string line, string word, string themeColor) {
        var language = Catalog.FindLanguage(fileName)!;
        LineTokenizer tokenizer = new(Catalog.LoadGrammar(language)!, LightPlus);
        tokenizer.Load(line);
        var position = line.IndexOf(word, StringComparison.Ordinal);

        var color = tokenizer.GetLineRuns(0).Single(run => run.Start <= position && position < run.Start + run.Length).Color;

        ThemeColors.TryParseColor(themeColor, out var expected).Should().BeTrue();
        color.Should().Be(expected, $"Light+ colors \"{word}\" in {language.Name} {themeColor}");
    }

    [Fact]
    public void PhpFilesStartInHtml() {
        // A PHP file is HTML until <?php; the grammar has to color both.
        var grammar = Catalog.FindGrammar(".php")!;

        var html = grammar.TokenizeLine("<p>hi</p>", null, TimeSpan.FromSeconds(10));
        var php = grammar.TokenizeLine("<?php echo 1;", html.RuleStack, TimeSpan.FromSeconds(10));

        html.Tokens.SelectMany(token => token.Scopes)
            .Should().Contain(scope => scope.StartsWith("entity.name.tag", StringComparison.Ordinal));
        php.Tokens.SelectMany(token => token.Scopes).Should().Contain("source.php");
    }

    // The carried grammars include others by scope: Elixir's templates include Elixir and HTML,
    // OCaml's comments OCamldoc, and Markdown's Scala code blocks now color through the carried Scala.
    [Fact]
    public void ResolvesIncludesBetweenCarriedAndBundledGrammars() {
        var html = Catalog.FindGrammar("page.html.eex")!.TokenizeLine("<p><%= @name %></p>", null, TimeSpan.FromSeconds(10));
        var ocaml = Catalog.FindGrammar(".ml")!.TokenizeLine("(** {b bold} *)", null, TimeSpan.FromSeconds(10));
        var markdown = Catalog.FindGrammar(".md")!;
        var fence = markdown.TokenizeLine("```scala", null, TimeSpan.FromSeconds(10));
        var scala = markdown.TokenizeLine("object Main", fence.RuleStack, TimeSpan.FromSeconds(10));

        html.Tokens.SelectMany(token => token.Scopes).Should().Contain("entity.name.tag.html")
            .And.Contain(scope => scope.EndsWith(".elixir", StringComparison.Ordinal));
        ocaml.Tokens.SelectMany(token => token.Scopes).Should().Contain("markup.bold.ocamldoc");
        scala.Tokens.SelectMany(token => token.Scopes).Should().Contain("keyword.declaration.scala");
    }

    // Nim's grammar embeds assembler and GLSL, which no grammar carries: those includes are left
    // out, and the rest colors.
    [Fact]
    public void LeavesOutAnIncludeNoGrammarTakes() {
        var grammar = Catalog.FindGrammar(".nim")!;

        var result = grammar.TokenizeLine("asm \"\"\"mov eax, 1\"\"\"", null, TimeSpan.FromSeconds(10));
        var next = grammar.TokenizeLine("proc foo() = discard", result.RuleStack, TimeSpan.FromSeconds(10));

        next.Tokens.SelectMany(token => token.Scopes).Should().Contain("entity.name.function.nim");
    }

    [Theory]
    [InlineData(ThemeName.LightPlus, 0x000000, 0xFFFFFF)]
    // Dark+ writes #D4D4D4 on #1E1E1E.
    [InlineData(ThemeName.DarkPlus, 0xD4D4D4, 0x1E1E1E)]
    public void LoadsTheLightPlusAndDarkPlusThemes(ThemeName name, int foreground, int background) {
        var colors = Catalog.LoadTheme(name);

        colors.DefaultForeground.Should().Be(foreground);
        colors.DefaultBackground.Should().Be(background);
    }
}
