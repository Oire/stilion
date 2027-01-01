using AwesomeAssertions;
using AwesomeAssertions.Execution;
using Oire.Stilion.Tests.Documents;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils.Constants;
using WxKit;

namespace Oire.Stilion.Tests.Accessibility;

/// <summary>
/// The list of a filter-and-list dialog changes, and its first item is selected, without a word from a screen reader
/// while the user types in the filter box, and items that come leave a user in the list on their item, silently, neither
/// on MSAA nor on UI Automation. The control tests come first: the user's own keys, and an item selected as any code
/// would, are heard on both.
/// </summary>
/// <remarks>The rows themselves raise events of items made, which screen readers leave unsaid: they follow the focus.</remarks>
public sealed class FilterListSilenceTests {
    /// <summary>How long events that shouldn't come are given to come.</summary>
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(500);

    /// <summary>"item1" to "item9", then "other".</summary>
    private static readonly IReadOnlyList<FilterListItem> Items = [
        .. Enumerable.Range(1, 9).Select(static index => new FilterListItem($"item{index}")), new("other"),
    ];

    /// <summary>
    /// Runs <paramref name="act"/> on a dialog <paramref name="prepare"/> left as the test wants it, while both recorders
    /// listen to its list.
    /// </summary>
    /// <returns>The events of the focus, the selection and names on each.</returns>
    /// <remarks>
    /// The dialog stays open from one turn of the GUI thread to the next: starting to listen to UI Automation takes
    /// seconds, which would leave little of the time a turn may take.
    /// </remarks>
    private static async Task<(IReadOnlyList<uint> Msaa, IReadOnlyList<string> Uia)> Record(
        Action<FilterListDialog> prepare,
        Action<FilterListDialog> act
    ) {
        await UiaTreeEventRecorder.PrepareClient();
        Frame? frame = null;
        FilterListDialog? dialog = null;
        try {
            var window = await Gui.Run(() => {
                frame = new Frame(null, nameof(FilterListSilenceTests));
                frame.ShowWithoutActivating();
                dialog = new FilterListDialog(
                    frame,
                    new FilterListLabels("Go to File", "&File name:", "F&iles:", "Files"),
                    Items,
                    new CapturingAnnouncer()
                ) { ResultTimer = new ManualDelayTimer() };
                dialog.ShowWithoutActivating();
                dialog.Filter.SetFocus();
                prepare(dialog);
                return dialog.List.NativeHandle;
            });
            using UiaTreeEventRecorder uia = new(window);
            await Task.Delay(QuietPeriod, TestContext.Current.CancellationToken);
            await uia.CatchUp();
            uia.Clear();
            var msaa = await Gui.Run(async () => {
                using WinEventRecorder recorder = new(window);
                act(dialog!);
                await Task.Delay(QuietPeriod);
                return recorder.Events;
            });
            await uia.CatchUp();
            return ([
                // The list's own: the managed UI Automation client raises some for what it tells of, in this process.
                .. msaa.Where(static recorded => recorded.ObjectId == ObjectId.Client && recorded.EventType is
                    WinEvent.ObjectFocus or WinEvent.ObjectSelection or WinEvent.ObjectNameChange)
                    .Select(static recorded => recorded.EventType),
            ], uia.Events);
        } finally {
            await Gui.Run(() => {
                dialog?.Dispose();
                frame?.Destroy();
            });
        }
    }

    private static async Task ExpectSilence(Action<FilterListDialog> prepare, Action<FilterListDialog> act) {
        var (msaa, uia) = await Record(prepare, act);

        using AssertionScope scope = new();
        msaa.Should().BeEmpty();
        uia.Should().BeEmpty();
    }

    /// <summary>Goes into the list, then down to the third item, with the user's own keys.</summary>
    private static void GoToThird(FilterListDialog dialog) {
        PressDown(dialog.Filter);
        PressDown(dialog.List);
        PressDown(dialog.List);
        dialog.List.SelectedIndex.Should().Be(2);
    }

    private static void PressDown(Window control) => KeyPresser.PressKey(control.NativeHandle, KeyPresser.DownArrow);

    [Fact]
    public async Task BothRecordersHearTheUsersKeys() {
        var (msaa, uia) = await Record(GoToThird, static dialog => PressDown(dialog.List));

        msaa.Should().Equal(WinEvent.ObjectFocus, WinEvent.ObjectSelection);
        uia.Should().Equal("selected: item4");
    }

    // Windows says that the item has the focus, though the filter box has it.
    [Fact]
    public async Task BothRecordersHearAnItemSelectedFromCode() {
        var (msaa, uia) = await Record(static _ => { }, static dialog => dialog.List.SelectedIndex = 2);

        msaa.Should().Equal(WinEvent.ObjectFocus, WinEvent.ObjectSelection);
        uia.Should().Equal("selected: item3");
    }

    [Fact]
    public Task TypingInTheBoxLeavesTheListSilent() => ExpectSilence(
        static dialog => {
            GoToThird(dialog);
            dialog.Filter.SetFocus();
        },
        static dialog => {
            // As many rows, then fewer, then others: the first is selected each time.
            foreach (var filter in (string[])["e", "item", "9", "zzz", "other", ""]) {
                dialog.Filter.Value = filter;
                dialog.List.SelectedIndex.Should().Be(filter == "zzz" ? -1 : 0);
            }
        }
    );

    [Fact]
    public Task ItemsThatComeAreSilentWithTheFocusInTheBox() => ExpectSilence(
        static dialog => {
            GoToThird(dialog);
            dialog.Filter.SetFocus();
        },
        static dialog => {
            dialog.SetItems([new("new"), .. Items]);
            dialog.List.SelectedIndex.Should().Be(3, "the user went to it");
            dialog.SetItems([.. Items.Skip(5)]);
            dialog.List.SelectedIndex.Should().Be(0);
        }
    );

    [Fact]
    public Task ItemsThatComeAreSilentWithTheFocusInTheList() => ExpectSilence(
        GoToThird,
        static dialog => {
            dialog.SetItems([.. Items, new("new")]);
            dialog.List.Items.Should().HaveCount(11);
            dialog.SetItems([new("newer"), .. Items]);
            dialog.ChosenItem!.Text.Should().Be("item3");
        }
    );
}
