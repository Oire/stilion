using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Coloring.Tom;
using Oire.Punctum.Ui;
using TextMateSharp.Grammars;
using WxKit;
using App = Oire.Punctum.Utils.Constants.App;

namespace Oire.Punctum.Tests.Ui;

public sealed class SpikeWindowTests {
    private static readonly GrammarCatalog Catalog = new();
    private static readonly IGrammar CSharp = Catalog.FindGrammar(".cs")!;
    private static readonly ThemeColors LightPlus = Catalog.LoadTheme(ThemeName.LightPlus);
    private static readonly ThemeColors DarkPlus = Catalog.LoadTheme(ThemeName.DarkPlus);

    /// <summary>A keyword, an operator in the default color, a comment and a string, on lines that all fit in view.</summary>
    private const string Sample = "class Sample {\n    int sum = a + b; // a comment\n    string text = \"hello\";\n}";

    /// <summary>Shows a spike window, runs <paramref name="body"/>, and destroys the window.</summary>
    private static Task WithWindow(Func<SpikeWindow, Task> body) => Gui.Run(async () => {
        SpikeWindow window = new();
        try {
            window.ShowWithEditorFocused();
            await body(window);
        } finally {
            window.Destroy();
        }
    });

    private static Task WithWindow(Action<SpikeWindow> body) => WithWindow(window => {
        body(window);
        return Task.CompletedTask;
    });

    /// <summary>The runs a fresh tokenizer gives <see cref="Sample"/> in <paramref name="theme"/>.</summary>
    private static IReadOnlyList<ColorRun> RunsOf(ThemeColors theme) {
        LineTokenizer tokenizer = new(CSharp, theme);
        tokenizer.Load(Sample);
        return tokenizer.GetRuns(0, tokenizer.LineCount - 1);
    }

    /// <summary>The colors the editor shows at the start of each of <paramref name="runs"/>.</summary>
    private static List<int> ShownColors(SpikeWindow window, IEnumerable<ColorRun> runs) {
        using var colorizer = TomColorizer.Attach(window.Editor);
        return [.. runs.Select(run => colorizer.GetColor(run.Start))];
    }

    private static Color ToColor(int colorRef) =>
        new((byte)(colorRef & 0xFF), (byte)((colorRef >> 8) & 0xFF), (byte)((colorRef >> 16) & 0xFF));

    [Fact]
    public Task IsNamedAfterTheApp() => WithWindow(window => {
        AccessibilityInfo.Of(window).Name.Should().Be(App.Name);
    });

    [Fact]
    public Task ShowsItsEditorAsATextControl() => WithWindow(window => {
        var editor = AccessibilityInfo.Of(window.Editor);
        editor.Role.Should().Be(AccessibleRole.Text, editor.ToString());
    });

    [Fact]
    public Task GoesAwayWithoutAnUnhandledException() => Gui.Run(async () => {
        SpikeWindow window = new();
        window.ShowWithEditorFocused();

        window.Destroy();
        // wxWidgets destroys a top-level window when it next goes idle.
        await Gui.WaitUntil(() => window.IsDisposed);

        Gui.TakeUnhandled().Should().BeEmpty();
        Gui.TakeAssertions().Should().BeEmpty();
    });

    [Fact]
    public Task GivesEveryMenuAndMenuItemAMnemonicAndEveryItemAShortcut() => WithWindow(window => {
        var bar = window.MenuBar!;
        bar.MenuCount.Should().Be(2);
        for (var position = 0; position < bar.MenuCount; position++) {
            bar.GetMenuLabel(position).Should().Contain("&", "a menu is opened with Alt and its letter");
            foreach (var item in bar.GetMenu(position)!.Items.Where(item => !item.IsSeparator)) {
                var label = item.Label;
                label.Should().MatchRegex("^[^\t]*&[^&\t]", "an item is chosen with its letter");
                label.Should().MatchRegex("\t.+", "an item shows its shortcut");
            }
        }
    });

    [Fact]
    public Task FocusesTheEditorWhenShown() => WithWindow(async window => {
        window.Raise();
        await WaitForFocusOrSkip(window);
    });

    [Fact]
    public Task FocusesTheEditorAfterShowingAFile() => WithWindow(async window => {
        window.Raise();
        await WaitForFocusOrSkip(window);
        window.SetFocus();
        await Gui.WaitUntil(() => Window.FindFocus() != window.Editor);

        window.ShowText(Sample, ".cs");

        await Gui.WaitUntil(() => Window.FindFocus() == window.Editor);
        window.Editor.InsertionPoint.Should().Be(0);
    });

    [Fact]
    public Task OpensAFileWithItsLanguageAndItsName() => WithWindow(window => {
        var folder = Path.Combine(AppContext.BaseDirectory, "SpikeWindowTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try {
            var path = Path.Combine(folder, "sample.php");
            File.WriteAllText(path, "<?php\r\n// a comment\r\n$x = 1;\r\n");

            window.Open(path);

            window.Editor.Value.Should().Be("<?php\n// a comment\n$x = 1;\n");
            window.Editor.IsModified.Should().BeFalse();
            window.Editor.CanUndo.Should().BeFalse();
            window.Title.Should().Be($"sample.php - {App.Name}");
            var comment = window.Editor.Value.IndexOf("//", StringComparison.Ordinal);
            window.Coloring.Colorizer.GetColor(comment).Should().Be(0x008000, "Light+ colors a PHP comment green");
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public Task LeavesAFileWithNoGrammarInTheDefaultColor() => WithWindow(window => {
        window.IsDarkTheme = true;

        window.ShowText(Sample, ".unknown");

        var coloring = () => window.Coloring;
        coloring.Should().Throw<InvalidOperationException>();
        ShownColors(window, RunsOf(DarkPlus)).Should().OnlyContain(color => color == DarkPlus.DefaultForeground);
        window.StatusText.Should().Be("This kind of file has no coloring.");
    });

    [Fact]
    public Task ShowsTheLastColoringTimeInTheStatusBar() => WithWindow(window => {
        window.ShowText(Sample, ".cs");

        window.StatusText.Should().MatchRegex(@"^Colored in \d+[.,]\d ms\.$");
        window.StatusText.Should().Contain(
            window.Coloring.LastColoringTime.TotalMilliseconds.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture)
        );

        window.Editor.SetSelection(0, 0);
        window.Editor.WriteText("x");

        window.StatusText.Should().Contain(
            window.Coloring.LastColoringTime.TotalMilliseconds.ToString("0.0", System.Globalization.CultureInfo.CurrentCulture),
            "typing colors the typed letter, and the status bar tells how long it took"
        );
    });

    [Fact]
    public Task ShowsTheStatusBarToScreenReaders() => WithWindow(window => {
        window.ShowText(Sample, ".cs");

        var statusBar = AccessibilityInfo.Of(window.StatusBar!);
        statusBar.Role.Should().Be(AccessibleRole.StatusBar, statusBar.ToString());
        window.StatusBar!.GetStatusText().Should().StartWith("Colored in");
    });

    [Fact]
    public Task SwitchingToDarkPlusChangesTheColorsTheDefaultColorAndTheBackground() => WithWindow(window => {
        window.ShowText(Sample, ".cs");
        var light = RunsOf(LightPlus);
        var dark = RunsOf(DarkPlus);
        ShownColors(window, light).Should().Equal(light.Select(run => run.Color));
        window.Editor.BackgroundColor.Should().Be(ToColor(LightPlus.DefaultBackground));

        window.ProcessCommand(SpikeWindow.DarkThemeId).Should().BeTrue();

        window.IsDarkTheme.Should().BeTrue();
        window.MenuBar!.FindItem(SpikeWindow.DarkThemeId)!.IsChecked.Should().BeTrue();
        dark.Should().Contain(run => run.Color == DarkPlus.DefaultForeground, "the operators are in the default color");
        ShownColors(window, dark).Should().Equal(dark.Select(run => run.Color));
        window.Editor.BackgroundColor.Should().Be(ToColor(DarkPlus.DefaultBackground));
        DarkPlus.DefaultBackground.Should().NotBe(LightPlus.DefaultBackground);
        window.StatusText.Should().StartWith("Colored in");

        window.ProcessCommand(SpikeWindow.DarkThemeId).Should().BeTrue();

        window.IsDarkTheme.Should().BeFalse();
        window.MenuBar!.FindItem(SpikeWindow.DarkThemeId)!.IsChecked.Should().BeFalse();
        ShownColors(window, light).Should().Equal(light.Select(run => run.Color));
        window.Editor.BackgroundColor.Should().Be(ToColor(LightPlus.DefaultBackground));
    });

    [Fact]
    public Task TurningColoringOffLeavesTheTextInTheDefaultColor() => WithWindow(window => {
        window.ShowText(Sample, ".cs");
        window.IsDarkTheme = true;
        var dark = RunsOf(DarkPlus);
        dark.Should().Contain(run => run.Color != DarkPlus.DefaultForeground);

        window.ProcessCommand(SpikeWindow.ColoringId).Should().BeTrue();

        window.IsColoringOn.Should().BeFalse();
        window.MenuBar!.FindItem(SpikeWindow.ColoringId)!.IsChecked.Should().BeFalse();
        ShownColors(window, dark).Should().OnlyContain(color => color == DarkPlus.DefaultForeground);
        window.Editor.BackgroundColor.Should().Be(ToColor(DarkPlus.DefaultBackground));
        window.StatusText.Should().Be("Coloring is off.");

        window.ProcessCommand(SpikeWindow.ColoringId).Should().BeTrue();

        window.IsColoringOn.Should().BeTrue();
        window.MenuBar!.FindItem(SpikeWindow.ColoringId)!.IsChecked.Should().BeTrue();
        ShownColors(window, dark).Should().Equal(dark.Select(run => run.Color));
    });

    [Fact]
    public Task SwitchingTheThemeOrColoringLeavesTheEditingAlone() => WithWindow(window => {
        window.ShowText(Sample, ".cs");
        var editor = window.Editor;
        editor.SetSelection(6, 6);
        editor.WriteText("Big");
        editor.SetSelection(2, 9);

        window.IsDarkTheme = true;
        window.IsColoringOn = false;
        window.IsColoringOn = true;
        window.IsDarkTheme = false;

        editor.Value.Should().Be(Sample.Insert(6, "Big"));
        editor.SelectionStart.Should().Be(2);
        editor.SelectionLength.Should().Be(7);
        editor.IsModified.Should().BeTrue();
        editor.CanUndo.Should().BeTrue();
        editor.Undo();
        editor.Value.Should().Be(Sample, "only the typing is undone, never a color");
        editor.CanUndo.Should().BeFalse();
    });

    [Fact]
    public Task RejectsMissingArguments() => WithWindow(window => {
        ((Action)(() => window.ShowText(null!, ".cs"))).Should().Throw<ArgumentNullException>();
        ((Action)(() => window.ShowText("", null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => window.Open(""))).Should().Throw<ArgumentException>();
    });

    /// <summary>
    /// Waits until the editor has the focus, or skips the test when the system won't make the
    /// window active, as it lets only the foreground application take the focus.
    /// </summary>
    private static async Task WaitForFocusOrSkip(SpikeWindow window) {
        try {
            await Gui.WaitUntil(() => window.IsActive);
        } catch (TimeoutException) {
            Assert.Skip("The system did not make the test's window active.");
        }

        // The window's own focus, which it keeps when another application is in front; MSAA's
        // focused state follows the system's, which a test run can't count on.
        await Gui.WaitUntil(() => Window.FindFocus() == window.Editor);
    }
}
