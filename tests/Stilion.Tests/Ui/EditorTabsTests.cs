using System.Text;
using AwesomeAssertions;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Utils.Constants;
using WxKit;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// The main window's documents in tabs: File, New and Close Tab, asking to save, the empty area,
/// opening a file in a tab of its own or switching to it, and the Window menu's list.
/// </summary>
public sealed class EditorTabsTests: IDisposable {
    /// <summary>The size the window is shown at, in device-independent pixels.</summary>
    private static readonly Size WindowSize = new(800, 600);


    /// <summary>A folder of this test class's own, for files to open and save.</summary>
    private readonly string folder = Path.Combine(
        AppContext.BaseDirectory,
        "EditorTabsTests",
        Guid.NewGuid().ToString("N")
    );

    public EditorTabsTests() {
        Directory.CreateDirectory(folder);
        // The search for .editorconfig files stops here, rather than finding the repository's.
        File.WriteAllText(Path.Combine(folder, ".editorconfig"), "root = true\n");
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    /// <summary>
    /// Shows a main window at a fixed size, whose Save Changes question fails the test unless the
    /// test answers it, runs <paramref name="body"/>, and destroys the window.
    /// </summary>
    private static Task WithWindow(Func<MainWindow, Task> body) => Gui.Run(async () => {
        var window = MainWindowBuilder.Build();
        try {
            window.Size = window.FromDip(WindowSize);
            window.Tabs.AskToSave = name => throw new InvalidOperationException($"Asked to save {name}.");
            window.ChooseSavePath = (_, name) => throw new InvalidOperationException($"Asked where to save {name}.");
            MainWindowBuilder.ShowInBackground(window);
            await body(window);
        } finally {
            window.Destroy();
        }
    });

    private static Task WithWindow(Action<MainWindow> body) => WithWindow(window => {
        body(window);
        return Task.CompletedTask;
    });

    /// <summary>Writes <paramref name="text"/> to <paramref name="name"/> in the test's folder, as UTF-8; returns its path.</summary>
    private string WriteFile(string name, string text) {
        var path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    /// <summary>The labels of the window's tabs, in order.</summary>
    private static List<string> TabLabels(MainWindow window) =>
        [.. Enumerable.Range(0, window.Tabs.Book.Pages.Count).Select(window.Tabs.Book.GetPageText)];

    /// <summary>Records each question the window asks before a tab closes, answering <paramref name="answer"/>.</summary>
    private static List<string> AnswerSaveChanges(MainWindow window, SaveChangesAnswer answer) {
        List<string> asked = [];
        window.Tabs.AskToSave = name => {
            asked.Add(name);
            return answer;
        };
        return asked;
    }

    [Fact]
    public Task AnArrowInTheTabStripLeavesTheFocusThereAndAClickGivesItToTheEditor() => WithWindow(window => {
        var first = window.Tabs.Current!;
        var second = window.Tabs.AddUntitled();
        window.Tabs.Current.Should().BeSameAs(second);
        window.Tabs.Book.SetFocus();

        KeyPresser.PressKey(window.Tabs.Book.NativeHandle, KeyPresser.Left);

        window.Tabs.Current.Should().BeSameAs(first, "the arrow chose the tab before");
        Window.FindFocus().Should().BeSameAs(window.Tabs.Book, "the user goes on through the tabs");

        // A click changes the tab with the left button down.
        KeyPresser.PressKeyWithLeftButtonDown(window.Tabs.Book.NativeHandle, KeyPresser.Right);

        window.Tabs.Current.Should().BeSameAs(second);
        Window.FindFocus().Should().BeSameAs(second.Editor, "a tab clicked gives its editor the focus");
    });

    [Fact]
    public Task StartsWithOneUntitledDocument() => WithWindow(window => {
        window.Tabs.Count.Should().Be(1);
        window.Tabs.Current.Should().BeSameAs(window.Page);
        TabLabels(window).Should().Equal("Untitled 1");
        window.Page.DocumentName.Should().Be("Untitled 1");
        MsaaReader.Read(window.Editor.NativeHandle, ObjectId.Client).Name.Should().Be("Untitled 1");
        window.Tabs.EmptyArea.IsShown.Should().BeFalse();
        window.Tabs.Book.IsShown.Should().BeTrue();
    });

    [Fact]
    public Task NewAddsANumberedUntitledDocumentAndMakesItCurrent() => WithWindow(async window => {
        window.Commands.Run(CommandId.New).Should().BeTrue();
        window.Commands.Run(CommandId.New).Should().BeTrue();

        TabLabels(window).Should().Equal("Untitled 1", "Untitled 2", "Untitled 3");
        window.Page.DocumentName.Should().Be("Untitled 3");
        window.Title.Should().Be($"Untitled 3 - {App.Name}");
        MsaaReader.Read(window.Editor.NativeHandle, ObjectId.Client).Name.Should().Be("Untitled 3");

        // The lowest number no open document has.
        (await window.Tabs.CloseAsync(window.Tabs.Pages[1])).Should().BeTrue();
        window.Commands.Run(CommandId.New);
        TabLabels(window).Should().Equal("Untitled 1", "Untitled 3", "Untitled 2");
    });

    // The session's tabs restored behind the current one, with the window shown, go in at their places.
    [Fact]
    public Task InsertsAPageAtItsPlaceWithoutMakingItCurrentOrTakingTheFocus() => WithWindow(window => {
        var first = window.Page;
        window.Tabs.Select(first);
        List<int> currentChanges = [];
        window.Tabs.CurrentChanged += (_, _) => currentChanges.Add(window.Tabs.Count);

        var before = window.Tabs.Insert(0);
        var after = window.Tabs.Insert(2);
        var between = window.Tabs.Insert(1);

        window.Tabs.Pages.Should().Equal(before, between, first, after);
        TabLabels(window).Should().Equal("Untitled 2", "Untitled 4", "Untitled 1", "Untitled 3");
        window.Tabs.Current.Should().BeSameAs(first);
        window.Tabs.Book.SelectedIndex.Should().Be(2, "the notebook shows the same page, now third");
        Window.FindFocus().Should().BeSameAs(first.Editor);
        currentChanges.Should().BeEmpty();
        window.Tabs.RecentlyUsed[0].Should().BeSameAs(first);
        ((Action)(() => window.Tabs.Insert(-1))).Should().Throw<ArgumentOutOfRangeException>();
        ((Action)(() => window.Tabs.Insert(5))).Should().Throw<ArgumentOutOfRangeException>();
    });

    [Fact]
    public Task PutsAnAsteriskOnAModifiedDocumentsTab() => WithWindow(window => {
        List<int> changes = [];
        window.Tabs.PagesChanged += (_, _) => changes.Add(window.Tabs.Count);

        window.Editor.WriteText("x");
        window.Editor.WriteText("y");

        TabLabels(window).Should().Equal("*Untitled 1");
        changes.Should().ContainSingle("the label changes once, as the document becomes modified");
        window.Title.Should().Be($"*Untitled 1 - {App.Name}");
    });

    [Fact]
    public Task ClosesAnUnmodifiedTabWithoutAsking() => WithWindow(window => {
        window.Commands.Run(CommandId.New);
        var first = window.Tabs.Pages[0];

        window.Commands.Run(CommandId.CloseTab).Should().BeTrue();

        window.Tabs.Pages.Should().Equal(first);
        window.Tabs.Current.Should().BeSameAs(first);
        window.Title.Should().Be($"Untitled 1 - {App.Name}");
        Gui.TakeUnhandled().Should().BeEmpty("nothing asked to save");
    });

    [Fact]
    public Task CancelKeepsAModifiedTabAsItWas() => WithWindow(async window => {
        var asked = AnswerSaveChanges(window, SaveChangesAnswer.Cancel);
        var page = window.Page;
        window.Editor.WriteText("keep me");

        (await window.Tabs.CloseAsync(page)).Should().BeFalse();

        asked.Should().Equal("Untitled 1");
        window.Tabs.Pages.Should().Equal(page);
        page.Editor.Value.Should().Be("keep me");
        page.Document.IsModified.Should().BeTrue();
    });

    [Fact]
    public Task DontSaveClosesAModifiedTabAndLeavesTheFileAsItWas() => WithWindow(async window => {
        var path = WriteFile("notes.txt", "on disk\n");
        await window.OpenAsync(path);
        var asked = AnswerSaveChanges(window, SaveChangesAnswer.DontSave);
        window.Editor.WriteText("changed ");

        window.Commands.Run(CommandId.CloseTab).Should().BeTrue();
        await Gui.WaitUntil(() => window.Tabs.Count == 0);

        asked.Should().Equal("notes.txt");
        File.ReadAllText(path).Should().Be("on disk\n");
    });

    [Theory]
    [InlineData('W')]
    [InlineData(KeyPresser.F4)]
    public Task CtrlWAndCtrlF4CloseTheTabFromTheEditor(int key) => WithWindow(async window => {
        window.Commands.Run(CommandId.New);
        var first = window.Tabs.Pages[0];

        await KeyPresser.PostWithControl(window.Editor.NativeHandle, key, () => window.Tabs.Count < 2);

        window.Tabs.Pages.Should().Equal(first);
        window.IsDisposed.Should().BeFalse("the key closes the tab alone");
    });

    [Theory]
    [InlineData('W')]
    [InlineData(KeyPresser.F4)]
    public Task CtrlWAndCtrlF4CloseTheTabFromAPanesTextField(int key) => WithWindow(async window => {
        window.Commands.Run(CommandId.New);
        var first = window.Tabs.Pages[0];
        window.Commands.Run(CommandId.Search);
        var field = window.SearchPane.QueryField!;
        await Gui.WaitUntil(() => field.HasFocus);

        await KeyPresser.PostWithControl(field.NativeHandle, key, () => window.Tabs.Count < 2);

        window.Tabs.Pages.Should().Equal(first);
        window.PanelSplitter.IsPaneShown.Should().BeTrue("the key closes the tab, not the pane");
    });

    [Theory]
    [InlineData('W')]
    [InlineData(KeyPresser.F4)]
    public Task CtrlWAndCtrlF4AskAboutUnsavedChanges(int key) => WithWindow(async window => {
        var asked = AnswerSaveChanges(window, SaveChangesAnswer.Cancel);
        var page = window.Page;
        window.Editor.WriteText("keep me");

        await KeyPresser.PostWithControl(window.Editor.NativeHandle, key, () => asked.Count > 0);

        asked.Should().Equal("Untitled 1");
        window.Tabs.Pages.Should().Equal(page);
        page.Editor.Value.Should().Be("keep me");

        AnswerSaveChanges(window, SaveChangesAnswer.DontSave);
        await KeyPresser.PostWithControl(window.Editor.NativeHandle, key, () => window.Tabs.Count == 0);
    });

    [Fact]
    public Task SaveWritesTheFileThenClosesTheTab() => WithWindow(async window => {
        var path = WriteFile("notes.txt", "on disk\r\n");
        await window.OpenAsync(path);
        var asked = AnswerSaveChanges(window, SaveChangesAnswer.Save);
        window.Editor.Select(0..0);
        window.Editor.WriteText("saved, ");

        (await window.Tabs.CloseAsync(window.Page)).Should().BeTrue();

        asked.Should().Equal("notes.txt");
        File.ReadAllBytes(path).Should().Equal(Encoding.UTF8.GetBytes("saved, on disk\r\n"), "the file's line endings stay");
        window.Tabs.Count.Should().Be(0);
    });

    [Fact]
    public Task SaveAsksWhereToSaveAnUntitledDocument() => WithWindow(async window => {
        AnswerSaveChanges(window, SaveChangesAnswer.Save);
        var path = Path.Combine(folder, "new.cs");
        List<string> askedWhere = [];
        window.ChooseSavePath = (_, name) => {
            askedWhere.Add(name);
            return path;
        };
        window.Editor.WriteText("class A {}\n");

        (await window.Tabs.CloseAsync(window.Page)).Should().BeTrue();

        askedWhere.Should().Equal("Untitled 1");
        File.ReadAllText(path).Should().Be("class A {}\n");
    });

    [Fact]
    public Task KeepsTheTabWhenWhereToSaveIsCanceled() => WithWindow(async window => {
        AnswerSaveChanges(window, SaveChangesAnswer.Save);
        window.ChooseSavePath = (_, _) => null;
        window.Editor.WriteText("keep me");

        (await window.Tabs.CloseAsync(window.Page)).Should().BeFalse();

        window.Tabs.Count.Should().Be(1);
        window.Editor.Value.Should().Be("keep me");
        window.Page.Document.IsModified.Should().BeTrue();
    });

    [Fact]
    public Task KeepsTheTabAndTheTextWhenSavingFails() => WithWindow(async window => {
        AnswerSaveChanges(window, SaveChangesAnswer.Save);
        List<string> errors = [];
        window.ShowError = errors.Add;
        window.ChooseSavePath = (_, _) => Path.Combine(folder, "missing", "new.txt");
        window.Editor.WriteText("keep me");

        (await window.Tabs.CloseAsync(window.Page)).Should().BeFalse();

        errors.Should().ContainSingle().Which.Should().StartWith("Stilion couldn't save new.txt");
        window.Tabs.Count.Should().Be(1);
        window.Editor.Value.Should().Be("keep me");
        window.Page.Document.IsModified.Should().BeTrue();
        window.Page.Document.IsUntitled.Should().BeTrue();
    });

    [Fact]
    public Task SavingNamesTheTabAfterTheFileAndClearsItsAsterisk() => WithWindow(async window => {
        var path = Path.Combine(folder, "named.cs");
        window.ChooseSavePath = (_, _) => path;
        window.Editor.WriteText("class A {}\n");

        (await window.Documents.SaveAsync(window.Page)).Should().BeTrue();

        TabLabels(window).Should().Equal("named.cs");
        window.Title.Should().Be($"named.cs - {App.Name}");
        window.Page.Document.IsModified.Should().BeFalse();
        window.Page.LanguageName.Should().Be("C#");
        MsaaReader.Read(window.Editor.NativeHandle, ObjectId.Client).Name.Should().Be("named.cs");
    });

    // The question is Windows' own dialog, which Escape closes as Cancel.
    [Fact]
    public Task EscapeInTheQuestionCancels() => WithWindow(async window => {
        window.Tabs.AskToSave = name => SaveChangesDialog.Ask(window, name);
        window.Editor.WriteText("keep me");
        var escape = DialogCloser.PressWhenShown(KeyPresser.Escape, TimeSpan.FromSeconds(5));

        var closed = await window.Tabs.CloseAsync(window.Page);

        (await escape).Should().BeTrue("the question was shown");
        closed.Should().BeFalse("Escape is Cancel");
        window.Tabs.Count.Should().Be(1);
        window.Editor.Value.Should().Be("keep me");
    });

    [Fact]
    public Task MapsTheQuestionsButtonsToItsAnswers() => Gui.Run(() => {
        SaveChangesDialog.ToAnswer(StandardId.Yes).Should().Be(SaveChangesAnswer.Save);
        SaveChangesDialog.ToAnswer(StandardId.No).Should().Be(SaveChangesAnswer.DontSave);
        SaveChangesDialog.ToAnswer(StandardId.Cancel).Should().Be(SaveChangesAnswer.Cancel);
        SaveChangesDialog.Question("notes.txt").Should().Be("Save changes to notes.txt?");
    });

    [Fact]
    public Task ClosingTheLastTabLeavesAnAreaThatSaysHowToOpenAFile() => WithWindow(window => {
        window.Commands.Run(CommandId.CloseTab).Should().BeTrue();

        window.Tabs.Count.Should().Be(0);
        window.Tabs.Current.Should().BeNull();
        window.Tabs.Book.IsShown.Should().BeFalse();
        window.Tabs.EmptyArea.IsShown.Should().BeTrue();
        window.Title.Should().Be(App.Name);
        var info = AccessibilityInfo.Of(window.Tabs.EmptyArea);
        info.Name.Should().Be(
            "No file is open. Press Ctrl+N for a new file, or Ctrl+O to open one.",
            info.ToString()
        );
        Enum.GetValues<StatusBarField>().Select(window.GetStatusText).Should().OnlyContain(text => text.Length == 0);
        window.Commands.Find(CommandId.CloseTab)!.CanRun.Should().BeFalse();
        window.Commands.Find(CommandId.Cut)!.CanRun.Should().BeFalse();
        window.Commands.Find(CommandId.SelectAll)!.CanRun.Should().BeFalse();
        var page = () => window.Page;
        page.Should().Throw<InvalidOperationException>();

        window.Commands.Run(CommandId.New).Should().BeTrue();

        window.Tabs.EmptyArea.IsShown.Should().BeFalse();
        window.Tabs.Book.IsShown.Should().BeTrue();
        window.Title.Should().Be($"Untitled 1 - {App.Name}");
        window.GetStatusText(StatusBarField.Position).Should().Be("Line 1, column 1");
    });

    [Fact]
    public Task ClosingATabMakesTheOneUsedBeforeItCurrent() => WithWindow(async window => {
        var first = window.Page;
        window.Commands.Run(CommandId.New);
        var second = window.Page;
        window.Commands.Run(CommandId.New);
        window.Tabs.Select(first);
        window.Tabs.Select(window.Tabs.Pages[2]);

        (await window.Tabs.CloseAsync(window.Page)).Should().BeTrue();

        window.Tabs.Current.Should().BeSameAs(first, "it was used last before the one that closed");
        window.Tabs.Pages.Should().Equal(first, second);
        window.Tabs.RecentlyUsed.Should().Equal(first, second);
    });

    [Fact]
    public Task OpensAFileOnTheTabOfAnUntouchedUntitledDocument() => WithWindow(async window => {
        var untitled = window.Page;

        await window.OpenAsync(WriteFile("a.txt", "a\n"));

        window.Tabs.Count.Should().Be(1);
        window.Page.Should().BeSameAs(untitled);
        TabLabels(window).Should().Equal("a.txt");
    });

    [Fact]
    public Task OpensAFileOnATabOfItsOwnWhenTheCurrentDocumentIsChanged() => WithWindow(async window => {
        window.Editor.WriteText("typed");

        await window.OpenAsync(WriteFile("a.txt", "a\n"));

        TabLabels(window).Should().Equal("*Untitled 1", "a.txt");
        window.Tabs.Current.Should().BeSameAs(window.Tabs.Pages[1]);
        window.Editor.Value.Should().Be("a\n");
        window.Title.Should().Be($"a.txt - {App.Name}");
    });

    [Fact]
    public Task OpeningAFileAlreadyOpenSwitchesToItsTab() => WithWindow(async window => {
        var a = WriteFile("a.txt", "a\n");
        await window.OpenAsync(a);
        var first = window.Page;
        await window.OpenAsync(WriteFile("b.txt", "b\n"));
        first.Editor.WriteText("changed ");

        // Written another way: Windows' paths don't tell case apart.
        await window.OpenAsync(a.ToUpperInvariant());

        window.Tabs.Count.Should().Be(2);
        window.Tabs.Current.Should().BeSameAs(first);
        first.Editor.Value.Should().Be("changed a\n", "the open document stays as it is, not read again");
        window.Title.Should().Be($"*a.txt - {App.Name}");
    });

    [Fact]
    public Task ListsTheOpenDocumentsOnTheWindowMenu() => WithWindow(async window => {
        await window.OpenAsync(WriteFile("a&b.txt", "a\n"));
        window.Commands.Run(CommandId.New);
        window.Editor.WriteText("x");

        var menu = window.WindowMenu.Menu!;
        menu.Items.Where(item => !item.IsSeparator).Select(item => item.Label).Should().Equal(
            "&Next Tab\tCtrl+Tab",
            "&Previous Tab\tCtrl+Shift+Tab",
            "&1 a&&b.txt\tAlt+1",
            "&2 *Untitled 1\tAlt+2"
        );
        window.WindowMenu.FileItems.Select(item => item.IsChecked).Should().Equal(false, true);
        window.MenuBar!.FindItem(WindowMenu.FirstFileId)!.Label.Should().Be("&1 a&&b.txt\tAlt+1");

        window.ProcessCommand(WindowMenu.FirstFileId).Should().BeTrue();

        window.Tabs.Current.Should().BeSameAs(window.Tabs.Pages[0]);
        window.WindowMenu.FileItems.Select(item => item.IsChecked).Should().Equal(true, false);
        window.Title.Should().Be($"a&b.txt - {App.Name}");

        await window.Tabs.CloseAsync(window.Tabs.Pages[0]);

        window.WindowMenu.Menu!.Items.Where(item => !item.IsSeparator).Select(item => item.Label)
            .Should().EndWith("&1 *Untitled 1\tAlt+1");
        window.WindowMenu.FileItems.Should().ContainSingle().Which.IsChecked.Should().BeTrue();
        window.MenuBar!.FindItem(WindowMenu.FirstFileId + 1).Should().BeNull();
    });

    [Fact]
    public Task TheWindowMenuListsNoDocumentOnceEveryTabIsClosedAndListsTheNext() => WithWindow(async window => {
        var menu = window.WindowMenu.Menu!;
        var withOne = menu.Items.Count;

        await window.Tabs.CloseAsync(window.Page);

        window.WindowMenu.FileItems.Should().BeEmpty();
        menu.Items.Should().HaveCount(withOne - 2, "the document's item goes, and the separator before it");
        menu.Items[^1].IsSeparator.Should().BeFalse();

        window.Commands.Run(CommandId.New);

        window.WindowMenu.Menu.Should().BeSameAs(menu, "the menu is never built again");
        menu.Items.Should().HaveCount(withOne);
        menu.Items[^2].IsSeparator.Should().BeTrue();
        menu.Items[^1].Label.Should().Be("&1 Untitled 1\tAlt+1");
        window.ProcessCommand(WindowMenu.FirstFileId).Should().BeTrue();
    });

    [Fact]
    public Task NumbersTheFirstNineDocumentsAndTheTenth() => Gui.Run(() => {
        WindowMenu.ItemText(0, "a.cs").Should().Be("&1 a.cs\tAlt+1");
        WindowMenu.ItemText(8, "i.cs").Should().Be("&9 i.cs\tAlt+9");
        WindowMenu.ItemText(9, "j.cs").Should().Be("1&0 j.cs");
        WindowMenu.ItemText(10, "*k.cs").Should().Be("*k.cs");
    });

    [Fact]
    public Task ListsMoreDocumentsThanHaveShortcuts() => WithWindow(window => {
        for (var i = 0; i < 11; i++) {
            window.Commands.Run(CommandId.New);
        }

        var items = window.WindowMenu.FileItems;
        items.Should().HaveCount(12);
        items[8].Label.Should().Be("&9 Untitled 9\tAlt+9");
        items[9].Label.Should().Be("1&0 Untitled 10");
        items[11].Label.Should().Be("Untitled 12");
        items.Count(item => item.IsChecked).Should().Be(1);
        items[11].IsChecked.Should().BeTrue();
    });

    // Closing several tabs in turn, the caller puts the focus where it goes at the end: an editor that
    // took it on the way would be read by a screen reader.
    [Fact]
    public Task ClosingTabsWithoutMovingTheFocusGivesItToNoEditorOnTheWay() => WithWindow(async window => {
        window.Commands.Run(CommandId.New);
        window.Commands.Run(CommandId.New);
        await Gui.WaitUntil(() => Window.FindFocus() == window.Editor);
        List<string> focused = [];
        foreach (var page in window.Tabs.Pages) {
            page.Editor.GotFocus += (_, e) => {
                e.Skip();
                focused.Add(page.DocumentName);
            };
        }

        foreach (var page in window.Tabs.Pages.Reverse().Take(2).ToList()) {
            await window.Tabs.CloseAsync(page, moveFocus: false);
        }

        await Task.Delay(200);
        window.Tabs.Count.Should().Be(1);
        focused.Should().BeEmpty();
    });

    [Fact]
    public Task ClosingATabFromOutsideTheTabsLeavesTheFocusWhereItIs() => WithWindow(async window => {
        window.Commands.Run(CommandId.New);
        window.Explorer.Tree.SetFocus();
        await Gui.WaitUntil(() => Window.FindFocus() == window.Explorer.Tree);

        window.Tabs.CloseKeepingFocus(window.Page);
        await Task.Delay(200);

        window.Tabs.Count.Should().Be(1);
        window.Tabs.Current.Should().BeSameAs(window.Tabs.Pages[0]);
        Window.FindFocus().Should().BeSameAs(window.Explorer.Tree);
    });

    [Fact]
    public Task KeepsTheFocusInTheEditorOfTheCurrentTab() => WithWindow(async window => {
        // The window's own focus, which the system gives a window in the background too.
        await Gui.WaitUntil(() => Window.FindFocus() == window.Editor);

        window.Commands.Run(CommandId.New);
        await Gui.WaitUntil(() => Window.FindFocus() == window.Editor);
        window.Tabs.Select(window.Tabs.Pages[0]);
        await Gui.WaitUntil(() => Window.FindFocus() == window.Tabs.Pages[0].Editor);
        window.ProcessCommand(WindowMenu.FirstFileId + 1).Should().BeTrue();
        await Gui.WaitUntil(() => Window.FindFocus() == window.Tabs.Pages[1].Editor);

        await window.Tabs.CloseAsync(window.Page);
        await Gui.WaitUntil(() => Window.FindFocus() == window.Tabs.Pages[0].Editor);
        await window.Tabs.CloseAsync(window.Page);
        await Gui.WaitUntil(() => Window.FindFocus() == window.Tabs.EmptyArea);
    });

    [Fact]
    public Task RejectsAPageOfAnotherWindow() => Gui.Run(async () => {
        var window = MainWindowBuilder.Build();
        var other = MainWindowBuilder.Build();
        try {
            var close = () => window.Tabs.CloseAsync(other.Page);
            await close.Should().ThrowAsync<ArgumentException>();
            ((Action)(() => window.Tabs.Select(other.Page))).Should().Throw<ArgumentException>();
        } finally {
            window.Destroy();
            other.Destroy();
        }
    });
}
