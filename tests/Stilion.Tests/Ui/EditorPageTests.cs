using System.Text;
using AwesomeAssertions;
using Oire.Stilion.Coloring;
using Oire.Stilion.Editing;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Engine.Workspaces;
using Oire.Stilion.Tests.Accessibility;
using Oire.Stilion.Ui;
using Oire.Stilion.Utils.Constants;
using TextMateSharp.Grammars;
using WxKit;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Ui;

/// <summary>
/// An editor page filling a frame shown at a fixed size: its editor's name and role for screen
/// readers, the edits it raises, plain-text paste, Shift+Enter, and its coloring with and without a
/// controller.
/// </summary>
public sealed class EditorPageTests {
    private static readonly GrammarCatalog Catalog = new();
    private static readonly IGrammar CSharp = Catalog.FindGrammar(".cs")!;
    private static readonly ThemeColors LightPlus = Catalog.LoadTheme(ThemeName.LightPlus);
    private static readonly ThemeColors DarkPlus = Catalog.LoadTheme(ThemeName.DarkPlus);

    /// <summary>The size the frame holding the page is shown at, in device-independent pixels.</summary>
    private static readonly Size FrameSize = new(800, 600);

    /// <summary>
    /// How long to wait for events that don't come: silence can't be waited for, only given time to
    /// break.
    /// </summary>
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(500);

    /// <summary>
    /// A keyword, an operator in the default color, a comment and a string, on lines that all fit
    /// in view.
    /// </summary>
    private const string Sample = "class Sample {\n    int sum = a + b; // a comment\n    string text = \"hello\";\n}";

    /// <summary>
    /// Shows an editor page filling a frame, coloring C# in Light+, with the focus in its editor,
    /// runs <paramref name="body"/>, and destroys the frame.
    /// </summary>
    private static Task WithPage(Func<EditorPage, Task> body) => Gui.Run(async () => {
        Frame frame = new(null, nameof(EditorPageTests));
        try {
            frame.Size = frame.FromDip(FrameSize);
            EditorPage page = new(frame, Catalog, LightPlus);
            page.SetLanguage(".cs");
            frame.ShowWithoutActivating();
            page.Editor.SetFocus();
            await body(page);
        } finally {
            frame.Destroy();
        }
    });

    private static Task WithPage(Action<EditorPage> body) => WithPage(page => {
        body(page);
        return Task.CompletedTask;
    });

    /// <summary>The runs a fresh tokenizer gives <see cref="Sample"/> in <paramref name="theme"/>.</summary>
    private static IReadOnlyList<ColorRun> RunsOf(ThemeColors theme) {
        LineTokenizer tokenizer = new(CSharp, theme);
        tokenizer.Load(Sample);
        return tokenizer.GetRuns(0, tokenizer.LineCount - 1);
    }

    /// <summary>The colors the editor shows at the start of each of <paramref name="runs"/>.</summary>
    private static List<int> ShownColors(EditorPage page, IEnumerable<ColorRun> runs) {
        TextColorizer colorizer = new(page.Editor);
        return [.. runs.Select(run => colorizer.GetColor(run.Start))];
    }

    /// <summary>Collects every <see cref="EditorPage.Edited"/> the page raises from now on.</summary>
    private static List<EditedEventArgs> CollectEdits(EditorPage page) {
        List<EditedEventArgs> edits = [];
        page.Edited += (_, e) => edits.Add(e);
        return edits;
    }

    /// <summary>
    /// Writes <paramref name="text"/> at <paramref name="position"/> as typing does, raising
    /// <see cref="TextCtrl.TextChanged"/>.
    /// </summary>
    private static void Type(TextCtrl editor, int position, string text) {
        editor.Select(position..position);
        editor.WriteText(text);
    }

    /// <summary>Waits for the idle time after the work done so far.</summary>
    private static async Task WaitForIdle(TextCtrl editor) {
        var idleCount = 0;
        void OnIdle(object? sender, IdleEventArgs e) {
            e.Skip();
            idleCount++;
        }

        editor.Idle += OnIdle;
        try {
            // Two, so the page's own handler has had one whichever runs first.
            await Gui.WaitUntil(() => idleCount >= 2);
        } finally {
            editor.Idle -= OnIdle;
        }
    }

    // JAWS and NVDA read RichEdit through MSAA. The name comes through Dynamic Annotation, which
    // leaves RichEdit's own object, and with it the role and the text, in place.
    [Fact]
    public Task NamesItsEditorUntitledAndKeepsItEditableText() => WithPage(page => {
        page.ShowText(Sample, ".cs");
        var handle = page.Editor.NativeHandle;

        var client = MsaaReader.Read(handle, ObjectId.Client);

        client.Role.Should().Be(MsaaReader.RoleText, "the editor reads as editable text, not a client area");
        client.Name.Should().Be("Untitled");
        client.Value.Should().NotBeNull();
        // RichEdit's own line break is \r.
        client.Value!.ReplaceLineEndings("\n").TrimEnd('\n').Should().Be(Sample);
        MsaaReader.Read(handle, ObjectId.Caret).Role.Should().Be(MsaaReader.RoleCaret);
        page.DocumentName.Should().Be("Untitled");
        var editor = AccessibilityInfo.Of(page.Editor);
        editor.Role.Should().Be(AccessibleRole.Text, editor.ToString());
        editor.Name.Should().Be("Untitled", editor.ToString());
    });

    [Fact]
    public Task StartsUnmodified() => WithPage(page => {
        page.Editor.IsModified.Should().BeFalse();
        page.Editor.Value.Should().BeEmpty();
    });

    [Fact]
    public Task NamesItsEditorAfterItsDocument() => WithPage(async page => {
        page.UntitledName = "Untitled 3";
        MsaaReader.Read(page.Editor.NativeHandle, ObjectId.Client).Name.Should().Be("Untitled 3");
        page.DocumentName.Should().Be("Untitled 3");

        var folder = Path.Combine(Path.GetTempPath(), "notes");
        await using LocalWorkspace workspace = new(folder);
        page.SetFile(workspace, Path.Combine(folder, "notes.cs"));

        var client = MsaaReader.Read(page.Editor.NativeHandle, ObjectId.Client);
        client.Name.Should().Be("notes.cs");
        client.Role.Should().Be(MsaaReader.RoleText);
        page.DocumentName.Should().Be("notes.cs");
        page.Document.IsUntitled.Should().BeFalse();
        page.Document.Workspace.Should().BeSameAs(workspace);

        page.UntitledName = "Untitled 4";
        page.DocumentName.Should().Be("notes.cs", "a document with a file goes by the file's name");
    });

    // A file opened in the blank tab, or saved under a new name, renames the editor that has the focus:
    // JAWS and NVDA would say the new name for each name change told (EVENT_OBJECT_NAMECHANGE).
    [Fact]
    public Task RenamingTheEditorTellsScreenReadersNothing() => WithPage(async page => {
        page.Editor.SetFocus();
        await Gui.WaitUntil(() => Window.FindFocus() == page.Editor);
        using WinEventRecorder recorder = new(page.Editor.NativeHandle);
        await WaitForIdle(page.Editor);
        await Task.Delay(QuietPeriod);
        recorder.Clear();

        page.UntitledName = "Untitled 3";
        await WaitForIdle(page.Editor);
        await Task.Delay(QuietPeriod);

        MsaaReader.Read(page.Editor.NativeHandle, ObjectId.Client).Name.Should().Be("Untitled 3");
        recorder.Announced.Should().BeEmpty();

        // The recorder hears a name change told: WxKit's own property tells one.
        page.Editor.AccessibleName = "Untitled 4";
        await Gui.WaitUntil(() => recorder.Announced.Any(recorded => recorded.EventType == WinEvent.ObjectNameChange));
        var client = MsaaReader.Read(page.Editor.NativeHandle, ObjectId.Client);
        client.Name.Should().Be("Untitled 4");
        client.Role.Should().Be(MsaaReader.RoleText, "RichEdit's object stays in place that way too");
    });

    [Fact]
    public Task RejectsAnEmptyUntitledName() => WithPage(page => {
        ((Action)(() => page.UntitledName = "")).Should().Throw<ArgumentException>();
        ((Action)(() => page.UntitledName = null!)).Should().Throw<ArgumentException>();
        page.DocumentName.Should().Be("Untitled");
    });

    [Fact]
    public Task RefusesItsEditorsOwnUiaProvider() => WithPage(page => {
        page.UiaProviderBlocker.IsBlocking.Should().BeTrue();
        UiaProviderBlocker.IsSubclassed(page.Editor.NativeHandle).Should().BeTrue();
    });

    [Fact]
    public Task TypingRaisesEditedOncePerChange() => WithPage(page => {
        page.ShowText(Sample, ".cs");
        var edits = CollectEdits(page);
        var position = Sample.IndexOf("sum", StringComparison.Ordinal);

        Type(page.Editor, position, "x");

        edits.Should().ContainSingle();
        var change = edits[0].Change;
        change.Should().NotBeNull();
        change!.Start.Should().Be(position);
        change.InsertedText.Should().Be("x");
        change.RemovedText.Should().BeEmpty();
        edits[0].IsUndoOrRedo.Should().BeFalse();
        edits[0].Text.Should().Be(page.Editor.Value);

        page.Editor.Remove(position..(position + 1));

        edits.Should().HaveCount(2);
        edits[1].Change!.RemovedText.Should().Be("x");
        edits[1].Change!.InsertedText.Should().BeEmpty();
        edits[1].Text.Should().Be(Sample);
    });

    // RichEdit gives a typed character the format of the one before it, so the change reaches back
    // over what it could have slid over: here the "=" before it.
    [Fact]
    public Task GivesEachChangeWithItsSlide() => WithPage(page => {
        page.ShowText("x = 1;", ".cs");
        var edits = CollectEdits(page);

        Type(page.Editor, "x ".Length, "=");

        page.Editor.Value.Should().Be("x == 1;");
        var change = edits.Should().ContainSingle().Which.Change!;
        change.Start.Should().Be("x ".Length);
        change.InsertedText.Should().Be("==");
        change.RemovedText.Should().Be("=");
    });

    // Text written over a selection takes one format, all of it, so the whole selection counts as
    // replaced, even where the texts agree, and even when the text is the same.
    [Fact]
    public Task GivesTextWrittenOverASelectionAsReplacingAllOfIt() => WithPage(async page => {
        page.ShowText(Sample, ".cs");
        var edits = CollectEdits(page);
        const string Selected = "string text = \"hello\";";
        var start = Sample.IndexOf(Selected, StringComparison.Ordinal);
        page.Editor.Select(start..(start + Selected.Length));
        await WaitForIdle(page.Editor);

        page.Editor.WriteText(Selected);

        page.Editor.Value.Should().Be(Sample);
        var change = edits.Should().ContainSingle().Which.Change!;
        change.RemovedText.Should().EndWith(Selected);
        change.InsertedText.Should().EndWith(Selected);
        change.Start.Should().BeLessThanOrEqualTo(start);
    });

    [Fact]
    public Task RaisesUndoAndRedoAsSuch() => WithPage(page => {
        page.ShowText(Sample, ".cs");
        var position = Sample.IndexOf("sum", StringComparison.Ordinal);
        Type(page.Editor, position, "x");
        var edits = CollectEdits(page);

        page.Editor.Undo();
        page.Editor.Redo();

        edits.Should().HaveCount(2);
        edits.Should().OnlyContain(edit => edit.IsUndoOrRedo);
        edits.Should().OnlyContain(edit => edit.Kind == EditKind.Edit, "only the page's own undo is known for one");
        edits[0].Change!.RemovedText.Should().Be("x");
        edits[1].Change!.InsertedText.Should().Be("x");
    });

    // A space typed after "sum " could as well have been typed before it, so an edit's change
    // reaches back over the slide; an undo or a redo the page ran is raised as such, with exactly
    // what it took away or put back.
    [Fact]
    public Task RaisesItsOwnUndoAndRedoAsSuchWithExactlyWhatTheyChanged() => WithPage(page => {
        page.ShowText(Sample, ".cs");
        var position = Sample.IndexOf("sum ", StringComparison.Ordinal) + "sum ".Length;
        Type(page.Editor, position, " ");
        var edits = CollectEdits(page);

        page.Undo().Should().BeTrue();
        page.Editor.Value.Should().Be(Sample);
        page.Redo().Should().BeTrue();
        page.Editor.Value.Should().Be(Sample.Insert(position, " "));

        edits.Should().HaveCount(2);
        edits.Should().OnlyContain(edit => edit.IsUndoOrRedo);
        edits[0].Kind.Should().Be(EditKind.Undo);
        edits[0].Change.Should().Match<TextChange>(change =>
            change.Start == position && change.RemovedText == " " && change.InsertedText == "");
        edits[1].Kind.Should().Be(EditKind.Redo);
        edits[1].Change.Should().Match<TextChange>(change =>
            change.Start == position && change.RemovedText == "" && change.InsertedText == " ");
    });

    [Fact]
    public Task UndoesAndRedoesNothingWhenThereIsNothingToUndoOrRedo() => WithPage(page => {
        page.ShowText(Sample, ".cs");
        var edits = CollectEdits(page);

        page.Undo().Should().BeFalse();
        page.Redo().Should().BeFalse();

        page.Editor.Value.Should().Be(Sample);
        edits.Should().BeEmpty();
    });

    // The edit after the page's undo is typing again, though there is something to redo: it's
    // guessed for an undo, as before, and colors more, but it's no undo the page ran.
    [Fact]
    public Task RaisesTheEditAfterItsUndoAsAnEdit() => WithPage(page => {
        page.ShowText(Sample, ".cs");
        Type(page.Editor, 0, "x");
        page.Undo();
        var edits = CollectEdits(page);

        Type(page.Editor, 0, "y");

        edits.Should().ContainSingle().Which.Kind.Should().Be(EditKind.Edit);
    });

    // Text put in by the page is where the edits after it are counted from: the next typed
    // character is the only change, not the whole text.
    [Fact]
    public Task RaisesNothingForTextItPutsInAndCountsFromIt() => WithPage(page => {
        var edits = CollectEdits(page);

        page.ShowText(Sample, ".cs");
        page.SetText("abc");
        page.Coloring.Load("abcd");

        edits.Should().BeEmpty();
        Type(page.Editor, 4, "e");
        var change = edits.Should().ContainSingle().Which.Change!;
        change.Start.Should().Be(4);
        change.InsertedText.Should().Be("e");
    });

    // Coloring goes through SetStyles, which raises no TextChanged, so no edit comes of it.
    [Fact]
    public Task RaisesNothingForColoring() => WithPage(page => {
        page.ShowText(Sample, ".cs");
        var edits = CollectEdits(page);

        page.Theme = DarkPlus;
        page.IsColoringOn = false;
        page.IsColoringOn = true;
        page.SetLanguage(".unknown");

        edits.Should().BeEmpty();
    });

    // The controller takes its changes from the page: what it colors after typing is what a fresh
    // tokenizer gives.
    [Fact]
    public Task ColorsWhatTheEditsChange() => WithPage(page => {
        page.ShowText(Sample, ".cs");

        Type(page.Editor, 0, "/*");

        LineTokenizer expected = new(CSharp, LightPlus);
        expected.Load(page.Editor.Value);
        var runs = expected.GetRuns(0, expected.LineCount - 1);
        ShownColors(page, runs).Should().Equal(runs.Select(run => run.Color));
    });

    [Fact]
    public Task ShiftEnterInsertsALineBreakAsEnterDoes() => WithPage(page => {
        page.ShowText(Sample, ".cs");
        var edits = CollectEdits(page);
        var position = Sample.IndexOf("int", StringComparison.Ordinal);
        page.Editor.Select(position..position);

        KeyPresser.PressWithShift(page.Editor.NativeHandle, KeyPresser.Return, '\r');

        // As Enter does, it keeps the line's indentation (AutoIndenter).
        page.Editor.Value.Should().Be(Sample.Insert(position, "\n    "));
        page.Editor.Value.Should().NotContain("\v");
        page.Editor.InsertionPoint.Should().Be(position + 5);
        // The change slides back over the line break and indentation before it, which are the same.
        edits.Should().ContainSingle().Which.Change!.InsertedText.Should().EndWith("\n    ");
        page.Editor.CanUndo.Should().BeTrue();
        page.Editor.Undo();
        page.Editor.Value.Should().Be(Sample);
    });

    // The control test: left to RichEdit, the same key press types a soft line break (VT), so a
    // key press made this way is one RichEdit takes as Shift+Enter.
    [Fact]
    public Task ShiftEnterTypesASoftLineBreakInARichEditOfItsOwn() => Gui.Run(() => {
        Frame frame = new(null, nameof(ShiftEnterTypesASoftLineBreakInARichEditOfItsOwn));
        try {
            TextCtrl editor = new(frame, style: TextCtrlStyle.MultiLine | TextCtrlStyle.Rich2);
            frame.ShowWithoutActivating();
            editor.ChangeValue("ab");
            editor.Select(1..1);

            KeyPresser.PressWithShift(editor.NativeHandle, KeyPresser.Return, '\r');

            editor.Value.Should().Be("a\vb");
        } finally {
            frame.Destroy();
        }
    });

    [Theory]
    [InlineData("a\vb", "a\nb")]
    [InlineData("a\r\nb\rc\nd", "a\nb\nc\nd")]
    [InlineData("one\v\vtwo\r\n", "one\n\ntwo\n")]
    [InlineData("plain", "plain")]
    public void TurnsPastedLineBreaksAndSoftBreaksIntoLineBreaks(string text, string expected) =>
        EditorPage.ToPlainLines(text).Should().Be(expected);

    [Fact]
    public Task ShowsTextAsAFileJustOpenedWithTheFocusInTheEditor() => WithPage(async page => {
        var frame = (Frame)page.Parent!;
        // The frame's own focus, which the system gives a window in the background too.
        page.Editor.SetFocus();
        await Gui.WaitUntil(() => Window.FindFocus() == page.Editor);
        frame.SetFocus();
        await Gui.WaitUntil(() => Window.FindFocus() != page.Editor);

        page.ShowText(Sample.Replace("\n", "\r\n", StringComparison.Ordinal), ".cs");

        await Gui.WaitUntil(() => Window.FindFocus() == page.Editor);
        page.Editor.Value.Should().Be(Sample);
        page.Editor.InsertionPoint.Should().Be(0);
        page.Editor.IsModified.Should().BeFalse();
        page.Editor.CanUndo.Should().BeFalse();
        page.IsColored.Should().BeTrue();
    });

    [Fact]
    public Task LeavesAFileWithNoGrammarInTheDefaultColor() => WithPage(page => {
        page.ShowText(Sample, ".cs");
        page.Theme = DarkPlus;
        // Text put in with no coloring doesn't take the format of the text it replaces, here a keyword's Dark+ color.
        page.SetText(Sample);
        ShownColors(page, RunsOf(DarkPlus)).Should().OnlyContain(color => color == DarkPlus.DefaultForeground);

        page.ShowText(Sample, ".unknown");

        page.IsColored.Should().BeFalse();
        page.HasGrammar.Should().BeFalse();
        var coloring = () => page.Coloring;
        coloring.Should().Throw<InvalidOperationException>();
        ShownColors(page, RunsOf(DarkPlus)).Should().OnlyContain(color => color == DarkPlus.DefaultForeground);
    });

    // View, Change Language: the text, the selection, the undo history and the modified flag stay.
    [Fact]
    public Task ChangingTheLanguageRecolorsTheTextAndLeavesTheEditingAlone() => WithPage(page => {
        page.ShowText(Sample, "notes.txt");
        var editor = page.Editor;
        editor.Select(editor.LastPosition..editor.LastPosition);
        editor.WriteText("\n");
        editor.Select(2..9);
        var text = editor.Value;
        page.Language.Should().BeNull();
        ShownColors(page, RunsOf(LightPlus)).Should().OnlyContain(color => color == LightPlus.DefaultForeground);

        page.ChangeLanguage(Catalog.FindLanguageById("csharp"));

        page.Language!.Name.Should().Be("C#");
        page.LanguageName.Should().Be("C#");
        page.IsColored.Should().BeTrue();
        ShownColors(page, RunsOf(LightPlus)).Should().Equal(RunsOf(LightPlus).Select(run => run.Color));
        editor.Value.Should().Be(text);
        editor.SelectionStart.Should().Be(2);
        editor.SelectionLength.Should().Be(7);
        editor.IsModified.Should().BeTrue();
        editor.Undo();
        editor.Value.Should().Be(Sample, "only the typing is undone, never a color");

        page.ChangeLanguage(null);

        page.Language.Should().BeNull();
        page.LanguageName.Should().Be("Plain Text");
        page.IsColored.Should().BeFalse();
        ShownColors(page, RunsOf(LightPlus)).Should().OnlyContain(color => color == LightPlus.DefaultForeground);
    });

    // A large file is never colored, whatever language is chosen.
    [Fact]
    public Task KeepsALargeFilePlainWhateverLanguageIsChosen() => WithPage(page => {
        page.Document.IsLargeFile = true;
        page.ShowText(Sample, ".cs");

        page.ChangeLanguage(Catalog.FindLanguageById("csharp"));

        page.Language.Should().BeNull();
        page.IsColored.Should().BeFalse();
        page.LanguageName.Should().Be("Plain Text, large file");
    });

    [Fact]
    public Task SwitchingTheThemeOrColoringLeavesTheEditingAlone() => WithPage(page => {
        page.ShowText(Sample, ".cs");
        var editor = page.Editor;
        editor.Select(6..6);
        editor.WriteText("Big");
        editor.Select(2..9);

        page.Theme = DarkPlus;
        page.IsColoringOn = false;
        page.IsColoringOn = true;
        page.Theme = LightPlus;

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
        editor.Remove(start..(start + Line.Length));
        editor.Value.Should().Be(Sample.Replace(Line, "", StringComparison.Ordinal));
        editor.CanUndo.Should().BeTrue();
    }

    // RichEdit's undo brings the line back in the formats it had when it went, a keyword's and a
    // string's colors among them.
    [Fact]
    public Task UndoingWithColoringOffBringsTextBackInTheDefaultColor() => WithPage(page => {
        page.ShowText(Sample, ".cs");
        DeleteTheStringLine(page.Editor);

        page.IsColoringOn = false;
        page.Editor.Undo();

        page.Editor.Value.Should().Be(Sample);
        ShownColors(page, RunsOf(LightPlus)).Should().OnlyContain(color => color == LightPlus.DefaultForeground);

        page.Editor.Redo();
        page.Editor.Undo();

        page.Editor.Value.Should().Be(Sample);
        ShownColors(page, RunsOf(LightPlus)).Should().OnlyContain(color => color == LightPlus.DefaultForeground);
    });

    // Light+'s default color, near black, would come back on Dark+'s dark background.
    [Theory]
    [InlineData(".cs")]
    [InlineData(".unknown")]
    public Task UndoingAfterSwitchingToDarkPlusWithNoColoringBringsTextBackInItsDefaultColor(string extension) =>
        WithPage(page => {
            page.ShowText(Sample, extension);
            DeleteTheStringLine(page.Editor);
            page.IsColoringOn = false;
            page.Theme = DarkPlus;

            page.Editor.Undo();

            page.Editor.Value.Should().Be(Sample);
            LightPlus.DefaultForeground.Should().NotBe(DarkPlus.DefaultForeground);
            ShownColors(page, RunsOf(DarkPlus)).Should().OnlyContain(color => color == DarkPlus.DefaultForeground);
        });

    // Text written after the final line break, or into an empty editor, takes the format of
    // RichEdit's final paragraph mark, which SetStyles doesn't reach: the control's own black, on
    // Dark+'s dark background, unless the page, with no controller, or the controller colors it.
    [Theory]
    [InlineData(".cs", false)]
    [InlineData(".cs", true)]
    [InlineData(".unknown", true)]
    public Task TextWrittenAtTheEndShowsItsColor(string extension, bool isColoringOn) => WithPage(page => {
        page.ShowText(Sample + "\n", extension);
        page.IsColoringOn = isColoringOn;
        page.Theme = DarkPlus;
        var editor = page.Editor;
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
        editor.Select(end..end);
        editor.WriteText("value");
        shown.GetColor(end).Should().Be(Expected(end));
        shown.GetColor(end).Should().NotBe(0x000000, "the text isn't in the control's own black");

        // Two lines at once, as a paste writes them.
        end = editor.LastPosition;
        editor.WriteText("\nsum\ntotal");
        shown.GetColor(end + 1).Should().Be(Expected(end + 1));
        shown.GetColor(editor.LastPosition - 1).Should().Be(Expected(editor.LastPosition - 1));

        page.ShowText(String.Empty, extension);
        editor.WriteText("x");
        shown.GetColor(0).Should().Be(Expected(0), "the empty editor's first character shows its color too");
    });

    // Once coloring is back on, the controller alone colors what an undo brings back.
    [Fact]
    public Task UndoingAfterTurningColoringBackOnBringsTextBackInItsColors() => WithPage(page => {
        page.ShowText(Sample, ".cs");
        page.IsColoringOn = false;
        page.IsColoringOn = true;
        DeleteTheStringLine(page.Editor);

        page.Editor.Undo();

        page.Editor.Value.Should().Be(Sample);
        var light = RunsOf(LightPlus);
        ShownColors(page, light).Should().Equal(light.Select(run => run.Color));
    });

    [Fact]
    public Task SwitchingTheThemeChangesTheColorsTheDefaultColorAndTheBackground() => WithPage(page => {
        page.ShowText(Sample, ".cs");
        var dark = RunsOf(DarkPlus);

        page.Theme = DarkPlus;

        page.Theme.Should().BeSameAs(DarkPlus);
        dark.Should().Contain(run => run.Color == DarkPlus.DefaultForeground, "the operators are in the default color");
        ShownColors(page, dark).Should().Equal(dark.Select(run => run.Color));
        page.Editor.BackgroundColor.Should().Be(TextColorizer.ToColor(DarkPlus.DefaultBackground));
    });

    /// <summary>Pastes until the text changes from <paramref name="before"/>, while another application has the clipboard open.</summary>
    private static async Task PasteUntilTheTextChanges(TextCtrl editor, string before) {
        var pasteCalls = 0;
        await Gui.WaitUntil(
            () => {
                pasteCalls++;
                editor.Paste();
                return editor.Value != before;
            },
            TestClipboard.Timeout,
            () => $"{pasteCalls} pastes left the text as it was. {PasteState.Read(editor)}"
        );
    }

    // RichEdit pastes the richest format on the clipboard, rich text before plain text, with its
    // colors and fonts. Ctrl+V, Shift+Insert and the context menu's Paste all call Paste; every
    // paste must take the format of the text before it, here the comment's color with coloring on,
    // the default color with it off or with no grammar.
    [Theory]
    [InlineData(".cs", true)]
    [InlineData(".cs", false)]
    [InlineData(".unknown", true)]
    public Task PastingRichTextPastesItAsPlainText(string extension, bool isColoringOn) => WithPage(page =>
        TestClipboard.With(TestClipboard.RichTextContent(), page.Editor, async () => {
            Clipboard.HasData(DataFormat.Named(PasteState.RichTextFormat)).Should().BeTrue();
            page.ShowText(Sample, extension);
            page.IsColoringOn = isColoringOn;
            var editor = page.Editor;
            var position = Sample.IndexOf("a comment", StringComparison.Ordinal);
            var before = editor.GetStyle(position - 1);
            editor.Select(position..position);

            await PasteUntilTheTextChanges(editor, Sample);

            editor.Value.Should().Be(Sample.Insert(position, TestClipboard.PastedText));
            editor.CanUndo.Should().BeTrue("the paste is undoable");
            before.Should().NotBeNull();
            for (var i = position; i < position + TestClipboard.PastedText.Length; i++) {
                editor.GetStyle(i).Should().Be(before, "the pasted text takes the format of the text before it");
            }

            editor.Undo();
            editor.Value.Should().Be(Sample);
        }));

    // Undoing a paste brings back the text it replaced in the formats it had, Light+'s here; the
    // page's undo is one the controller knows for sure, and colors it all again in Dark+.
    [Fact]
    public Task UndoingAPasteAfterAThemeSwitchColorsWhatComesBackInTheNewTheme() => WithPage(page =>
        TestClipboard.With(new ClipboardContent { Text = "x" }, page.Editor, async () => {
            page.ShowText(Sample, ".cs");
            var editor = page.Editor;
            var position = Sample.IndexOf("string text", StringComparison.Ordinal);
            editor.Select(position..(position + "string text = \"hello\";".Length));
            await PasteUntilTheTextChanges(editor, Sample);
            page.Theme = DarkPlus;

            page.Undo().Should().BeTrue();
            await WaitForIdle(editor);

            editor.Value.Should().Be(Sample);
            var dark = RunsOf(DarkPlus);
            ShownColors(page, dark).Should().Equal(dark.Select(run => run.Color));
        }));

    // A pasted VT would be a soft line break, a line of its own to RichEdit and none to the text,
    // and a pasted \r a paragraph RichEdit keeps as \r.
    [Fact]
    public Task PastingTurnsSoftLineBreaksAndCarriageReturnsIntoLineBreaks() => WithPage(page =>
        TestClipboard.With(new ClipboardContent { Text = "one\vtwo\r\nthree\rfour" }, page.Editor, async () => {
            page.ShowText(Sample, ".cs");
            var edits = CollectEdits(page);
            var editor = page.Editor;
            var position = Sample.IndexOf("int", StringComparison.Ordinal);
            editor.Select(position..position);

            await PasteUntilTheTextChanges(editor, Sample);

            editor.Value.Should().Be(Sample.Insert(position, "one\ntwo\nthree\nfour"));
            editor.Value.Should().NotContain("\v").And.NotContain("\r");
            edits.Should().ContainSingle().Which.Change!.InsertedText.Should().Contain("one\ntwo\nthree\nfour");
        }));

    [Fact]
    public Task ShowsALargeFileWithoutColoring() => WithPage(page => {
        page.Document.IsLargeFile = true;

        page.ShowText(Sample, ".cs");

        page.IsColored.Should().BeFalse();
        page.HasGrammar.Should().BeFalse();
        page.LanguageName.Should().Be("Plain Text, large file");
        ShownColors(page, RunsOf(LightPlus)).Should().OnlyContain(color => color == LightPlus.DefaultForeground);
    });

    // A file opened anyway though it looked binary is read-only: a theme changed afterwards still colors it.
    [Fact]
    public Task ColorsAReadOnlyEditorAndLeavesItReadOnly() => WithPage(page => {
        page.Document.IsBinary = true;
        page.ShowText(Sample, ".cs");
        page.Document.IsReadOnly = true;

        page.Theme = DarkPlus;

        page.Editor.IsEditable.Should().BeFalse();
        new TextColorizer(page.Editor).GetColor(0).Should().Be(DarkPlus.DefaultForeground);
        page.Document.IsModified.Should().BeFalse();
    });

    [Fact]
    public Task SetStylesStylesAReadOnlyControlAndLeavesItReadOnly() => WithPage(page => {
        page.Editor.ChangeValue(Sample);
        page.Editor.IsEditable = false;

        page.Editor.SetStyles([new TextStyleRange(0..5, new TextStyle { ForegroundColor = new Color(255, 0, 0) })])
            .Should().BeTrue();

        page.Editor.IsEditable.Should().BeFalse();
        page.Editor.GetStyle(0)!.ForegroundColor.Should().Be(new Color(255, 0, 0));
    });

    /// <summary>
    /// Forty lines, each unlike the others, long enough that an edit in the middle reads only around
    /// it, with margins to spare.
    /// </summary>
    private static readonly string ManyLines =
        String.Concat(Enumerable.Range(0, 40).Select(line => $"    int value{line} = {line} + other; // line {line}\n"));

    /// <summary>Where an edit in the middle of <see cref="ManyLines"/> goes: inside a line, half way down.</summary>
    private static readonly int Middle = ManyLines.IndexOf("value20", StringComparison.Ordinal) + 3;

    /// <summary>The line starts <paramref name="map"/> gives, one per line.</summary>
    private static List<int> StartsOf(LineMap map) => [.. Enumerable.Range(0, map.LineCount).Select(map.GetLineStart)];

    /// <summary>The line starts of <paramref name="text"/>, found from the text itself.</summary>
    private static List<int> StartsIn(string text) =>
        [0, .. text.Select((character, index) => (character, index)).Where(c => c.character == '\n').Select(c => c.index + 1)];

    /// <summary>
    /// Collects every <see cref="EditorPage.Edited"/> the page raises from now on, with the whole
    /// text after it, read while the event is raised.
    /// </summary>
    private static List<(EditedEventArgs Edit, string Text)> CollectEditsAndTexts(EditorPage page) {
        List<(EditedEventArgs, string)> edits = [];
        page.Edited += (_, e) => edits.Add((e, e.Text));
        return edits;
    }

    /// <summary>
    /// Selects <paramref name="selectionLength"/> characters at <paramref name="selectionStart"/>,
    /// runs <paramref name="edit"/>, and checks that the one change the page raised is the one
    /// comparing the whole texts gives, slide and selection included, and that its lines and the
    /// text it gives are the text's.
    /// </summary>
    /// <returns>How many edits the page found by reading only around the selection, of this one.</returns>
    private static int CheckEdit(EditorPage page, int selectionStart, int selectionLength, Action edit) {
        var check = BeginEditCheck(page, selectionStart, selectionLength);
        edit();
        return check();
    }

    /// <summary><see cref="CheckEdit"/> for an edit that waits, as one through the clipboard may.</summary>
    private static async Task<int> CheckEditAsync(EditorPage page, int selectionStart, int selectionLength, Func<Task> edit) {
        var check = BeginEditCheck(page, selectionStart, selectionLength);
        await edit();
        return check();
    }

    /// <summary>
    /// Selects from <paramref name="selectionStart"/>, <paramref name="selectionLength"/> characters,
    /// and starts collecting the page's edits; the check it gives, called once the edit is made,
    /// proves the edit was one change, the same as comparing the whole text finds, and gives how
    /// many edits were found around the selection.
    /// </summary>
    private static Func<int> BeginEditCheck(EditorPage page, int selectionStart, int selectionLength) {
        var editor = page.Editor;
        editor.Select(selectionStart..(selectionStart + selectionLength));
        var before = editor.Value;
        var foundBefore = page.EditsFoundNearSelection;
        var edits = CollectEditsAndTexts(page);

        return () => {
            var after = editor.Value;
            after.Should().NotBe(before, "the edit changed the text");
            var expected = new TextChangeTracker(before).Update(after, selectionStart, selectionLength)?.IncludingSlide(after);
            var (edited, text) = edits.Should().ContainSingle().Which;
            edited.Change.Should().Be(expected);
            text.Should().Be(after);
            StartsOf(page.Lines).Should().Equal(StartsIn(after));
            page.Lines.Length.Should().Be(after.Length);
            return page.EditsFoundNearSelection - foundBefore;
        };
    }

    // An edit made by a key is found by reading only around the selection, and is the same change,
    // slide, removed text and all, as comparing the whole text gives: at the start, in the middle
    // and at the end, typing, Backspace, Delete, Enter, Ctrl+X, and typing over a selection.
    [Theory]
    [InlineData("type", "start")]
    [InlineData("type", "middle")]
    [InlineData("type", "end")]
    [InlineData("Backspace", "start")]
    [InlineData("Backspace", "middle")]
    [InlineData("Backspace", "end")]
    [InlineData("Delete", "start")]
    [InlineData("Delete", "middle")]
    [InlineData("Delete", "end")]
    [InlineData("Enter", "start")]
    [InlineData("Enter", "middle")]
    [InlineData("Enter", "end")]
    [InlineData("type over a selection", "start")]
    [InlineData("type over a selection", "middle")]
    [InlineData("type over a selection", "end")]
    [InlineData("type a repeated character", "middle")]
    public Task AnEditByAKeyIsFoundAroundTheSelectionAsTheWholeTextWouldFindIt(string edit, string place) =>
        WithPage(page => {
            page.ShowText(ManyLines, ".cs");
            var handle = page.Editor.NativeHandle;
            var length = ManyLines.Length;
            var position = place switch {
                "start" => edit == "Backspace" ? 1 : 0,
                "end" => edit == "Delete" ? length - 1 : length,
                _ => Middle,
            };
            var selectionLength = edit == "type over a selection" ? 5 : 0;
            if (place == "end") {
                position -= selectionLength;
            }

            var found = CheckEdit(page, position, selectionLength, () => {
                switch (edit) {
                    case "Backspace":
                        KeyPresser.PressKey(handle, KeyPresser.Back, '\b');
                        break;
                    case "Delete":
                        KeyPresser.PressKey(handle, KeyPresser.Delete);
                        break;
                    case "Enter":
                        KeyPresser.PressKey(handle, KeyPresser.Return, '\r');
                        break;
                    case "type a repeated character":
                        // After "value20"'s "l": the "l" typed may as well be the one before it.
                        KeyPresser.PressKey(handle, 'L', 'l');
                        break;
                    default:
                        KeyPresser.PressKey(handle, KeyPresser.X, 'x');
                        break;
                }
            });

            found.Should().Be(1, "the edit was found by reading only around the selection");
        });

    // Ctrl+X puts the text on the user's clipboard, which TestClipboard puts back; another program
    // holding the clipboard open leaves the text as it was, so the cut is tried until it works.
    [Fact]
    public Task CuttingIsFoundAroundTheSelection() => WithPage(page =>
        TestClipboard.With(new ClipboardContent { Text = "before the cut" }, page.Editor, async () => {
            page.ShowText(ManyLines, ".cs");

            var found = await CheckEditAsync(page, Middle, 12, async () => {
                var before = page.Editor.Value;
                var cuts = 0;
                await Gui.WaitUntil(
                    () => {
                        cuts++;
                        KeyPresser.PressKeyWithControl(page.Editor.NativeHandle, KeyPresser.X);
                        return page.Editor.Value != before;
                    },
                    TestClipboard.Timeout,
                    () => $"{cuts} cuts left the text as it was. {PasteState.Read(page.Editor)}"
                );
            });

            found.Should().Be(1);
            await Gui.WaitUntil(
                () => TestClipboard.ReadText(page.Editor.NativeHandle) == ManyLines.Substring(Middle, 12),
                TestClipboard.Timeout,
                () => $"The text cut isn't on the clipboard. {PasteState.Read(page.Editor)}"
            );
        }));

    [Theory]
    [InlineData("start")]
    [InlineData("middle")]
    [InlineData("end")]
    public Task PastingIsFoundAroundTheSelection(string place) => WithPage(page =>
        TestClipboard.With(new ClipboardContent { Text = "pasted\ntext" }, page.Editor, async () => {
            page.ShowText(ManyLines, ".cs");
            var position = place switch {
                "start" => 0,
                "end" => ManyLines.Length,
                _ => Middle,
            };
            page.Editor.Select(position..position);
            var foundBefore = page.EditsFoundNearSelection;
            var edits = CollectEditsAndTexts(page);

            await PasteUntilTheTextChanges(page.Editor, ManyLines);

            var after = ManyLines.Insert(position, "pasted\ntext");
            page.Editor.Value.Should().Be(after);
            var expected = new TextChangeTracker(ManyLines).Update(after, position, 0)!.IncludingSlide(after);
            var (edited, text) = edits.Should().ContainSingle().Which;
            edited.Change.Should().Be(expected);
            text.Should().Be(after);
            StartsOf(page.Lines).Should().Equal(StartsIn(after));
            page.EditsFoundNearSelection.Should().Be(foundBefore + 1);
        }));

    // An undo or a redo can bring text back anywhere, and a selection can't bound it: the whole
    // text is compared, as before.
    [Theory]
    [InlineData("start")]
    [InlineData("middle")]
    [InlineData("end")]
    public Task UndoAndRedoAreFoundByComparingTheWholeText(string place) => WithPage(page => {
        page.ShowText(ManyLines, ".cs");
        var position = place switch {
            "start" => 0,
            "end" => ManyLines.Length,
            _ => Middle,
        };
        CheckEdit(page, position, 0, () => KeyPresser.PressKey(page.Editor.NativeHandle, KeyPresser.X, 'x'))
            .Should().Be(1);

        var undoFound = CheckEdit(page, position + 1, 0, page.Editor.Undo);
        var redoFound = CheckEdit(page, position, 0, page.Editor.Redo);

        undoFound.Should().Be(0);
        redoFound.Should().Be(0);
    });

    // Text written by code, with no key, paste or cut before it, may be anywhere.
    [Fact]
    public Task TextWrittenByCodeIsFoundByComparingTheWholeText() => WithPage(page => {
        page.ShowText(ManyLines, ".cs");

        CheckEdit(page, Middle, 0, () => page.Editor.WriteText("code")).Should().Be(0);
    });

    // A key came, but the edit after it was made by code far from the selection, and left the
    // insertion point at the start: what the page reads around the selection no longer lines up
    // with what it held, so it compares the whole text.
    [Fact]
    public Task AnEditBeyondWhatWasReadIsFoundByComparingTheWholeText() => WithPage(page => {
        page.ShowText(ManyLines, ".cs");
        var far = ManyLines.IndexOf("value35", StringComparison.Ordinal);
        var changed = ManyLines.Remove(far, 7).Insert(far, "renamed35");

        var found = CheckEdit(page, Middle, 0, () => {
            KeyPresser.PressKey(page.Editor.NativeHandle, KeyPresser.Right);
            InteropMethods.SendMessage(page.Editor.NativeHandle, WmSetText, 0, changed);
        });

        found.Should().Be(0);
        page.Editor.Value.Should().Be(changed);
    });

    // Comparing a large text takes several times its size. The edit is in the editor all the same, and nobody hears of what
    // an event handler throws, so the page itself must know.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task AnEditThereIsTooLittleMemoryToFindIsCountedAndFoundOnceThereIs(bool isUndo) => WithPage(page => {
        page.ShowText(isUndo ? Sample : "new\n" + Sample, ".cs");
        if (isUndo) {
            Type(page.Editor, 0, "new\n");
        }

        var edits = CollectEditsAndTexts(page);
        var count = page.EditCount;
        page.BeforeReadingWhole = static () => throw new OutOfMemoryException();

        if (isUndo) {
            page.Undo().Should().BeTrue();
        } else {
            page.ReplaceRange(0, 4, String.Empty);
        }

        page.Editor.Value.Should().Be(Sample);
        page.IsBehind.Should().BeTrue();
        page.EditCount.Should().Be(count + 1);
        edits.Should().BeEmpty();
        FluentActions.Invoking(() => page.Text).Should().Throw<OutOfMemoryException>("an older text is never given for this one");
        page.TryCatchUp().Should().BeFalse();

        page.BeforeReadingWhole = null;
        page.Text.Should().Be(Sample);
        page.IsBehind.Should().BeFalse();
        page.EditCount.Should().Be(count + 1, "it was counted as it was made");
        StartsOf(page.Lines).Should().Equal(StartsIn(Sample));
        var (edit, text) = edits.Should().ContainSingle().Which;
        text.Should().Be(Sample);
        edit.Change!.RemovedText.Should().Be("new\n");
        edit.IsUndoOrRedo.Should().BeTrue("it may have brought other colors back");
        var runs = RunsOf(LightPlus);
        ShownColors(page, runs).Should().Equal(runs.Select(run => run.Color));

        page.CatchUp();
        edits.Should().ContainSingle("there's nothing left to find");
    });

    // The missed edit leaves every position as it was, so what is around the caret looks right.
    [Fact]
    public Task AKeyAfterAMissedEditFindsBothByComparingTheWholeText() => WithPage(page => {
        page.ShowText(ManyLines, ".cs");
        var far = ManyLines.IndexOf("value35", StringComparison.Ordinal);
        page.BeforeReadingWhole = static () => throw new OutOfMemoryException();
        page.ReplaceRange(far, far + 7, "other35");
        page.IsBehind.Should().BeTrue();
        page.Editor.Select(Middle..Middle);
        var (count, found) = (page.EditCount, page.EditsFoundNearSelection);
        var expected = ManyLines.Remove(far, 7).Insert(far, "other35").Insert(Middle, "x");

        KeyPresser.PressKey(page.Editor.NativeHandle, KeyPresser.X, 'x');
        page.IsBehind.Should().BeTrue("there's too little memory still");
        page.EditCount.Should().Be(count + 1);

        page.BeforeReadingWhole = null;
        KeyPresser.PressKey(page.Editor.NativeHandle, KeyPresser.X, 'x');
        page.IsBehind.Should().BeFalse();
        page.EditsFoundNearSelection.Should().Be(found);
        page.Text.Should().Be(expected.Insert(Middle, "x")).And.Be(page.Editor.Value);
        StartsOf(page.Lines).Should().Equal(StartsIn(page.Text));

        KeyPresser.PressKey(page.Editor.NativeHandle, KeyPresser.X, 'x');
        page.EditsFoundNearSelection.Should().Be(found + 1, "the next is found around the caret again");
        page.Text.Should().Be(page.Editor.Value);
    });

    [Fact]
    public Task ANewTextLeavesNoEditToFind() => WithPage(page => {
        page.ShowText("one\n", ".cs");
        page.BeforeReadingWhole = static () => throw new OutOfMemoryException();
        page.ReplaceRange(0, 3, "two");
        page.IsBehind.Should().BeTrue();

        page.ShowText("three\n", ".cs");

        page.IsBehind.Should().BeFalse();
        page.Text.Should().Be("three\n");
    });

    /// <summary><c>WM_SETTEXT</c> (<c>WinUser.h</c>): replaces a window's whole text.</summary>
    private const int WmSetText = 0x000C;

    [Fact]
    public Task RejectsMissingArguments() => WithPage(page => {
        ((Action)(() => page.ShowText(null!, ".cs"))).Should().Throw<ArgumentNullException>();
        ((Action)(() => page.ShowText("", null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => page.SetText(null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => page.SetLanguage(null!))).Should().Throw<ArgumentNullException>();
        ((Action)(() => page.Theme = null!)).Should().Throw<ArgumentNullException>();
        ((Action)(() => EditorPage.ToPlainLines(null!))).Should().Throw<ArgumentNullException>();
    });

    [Fact]
    public Task RejectsAMissingCatalogOrTheme() => Gui.Run(() => {
        Frame frame = new(null, nameof(RejectsAMissingCatalogOrTheme));
        try {
            ((Action)(() => _ = new EditorPage(frame, null!, LightPlus))).Should().Throw<ArgumentNullException>();
            ((Action)(() => _ = new EditorPage(frame, Catalog, null!))).Should().Throw<ArgumentNullException>();
        } finally {
            frame.Destroy();
        }
    });
}
