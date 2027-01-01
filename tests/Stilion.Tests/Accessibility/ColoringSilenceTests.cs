using System.Diagnostics;
using AwesomeAssertions;
using AwesomeAssertions.Execution;
using Oire.Stilion.Coloring;
using Oire.Stilion.Ui;
using Oire.Stilion.Utils.Constants;
using TextMateSharp.Grammars;
using WxKit;

namespace Oire.Stilion.Tests.Accessibility;

/// <summary>
/// Coloring, through WxKit's <see cref="TextCtrl.SetStyles"/> (<see cref="TextColorizer"/>), must
/// raise nothing a screen reader announces, on either channel a screen reader hears an edit control
/// through: MSAA WinEvents, and UI Automation events. The editor page refuses
/// RichEdit's own UI Automation provider (<see cref="UiaProviderBlocker"/>), which raised a text
/// change and a value change for every color; UI Automation clients read the editor through UI
/// Automation's own RichEdit proxy (UIAutomationCore) instead. The control tests come first, so a
/// recorder that hears nothing can't make a silence test pass: typing is heard on MSAA with the
/// provider refused, and with RichEdit's own provider handed back, both recorders hear typing and
/// the same coloring.
/// </summary>
/// <remarks>
/// <para>
/// With the provider refused, the UI Automation half of a silence test proves little: the managed
/// client in this process reads the editor through the managed proxy of its own, which raises no
/// event for typing either. That the native proxy Narrator gets raises nothing for coloring rests
/// on Task 12's run with a native client from another process (<c>docs/spikes/coloring.md</c>)
/// and on the manual Narrator check.
/// </para>
/// <para>
/// The page's coloring is turned off before the text goes in, so the only coloring is the test's
/// own: its controller would otherwise color the view while the control tests listen to typing.
/// </para>
/// </remarks>
public sealed class ColoringSilenceTests: IAsyncLifetime {
    /// <summary>A few hundred lines, as GUI tests use, rather than the 5,000 the measurements use.</summary>
    private const int SampleLineCount = 300;

    /// <summary>
    /// The lines colored: more than the window shows at its fixed size, as the viewport with its
    /// margin will be.
    /// </summary>
    private const int ColoredLineCount = 100;

    /// <summary>
    /// How long to wait for events that don't come. UI Automation delivers events asynchronously,
    /// so silence can't be waited for, only given time to break.
    /// </summary>
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromMilliseconds(500);

    private static readonly GrammarCatalog Catalog = new();
    private static readonly ThemeColors LightPlus = Catalog.LoadTheme(ThemeName.LightPlus);
    private static readonly ThemeColors DarkPlus = Catalog.LoadTheme(ThemeName.DarkPlus);

    /// <summary>The size the frame holding the page is shown at, in device-independent pixels.</summary>
    private static readonly Size FrameSize = new(800, 600);

    private Frame? window;
    private EditorPage? page;
    private TextColorizer? colorizer;
    private LineTokenizer? tokenizer;
    private nint editorHandle;

    private TextCtrl Editor => page!.Editor;

    /// <summary>
    /// Shows an editor page filling a frame at a fixed size, holding a few hundred lines of C#,
    /// focused, with the insertion point on a visible line, the way a screen reader user would be
    /// reading it.
    /// </summary>
    public async ValueTask InitializeAsync() {
        var text = SampleSources.Build(SampleLanguage.CSharp, SampleLineCount);
        var grammar = Catalog.FindGrammar(SampleSources.GetExtension(SampleLanguage.CSharp))!;
        tokenizer = new LineTokenizer(grammar, LightPlus);
        tokenizer.Load(text);

        editorHandle = await Gui.Run(() => {
            window = new Frame(null, nameof(ColoringSilenceTests));
            window.Size = window.FromDip(FrameSize);
            page = new EditorPage(window, Catalog, LightPlus) { IsColoringOn = false };
            window.ShowWithoutActivating();
            page.SetText(text);
            Editor.EmptyUndoBuffer();
            Editor.IsModified = false;
            Editor.SetFocus();
            var position = tokenizer.GetLineStart(5) + 4;
            Editor.Select(position..position);
            colorizer = new TextColorizer(Editor);
            return Editor.NativeHandle;
        });
    }

    public async ValueTask DisposeAsync() => await Gui.Run(() => window?.Destroy());

    // RichEdit's own WinEvents for a typed character are the caret moving and the text selection
    // changing; it raises no EVENT_OBJECT_VALUECHANGE of its own (docs/spikes/coloring.md). They
    // come with the UI Automation provider refused, as the page has it.
    [Fact]
    public Task WinEventRecorderHearsAWrittenCharacter() => Gui.Run(async () => {
        using WinEventRecorder recorder = new(editorHandle);

        Editor.WriteText("x");

        await Gui.WaitUntil(() => recorder.Announced.Any(IsTextSelectionChange) && recorder.Announced.Any(IsCaretMove));
    });

    // With a UI Automation client listening to RichEdit's own provider, as a screen reader would,
    // UI Automation passes the provider's events on as WinEvents too, value changes among them.
    [Fact]
    public async Task WinEventRecorderHearsAWrittenCharacterAsAValueChangeFromRichEditsOwnProvider() {
        await HandRichEditsOwnProviderBack();
        using UiaEventRecorder uiaRecorder = new(editorHandle);

        await Gui.Run(async () => {
            using WinEventRecorder recorder = new(editorHandle);

            Editor.WriteText("x");

            await Gui.WaitUntil(() =>
                recorder.Announced.Any(recorded => recorded.EventType == WinEvent.ObjectValueChange)
            );
        });
    }

    [Fact]
    public async Task UiaEventRecorderHearsAWrittenCharacterFromRichEditsOwnProviderWithinTheQuietPeriod() {
        await HandRichEditsOwnProviderBack();
        using UiaEventRecorder recorder = new(editorHandle);

        // The quickest of a few: a busy computer may hold up any one of them.
        var quickest = TimeSpan.MaxValue;
        for (var tries = 0; tries < 5 && quickest >= QuietPeriod; tries++) {
            recorder.Clear();
            var writtenAt = await Gui.Run(() => {
                var timestamp = Stopwatch.GetTimestamp();
                Editor.WriteText("x");
                return timestamp;
            });
            var textChanged = await WaitForEvent(recorder, "TextPattern.TextChangedEvent");

            textChanged.Should().NotBeNull("writing a character raises a UI Automation text change");
            var took = Stopwatch.GetElapsedTime(writtenAt, textChanged!.ArrivedAt);
            quickest = took < quickest ? took : quickest;
        }

        quickest.Should().BeLessThan(QuietPeriod, "the silence tests wait that long for events that would come");
    }

    // The same coloring as the silence test's, with RichEdit's own provider handed back: both
    // recorders hear it, so it's refusing the provider that makes the silence test pass.
    [Fact]
    public async Task ApplyIsHeardWithRichEditsOwnProvider() {
        await HandRichEditsOwnProviderBack();

        var (winEvents, _, uiaEvents) = await RecordColoring(
            () => colorizer!.Apply(tokenizer!.GetRuns(0, ColoredLineCount - 1))
        );

        using (new AssertionScope()) {
            uiaEvents.Should().Contain(recorded => recorded.Name == "TextPattern.TextChangedEvent");
            winEvents.Should().Contain(recorded => recorded.EventType == WinEvent.ObjectValueChange);
        }
    }

    [Fact]
    public Task ApplyRaisesNothingAScreenReaderAnnounces() => ExpectSilence(() => {
        var runs = tokenizer!.GetRuns(0, ColoredLineCount - 1);
        var keyword = runs.First(run => run.Color != LightPlus.DefaultForeground);
        colorizer!.GetColor(keyword.Start).Should().NotBe(keyword.Color, "the baseline is text not yet colored");

        colorizer.Apply(runs);

        colorizer.GetColor(keyword.Start).Should().Be(keyword.Color, "coloring did color the text");
    });

    [Fact]
    public Task SetDefaultColorRaisesNothingAScreenReaderAnnounces() => ExpectSilence(() => {
        // Dark+'s, not Light+'s: Light+'s default is black, which the text already is, and setting
        // the color it already has would change nothing and so prove nothing.
        var color = DarkPlus.DefaultForeground;
        colorizer!.GetColor(0).Should().NotBe(color, "the baseline is text in another color");

        colorizer.SetDefaultColor(color);

        colorizer.GetColor(0).Should().Be(color, "coloring did color the text");
    });

    private static bool IsTextSelectionChange(RecordedWinEvent recorded) =>
        recorded.EventType == WinEvent.ObjectTextSelectionChanged;

    private static bool IsCaretMove(RecordedWinEvent recorded) =>
        recorded.EventType == WinEvent.ObjectLocationChange && recorded.ObjectId == ObjectId.Caret;

    /// <summary>
    /// Takes the page's refusal away, so UI Automation clients that ask from now on get
    /// RichEdit's own provider, as they would without <see cref="UiaProviderBlocker"/>.
    /// </summary>
    private Task HandRichEditsOwnProviderBack() => Gui.Run(() => page!.UiaProviderBlocker.Dispose());

    /// <summary>
    /// Expects no event a screen reader announces on either channel while <paramref name="color"/>
    /// runs (see <see cref="RecordColoring"/>).
    /// </summary>
    private async Task ExpectSilence(Action color) {
        var (winEvents, announced, uiaEvents) = await RecordColoring(color);

        using (new AssertionScope()) {
            announced.Should().BeEmpty(
                "coloring raises no WinEvent a screen reader announces ({0} in all; the first ones: {1})",
                announced.Count,
                String.Join(", ", winEvents.Take(12))
            );
            uiaEvents.Should().BeEmpty(
                "coloring raises no UI Automation event a screen reader announces ({0} in all: {1})",
                uiaEvents.Count,
                String.Join(
                    ", ",
                    uiaEvents.GroupBy(recorded => recorded.Name).Select(group => $"{group.Count()} {group.Key}")
                )
            );
        }
    }

    /// <summary>
    /// Listens on both channels while <paramref name="color"/> runs on the GUI thread, lets the
    /// event loop go idle, and waits <see cref="QuietPeriod"/>. A UI Automation client listens
    /// throughout, as a screen reader does, so the WinEvents UI Automation passes a provider's
    /// events on as are heard too. With RichEdit's own provider, which tells the client of every color, this takes many times
    /// as long, and a busy computer longer than a test usually has.
    /// </summary>
    /// <returns>Every WinEvent for the editor, those a screen reader announces, and the UI Automation events.</returns>
    private async Task<(
        IReadOnlyList<RecordedWinEvent> WinEvents,
        IReadOnlyList<RecordedWinEvent> Announced,
        IReadOnlyList<RecordedUiaEvent> UiaEvents
    )> RecordColoring(Action color) {
        using UiaEventRecorder uiaRecorder = new(editorHandle);

        var (winEvents, announced) = await Gui.Run(async () => {
            using WinEventRecorder winEventRecorder = new(editorHandle);

            // Whatever showing and loading the window raised arrives first, and isn't coloring's.
            await WaitUntilIdle();
            await Task.Delay(QuietPeriod);
            winEventRecorder.Clear();
            uiaRecorder.Clear();

            var selectionStart = Editor.SelectionStart;
            color();
            Editor.SelectionStart.Should().Be(selectionStart);

            await WaitUntilIdle();
            await Task.Delay(QuietPeriod);
            return (winEventRecorder.Events, winEventRecorder.Announced);
        }, 3 * Gui.Timeout);
        return (winEvents, announced, uiaRecorder.Events);
    }

    /// <summary>Lets the event loop run until the window next goes idle.</summary>
    private async Task WaitUntilIdle() {
        var idle = false;
        void OnIdle(object? sender, IdleEventArgs e) => idle = true;

        window!.Idle += OnIdle;
        try {
            await Gui.WaitUntil(() => idle);
        } finally {
            window.Idle -= OnIdle;
        }
    }

    /// <summary>
    /// Waits, off the GUI thread, for the first event named <paramref name="name"/>, up to
    /// <see cref="Gui.Timeout"/>; null if none came.
    /// </summary>
    private static async Task<RecordedUiaEvent?> WaitForEvent(UiaEventRecorder recorder, string name) {
        var deadline = DateTime.UtcNow + Gui.Timeout;
        while (DateTime.UtcNow < deadline) {
            var recorded = recorder.Events.FirstOrDefault(recorded => recorded.Name == name);
            if (recorded is not null) {
                return recorded;
            }

            await Task.Delay(10);
        }

        return null;
    }
}
