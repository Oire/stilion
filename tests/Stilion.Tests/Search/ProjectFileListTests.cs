using AwesomeAssertions;
using Oire.Stilion.Engine.Search;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Search;
using Oire.Stilion.Tests.Documents;

namespace Oire.Stilion.Tests.Search;

/// <summary>
/// The open folder's files for Quick Open: that they're the ones a search finds, when ripgrep lists them again, what is
/// there meanwhile, and that nothing of another folder, or of the excludes before, stays.
/// </summary>
public sealed class ProjectFileListTests: IDisposable {
    private readonly string root = Directory.CreateTempSubdirectory("stilion-files-").FullName;
    private IReadOnlyList<string> excludes = ["**/skipped"];

    public void Dispose() => Directory.Delete(root, recursive: true);

    private void Write(string path, string text = "x\n") {
        var full = Path.Combine(root, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, text);
    }

    private static IEnumerable<string> PathsOf(ProjectFileList list) => list.Files.Select(static file => file.SearchedText);

    /// <summary>Runs <paramref name="body"/> with the list of a folder whose listings the test gives, and the timer of its changes.</summary>
    private Task WithList(Func<ProjectFileList, SearchedWorkspace, ManualDelayTimer, Task> body) => Gui.Run(async () => {
        ManualDelayTimer timer = new();
        using ProjectFileList list = new(() => excludes) { SettleTimer = timer };
        SearchedWorkspace workspace = new(root) { GivesLists = true };
        list.Follow(workspace);
        await body(list, workspace, timer);
    });

    private static async Task<FileListRun> WaitForRun(SearchedWorkspace workspace, int count) {
        await Gui.WaitUntil(() => workspace.Lists.Count == count);
        return workspace.Lists[^1];
    }

    private static Task WaitForEnd(ProjectFileList list) => Gui.WaitUntil(() => !list.IsListing);

    [Fact]
    public Task ListsTheFilesASearchFinds() => Gui.Run(async () => {
        new RipgrepLocator().Locate().Path.Should().NotBeNull("this test needs ripgrep: run ./scripts/Get-Ripgrep.ps1 once");
        Write(".git/config");
        Write(".gitignore", "*.log\nobj/\n");
        Write("b.cs", "red");
        Write("src/Ui/a.cs", "red");
        Write("src/.hidden", "red");
        Write("a.log", "red");
        Write("src/obj/c.cs", "red");
        Write("skipped/d.cs", "red");
        LocalWorkspace workspace = new(root);
        using ProjectFileList list = new(() => excludes);
        list.Follow(workspace);

        list.IsListing.Should().BeFalse("nothing asked for the files yet");
        list.Use();
        list.IsListing.Should().BeTrue();
        await WaitForEnd(list);

        list.Error.Should().BeNull();
        PathsOf(list).Should().Equal(".gitignore", "b.cs", @"src\.hidden", @"src\Ui\a.cs");
        List<string> searched = [];
        await foreach (var batch in workspace.SearchAsync(new SearchQuery("red"), excludes, CancellationToken.None)) {
            searched.AddRange(batch.Files.Select(static file => file.Path));
        }

        PathsOf(list).Except([".gitignore"]).Should().BeEquivalentTo(searched);
        var last = list.Files[^1];
        (last.Text, last.Detail).Should().Be(("a.cs", @"src\Ui"));
        list.Files[1].Detail.Should().BeNull("it's in the folder itself");
    });

    [Fact]
    public Task ShowsWhatItHasWhileTheFilesAreListed() => WithList(async (list, workspace, _) => {
        var changes = 0;
        list.Changed += (_, _) => changes++;
        list.Use();
        var run = await WaitForRun(workspace, 1);
        run.Excludes.Should().Equal(excludes);

        run.Find("z.cs", "b.cs");
        await Gui.WaitUntil(() => list.Files.Count == 2);
        list.IsListing.Should().BeTrue();
        PathsOf(list).Should().Equal(["z.cs", "b.cs"], "as they came");

        run.End("C.cs");
        await WaitForEnd(list);
        PathsOf(list).Should().Equal("b.cs", "C.cs", "z.cs");
        changes.Should().Be(2);
    });

    [Fact]
    public Task KeepsTheOldListUntilTheNewOneIsWhole() => WithList(async (list, workspace, _) => {
        list.Use();
        (await WaitForRun(workspace, 1)).End("a.cs", "b.cs");
        await WaitForEnd(list);
        list.Release();
        var before = list.Files;

        list.Use();
        var run = await WaitForRun(workspace, 2);
        run.Find("b.cs");
        await Task.Delay(100);
        list.Files.Should().BeSameAs(before);

        run.End("c.cs");
        await WaitForEnd(list);
        PathsOf(list).Should().Equal("b.cs", "c.cs");

        list.Release();
        before = list.Files;
        list.Use();
        (await WaitForRun(workspace, 3)).End("c.cs", "b.cs");
        await WaitForEnd(list);
        list.Files.Should().BeSameAs(before, "nothing changed");
    });

    [Fact]
    public Task ListsTheFilesAgainOnceAfterABurstOfChanges() => WithList(async (list, workspace, timer) => {
        list.NoteChanges(workspace);
        timer.IsRunning.Should().BeFalse("nobody uses the list");
        list.Use();
        (await WaitForRun(workspace, 1)).End("a.cs");
        await WaitForEnd(list);

        list.NoteChanges(workspace);
        list.NoteChanges(workspace);
        timer.Starts.Should().Be(1, "changes that never end mustn't put it off for ever");
        timer.LastDelay.Should().Be(ProjectFileList.SettleDelay);
        workspace.Lists.Should().HaveCount(1);
        timer.Fire();
        var run = await WaitForRun(workspace, 2);

        // It may have passed these already.
        list.NoteChanges(workspace);
        timer.Fire();
        await Task.Delay(50);
        workspace.Lists.Should().HaveCount(2);
        run.IsCanceled.Should().BeFalse();
        run.End("a.cs", "b.cs");
        (await WaitForRun(workspace, 3)).End("a.cs", "b.cs", "c.cs");
        await WaitForEnd(list);
        PathsOf(list).Should().Equal("a.cs", "b.cs", "c.cs");

        list.NoteChanges(new LocalWorkspace(root));
        timer.IsRunning.Should().BeFalse("it's another folder's");
        list.NoteChanges(workspace);
        list.Release();
        timer.IsRunning.Should().BeFalse("the files are listed again as Quick Open next opens");
    });

    [Fact]
    public Task AnotherFolderEmptiesTheList() => WithList(async (list, workspace, _) => {
        list.Use();
        (await WaitForRun(workspace, 1)).End("a.cs");
        await WaitForEnd(list);
        list.Use();
        var run = await WaitForRun(workspace, 2);
        SearchedWorkspace other = new(Path.GetTempPath()) { GivesLists = true };

        list.Follow(other);

        list.Workspace.Should().BeSameAs(other);
        list.Files.Should().BeEmpty();
        run.IsCanceled.Should().BeTrue();
        run.End("late.cs");
        (await WaitForRun(other, 1)).End("other.cs");
        await WaitForEnd(list);
        PathsOf(list).Should().Equal("other.cs");

        list.Follow(null);
        list.Files.Should().BeEmpty();
        list.IsListing.Should().BeFalse();
    });

    [Fact]
    public Task OtherExcludesEmptyTheListAndListAgain() => WithList(async (list, workspace, _) => {
        list.ApplyExcludes();
        list.Use();
        (await WaitForRun(workspace, 1)).End("a.cs", @"bin\b.cs");
        await WaitForEnd(list);

        list.ApplyExcludes();
        list.Files.Should().HaveCount(2, "they're the same");
        excludes = ["**/bin"];
        list.ApplyExcludes();
        list.Files.Should().BeEmpty("one of them may be hidden now");
        var run = await WaitForRun(workspace, 2);
        run.Excludes.Should().Equal("**/bin");
        run.End("a.cs");
        await WaitForEnd(list);
        PathsOf(list).Should().Equal("a.cs");

        list.Release();
        excludes = [];
        list.ApplyExcludes();
        list.IsListing.Should().BeFalse("nobody uses it");
        list.Files.Should().BeEmpty();
    });

    [Fact]
    public Task AFailureKeepsWhatThereWas() => WithList(async (list, workspace, _) => {
        list.Use();
        (await WaitForRun(workspace, 1)).End("a.cs");
        await WaitForEnd(list);

        list.Use();
        (await WaitForRun(workspace, 2)).Fail(new WorkspaceException(WorkspaceError.ToolMissing, root, "No ripgrep in this test."));
        await WaitForEnd(list);
        list.Error.Should().Be(WorkspaceError.ToolMissing);
        PathsOf(list).Should().Equal("a.cs");

        list.Use();
        (await WaitForRun(workspace, 3)).End("a.cs");
        await WaitForEnd(list);
        list.Error.Should().BeNull();
    });

    // The window closed under the dialog, and WxKit's timer refuses every call by now.
    [Fact]
    public Task ReleasingItOnceDisposedDoesNothing() => Gui.Run(() => {
        ProjectFileList list = new(() => excludes);
        list.Use();
        list.Dispose();

        list.Release();

        list.IsListing.Should().BeFalse();
    });

    [Fact]
    public Task DisposingStopsTheListing() => WithList(async (list, workspace, timer) => {
        list.Use();
        var run = await WaitForRun(workspace, 1);

        list.Dispose();

        run.IsCanceled.Should().BeTrue();
        list.IsListing.Should().BeFalse();
        timer.IsDisposed.Should().BeTrue();
    });
}
