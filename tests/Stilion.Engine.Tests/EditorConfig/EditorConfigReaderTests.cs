using System.Text;
using AwesomeAssertions;
using Oire.Stilion.Engine.EditorConfig;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Utils.Constants;
using Oire.Stilion.Engine.Workspaces;

namespace Oire.Stilion.Engine.Tests.EditorConfig;

/// <summary>
/// Parsing <c>.editorconfig</c> files, finding them from a file's folder up, and resolving what they
/// say, as the EditorConfig specification (https://spec.editorconfig.org) and its core tests
/// (<c>parser/</c> and <c>properties/</c>) say.
/// </summary>
public sealed class EditorConfigReaderTests {
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>What the files of <paramref name="workspace"/> say about <paramref name="path"/>.</summary>
    private static Task<EditorConfigProperties> Read(MemoryWorkspace workspace, string path) =>
        EditorConfigReader.ReadAsync(workspace, path, Token);

    /// <summary>The pairs of the sections of <paramref name="text"/> that match <paramref name="path"/>.</summary>
    private static async Task<IReadOnlyDictionary<string, string>> PairsFor(string text, string path) =>
        (await Read(new MemoryWorkspace().With("/.editorconfig", "root = true\n" + text), "/" + path)).Pairs;

    [Fact]
    public async Task ReadsWhitespaceAroundKeysValuesAndSectionNamesAsTheSpecificationSays() {
        const string text = "[test1.c]\nkey=value\n"
            + "[test2.c]\nkey = value\n"
            + "[test3.c]\nkey  =   value\n"
            + "[test4.c]\n  key=value\n"
            + "[test5.c]\nkey=value  \n"
            + "[test6.c]\n\nkey1=value1\n\nkey2=value2\n"
            + "  [test8.c]\nkey=value\n"
            + "[test9.c]  \nkey=value\n"
            + "[test10.c]\nkey1=value1\n  key2=value2\nkey3=value3\n"
            + "[test11.c]\n\tkey\t=\tvalue with  inner   spaces\t\n";

        (await PairsFor(text, "test1.c")).Should().Equal(new Dictionary<string, string> { ["key"] = "value" });
        (await PairsFor(text, "test2.c"))["key"].Should().Be("value");
        (await PairsFor(text, "test3.c"))["key"].Should().Be("value");
        (await PairsFor(text, "test4.c"))["key"].Should().Be("value");
        (await PairsFor(text, "test5.c"))["key"].Should().Be("value");
        (await PairsFor(text, "test6.c")).Should().Equal(
            new Dictionary<string, string> { ["key1"] = "value1", ["key2"] = "value2" }
        );
        (await PairsFor(text, "test8.c"))["key"].Should().Be("value");
        (await PairsFor(text, "test9.c"))["key"].Should().Be("value");
        (await PairsFor(text, "test10.c")).Should().HaveCount(3);
        (await PairsFor(text, "test11.c"))["key"].Should().Be("value with  inner   spaces");
    }

    [Fact]
    public async Task ReadsCommentsOnlyAtTheStartOfALine() {
        const string text = "; a comment\n# another\n[*.c]\n  ; an indented comment\n"
            + "key1 = value ; not a comment\nkey2 = value # not a comment\n#key3 = commented\n";

        (await PairsFor(text, "a.c")).Should().Equal(new Dictionary<string, string> {
            ["key1"] = "value ; not a comment",
            ["key2"] = "value # not a comment",
        });
    }

    [Fact]
    public async Task LowercasesKeysAndKeepsValuesAsWritten() {
        var pairs = await PairsFor("[*]\nKEY = Value\nIndent_Style = TAB\n", "a.c");

        pairs.Should().Equal(new Dictionary<string, string> { ["key"] = "Value", ["indent_style"] = "TAB" });
    }

    [Fact]
    public async Task TakesTheValueAfterTheFirstEqualsSignAndAnEmptyValueAsEmpty() {
        var pairs = await PairsFor("[*]\nkey = a = b\nempty =\n", "a.c");

        pairs.Should().Equal(new Dictionary<string, string> { ["key"] = "a = b", ["empty"] = String.Empty });
    }

    [Fact]
    public async Task LeavesOutBadLinesAndKeepsReadingAfterThem() {
        const string text = "[*]\nno equals sign here\n= no key\n[unclosed\nkey = value\n"
            + "\u0001\u0002 garbage\nafter = yes\n";

        (await PairsFor(text, "a.c")).Should().Equal(
            new Dictionary<string, string> { ["key"] = "value", ["after"] = "yes" }
        );
    }

    [Fact]
    public void ReadsCrlfLinesAndAByteOrderMark() {
        var file = EditorConfigReader.Parse("\uFEFFroot = true\r\n[*.cs]\r\nindent_size = 2\r\n");

        file.IsRoot.Should().BeTrue();
        file.Sections.Should().ContainSingle().Which.Pairs.Should().Equal(
            [new KeyValuePair<string, string>("indent_size", "2")]
        );
    }

    [Theory]
    [InlineData("root = true", true)]
    [InlineData("root=TRUE", true)]
    [InlineData("root = false", false)]
    [InlineData("root = yes", false)]
    [InlineData("", false)]
    public void ReadsRootFromThePreambleAlone(string preamble, bool expected) {
        EditorConfigReader.Parse(preamble + "\n[*]\nkey = value\n").IsRoot.Should().Be(expected);
        EditorConfigReader.Parse("[*]\nroot = true\n").IsRoot.Should().BeFalse("root counts only in the preamble");
    }

    [Fact]
    public async Task IgnoresPairsInThePreambleOtherThanRoot() =>
        (await PairsFor("indent_size = 2\n", "a.c")).Should().BeEmpty();

    [Fact]
    public async Task LaterSectionsWinWithinAFile() {
        const string text = "[*]\nindent_size = 4\nindent_style = space\n[*.cs]\nindent_size = 2\n";

        (await PairsFor(text, "a.cs")).Should().Equal(
            new Dictionary<string, string> { ["indent_size"] = "2", ["indent_style"] = "space" }
        );
        (await PairsFor(text, "a.txt"))["indent_size"].Should().Be("4");
    }

    [Fact]
    public async Task CloserFilesWinAndTheSearchGoesUpToTheFileSystemsRoot() {
        var workspace = new MemoryWorkspace()
            .With("/.editorconfig", "[*]\nindent_size = 8\nend_of_line = crlf\n")
            .With("/repo/.editorconfig", "[*]\nindent_size = 4\ncharset = utf-8\n")
            .With("/repo/src/.editorconfig", "[*.cs]\nindent_size = 2\n");

        var properties = await Read(workspace, "/repo/src/app/Main.cs");

        properties.Pairs.Should().Equal(new Dictionary<string, string> {
            ["indent_size"] = "2",
            ["end_of_line"] = "crlf",
            ["charset"] = "utf-8",
        });
        workspace.Reads.Should().Equal(
            "/repo/src/app/.editorconfig",
            "/repo/src/.editorconfig",
            "/repo/.editorconfig",
            "/.editorconfig"
        );
    }

    [Fact]
    public async Task RootTrueStopsTheSearch() {
        var workspace = new MemoryWorkspace()
            .With("/.editorconfig", "[*]\nend_of_line = crlf\n")
            .With("/repo/.editorconfig", "root = true\n[*]\nindent_size = 4\n");

        var properties = await Read(workspace, "/repo/src/Main.cs");

        properties.Pairs.Should().Equal(new Dictionary<string, string> { ["indent_size"] = "4" });
        workspace.Reads.Should().NotContain("/.editorconfig");
    }

    [Fact]
    public async Task MatchesAPathGlobRelativeToItsOwnFilesFolder() {
        var workspace = new MemoryWorkspace()
            .With("/repo/.editorconfig", "root = true\n[src/*.cs]\nindent_size = 2\n[lib/**.cs]\nindent_size = 3\n")
            .With("/repo/src/.editorconfig", "[sub/*.cs]\ntab_width = 7\n");

        (await Read(workspace, "/repo/src/Main.cs")).Pairs.Should().Equal(
            new Dictionary<string, string> { ["indent_size"] = "2" }
        );
        (await Read(workspace, "/repo/src/sub/Deep.cs")).Pairs.Should().Equal(
            new Dictionary<string, string> { ["tab_width"] = "7" }
        );
        (await Read(workspace, "/repo/lib/a/b/C.cs")).Pairs.Should().Equal(
            new Dictionary<string, string> { ["indent_size"] = "3" }
        );
    }

    [Fact]
    public async Task UnsetTakesAwayAPairSetBeforeItAndALaterPairSetsItAgain() {
        var workspace = new MemoryWorkspace()
            .With("/.editorconfig", "root = true\n[*]\nindent_size = 4\ncharset = utf-8\n")
            .With("/repo/.editorconfig", "[*]\nindent_size = unset\ncharset = UNSET\n[*.cs]\ncharset = latin1\n");

        (await Read(workspace, "/repo/a.txt")).Should().Be(EditorConfigProperties.None);
        var properties = await Read(workspace, "/repo/a.cs");
        properties.Pairs.Should().Equal(new Dictionary<string, string> { ["charset"] = "latin1" });
        properties.IndentSize.Should().BeNull();
    }

    [Fact]
    public async Task AFileThatIsNotThereOrCannotBeReadOrIsBrokenCountsAsEmpty() {
        var workspace = new MemoryWorkspace()
            .With("/.editorconfig", "root = true\n[*]\nindent_size = 4\n")
            .Unreadable("/repo/.editorconfig")
            .With("/repo/src/.editorconfig", [0xFF, 0xFE, 0x00, 0x5B, 0x00, 0x2A, 0xC3, 0x28, 0x0A, 0x3D, 0x3D]);

        var properties = await Read(workspace, "/repo/src/sub/Main.cs");

        properties.IndentSize.Should().Be(4);
    }

    [Fact]
    public async Task NoFileSaysNothing() {
        var properties = await Read(new MemoryWorkspace(), "/repo/Main.cs");

        properties.Should().Be(EditorConfigProperties.None);
        properties.GetIndentation(Indentation.Default).Should().Be(Indentation.Default);
    }

    [Fact]
    public async Task ACanceledSearchThrows() {
        using CancellationTokenSource canceled = new();
        await canceled.CancelAsync();

        var reading = () => EditorConfigReader.ReadAsync(new MemoryWorkspace(), "/a.cs", canceled.Token);

        await reading.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task ReadsTheFilesOfALocalWorkspace() {
        var root = Path.Combine(
            Path.GetTempPath(),
            "Stilion.Engine.Tests",
            nameof(EditorConfigReaderTests),
            Guid.NewGuid().ToString("N")
        );
        var source = Path.Combine(root, "src");
        Directory.CreateDirectory(source);
        try {
            // Root, so no .editorconfig above the temporary folder counts.
            await File.WriteAllTextAsync(
                Path.Combine(root, ".editorconfig"),
                "root = true\n[*]\nindent_style = tab\n",
                Token
            );
            await File.WriteAllTextAsync(Path.Combine(source, ".editorconfig"), "[*.cs]\ntab_width = 8\n", Token);
            await using LocalWorkspace workspace = new(source);

            var properties = await EditorConfigReader.ReadAsync(workspace, Path.Combine(source, "Main.cs"), Token);

            properties.GetIndentation(Indentation.Default).Should().Be(new Indentation(IndentStyle.Tab, 8, 8));
        } finally {
            Directory.Delete(root, recursive: true);
        }
    }

    public static TheoryData<string, Indentation> Indentations() => new() {
        // The core tests' properties/indent_size_default and tab_width_default.
        { "indent_style = tab", new Indentation(IndentStyle.Tab, 4, 4) },
        { "indent_style = tab\ntab_width = 8", new Indentation(IndentStyle.Tab, 8, 8) },
        { "indent_style = space", new Indentation(IndentStyle.Space, 4, 4) },
        { "indent_size = 2", new Indentation(IndentStyle.Space, 2, 2) },
        { "indent_size = 2\ntab_width = 8", new Indentation(IndentStyle.Space, 2, 8) },
        { "indent_size = tab", new Indentation(IndentStyle.Space, 4, 4) },
        { "indent_size = tab\ntab_width = 3", new Indentation(IndentStyle.Space, 3, 3) },
        { "indent_style = tab\nindent_size = 2", new Indentation(IndentStyle.Tab, 2, 2) },
        { "tab_width = 6", new Indentation(IndentStyle.Space, 4, 6) },
        { "INDENT_STYLE = Tab\nIndent_Size = TAB\nTab_Width = 5", new Indentation(IndentStyle.Tab, 5, 5) },
        { "indent_style = wide\nindent_size = -2\ntab_width = many", new Indentation(IndentStyle.Space, 4, 4) },
        { "indent_size = 0", new Indentation(IndentStyle.Space, 4, 4) },
        // Wider than Stilion takes: left unset, so the editor's own applies.
        { "tab_width = 2000000000\nindent_size = 999999999", new Indentation(IndentStyle.Space, 4, 4) },
        { "indent_style = tab\ntab_width = 99999999999", new Indentation(IndentStyle.Tab, 4, 4) },
        { "indent_size = 65", new Indentation(IndentStyle.Space, 4, 4) },
        { "indent_size = 2\ntab_width = 65", new Indentation(IndentStyle.Space, 2, 4) },
        { "indent_size = 64", new Indentation(IndentStyle.Space, 64, 64) },
    };

    [Theory]
    [MemberData(nameof(Indentations))]
    public async Task ResolvesTheIndentationAsTheSpecificationAndTheCoresDo(string pairs, Indentation expected) {
        var properties = await Read(new MemoryWorkspace().With("/.editorconfig", "[*]\n" + pairs + "\n"), "/a.c");

        properties.GetIndentation(Indentation.Default).Should().Be(expected);
    }

    [Fact]
    public async Task ATabIndentSizeWithNoTabWidthTakesTheEditorsTabWidth() {
        var properties = await Read(new MemoryWorkspace().With("/.editorconfig", "[*]\nindent_size = tab\n"), "/a.c");

        properties.IsIndentSizeTab.Should().BeTrue();
        properties.GetIndentation(new Indentation(IndentStyle.Space, 2, 8)).Should()
            .Be(new Indentation(IndentStyle.Space, 8, 8));
    }

    [Theory]
    [InlineData("end_of_line = lf\ncharset = utf-8", LineEnding.Lf, CodePage.Utf8, false)]
    [InlineData("end_of_line = CRLF\ncharset = utf-8-bom", LineEnding.CrLf, CodePage.Utf8, true)]
    [InlineData("end_of_line = cr\ncharset = latin1", LineEnding.Cr, CodePage.Latin1, false)]
    [InlineData("charset = utf-16le", LineEnding.Lf, CodePage.Utf16LittleEndian, true)]
    [InlineData("charset = utf-16be\nend_of_line = crlf", LineEnding.CrLf, CodePage.Utf16BigEndian, true)]
    [InlineData("charset = koi8-r\nend_of_line = nel", LineEnding.Lf, CodePage.Utf8, false)]
    public async Task GivesANewFileItsLineEndingAndCharset(
        string pairs,
        LineEnding lineEnding,
        int codePage,
        bool hasByteOrderMark
    ) {
        var properties = await Read(new MemoryWorkspace().With("/.editorconfig", "[*]\n" + pairs + "\n"), "/a.c");

        properties.ApplyToNewFile(new TextFileFormat(CodePage.Utf8, false, LineEnding.Lf)).Should()
            .Be(new TextFileFormat(codePage, hasByteOrderMark, lineEnding));
    }

    [Theory]
    [InlineData("trim_trailing_whitespace = true\ninsert_final_newline = TRUE", true, true)]
    [InlineData("trim_trailing_whitespace = false\ninsert_final_newline = false", false, false)]
    [InlineData("trim_trailing_whitespace = yes", null, null)]
    public async Task ReadsTheFlags(string pairs, bool? trim, bool? finalNewline) {
        var properties = await Read(new MemoryWorkspace().With("/.editorconfig", "[*]\n" + pairs + "\n"), "/a.c");

        properties.TrimTrailingWhitespace.Should().Be(trim);
        properties.InsertFinalNewline.Should().Be(finalNewline);
    }

    [Fact]
    public async Task ReadsAFileOfUtf8Text() {
        var workspace = new MemoryWorkspace()
            .With("/.editorconfig", Encoding.UTF8.GetBytes("[中文.txt]\nindent_size = 3\n"));

        (await Read(workspace, "/中文.txt")).IndentSize.Should().Be(3);
    }
}
