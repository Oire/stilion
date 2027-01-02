using AwesomeAssertions;
using Oire.Stilion.Coloring;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Associations;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Localization;
using Oire.Stilion.Tests.Services.Associations;
using Oire.Stilion.Tests.Ui.Dialogs;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Ui.SettingsPages;
using Oire.Stilion.Utils.Constants;
using WxKit;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;
using NativeUi = Oire.Stilion.Ui.NativeMethods;

namespace Oire.Stilion.Tests.Ui.SettingsPages;

/// <summary>
/// Settings, File Associations: what its tree and its field show of Windows' associations and tell a screen reader, what Space
/// and a click change, what OK and Apply write, and what the page says of types only Windows can change. The associations
/// are the test's own (<see cref="FakeAssociationRegistry"/>), and Windows' settings are never opened.
/// </summary>
public sealed class AssociationsSettingsPageTests {
    private const string Notepad = "txtfile";
    private const string VisualStudio = "Other.CSharp";
    private const string Asking =
        "When other programs can open a type too, Windows asks which one to use the next time you open such a file.";

    /// <summary><c>STATE_SYSTEM_CHECKED</c> (<c>oleacc.h</c>).</summary>
    private const int StateChecked = 0x10;

    /// <summary><c>STATE_SYSTEM_MIXED</c> (<c>oleacc.h</c>): partly checked.</summary>
    private const int StateMixed = 0x20;

    /// <summary><c>WM_LBUTTONDOWN</c> (<c>WinUser.h</c>).</summary>
    private const int LeftButtonDown = 0x0201;

    /// <summary><c>WM_LBUTTONUP</c> (<c>WinUser.h</c>).</summary>
    private const int LeftButtonUp = 0x0202;

    /// <summary><c>WM_LBUTTONDBLCLK</c> (<c>WinUser.h</c>): the second of two quick clicks.</summary>
    private const int LeftButtonDoubleClick = 0x0203;

    private static readonly GrammarCatalog Grammars = new();

    private readonly FakeAssociationRegistry registry = new();
    private readonly CapturingAnnouncer announcer = new();
    private readonly List<string> problems = [];

    public AssociationsSettingsPageTests() {
        registry.Names[Notepad] = "Notepad";
        registry.Names[VisualStudio] = "Visual Studio";
    }

    /// <summary>Runs <paramref name="body"/> with the dialog, shown in the background, on the page unless <paramref name="isChosen"/> is false.</summary>
    private Task WithPage(
        Func<SettingsDialog, AssociationsSettingsPage, Task> body,
        InstallationScope installation = InstallationScope.User,
        bool isChosen = true,
        string language = "en"
    ) => Gui.Run(async () => {
        using InterfaceLanguageScope scope = new(language);
        Frame frame = new(null, nameof(AssociationsSettingsPageTests));
        try {
            frame.ShowWithoutActivating();
            var folders = TestFolders.ForRun();
            using SettingsDialog dialog = new(
                frame,
                new SettingsService(folders),
                new ThemeCatalog(Grammars, folders.Themes),
                new AssociationService(registry, installation),
                announcer
            );
            dialog.ShowProblem = problems.Add;
            dialog.ShowError = static message => throw new InvalidOperationException($"Unexpected error: {message}");
            dialog.Associations.ShowError = dialog.ShowError;
            dialog.Associations.OpenAddress = static address => throw new InvalidOperationException($"Opened {address}.");
            dialog.ShowWithoutActivating();
            if (isChosen) {
                dialog.ShowPage(dialog.Associations);
            }

            await body(dialog, dialog.Associations);
        } finally {
            frame.Destroy();
        }
    });

    private Task WithPage(
        Action<SettingsDialog, AssociationsSettingsPage> body,
        InstallationScope installation = InstallationScope.User,
        bool isChosen = true,
        string language = "en"
    ) => WithPage((dialog, page) => {
        body(dialog, page);
        return Task.CompletedTask;
    }, installation, isChosen, language);

    private static FileKindNode Kind(AssociationsSettingsPage page, string id) =>
        page.Tree.Kinds.Single(kind => kind.Kind.ProgId == App.ProgIdPrefix + id);

    private static FileTypeNode Type(AssociationsSettingsPage page, string extension) =>
        page.Tree.Types.Single(type => type.Association.Extension == extension);

    private static string TextOf(AssociationsSettingsPage page, string extension) =>
        page.Tree.Control.GetItemText(Type(page, extension).Item);

    private static TreeCheckState StateOf(AssociationsSettingsPage page, TreeItemId item) =>
        (TreeCheckState)page.Tree.Control.GetItemState(item);

    private static string NoteOf(AssociationsSettingsPage page) => page.Note.Label.Replace('\n', ' ');

    /// <summary>Selects an item and presses Space on it, its character too.</summary>
    private static void PressSpace(AssociationsSettingsPage page, TreeItemId item) {
        page.Tree.Control.SelectItem(item);
        KeyPresser.PressKey(page.Tree.Control.NativeHandle, VirtualKeySpace, ' ');
    }

    /// <summary><c>VK_SPACE</c> (<c>WinUser.h</c>).</summary>
    private const int VirtualKeySpace = 0x20;

    /// <summary>What MSAA says of the selected item.</summary>
    private static MsaaTreeItem ReadSelected(AssociationsSettingsPage page) =>
        MsaaReader.ReadSelectedChild(page.Tree.Control.NativeHandle, ObjectId.Client)!;

    /// <summary>Clicks the box of an item with messages to the tree, never with the mouse, and leaves the loop time to take them.</summary>
    private static async Task ClickBox(AssociationsSettingsPage page, TreeItemId item, int press = LeftButtonDown) {
        var tree = page.Tree.Control;
        var bounds = tree.GetBoundingRect(item, true)!.Value;
        var y = bounds.Y + (bounds.Height / 2);
        var x = Enumerable.Range(0, tree.ClientSize.Width).First(x => {
            TreeHitTest place = new() { X = x, Y = y };
            NativeUi.SendMessage(tree.NativeHandle, TreeView.HitTest, 0, ref place);
            return (place.Flags & TreeView.OnItemStateIcon) != 0;
        }) + 2;
        // The press is taken by then: messages come in the order they were posted, unlike what Application.Post is given.
        var isReleased = false;
        void OnReleased(object? sender, MouseEventArgs e) {
            e.Skip();
            isReleased = true;
        }

        tree.LeftUp += OnReleased;
        NativeMethods.PostMessage(tree.NativeHandle, press, 1, (y << 16) | x);
        NativeMethods.PostMessage(tree.NativeHandle, LeftButtonUp, 0, (y << 16) | x);
        await Gui.WaitUntil(() => isReleased);
        tree.LeftUp -= OnReleased;
    }

    // --- What it shows ---

    [Fact]
    public Task NamesItsControlsAfterTheirLabels() => WithPage((_, page) => {
        page.Title.Should().Be("File Associations");
        page.TreeLabel.Label.Should().Be("&Files Stilion opens:");
        AccessibilityInfo.Of(page.Tree.Control).Name.Should().Be("Files Stilion opens");
        page.OthersLabel.Label.Should().Be("&Other file types, with spaces between them:");
        MsaaChecker.ShouldBe(page.Others, MsaaReader.RoleText, "Other file types, with spaces between them:");
        MsaaChecker.ShouldBe(page.WindowsButton, MsaaReader.RolePushButton, "Windows' Default Apps...");
        page.Reason.Should().BeNull();
        NoteOf(page).Should().Be(Asking);
        page.Tree.Control.IsEnabled.Should().BeTrue();
        page.Others.IsEnabled.Should().BeTrue();
        announcer.Messages.Should().BeEmpty("nothing was done yet");
    });

    [Fact]
    public Task TheKindsAreCollapsedAndTheFirstIsSelectedAsTheTreeTakesTheFocus() => WithPage((_, page) => {
        var tree = page.Tree.Control;
        page.Tree.Kinds.Select(kind => tree.GetItemText(kind.Item)).Should().Equal(FileKindCatalog.GetKinds().Select(kind => kind.Name));
        page.Tree.Kinds.Should().AllSatisfy(kind => tree.IsExpanded(kind.Item).Should().BeFalse());

        tree.SetFocus();

        tree.Selection.Should().Be(page.Tree.Kinds[0].Item);
        var selected = ReadSelected(page);
        selected.Name.Should().Be("Plain text and logs");
        selected.Role.Should().Be(MsaaReader.RoleCheckButton);
        (selected.State & MsaaReader.StateCollapsed).Should().NotBe(0);
        (selected.State & (StateChecked | StateMixed)).Should().Be(0);
    });

    [Fact]
    public Task TabGoesFromTheTreeToTheFieldThenToTheButton() => WithPage(async (_, page) => {
        page.Tree.Control.SetFocus();

        await KeyPresser.Post(page.Tree.Control.NativeHandle, KeyPresser.Tab, () => page.Others.HasFocus);
        await KeyPresser.Post(page.Others.NativeHandle, KeyPresser.Tab, () => page.WindowsButton.HasFocus);
    });

    // Windows tells screen readers that a tree's selected item has the focus, even while the list of pages has it.
    [Fact]
    public Task ChoosingThePageSaysNothingOfTheTree() => WithPage(async (dialog, page) => {
        using WinEventRecorder recorder = new(page.Tree.Control.NativeHandle);
        dialog.PageList.SetFocus();

        dialog.ShowPage(page);
        await Gui.WaitUntil(() => recorder.Events.Any(static recorded => recorded.EventType == WinEvent.ObjectCreate));

        recorder.Events.Should().NotContain(static recorded =>
            recorded.EventType == WinEvent.ObjectFocus || recorded.EventType == WinEvent.ObjectSelection);
    }, isChosen: false);

    [Fact]
    public Task WindowsIsAskedOnlyOnceThePageIsChosen() => WithPage(async (dialog, page) => {
        page.Tree.Control.IsEmpty.Should().BeTrue();
        dialog.Apply().Should().BeTrue("a page never seen holds nothing up");

        // As the user does, which raises the event a page chosen from code doesn't.
        dialog.Pages.SelectedIndex = 3;
        await KeyPresser.Post(dialog.PageList.NativeHandle, KeyPresser.DownArrow, () => dialog.Pages.SelectedIndex == 4);

        page.Tree.Kinds.Should().HaveCount(15);
        registry.Writes.Should().BeEmpty();
    }, isChosen: false);

    [Fact]
    public Task ATypeSaysWhichProgramHasItCheckedOrNot() {
        registry.Registered[".cs"] = [VisualStudio];
        registry.Registered[".csx"] = [VisualStudio, $"{App.ProgIdPrefix}CSharp"];
        registry.Registered[".fs"] = ["Nameless"];
        registry.Registered[".vb"] = [$"{App.ProgIdPrefix}FSharpAndVisualBasic"];
        registry.Choices[".txt"] = Notepad;
        registry.Registered[".txt"] = [$"{App.ProgIdPrefix}PlainText"];
        registry.Choices[".log"] = @"Applications\stilion.exe";
        return WithPage((_, page) => {
            TextOf(page, ".cs").Should().Be(".cs, Visual Studio");
            TextOf(page, ".csx").Should().Be(".csx, Visual Studio");
            TextOf(page, ".fs").Should().Be(".fs, another program");
            TextOf(page, ".vb").Should().Be(".vb");
            TextOf(page, ".fsx").Should().Be(".fsx");
            TextOf(page, ".txt").Should().Be(".txt, Notepad");
            TextOf(page, ".log").Should().Be(".log");
            page.Tree.Types.Where(static type => type.IsChecked).Select(static type => type.Association.Extension)
                .Should().Equal(".log", ".csx", ".vb");
            StateOf(page, Type(page, ".txt").Item).Should().Be(TreeCheckState.Unchecked, "Notepad opens it, registered or not");
            StateOf(page, Kind(page, "PlainText").Item).Should().Be(TreeCheckState.Partly);
        });
    }

    // --- Space and clicks ---

    [Fact]
    public Task SpaceOnAKindChecksAllItsTypesThenNoneAndMsaaFollows() => WithPage((_, page) => {
        var tree = page.Tree.Control;
        var kind = Kind(page, "CSharp");
        tree.SetFocus();

        PressSpace(page, kind.Item);
        (ReadSelected(page).State & (StateChecked | StateMixed)).Should().Be(StateChecked);
        kind.Types.Should().AllSatisfy(type => StateOf(page, type.Item).Should().Be(TreeCheckState.Checked));

        PressSpace(page, kind.Item);
        (ReadSelected(page).State & (StateChecked | StateMixed)).Should().Be(0, "the part state isn't the user's to choose");
        kind.Types.Should().AllSatisfy(type => StateOf(page, type.Item).Should().Be(TreeCheckState.Unchecked));
        announcer.Messages.Should().BeEmpty("the screen reader says the state of the item itself");
    });

    [Fact]
    public Task AKindIsPartlyCheckedAsSomeOfItsTypesAreAndSpaceThenChecksItAll() => WithPage((_, page) => {
        var tree = page.Tree.Control;
        var kind = Kind(page, "CSharp");
        tree.Expand(kind.Item);

        PressSpace(page, Type(page, ".cs").Item);
        var type = ReadSelected(page);
        type.Name.Should().Be(".cs");
        type.Role.Should().Be(MsaaReader.RoleCheckButton);
        (type.State & (StateChecked | StateMixed)).Should().Be(StateChecked);

        tree.SelectItem(kind.Item);
        (ReadSelected(page).State & (StateChecked | StateMixed)).Should().Be(StateMixed);

        PressSpace(page, kind.Item);
        (ReadSelected(page).State & (StateChecked | StateMixed)).Should().Be(StateChecked);
        Type(page, ".csx").IsChecked.Should().BeTrue();
        PressSpace(page, Type(page, ".csx").Item);
        StateOf(page, kind.Item).Should().Be(TreeCheckState.Partly);
    });

    // A screen reader hears of each item changed, and acts on the one the user is on.
    [Fact]
    public Task SpaceTellsOfTheItemsThatChangedAlone() => WithPage(async (_, page) => {
        var tree = page.Tree.Control;
        tree.SetFocus();
        tree.SelectItem(Kind(page, "RustAndGo").Item);
        using WinEventRecorder recorder = new(tree.NativeHandle);

        PressSpace(page, Kind(page, "RustAndGo").Item);
        await Gui.WaitUntil(() => StateChanges().Count >= 3);

        StateChanges().Should().HaveCount(3, "the kind and its two types");
        StateChanges().Distinct().Should().HaveCount(3);
        // The name the tree itself was given as it was made may come only now.
        recorder.Events.Should().NotContain(static recorded => recorded.EventType == WinEvent.ObjectNameChange && recorded.ChildId != 0);

        List<int> StateChanges() => [
            .. recorder.Events.Where(static recorded => recorded.EventType == ObjectStateChange).Select(static recorded => recorded.ChildId),
        ];
    });

    /// <summary><c>EVENT_OBJECT_STATECHANGE</c> (<c>WinUser.h</c>).</summary>
    private const uint ObjectStateChange = 0x800A;

    [Theory]
    [InlineData("en")]
    [InlineData("he")]
    public Task AClickOnABoxDoesWhatSpaceDoes(string language) => WithPage(async (_, page) => {
        var tree = page.Tree.Control;
        var kind = Kind(page, "Markup");
        tree.SetFocus();

        await ClickBox(page, kind.Item);
        StateOf(page, kind.Item).Should().Be(TreeCheckState.Checked);
        tree.Selection.Should().Be(kind.Item, "what was changed is what the user is on");
        kind.Types.Should().AllSatisfy(static type => type.IsChecked.Should().BeTrue());

        await ClickBox(page, kind.Item);
        StateOf(page, kind.Item).Should().Be(TreeCheckState.Unchecked, "never the part state");
        // Two quick clicks: the second comes as a message of its own.
        await ClickBox(page, kind.Item);
        await ClickBox(page, kind.Item, LeftButtonDoubleClick);
        StateOf(page, kind.Item).Should().Be(TreeCheckState.Unchecked);
        tree.IsExpanded(kind.Item).Should().BeFalse("a double click on the box opens nothing");
    }, language: language);

    [Fact]
    public Task AClickOnAnItemsTextOnlySelectsIt() => WithPage(async (_, page) => {
        var tree = page.Tree.Control;
        var kind = Kind(page, "Markup");
        var bounds = tree.GetBoundingRect(kind.Item, true)!.Value;
        var place = ((bounds.Y + (bounds.Height / 2)) << 16) | (bounds.X + 5);

        NativeMethods.PostMessage(tree.NativeHandle, LeftButtonDown, 1, place);
        NativeMethods.PostMessage(tree.NativeHandle, LeftButtonUp, 0, place);
        await Gui.WaitUntil(() => tree.Selection == kind.Item);

        StateOf(page, kind.Item).Should().Be(TreeCheckState.Unchecked);
    });

    [Fact]
    public Task LettersAndArrowsDoWhatTheyDoInAnyTree() => WithPage((_, page) => {
        var tree = page.Tree.Control;
        tree.SetFocus();

        KeyPresser.PressKey(tree.NativeHandle, KeyPresser.X, 'x');
        tree.Selection.Should().Be(Kind(page, "Xml").Item);
        KeyPresser.PressKey(tree.NativeHandle, KeyPresser.Right);
        tree.IsExpanded(Kind(page, "Xml").Item).Should().BeTrue();
        KeyPresser.PressKey(tree.NativeHandle, KeyPresser.DownArrow);
        tree.Selection.Should().Be(Type(page, ".xml").Item);
    });

    // --- What Windows will ask, and what only Windows changes ---

    [Fact]
    public Task ThatWindowsWillAskIsSaidOnceForAllTypes() {
        registry.Registered[".cs"] = [VisualStudio];
        registry.Registered[".vb"] = [VisualStudio];
        return WithPage((_, page) => {
            PressSpace(page, Type(page, ".csx").Item);
            announcer.Messages.Should().BeEmpty("no other program opens it");

            PressSpace(page, Type(page, ".cs").Item);
            TextOf(page, ".cs").Should().Be(".cs, Visual Studio", "the sentence under the tree says it for every item");
            PressSpace(page, Type(page, ".cs").Item);
            PressSpace(page, Kind(page, "FSharpAndVisualBasic").Item);

            announcer.Messages.Should().Equal(Asking);
            NoteOf(page).Should().Be(Asking);
        });
    }

    [Theory]
    [InlineData(Notepad, "Windows is set to open .txt files in Notepad. Only Windows' settings can change that.")]
    [InlineData("Nameless", "Windows is set to open .txt files in another program. Only Windows' settings can change that.")]
    [InlineData(@"Applications\stilion.exe", "Windows is set to open .txt files in Stilion. Only Windows' settings can change that.")]
    public Task ATypeWindowsIsSetToOpenInAProgramSaysWhyItStays(string choice, string reason) {
        registry.Choices[".txt"] = choice;
        return WithPage((dialog, page) => {
            var before = Type(page, ".txt").IsChecked;

            PressSpace(page, Type(page, ".txt").Item);

            Type(page, ".txt").IsChecked.Should().Be(before);
            announcer.Messages.Should().Equal(reason);
            NoteOf(page).Should().Be(reason, "for who sees it too");
            PressSpace(page, Type(page, ".log").Item);
            NoteOf(page).Should().Be(Asking, "the sentence was about the other type");
            announcer.Messages.Should().HaveCount(1);
        });
    }

    [Fact]
    public Task AKindLeavesTheTypesOnlyWindowsChangesAndSaysSoOnce() {
        foreach (var extension in new[] { ".json", ".ini" }) {
            registry.Choices[extension] = Notepad;
        }

        registry.Registered[".yaml"] = [VisualStudio];
        return WithPage((_, page) => {
            var kind = Kind(page, "Data");

            PressSpace(page, kind.Item);

            StateOf(page, kind.Item).Should().Be(TreeCheckState.Partly);
            kind.Types.Where(static type => !type.IsChecked).Select(static type => type.Association.Extension).Should().Equal(".json", ".ini");
            const string both =
                $"Windows is set to open .json, .ini files in another program. Only Windows' settings can change that. {Asking}";
            announcer.Messages.Should().Equal(both);
            NoteOf(page).Should().Be(both, "what is said is there to read too");

            PressSpace(page, kind.Item);
            NoteOf(page).Should().Be(Asking);
            StateOf(page, kind.Item).Should().Be(TreeCheckState.Unchecked, "the types left to Windows don't keep it checked");
            announcer.Messages.Should().HaveCount(1, "those are unchecked already");

            PressSpace(page, kind.Item);
            announcer.Messages.Should().Equal(both, both[..^(Asking.Length + 1)]);
            NoteOf(page).Should().Be(both, "it's still so, though it was said once");
        });
    }

    // --- The field ---

    [Theory]
    [InlineData("foo tar.gz", "tar.gz isn't a type of file. Type only what comes after the last dot of a file's name, such as tmp.")]
    [InlineData("*.foo", "*.foo isn't a type of file. Type only what comes after the last dot of a file's name, such as tmp.")]
    [InlineData("foo, EXE", "Windows needs .exe files for itself, so Stilion can't have them. Take .exe out of the field.")]
    public Task WhatCantBeATypeIsToldWithTheFocusInTheField(string typed, string problem) => WithPage((dialog, page) => {
        PressSpace(page, Type(page, ".cs").Item);
        page.Others.ChangeValue(typed);
        dialog.ShowPage(dialog.General);

        ButtonClicker.Click(dialog, dialog.OkButton);

        dialog.IsShown.Should().BeTrue();
        problems.Should().Equal(problem);
        dialog.Pages.SelectedIndex.Should().Be(4);
        page.Others.HasFocus.Should().BeTrue();
        registry.Writes.Should().BeEmpty("nothing is changed while a page can't be saved");
        ButtonClicker.Click(dialog, dialog.ApplyButton);
        problems.Should().HaveCount(2, "Apply checks too");
    });

    [Fact]
    public Task TheFieldShowsTheOtherTypesAndChangesThem() {
        registry.OwnList[".foo"] = FileKindCatalog.OtherProgId;
        registry.OwnList[".bar"] = FileKindCatalog.OtherProgId;
        registry.OwnList[".gone"] = FileKindCatalog.OtherProgId;
        registry.Choices[".gone"] = Notepad;
        return WithPage((dialog, page) => {
            page.Others.Value.Should().Be(".bar .foo", "Notepad opens the third");

            page.Others.ChangeValue("FOO,baz; .js");
            ButtonClicker.Click(dialog, dialog.ApplyButton);

            registry.Writes.Should().Equal("+.baz OtherExtensions", "+.js OtherExtensions", "-.bar", "told");
            page.Others.Value.Should().Be(".baz .foo .js");
            announcer.Messages.Should().Equal("Settings applied.");

            registry.Writes.Clear();
            page.Others.ChangeValue(" .js .foo .baz ");
            ButtonClicker.Click(dialog, dialog.ApplyButton);
            registry.Writes.Should().BeEmpty("the same types in another order");
            page.Others.Value.Should().Be(".baz .foo .js");
        });
    }

    [Fact]
    public Task ATypeOfAKindTypedInTheFieldIsCheckedInTheTree() => WithPage((dialog, page) => {
        page.Others.ChangeValue("cs");

        dialog.Apply().Should().BeTrue();

        registry.Writes.Should().Equal("+.cs CSharp", "told");
        Type(page, ".cs").IsChecked.Should().BeTrue();
        StateOf(page, Kind(page, "CSharp").Item).Should().Be(TreeCheckState.Partly);
        page.Others.Value.Should().BeEmpty();
    });

    [Fact]
    public Task ATypedTypeTheUserChoseAProgramForIsLeftOutAndSaid() {
        registry.Choices[".foo"] = Notepad;
        registry.Choices[".txt"] = Notepad;
        return WithPage((dialog, page) => {
            page.Others.ChangeValue("foo bar txt");

            ButtonClicker.Click(dialog, dialog.ApplyButton);

            problems.Should().Equal("Windows is set to open .foo, .txt files in another program. Only Windows' settings can change that.");
            announcer.Messages.Should().BeEmpty("not everything was applied");
            registry.Writes.Should().Equal("+.bar OtherExtensions", "told");
            page.Others.Value.Should().Be(".bar");
        });
    }

    // What the box of a type in the tree says as it's checked, a typed one can say only once it's applied.
    [Fact]
    public Task ApplyingATypedTypeSaysThatWindowsWillAskOnce() {
        registry.Registered[".foo"] = [VisualStudio];
        registry.Registered[".bar"] = [VisualStudio];
        return WithPage((dialog, page) => {
            page.Others.ChangeValue(".baz");
            ButtonClicker.Click(dialog, dialog.ApplyButton);
            announcer.Messages.Should().Equal("Settings applied.");
            announcer.Clear();

            page.Others.ChangeValue(".baz .foo");
            ButtonClicker.Click(dialog, dialog.ApplyButton);
            announcer.Messages.Should().Equal(
                [$"Settings applied. {Asking}"],
                "one announcement can't cut off the other"
            );
            announcer.Clear();

            page.Others.ChangeValue(".bar .baz .foo");
            ButtonClicker.Click(dialog, dialog.ApplyButton);
            announcer.Messages.Should().Equal("Settings applied.");
            registry.Writes.Should().Equal("+.baz OtherExtensions", "told", "+.foo OtherExtensions", "told", "+.bar OtherExtensions", "told");
        });
    }

    [Fact]
    public Task ATypedTypeSaysNothingOfWhatTheTreeSaid() {
        registry.Registered[".cs"] = [VisualStudio];
        registry.Registered[".foo"] = [VisualStudio];
        return WithPage((dialog, page) => {
            PressSpace(page, Type(page, ".cs").Item);
            announcer.Messages.Should().Equal(Asking);
            announcer.Clear();

            page.Others.ChangeValue(".foo");
            ButtonClicker.Click(dialog, dialog.ApplyButton);

            announcer.Messages.Should().Equal("Settings applied.");
        });
    }

    // Said before, it would be cut off as the focus goes back to the window.
    [Fact]
    public Task OkSaysThatWindowsWillAskOnceTheDialogIsGone() {
        // Of a kind, which is then checked in the tree: nothing said so there.
        registry.Registered[".cs"] = [VisualStudio];
        return WithPage(async (dialog, page) => {
            page.Others.ChangeValue("cs");

            ButtonClicker.Click(dialog, dialog.OkButton);

            dialog.IsShown.Should().BeFalse();
            announcer.Messages.Should().BeEmpty();
            await Gui.WaitUntil(() => announcer.Messages.Count > 0);
            announcer.Messages.Should().Equal(Asking);
        });
    }

    [Fact]
    public Task WhatWasLeftOutIsShownWithWhatWindowsWillAsk() {
        registry.Registered[".foo"] = [VisualStudio];
        registry.Choices[".bar"] = Notepad;
        return WithPage(async (dialog, page) => {
            page.Others.ChangeValue(".foo .bar");

            ButtonClicker.Click(dialog, dialog.OkButton);

            problems.Should().Equal(
                $"Windows is set to open .bar files in Notepad. Only Windows' settings can change that. {Asking}"
            );
            await Gui.WaitUntil(() => !dialog.IsShown);
            announcer.Messages.Should().BeEmpty("the message box had it all");
        });
    }

    // --- OK and Apply ---

    [Fact]
    public Task AnUntouchedPageWritesAndAsksNothing() {
        registry.Registered[".cs"] = [VisualStudio, $"{App.ProgIdPrefix}CSharp"];
        registry.OwnList[".foo"] = FileKindCatalog.OtherProgId;
        return WithPage((dialog, _) => {
            ButtonClicker.Click(dialog, dialog.ApplyButton);
            ButtonClicker.Click(dialog, dialog.OkButton);

            dialog.IsShown.Should().BeFalse();
            registry.Writes.Should().BeEmpty();
            problems.Should().BeEmpty();
            announcer.Messages.Should().Equal("Settings applied.");
        });
    }

    [Fact]
    public Task ApplyChangesWhatTheUserChangedAndOkAfterItWritesNothing() {
        registry.Registered[".cs"] = [VisualStudio];
        registry.Registered[".go"] = [$"{App.ProgIdPrefix}RustAndGo"];
        return WithPage((dialog, page) => {
            PressSpace(page, Kind(page, "CSharp").Item);
            PressSpace(page, Type(page, ".go").Item);
            PressSpace(page, Type(page, ".php").Item);
            PressSpace(page, Type(page, ".php").Item);
            announcer.Clear();

            ButtonClicker.Click(dialog, dialog.ApplyButton);

            registry.Writes.Should().Equal("+.cs CSharp", "+.csx CSharp", "-.go", "told");
            announcer.Messages.Should().Equal("Settings applied.");
            TextOf(page, ".cs").Should().Be(".cs, Visual Studio");
            page.Tree.Types.Should().AllSatisfy(static type => type.IsChanged.Should().BeFalse());

            registry.Writes.Clear();
            ButtonClicker.Click(dialog, dialog.OkButton);
            dialog.IsShown.Should().BeFalse();
            registry.Writes.Should().BeEmpty();
        });
    }

    [Fact]
    public Task CancelChangesNoAssociation() => WithPage((dialog, page) => {
        PressSpace(page, Type(page, ".php").Item);
        dialog.Apply().Should().BeTrue();
        registry.Writes.Clear();
        PressSpace(page, Type(page, ".go").Item);

        ButtonClicker.Click(dialog, dialog.FindWindow(StandardId.Cancel)!);

        dialog.IsShown.Should().BeFalse();
        registry.Writes.Should().BeEmpty("neither the change left nor an undoing of what Apply did");
    });

    [Fact]
    public Task WhatWindowsRefusesIsSaidAndShownAsItIs() {
        registry.Unwritable.Add(".php");
        registry.Unwritable.Add(".go");
        return WithPage((dialog, page) => {
            PressSpace(page, Type(page, ".go").Item);
            PressSpace(page, Type(page, ".php").Item);
            PressSpace(page, Type(page, ".cs").Item);

            ButtonClicker.Click(dialog, dialog.ApplyButton);

            problems.Should().Equal("Stilion couldn't change what opens .go, .php files. The log has the details.");
            announcer.Messages.Should().BeEmpty();
            Type(page, ".php").IsChecked.Should().BeFalse("the box shows what Windows has");
            Type(page, ".cs").IsChecked.Should().BeTrue("the others go on");
        });
    }

    // --- Windows' settings, and back ---

    [Fact]
    public Task TheButtonOpensWindowsSettings() => WithPage((dialog, page) => {
        List<string> opened = [];
        List<string> errors = [];
        page.OpenAddress = address => {
            opened.Add(address);
            return opened.Count == 1;
        };
        page.ShowError = errors.Add;

        ButtonClicker.Click(page, page.WindowsButton);
        opened.Should().ContainSingle().Which.Should().StartWith("ms-settings:defaultapps");
        errors.Should().BeEmpty();

        ButtonClicker.Click(page, page.WindowsButton);
        errors.Should().Equal("Windows couldn't open its settings.");
    });

    // Stilion's own page there has only the types Stilion is registered for.
    [Fact]
    public Task TheButtonOpensAPageThatHasTheTypeLastRefused() {
        const string general = "ms-settings:defaultapps";
        registry.OwnList[".txt"] = $"{App.ProgIdPrefix}PlainText";
        registry.Choices[".txt"] = Notepad;
        registry.Choices[".log"] = Notepad;
        registry.Choices[".foo"] = Notepad;
        return WithPage((dialog, page) => {
            List<string> opened = [];
            page.OpenAddress = address => {
                opened.Add(address);
                return true;
            };
            var own = registry.OwnList.Count > 0 && Environment.OSVersion.Version.Build >= 22000
                ? $"{general}?registeredAppUser=Stilion"
                : general;

            Open().Should().Be(own, "nothing was refused");
            PressSpace(page, Type(page, ".log").Item);
            Open().Should().Be(general);
            PressSpace(page, Type(page, ".txt").Item);
            Open().Should().Be(own, "its list has that one");
            PressSpace(page, Kind(page, "PlainText").Item);
            Open().Should().Be(general, "one of the two isn't there");

            PressSpace(page, Type(page, ".txt").Item);
            page.Others.ChangeValue("foo");
            ButtonClicker.Click(dialog, dialog.ApplyButton);
            problems.Should().ContainSingle();
            Open().Should().Be(general);

            string Open() {
                ButtonClicker.Click(page, page.WindowsButton);
                return opened[^1];
            }
        });
    }

    [Fact]
    public Task ComingBackReadsAgainWhatTheUserDidntChange() {
        registry.Choices[".txt"] = Notepad;
        registry.OwnList[".foo"] = FileKindCatalog.OtherProgId;
        return WithPage((dialog, page) => {
            var tree = page.Tree.Control;
            var kind = Kind(page, "PlainText");
            tree.SetFocus();
            tree.Expand(kind.Item);
            PressSpace(page, Type(page, ".log").Item);
            tree.SelectItem(Type(page, ".txt").Item);
            InteropMethods.SendMessage(dialog.NativeHandle, Win32Messages.WmActivate, 0, 0);

            // In Windows' settings meanwhile.
            registry.Choices[".txt"] = $"{App.ProgIdPrefix}PlainText";
            registry.Registered[".log"] = [VisualStudio];
            registry.Registered[".cs"] = [VisualStudio];
            registry.Choices[".foo"] = Notepad;
            InteropMethods.SendMessage(dialog.NativeHandle, Win32Messages.WmActivate, Win32Messages.Activated, 0);

            TextOf(page, ".txt").Should().Be(".txt");
            Type(page, ".txt").IsChecked.Should().BeTrue();
            TextOf(page, ".cs").Should().Be(".cs, Visual Studio");
            Type(page, ".log").IsChecked.Should().BeTrue("the user's change stays");
            TextOf(page, ".log").Should().Be(".log");
            StateOf(page, kind.Item).Should().Be(TreeCheckState.Checked);
            tree.Selection.Should().Be(Type(page, ".txt").Item);
            tree.IsExpanded(kind.Item).Should().BeTrue();
            tree.HasFocus.Should().BeTrue();
            page.Others.Value.Should().BeEmpty();
            registry.Writes.Should().BeEmpty();
            announcer.Messages.Should().BeEmpty();
        });
    }

    [Fact]
    public Task ComingBackKeepsWhatTheUserTypedInTheField() {
        registry.OwnList[".foo"] = FileKindCatalog.OtherProgId;
        return WithPage((dialog, page) => {
            page.Others.ChangeValue(".foo .ba");
            InteropMethods.SendMessage(dialog.NativeHandle, Win32Messages.WmActivate, 0, 0);
            InteropMethods.SendMessage(dialog.NativeHandle, Win32Messages.WmActivate, Win32Messages.Activated, 0);

            page.Others.Value.Should().Be(".foo .ba");
        });
    }

    // --- A copy that isn't installed ---

    [Fact]
    public Task ACopyThatIsntInstalledShowsWhyNothingCanBeChanged() {
        registry.Registered[".cs"] = [$"{App.ProgIdPrefix}CSharp"];
        return WithPage((dialog, page) => {
            const string reason = "This copy of Stilion isn't installed, so it can't change which files Stilion opens.";
            page.Reason!.Label.Replace('\n', ' ').Should().Be(reason);
            page.Reason.Position.Y.Should().BeLessThan(page.TreeLabel.Position.Y);
            page.Tree.Control.IsEnabled.Should().BeFalse();
            page.Others.IsEnabled.Should().BeFalse();
            page.WindowsButton.IsEnabled.Should().BeTrue();
            Type(page, ".cs").IsChecked.Should().BeTrue("the installed copy opens it");
            NoteOf(page).Should().BeEmpty();
            dialog.ShowPage(dialog.General);
            dialog.ShowPage(page);
            announcer.Messages.Should().Equal([reason, reason], "neither the line nor the tree can have the focus");

            dialog.Apply().Should().BeTrue();
            registry.Writes.Should().BeEmpty();
            problems.Should().BeEmpty();
        }, InstallationScope.None);
    }

    // Said before the dialog shows, it would be lost in what the screen reader says of the dialog.
    [Fact]
    public Task ADialogThatOpensOnThePageSaysItOnlyOnceShown() => WithPage(async (dialog, page) => {
        dialog.OpenOn(page);

        dialog.Pages.SelectedIndex.Should().Be(4);
        announcer.Messages.Should().BeEmpty();
        await Gui.WaitUntil(() => announcer.Messages.Count > 0);
        announcer.Messages.Should().ContainSingle().Which.Should().StartWith("This copy of Stilion isn't installed");
    }, InstallationScope.None, isChosen: false);

    // --- What Windows makes for the tree ---

    // Windows leaves the pictures of the boxes to the app, and wxWidgets doesn't know of them.
    [Fact]
    public Task ATreeThatGoesTakesThePicturesOfItsBoxesAlong() => Gui.Run(() => {
        const int count = 50;
        Frame frame = new(null, nameof(AssociationsSettingsPageTests));
        try {
            MakeTree();
            var before = NativeMethods.CountGdiObjects();
            for (var index = 0; index < count; index++) {
                MakeTree();
            }

            NativeMethods.CountGdiObjects().Should().BeLessThan(before + (count / 2), "each leaves at least one bitmap otherwise");
        } finally {
            frame.Destroy();
        }

        void MakeTree() {
            AssociationTree tree = new(frame);
            InteropMethods.SendMessage(tree.Control.NativeHandle, TreeView.GetImageList, TreeView.StateImages, 0)
                .Should().NotBe(0, "or there is nothing to free");
            tree.Control.Destroy();
        }
    });

    // --- Right to left ---

    [Fact]
    public Task InHebrewTheTreeReadsLeftToRightWithNoMarksInIt() {
        registry.Registered[".cs"] = [VisualStudio];
        return WithPage((_, page) => {
            (InteropMethods.GetWindowLongPtr(page.Tree.Control.NativeHandle, NativeWindowStyle.GwlStyle) & TreeView.RtlReading)
                .Should().NotBe(0);
            PressSpace(page, Type(page, ".cs").Item);
            TextOf(page, ".cs").Should().Be(".cs, Visual Studio", "with no mark");
        }, language: "he");
    }
}
