using AwesomeAssertions;
using Oire.Stilion.Services;

namespace Oire.Stilion.Tests.Services;

/// <summary>The appcast's release notes in the interface language, from SIC! (https://github.com/Oire/sic).</summary>
public sealed class LocalizedAppCastGeneratorTests {
    private const string Notes = """
        <oire:notes xml:lang="de"><![CDATA[- Deutsch]]></oire:notes>
        <oire:notes xml:lang="pt-BR">- Brasil</oire:notes>
        <oire:notes xml:lang="fr">   </oire:notes>
        <oire:notes>- No language</oire:notes>
        """;

    private static string AppcastWith(string notes) => $"""
        <rss version="2.0" xmlns:sparkle="http://www.andymatuschak.org/xml-namespaces/sparkle" xmlns:oire="{LocalizedAppCastGenerator.NotesNamespace}">
          <channel>
            <item>
              <description>- English</description>
              <enclosure url="https://example.com/setup.exe" sparkle:version="1.2.0.0" length="8" sparkle:os="windows" sparkle:signature="c2ln" />
              {notes}
            </item>
          </channel>
        </rss>
        """;

    [Theory]
    [InlineData("de", "- Deutsch")]
    [InlineData("DE", "- Deutsch")]
    [InlineData("de-AT", "- Deutsch")]
    [InlineData("de_AT", "- Deutsch")]
    [InlineData("pt_BR", "- Brasil")]
    [InlineData("pt-PT", "- English")]
    [InlineData("en", "- English")]
    [InlineData("fr", "- English")]
    [InlineData("he", "- English")]
    public void TheNotesFollowTheLanguageOrStayEnglish(string language, string expected) =>
        new LocalizedAppCastGenerator(() => language).DeserializeAppCast(AppcastWith(Notes))
            .Items.Should().ContainSingle().Which.Description.Should().Be(expected);

    [Fact]
    public void AProblemWithTheNotesLeavesTheEnglishOnesAndIsLogged() {
        var (logger, sink) = CollectingSink.CreateLogger();
        LocalizedAppCastGenerator generator = new(static () => throw new InvalidOperationException("No language"), logger);

        var item = generator.DeserializeAppCast(AppcastWith(Notes)).Items.Should().ContainSingle().Subject;

        item.Description.Should().Be("- English");
        item.Version.Should().Be("1.2.0.0");
        sink.Events.Should().ContainSingle().Which.Exception.Should().BeOfType<InvalidOperationException>();
    }
}
