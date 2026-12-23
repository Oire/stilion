using System.Diagnostics;
using Oire.Stilion.Editing;
using Oire.Stilion.Engine.Text;
using Oire.Stilion.Ui;
using TextMateSharp.Grammars;
using WxKit;

namespace Oire.Stilion.Coloring;

/// <summary>
/// Keeps the lines of an <see cref="EditorPage"/>'s editor that are in view colored, while the user
/// scrolls and types: it takes each edit from the page (<see cref="EditorPage.Edited"/>),
/// tokenizes again from the changed line through the last line in view, and the rest, until the
/// state settles, while idle, and colors only the lines in view (with <see cref="Viewport.Margin"/>)
/// that need it, through WxKit's <see cref="TextCtrl.SetStyles"/> (<see cref="TextColorizer"/>).
/// </summary>
/// <remarks>
/// <para>
/// Every color RichEdit sets is work, and raised UI Automation events while RichEdit's own UI
/// Automation provider was in use (the page refuses it, see
/// <see cref="UiaProviderBlocker"/> and <c>docs/spikes/coloring.md</c>), so the controller never
/// sets a color the text already shows: <see cref="TextCtrl.SetStyles"/> doesn't skip one, so
/// <see cref="ShownColorTracker"/> keeps what each line shows, and only the stretches that differ
/// are colored.
/// </para>
/// <para>
/// Every member must be called on the GUI thread. The controller holds nothing native: its events
/// go with the control, and <see cref="Dispose"/> stops it while the control stays.
/// </para>
/// </remarks>
internal sealed class ColoringController: IDisposable {
    /// <summary>
    /// How long each idle time tokenizes the lines not yet tokenized, so that a key pressed
    /// meanwhile waits for no more than that.
    /// </summary>
    internal static readonly TimeSpan IdleTokenizingTime = TimeSpan.FromMilliseconds(8);

    private readonly EditorPage page;
    private readonly TextCtrl control;
    private readonly ThemeColors theme;
    private readonly LineTokenizer tokenizer;
    private readonly ShownColorTracker shown;
    private readonly Viewport viewport;
    private readonly List<ColorRun> differences = [];
    private readonly TextColorizer colorizer;
    private bool isStopped;
    private long loadStarted;
    private int lookedAtSelectionStart = -1;
    private int lookedAtSelectionLength = -1;
    private int lookedAtFirstLine = -1;

    /// <summary>
    /// Starts coloring <paramref name="page"/>'s editor with <paramref name="grammar"/> and
    /// <paramref name="theme"/>, beginning with the text it holds now.
    /// </summary>
    /// <param name="page">A shown or hidden editor page, whose text went in through the page.</param>
    /// <param name="grammar">The grammar, from <see cref="GrammarCatalog.FindGrammar"/>.</param>
    /// <param name="theme">The theme, from <see cref="GrammarCatalog.LoadTheme"/>.</param>
    public ColoringController(EditorPage page, IGrammar grammar, ThemeColors theme) {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(grammar);
        ArgumentNullException.ThrowIfNull(theme);

        this.page = page;
        control = page.Editor;
        this.theme = theme;
        tokenizer = new LineTokenizer(grammar, theme);
        shown = new ShownColorTracker(tokenizer);
        viewport = page.Viewport;
        colorizer = new TextColorizer(control);

        page.Edited += OnEdited;
        control.Idle += OnIdle;
        control.SizeChanged += OnSizeChanged;

        try {
            Reload(control.Value);
        } catch {
            // Nothing may stay subscribed to the control for a controller no one has.
            Dispose();
            throw;
        }
    }

    /// <summary>How many runs the controller has given <see cref="TextCtrl.SetStyles"/> since it started: each one a color set.</summary>
    internal int AppliedRunCount { get; private set; }

    /// <summary>
    /// How many idle times have looked at the view for lines to color: only those that found the
    /// selection or the first line in view moved since the last look.
    /// </summary>
    internal int IdleLookCount { get; private set; }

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
    /// Puts <paramref name="text"/> into the page (<see cref="EditorPage.SetText"/>), with no
    /// <see cref="EditorPage.Edited"/>, colors it all in the theme's default color, then tokenizes
    /// and colors the lines in view. The rest is tokenized in steps when the application is idle.
    /// </summary>
    /// <param name="text">The document, its line breaks <c>\n</c> alone.</param>
    public void Load(string text) {
        ArgumentNullException.ThrowIfNull(text);
        ObjectDisposedException.ThrowIf(isStopped, this);

        page.SetText(text);
        Reload(control.Value);
    }

    /// <summary>
    /// Colors the lines in view, and the margin, that don't show their colors yet, tokenizing them
    /// first if they need it: the lines a scroll or a jump brought into view.
    /// </summary>
    /// <returns>How long it took and where the time went.</returns>
    public ColoringTimes ColorVisibleLines() =>
        ColorVisibleLines(Stopwatch.GetTimestamp(), default, isEdit: false, isMarginTokenizedNow: true);

    /// <summary>
    /// Colors the lines in view that need it, for work that started at <paramref name="started"/>
    /// and has taken <paramref name="before"/> so far. A load or an edit always becomes
    /// <see cref="LastColoring"/>; a look at the view does when it set colors.
    /// </summary>
    /// <param name="started">When the work started.</param>
    /// <param name="before">What the work took before coloring.</param>
    /// <param name="isEdit">Whether the work is a load or an edit.</param>
    /// <param name="isMarginTokenizedNow">
    /// Whether the lines of the margin are tokenized now if they need it, as for lines a scroll
    /// brought into view; otherwise only those tokenized already are colored, and the idle time
    /// tokenizes and colors the rest in steps, as after an edit. The lines in view are tokenized now
    /// either way.
    /// </param>
    private ColoringTimes ColorVisibleLines(
        long started,
        ColoringTimes before,
        bool isEdit,
        bool isMarginTokenizedNow
    ) {
        ObjectDisposedException.ThrowIf(isStopped, this);
        var visible = viewport.GetVisibleLines(tokenizer.LineCount);
        var lines = Viewport.WithMargin(visible, tokenizer.LineCount);
        var tokenizing = before.Tokenizing;
        var tokenizingStarted = Stopwatch.GetTimestamp();
        tokenizer.GetLineRuns(isMarginTokenizedNow ? lines.Last : visible.Last);
        tokenizing += Stopwatch.GetElapsedTime(tokenizingStarted);
        TakeTokenizedLines();

        differences.Clear();
        List<(int Line, IReadOnlyList<ColorRun> Runs)> colored = [];
        for (var line = lines.First; line <= lines.Last; line++) {
            // A line still to be tokenized again keeps the colors it shows until it is.
            if (shown.IsUpToDate(line) || !tokenizer.IsTokenized(line)) {
                continue;
            }

            var runs = tokenizer.GetLineRuns(line);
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

    /// <summary>Stops coloring, leaving the colors the control shows as they are.</summary>
    public void Dispose() {
        if (isStopped) {
            return;
        }

        isStopped = true;
        page.Edited -= OnEdited;
        if (!control.IsDisposed) {
            control.Idle -= OnIdle;
            control.SizeChanged -= OnSizeChanged;
        }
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
        tokenizer.LoadLines(value);
        var reading = Stopwatch.GetElapsedTime(started);

        var applyingStarted = Stopwatch.GetTimestamp();
        colorizer.SetDefaultColor(theme.DefaultForeground);
        var applying = Stopwatch.GetElapsedTime(applyingStarted);

        shown.Reset(theme.DefaultForeground);
        ColorVisibleLines(
            started,
            new ColoringTimes { Reading = reading, Applying = applying },
            isEdit: true,
            isMarginTokenizedNow: true
        );
        if (tokenizer.IsFullyTokenized) {
            LoadTokenizedIn = Stopwatch.GetElapsedTime(started);
        }
    }

    /// <summary>
    /// After an edit the page found (<see cref="EditorPage.Edited"/>): tokenizes again from the
    /// changed line through the last line in view, and colors the lines in view whose colors may have
    /// changed. The lines after the view whose state the edit changed, the margin included, keep the
    /// colors they show until the idle time tokenizes them again, in steps, and colors those in the
    /// margin (<c>docs/spikes/coloring.md</c>, "Typing /* and the option for Phase 1"); the rest are
    /// colored when they come into view.
    /// </summary>
    /// <remarks>
    /// The page gives the change with its slide (<see cref="TextChange.SlideLength"/>): the control
    /// gives a typed character the format of the one before it, which may not be where comparing
    /// the texts put it. It also gives it with the selection it replaced: the control gives text
    /// written over a selection one format, all of it, so every character of it may show another
    /// color, even where the texts agree, and even when the text is the same. An undo or a redo
    /// brings back text in the formats it had, over a span wider than the change (all the text a
    /// paste replaced), whatever coloring has set since, a theme switch included, even when the text
    /// is the same: what every line shows is forgotten, and the lines in view are colored all over
    /// again, which costs about 5 µs a color (<c>docs/spikes/coloring.md</c>). The page knows an
    /// undo or a redo the app ran for sure (<see cref="EditedEventArgs.Kind"/>), and guesses one
    /// reached some other way (<see cref="EditedEventArgs.IsUndoOrRedo"/> covers both). Coloring raises no
    /// <see cref="TextCtrl.TextChanged"/>, since <see cref="TextCtrl.SetStyles"/> turns
    /// <c>ENM_CHANGE</c> off, so no edit comes of it.
    /// </remarks>
    private void OnEdited(object? sender, EditedEventArgs e) {
        if (isStopped) {
            return;
        }

        var started = e.Started;
        var value = e.Text;
        var change = e.Change;
        var reading = Stopwatch.GetElapsedTime(started);
        var retokenizedCount = 0;
        var tokenizing = TimeSpan.Zero;
        try {
            if (change is not null) {
                shown.Apply(change);
                var lastVisible = Math.Max(0, viewport.LastVisibleLine);
                var tokenizingStarted = Stopwatch.GetTimestamp();
                tokenizer.Apply(change, value, lastVisible);
                tokenizing = Stopwatch.GetElapsedTime(tokenizingStarted);
                retokenizedCount = TakeTokenizedLines();
            }

            if (e.IsUndoOrRedo) {
                shown.Forget();
            }
        } catch {
            // The page's shadow copy has the new text already, and the lines may not: start both
            // over from the text, so the next edit is compared with what they hold.
            Reload(value);
            throw;
        }

        ColorVisibleLines(
            started,
            new ColoringTimes { Reading = reading, Tokenizing = tokenizing, RetokenizedLineCount = retokenizedCount },
            isEdit: true,
            isMarginTokenizedNow: false
        );
        // The edit colored what's in view: the idle time after it has nothing to look at unless the
        // view or the selection moves again, and tokenizes the rest in steps.
        RememberLook();
    }

    /// <summary>
    /// Marks the lines the tokenizer tokenized since it was last asked as no longer showing their
    /// colors: their runs may differ from the ones they had.
    /// </summary>
    /// <returns>How many lines they were.</returns>
    private int TakeTokenizedLines() {
        var count = 0;
        foreach (var lines in tokenizer.TakeTokenizedLines()) {
            shown.Invalidate(lines);
            count += lines.Count;
        }

        return count;
    }

    /// <summary>
    /// When the application is idle: colors what has come into view, when the selection or the
    /// first line in view has moved since the last look, then tokenizes more of the lines not
    /// tokenized yet, or out of date since an edit, colors those in view and in the margin, and asks
    /// for more idle time until all are tokenized.
    /// </summary>
    /// <remarks>
    /// wxWidgets sends <c>Idle</c> after every message from another process, about 12 for each
    /// arrow press while a UI Automation client listens (<c>docs/spikes/coloring.md</c>), so an idle
    /// time with nothing moved returns at once. Nothing else brings lines into view without moving
    /// either: an edit colors at once (<see cref="OnEdited"/>), and so does a resize
    /// (<see cref="OnSizeChanged"/>) and word wrap (<see cref="EditorPage.IsWordWrapped"/>). The
    /// tokenizing in steps goes on whether anything moved or not.
    /// </remarks>
    private void OnIdle(object? sender, IdleEventArgs e) {
        e.Skip();
        if (isStopped) {
            return;
        }

        LookAtViewIfMoved();
        if (!tokenizer.IsFullyTokenized) {
            var isDone = tokenizer.TokenizeFor(IdleTokenizingTime);
            if (TakeTokenizedLines() > 0) {
                ColorVisibleLines(Stopwatch.GetTimestamp(), default, isEdit: false, isMarginTokenizedNow: false);
            }

            if (!isDone) {
                e.IsMoreRequested = true;
                return;
            }
        }

        LoadTokenizedIn ??= Stopwatch.GetElapsedTime(loadStarted);
    }

    /// <summary>
    /// Colors what has come into view, when the selection or the first display line in view differ
    /// from the last look; otherwise does nothing.
    /// </summary>
    private void LookAtViewIfMoved() {
        var selectionStart = control.SelectionStart;
        var selectionLength = control.SelectionLength;
        var firstLine = viewport.FirstVisibleDisplayLine;
        if (selectionStart == lookedAtSelectionStart
            && selectionLength == lookedAtSelectionLength
            && firstLine == lookedAtFirstLine) {
            return;
        }

        IdleLookCount++;
        ColorVisibleLines();
        // Remembered once colored: if coloring threw, the next idle time tries again.
        RememberLook(selectionStart, selectionLength, firstLine);
    }

    /// <summary>Remembers the selection and the first display line in view, read now, as the last look's.</summary>
    private void RememberLook() =>
        RememberLook(control.SelectionStart, control.SelectionLength, viewport.FirstVisibleDisplayLine);

    /// <summary>
    /// Remembers <paramref name="selectionStart"/>, <paramref name="selectionLength"/> and
    /// <paramref name="firstLine"/> as the last look's.
    /// </summary>
    private void RememberLook(int selectionStart, int selectionLength, int firstLine) {
        lookedAtSelectionStart = selectionStart;
        lookedAtSelectionLength = selectionLength;
        lookedAtFirstLine = firstLine;
    }

    /// <summary>
    /// On a resize, whose new size is in place when this runs: colors what has come into view. A
    /// key press or a wheel turn scrolls only after its handler, so the idle time after it colors
    /// what it brought into view.
    /// </summary>
    private void OnSizeChanged(object? sender, NativeEventArgs e) {
        e.Skip();
        if (!isStopped) {
            ColorVisibleLines();
        }
    }
}
