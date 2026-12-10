using System.Diagnostics;
using Oire.Punctum.Coloring.Tom;
using Oire.Punctum.Editing;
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
/// Every color RichEdit sets raises UI Automation events (<c>docs/spikes/coloring.md</c>), so the
/// controller never sets a color the text already shows: <see cref="ShownColorTracker"/> keeps
/// what each line shows, and only the stretches that differ are colored.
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
    private readonly RangeMode mode;
    private readonly LineTokenizer tokenizer;
    private readonly ShownColorTracker shown = new();
    private readonly Viewport viewport;
    private readonly List<ColorRun> differences = [];
    private TextChangeTracker changes = new(String.Empty);
    private TomColorizer? colorizer;
    private long loadStarted;

    /// <summary>
    /// Starts coloring <paramref name="control"/> with <paramref name="grammar"/> and
    /// <paramref name="theme"/>, beginning with the text it holds now.
    /// </summary>
    /// <param name="control">A shown or hidden <c>MultiLine</c> <c>Rich2</c> text control.</param>
    /// <param name="grammar">The grammar, from <see cref="GrammarCatalog.FindGrammar"/>.</param>
    /// <param name="theme">The theme, from <see cref="GrammarCatalog.LoadTheme"/>.</param>
    /// <param name="mode">How <see cref="TomColorizer"/> reaches each run's text.</param>
    public ColoringController(TextCtrl control, IGrammar grammar, ThemeColors theme, RangeMode mode = RangeMode.MovedRange) {
        ArgumentNullException.ThrowIfNull(control);
        ArgumentNullException.ThrowIfNull(grammar);
        ArgumentNullException.ThrowIfNull(theme);
        if (!Enum.IsDefined(mode)) {
            throw new ArgumentOutOfRangeException(nameof(mode), mode, null);
        }

        this.control = control;
        this.theme = theme;
        this.mode = mode;
        tokenizer = new LineTokenizer(grammar, theme);
        viewport = new Viewport(control);
        colorizer = TomColorizer.Attach(control);

        control.TextChanged += OnTextChanged;
        control.Idle += OnIdle;
        control.SizeChanged += OnViewportMayHaveMoved;
        control.MouseWheel += OnViewportMayHaveMoved;
        control.KeyDown += OnViewportMayHaveMoved;
        control.Disposed += OnControlDisposed;

        Reload(control.Value);
    }

    /// <summary>The colorizer, for reading colors back (tests and the smoke run).</summary>
    internal TomColorizer Colorizer => colorizer ?? throw new ObjectDisposedException(nameof(ColoringController));

    /// <summary>How many runs the controller has given the colorizer since it started: each one a color set.</summary>
    internal int AppliedRunCount { get; private set; }

    /// <summary>Whether every line is tokenized: lines are tokenized in steps after loading.</summary>
    internal bool IsFullyTokenized => tokenizer.IsFullyTokenized;

    /// <summary>The way <see cref="TomColorizer"/> reaches each run's text.</summary>
    internal RangeMode Mode => mode;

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
            var runs = tokenizer.GetRuns(line, line);
            tokenizing += Stopwatch.GetElapsedTime(tokenizingStarted);
            shown.AddDifferences(line, runs, differences);
            colored.Add((line, runs));
        }

        var applying = before.Applying;
        if (differences.Count > 0) {
            var applyingStarted = Stopwatch.GetTimestamp();
            colorizer.Apply(differences, mode);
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

    /// <summary>Stops coloring and releases the TOM document. Call it before the control is destroyed, if it may be.</summary>
    public void Dispose() {
        if (colorizer is null) {
            return;
        }

        if (!control.IsDisposed) {
            control.TextChanged -= OnTextChanged;
            control.Idle -= OnIdle;
            control.SizeChanged -= OnViewportMayHaveMoved;
            control.MouseWheel -= OnViewportMayHaveMoved;
            control.KeyDown -= OnViewportMayHaveMoved;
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
        tokenizer.LoadLines(value);
        var reading = Stopwatch.GetElapsedTime(started);

        var applyingStarted = Stopwatch.GetTimestamp();
        Colorizer.SetDefaultColor(theme.DefaultForeground);
        var applying = Stopwatch.GetElapsedTime(applyingStarted);

        shown.Reset(value, theme.DefaultForeground);
        ColorVisibleLines(started, new ColoringTimes { Reading = reading, Applying = applying }, isEdit: true);
        if (tokenizer.IsFullyTokenized) {
            LoadTokenizedIn = Stopwatch.GetElapsedTime(started);
        }
    }

    /// <summary>
    /// After an edit: re-tokenizes from the changed line, marks the lines whose colors may have
    /// changed, and colors those in view. The rest are colored when they come into view.
    /// </summary>
    private void OnTextChanged(object? sender, CommandEventArgs e) {
        e.Skip();
        // Coloring raises no TextChanged (TomColorizer turns ENM_CHANGE off), but should RichEdit
        // send one anyway, the text hasn't changed.
        if (colorizer is null || colorizer.IsColoring) {
            return;
        }

        var started = Stopwatch.GetTimestamp();
        var value = control.Value;
        var change = changes.Update(value);
        if (change is null) {
            return;
        }

        var reading = Stopwatch.GetElapsedTime(started);
        shown.Apply(change);
        var tokenizingStarted = Stopwatch.GetTimestamp();
        var retokenized = tokenizer.Apply(change, value);
        var tokenizing = Stopwatch.GetElapsedTime(tokenizingStarted);
        shown.Invalidate(retokenized);
        ColorVisibleLines(
            started,
            new ColoringTimes { Reading = reading, Tokenizing = tokenizing, RetokenizedLineCount = retokenized.Count },
            isEdit: true
        );
    }

    /// <summary>
    /// When the application is idle: colors what has come into view, then tokenizes more of the
    /// lines not tokenized yet, and asks for more idle time until all are.
    /// </summary>
    private void OnIdle(object? sender, IdleEventArgs e) {
        e.Skip();
        if (colorizer is null || colorizer.IsColoring) {
            return;
        }

        ColorVisibleLines();
        if (!tokenizer.IsFullyTokenized && !tokenizer.TokenizeFor(IdleTokenizingTime)) {
            e.IsMoreRequested = true;
            return;
        }

        LoadTokenizedIn ??= Stopwatch.GetElapsedTime(loadStarted);
    }

    /// <summary>
    /// On a resize, a wheel turn and a key press: colors what has come into view. A key press or a
    /// wheel turn scrolls only after its handler; the idle time after it catches that.
    /// </summary>
    private void OnViewportMayHaveMoved(object? sender, NativeEventArgs e) {
        e.Skip();
        if (colorizer is not null && !colorizer.IsColoring) {
            ColorVisibleLines();
        }
    }

    /// <summary>The control is gone: its events with it, and the TOM document is released.</summary>
    private void OnControlDisposed(object? sender, EventArgs e) {
        colorizer?.Dispose();
        colorizer = null;
    }
}
