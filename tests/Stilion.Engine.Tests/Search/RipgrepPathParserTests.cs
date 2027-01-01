using System.IO.Pipelines;
using System.Text;
using AwesomeAssertions;
using Oire.Stilion.Engine.Search;

namespace Oire.Stilion.Engine.Tests.Search;

/// <summary>What is made of a list of files as ripgrep writes it.</summary>
public sealed class RipgrepPathParserTests {
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static async Task<List<string>> ParseAsync(Stream output) {
        List<string> paths = [];
        await foreach (var path in RipgrepPathParser.ParseAsync(output, Token)) {
            paths.Add(path);
        }

        return paths;
    }

    [Fact]
    public async Task ReadsEachPathFromTheRoot() {
        var separator = Path.DirectorySeparatorChar;
        var output = $".{separator}a.txt\0.{separator}src{separator}é 😀.txt\0.{separator}two\nlines\0b.txt\0";

        (await ParseAsync(new MemoryStream(Encoding.UTF8.GetBytes(output))))
            .Should().Equal("a.txt", $"src{separator}é 😀.txt", "two\nlines", "b.txt");
    }

    [Fact]
    public async Task ReadsNothingFromNothing() => (await ParseAsync(new MemoryStream([]))).Should().BeEmpty();

    [Fact]
    public async Task ReadsANameThatIsNotUtf8() =>
        (await ParseAsync(new MemoryStream([.. "caf"u8, 0xE9, 0]))).Should().Equal("caf\uFFFD");

    // The parts come one by one, as from a process, and one ends inside a character.
    [Fact]
    public async Task ReadsPathsInPartsAndLeavesOutOneCutShort() {
        Pipe pipe = new();
        var parsing = ParseAsync(pipe.Reader.AsStream());

        byte[][] parts = [[.. "a"u8], [.. ".txt\0b"u8, 0xC3], [0xA9, 0], [.. "cut"u8]];
        foreach (var part in parts) {
            await pipe.Writer.WriteAsync(part, Token);
        }

        await pipe.Writer.CompleteAsync();

        (await parsing).Should().Equal("a.txt", "bé");
    }
}
