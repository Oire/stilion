using System.Text;
using System.Text.Json;
using AwesomeAssertions;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Tests.Text;
using Oire.Stilion.Engine.Utils.Constants;

namespace Oire.Stilion.Engine.Tests.Search;

/// <summary>
/// Reading ripgrep's JSON: what the pinned ripgrep wrote, recorded in <c>Samples</c>, what it writes now, and lines it
/// never writes.
/// </summary>
public sealed class RipgrepJsonParserTests {
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static readonly string LongLine = new string('a', 300) + "red" + new string('b', 300);

    private static readonly RipgrepSample[] Samples = [
        new("plain", "one red\ntwo\nlast red"u8.ToArray(), ["-F", "red"], [
            (1, 5, 3, "one red"),
            (3, 6, 3, "last red"),
        ]),
        new("several", "\tred, Red, red\n"u8.ToArray(), ["-F", "red"], [
            (1, 2, 3, "\tred, Red, red"),
            (1, 12, 3, "\tred, Red, red"),
        ]),
        // Each emoji is four bytes in UTF-8 and two code units in UTF-16; é is two bytes and one unit.
        new("emoji", "x 😀😀 é 😀 red\n"u8.ToArray(), ["😀 red"], [(1, 10, 6, "x 😀😀 é 😀 red")]),
        // Without --crlf, the regular expression takes the \r in.
        new("crlf", "a\r\nred here\r\n\r\nred\r\n"u8.ToArray(), ["red.*"], [
            (2, 1, 8, "red here"),
            (4, 1, 3, "red"),
        ]),
        // ripgrep writes the last line's with no place in it.
        new("empty-match", "a\r\n\r\nbc"u8.ToArray(), ["$"], [(1, 2, 0, "a"), (2, 1, 0, ""), (3, 3, 0, "bc")]),
        // The editor ends a line at a \r alone too.
        new("cr", "one\rred two\rthe red\rand red\r"u8.ToArray(), ["-F", "red"], [
            (2, 1, 3, "red two"),
            (3, 5, 3, "the red"),
            (4, 5, 3, "and red"),
        ]),
        new("spanning", "one red\r\nblue\r\nred\r\nblue\r\n"u8.ToArray(), ["-U", "red\\s+blue"], [
            (1, 5, 8, "one red"),
            (3, 1, 8, "red"),
        ]),
        new("utf8-bom", [0xEF, 0xBB, 0xBF, .. "red\nnot red\n"u8], ["-F", "red"], [
            (1, 1, 3, "red"),
            (2, 5, 3, "not red"),
        ]),
        new(
            "utf16-le",
            TestEncodings.Bytes("red 😀 é red\r\nred\r\n", CodePage.Utf16LittleEndian, hasByteOrderMark: true),
            ["-F", "red"],
            [(1, 1, 3, "red 😀 é red"), (1, 10, 3, "red 😀 é red"), (2, 1, 3, "red")]
        ),
        new(
            "utf16-be",
            TestEncodings.Bytes("é red\nred\n", CodePage.Utf16BigEndian, hasByteOrderMark: true),
            ["-F", "red"],
            [(1, 3, 3, "é red"), (2, 1, 3, "red")]
        ),
        // Гё is C3 B8 in Windows-1251, which would be one character, ø, in UTF-8.
        new("windows-1251", TestEncodings.Bytes("Гёте red\nмир\n", 1251), ["-F", "red"], [
            (1, 6, 3, "\uFFFD\uFFFD\uFFFD\uFFFD red"),
        ]),
        new("long", Encoding.UTF8.GetBytes(LongLine + "\n"), ["-F", "red"], [
            (1, 301, 3, "…" + LongLine[250..500] + "…"),
        ]),
    ];

    /// <summary>The samples by name, which the test runner can show and run one of.</summary>
    public static TheoryData<string> SampleNames => [.. Samples.Select(sample => sample.Name)];

    /// <summary>
    /// What <paramref name="output"/> holds, the reasons for its malformed lines in <paramref name="malformed"/>; with
    /// no list for them, there must be none.
    /// </summary>
    private static async Task<List<SearchFileResult>> ParseAsync(byte[] output, List<JsonException>? malformed = null) {
        using MemoryStream stream = new(output);
        List<SearchFileResult> results = [];
        List<JsonException> skipped = malformed ?? [];
        await foreach (var result in RipgrepJsonParser.ParseAsync(stream, skipped.Add, cancellationToken: Token)) {
            results.Add(result);
        }

        if (malformed is null) {
            skipped.Should().BeEmpty();
        }

        return results;
    }

    /// <summary>A match message made of these pieces of JSON.</summary>
    private static string MatchMessage(string path, string lines, string line, string submatches) =>
        """{"type":"match","data":{"path":""" + path
            + ""","lines":""" + lines
            + ""","line_number":""" + line
            + ""","submatches":[""" + submatches + "]}}";

    /// <summary>A match message for <paramref name="lines"/>, with matches at these bytes.</summary>
    private static string MatchMessage(string lines, params (int Start, int End)[] submatches) => MatchMessage(
        """{"text":"a.txt"}""",
        $$"""{"text":{{JsonSerializer.Serialize(lines)}}}""",
        "1",
        String.Join(',', submatches.Select(match => $$"""{"start":{{match.Start}},"end":{{match.End}}}"""))
    );

    /// <summary>The preview of the one match at these bytes of <paramref name="line"/>.</summary>
    private static async Task<string> PreviewAsync(string line, int start, int end) {
        var results = await ParseAsync(Encoding.UTF8.GetBytes(MatchMessage(line, (start, end))));
        return results.Should().ContainSingle().Which.Matches.Should().ContainSingle().Which.Preview;
    }

    private static Task<byte[]> ReadSampleAsync(string name) =>
        File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Search", "Samples", name + ".jsonl"), Token);

    private static void ShouldHoldTheMatches(List<SearchFileResult> results, RipgrepSample sample) {
        results.Should().OnlyContain(result => result.Path == sample.FileName);
        results.SelectMany(result => result.Matches).Should().Equal(
            sample.Matches.Select(match =>
                new SearchMatch(sample.FileName, match.Line, match.Column, match.Length, match.Preview) {
                    // Cut, or in a legacy encoding.
                    IsPreviewExact = !match.Preview.AsSpan().ContainsAny('…', '\uFFFD'),
                }
            )
        );
    }

    [Theory]
    [MemberData(nameof(SampleNames))]
    public async Task ReadsWhatRipgrepWrote(string name) {
        var sample = Samples.Single(sample => sample.Name == name);

        ShouldHoldTheMatches(await ParseAsync(await ReadSampleAsync(sample.Name)), sample);
    }

    // The samples stay as they were recorded: this one tells when a newer ripgrep writes something else.
    [Theory]
    [MemberData(nameof(SampleNames))]
    public async Task ReadsWhatThePinnedRipgrepWrites(string name) {
        var sample = Samples.Single(sample => sample.Name == name);
        var folder = Directory.CreateTempSubdirectory("stilion-ripgrep-").FullName;
        try {
            await File.WriteAllBytesAsync(Path.Combine(folder, sample.FileName), sample.Content, Token);

            var output = await TestRipgrep.RunAsync(
                folder,
                ["--no-config", "--json", .. sample.Arguments, sample.FileName],
                Token
            );

            ShouldHoldTheMatches(await ParseAsync(output), sample);
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    }

    // Recorded on Linux, where a file's name is any bytes.
    [Fact]
    public async Task ReadsAFileNameThatIsNotUtf8() {
        var results = await ParseAsync(await ReadSampleAsync("path-bytes"));

        results.Should().ContainSingle().Which.Path.Should().Be("caf\uFFFD.txt");
        results[0].Matches.Should().Equal(new SearchMatch("caf\uFFFD.txt", 1, 1, 3, "red"));
    }

    [Fact]
    public async Task IgnoresMessagesOfOtherTypes() {
        var output = """
            {"type":"begin","data":{"path":{"text":"a.txt"}}}
            {"type":"context","data":{"path":{"text":"a.txt"},"lines":{"text":"near\n"},"line_number":1,"submatches":[]}}
            {"type":"invented","data":"in another form"}
            {"type":"invented"}
            {"data":{"stats":{}},"type":"summary"}
            """u8.ToArray();

        (await ParseAsync(output)).Should().BeEmpty();
    }

    [Theory]
    [InlineData("""{"type":"end","data":{}}""", 0)]
    [InlineData("""{"type":"summary","data":{}}""", 1)]
    public async Task TellsOfTheSummary(string line, int count) {
        using MemoryStream stream = new(Encoding.UTF8.GetBytes(line));
        var summaries = 0;

        await foreach (var _ in RipgrepJsonParser.ParseAsync(stream, _ => { }, () => summaries++, Token)) { }

        summaries.Should().Be(count);
    }

    [Fact]
    public async Task TakesTheCurrentFolderOffThePath() {
        var separator = Path.DirectorySeparatorChar;
        var path = JsonSerializer.Serialize($".{separator}src{separator}.a.txt");

        var results = await ParseAsync(Encoding.UTF8.GetBytes(
            MatchMessage($$"""{"text":{{path}}}""", """{"text":"red"}""", "1", """{"start":0,"end":3}""")
        ));

        results.Should().ContainSingle().Which.Path.Should().Be($"src{separator}.a.txt");
    }

    [Theory]
    [InlineData("")]
    [InlineData("rg: not JSON")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""{"type":"match","data":{"path":{"te""")]
    [InlineData("""{"data":{}}""")]
    [InlineData("""{"type":"match"}""")]
    [InlineData("""{"type":"match","data":{}}""")]
    public Task SkipsALineThatIsNoMessage(string line) => ShouldSkipAsync(line);

    [Theory]
    [InlineData("{}", """{"text":"red"}""", "1", """{"start":0,"end":3}""")]
    [InlineData("""{"text":"a"}""", """{"bytes":"?"}""", "1", """{"start":0,"end":3}""")]
    [InlineData("""{"text":"a"}""", """{"text":"\ud800"}""", "1", """{"start":0,"end":1}""")]
    [InlineData("""{"text":"a"}""", """{"text":"red"}""", "null", """{"start":0,"end":3}""")]
    [InlineData("""{"text":"a"}""", """{"text":"red"}""", "1", "null")]
    [InlineData("""{"text":"a"}""", """{"text":"red"}""", "1", """{"start":4,"end":5}""")]
    [InlineData("""{"text":"a"}""", """{"text":"red"}""", "1", """{"start":0,"end":4}""")]
    [InlineData("""{"text":"a"}""", """{"text":"red"}""", "1", """{"start":2,"end":1}""")]
    [InlineData("""{"text":"a"}""", """{"text":"red"}""", "1", """{"start":2,"end":3},{"start":0,"end":1}""")]
    public Task SkipsAMalformedMatch(string path, string lines, string line, string submatches) =>
        ShouldSkipAsync(MatchMessage(path, lines, line, submatches));

    /// <summary>Reads <paramref name="line"/> between two good ones, which stay, and is told of it once.</summary>
    private static async Task ShouldSkipAsync(string line) {
        List<JsonException> malformed = [];

        var results = await ParseAsync(
            Encoding.UTF8.GetBytes($"{MatchMessage("red", (0, 3))}\n{line}\n{MatchMessage("a red", (2, 5))}\n"),
            malformed
        );

        malformed.Should().ContainSingle();
        results.SelectMany(result => result.Matches).Select(match => match.Column).Should().Equal(1, 3);
    }

    [Fact]
    public async Task KeepsALineOfTheLimitWhole() {
        var line = new string('a', RipgrepJsonParser.PreviewLimit - 3) + "red";

        (await PreviewAsync(line + "\r\n", line.Length - 3, line.Length)).Should().Be(line);
        (await PreviewAsync(line, line.Length - 3, line.Length)).Should().Be(line);
        (await PreviewAsync(line + "b\n", line.Length - 3, line.Length)).Should().Be(line + "…");
    }

    [Fact]
    public async Task ShowsTheMatchAtTheEndOfALongLine() {
        var line = new string('a', 1000) + "red";

        (await PreviewAsync(line + "\n", 1000, 1003)).Should().Be("…" + line[^(RipgrepJsonParser.PreviewLead + 3)..]);
    }

    [Fact]
    public async Task ShowsTheStartOfAMatchLongerThanTheLimit() {
        var line = new string('a', 60) + new string('b', 1000);

        (await PreviewAsync(line, 60, 1060)).Should().Be("…" + line[10..260] + "…");
        (await PreviewAsync(line[60..], 0, 1000)).Should().Be(line[60..310] + "…");
    }

    // The emoji start at even places, and the preview would start and end at odd ones, inside a pair.
    [Fact]
    public async Task NeverCutsASurrogatePair() {
        var emoji = String.Concat(Enumerable.Repeat("😀", 200));
        var start = Encoding.UTF8.GetByteCount(emoji) + 1;

        var preview = await PreviewAsync(emoji + "ared" + emoji, start, start + 3);

        preview.Should().StartWith("…😀").And.EndWith("😀…").And.Contain("😀ared😀");
        preview.EnumerateRunes().Should().NotContain(Rune.ReplacementChar);
    }

    [Theory]
    [InlineData(250, "\r\n", true)]
    [InlineData(250, "", true)]
    [InlineData(251, "\n", false)]
    [InlineData(2000, "\n", false)]
    public async Task SaysWhetherThePreviewIsTheWholeLine(int length, string lineBreak, bool expected) {
        var message = MatchMessage("red" + new string('a', length - 3) + lineBreak, (0, 3));

        var results = await ParseAsync(Encoding.UTF8.GetBytes(message));

        results.Single().Matches.Single().IsPreviewExact.Should().Be(expected);
    }

    [Theory]
    [InlineData("a red line", true, "a red line", true)]
    [InlineData("a red line", true, "a blue line", false)]
    [InlineData("…red li…", false, "a red line", true)]
    [InlineData("…red li…", false, "a line", false)]
    // As ripgrep gives Windows-1251: a character it can't read for each byte.
    [InlineData("\uFFFD\uFFFD\uFFFD red", false, "мир red", true)]
    [InlineData("\uFFFD\uFFFD\uFFFD red", false, "мы red", false)]
    [InlineData("", true, "", true)]
    public void KnowsItsLineAgain(string preview, bool isExact, string line, bool expected) =>
        new SearchMatch("a.txt", 1, 1, 3, preview) { IsPreviewExact = isExact }.IsOn(line, 1251).Should().Be(expected);

    [Fact]
    public async Task ReadsThousandsOfMatchesOnOneLine() {
        const int count = 20_000;
        var line = String.Concat(Enumerable.Repeat("é red;", count));
        var submatches = Enumerable.Range(0, count).Select(index => ((index * 7) + 3, (index * 7) + 6)).ToArray();

        var results = await ParseAsync(Encoding.UTF8.GetBytes(MatchMessage(line, submatches)));

        results.Should().ContainSingle().Which.Matches.Select(match => match.Column)
            .Should().Equal(Enumerable.Range(0, count).Select(index => (index * 6) + 3));
    }

    // As ripgrep writes them, each with its text, which may hold what a match begins with.
    [Theory]
    [InlineData(RipgrepSearcher.ResultLimit)]
    [InlineData(RipgrepSearcher.ResultLimit + 1)]
    [InlineData(RipgrepSearcher.ResultLimit * 5)]
    public async Task KeepsNoMoreMatchesOfALineThanASearchGives(int count) {
        const string text = "{\"match\":";
        var submatches = Enumerable.Range(0, count).Select(index =>
            $$"""{"match":{"text":{{JsonSerializer.Serialize(text)}}},"start":{{index * text.Length}},"end":{{(index + 1) * text.Length}}}""");
        var message = MatchMessage(
            """{"text":"a.txt"}""",
            $$"""{"text":{{JsonSerializer.Serialize(String.Concat(Enumerable.Repeat(text, count)))}}}""",
            "1",
            String.Join(',', submatches)
        );

        var results = await ParseAsync(Encoding.UTF8.GetBytes($"{message}\n{MatchMessage("a red", (2, 5))}\n"));

        results.Should().HaveCount(2, "the next line is read from its start");
        results[0].Matches.Select(match => match.Column).Should().Equal(
            Enumerable.Range(0, Math.Min(count, RipgrepSearcher.ResultLimit)).Select(index => (index * text.Length) + 1)
        );
        results[1].Matches.Should().ContainSingle().Which.Column.Should().Be(3);
    }

    // The message itself, which a letter makes over ten times larger than the file's line, is never held whole, nor read to
    // its end before its matches are given.
    [Fact]
    public async Task GivesAMessagesMatchesBeforeReadingTheRestOfIt() {
        var rest = String.Concat(Enumerable.Repeat(""",{"match":3}""", 100_000));
        using MemoryStream stream = new(Encoding.UTF8.GetBytes("""{"submatches":[{"match":1},{"match":2}""" + rest + "]}}\nnext"));
        RipgrepLineReader reader = new(stream, matchLimit: 2);

        var line = await reader.ReadLineAsync(Token);

        Encoding.UTF8.GetString(line!.Value.Span).Should().Be("""{"submatches":[{"match":1},{"match":2}]}}""");
        stream.Position.Should().BeLessThan(stream.Length);
        Encoding.UTF8.GetString((await reader.ReadLineAsync(Token))!.Value.Span).Should().Be("next");
        (await reader.ReadLineAsync(Token)).Should().BeNull();
    }

    [Fact]
    public async Task StopsWhenCanceled() {
        using CancellationTokenSource source = new();
        var message = MatchMessage("red", (0, 3)) + "\n";
        using MemoryStream stream = new(Encoding.UTF8.GetBytes(message + message));

        var read = async () => {
            await foreach (var _ in RipgrepJsonParser.ParseAsync(stream, _ => { }, cancellationToken: source.Token)) {
                await source.CancelAsync();
            }
        };

        await read.Should().ThrowAsync<OperationCanceledException>();
    }
}
