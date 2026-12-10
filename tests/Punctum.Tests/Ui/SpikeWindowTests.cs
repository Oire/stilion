using System.Text;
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
        window.ShowText(Sample, ".cs");
        window.IsDarkTheme = true;
        // Text put in with no coloring takes the format of the text it replaces, here a keyword's
        // Dark+ color: the default color must be set, or some of it stays in that color.
        window.Editor.ChangeValue(Sample);
        ShownColors(window, RunsOf(DarkPlus)).Should().Contain(color => color != DarkPlus.DefaultForeground);

        window.ShowText(Sample, ".unknown");

        var coloring = () => window.Coloring;
        coloring.Should().Throw<InvalidOperationException>();
        ShownColors(window, RunsOf(DarkPlus)).Should().OnlyContain(color => color == DarkPlus.DefaultForeground);
        window.StatusText.Should().Be("This kind of file has no coloring.");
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

        window.StatusText.Should().MatchRegex(@"^Light\+, colored in \d+[.,]\d ms\.$");
        window.StatusText.Should().Be(ColoringTimeText(window));
    });

    [Fact]
    public Task LeavesTheStatusBarAloneWhileTypingAndScrolling() =>
        WithWindow(async window => {
            window.ShowText(SampleSources.Build(SampleLanguage.CSharp, 300), ".cs");
            // Whatever the window would put there would differ from this.
            const string Marker = "Nothing new.";
            window.SetStatusText(Marker);

            // Typing colors the typed letters, and scrolling colors the lines that come into view,
            // but a screen reader may announce a change of the status bar, so it doesn't change.
            window.Editor.SetSelection(0, 0);
            for (var keystroke = 0; keystroke < 10; keystroke++) {
                window.Editor.WriteText("x");
            }

            window.Coloring.LastColoring.RunCount.Should().BePositive("the typing was colored");
            var applied = window.Coloring.AppliedRunCount;
            window.Editor.ShowPosition(window.Editor.LastPosition);
            await Gui.WaitUntil(() => window.Coloring.AppliedRunCount > applied);

            window.StatusText.Should().Be(Marker);
        });

    [Fact]
    public Task UpdatesTheStatusBarWhenTheThemeOrColoringSwitches() => WithWindow(window => {
        window.ShowText(Sample, ".cs");
        window.Editor.SetSelection(0, 0);
        window.Editor.WriteText("x");
        // Whatever the window puts there differs from this, even a time that rounds the same.
        const string Marker = "Nothing new.";
        window.SetStatusText(Marker);

        window.IsDarkTheme = true;
        window.StatusText.Should().Be(ColoringTimeText(window), "switching the theme colors the text again");
        window.StatusText.Should().StartWith("Dark+", "the shortcut says nothing else of the theme");

        window.IsColoringOn = false;
        window.StatusText.Should().Be("Coloring is off.");

        window.IsColoringOn = true;
        window.StatusText.Should().Be(ColoringTimeText(window), "turning coloring on colors the text again");

        window.SetStatusText(Marker);
        window.IsDarkTheme = false;
        window.StatusText.Should().Be(ColoringTimeText(window)).And.StartWith("Light+");
    });

    [Fact]
    public Task ShowsTheStatusBarToScreenReaders() => WithWindow(window => {
        window.ShowText(Sample, ".cs");

        var statusBar = AccessibilityInfo.Of(window.StatusBar!);
        statusBar.Role.Should().Be(AccessibleRole.StatusBar, statusBar.ToString());
        window.StatusBar!.GetStatusText().Should().StartWith("Light+, colored in");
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
        window.StatusText.Should().StartWith("Dark+, colored in");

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

    /// <summary>
    /// Deletes <see cref="Sample"/>'s line with a string, a step <see cref="TextCtrl.Undo"/> can bring
    /// back.
    /// </summary>
    private static void DeleteTheStringLine(TextCtrl editor) {
        const string Line = "    string text = \"hello\";\n";
        var start = editor.Value.IndexOf(Line, StringComparison.Ordinal);
        editor.Remove(start, start + Line.Length);
        editor.Value.Should().Be(Sample.Replace(Line, "", StringComparison.Ordinal));
        editor.CanUndo.Should().BeTrue();
    }

    // RichEdit's undo brings the line back in the formats it had when it went, a keyword's and a
    // string's colors among them.
    [Fact]
    public Task UndoingWithColoringOffBringsTextBackInTheDefaultColor() => WithWindow(window => {
        window.ShowText(Sample, ".cs");
        DeleteTheStringLine(window.Editor);

        window.IsColoringOn = false;
        window.Editor.Undo();

        window.Editor.Value.Should().Be(Sample);
        ShownColors(window, RunsOf(LightPlus)).Should().OnlyContain(color => color == LightPlus.DefaultForeground);

        window.Editor.Redo();
        window.Editor.Undo();

        window.Editor.Value.Should().Be(Sample);
        ShownColors(window, RunsOf(LightPlus)).Should().OnlyContain(color => color == LightPlus.DefaultForeground);
    });

    // Light+'s default color, near black, would come back on Dark+'s dark background.
    [Theory]
    [InlineData(".cs")]
    [InlineData(".unknown")]
    public Task UndoingAfterSwitchingToDarkPlusWithNoColoringBringsTextBackInItsDefaultColor(string extension) =>
        WithWindow(window => {
            window.ShowText(Sample, extension);
            DeleteTheStringLine(window.Editor);
            window.IsColoringOn = false;
            window.IsDarkTheme = true;

            window.Editor.Undo();

            window.Editor.Value.Should().Be(Sample);
            LightPlus.DefaultForeground.Should().NotBe(DarkPlus.DefaultForeground);
            ShownColors(window, RunsOf(DarkPlus)).Should().OnlyContain(color => color == DarkPlus.DefaultForeground);
        });

    // Once coloring is back on, the controller alone colors what an undo brings back.
    [Fact]
    public Task UndoingAfterTurningColoringBackOnBringsTextBackInItsColors() => WithWindow(window => {
        window.ShowText(Sample, ".cs");
        window.IsColoringOn = false;
        window.IsColoringOn = true;
        DeleteTheStringLine(window.Editor);

        window.Editor.Undo();

        window.Editor.Value.Should().Be(Sample);
        var light = RunsOf(LightPlus);
        ShownColors(window, light).Should().Equal(light.Select(run => run.Color));
    });

    /// <summary>The name RichEdit registers its rich text clipboard format under (<c>CF_RTF</c>, <c>richedit.h</c>).</summary>
    private const string RichTextFormat = "Rich Text Format";

    /// <summary>The text <see cref="PastedRichText"/> holds, as plain text.</summary>
    private const string PastedText = "red ";

    /// <summary>
    /// <see cref="PastedText"/> as rich text, as Visual Studio, WordPad and Word copy it: red,
    /// highlighted in yellow, bold, italic, in Courier New at 20 points.
    /// </summary>
    private const string PastedRichText =
        @"{\rtf1\ansi\deff0{\fonttbl{\f0 Courier New;}}{\colortbl;\red255\green0\blue0;\red255\green255\blue0;}"
        + @"\f0\fs40\cf1\highlight2\b\i red }";

    /// <summary>
    /// Puts <see cref="PastedRichText"/> on the clipboard with <see cref="PastedText"/> beside it,
    /// runs <paramref name="body"/>, and puts back the text the clipboard had, or empties it.
    /// </summary>
    /// <remarks>
    /// Another application may have the clipboard open for a moment after it changes, as clipboard
    /// history does, so each step is tried until it works. The content is flushed, so the test
    /// process doesn't own the clipboard when it exits.
    /// </remarks>
    private static async Task WithRichTextOnClipboard(Func<Task> body) {
        var saved = Clipboard.GetText();
        ClipboardContent content = new() { Text = PastedText };
        // RichEdit reads the rich text up to its terminating null.
        content.Add(DataFormat.Named(RichTextFormat), Encoding.ASCII.GetBytes(PastedRichText + "\0"));
        try {
            await Gui.WaitUntil(() => Clipboard.SetContent(content) && Clipboard.Flush());
            Clipboard.HasData(DataFormat.Named(RichTextFormat)).Should().BeTrue();
            await body();
        } finally {
            await Gui.WaitUntil(() => saved is null ? ClearClipboard() : Clipboard.SetText(saved) && Clipboard.Flush());
        }
    }

    /// <summary>Empties the clipboard; whether it is empty now.</summary>
    private static bool ClearClipboard() {
        Clipboard.Clear();
        return !Clipboard.HasText;
    }

    // RichEdit pastes the richest format on the clipboard, rich text before plain text, with its
    // colors and fonts. Ctrl+V, Shift+Insert and the context menu's Paste all call Paste; every
    // paste must take the format of the text before it, here the comment's color with coloring on,
    // the default color with it off or with no grammar.
    [Theory]
    [InlineData(".cs", true)]
    [InlineData(".cs", false)]
    [InlineData(".unknown", true)]
    public Task PastingRichTextPastesItAsPlainText(string extension, bool isColoringOn) => WithWindow(window =>
        WithRichTextOnClipboard(async () => {
            window.ShowText(Sample, extension);
            window.IsColoringOn = isColoringOn;
            var editor = window.Editor;
            var position = Sample.IndexOf("a comment", StringComparison.Ordinal);
            var before = editor.GetStyle(position - 1);
            editor.SetSelection(position, position);

            // Tried again while another application has the clipboard open.
            await Gui.WaitUntil(() => {
                editor.Paste();
                return editor.Value != Sample;
            });

            editor.Value.Should().Be(Sample.Insert(position, PastedText));
            editor.CanUndo.Should().BeTrue("the paste is undoable");
            before.Should().NotBeNull();
            for (var i = position; i < position + PastedText.Length; i++) {
                editor.GetStyle(i).Should().Be(before, "the pasted text takes the format of the text before it");
            }

            editor.Undo();
            editor.Value.Should().Be(Sample);
        }));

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
