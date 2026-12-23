using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Oire.Stilion.Coloring;

namespace Oire.Stilion.Tests.Coloring;

/// <summary>Turning a grammar written as an XML property list into JSON, and refusing what isn't one.</summary>
public sealed class PlistConverterTests {
    private static JsonElement Convert(string xml) {
        using var document = JsonDocument.Parse(PlistConverter.ToJson(xml));
        return document.RootElement.Clone();
    }

    [Fact]
    public void TurnsEveryKindOfValueIntoJson() {
        var root = Convert("""
            <?xml version="1.0" encoding="UTF-8"?>
            <!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
            <plist version="1.0">
            <dict>
              <!-- A comment. -->
              <key>name</key><string> Punk &amp; Roll </string>
              <key>patterns</key>
              <array><dict><key>match</key><string>\b(riff)\b</string></dict></array>
              <key>count</key><integer>3</integer>
              <key>ratio</key><real>2.5</real>
              <key>applyEndPatternLast</key><true/>
              <key>hidden</key><false/>
              <key>empty</key><dict/>
            </dict>
            </plist>
            """);

        root.GetProperty("name").GetString().Should().Be(" Punk & Roll ", "a string keeps its spaces");
        root.GetProperty("patterns")[0].GetProperty("match").GetString().Should().Be("\\b(riff)\\b");
        root.GetProperty("count").GetInt64().Should().Be(3);
        root.GetProperty("ratio").GetDouble().Should().Be(2.5);
        root.GetProperty("applyEndPatternLast").GetBoolean().Should().BeTrue();
        root.GetProperty("hidden").GetBoolean().Should().BeFalse();
        root.GetProperty("empty").EnumerateObject().Should().BeEmpty();
    }

    // A file that declares an entity reading a file of the machine gets nothing from it.
    [Fact]
    public void NeverExpandsAnEntityTheFileDeclares() {
        var path = Path.Combine(Path.GetTempPath(), $"PlistConverterTests-{Guid.NewGuid():N}.txt");
        File.WriteAllText(path, "secret");
        try {
            var xml = $"""
                <?xml version="1.0"?>
                <!DOCTYPE plist [ <!ENTITY secret SYSTEM "{new Uri(path).AbsoluteUri}"> ]>
                <plist><dict><key>name</key><string>&secret;</string></dict></plist>
                """;

            var convert = () => PlistConverter.ToJson(xml);

            convert.Should().Throw<InvalidDataException>();
        } finally {
            File.Delete(path);
        }
    }

    [Theory]
    [InlineData("not xml at all")]
    [InlineData("<root><dict/></root>")]
    [InlineData("<plist></plist>")]
    [InlineData("<plist><dict><string>no key</string></dict></plist>")]
    [InlineData("<plist><dict><key>alone</key></dict></plist>")]
    [InlineData("<plist><integer>many</integer></plist>")]
    [InlineData("<plist><unknown/></plist>")]
    public void RefusesWhatIsNoPropertyList(string xml) {
        var convert = () => PlistConverter.ToJson(xml);

        convert.Should().Throw<InvalidDataException>();
    }

    [Fact]
    public void RefusesNestingTooDeep() {
        StringBuilder xml = new("<plist>");
        for (var i = 0; i <= PlistConverter.MaxDepth + 1; i++) {
            xml.Append("<array>");
        }

        for (var i = 0; i <= PlistConverter.MaxDepth + 1; i++) {
            xml.Append("</array>");
        }

        xml.Append("</plist>");

        var convert = () => PlistConverter.ToJson(xml.ToString());

        convert.Should().Throw<InvalidDataException>();
    }
}
