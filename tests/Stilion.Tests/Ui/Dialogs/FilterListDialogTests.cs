using AwesomeAssertions;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Documents;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils.Constants;
using WxKit;

namespace Oire.Stilion.Tests.Ui.Dialogs;

/// <summary>
/// The filter-and-list dialog: what it lists and selects as the user types and as items come, how the keys go between
/// the box and the list, its names for screen readers, what it says, and OK, Enter and Escape.
/// </summary>
public sealed class FilterListDialogTests {
    private const string Title = "Go to File";

    private static readonly FilterListLabels Labels = new(Title, "&File name:", "F&iles:", "Files");

    /// <summary>How long a key may take to close the dialog before its test fails, well within <see cref="Gui.Timeout"/>.</summary>
    private static readonly TimeSpan DialogTimeout = TimeSpan.FromSeconds(5);

    private static readonly IReadOnlyList<FilterListItem> Files = [
        File("src/Ui/MainWindow.cs"), File("src/domain.cs"), File("main/readme.md"), File("notes.txt"), File("קובץ.txt"),
    ];

    /// <summary>An item for a file, as Quick Open's.</summary>
    private static FilterListItem File(string path) {
        var name = path[(path.LastIndexOf('/') + 1)..];
        var folder = path.Length == name.Length ? null : path[..^(name.Length + 1)];
        return new FilterListItem(name, folder, path) { SearchedText = path };
    }

    /// <summary>More files than are filtered at once, "file00000.cs" and on, in the folder "many".</summary>
    private static List<FilterListItem> ManyFiles(int count, string folder = "many") =>
        [.. Enumerable.Range(0, count).Select(index => File($"{folder}/file{index:D5}.cs"))];

    /// <summary>
    /// Shows the dialog over a frame, without waiting, with <paramref name="items"/>, runs <paramref name="body"/>, and
    /// destroys both. The number of matches is said only when the test fires the dialog's timer.
    /// </summary>
    private static Task WithDialog(
        IReadOnlyList<FilterListItem> items,
        Func<FilterListDialog, CapturingAnnouncer, ManualDelayTimer, Task> body
    ) => Gui.Run(async () => {
        // Shown, so destroying the dialog hides it at once.
        Frame frame = new(null, nameof(FilterListDialogTests));
        try {
            frame.ShowWithoutActivating();
            CapturingAnnouncer announcer = new();
            ManualDelayTimer timer = new();
            using FilterListDialog dialog = new(frame, Labels, items, announcer) { ResultTimer = timer };
            dialog.ShowWithoutActivating();
            dialog.Filter.SetFocus();
            await body(dialog, announcer, timer);
        } finally {
            frame.Destroy();
        }
    });

    private static Task WithDialog(Action<FilterListDialog, CapturingAnnouncer, ManualDelayTimer> body) =>
        WithDialog(Files, (dialog, announcer, timer) => {
            body(dialog, announcer, timer);
            return Task.CompletedTask;
        });

    private static void PressDown(Window control) => KeyPresser.PressKey(control.NativeHandle, KeyPresser.DownArrow);

    /// <summary>Goes into the list, then down to the item at <paramref name="index"/>, with the user's own keys.</summary>
    private static void GoTo(FilterListDialog dialog, int index) {
        PressDown(dialog.Filter);
        for (var press = 0; press < index; press++) {
            PressDown(dialog.List);
        }

        dialog.List.SelectedIndex.Should().Be(index);
    }

    [Fact]
    public Task ListsTheItemsInTheirOrderWithBothTexts() => WithDialog(static (dialog, announcer, timer) => {
        dialog.List.Items.Should().Equal(
            "MainWindow.cs, src/Ui", "domain.cs, src", "readme.md, main", "notes.txt", "קובץ.txt"
        );
        dialog.ChosenItem.Should().Be(Files[0]);
        dialog.Filter.HasFocus.Should().BeTrue();
        timer.IsRunning.Should().BeFalse();
        announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task NamesItsControlsAfterTheirLabels() => WithDialog(static (dialog, _, _) => {
        AccessibilityInfo.Of(dialog).Name.Should().Be(Title);
        var filter = MsaaReader.Read(dialog.Filter.NativeHandle, ObjectId.Client);
        filter.Name.Should().Be("File name:");
        filter.Role.Should().Be(MsaaReader.RoleText);
        var list = MsaaReader.Read(dialog.List.NativeHandle, ObjectId.Client);
        list.Name.Should().Be("Files");
        list.Role.Should().Be(MsaaReader.RoleList);
        AccessibilityInfo.Of(dialog.List).Role.Should().Be(AccessibleRole.List);
        MsaaReader.Read(dialog.OkButton.NativeHandle, ObjectId.Client).Name.Should().Be("OK");
        dialog.ActionButton.Should().BeNull();
    });

    [Fact]
    public Task TypingListsTheMatchesTheBestFirstAndSelectsIt() => WithDialog(static (dialog, _, _) => {
        dialog.Filter.Value = "main";

        dialog.Rows.Select(static item => item.Text).Should().Equal("MainWindow.cs", "domain.cs", "readme.md");
        dialog.List.Items.Should().Equal("MainWindow.cs, src/Ui", "domain.cs, src", "readme.md, main");
        dialog.MatchCount.Should().Be(3);
        dialog.List.SelectedIndex.Should().Be(0);

        dialog.Filter.Value = "קוב";

        dialog.ChosenItem.Should().Be(Files[4]);

        dialog.Filter.Value = " ";

        dialog.Rows.Should().Equal(Files);
        dialog.List.SelectedIndex.Should().Be(0);
    });

    [Fact]
    public Task SelectsTheItemItWasGiven() => Gui.Run(static () => {
        Frame frame = new(null, nameof(FilterListDialogTests));
        try {
            using FilterListDialog dialog = new(frame, Labels, Files, new CapturingAnnouncer(), selected: File("notes.txt"));
            using FilterListDialog other = new(frame, Labels, Files, new CapturingAnnouncer(), selected: File("gone.txt"));

            dialog.ChosenItem.Should().Be(Files[3]);
            other.ChosenItem.Should().Be(Files[0]);
        } finally {
            frame.Destroy();
        }
    });

    [Fact]
    public Task DownGoesIntoTheListAndSaysNothingItself() => WithDialog(static (dialog, announcer, timer) => {
        dialog.Filter.Value = "main";

        PressDown(dialog.Filter);

        dialog.List.HasFocus.Should().BeTrue();
        dialog.List.SelectedIndex.Should().Be(0, "the screen reader reads the first match");
        PressDown(dialog.List);
        dialog.List.SelectedIndex.Should().Be(1);
        KeyPresser.PressKey(dialog.List.NativeHandle, KeyPresser.UpArrow);
        KeyPresser.PressKey(dialog.List.NativeHandle, KeyPresser.UpArrow);
        dialog.List.SelectedIndex.Should().Be(0);
        dialog.List.HasFocus.Should().BeTrue("Up on the first item stays there");
        timer.IsRunning.Should().BeFalse("a number would cut into what the screen reader reads");
        announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task DownStaysInTheBoxWhenNothingIsListedAndSaysSoEachTime() => WithDialog(static (dialog, announcer, timer) => {
        dialog.Filter.Value = "zzz";
        dialog.Filter.Select(0..0);

        PressDown(dialog.Filter);

        dialog.Filter.HasFocus.Should().BeTrue();
        dialog.Filter.InsertionPoint.Should().Be(0, "Windows would move the caret with it");
        dialog.ChosenItem.Should().BeNull();
        announcer.Announced.Should().Equal(("No matches.", AnnouncementPriority.High));
        timer.IsRunning.Should().BeFalse("it was said");
        PressDown(dialog.Filter);
        announcer.Messages.Should().Equal("No matches.", "No matches.");
    });

    // The screen reader reads only the name of an empty list.
    [Fact]
    public Task GoingIntoAnEmptyListSaysThatNothingMatches() => WithDialog(static (dialog, announcer, timer) => {
        dialog.Filter.Value = "zzz";

        // Tab.
        dialog.List.SetFocus();

        dialog.List.HasFocus.Should().BeTrue();
        announcer.Announced.Should().Equal(("No matches.", AnnouncementPriority.Low));
        timer.IsRunning.Should().BeFalse();
    });

    [Theory]
    [InlineData('a')]
    [InlineData('Z')]
    [InlineData(' ')]
    [InlineData('/')]
    // Its code is that of the Down key in wxWidgets.
    [InlineData('Ľ')]
    [InlineData('ł')]
    [InlineData('ж')]
    [InlineData('ק')]
    [InlineData('中')]
    public Task ACharacterTypedInTheListGoesToTheEndOfTheFilter(char typed) => WithDialog((dialog, _, _) => {
        dialog.Filter.Value = "n";
        GoTo(dialog, 1);

        KeyPresser.Type(dialog.List.NativeHandle, typed);

        dialog.Filter.HasFocus.Should().BeTrue();
        dialog.Filter.Value.Should().Be("n" + typed);
        dialog.Filter.SelectionLength.Should().Be(0);
        dialog.Filter.InsertionPoint.Should().Be(2);
        // The list never goes to an item that starts with it.
        dialog.List.SelectedIndex.Should().BeLessThan(1);
    });

    // WxKit gives only half of it, which the filter mustn't get.
    [Fact]
    public Task AnEmojiTypedInTheListGoesToTheBoxWithoutIt() => WithDialog(static (dialog, _, _) => {
        dialog.Filter.Value = "n";
        GoTo(dialog, 1);

        foreach (var half in "🎉") {
            KeyPresser.Type(dialog.List.NativeHandle, half);
        }

        dialog.Filter.HasFocus.Should().BeTrue();
        dialog.Filter.Value.Should().Be("n");
    });

    [Fact]
    public Task TypingInTheListGoesOnInTheBox() => WithDialog(static (dialog, _, _) => {
        GoTo(dialog, 3);

        KeyPresser.PressKey(dialog.List.NativeHandle, 'M', 'm');
        dialog.List.SelectedIndex.Should().Be(0, "the filter changed");
        KeyPresser.PressKey(dialog.Filter.NativeHandle, 'W', 'w');

        dialog.Filter.Value.Should().Be("mw");
        dialog.ChosenItem.Should().Be(Files[0]);
    });

    [Fact]
    public Task BackspaceInTheListTakesTheFiltersLastCharacter() => WithDialog(static (dialog, _, _) => {
        dialog.Filter.Value = "n🎉";
        dialog.List.SetFocus();

        KeyPresser.PressKey(dialog.List.NativeHandle, KeyPresser.Back, '\b');

        dialog.Filter.HasFocus.Should().BeTrue();
        dialog.Filter.Value.Should().Be("n");

        dialog.Filter.Value = String.Empty;
        dialog.List.SetFocus();
        KeyPresser.PressKey(dialog.List.NativeHandle, KeyPresser.Back, '\b');

        dialog.Filter.HasFocus.Should().BeTrue("there's nothing to take, but the box is where Backspace belongs");
        dialog.Filter.Value.Should().BeEmpty();
    });

    [Fact]
    public Task ACharacterMadeWithControlStaysInTheList() => WithDialog(static (dialog, _, _) => {
        GoTo(dialog, 1);

        // Ctrl+A.
        KeyPresser.Type(dialog.List.NativeHandle, '\u0001');

        dialog.List.HasFocus.Should().BeTrue();
        dialog.Filter.Value.Should().BeEmpty();
    });

    [Fact]
    public Task SaysTheNumberOfMatchesOnceTypingPauses() => WithDialog(static (dialog, announcer, timer) => {
        foreach (var character in "main") {
            KeyPresser.PressKey(dialog.Filter.NativeHandle, Char.ToUpperInvariant(character), character);
        }

        announcer.Messages.Should().BeEmpty("nothing is said while typing goes on");
        timer.Starts.Should().Be(4, "each character starts the wait again");
        timer.LastDelay.Should().Be(TimeSpan.FromMilliseconds(300));
        timer.Fire().Should().BeTrue();
        timer.Fire().Should().BeFalse();
        announcer.Announced.Should().Equal(("3 matches.", AnnouncementPriority.Low));

        announcer.Clear();
        dialog.Filter.Value = "notes";
        timer.Fire();
        dialog.Filter.Value = "zzz";
        timer.Fire();
        announcer.Messages.Should().Equal("1 match.", "No matches.");
    });

    [Fact]
    public Task SaysTheNumberOfAllMatchesThoughFewerAreListed() => WithDialog(ManyFiles(1_500), static (dialog, announcer, timer) => {
        dialog.Rows.Should().HaveCount(FilterListDialog.MaxRows);
        dialog.List.Items.Should().HaveCount(FilterListDialog.MaxRows);
        dialog.MatchCount.Should().Be(1_500);

        dialog.Filter.Value = "file";
        timer.Fire();

        dialog.IsFiltering.Should().BeFalse("so few are filtered at once");
        announcer.Messages.Should().Equal($"{1_500:N0} matches.");
        return Task.CompletedTask;
    });

    // The real timer, which can't end before the last key: they all come in one turn of the GUI thread.
    [Fact]
    public Task SaysTheNumberOnceAfterABurstOfTyping() => Gui.Run(static async () => {
        Frame frame = new(null, nameof(FilterListDialogTests));
        try {
            frame.ShowWithoutActivating();
            CapturingAnnouncer announcer = new();
            using FilterListDialog dialog = new(frame, Labels, Files, announcer);
            dialog.ShowWithoutActivating();
            foreach (var character in "main") {
                KeyPresser.PressKey(dialog.Filter.NativeHandle, Char.ToUpperInvariant(character), character);
            }

            await Gui.WaitUntil(() => announcer.Messages.Count > 0);
            await Task.Delay(500);

            announcer.Messages.Should().Equal("3 matches.");
        } finally {
            frame.Destroy();
        }
    });

    [Fact]
    public Task ManyItemsAreFilteredWhileTheUserTypesOn() => WithDialog(ManyFiles(50_000), static async (dialog, announcer, timer) => {
        dialog.Filter.Value = "file";
        dialog.IsFiltering.Should().BeTrue();
        dialog.Filter.Value = "file4999";
        dialog.IsFiltering.Should().BeTrue();
        // The user stopped typing before the matches are there: the number waits for them.
        timer.Fire().Should().BeTrue();
        announcer.Messages.Should().BeEmpty();

        await Gui.WaitUntil(() => !dialog.IsFiltering);

        // The ten that hold it, then those with another digit in it.
        dialog.MatchCount.Should().Be(41);
        dialog.Rows.Take(10).Should().OnlyContain(static item => item.Text.StartsWith("file4999"));
        dialog.List.SelectedIndex.Should().Be(0);
        announcer.Messages.Should().Equal("41 matches.");
    });

    [Fact]
    public Task DownAndOkTakeTheFilterAsItIsNow() => WithDialog(ManyFiles(50_000), static (dialog, _, _) => {
        dialog.Filter.Value = "file49999";
        dialog.IsFiltering.Should().BeTrue();

        PressDown(dialog.Filter);

        dialog.IsFiltering.Should().BeFalse();
        dialog.ChosenItem!.Text.Should().Be("file49999.cs");
        dialog.List.HasFocus.Should().BeTrue();

        dialog.Filter.SetFocus();
        dialog.Filter.Value = "file12345";
        ButtonClicker.Click(dialog, dialog.OkButton);

        dialog.IsShown.Should().BeFalse();
        dialog.ChosenItem!.Text.Should().Be("file12345.cs");
        return Task.CompletedTask;
    });

    // As Tab does.
    [Fact]
    public Task TheListHasTheFiltersMatchesAsItTakesTheFocus() => WithDialog(ManyFiles(50_000), static async (dialog, _, _) => {
        dialog.Filter.Value = "file49999";
        dialog.IsFiltering.Should().BeTrue();

        dialog.List.SetFocus();

        dialog.IsFiltering.Should().BeFalse();
        dialog.ChosenItem!.Text.Should().Be("file49999.cs");
        // What was being found before comes to nothing.
        await Task.Delay(200);
        dialog.Rows.Should().ContainSingle();
    });

    [Fact]
    public Task ItemsThatComeWhileTheUserTypesAreFilteredTooAndSilent() => WithDialog(ManyFiles(3_000), static async (dialog, announcer, timer) => {
        var items = ManyFiles(3_000);
        dialog.Filter.Value = "name";
        // They come faster than they're filtered.
        for (var batch = 0; batch < 20; batch++) {
            items = [.. items, .. ManyFiles(1_000, $"name{batch}")];
            dialog.SetItems(items);
            await Task.Yield();
        }

        await Gui.WaitUntil(() => !dialog.IsFiltering);

        dialog.MatchCount.Should().Be(20_000);
        dialog.List.SelectedIndex.Should().Be(0);
        timer.Fire().Should().BeTrue("the user typed");
        announcer.Messages.Should().ContainSingle();
        announcer.Clear();

        dialog.SetItems([.. items, File("name.cs")]);
        await Gui.WaitUntil(() => !dialog.IsFiltering);

        dialog.ChosenItem.Should().Be(File("name.cs"), "the best match is selected while the user is in the box");
        timer.IsRunning.Should().BeFalse("nobody typed");
        announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task ItemsThatComeLeaveTheUserOnTheirItem() => WithDialog(static (dialog, announcer, _) => {
        dialog.Filter.Value = "main";
        GoTo(dialog, 1);
        var item = dialog.ChosenItem;

        // A better match, which would come first, waits for the user to leave the list.
        dialog.SetItems([File("main.cs"), .. Files]);

        dialog.ChosenItem.Should().Be(item);
        dialog.List.SelectedIndex.Should().Be(1);
        dialog.List.Items.Should().HaveCount(3);
        dialog.OkButton.SetFocus();
        dialog.List.Items.Should().HaveCount(3, "OK takes what the list showed");

        dialog.Filter.SetFocus();

        dialog.List.Items.Should().HaveCount(4).And.HaveElementAt(0, "main.cs");
        dialog.ChosenItem.Should().Be(item, "the user went to it");
        dialog.SetItems([File("main.h"), File("main.cs"), .. Files]);
        dialog.ChosenItem.Should().Be(item);

        // Typing starts over.
        dialog.Filter.Value = "main.";
        dialog.List.SelectedIndex.Should().Be(0);
        announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task ItemsThatComeAfterTheLastRowAreAddedInTheListToo() => WithDialog(static (dialog, _, _) => {
        GoTo(dialog, 1);

        dialog.SetItems([.. Files, File("new.cs")]);

        dialog.List.Items.Should().HaveCount(6).And.HaveElementAt(5, "new.cs");
        dialog.List.SelectedIndex.Should().Be(1);
        dialog.List.HasFocus.Should().BeTrue();
    });

    [Fact]
    public Task AnItemThatIsGoneLeavesTheFirstSelectedOnceTheUserIsBackInTheBox() => WithDialog(static (dialog, _, _) => {
        GoTo(dialog, 1);

        dialog.SetItems([Files[0], Files[2]]);
        dialog.ChosenItem.Should().Be(Files[1]);
        dialog.Filter.SetFocus();

        dialog.Rows.Should().Equal(Files[0], Files[2]);
        dialog.List.SelectedIndex.Should().Be(0);
        dialog.SetItems([]);
        dialog.ChosenItem.Should().BeNull();
        dialog.List.Items.Should().BeEmpty();
    });

    [Fact]
    public Task OkWithNothingListedSaysSoAndStaysOpen() => WithDialog(static (dialog, announcer, _) => {
        dialog.Filter.Value = "zzz";

        ButtonClicker.Click(dialog, dialog.OkButton);

        dialog.IsShown.Should().BeTrue("there's nothing to choose");
        announcer.Messages.Should().Equal("No matches.");

        dialog.Filter.Value = "notes";
        ButtonClicker.Click(dialog, dialog.OkButton);

        dialog.IsShown.Should().BeFalse();
        dialog.ChosenItem.Should().Be(Files[3]);
        dialog.SetItems([]);
        dialog.ChosenItem.Should().Be(Files[3], "it's chosen, whatever comes while the dialog closes");
    });

    [Theory]
    [InlineData(false, KeyPresser.Return, true)]
    [InlineData(true, KeyPresser.Return, true)]
    [InlineData(false, KeyPresser.Escape, false)]
    [InlineData(true, KeyPresser.Escape, false)]
    public Task EnterChoosesAndEscapeCancelsInEither(bool isInList, int key, bool isChosen) => Gui.Run(async () => {
        Frame frame = new(null, nameof(FilterListDialogTests));
        try {
            frame.ShowWithoutActivating();
            using FilterListDialog dialog = new(frame, Labels, Files, new CapturingAnnouncer());
            Task? pressing = null;
            // Once the dialog waits in its own loop.
            dialog.Initializing += (_, _) => Application.Post(() => pressing = Press());

            var answer = dialog.ShowModal();

            await pressing!;
            answer.Should().Be(isChosen ? StandardId.Ok : StandardId.Cancel);
            dialog.ChosenItem.Should().Be(Files[0]);

            async Task Press() {
                Window control = isInList ? dialog.List : dialog.Filter;
                control.SetFocus();
                try {
                    // Through the message loop, where wxWidgets takes the keys a dialog closes with.
                    NativeMethods.PostMessage(control.NativeHandle, KeyPresser.KeyDown, key, 1);
                    await Gui.WaitUntil(() => !dialog.IsModal, DialogTimeout);
                } catch (TimeoutException) {
                    dialog.EndModal(StandardId.None);
                    throw;
                }
            }
        } finally {
            frame.Destroy();
        }
    });

    // Windows' list box takes its rows one by one, on the GUI thread, at every key: every item would take seconds.
    [Fact]
    public Task FillingTheListTakesLittleTime() => WithDialog(ManyFiles(50_000), static (dialog, _, _) => {
        var items = ManyFiles(50_000, "other");
        var before = Gui.ReadProcessorTime();
        dialog.SetItems(items);
        var taken = Gui.ReadProcessorTime() - before;

        dialog.List.Items.Should().HaveCount(FilterListDialog.MaxRows).And.HaveElementAt(0, "file00000.cs, other");
        taken.Should().BeLessThan(TimeSpan.FromSeconds(1));
        return Task.CompletedTask;
    });

    [Fact]
    public Task ClosingStopsTheFiltering() => WithDialog(ManyFiles(50_000), static async (dialog, announcer, _) => {
        dialog.Filter.Value = "file";
        // They come while the others are filtered.
        dialog.SetItems(ManyFiles(50_001));
        dialog.IsFiltering.Should().BeTrue();

        dialog.Dispose();
        dialog.SetItems(ManyFiles(3_000));
        await Task.Delay(200);

        dialog.IsFiltering.Should().BeFalse();
        announcer.Messages.Should().BeEmpty();
    });

    [Fact]
    public Task RefusesNullArguments() => Gui.Run(static () => {
        Frame frame = new(null, nameof(FilterListDialogTests));
        try {
            var noLabels = () => new FilterListDialog(frame, null!, Files, new CapturingAnnouncer());
            var noItems = () => new FilterListDialog(frame, Labels, null!, new CapturingAnnouncer());
            var noAnnouncer = () => new FilterListDialog(frame, Labels, Files, null!);

            noLabels.Should().Throw<ArgumentNullException>();
            noItems.Should().Throw<ArgumentNullException>();
            noAnnouncer.Should().Throw<ArgumentNullException>();
        } finally {
            frame.Destroy();
        }
    });
}
