using AwesomeAssertions;
using Oire.Punctum.Engine.Ignoring;
using Oire.Punctum.Engine.Tests.EditorConfig;
using Oire.Punctum.Engine.Workspaces;

namespace Oire.Punctum.Engine.Tests.Ignoring;

/// <summary>
/// What a workspace's explorer hides: <c>.gitignore</c> files at every level, <c>.git/info/exclude</c>,
/// the exclude settings, negation, and a file inside a hidden folder, with git's documented examples
/// (https://git-scm.com/docs/gitignore), on real folders read through a <see cref="LocalWorkspace"/>.
/// </summary>
public sealed class IgnoreRulesTests: IDisposable {
    /// <summary>A folder of this test's own, so no other file is ever touched.</summary>
    private readonly string top = Path.Combine(
        Path.GetTempPath(),
        "Punctum.Engine.Tests",
        nameof(IgnoreRulesTests),
        Guid.NewGuid().ToString("N")
    );

    public IgnoreRulesTests() => Directory.CreateDirectory(top);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() {
        if (Directory.Exists(top)) {
            Directory.Delete(top, recursive: true);
        }
    }

    /// <summary>Writes <paramref name="text"/> to the file <paramref name="relative"/>, below the test's folder, making its folders.</summary>
    private void Write(string relative, string text = "") {
        var path = Path.Combine(top, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    /// <summary>Makes the folder <paramref name="relative"/>, below the test's folder.</summary>
    private void Folder(string relative) => Directory.CreateDirectory(Path.Combine(top, relative));

    /// <summary>The path of <paramref name="relative"/>, below the test's folder.</summary>
    private string PathOf(string relative) => Path.Combine(top, relative.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>
    /// The rules of a workspace on <paramref name="relativeRoot"/>, below the test's folder, with
    /// every folder below its root listed, as the explorer lists them while the user opens them.
    /// </summary>
    private async Task<IgnoreRules> LoadAsync(string relativeRoot = "", IEnumerable<string>? excludes = null) {
        LocalWorkspace workspace = new(PathOf(relativeRoot));
        var rules = await IgnoreRules.LoadAsync(workspace, excludes ?? [], Token);
        foreach (var folder in Directory.EnumerateDirectories(workspace.Root, "*", SearchOption.AllDirectories)) {
            await rules.LoadFolderAsync(folder, Token);
        }

        return rules;
    }

    [Fact]
    public async Task FollowsGitsExampleOfInfoExcludeAndANestedGitIgnore() {
        // git's documentation: .git/info/exclude ignores objects and archives anywhere, and
        // Documentation/.gitignore ignores generated HTML except foo.html.
        Write(".git/info/exclude", "# ignore objects and archives, anywhere in the tree.\n*.[oa]\n");
        Write("Documentation/.gitignore", "# ignore generated html files,\n*.html\n# except foo.html which is maintained by hand\n!foo.html\n");

        var rules = await LoadAsync();

        rules.RepositoryRoot.Should().Be(top);
        rules.IsIgnored(PathOf("Documentation/foo.html"), isFolder: false).Should().BeFalse();
        rules.IsIgnored(PathOf("Documentation/gitignore.html"), isFolder: false).Should().BeTrue();
        rules.IsIgnored(PathOf("file.o"), isFolder: false).Should().BeTrue();
        rules.IsIgnored(PathOf("lib.a"), isFolder: false).Should().BeTrue();
        rules.IsIgnored(PathOf("src/internal.o"), isFolder: false).Should().BeTrue();
        rules.IsIgnored(PathOf("src/main.c"), isFolder: false).Should().BeFalse();
    }

    [Fact]
    public async Task LetsADeeperGitIgnoreReIncludeWhatAHigherOneIgnores() {
        // git's documentation: vmlinux* at the top, and !/vmlinux* in arch/foo/kernel.
        Folder(".git");
        Write(".gitignore", "vmlinux*\n");
        Write("arch/foo/kernel/.gitignore", "!/vmlinux*\n");

        var rules = await LoadAsync();

        rules.IsIgnored(PathOf("arch/foo/kernel/vmlinux.lds.S"), isFolder: false).Should().BeFalse();
        rules.IsIgnored(PathOf("arch/foo/vmlinux.lds.S"), isFolder: false).Should().BeTrue();
        rules.IsIgnored(PathOf("vmlinux"), isFolder: false).Should().BeTrue();
    }

    [Fact]
    public async Task ExcludesEverythingButFooBarAsGitsExampleDoes() {
        Folder(".git");
        Write(".gitignore", "/*\n!/foo\n/foo/*\n!/foo/bar\n");
        Folder("foo/bar");
        Folder("foo/baz");

        var rules = await LoadAsync();

        rules.IsIgnored(PathOf("foo"), isFolder: true).Should().BeFalse();
        rules.IsIgnored(PathOf("foo/bar"), isFolder: true).Should().BeFalse();
        rules.IsIgnored(PathOf("foo/bar/main.c"), isFolder: false).Should().BeFalse();
        rules.IsIgnored(PathOf("foo/baz"), isFolder: true).Should().BeTrue();
        rules.IsIgnored(PathOf("foo/top.txt"), isFolder: false).Should().BeTrue();
        rules.IsIgnored(PathOf("other.txt"), isFolder: false).Should().BeTrue();
    }

    [Fact]
    public async Task KeepsAFileIgnoredWhenAFolderItsInIs() {
        // "It is not possible to re-include a file if a parent directory of that file is excluded."
        Folder(".git");
        Write(".gitignore", "build/\n!build/keep.txt\n");
        Folder("build");

        var rules = await LoadAsync();

        rules.IsIgnored(PathOf("build"), isFolder: true).Should().BeTrue();
        rules.IsIgnored(PathOf("build/keep.txt"), isFolder: false).Should().BeTrue();
        rules.IsIgnored(PathOf("src/build"), isFolder: false).Should().BeFalse("build/ matches folders only");
    }

    [Fact]
    public async Task AppliesTheGitIgnoreFilesAboveTheWorkspaceUpToTheTopOfTheRepository() {
        Folder(".git");
        Write(".gitignore", "*.log\nsrc/app/generated/\n");
        Write("src/.gitignore", "app/*.tmp\n");
        Folder("src/app/generated");

        var rules = await LoadAsync("src/app");

        rules.RepositoryRoot.Should().Be(top);
        rules.IsIgnored(PathOf("src/app/debug.log"), isFolder: false).Should().BeTrue("the top's .gitignore counts");
        rules.IsIgnored(PathOf("src/app/scratch.tmp"), isFolder: false).Should().BeTrue("src's anchored pattern counts");
        rules.IsIgnored(PathOf("src/app/generated"), isFolder: true).Should().BeTrue();
        rules.IsIgnored(PathOf("src/app/main.cs"), isFolder: false).Should().BeFalse();
    }

    [Fact]
    public async Task NeverHidesTheWorkspacesOwnFolder() {
        Folder(".git");
        Write(".gitignore", "app/\n");
        Folder("app");

        var rules = await LoadAsync("app");

        rules.IsIgnored(PathOf("app"), isFolder: true).Should().BeFalse();
        rules.IsIgnored(PathOf("app/main.cs"), isFolder: false).Should().BeFalse();
    }

    [Fact]
    public async Task ReadsTheWorkspacesGitIgnoreOutsideARepository() {
        Write(".gitignore", "*.bak\n");

        var rules = await LoadAsync();

        rules.RepositoryRoot.Should().BeNull();
        rules.IsIgnored(PathOf("notes.bak"), isFolder: false).Should().BeTrue();
        rules.IsIgnored(PathOf("notes.txt"), isFolder: false).Should().BeFalse();
    }

    [Fact]
    public async Task HidesWhatTheExcludeSettingsExcludeWhateverGitIgnoreSays() {
        Folder(".git/objects");
        Write(".gitignore", "!.git\n!Thumbs.db\n");
        Folder("photos");

        var rules = await LoadAsync(excludes: ["**/.git", "**/Thumbs.db", "", "# a comment"]);

        rules.IsIgnored(PathOf(".git"), isFolder: true).Should().BeTrue();
        rules.IsIgnored(PathOf(".git/objects"), isFolder: true).Should().BeTrue();
        rules.IsIgnored(PathOf("photos/Thumbs.db"), isFolder: false).Should().BeTrue();
        rules.IsIgnored(PathOf("photos/cat.jpg"), isFolder: false).Should().BeFalse();
    }

    [Fact]
    public async Task LetsANegatedExcludeSettingKeepWhatAnEarlierOneExcludes() {
        var rules = await LoadAsync(excludes: ["*.log", "!keep.log"]);

        rules.IsIgnored(PathOf("debug.log"), isFolder: false).Should().BeTrue();
        rules.IsIgnored(PathOf("keep.log"), isFolder: false).Should().BeFalse();
    }

    [Fact]
    public async Task FiltersAFoldersListingReadingItsGitIgnoreOnce() {
        Folder(".git");
        Write("src/.gitignore", "*.generated.cs\n");
        Write("src/main.cs");
        Write("src/main.generated.cs");
        LocalWorkspace local = new(top);
        CountingWorkspace workspace = new(local);
        var rules = await IgnoreRules.LoadAsync(workspace, [], Token);
        var folder = local.Combine(top, "src");
        var entries = await local.ListAsync(folder, Token);

        var shown = await rules.FilterAsync(folder, entries, Token);
        await rules.FilterAsync(folder, entries, Token);

        shown.Select(entry => entry.Name).Should().BeEquivalentTo(".gitignore", "main.cs");
        workspace.Reads.Count(path => path.EndsWith(Path.Combine("src", ".gitignore"), StringComparison.Ordinal))
            .Should().Be(1);
    }

    [Fact]
    public async Task IgnoresCaseWhereTheWorkspaceDoes() {
        const string Rules = "*.LOG\nBuild/\n";
        MemoryWorkspace caselessWorkspace = new MemoryWorkspace { PathComparison = StringComparison.OrdinalIgnoreCase }.With("/.gitignore", Rules);
        MemoryWorkspace exactWorkspace = new MemoryWorkspace().With("/.gitignore", Rules);

        var caseless = await IgnoreRules.LoadAsync(caselessWorkspace, [], Token);
        var exact = await IgnoreRules.LoadAsync(exactWorkspace, [], Token);

        caseless.IgnoreCase.Should().BeTrue();
        caseless.IsIgnored("/debug.log", isFolder: false).Should().BeTrue();
        caseless.IsIgnored("/build", isFolder: true).Should().BeTrue();
        exact.IgnoreCase.Should().BeFalse();
        exact.IsIgnored("/debug.log", isFolder: false).Should().BeFalse();
    }

    [Fact]
    public async Task CountsAGitIgnoreThatCantBeReadAsEmpty() {
        MemoryWorkspace workspace = new MemoryWorkspace().With("/.gitignore", "*.txt\n").Unreadable("/.gitignore");

        var rules = await IgnoreRules.LoadAsync(workspace, [], Token);

        rules.IsIgnored("/notes.txt", isFolder: false).Should().BeFalse();
    }

    [Fact]
    public async Task HidesNothingOutsideTheWorkspace() {
        Write(".gitignore", "*\n");
        Folder("inner");

        var rules = await LoadAsync("inner");

        rules.IsIgnored(PathOf("outside.txt"), isFolder: false).Should().BeFalse();
    }
}
