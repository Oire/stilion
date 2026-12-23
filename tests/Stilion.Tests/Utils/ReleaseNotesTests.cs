using AwesomeAssertions;
using Oire.Stilion.Utils;

namespace Oire.Stilion.Tests.Utils;

/// <summary>Release notes in Markdown and HTML as plain text, from SIC! (https://github.com/Oire/sic).</summary>
public sealed class ReleaseNotesTests {
    [Theory]
    [InlineData("- **Tabs**: move them ([#24](https://github.com/Oire/stilion/issues/24))", "• Tabs: move them (#24)")]
    [InlineData("On **View &gt; Panel**", "On View > Panel")]
    [InlineData("## What's new\r\n\r\n\r\n\r\n* Use `--version` now", "What's new\n\n• Use --version now")]
    [InlineData("<h2>Fixes</h2><ul><li>One</li><li>Two &amp; three</li></ul>", "Fixes\n\n• One\n\n• Two & three")]
    [InlineData("1.5 < 2 and 3 > 2", "1.5 < 2 and 3 > 2")]
    [InlineData("[broken](", "[broken](")]
    [InlineData("   ", "")]
    public void MarkdownAndHtmlReadAsPlainLines(string notes, string text) =>
        ReleaseNotes.ToPlainText(notes).Should().Be(text);
}
