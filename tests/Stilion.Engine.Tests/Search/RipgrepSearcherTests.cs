using System.Diagnostics;
using System.Text;
using AwesomeAssertions;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Utils.Constants;

namespace Oire.Stilion.Engine.Tests.Search;

/// <summary>Searches of a temporary folder with the pinned ripgrep.</summary>
public sealed class RipgrepSearcherTests: IDisposable {
    /// <summary>
    /// How long, in milliseconds, a test may take whose search would never end if ripgrep weren't stopped or read.
    /// </summary>
    private const int HangTimeout = 60_000;

    /// <summary>The folder searched, of this test's own, inside no git repository.</summary>
    private readonly string root = Directory.CreateTempSubdirectory("stilion-search-").FullName;

    /// <summary>Where <see cref="CreateWatchedSearcher"/> puts its ripgrep.</summary>
    private readonly string tools = Directory.CreateTempSubdirectory("stilion-tools-").FullName;

    /// <summary>The name of its process: at most 15 characters, all that Linux keeps.</summary>
    private readonly string processName = "rg" + Guid.NewGuid().ToString("N")[..10];

    /// <summary>What the searcher told for the log.</summary>
    private readonly List<string> problems = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() {
        Directory.Delete(root, recursive: true);
        // Windows may hold a program's file for a moment after its process ended.
        for (var attempt = 1; ; attempt++) {
            try {
                Directory.Delete(tools, recursive: true);
                return;
            } catch (Exception exception) when (
                attempt < 100 && exception is IOException or UnauthorizedAccessException
            ) {
                Thread.Sleep(20);
            }
        }
    }

    private void Write(string path, string content = "red\n") {
        var fullPath = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
    }

    /// <summary>Longer than any test takes.</summary>
    private static readonly TimeSpan Never = TimeSpan.FromHours(1);

    private RipgrepSearcher CreateSearcher(bool ignoreCase = false, TimeSpan? batchInterval = null) =>
        new(TestRipgrep.Path, ignoreCase, problem => {
            lock (problems) {
                problems.Add(problem);
            }
        }) { BatchInterval = batchInterval ?? TimeSpan.FromMilliseconds(50) };

    private async Task<List<SearchBatch>> SearchAsync(
        SearchQuery query,
        string[]? excludes = null,
        bool ignoreCase = false
    ) {
        List<SearchBatch> batches = [];
        await foreach (var batch in CreateSearcher(ignoreCase).SearchAsync(root, query, excludes ?? [], Token)) {
            batches.Add(batch);
        }

        return batches;
    }

    /// <summary>The files a search for "red" finds, in alphabetical order, their paths with <c>/</c>.</summary>
    private async Task<string[]> FindFilesAsync(
        string[]? includes = null,
        string[]? queryExcludes = null,
        string[]? excludes = null,
        bool ignoreCase = false
    ) {
        SearchQuery query = new("red") { Include = includes ?? [], Exclude = queryExcludes ?? [] };
        var batches = await SearchAsync(query, excludes, ignoreCase);
        return [
            .. batches
                .SelectMany(batch => batch.Files)
                .Select(file => file.Path.Replace(Path.DirectorySeparatorChar, '/'))
                .Order(StringComparer.Ordinal),
        ];
    }

    /// <summary>The text of each match in <c>a.txt</c>, which has one line, as <c>column:length</c>.</summary>
    private async Task<string[]> FindInLineAsync(string line, SearchQuery query) {
        Write("a.txt", line);
        var batches = await SearchAsync(query);
        return [
            .. batches
                .SelectMany(batch => batch.Files)
                .SelectMany(file => file.Matches)
                .Select(match => $"{match.Column}:{match.Length}"),
        ];
    }

    private async Task<string> FailAsync(SearchQuery query) {
        var search = () => SearchAsync(query);
        return (await search.Should().ThrowAsync<SearchException>()).Which.Message;
    }

    /// <summary>
    /// A searcher with a copy of ripgrep under a name of this test's own, so <see cref="IsRunning"/> can tell it from
    /// the other tests'.
    /// </summary>
    private RipgrepSearcher CreateWatchedSearcher() {
        var copy = Path.Combine(tools, processName + Path.GetExtension(TestRipgrep.Path));
        File.Copy(TestRipgrep.Path, copy);
        return new(copy, ignoreCase: false, problems.Add);
    }

    /// <summary>
    /// Whether the ripgrep of <see cref="CreateWatchedSearcher"/> runs. Windows lists a process a moment longer than it
    /// lives.
    /// </summary>
    private bool IsRunning() {
        var isRunning = false;
        foreach (var process in Process.GetProcessesByName(processName)) {
            using (process) {
                isRunning |= !process.HasExited;
            }
        }

        return isRunning;
    }

    /// <summary>Enough files for a search to outlast its first batches.</summary>
    private void WriteManyMatches(int files, int lines) {
        var content = String.Concat(Enumerable.Repeat("red\n", lines));
        for (var file = 0; file < files; file++) {
            Write($"{file}.txt", content);
        }
    }

    [Fact]
    public async Task GivesTheMatchesThenTheSummary() {
        Write("a.txt", "one\nred red\n");
        Write("src/b.txt", "é red\r\n");

        var batches = await SearchAsync(new("red"));

        batches[..^1].Should().OnlyContain(batch => batch.Summary == null && batch.Files.Count > 0);
        var deep = Path.Combine("src", "b.txt");
        batches[..^1].SelectMany(batch => batch.Files).SelectMany(file => file.Matches).Should().BeEquivalentTo([
            new SearchMatch("a.txt", 2, 1, 3, "red red"),
            new SearchMatch("a.txt", 2, 5, 3, "red red"),
            new SearchMatch(deep, 1, 3, 3, "é red"),
        ]);
        batches[^1].Files.Should().BeEmpty();
        batches[^1].Summary.Should().Be(new SearchSummary(3, 2, false));
        problems.Should().BeEmpty();
    }

    [Fact]
    public async Task GivesOnlyASummaryWhenNothingMatches() {
        Write("a.txt", "blue\n");

        var batch = (await SearchAsync(new("red"))).Should().ContainSingle().Which;

        batch.Files.Should().BeEmpty();
        batch.Summary.Should().Be(new SearchSummary(0, 0, false));
    }

    [Fact]
    public async Task GivesFullBatchesAndCountsAFileInSeveralOnce() {
        WriteManyMatches(files: 1, lines: 450);
        Write("b.txt");

        var batches = await SearchAsync(new("red"));

        batches.SelectMany(batch => batch.Files).Sum(file => file.Matches.Count).Should().Be(451);
        batches.Should().OnlyContain(batch => batch.Files.Sum(file => file.Matches.Count) <= RipgrepSearcher.BatchSize);
        batches.Count.Should().BeGreaterThan(3);
        batches[^1].Summary!.FileCount.Should().Be(2);
    }

    // Fewer matches than fill a batch, and a time that is never over: they come in one batch, but for the first ones. All
    // of them may be there already as the first batch goes, so it may take more than one search to see it.
    [Fact(Timeout = HangTimeout)]
    public async Task GivesTheFirstMatchesAtOnce() {
        var token = TestContext.Current.CancellationToken;
        WriteManyMatches(files: 100, lines: 1);

        List<int> sizes;
        do {
            sizes = [];
            await foreach (var batch in CreateSearcher(batchInterval: Never).SearchAsync(root, new("red"), [], token)) {
                if (batch.Summary is { } summary) {
                    (summary.ResultCount, summary.FileCount).Should().Be((100, 100));
                } else {
                    sizes.Add(batch.Files.Sum(file => file.Matches.Count));
                }
            }

            sizes.Sum().Should().Be(100);
            sizes.Count.Should().BeLessThanOrEqualTo(2, "only the first batch goes before it's full");
        } while (sizes.Count == 1);
    }

    [Fact]
    public async Task MatchesCaseAndWholeWordsWhenAsked() {
        const string line = "red Red reddish -x";

        (await FindInLineAsync(line, new("red"))).Should().Equal("1:3", "5:3", "9:3");
        (await FindInLineAsync(line, new("red") { MatchCase = true })).Should().Equal("1:3", "9:3");
        (await FindInLineAsync(line, new("RED") { WholeWord = true })).Should().Equal("1:3", "5:3");
    }

    [Fact]
    public async Task TakesTheTextAsItIsUnlessItIsARegularExpression() {
        const string line = "r.d red\r\n";

        (await FindInLineAsync(line, new("r.d"))).Should().Equal("1:3");
        (await FindInLineAsync(line, new("r.d") { IsRegularExpression = true })).Should().Equal("1:3", "5:3");
        (await FindInLineAsync(line, new("red$") { IsRegularExpression = true })).Should().Equal("5:3");
    }

    [Theory]
    [InlineData("-x")]
    [InlineData("--files")]
    [InlineData("\"a b\" \\")]
    [InlineData("é 😀")]
    public async Task FindsWhatACommandLineMightTakeForSomethingElse(string text) =>
        (await FindInLineAsync($"a {text}", new(text))).Should().Equal($"3:{text.Length}");

    [Fact]
    public async Task SearchesTheIncludedFilesAlone() {
        Write("a.cs");
        Write("a.txt");
        Write("src/b.cs");
        Write("src/deep/c.ts");

        (await FindFilesAsync(["*.cs"])).Should().Equal("a.cs", "src/b.cs");
        (await FindFilesAsync(["*.{cs,ts}"])).Should().Equal("a.cs", "src/b.cs", "src/deep/c.ts");
        (await FindFilesAsync(["src/*.cs", "*.txt"])).Should().Equal("a.txt", "src/b.cs");
        (await FindFilesAsync(["src/"])).Should().Equal("src/b.cs", "src/deep/c.ts");
        (await FindFilesAsync(["*.cs", "!b.*"])).Should().Equal("a.cs");
        (await FindFilesAsync(["!*.cs"])).Should().Equal("a.txt", "src/deep/c.ts");
    }

    [Fact]
    public async Task LeavesOutTheExcludedFiles() {
        Write("a.cs");
        Write("a.g.cs");
        Write("bin/b.cs");
        Write("src/bin/c.cs");
        Write("src/d.cs");

        (await FindFilesAsync(queryExcludes: ["*.g.cs"], excludes: ["**/bin"])).Should().Equal("a.cs", "src/d.cs");
        (await FindFilesAsync(["*.cs"], ["src/"], ["bin", "a.g.cs"])).Should().Equal("a.cs");
    }

    [Fact]
    public async Task KeepsWhatALaterExcludeSettingTakesBack() {
        Write("a.log");
        Write("keep.log");
        Write("logs/keep.log");
        Write("src/keep.log");
        Write("src/keep.tmp");
        Write("#note.txt");
        string[] excludes = ["*.log", "logs/", "# a comment", "!keep.log", "*.tmp"];

        // As in .gitignore, nothing in an excluded folder can be taken back.
        (await FindFilesAsync(excludes: excludes)).Should().Equal("#note.txt", "keep.log", "src/keep.log");
        List<string> files = [];
        await foreach (var batch in CreateSearcher().ListFilesAsync(root, excludes, Token)) {
            files.AddRange(batch.Select(path => path.Replace(Path.DirectorySeparatorChar, '/')));
        }

        files.Should().BeEquivalentTo("#note.txt", "keep.log", "src/keep.log");
        (await FindFilesAsync(excludes: ["#note.txt"])).Should().Contain("#note.txt", "it's a comment");
        problems.Should().BeEmpty();
    }

    // One line, as minified files have, with far more matches than a search gives.
    [Fact(Timeout = HangTimeout)]
    public async Task StopsAtTheLimitWithinOneLine() {
        var token = TestContext.Current.CancellationToken;
        Write("a.js", String.Concat(Enumerable.Repeat("red;", 1_000_000)));

        List<SearchBatch> batches = [];
        await foreach (var batch in CreateWatchedSearcher().SearchAsync(root, new("red"), [], token)) {
            batches.Add(batch);
        }

        batches[^1].Summary.Should().Be(new SearchSummary(RipgrepSearcher.ResultLimit, 1, true));
        batches.SelectMany(batch => batch.Files).SelectMany(file => file.Matches).Select(match => match.Column)
            .Should().Equal(Enumerable.Range(0, RipgrepSearcher.ResultLimit).Select(index => (index * 4) + 1));
        IsRunning().Should().BeFalse();
        problems.Should().BeEmpty();
    }

    // It couldn't be opened, so a match in it would lead nowhere.
    [Fact]
    public async Task LeavesOutAFileTooLargeToOpen() {
        const long limit = FileLimit.MaximumMegabytes * 1024L * 1024;
        var path = Path.Combine(root, "large.txt");
        await using (var file = File.Create(path)) {
            var part = Encoding.ASCII.GetBytes("red\n" + new string('x', (1024 * 1024) - 5) + "\n");
            for (var megabyte = 0; megabyte < FileLimit.MaximumMegabytes; megabyte++) {
                await file.WriteAsync(part, Token);
                part.AsSpan(0, 3).Fill((byte)'x');
            }

            file.WriteByte((byte)'x');
        }

        (await FindFilesAsync()).Should().BeEmpty();

        await using (var file = File.OpenWrite(path)) {
            file.SetLength(limit);
        }

        (await FindFilesAsync()).Should().Equal("large.txt");
    }

    [Fact]
    public async Task IgnoresTheCaseOfNamesWhenAsked() {
        Write("Read.ME");
        Write("Src/Main.CS");

        (await FindFilesAsync(["read.*", "src/*.cs"], ignoreCase: true)).Should().Equal("Read.ME", "Src/Main.CS");
        (await FindFilesAsync(["read.*", "src/*.cs"])).Should().BeEmpty();
        (await FindFilesAsync(excludes: ["src"], ignoreCase: true)).Should().Equal("Read.ME");
    }

    // An include given to ripgrep as a glob would bring back what .gitignore hides.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NeverFindsWhatGitIgnoresInARepositoryOrNot(bool isRepository) {
        if (isRepository) {
            Directory.CreateDirectory(Path.Combine(root, ".git"));
        }

        Write(".gitignore", "*.log\n!kept.log\nout/\n");
        Write("a.log");
        Write("a.txt");
        Write("kept.log");
        Write("out/b.txt");

        (await FindFilesAsync()).Should().Equal("a.txt", "kept.log");
        (await FindFilesAsync(["*.log"])).Should().Equal("kept.log");
        (await FindFilesAsync(["a.log", "out/*.txt", "out/"])).Should().BeEmpty();
        // .gitignore's "!" doesn't include a file the search leaves out.
        (await FindFilesAsync(["*.txt"])).Should().Equal("a.txt");
    }

    [Fact]
    public async Task ReadsAnIgnoreFileWithoutGit() {
        Write(".ignore", "*.log\n");
        Write("a.log");
        Write("a.txt");

        (await FindFilesAsync(["a.*"])).Should().Equal("a.txt");
    }

    [Fact]
    public async Task SearchesHiddenFilesButNeverGits() {
        Write(".git/a.txt");
        Write(".hidden/b.txt");
        Write("sub/.git/c.txt");
        Write("sub/.d.txt");

        (await FindFilesAsync()).Should().Equal(".hidden/b.txt", "sub/.d.txt");
        (await FindFilesAsync(["*.txt", ".git/"])).Should().Equal(".hidden/b.txt", "sub/.d.txt");
    }

    [Fact(Timeout = HangTimeout)]
    public async Task StopsRipgrepWhenCanceled() {
        var token = TestContext.Current.CancellationToken;
        WriteManyMatches(files: 100, lines: 100_000);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(token);
        var isRunningAtFirst = false;

        var search = async () => {
            await foreach (var _ in CreateWatchedSearcher().SearchAsync(root, new("red"), [], source.Token)) {
                isRunningAtFirst = IsRunning();
                await source.CancelAsync();
            }
        };

        await search.Should().ThrowAsync<OperationCanceledException>();
        isRunningAtFirst.Should().BeTrue();
        IsRunning().Should().BeFalse();
        problems.Should().BeEmpty();
    }

    // ripgrep finds millions of matches, none in an included file, so only canceling ends the wait for the first batch.
    [Fact(Timeout = HangTimeout)]
    public async Task StopsRipgrepWhenCanceledBeforeAnyBatch() {
        var token = TestContext.Current.CancellationToken;
        WriteManyMatches(files: 100, lines: 100_000);
        using var source = CancellationTokenSource.CreateLinkedTokenSource(token);
        SearchQuery query = new("red") { Include = ["none/*.txt"] };

        await using var batches = CreateWatchedSearcher()
            .SearchAsync(root, query, [], source.Token)
            .GetAsyncEnumerator(source.Token);
        var next = batches.MoveNextAsync().AsTask();
        while (!IsRunning()) {
            next.IsCompleted.Should().BeFalse("the search takes far longer than its start");
            await Task.Delay(1, token);
        }

        await source.CancelAsync();

        await FluentActions.Awaiting(() => next).Should().ThrowAsync<OperationCanceledException>();
        IsRunning().Should().BeFalse();
        problems.Should().BeEmpty();
    }

    [Fact(Timeout = HangTimeout)]
    public async Task StopsRipgrepWhenTheResultsAreLeft() {
        var token = TestContext.Current.CancellationToken;
        WriteManyMatches(files: 100, lines: 100_000);
        var isRunningAtFirst = false;

        await foreach (var _ in CreateWatchedSearcher().SearchAsync(root, new("red"), [], token)) {
            isRunningAtFirst = IsRunning();
            break;
        }

        isRunningAtFirst.Should().BeTrue();
        IsRunning().Should().BeFalse();
        problems.Should().BeEmpty();
    }

    /// <summary>
    /// More paths than the first batch, the ones read ahead and the pipe hold, so ripgrep waits for the list to be read.
    /// </summary>
    private void WriteManyFiles() {
        var name = new string('n', 120);
        for (var file = 0; file < 4_000; file++) {
            File.Create(Path.Combine(root, name + file)).Dispose();
        }
    }

    [Fact(Timeout = HangTimeout)]
    public async Task ListsEveryFileInFullBatches() {
        var token = TestContext.Current.CancellationToken;
        WriteManyFiles();

        List<IReadOnlyList<string>> batches = [];
        await foreach (var batch in CreateSearcher(batchInterval: Never).ListFilesAsync(root, [], token)) {
            batches.Add(batch);
        }

        // The first one too, unlike a search's.
        batches.Should().HaveCount(4).And.OnlyContain(batch => batch.Count == RipgrepSearcher.FileBatchSize);
        batches.SelectMany(batch => batch).Distinct().Should().HaveCount(4_000);
    }

    [Theory(Timeout = HangTimeout)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StopsRipgrepWhenAListIsCanceledOrLeft(bool isCanceled) {
        var token = TestContext.Current.CancellationToken;
        WriteManyFiles();
        using var source = CancellationTokenSource.CreateLinkedTokenSource(token);
        var isRunningAtFirst = false;

        var list = async () => {
            await foreach (var _ in CreateWatchedSearcher().ListFilesAsync(root, [], source.Token)) {
                isRunningAtFirst = IsRunning();
                if (!isCanceled) {
                    break;
                }

                await source.CancelAsync();
            }
        };

        if (isCanceled) {
            await list.Should().ThrowAsync<OperationCanceledException>();
        } else {
            await list();
        }

        isRunningAtFirst.Should().BeTrue();
        IsRunning().Should().BeFalse();
        problems.Should().BeEmpty();
    }

    // An antivirus program, or the user, ended it: what was found isn't all there is.
    [Fact(Timeout = HangTimeout)]
    public async Task FailsWhenRipgrepIsEndedByAnotherProgram() {
        var token = TestContext.Current.CancellationToken;
        WriteManyMatches(files: 100, lines: 100_000);
        List<SearchBatch> batches = [];

        var search = async () => {
            await foreach (var batch in CreateWatchedSearcher().SearchAsync(root, new("red"), [], token)) {
                batches.Add(batch);
                if (batches.Count == 1) {
                    foreach (var process in Process.GetProcessesByName(processName)) {
                        using (process) {
                            process.Kill();
                        }
                    }
                }
            }
        };

        (await search.Should().ThrowAsync<IOException>()).Which.Message.Should().StartWith("ripgrep stopped with exit code ");
        batches.Should().NotBeEmpty().And.OnlyContain(batch => batch.Summary == null);
    }

    [Fact(Timeout = HangTimeout)]
    public async Task StopsAtTheLimit() {
        var token = TestContext.Current.CancellationToken;
        WriteManyMatches(files: 100, lines: 100_000);

        List<SearchBatch> batches = [];
        await foreach (var batch in CreateWatchedSearcher().SearchAsync(root, new("red"), [], token)) {
            batches.Add(batch);
        }

        batches.SelectMany(batch => batch.Files).Sum(file => file.Matches.Count)
            .Should().Be(RipgrepSearcher.ResultLimit);
        var summary = batches[^1].Summary!;
        (summary.ResultCount, summary.IsLimitReached).Should().Be((RipgrepSearcher.ResultLimit, true));
        summary.FileCount.Should().Be(batches.SelectMany(batch => batch.Files).DistinctBy(file => file.Path).Count());
        IsRunning().Should().BeFalse();
        problems.Should().BeEmpty();
    }

    [Theory]
    [InlineData("a(b", "unclosed group")]
    [InlineData("*", "repetition operator missing expression")]
    // ripgrep writes advice on its own options after this one.
    [InlineData("(?=a)", "look-around, including look-ahead and look-behind, is not supported")]
    [InlineData("a{99999999}", "compiled regex exceeds size limit of 104857600")]
    public async Task SaysWhatIsWrongWithARegularExpression(string text, string message) {
        Write("a.txt");

        (await FailAsync(new(text) { IsRegularExpression = true })).Should().Be(message);
    }

    [Fact]
    public async Task SaysWhatIsWrongWithAPattern() {
        Write("a.txt");
        const string reason = ": unclosed character class; missing ']'";

        (await FailAsync(new("red") { Include = ["src/a[b.cs"] })).Should().Be("error parsing glob 'a[b.cs'" + reason);
        (await FailAsync(new("red") { Exclude = ["a[b.cs"] })).Should().Be("error parsing glob '!a[b.cs'" + reason);
        problems.Should().BeEmpty();
    }

    [Theory]
    [InlineData("[z-a].cs")]
    [InlineData("[z-a]/b.cs")]
    [InlineData("src/[z-a]/")]
    public async Task SaysThatARangeOfAnIncludeIsInReverseOrder(string pattern) {
        Write("a.cs");

        (await FailAsync(new("red") { Include = ["*.cs", pattern] }))
            .Should().Be($"error parsing glob '{pattern}': invalid range; 'z' > 'a'");
    }

    [Fact]
    public async Task FailsWhenRipgrepOrTheFolderIsNotThere() {
        RipgrepSearcher searcher = new(Path.Combine(root, "no-rg"), ignoreCase: false, problems.Add);
        var withoutRipgrep = async () => {
            await foreach (var _ in searcher.SearchAsync(root, new("red"), [], Token)) { }
        };
        var withoutFolder = async () => {
            await foreach (var _ in CreateSearcher().SearchAsync(Path.Combine(root, "gone"), new("red"), [], Token)) { }
        };

        await withoutRipgrep.Should().ThrowAsync<IOException>();
        await withoutFolder.Should().ThrowAsync<IOException>();
    }

    // ripgrep ends with the exit code of a refused search then too.
    [Theory]
    [InlineData("red", 1)]
    [InlineData("blue", 0)]
    public async Task GoesOnWithoutAFileItCannotRead(string text, int count) {
        Assert.SkipWhen(!OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess, "Root may read every file.");
        Write("a.txt");
        Write("held.txt");
        using var held = OperatingSystem.IsWindows()
            ? File.Open(Path.Combine(root, "held.txt"), FileMode.Open, FileAccess.Read, FileShare.None)
            : null;
        if (!OperatingSystem.IsWindows()) {
            File.SetUnixFileMode(Path.Combine(root, "held.txt"), UnixFileMode.None);
        }

        var batches = await SearchAsync(new(text));

        batches[^1].Summary!.ResultCount.Should().Be(count);
        problems.Should().ContainSingle().Which.Should().Contain("held.txt");
    }

    // A pipe holds 4 KB on Windows and 64 KB on Linux: ripgrep would wait for ever if nothing read its messages.
    [Fact(Timeout = HangTimeout)]
    public async Task ReadsMoreMessagesThanAPipeHolds() {
        var token = TestContext.Current.CancellationToken;
        Assert.SkipWhen(!OperatingSystem.IsWindows() && Environment.IsPrivilegedProcess, "Root may read every file.");
        const int count = 1_500;
        List<FileStream> held = [];
        try {
            for (var index = 0; index < count; index++) {
                token.ThrowIfCancellationRequested();
                var name = $"{new string('h', 60)}{index}.txt";
                Write(name);
                var path = Path.Combine(root, name);
                if (OperatingSystem.IsWindows()) {
                    held.Add(File.Open(path, FileMode.Open, FileAccess.Read, FileShare.None));
                } else {
                    File.SetUnixFileMode(path, UnixFileMode.None);
                }
            }

            Write("a.txt");

            (await FindFilesAsync()).Should().Equal("a.txt");
            problems.Should().HaveCount(RipgrepRunner.MessageLimit);
        } finally {
            held.ForEach(file => file.Dispose());
        }
    }
}
