using System.Text.Json;
using AwesomeAssertions;
using Oire.Stilion.Coloring;

namespace Oire.Stilion.Tests.Coloring;

/// <summary>Reading the languages and grammars a VS Code extension's manifest contributes.</summary>
public sealed class GrammarManifestTests {
    [Fact]
    public void MergesTheEntriesOfALanguageAndKeepsTheFirstGrammarOfEachScope() {
        using var document = JsonDocument.Parse("""
            {
              "contributes": {
                "languages": [
                  { "id": "punk", "extensions": [".punk"] },
                  { "id": "punk", "aliases": ["Punk"], "extensions": [".punk", ".pk"], "filenames": ["Punkfile"] },
                  { "aliases": ["No id"] }
                ],
                "grammars": [
                  { "language": "punk", "scopeName": "source.punk", "path": "./a.json" },
                  { "language": "other", "scopeName": "source.punk", "path": "./b.json" },
                  { "language": "rock", "scopeName": "source.rock", "path": "./rock.json" },
                  { "scopeName": "no.path" }
                ]
              }
            }
            """);

        var manifest = GrammarManifest.Read(document.RootElement);

        manifest.Languages.Should().ContainSingle();
        var punk = manifest.Languages[0];
        punk.Name.Should().Be("Punk");
        punk.Extensions.Should().Equal(".punk", ".pk");
        punk.FileNames.Should().Equal("Punkfile");
        manifest.Grammars.Select(grammar => grammar.Path).Should().Equal("./a.json", "./rock.json");
        manifest.ColoredLanguages.Select(language => language.Id).Should().Equal("punk", "rock");
        manifest.ColoredLanguages[1].Name.Should().BeNull("rock is named only in its grammar");
    }

    [Fact]
    public void ReadsNothingFromAManifestWithNoContributions() {
        using var document = JsonDocument.Parse("""{ "name": "empty" }""");

        var manifest = GrammarManifest.Read(document.RootElement);

        manifest.Languages.Should().BeEmpty();
        manifest.Grammars.Should().BeEmpty();
        manifest.ColoredLanguages.Should().BeEmpty();
    }
}
