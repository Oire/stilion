using AwesomeAssertions;
using Oire.Stilion.Coloring;
using Oire.Stilion.Services;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Tests.Ui;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Commands;
using Oire.Stilion.Ui.Dialogs;
using Oire.Stilion.Ui.Panes;
using Oire.Stilion.Utils;
using Oire.Stilion.Utils.Constants;
using WxKit;
using NativeMethods = Oire.Stilion.Tests.Ui.NativeMethods;

namespace Oire.Stilion.Tests.Localization;

/// <summary>
/// In Hebrew, a name that begins or ends with punctuation, such as <c>.gitignore</c> or <c>C#</c>, shows as it is:
/// the lists of names read left to right and hold the names alone, and other text has a mark
/// (<see cref="RightToLeftText"/>), which never gets into a file, a path, the clipboard, the editor, what is said,
/// or what is typed to find something.
/// </summary>
public sealed class RightToLeftNamesTests: IDisposable {
    private const string Mark = "\u200E";

    private static readonly Size WindowSize = new(800, 600);

    /// <summary>A folder of this test class's own, holding the one it opens.</summary>
    private readonly string top = Path.Combine(
        Path.GetTempPath(),
        "Stilion.Tests",
        nameof(RightToLeftNamesTests),
        Guid.NewGuid().ToString("N")
    );

    private readonly string project;

    public RightToLeftNamesTests() {
        project = Path.Combine(top, "project");
        Directory.CreateDirectory(project);
        File.WriteAllText(Path.Combine(project, ".editorconfig"), "root = true\n");
        File.WriteAllText(Path.Combine(project, "a.cs"), "class A {}\n");
        File.WriteAllText(Path.Combine(project, "z.txt"), "z\n");
    }

    public void Dispose() => Directory.Delete(top, recursive: true);

    /// <summary>Runs <paramref name="body"/> with a main window in Hebrew that has the folder open.</summary>
    private Task WithWindow(Func<MainWindow, CapturingAnnouncer, Task> body) => Gui.Run(async () => {
        using InterfaceLanguageScope scope = new("he");
        CapturingAnnouncer announcer = new();
        var window = MainWindowBuilder.Build(announcer);
        try {
            window.Size = window.FromDip(WindowSize);
            MainWindowBuilder.ShowInBackground(window);
            await window.OpenFolderAsync(project);
            await body(window, announcer);
        } finally {
            window.Destroy();
        }
    });

    private static ExplorerNode Node(MainWindow window, string name) =>
        window.Explorer.RootNode!.Children.Single(child => child.Name == name);

    [Fact]
    public Task TheExplorerHoldsTheNamesAloneAndReadsThemLeftToRight() => WithWindow(async (window, _) => {
        var tree = window.Explorer.Tree;
        var dotted = Node(window, ".editorconfig");

        tree.GetItemText(dotted.Item!.Value).Should().Be(".editorconfig");
        (NativeMethods.GetWindowLongPtr(tree.NativeHandle, NativeMethods.GwlStyle) & TreeView.RtlReading).Should().NotBe(0);

        tree.SetFocus();
        tree.SelectItem(Node(window, "z.txt").Item!.Value);
        KeyPresser.Type(tree.NativeHandle, '.');
        await Gui.WaitUntil(() => tree.Selection == dotted.Item);
    });

    [Fact]
    public Task NoMarkGoesIntoAPathTheClipboardOrTheText() => WithWindow(async (window, announcer) => {
        var dotted = Node(window, ".editorconfig");
        List<string> copied = [];
        window.Explorer.SetClipboardText = text => {
            copied.Add(text);
            return true;
        };

        window.Explorer.CopyPath(dotted, isRelative: false);
        window.Explorer.CopyPath(dotted, isRelative: true);
        await window.OpenFileAsync(window.Workspace!, dotted.Path);

        copied.Should().Equal(Path.Combine(project, ".editorconfig"), ".editorconfig");
        announcer.Messages.Should().Contain($"הנתיב של {Mark}.editorconfig הועתק.");
        var page = window.Tabs.Current!;
        page.Document.Name.Should().Be(".editorconfig");
        page.Document.Path.Should().Be(dotted.Path);
        page.Editor.Value.Should().Be("root = true\n");
        AccessibilityInfo.Of(page.Editor).Name.Should().Be(".editorconfig");
    });

    [Fact]
    public Task TheTabsAreBareAndTheTitleTheWindowMenuAndTheStatusBarHaveMarks() => WithWindow(async (window, _) => {
        await window.OpenFileAsync(window.Workspace!, Node(window, ".editorconfig").Path);
        window.Tabs.Book.GetPageText(window.Tabs.Book.SelectedIndex).Should().Be(".editorconfig");
        (NativeMethods.GetWindowLongPtr(window.Tabs.Book.NativeHandle, NativeWindowStyle.GwlExStyle) & NativeWindowStyle.WsExRtlReading)
            .Should().NotBe(0);
        window.Title.Should().Be($"{Mark}.editorconfig - project - Stilion");
        var item = window.MenuBar!.Menus.SelectMany(static menu => menu.Items)
            .Single(static item => item.Label.Contains(".editorconfig", StringComparison.Ordinal));
        item.Label.Should().StartWith($"&1 {Mark}.editorconfig");

        await window.OpenFileAsync(window.Workspace!, Node(window, "a.cs").Path);
        window.StatusBar!.GetStatusText((int)StatusBarField.Language).Should().Be("C#" + Mark);
    });

    [Fact]
    public Task WhatFindShowsHasMarksAndWhatIsSaidHasNone() => WithWindow((window, _) => {
        window.ShowText("a\nif (x) {\n", ".txt");
        window.FindReplace.ShowFind();
        var dialog = window.FindReplace.Dialog!;
        dialog.FindField.Value = "#nothing#";

        window.FindReplace.FindNext();

        dialog.Message.Label.Should().Be($"לא נמצא: {Mark}#nothing#{Mark}.");
        dialog.FindField.Value.Should().Be("#nothing#");
        return Task.CompletedTask;
    });

    [Fact]
    public Task TheScreenReaderIsGivenNoMark() => Gui.Run(() => {
        using InterfaceLanguageScope scope = new("he");
        using RecordingBackends backends = new();
        using PrismAnnouncer none = new(
            prism => PrismAnnouncer.CreateInitialized(prism, backends.ScreenReader),
            backends.Registry,
            CollectingLogger()
        );
        CapturingAnnouncer fallback = new();

        new CompositeAnnouncer(none, fallback).Announce($"הפריט {Mark}.gitignore נמחק.", AnnouncementPriority.Medium);

        backends.Spoken.Select(static speech => speech.Text).Should().Equal("הפריט .gitignore נמחק.");
    });

    [Fact]
    public Task TheLanguagesAreFoundByWhatIsTyped() => Gui.Run(() => {
        using InterfaceLanguageScope scope = new("he");
        CodeLanguage[] languages = [
            new GrammarCatalog().Languages.Single(static language => language.Name == "C#"),
            new GrammarCatalog().Languages.Single(static language => language.Name == "C++"),
        ];
        Frame parent = new(null, nameof(RightToLeftNamesTests));
        using LanguageDialog dialog = new(parent, languages, null, new CapturingAnnouncer());
        try {
            dialog.List.Items.Should().Equal("טקסט רגיל", "C#", "C++");
            (NativeMethods.GetWindowLongPtr(dialog.List.NativeHandle, NativeWindowStyle.GwlExStyle) & NativeWindowStyle.WsExRtlReading)
                .Should().NotBe(0);
            dialog.ShowWithoutActivating();
            dialog.List.SetFocus();

            KeyPresser.Type(dialog.List.NativeHandle, 'C');

            dialog.Filter.Value.Should().Be("C");
            dialog.List.Items.Should().Equal("C#", "C++");

            dialog.List.SetFocus();
            KeyPresser.Type(dialog.List.NativeHandle, '#');

            dialog.Filter.Value.Should().Be("C#");
            dialog.List.Items.Should().Equal("C#");
            LanguageDialog.NameOf(languages[0] with { ImportFolder = project }).Should().Be("C# (יובאה)");
        } finally {
            parent.Destroy();
        }
    });

    // Commands with their shortcuts read right to left; files and their folders are bare, and read left to right.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task AListWithAFilterShowsBothTextsWhole(bool isLeftToRight) => Gui.Run(() => {
        using InterfaceLanguageScope scope = new("he");
        Frame parent = new(null, nameof(RightToLeftNamesTests));
        try {
            using FilterListDialog dialog = new(
                parent,
                new FilterListLabels("a", "&b", "&c", "c"),
                [new FilterListItem("הגדרות", "Ctrl+,"), new FilterListItem(".gitignore", ".github")],
                new CapturingAnnouncer(),
                isLeftToRight: isLeftToRight
            );

            dialog.List.Items.Should().Equal(isLeftToRight
                ? ["הגדרות, Ctrl+,", ".gitignore, .github"]
                : [$"הגדרות, Ctrl+,{Mark}", $".gitignore, {Mark}.github"]);
            var style = NativeMethods.GetWindowLongPtr(dialog.List.NativeHandle, NativeWindowStyle.GwlExStyle) & NativeWindowStyle.WsExRtlReading;
            (style != 0).Should().Be(isLeftToRight);
        } finally {
            parent.Destroy();
        }
    });

    // Windows takes a menu item with no mnemonic by its first character, which a mark would be.
    [Fact]
    public Task AMenuItemIsStillTakenByItsFirstCharacter() => Gui.Run(() => {
        using (new InterfaceLanguageScope("he")) {
            MenuText.Named("3024 Night").Should().Be(Mark + "&3024 Night");
            MenuText.Named("Dark+").Should().Be("Dark+" + Mark);
            MenuText.Named("&More").Should().Be(Mark + "&&More");
            MenuText.Numbered(0, ".gitignore", "Alt+1").Should().Be($"&1 {Mark}.gitignore\tAlt+1");
            MenuText.Numbered(12, ".gitignore").Should().Be($"{Mark}&.gitignore");
            RecentMenu.ItemText(0, @"C:\work\.git").Should().Be($@"&1 {Mark}.git בתוך C:\work");
        }

        MenuText.Named("3024 Night").Should().Be("3024 Night");
        MenuText.Numbered(12, ".gitignore").Should().Be(".gitignore");
    });

    [Fact]
    public Task TheThemeChoicesReadLeftToRight() => Gui.Run(() => {
        using InterfaceLanguageScope scope = new("he");

        WindowCatalog.WithDialogs((_, dialog) => {
            if (dialog is SettingsDialog settings) {
                foreach (var choice in (Choice[])[settings.Appearance.LightTheme, settings.Appearance.DarkTheme, settings.Appearance.FixedTheme]) {
                    (NativeMethods.GetWindowLongPtr(choice.NativeHandle, NativeWindowStyle.GwlExStyle) & NativeWindowStyle.WsExRtlReading)
                        .Should().NotBe(0);
                    choice.Items.Should().NotContain(static name => name.Contains(Mark, StringComparison.Ordinal));
                }
            }
        });
    });

    private static Serilog.ILogger CollectingLogger() => Tests.Services.CollectingSink.CreateLogger().Logger;
}
