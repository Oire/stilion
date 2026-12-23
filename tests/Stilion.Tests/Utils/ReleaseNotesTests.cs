using AwesomeAssertions;
using Oire.Stilion.Utils;

namespace Oire.Stilion.Tests.Utils;

/// <summary>Release notes in Markdown as plain text, from SIC! (https://github.com/Oire/sic).</summary>
public sealed class ReleaseNotesTests {
    [Theory]
    [InlineData("- **Tabs**: move them ([#24](https://github.com/Oire/stilion/issues/24))", "• Tabs: move them (#24)")]
    [InlineData("On **View &gt; Panel**", "On View > Panel")]
    [InlineData("## What's new\r\n\r\n\r\n\r\n* Use `--version` now", "What's new\n\n• Use --version now")]
    [InlineData("- Type `stilion <folder>` to open a folder", "• Type stilion <folder> to open a folder")]
    [InlineData("Fixed coloring of `List<int>` and </div>", "Fixed coloring of List<int> and </div>")]
    [InlineData("1.5 < 2 and 3 > 2", "1.5 < 2 and 3 > 2")]
    [InlineData("[broken](", "[broken](")]
    [InlineData("   ", "")]
    public void MarkdownReadsAsPlainLines(string notes, string text) =>
        ReleaseNotes.ToPlainText(notes).Should().Be(text);
}
