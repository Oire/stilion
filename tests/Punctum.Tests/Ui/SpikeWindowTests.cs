using System.Text;
using System.Text.RegularExpressions;
using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Ui;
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
            window.StatusText.Should().StartWith(LinePart(1, 4), "the empty line after the last line break counts");
            var comment = window.Editor.Value.IndexOf("//", StringComparison.Ordinal);
            new TextColorizer(window.Editor).GetColor(comment).Should().Be(0x008000, "Light+ colors a PHP comment green");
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

    // Text written after the final line break, or into an empty editor, takes the format of
    // RichEdit's final paragraph mark, which SetStyles doesn't reach: the control's own black, on
    // Dark+'s dark background, unless the window, with no controller, or the controller colors it.
    [Theory]
    [InlineData(".cs", false)]
    [InlineData(".cs", true)]
    [InlineData(".unknown", true)]
    public Task TextWrittenAtTheEndShowsItsColor(string extension, bool isColoringOn) => WithWindow(window => {
        window.ShowText(Sample + "\n", extension);
        window.IsColoringOn = isColoringOn;
        window.IsDarkTheme = true;
        var editor = window.Editor;
        TextColorizer shown = new(editor);
        var isColored = isColoringOn && extension == ".cs";
        int Expected(int position) {
            if (!isColored) {
                return DarkPlus.DefaultForeground;
            }

            LineTokenizer tokenizer = new(CSharp, DarkPlus);
            tokenizer.Load(editor.Value);
            return tokenizer.GetRuns(0, tokenizer.LineCount - 1)
                .First(run => run.Start <= position && position < run.Start + run.Length).Color;
        }

        var end = editor.LastPosition;
        editor.SetSelection(end, end);
        editor.WriteText("value");
        shown.GetColor(end).Should().Be(Expected(end));
        shown.GetColor(end).Should().NotBe(0x000000, "the text isn't in the control's own black");

        // Two lines at once, as a paste writes them.
        end = editor.LastPosition;
        editor.WriteText("\nsum\ntotal");
        shown.GetColor(end + 1).Should().Be(Expected(end + 1));
        shown.GetColor(editor.LastPosition - 1).Should().Be(Expected(editor.LastPosition - 1));

        window.ShowText(String.Empty, extension);
        editor.WriteText("x");
        shown.GetColor(0).Should().Be(Expected(0), "the empty editor's first character shows its color too");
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

    /// <summary>
    /// How long each clipboard step of a paste test may take, as another application holds the
    /// clipboard open: well under <see cref="Gui.Timeout"/>, so the step's own message says what
    /// failed.
    /// </summary>
    private static readonly TimeSpan ClipboardTimeout = TimeSpan.FromSeconds(2);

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
    /// process doesn't own the clipboard when it exits. A step that keeps failing says so, with
    /// the clipboard and <paramref name="editor"/> as they were then.
    /// </remarks>
    private static async Task WithRichTextOnClipboard(TextCtrl editor, Func<Task> body) {
        var saved = Clipboard.GetText();
        ClipboardContent content = new() { Text = PastedText };
        // RichEdit reads the rich text up to its terminating null.
        content.Add(DataFormat.Named(PasteState.RichTextFormat), Encoding.ASCII.GetBytes(PastedRichText + "\0"));
        var isBodyDone = false;
        try {
            await Gui.WaitUntil(
                () => Clipboard.SetContent(content) && Clipboard.Flush(),
                ClipboardTimeout,
                () => $"Putting rich text on the clipboard kept failing. {PasteState.Read(editor)}"
            );
            Clipboard.HasData(DataFormat.Named(PasteState.RichTextFormat)).Should().BeTrue();
            await body();
            isBodyDone = true;
        } finally {
            try {
                await Gui.WaitUntil(
                    () => saved is null ? ClearClipboard() : Clipboard.SetText(saved) && Clipboard.Flush(),
                    ClipboardTimeout,
                    () => saved is null
                        ? $"Emptying the clipboard kept failing. {PasteState.Read(editor)}"
                        : $"Putting the clipboard's text back kept failing. {PasteState.Read(editor)}"
                );
            } catch (TimeoutException) when (!isBodyDone) {
                // The body's own failure is the one to report.
            }
        }
    }

    /// <summary>Empties the clipboard; whether it is empty now.</summary>
    /// <remarks>
    /// Through Win32 rather than <see cref="Clipboard.Clear"/>: wxWidgets empties only content the
    /// application put there and hasn't flushed, so after <see cref="Clipboard.Flush"/> it leaves
    /// the rich text in place, and a run that started with an empty clipboard, as CI's does, never
    /// gets it back empty.
    /// </remarks>
    private static bool ClearClipboard() {
        if (!NativeMethods.OpenClipboard(0)) {
            return false;
        }

        try {
            NativeMethods.EmptyClipboard();
        } finally {
            NativeMethods.CloseClipboard();
        }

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
        WithRichTextOnClipboard(window.Editor, async () => {
            window.ShowText(Sample, extension);
            window.IsColoringOn = isColoringOn;
            var editor = window.Editor;
            var position = Sample.IndexOf("a comment", StringComparison.Ordinal);
            var before = editor.GetStyle(position - 1);
            editor.SetSelection(position, position);
            var pasteCalls = 0;

            // Tried again while another application has the clipboard open.
            await Gui.WaitUntil(
                () => {
                    pasteCalls++;
                    editor.Paste();
                    return editor.Value != Sample;
                },
                ClipboardTimeout,
                () => $"{pasteCalls} pastes left the text as it was. {PasteState.Read(editor)}"
            );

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
