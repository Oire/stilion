using System.Diagnostics;
using AwesomeAssertions;
using AwesomeAssertions.Execution;
using Oire.Punctum.Coloring;
using Oire.Punctum.Coloring.Tom;
using Oire.Punctum.Ui;
using Oire.Punctum.Utils.Constants;
using TextMateSharp.Grammars;
using WxKit;

namespace Oire.Punctum.Tests.Accessibility;

/// <summary>
/// Coloring must raise nothing a screen reader announces, on either channel a screen reader hears
/// an edit control through: MSAA WinEvents, and the UI Automation events of RichEdit's own
/// provider. The control tests come first, so a recorder that hears nothing can't make a silence
/// test pass.
/// </summary>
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

    /// <summary>Why the Apply silence tests are skipped: they fail, and the failure is the spike's finding.</summary>
    private const string ApplyIsNotSilent =
        "⚠️ Coloring isn't silent. For every run whose color changes, RichEdit's UI Automation provider raises "
        + "one or two TextPattern.TextChangedEvent and as many ValuePattern.ValueProperty changes (514 runs: 548 to "
        + "782 of each), which UI Automation passes on as two EVENT_OBJECT_VALUECHANGE WinEvents per run (1,028); "
        + "the focused caret is also recreated once. Neither turning off ENM_CHANGE nor temporary formatting "
        + "silences them. The manual JAWS and NVDA check decides RichEdit or Scintilla (docs/spikes/coloring.md).";

    /// <summary>Why the SetDefaultColor silence test is skipped: it fails, and the failure is the spike's finding.</summary>
    private const string SetDefaultColorIsNotSilent =
        "⚠️ Coloring isn't silent. SetDefaultColor raises 2 TextPattern.TextChangedEvent and 2 ValuePattern.ValueProperty "
        + "changes, passed on as 2 EVENT_OBJECT_VALUECHANGE WinEvents, and recreates the focused caret. The manual "
        + "JAWS and NVDA check decides RichEdit or Scintilla (docs/spikes/coloring.md).";

    private static readonly GrammarCatalog Catalog = new();
    private static readonly ThemeColors LightPlus = Catalog.LoadTheme(ThemeName.LightPlus);
    private static readonly ThemeColors DarkPlus = Catalog.LoadTheme(ThemeName.DarkPlus);

    private SpikeWindow? window;
    private TomColorizer? colorizer;
    private LineTokenizer? tokenizer;
    private nint editorHandle;

    public static TheoryData<string> Modes => [.. Enum.GetNames<RangeMode>()];

    private TextCtrl Editor => window!.Editor;

    /// <summary>
    /// Shows a spike window holding a few hundred lines of C#, focused, with the insertion point on
    /// a visible line, the way a screen reader user would be reading it.
    /// </summary>
    public async ValueTask InitializeAsync() {
        var text = SampleSources.Build(SampleLanguage.CSharp, SampleLineCount);
        tokenizer = new LineTokenizer(Catalog.FindGrammar(SampleSources.GetExtension(SampleLanguage.CSharp))!, LightPlus);
        tokenizer.Load(text);

        editorHandle = await Gui.Run(() => {
            window = new SpikeWindow();
            window.Show();
            Editor.ChangeValue(text);
            Editor.EmptyUndoBuffer();
            Editor.DiscardEdits();
            Editor.SetFocus();
            var position = tokenizer.GetLineStart(5) + 4;
            Editor.SetSelection(position, position);
            colorizer = TomColorizer.Attach(Editor);
            return Editor.NativeHandle;
        });
    }

    public async ValueTask DisposeAsync() => await Gui.Run(() => {
        colorizer?.Dispose();
        window?.Destroy();
    });

    // RichEdit's own WinEvents for a typed character are the caret moving and the text selection
    // changing; it raises no EVENT_OBJECT_VALUECHANGE of its own (docs/spikes/coloring.md).
    [Fact]
    public Task WinEventRecorderHearsAWrittenCharacter() => Gui.Run(async () => {
        using WinEventRecorder recorder = new(editorHandle);

        Editor.WriteText("x");

        await Gui.WaitUntil(() => recorder.Announced.Any(IsTextSelectionChange));
    });

    // With a UI Automation client listening, as a screen reader is, UI Automation passes the
    // provider's events on as WinEvents too, value changes among them.
    [Fact]
    public async Task WinEventRecorderHearsAWrittenCharacterAsAValueChangeWhileUiaListens() {
        using UiaEventRecorder uiaRecorder = new(editorHandle);

        await Gui.Run(async () => {
            using WinEventRecorder recorder = new(editorHandle);

            Editor.WriteText("x");

            await Gui.WaitUntil(() => recorder.Announced.Any(recorded => recorded.EventType == WinEvent.ObjectValueChange));
        });
    }

    [Fact]
    public async Task UiaEventRecorderHearsAWrittenCharacterWithinTheQuietPeriod() {
        using UiaEventRecorder recorder = new(editorHandle);

        var writtenAt = await Gui.Run(() => {
            var timestamp = Stopwatch.GetTimestamp();
            Editor.WriteText("x");
            return timestamp;
        });
        var textChanged = await WaitForEvent(recorder, "TextPattern.TextChangedEvent");

        textChanged.Should().NotBeNull("writing a character raises a UI Automation text change");
        Stopwatch.GetElapsedTime(writtenAt, textChanged!.ArrivedAt).Should().BeLessThan(
            QuietPeriod,
            "the silence tests wait that long for events that would come"
        );
    }

    [Theory(Skip = ApplyIsNotSilent)]
    [MemberData(nameof(Modes))]
    public Task ApplyRaisesNothingAScreenReaderAnnounces(string modeName) => ExpectSilence(() => {
        var runs = tokenizer!.GetRuns(0, ColoredLineCount - 1);
        var keyword = runs.First(run => run.Color != LightPlus.DefaultForeground);
        colorizer!.GetColor(keyword.Start).Should().NotBe(keyword.Color, "the baseline is text not yet colored");

        colorizer.Apply(runs, Enum.Parse<RangeMode>(modeName));

        colorizer.GetColor(keyword.Start).Should().Be(keyword.Color, "coloring did color the text");
    });

    [Fact(Skip = SetDefaultColorIsNotSilent)]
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

    /// <summary>
    /// Listens on both channels while <paramref name="color"/> runs on the GUI thread, lets the
    /// event loop go idle, waits <see cref="QuietPeriod"/>, and expects no event a screen reader
    /// announces on either. A UI Automation client listens throughout, as a screen reader does, so
    /// the WinEvents UI Automation passes its provider's events on as are heard too.
    /// </summary>
    private async Task ExpectSilence(Action color) {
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
        });
        var uiaEvents = uiaRecorder.Events;

        using (new AssertionScope()) {
            announced.Should().BeEmpty(
                "coloring raises no WinEvent a screen reader announces ({0} in all; the first ones: {1})",
                announced.Count,
                String.Join(", ", winEvents.Take(12))
            );
            uiaEvents.Should().BeEmpty(
                "coloring raises no UI Automation event a screen reader announces ({0} in all: {1})",
                uiaEvents.Count,
                String.Join(", ", uiaEvents.GroupBy(recorded => recorded.Name).Select(group => $"{group.Count()} {group.Key}"))
            );
        }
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
