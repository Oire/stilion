using System.Diagnostics;
using Oire.Punctum.Coloring.Tom;
using Oire.Punctum.Engine.Text;
using TextMateSharp.Grammars;
using WxKit;

namespace Oire.Punctum.Coloring;

/// <summary>
/// Keeps the lines of a RichEdit text control that are in view colored, while the user scrolls and
/// types: it tracks each edit, re-tokenizes from the changed line until the state settles, and
/// colors through TOM only the lines in view (with <see cref="Viewport.Margin"/>) that need it.
/// </summary>
/// <remarks>
/// <para>
/// Every color RichEdit sets is work, and raised UI Automation events while RichEdit's own UI
/// Automation provider was in use (the spike window now refuses it, see
/// <see cref="UiaProviderBlocker"/> and <c>docs/spikes/coloring.md</c>), so the controller never
/// sets a color the text already shows: <see cref="ShownColorTracker"/> keeps what each line
/// shows, and only the stretches that differ are colored.
/// </para>
/// <para>
/// Every member must be called on the GUI thread. The controller releases its TOM document when the
/// control is destroyed, or on <see cref="Dispose"/>, whichever comes first.
/// </para>
/// </remarks>
internal sealed class ColoringController: IDisposable {
    /// <summary>
    /// How long each idle time tokenizes the lines not yet tokenized, so that a key pressed
    /// meanwhile waits for no more than that.
    /// </summary>
    internal static readonly TimeSpan IdleTokenizingTime = TimeSpan.FromMilliseconds(8);

    private readonly TextCtrl control;
    private readonly ThemeColors theme;
    private readonly LineTokenizer tokenizer;
    private readonly ShownColorTracker shown;
    private readonly Viewport viewport;
    private readonly List<ColorRun> differences = [];
    private TextChangeTracker changes = new(String.Empty);
    private TomColorizer? colorizer;
    private long loadStarted;
    private int selectionStart;
    private int selectionLength;
    private bool canRedo;

    /// <summary>
    /// Starts coloring <paramref name="control"/> with <paramref name="grammar"/> and
    /// <paramref name="theme"/>, beginning with the text it holds now.
    /// </summary>
    /// <param name="control">A shown or hidden <c>MultiLine</c> <c>Rich2</c> text control.</param>
    /// <param name="grammar">The grammar, from <see cref="GrammarCatalog.FindGrammar"/>.</param>
    /// <param name="theme">The theme, from <see cref="GrammarCatalog.LoadTheme"/>.</param>
    public ColoringController(TextCtrl control, IGrammar grammar, ThemeColors theme) {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(grammar);
        ArgumentNullException.ThrowIfNull(theme);

        this.control = control;
        this.theme = theme;
        tokenizer = new LineTokenizer(grammar, theme);
        shown = new ShownColorTracker(tokenizer);
        viewport = new Viewport(control);
        colorizer = TomColorizer.Attach(control);

        control.TextChanged += OnTextChanged;
        control.KeyDown += OnKeyDown;
        control.Idle += OnIdle;
        control.SizeChanged += OnSizeChanged;
        control.Disposed += OnControlDisposed;

        try {
            Reload(control.Value);
        } catch {
            // Nothing may stay subscribed to the control, nor the TOM document held, for a
            // controller no one has.
            Dispose();
            throw;
        }
    }

    /// <summary>The colorizer, for reading colors back (tests and the smoke run).</summary>
    internal TomColorizer Colorizer => colorizer ?? throw new ObjectDisposedException(nameof(ColoringController));

    /// <summary>How many runs the controller has given the colorizer since it started: each one a color set.</summary>
    internal int AppliedRunCount { get; private set; }

    /// <summary>Whether every line is tokenized: lines are tokenized in steps after loading.</summary>
    internal bool IsFullyTokenized => tokenizer.IsFullyTokenized;

    /// <summary>
    /// How long the last coloring took and where the time went: a load, an edit, or a look at the
    /// view that set colors. A look at the view that set no color doesn't count.
    /// </summary>
    public ColoringTimes LastColoring { get; private set; }

    /// <summary>
    /// How long after the last load every line was tokenized, the steps taken when idle included:
    /// set on the load itself when the view holds every line, otherwise at the idle time that
    /// finds every line tokenized. Null until then.
    /// </summary>
    public TimeSpan? LoadTokenizedIn { get; private set; }

    /// <summary>
    /// Puts <paramref name="text"/> into the control, with no <see cref="TextCtrl.TextChanged"/>,
    /// colors it all in the theme's default color, then tokenizes and colors the lines in view.
    /// The rest is tokenized in steps when the application is idle.
    /// </summary>
    /// <param name="text">The document.</param>
    public void Load(string text) {
        ArgumentNullException.ThrowIfNull(text);
        _ = Colorizer;

        control.ChangeValue(text);
        Reload(control.Value);
    }

    /// <summary>Colors the lines in view, and the margin, that don't show their colors yet.</summary>
    /// <returns>How long it took and where the time went.</returns>
    public ColoringTimes ColorVisibleLines() => ColorVisibleLines(Stopwatch.GetTimestamp(), default, isEdit: false);

    /// <summary>
    /// Colors the lines in view that need it, for work that started at <paramref name="started"/>
    /// and has taken <paramref name="before"/> so far. A load or an edit always becomes
    /// <see cref="LastColoring"/>; a look at the view does when it set colors.
    /// </summary>
    private ColoringTimes ColorVisibleLines(long started, ColoringTimes before, bool isEdit) {
        var colorizer = Colorizer;
        var lines = viewport.GetLines(tokenizer.LineCount);
        differences.Clear();
        List<(int Line, IReadOnlyList<ColorRun> Runs)> colored = [];
        var tokenizing = before.Tokenizing;
        for (var line = lines.First; line <= lines.Last; line++) {
            if (shown.IsUpToDate(line)) {
                continue;
            }

            var tokenizingStarted = Stopwatch.GetTimestamp();
            var runs = tokenizer.GetLineRuns(line);
            tokenizing += Stopwatch.GetElapsedTime(tokenizingStarted);
            shown.AddDifferences(line, runs, differences);
            colored.Add((line, runs));
        }

        var applying = before.Applying;
        if (differences.Count > 0) {
            var applyingStarted = Stopwatch.GetTimestamp();
            colorizer.Apply(differences);
            applying += Stopwatch.GetElapsedTime(applyingStarted);
            AppliedRunCount += differences.Count;
        }

        // Recorded only once set: if Apply threw, these lines are compared with what they showed
        // before, and set again.
        foreach (var (line, runs) in colored) {
            shown.MarkShown(line, runs);
        }

        var times = before with {
            Total = Stopwatch.GetElapsedTime(started),
            Tokenizing = tokenizing,
            Applying = applying,
            RunCount = differences.Count,
        };
        if (isEdit || differences.Count > 0) {
            LastColoring = times;
        }

        return times;
    }

    /// <summary>
    /// Stops coloring and releases the TOM document. Call it before the control is destroyed, if it
    /// may be.
    /// </summary>
    public void Dispose() {
        if (colorizer is null) {
            return;
        }

        if (!control.IsDisposed) {
            control.TextChanged -= OnTextChanged;
            control.KeyDown -= OnKeyDown;
            control.Idle -= OnIdle;
            control.SizeChanged -= OnSizeChanged;
            control.Disposed -= OnControlDisposed;
        }

        colorizer.Dispose();
        colorizer = null;
    }

    /// <summary>
    /// Starts over with <paramref name="value"/>, the text the control holds. Tokenizing 5,000
    /// lines takes 0.5 to 1.6 seconds, so only the lines up to the end of the view are tokenized
    /// now (<c>docs/spikes/coloring.md</c>).
    /// </summary>
    private void Reload(string value) {
        var started = Stopwatch.GetTimestamp();
        loadStarted = started;
        LoadTokenizedIn = null;
        changes = new TextChangeTracker(value);
        RememberSelection();
        canRedo = control.CanRedo;
        tokenizer.LoadLines(value);
        var reading = Stopwatch.GetElapsedTime(started);

        var applyingStarted = Stopwatch.GetTimestamp();
        Colorizer.SetDefaultColor(theme.DefaultForeground);
        var applying = Stopwatch.GetElapsedTime(applyingStarted);

        shown.Reset(theme.DefaultForeground);
        ColorVisibleLines(started, new ColoringTimes { Reading = reading, Applying = applying }, isEdit: true);
        if (tokenizer.IsFullyTokenized) {
            LoadTokenizedIn = Stopwatch.GetElapsedTime(started);
        }
    }

    /// <summary>
    /// After an edit: re-tokenizes from the changed line, marks the lines whose colors may have
    /// changed, and colors those in view. The rest are colored when they come into view.
    /// </summary>
    /// <remarks>
    /// The change is taken with its slide (<see cref="TextChange.SlideLength"/>): the control gives
    /// a typed character the format of the one before it, which may not be where comparing the
    /// texts put it. It's also taken with the selection it replaced, as remembered before it
    /// (<see cref="RememberSelection"/>): the control gives text written over a selection one
    /// format, all of it, so every character of it may show another color, even where the texts
    /// agree, and even when the text is the same. An undo or a redo brings back text in the formats
    /// it had, over a span wider than the change (all the text a paste replaced), whatever coloring
    /// has set since, a theme switch included, even when the text is the same: what every line
    /// shows is forgotten, and the lines in view are colored all over again, which costs about
    /// 5 µs a color (<c>docs/spikes/coloring.md</c>). Coloring raises no
    /// <see cref="TextCtrl.TextChanged"/>, since <see cref="TomColorizer"/> turns <c>ENM_CHANGE</c>
    /// off, and should RichEdit send one anyway, with nothing selected and no undo or redo, the text
    /// hasn't changed and there's nothing to do.
    /// </remarks>
    private void OnTextChanged(object? sender, CommandEventArgs e) {
        e.Skip();
        if (colorizer is null) {
            return;
        }

        var started = Stopwatch.GetTimestamp();
        var value = control.Value;
        var change = changes.Update(value, selectionStart, selectionLength)?.IncludingSlide(value);
        RememberSelection();
        // An undo leaves something to redo, and a redo starts with something to redo. So does the
        // first edit after an undo, which then colors more than it needs to.
        var isUndoOrRedo = canRedo;
        canRedo = control.CanRedo;
        isUndoOrRedo |= canRedo;
        if (change is null && !isUndoOrRedo) {
            return;
        }

        var reading = Stopwatch.GetElapsedTime(started);
        var retokenizedCount = 0;
        var tokenizing = TimeSpan.Zero;
        try {
            if (change is not null) {
                shown.Apply(change);
                var tokenizingStarted = Stopwatch.GetTimestamp();
                var retokenized = tokenizer.Apply(change, value);
                tokenizing = Stopwatch.GetElapsedTime(tokenizingStarted);
                shown.Invalidate(retokenized);
                retokenizedCount = retokenized.Count;
            }

            if (isUndoOrRedo) {
                shown.Forget();
            }
        } catch {
            // The shadow copy has the new text already, and the lines may not: start all three
            // over from the text, so the next edit is compared with what they hold.
            Reload(value);
            throw;
        }

        ColorVisibleLines(
            started,
            new ColoringTimes { Reading = reading, Tokenizing = tokenizing, RetokenizedLineCount = retokenizedCount },
            isEdit: true
        );
    }

    /// <summary>
    /// When the application is idle: colors what has come into view, then tokenizes more of the
    /// lines not tokenized yet, and asks for more idle time until all are.
    /// </summary>
    private void OnIdle(object? sender, IdleEventArgs e) {
        e.Skip();
        if (colorizer is null) {
            return;
        }

        RememberSelection();
        ColorVisibleLines();
        if (!tokenizer.IsFullyTokenized && !tokenizer.TokenizeFor(IdleTokenizingTime)) {
            e.IsMoreRequested = true;
            return;
        }

        LoadTokenizedIn ??= Stopwatch.GetElapsedTime(loadStarted);
    }

    /// <summary>
    /// Before the control handles a key, which may paste or type over the selection: remembers the
    /// selection, in case it changed since the last idle time (keys pressed faster than the
    /// application goes idle).
    /// </summary>
    private void OnKeyDown(object? sender, KeyEventArgs e) {
        e.Skip();
        if (colorizer is not null) {
            RememberSelection();
        }
    }

    /// <summary>
    /// Remembers the selection, which the next edit may replace: after loading, after each edit, at
    /// each idle time (which follows a selection made with the mouse or the keyboard, before a menu
    /// or a context menu can paste over it) and before each key. Only a selection made by code and
    /// replaced before the next idle time goes unseen; one that is no longer there only makes the
    /// change wider (<see cref="TextChangeTracker.Update(String, Int32, Int32)"/>), which colors more,
    /// not less.
    /// </summary>
    private void RememberSelection() {
        selectionStart = control.SelectionStart;
        selectionLength = control.SelectionLength;
    }

    /// <summary>
    /// On a resize, whose new size is in place when this runs: colors what has come into view. A
    /// key press or a wheel turn scrolls only after its handler, so the idle time after it colors
    /// what it brought into view.
    /// </summary>
    private void OnSizeChanged(object? sender, NativeEventArgs e) {
        e.Skip();
        if (colorizer is not null) {
            ColorVisibleLines();
        }
    }

    /// <summary>The control is gone: its events with it, and the TOM document is released.</summary>
    private void OnControlDisposed(object? sender, EventArgs e) {
        colorizer?.Dispose();
        colorizer = null;
    }
}
