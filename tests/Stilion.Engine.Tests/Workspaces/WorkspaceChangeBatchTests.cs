using AwesomeAssertions;
using Oire.Stilion.Engine.Workspaces;

namespace Oire.Stilion.Engine.Tests.Workspaces;

/// <summary>
/// The changes a batch of events comes to, fed as Windows' and Linux's watchers report them (each
/// sequence below is what <see cref="FileSystemWatcher"/> raised for the operation it is named after).
/// </summary>
public sealed class WorkspaceChangeBatchTests {
    private const string Folder = "/w";

    /// <summary>The name of a temporary file a save of Stilion's goes through.</summary>
    private const string OwnTemporary = ".stilion-0123456789abcdef.tmp";

    /// <summary>The name of one another program saves through.</summary>
    private const string OthersTemporary = ".other-1.tmp";

    private readonly WorkspaceChangeBatch batch = new(Folder);

    private static WorkspaceChange Created(string path) => new(WorkspaceChangeKind.Created, path);

    private static WorkspaceChange Changed(string path) => new(WorkspaceChangeKind.Changed, path);

    private static WorkspaceChange Deleted(string path) => new(WorkspaceChangeKind.Deleted, path);

    private static WorkspaceChange Renamed(string oldPath, string path) =>
        new(WorkspaceChangeKind.Renamed, path, oldPath);

    [Fact]
    public void StartsEmpty() {
        batch.HasEvents.Should().BeFalse();
        batch.Take().Should().BeEmpty();
    }

    [Fact]
    public void TellsEachKindAsItIs() {
        batch.Add(WorkspaceChangeKind.Created, "/w/new.txt");
        batch.Add(WorkspaceChangeKind.Changed, "/w/changed.txt");
        batch.Add(WorkspaceChangeKind.Deleted, "/w/gone.txt");
        batch.Add(WorkspaceChangeKind.Renamed, "/w/after.txt", "/w/before.txt");

        batch.Take().Should().Equal(
            Created("/w/new.txt"),
            Changed("/w/changed.txt"),
            Deleted("/w/gone.txt"),
            Renamed("/w/before.txt", "/w/after.txt")
        );
    }

    [Fact]
    public void DropsRepeats() {
        batch.Add(WorkspaceChangeKind.Changed, "/w/a.txt");
        batch.Add(WorkspaceChangeKind.Changed, "/w/a.txt");
        batch.Add(WorkspaceChangeKind.Changed, "/w/a.txt");

        batch.Take().Should().Equal(Changed("/w/a.txt"));
    }

    [Fact]
    public void TellsAFileCreatedAndWrittenAsCreated() {
        batch.Add(WorkspaceChangeKind.Created, "/w/a.txt");
        batch.Add(WorkspaceChangeKind.Changed, "/w/a.txt");
        batch.Add(WorkspaceChangeKind.Changed, "/w/a.txt");

        batch.Take().Should().Equal(Created("/w/a.txt"));
    }

    [Fact]
    public void LeavesOutAFileCreatedAndDeleted() {
        batch.Add(WorkspaceChangeKind.Created, "/w/a.tmp");
        batch.Add(WorkspaceChangeKind.Changed, "/w/a.tmp");
        batch.Add(WorkspaceChangeKind.Deleted, "/w/a.tmp");

        batch.HasEvents.Should().BeTrue("it heard events, even though they come to nothing");
        batch.Take().Should().BeEmpty();
    }

    [Fact]
    public void TellsAFileChangedAndDeletedAsDeleted() {
        batch.Add(WorkspaceChangeKind.Changed, "/w/a.txt");
        batch.Add(WorkspaceChangeKind.Deleted, "/w/a.txt");

        batch.Take().Should().Equal(Deleted("/w/a.txt"));
    }

    [Fact]
    public void TellsAFileDeletedAndCreatedAgainAsChanged() {
        batch.Add(WorkspaceChangeKind.Deleted, "/w/a.txt");
        batch.Add(WorkspaceChangeKind.Created, "/w/a.txt");
        batch.Add(WorkspaceChangeKind.Changed, "/w/a.txt");

        batch.Take().Should().Equal(Changed("/w/a.txt"));
    }

    [Fact]
    public void IgnoresAChangeHeardAfterTheFileWentAway() {
        batch.Add(WorkspaceChangeKind.Deleted, "/w/a.txt");
        batch.Add(WorkspaceChangeKind.Changed, "/w/a.txt");

        batch.Take().Should().Equal(Deleted("/w/a.txt"));
    }

    [Fact]
    public void TellsAFileChangedAndRenamedAsBoth() {
        batch.Add(WorkspaceChangeKind.Changed, "/w/a.txt");
        batch.Add(WorkspaceChangeKind.Renamed, "/w/b.txt", "/w/a.txt");

        batch.Take().Should().Equal(Renamed("/w/a.txt", "/w/b.txt"), Changed("/w/b.txt"));
    }

    [Fact]
    public void TellsAFileRenamedAndChangedAsBoth() {
        batch.Add(WorkspaceChangeKind.Renamed, "/w/b.txt", "/w/a.txt");
        batch.Add(WorkspaceChangeKind.Changed, "/w/b.txt");

        batch.Take().Should().Equal(Renamed("/w/a.txt", "/w/b.txt"), Changed("/w/b.txt"));
    }

    [Fact]
    public void TellsAChainOfRenamesAsOne() {
        batch.Add(WorkspaceChangeKind.Renamed, "/w/b.txt", "/w/a.txt");
        batch.Add(WorkspaceChangeKind.Renamed, "/w/c.txt", "/w/b.txt");

        // b.txt was only passed through, but a rename onto it may have replaced a file there.
        batch.Take().Should().Equal(Renamed("/w/a.txt", "/w/c.txt"), Deleted("/w/b.txt"));
    }

    [Fact]
    public void TellsAFileRenamedAndDeletedAsDeleted() {
        batch.Add(WorkspaceChangeKind.Renamed, "/w/b.txt", "/w/a.txt");
        batch.Add(WorkspaceChangeKind.Deleted, "/w/b.txt");

        batch.Take().Should().Equal(Deleted("/w/a.txt"), Deleted("/w/b.txt"));
    }

    [Fact]
    public void TellsANewFileInARenamedFilesPlaceAsCreated() {
        batch.Add(WorkspaceChangeKind.Renamed, "/w/a.bak", "/w/a.txt");
        batch.Add(WorkspaceChangeKind.Created, "/w/a.txt");

        batch.Take().Should().Equal(Renamed("/w/a.txt", "/w/a.bak"), Created("/w/a.txt"));
    }

    [Fact]
    public void TellsAFileRenamedOverAnotherAsTheRename() {
        // Linux: a rename over a file that is there says nothing of the file it replaces.
        batch.Add(WorkspaceChangeKind.Renamed, "/w/b.txt", "/w/a.txt");

        batch.Take().Should().Equal(Renamed("/w/a.txt", "/w/b.txt"));
    }

    [Fact]
    public void TellsAFileRenamedOverADeletedOneAsTheRename() {
        batch.Add(WorkspaceChangeKind.Deleted, "/w/b.txt");
        batch.Add(WorkspaceChangeKind.Renamed, "/w/b.txt", "/w/a.txt");

        batch.Take().Should().Equal(Renamed("/w/a.txt", "/w/b.txt"));
    }

    [Theory]
    [InlineData(OwnTemporary)]
    [InlineData(OthersTemporary)]
    public void TellsANewFileThroughATemporaryOneAsChanged(string temporary) {
        // A save of a new file: written to a temporary file, renamed to its name. Whether a file
        // was there before can't be told from the events.
        batch.Add(WorkspaceChangeKind.Created, $"/w/{temporary}");
        batch.Add(WorkspaceChangeKind.Changed, $"/w/{temporary}");
        batch.Add(WorkspaceChangeKind.Renamed, "/w/d.txt", $"/w/{temporary}");

        batch.Take().Should().Equal(Changed("/w/d.txt"));
    }

    [Theory]
    [InlineData(OwnTemporary)]
    [InlineData(OthersTemporary)]
    public void TellsASaveOnLinuxAsAChange(string temporary) {
        // A temporary file renamed over the original.
        batch.Add(WorkspaceChangeKind.Created, $"/w/sub/{temporary}");
        batch.Add(WorkspaceChangeKind.Changed, $"/w/sub/{temporary}");
        batch.Add(WorkspaceChangeKind.Renamed, "/w/sub/c.txt", $"/w/sub/{temporary}");

        batch.Take().Should().Equal(Changed("/w/sub/c.txt"));
    }

    [Theory]
    [InlineData(OwnTemporary)]
    [InlineData(OthersTemporary)]
    public void TellsASaveOnWindowsAsAChange(string temporary) {
        // ReplaceFile: the original renamed to a backup of ReplaceFile's own, the temporary file
        // renamed to the original's name, the backup deleted; the folder changes throughout.
        batch.Add(WorkspaceChangeKind.Changed, "/w/sub");
        batch.Add(WorkspaceChangeKind.Created, $"/w/sub/{temporary}");
        batch.Add(WorkspaceChangeKind.Changed, $"/w/sub/{temporary}");
        batch.Add(WorkspaceChangeKind.Changed, "/w/sub");
        batch.Add(WorkspaceChangeKind.Created, "/w/sub/c.txt~RF1.TMP");
        batch.Add(WorkspaceChangeKind.Changed, "/w/sub");
        batch.Add(WorkspaceChangeKind.Deleted, "/w/sub/c.txt~RF1.TMP");
        batch.Add(WorkspaceChangeKind.Renamed, "/w/sub/c.txt~RF1.TMP", "/w/sub/c.txt");
        batch.Add(WorkspaceChangeKind.Changed, "/w/sub");
        batch.Add(WorkspaceChangeKind.Renamed, "/w/sub/c.txt", $"/w/sub/{temporary}");
        batch.Add(WorkspaceChangeKind.Changed, "/w/sub");
        batch.Add(WorkspaceChangeKind.Deleted, "/w/sub/c.txt~RF1.TMP");
        batch.Add(WorkspaceChangeKind.Changed, "/w/sub");

        batch.Take().Should().Equal(Changed("/w/sub"), Changed("/w/sub/c.txt"));
    }

    [Fact]
    public void NeverShowsStilionsTemporaryFileWhenASaveSpansTwoBatches() {
        // Writing it through to a slow disk takes longer than a batch waits.
        batch.Add(WorkspaceChangeKind.Created, $"/w/{OwnTemporary}");
        batch.Add(WorkspaceChangeKind.Changed, $"/w/{OwnTemporary}");
        batch.HasEvents.Should().BeFalse("nothing is told of the app's own temporary file");
        batch.Take().Should().BeEmpty();

        batch.Add(WorkspaceChangeKind.Changed, $"/w/{OwnTemporary}");
        batch.Add(WorkspaceChangeKind.Renamed, "/w/a.txt", $"/w/{OwnTemporary}");

        batch.Take().Should().Equal(Changed("/w/a.txt"));
    }

    [Fact]
    public void TellsNothingOfAFailedSaveThatSpansTwoBatches() {
        batch.Add(WorkspaceChangeKind.Created, $"/w/{OwnTemporary}");
        batch.Take();

        batch.Add(WorkspaceChangeKind.Deleted, $"/w/{OwnTemporary}");

        batch.Take().Should().BeEmpty();
    }

    [Fact]
    public void TellsAFileRenamedToStilionsTemporaryNameAsDeleted() {
        batch.Add(WorkspaceChangeKind.Renamed, $"/w/{OwnTemporary}", "/w/a.txt");

        batch.Take().Should().Equal(Deleted("/w/a.txt"));
    }

    [Theory]
    [InlineData(".stilion-0123456789abcde.tmp")]
    [InlineData(".stilion-0123456789abcdeg.tmp")]
    [InlineData(".stilion-0123456789abcdef.txt")]
    [InlineData("a.stilion-0123456789abcdef.tmp")]
    public void ShowsAFileWhoseNameOnlyLooksLikeStilionsTemporaryOne(string name) {
        batch.Add(WorkspaceChangeKind.Created, $"/w/{name}");

        batch.Take().Should().Equal(Created($"/w/{name}"));
    }

    [Fact]
    public void TellsARenamedFolderAsARename() {
        batch.Add(WorkspaceChangeKind.Renamed, "/w/sub2", "/w/sub");

        batch.Take().Should().Equal(Renamed("/w/sub", "/w/sub2"));
    }

    [Fact]
    public void TellsARenameOfLetterCaseAlone() {
        batch.Add(WorkspaceChangeKind.Renamed, "/w/README.md", "/w/readme.md");

        batch.Take().Should().Equal(Renamed("/w/readme.md", "/w/README.md"));
    }

    [Fact]
    public void TellsARescanAloneWhateverElseItHeard() {
        batch.Add(WorkspaceChangeKind.Created, "/w/a.txt");
        batch.Rescan();
        batch.Add(WorkspaceChangeKind.Deleted, "/w/b.txt");

        batch.Take().Should().Equal(new WorkspaceChange(WorkspaceChangeKind.Rescan, Folder));
    }

    [Fact]
    public void BeginsAgainEmptyAfterTaking() {
        batch.Add(WorkspaceChangeKind.Created, "/w/a.txt");
        batch.Rescan();
        batch.Take();

        batch.HasEvents.Should().BeFalse();
        batch.Add(WorkspaceChangeKind.Changed, "/w/a.txt");

        batch.Take().Should().Equal(
            [Changed("/w/a.txt")],
            "the file created in the last batch was there when this one began"
        );
    }

    [Fact]
    public void RefusesARenameWithoutItsOldPath() =>
        FluentActions.Invoking(() => batch.Add(WorkspaceChangeKind.Renamed, "/w/b.txt"))
            .Should().Throw<ArgumentException>();

    [Fact]
    public void RefusesARescanAsAnEvent() =>
        FluentActions.Invoking(() => batch.Add(WorkspaceChangeKind.Rescan, Folder))
            .Should().Throw<ArgumentOutOfRangeException>();
}
