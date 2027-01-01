using AwesomeAssertions;
using Oire.Stilion.Engine.Ignoring;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Tests.Search;
using Oire.Stilion.Engine.Workspaces;

namespace Oire.Stilion.Engine.Tests.Workspaces;

/// <summary>Searches and lists of a temporary folder through the workspace, with the pinned ripgrep.</summary>
public sealed class LocalWorkspaceSearchTests: IDisposable {
    /// <summary>The workspace's folder, of this test's own, inside no git repository.</summary>
    private readonly string root = Directory.CreateTempSubdirectory("stilion-workspace-").FullName;

    /// <summary>What the workspace told for the log.</summary>
    private readonly List<string> problems = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() {
        if (Directory.Exists(root)) {
            Directory.Delete(root, recursive: true);
        }
    }

    private void Write(string path, string content = "red\n") {
        var fullPath = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, content);
    }

    /// <summary>
    /// A workspace whose ripgrep is at the path <paramref name="findRipgrep"/> gives, or nowhere: it's looked for only
    /// there and beside a program in a folder that has none.
    /// </summary>
    private LocalWorkspace CreateWorkspace(Func<string?> findRipgrep, string? folder = null) {
        RipgrepLocator locator = new(
            downloadedFolder: null,
            Path.Combine(root, "program"),
            name => name == RipgrepLocator.PathVariable ? findRipgrep() : null
        );
        return new(folder ?? root, recycleBin: null, locator, problem => {
            lock (problems) {
                problems.Add(problem);
            }
        });
    }

    private LocalWorkspace CreateWorkspace(string? folder = null) => CreateWorkspace(() => TestRipgrep.Path, folder);

    private static async Task<List<SearchBatch>> SearchAsync(
        LocalWorkspace workspace,
        SearchQuery query,
        params string[] excludes
    ) {
        List<SearchBatch> batches = [];
        await foreach (var batch in workspace.SearchAsync(query, excludes, Token)) {
            batches.Add(batch);
        }

        return batches;
    }

    /// <summary>The files a search for "red" finds, in alphabetical order.</summary>
    private static async Task<string[]> FindAsync(LocalWorkspace workspace, params string[] excludes) => [
        .. (await SearchAsync(workspace, new("red"), excludes))
            .SelectMany(batch => batch.Files)
            .Select(file => file.Path)
            .Order(StringComparer.Ordinal),
    ];

    /// <summary>The workspace's files, in alphabetical order.</summary>
    private static async Task<string[]> ListAsync(LocalWorkspace workspace, params string[] excludes) {
        List<string> files = [];
        await foreach (var batch in workspace.ListFilesAsync(excludes, Token)) {
            batch.Should().NotBeEmpty();
            files.AddRange(batch);
        }

        return [.. files.Order(StringComparer.Ordinal)];
    }

    /// <summary>What a search and a list both fail with, for the same reason.</summary>
    private static async Task<WorkspaceException> FailAsync(LocalWorkspace workspace) {
        var search = () => SearchAsync(workspace, new("red"));
        var list = () => ListAsync(workspace);

        var searchError = (await search.Should().ThrowAsync<WorkspaceException>()).Which;
        var listError = (await list.Should().ThrowAsync<WorkspaceException>()).Which;
        listError.Error.Should().Be(searchError.Error);
        listError.Path.Should().Be(searchError.Path).And.Be(workspace.Root);
        return searchError;
    }

    [Fact]
    public async Task GivesTheMatchesWithTheSummaryLast() {
        Write("a.txt", "one\nred red\n");
        Write("src/b.txt");

        var batches = await SearchAsync(CreateWorkspace(), new("red"));

        batches.SelectMany(batch => batch.Files).SelectMany(file => file.Matches).Should().BeEquivalentTo([
            new SearchMatch("a.txt", 2, 1, 3, "red red"),
            new SearchMatch("a.txt", 2, 5, 3, "red red"),
            new SearchMatch(Path.Combine("src", "b.txt"), 1, 1, 3, "red"),
        ]);
        batches[..^1].Should().OnlyContain(batch => batch.Summary == null);
        batches[^1].Summary.Should().Be(new SearchSummary(3, 2, false));
        problems.Should().BeEmpty();
    }

    /// <summary>The files the explorer would show with every folder open, by their paths in the workspace.</summary>
    private static async Task<string[]> ExploreAsync(LocalWorkspace workspace) {
        var rules = await IgnoreRules.LoadAsync(workspace, [".git"], Token);
        List<string> files = [];
        Queue<string> folders = new([workspace.Root]);
        while (folders.TryDequeue(out var folder)) {
            foreach (var entry in await rules.FilterAsync(folder, await workspace.ListAsync(folder, Token), Token)) {
                if (IgnoreRules.IsFolder(entry.Kind)) {
                    folders.Enqueue(entry.Path);
                } else {
                    files.Add(workspace.GetRelativePath(entry.Path));
                }
            }
        }

        return [.. files.Order(StringComparer.Ordinal)];
    }

    // The folder opened is in another, whose .gitignore counts only up to the top of a repository. ripgrep by itself would
    // leave out .gitignore outside one, or take those of every folder above.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("project")]
    [InlineData("project/app")]
    public async Task SearchesAndListsWhatTheExplorerShows(string? repository) {
        if (repository is not null) {
            Write(Path.Combine(repository, ".git", "config"));
        }

        Write(".gitignore", "above.txt\n");
        Write("project/.gitignore", "top.txt\n");
        Write("project/app/.gitignore", "own.txt\nout/\n# red\n");
        Write("project/app/src/.gitignore", "deep.txt\n!own.txt\n# red\n");
        foreach (var name in (string[])["above.txt", "top.txt", "own.txt", "deep.txt", "kept.txt"]) {
            Write($"project/app/{name}");
            Write($"project/app/src/{name}");
            Write($"project/app/out/{name}");
        }

        var workspace = CreateWorkspace(Path.Combine(root, "project", "app"));

        var shown = await ExploreAsync(workspace);

        shown.Should().Contain("kept.txt").And.NotContain("own.txt").And.Contain(Path.Combine("src", "own.txt"));
        shown.Contains("top.txt").Should().Be(repository is null or "project/app");
        shown.Contains("above.txt").Should().Be(repository is not "");
        (await ListAsync(workspace)).Should().Equal(shown);
        (await FindAsync(workspace)).Should().Equal(shown);
    }

    [Fact]
    public async Task ListsTheFilesASearchLooksInto() {
        Write(".gitignore", "*.log\nout/\n# red\n");
        Write(".hidden/é 😀.txt");
        Write("a.log");
        Write("a.txt");
        Write("bin/b.txt");
        Write("out/c.txt");
        Write("src/bin/d.txt");
        Write("src/deep/e.txt");
        var workspace = CreateWorkspace();
        string[] all = [
            ".gitignore",
            Path.Combine(".hidden", "é 😀.txt"),
            "a.txt",
            Path.Combine("bin", "b.txt"),
            Path.Combine("src", "bin", "d.txt"),
            Path.Combine("src", "deep", "e.txt"),
        ];
        string[] kept = [".gitignore", all[1], all[5]];

        (await ListAsync(workspace)).Should().Equal(all);
        (await FindAsync(workspace)).Should().Equal(all);
        (await ListAsync(workspace, "**/bin", "/a.txt")).Should().Equal(kept);
        (await FindAsync(workspace, "**/bin", "/a.txt")).Should().Equal(kept);
        problems.Should().BeEmpty();
    }

    [Fact]
    public async Task CountsTheCaseOfNamesAsTheFileSystemDoes() {
        Write("Bin/a.txt");
        Write("b.txt");
        var workspace = CreateWorkspace();
        string[] expected = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? ["b.txt"]
            : [Path.Combine("Bin", "a.txt"), "b.txt"];

        (await ListAsync(workspace, "bin")).Should().Equal(expected);
        (await FindAsync(workspace, "bin")).Should().Equal(expected);
    }

    [Fact]
    public async Task ListsNothingInAnEmptyFolder() => (await ListAsync(CreateWorkspace())).Should().BeEmpty();

    // The explorer ignores such a pattern too, and one in the settings would stop every search.
    [Fact]
    public async Task GoesOnWithoutAnExcludeThatIsNoPattern() {
        Write("a.txt");
        Write("bin/b.txt");
        var workspace = CreateWorkspace();
        string[] excludes = ["a[b", "bin", "{a", " a[b "];

        (await FindAsync(workspace, excludes)).Should().Equal("a.txt");
        problems.Should().HaveCount(2);
        problems[0].Should().Contain("a[b");
        problems[1].Should().Contain("{a");

        (await ListAsync(workspace, excludes)).Should().Equal("a.txt");
        problems.Should().HaveCount(4);
    }

    [Fact]
    public async Task RefusesThePatternsAndExpressionsOfTheQuery() {
        Write("a.txt");
        var workspace = CreateWorkspace();
        SearchQuery[] queries = [
            new("a(b") { IsRegularExpression = true },
            new("red") { Include = ["a[b"] },
            new("red") { Include = ["!a[b"] },
            new("red") { Exclude = ["a[b"] },
        ];

        foreach (var query in queries) {
            // The same pattern in the settings, which is ignored, doesn't hide the mistake.
            var search = () => SearchAsync(workspace, query, "a[b");
            await search.Should().ThrowAsync<SearchException>();
        }
    }

    [Fact]
    public async Task SaysThatRipgrepIsMissingAndWhereItLooked() {
        var missing = Path.Combine(root, "missing", "rg");

        var error = await FailAsync(CreateWorkspace(() => missing));

        error.Error.Should().Be(WorkspaceError.ToolMissing);
        error.Message.Should().Contain(missing).And.Contain(Path.Combine(root, "program"));
    }

    [Fact]
    public async Task FindsRipgrepOnceItIsThere() {
        Write("a.txt");
        string? path = null;
        // Looked for again at each search: the user may have downloaded it since.
        var workspace = CreateWorkspace(() => path);
        (await FailAsync(workspace)).Error.Should().Be(WorkspaceError.ToolMissing);

        path = TestRipgrep.Path;

        (await FindAsync(workspace)).Should().Equal("a.txt");
    }

    [Fact]
    public async Task FailsWhenTheFolderIsNotThereOrIsAFile() {
        Write("a.txt");

        (await FailAsync(CreateWorkspace(Path.Combine(root, "gone")))).Error.Should().Be(WorkspaceError.NotFound);
        (await FailAsync(CreateWorkspace(Path.Combine(root, "a.txt")))).Error.Should().Be(WorkspaceError.Other);
    }

    [Fact]
    public async Task FailsWhenTheFolderGoesAsTheSearchStarts() {
        var folder = Path.Combine(root, "project");
        var workspace = CreateWorkspace(
            () => {
                Directory.Delete(folder);
                return TestRipgrep.Path;
            },
            folder
        );
        Directory.CreateDirectory(folder);
        var search = () => SearchAsync(workspace, new("red"));
        var list = () => ListAsync(workspace);

        (await search.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.NotFound);
        Directory.CreateDirectory(folder);
        (await list.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.NotFound);
    }

    [Fact]
    public async Task FailsInAFolderTheUserMayNotRead() {
        Write("project/a.txt");
        var folder = Path.Combine(root, "project");
        using UnreadableFolder unreadable = new(folder);

        (await FailAsync(CreateWorkspace(folder))).Error.Should().Be(WorkspaceError.AccessDenied);
    }

    [Fact]
    public async Task GoesOnWithoutAFolderTheUserMayNotRead() {
        Write("locked/a.txt");
        var workspace = CreateWorkspace();
        using UnreadableFolder unreadable = new(Path.Combine(root, "locked"));

        // With nothing else there, ripgrep ends as when it refuses its arguments.
        (await ListAsync(workspace)).Should().BeEmpty();
        Write("b.txt");
        (await ListAsync(workspace)).Should().Equal("b.txt");
        (await FindAsync(workspace)).Should().Equal("b.txt");

        problems.Should().HaveCount(3).And.OnlyContain(problem => problem.Contains("locked"));
    }

    [Fact]
    public async Task FailsWhenRipgrepDoesNotStart() {
        Write("rg.txt", "not a program");

        (await FailAsync(CreateWorkspace(() => Path.Combine(root, "rg.txt")))).Error.Should().Be(WorkspaceError.Other);
    }

    // It ends with 1, as a search that found nothing does, but without ripgrep's summary: nothing was searched.
    [Fact]
    public async Task FailsWhenRipgrepEndsWithoutItsSummary() {
        Write("a.txt");
        var program = OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "whoami.exe") : "/bin/false";
        var search = () => SearchAsync(CreateWorkspace(() => program), new("red"));

        var error = (await search.Should().ThrowAsync<WorkspaceException>()).Which;

        error.Error.Should().Be(WorkspaceError.Other);
        error.InnerException!.Message.Should().StartWith("ripgrep stopped with exit code 1");
    }

    // As with a ripgrep of another version, which may not know an option: the user has nothing to correct in a list.
    [Fact]
    public async Task FailsToListWhenRipgrepRefusesItsArguments() {
        var program = OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "find.exe") : "/bin/ls";
        var list = () => ListAsync(CreateWorkspace(() => program));

        (await list.Should().ThrowAsync<WorkspaceException>()).Which.Error.Should().Be(WorkspaceError.Other);
    }

    [Fact]
    public async Task IsCanceledBeforeItStarts() {
        using CancellationTokenSource source = new();
        await source.CancelAsync();
        var workspace = CreateWorkspace();
        var search = async () => {
            await foreach (var _ in workspace.SearchAsync(new("red"), [], source.Token)) { }
        };
        var list = async () => {
            await foreach (var _ in workspace.ListFilesAsync([], source.Token)) { }
        };

        await search.Should().ThrowAsync<OperationCanceledException>();
        await list.Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public void RefusesAnEmptyQueryAtOnce() {
        var search = () => CreateWorkspace().SearchAsync(new(""), [], Token);

        search.Should().Throw<ArgumentException>();
    }
}
