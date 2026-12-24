using AwesomeAssertions;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Search;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Documents;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils.Constants;
using WxKit;

namespace Oire.Stilion.Tests.Ui.Dialogs;

/// <summary>
/// Quick Open's dialog: its names for screen readers, what it lists for a name and a place, what it says while the files
/// are still being listed, and what it gives. What it's given to list, and what opens, is <see cref="Tests.Search.QuickOpenControllerTests"/>'.
/// </summary>
public sealed class QuickOpenDialogTests {
    private const string SoFar = "No matches so far. Stilion is still listing the files.";

    private static readonly LocalWorkspace Project = new(@"C:\project");

    private static readonly QuickOpenFile Outside = new(null, @"D:\notes\todo.txt");

    private static readonly IReadOnlyList<FilterListItem> Files = [
        new("todo.txt", @"D:\notes", Outside) { SearchedText = Outside.Path },
        ProjectFileList.ItemOf(Project, @"src\Main.cs"),
        ProjectFileList.ItemOf(Project, "readme.md"),
    ];

    private static Task WithDialog(
        Action<QuickOpenDialog, CapturingAnnouncer, ManualDelayTimer> body,
        bool isListing = false,
        string? currentName = "Current.cs"
    ) => Gui.Run(() => {
        Frame frame = new(null, nameof(QuickOpenDialogTests));
        try {
            frame.ShowWithoutActivating();
            CapturingAnnouncer announcer = new();
            ManualDelayTimer timer = new();
            using QuickOpenDialog dialog = new(frame, Project, Files, isListing, currentName, announcer) { ResultTimer = timer };
            dialog.ShowWithoutActivating();
            dialog.Filter.SetFocus();
            body(dialog, announcer, timer);
        } finally {
            frame.Destroy();
        }
    });

    [Fact]
    public Task NamesItsControlsAfterTheirLabels() => WithDialog(static (dialog, announcer, _) => {
        AccessibilityInfo.Of(dialog).Name.Should().Be("Go to File");
        MsaaReader.Read(dialog.Filter.NativeHandle, ObjectId.Client).Name.Should().Be("File name:");
        var list = MsaaReader.Read(dialog.List.NativeHandle, ObjectId.Client);
        list.Name.Should().Be("Files");
        list.Role.Should().Be(MsaaReader.RoleList);
        dialog.List.Items.Should().Equal(@"todo.txt, D:\notes", @"Main.cs, src", "readme.md");
        announcer.Messages.Should().BeEmpty();
    });

    // Down leaves the focus in the box, and Tab takes it into the empty list.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task GoingToAListThatIsStillEmptySaysThatFilesAreComing(bool isDown) => WithDialog((dialog, announcer, _) => {
        dialog.Filter.Value = "later";

        if (isDown) {
            KeyPresser.PressKey(dialog.Filter.NativeHandle, KeyPresser.DownArrow);
        } else {
            dialog.List.SetFocus();
        }

        announcer.Messages.Should().Equal(SoFar);
        dialog.ShowFiles([.. Files, ProjectFileList.ItemOf(Project, "later.cs")], isListing: false);
        dialog.Rows.Should().ContainSingle();
        // In the list, the screen reader reads the file.
        announcer.Messages.Should().Equal(isDown ? [SoFar, "1 match."] : [SoFar]);
    }, isListing: true);

    [Theory]
    [InlineData("main", null, null)]
    [InlineData("main:", null, null)]
    [InlineData("main:12", 12, null)]
    [InlineData("main:12:", 12, null)]
    [InlineData("main:12:5", 12, 5)]
    [InlineData("src/main:12", 12, null)]
    public Task TheNameFindsTheFileWhateverPlaceFollowsIt(string typed, int? line, int? column) => WithDialog((dialog, _, _) => {
        dialog.Filter.Value = typed;

        dialog.Rows.Should().Equal(Files[1]);
        dialog.Chosen.Should().Be(new QuickOpenChoice(new QuickOpenFile(Project, @"C:\project\src\Main.cs"), line, column));
    });

    [Fact]
    public Task GivesAFileOutsideTheFolderAsItWasGiven() => WithDialog(static (dialog, _, _) => {
        dialog.Chosen.Should().Be(new QuickOpenChoice(Outside, null, null));
        dialog.Filter.Value = @"D:\notes\todo.txt:3";
        dialog.Chosen.Should().Be(new QuickOpenChoice(Outside, 3, null));
    });

    [Fact]
    public Task AColonAloneListsEveryFile() => WithDialog(static (dialog, _, _) => {
        dialog.Filter.Value = ":";
        dialog.Rows.Should().Equal(Files);
    });

    [Fact]
    public Task ALineAloneIsTheCurrentFiles() => WithDialog(static (dialog, announcer, timer) => {
        dialog.Filter.Value = ":5";
        timer.Fire();

        dialog.List.Items.Should().Equal("Current.cs:5");
        announcer.Messages.Should().Equal("Line 5 of Current.cs.");
        dialog.Chosen.Should().Be(new QuickOpenChoice(null, 5, null));

        dialog.Filter.Value = ":5:2";
        dialog.List.Items.Should().Equal("Current.cs:5:2");
        QuickOpenChoice? told = null;
        dialog.ItemChosen += (_, _) => told = dialog.Chosen;
        ButtonClicker.Click(dialog, dialog.OkButton);

        told.Should().Be(new QuickOpenChoice(null, 5, 2));
        dialog.IsShown.Should().BeFalse();
    });

    [Fact]
    public Task ALineAloneWithNoFileOpenSaysSo() => WithDialog(static (dialog, announcer, timer) => {
        dialog.Filter.Value = ":5";
        timer.Fire();
        dialog.List.Items.Should().BeEmpty();
        ButtonClicker.Click(dialog, dialog.OkButton);

        dialog.IsShown.Should().BeTrue();
        announcer.Messages.Should().Equal("No file is open.", "No file is open.");
        dialog.Chosen.Should().BeNull();
    }, currentName: null);

    [Fact]
    public Task SaysTheNumberOnceMoreWhenTheFilesAreAllThere() => WithDialog(static (dialog, announcer, timer) => {
        dialog.Filter.Value = "new";
        timer.Fire();
        dialog.ShowFiles([.. Files, ProjectFileList.ItemOf(Project, "new1.cs")], isListing: true);
        announcer.Messages.Should().Equal(SoFar);

        IReadOnlyList<FilterListItem> all = [
            .. Files, ProjectFileList.ItemOf(Project, "new1.cs"), ProjectFileList.ItemOf(Project, "new2.cs"),
        ];
        dialog.ShowFiles(all, isListing: false);
        dialog.ShowFiles(all, isListing: false);

        announcer.Messages.Should().Equal(SoFar, "2 matches.");
    }, isListing: true);

    [Fact]
    public Task SaysNothingMoreWhenTheNumberIsTheSameOrTheUserReadsTheList() => WithDialog(static (dialog, announcer, timer) => {
        dialog.Filter.Value = "main";
        timer.Fire();
        dialog.ShowFiles([.. Files, ProjectFileList.ItemOf(Project, "z")], isListing: false);
        announcer.Messages.Should().Equal("1 match.");

        dialog.ShowFiles(Files, isListing: true);
        dialog.Filter.Value = "m";
        timer.Fire();
        announcer.Clear();
        dialog.List.SetFocus();
        dialog.ShowFiles([.. Files, ProjectFileList.ItemOf(Project, "m.cs")], isListing: false);
        announcer.Messages.Should().BeEmpty("it would cut in");
    }, isListing: true);
}
