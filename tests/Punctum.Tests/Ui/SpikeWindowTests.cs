using System.Text.RegularExpressions;
using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Tests.Accessibility;
using Oire.Punctum.Ui;
using Oire.Punctum.Utils.Constants;
using TextMateSharp.Grammars;
using WxKit;
using App = Oire.Punctum.Utils.Constants.App;

namespace Oire.Punctum.Tests.Ui;

public sealed partial class SpikeWindowTests {
    private static readonly GrammarCatalog Catalog = new();
    private static readonly IGrammar CSharp = Catalog.FindGrammar(".cs")!;
    private static readonly ThemeColors LightPlus = Catalog.LoadTheme(ThemeName.LightPlus);
    private static readonly ThemeColors DarkPlus = Catalog.LoadTheme(ThemeName.DarkPlus);

    /// <summary>
    /// How long to wait for the system to make the test's window active before skipping: well under
    /// <see cref="Gui.Timeout"/>.
    /// </summary>
    private static readonly TimeSpan ActivationTimeout = TimeSpan.FromSeconds(3);

    /// <summary>
    /// A keyword, an operator in the default color, a comment and a string, on lines that all fit
    /// in view.
    /// </summary>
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
        TextColorizer colorizer = new(window.Editor);
        return [.. runs.Select(run => colorizer.GetColor(run.Start))];
    }

    /// <summary>The status bar's first part, for the insertion point on <paramref name="line"/>, from 1.</summary>
    private static string LinePart(int line, int lineCount) => $"Line {line} of {lineCount}. ";

    /// <summary>The status bar's line part, at the start of its text.</summary>
    [GeneratedRegex(@"^Line \d+ of \d+\. ")]
    private static partial Regex LinePartPattern();

    /// <summary>What <paramref name="window"/>'s status bar says of coloring, after the line part.</summary>
    private static string ColoringPart(SpikeWindow window) {
        var match = LinePartPattern().Match(window.StatusText);
        match.Success.Should().BeTrue($"the status bar starts with the line part: {window.StatusText}");
        return window.StatusText[match.Length..];
    }

    /// <summary>
    /// Counts the idle events <paramref name="window"/>'s editor gets, which it handles in the same
    /// pass as the window's own handler.
    /// </summary>
    private static Func<int> CountIdleEvents(SpikeWindow window) {
        var count = 0;
        window.Editor.Idle += (_, e) => {
            e.Skip();
            count++;
        };
        return () => count;
    }

    /// <summary>Where the line <paramref name="line"/>, from 0, starts in <paramref name="text"/>.</summary>
    private static int LineStart(string text, int line) {
        var start = 0;
        for (var i = 0; i < line; i++) {
            start = text.IndexOf('\n', start) + 1;
        }

        return start;
    }

    private static Color ToColor(int colorRef) =>
        new((byte)(colorRef & 0xFF), (byte)((colorRef >> 8) & 0xFF), (byte)((colorRef >> 16) & 0xFF));

    [Fact]
    public Task IsNamedAfterTheApp() => WithWindow(window => {
        AccessibilityInfo.Of(window).Name.Should().Be(App.Name);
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
            window.Page.DocumentName.Should().Be("sample.php");
            MsaaReader.Read(window.Editor.NativeHandle, ObjectId.Client)
                .Name.Should().Be("sample.php", "the editor is named after the file");
            window.StatusText.Should().StartWith(LinePart(1, 4), "the empty line after the last line break counts");
            var comment = window.Editor.Value.IndexOf("//", StringComparison.Ordinal);
            new TextColorizer(window.Editor).GetColor(comment).Should().Be(0x008000, "Light+ colors a PHP comment green");
        } finally {
            Directory.Delete(folder, recursive: true);
        }
    });

    [Fact]
    public Task SaysWhenAFileHasNoColoring() => WithWindow(window => {
        window.ShowText(Sample, ".unknown");

        var coloring = () => window.Coloring;
        coloring.Should().Throw<InvalidOperationException>();
        window.StatusText.Should().Be(LinePart(1, 4) + "This kind of file has no coloring.");
    });

    /// <summary>
    /// The status bar's text for the theme and the time <paramref name="window"/>'s controller took
    /// on loading.
    /// </summary>
    private static string ColoringTimeText(SpikeWindow window) {
        var time = window.Coloring.LastColoring.Total.TotalMilliseconds
            .ToString("0.0", System.Globalization.CultureInfo.CurrentCulture);
        return window.IsDarkTheme ? $"Dark+, colored in {time} ms." : $"Light+, colored in {time} ms.";
    }

    [Fact]
    public Task ShowsTheColoringTimeInTheStatusBarAfterOpeningAFile() => WithWindow(window => {
        window.ShowText(Sample, ".cs");

        window.StatusText.Should().MatchRegex(@"^Line 1 of 4\. Light\+, colored in \d+[.,]\d ms\.$");
        window.StatusText.Should().Be(LinePart(1, 4) + ColoringTimeText(window));
    });

    [Fact]
    public Task ShowsTheLineAndTheLineCountAfterOpeningAFile() => WithWindow(async window => {
        // Far more lines than the view holds, which RichEdit lays out lazily.
        window.ShowText(SampleSources.Build(SampleLanguage.CSharp, 300), ".cs");

        window.StatusText.Should().StartWith(LinePart(1, 300));

        var idles = CountIdleEvents(window);
        await Gui.WaitUntil(() => idles() >= 2);
        window.StatusText.Should().StartWith(LinePart(1, 300), "the count was right from the start");
    });

    [Fact]
    public Task ShowsLine1Of1ForAnEmptyFile() => WithWindow(window => {
        window.ShowText("", ".cs");

        window.StatusText.Should().StartWith(LinePart(1, 1));
    });

    [Fact]
    public Task UpdatesTheLineWhenTheInsertionPointMovesToAnotherLineOrTheLineCountChanges() =>
        WithWindow(async window => {
            window.ShowText(SampleSources.Build(SampleLanguage.CSharp, 300), ".cs");
            var coloring = ColoringPart(window);

            window.Editor.InsertionPoint = LineStart(window.Editor.Value, 10);

            await Gui.WaitUntil(() => window.StatusText.StartsWith(LinePart(11, 300), StringComparison.Ordinal));
            ColoringPart(window).Should().Be(coloring, "only loading changes the coloring part");

            window.Editor.WriteText("\n");

            await Gui.WaitUntil(() => window.StatusText.StartsWith(LinePart(12, 301), StringComparison.Ordinal));
            ColoringPart(window).Should().Be(coloring);
        });

    // Typing colors the typed letters, and scrolling colors the lines that come into view, but a
    // screen reader may announce a change of the status bar, so neither changes it while the
    // insertion point stays on its line.
    [Fact]
    public Task LeavesTheStatusBarAloneWhileTypingWithinALineAndScrolling() =>
        WithWindow(async window => {
            window.ShowText(SampleSources.Build(SampleLanguage.CSharp, 300), ".cs");
            var shown = window.StatusText;
            var coloring = ColoringPart(window);
            var idles = CountIdleEvents(window);

            window.Editor.SetSelection(0, 0);
            for (var keystroke = 0; keystroke < 10; keystroke++) {
                window.Editor.WriteText("x");
            }

            window.Coloring.LastColoring.RunCount.Should().BePositive("the typing was colored");
            var typedIdles = idles();
            await Gui.WaitUntil(() => idles() > typedIdles + 1);
            window.StatusText.Should().Be(shown, "typing within a line leaves the status bar alone");
            ColoringPart(window).Should().Be(coloring);

            var applied = window.Coloring.AppliedRunCount;
            window.Editor.ShowPosition(window.Editor.LastPosition);
            await Gui.WaitUntil(() => window.Coloring.AppliedRunCount > applied);

            window.Editor.InsertionPoint.Should().Be(10, "scrolling leaves the insertion point where it was");
            window.StatusText.Should().Be(shown, "scrolling leaves the status bar alone");
        });

    [Fact]
    public Task UpdatesTheStatusBarWhenTheThemeOrColoringSwitches() => WithWindow(async window => {
        window.ShowText(Sample, ".cs");
        window.Editor.SetSelection(0, 0);
        window.Editor.WriteText("x");
        window.Editor.InsertionPoint = LineStart(window.Editor.Value, 1);
        await Gui.WaitUntil(() => window.StatusText.StartsWith(LinePart(2, 4), StringComparison.Ordinal));
        // Whatever the window puts there differs from this, even a time that rounds the same.
        const string Marker = "Nothing new.";
        window.SetStatusText(Marker);

        window.IsDarkTheme = true;
        window.StatusText.Should().Be(
            LinePart(2, 4) + ColoringTimeText(window),
            "switching the theme colors the text again and keeps the line"
        );
        ColoringPart(window).Should().StartWith("Dark+", "the shortcut says nothing else of the theme");

        window.IsColoringOn = false;
        window.StatusText.Should().Be(LinePart(2, 4) + "Coloring is off.");

        window.IsColoringOn = true;
        window.StatusText.Should().Be(
            LinePart(2, 4) + ColoringTimeText(window),
            "turning coloring on colors the text again"
        );

        window.SetStatusText(Marker);
        window.IsDarkTheme = false;
        window.StatusText.Should().Be(LinePart(2, 4) + ColoringTimeText(window));
        ColoringPart(window).Should().StartWith("Light+");
    });

    [Fact]
    public Task ShowsTheStatusBarToScreenReaders() => WithWindow(window => {
        window.ShowText(Sample, ".cs");

        var statusBar = AccessibilityInfo.Of(window.StatusBar!);
        statusBar.Role.Should().Be(AccessibleRole.StatusBar, statusBar.ToString());
        window.StatusBar!.GetStatusText().Should().StartWith(LinePart(1, 4) + "Light+, colored in");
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
        window.StatusText.Should().StartWith(LinePart(1, 4) + "Dark+, colored in");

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
        window.StatusText.Should().Be(LinePart(1, 4) + "Coloring is off.");

        window.ProcessCommand(SpikeWindow.ColoringId).Should().BeTrue();

        window.IsColoringOn.Should().BeTrue();
        window.MenuBar!.FindItem(SpikeWindow.ColoringId)!.IsChecked.Should().BeTrue();
        ShownColors(window, dark).Should().Equal(dark.Select(run => run.Color));
    });

    [Fact]
    public Task RejectsMissingArguments() => WithWindow(window => {
        ((Action)(() => window.ShowText(null!, ".cs"))).Should().Throw<ArgumentNullException>();
        ((Action)(() => window.Open(""))).Should().Throw<ArgumentException>();
    });

    /// <summary>
    /// Waits until the editor has the focus, or skips the test when the system won't make the
    /// window active, as it lets only the foreground application take the focus.
    /// </summary>
    private static async Task WaitForFocusOrSkip(SpikeWindow window) {
        try {
            // Well within the test's own time, so the test skips rather than timing out.
            await Gui.WaitUntil(() => window.IsActive, ActivationTimeout);
        } catch (TimeoutException) {
            Assert.Skip("The system did not make the test's window active.");
        }

        // The window's own focus, which it keeps when another application is in front; MSAA's
        // focused state follows the system's, which a test run can't count on.
        await Gui.WaitUntil(() => Window.FindFocus() == window.Editor);
    }
}
