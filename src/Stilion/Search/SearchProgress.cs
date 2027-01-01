using System.Diagnostics;
using System.Globalization;
using Oire.Stilion.Documents;
using Oire.Stilion.Ui;
using Oire.Stilion.Ui.Panes;
using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Search;

/// <summary>
/// Tells how the search under way goes: on the page, the number of results so far and, from the first second on, a moving
/// bar and how to stop it; and to the user of a screen reader, the number once the search takes long, and now and then after.
/// A quick search shows nothing but its end, and says nothing before it.
/// </summary>
/// <remarks>
/// The bar has no numbers, so a screen reader has nothing to read in it, and nothing on the page that has the focus says how
/// far the search is: that is why it's said. Every member must be called on the GUI thread.
/// </remarks>
internal sealed class SearchProgress: IDisposable {
    /// <summary>How often the number shown follows the results.</summary>
    private static readonly TimeSpan ShownInterval = TimeSpan.FromMilliseconds(250);

    /// <summary>When the bar and Stop show.</summary>
    internal static readonly TimeSpan LongAfter = TimeSpan.FromSeconds(1);

    /// <summary>When the number is said for the first time.</summary>
    internal static readonly TimeSpan SaidAfter = TimeSpan.FromSeconds(3);

    /// <summary>How long it stays unsaid after that.</summary>
    internal static readonly TimeSpan SaidInterval = TimeSpan.FromSeconds(10);

    private readonly MainWindow window;
    private readonly SearchPane pane;
    private IDelayTimer timer = new DelayTimer();
    private long started;

    /// <summary>When the number is said next, counted from the start.</summary>
    private TimeSpan nextSaid;

    /// <summary>What was said last; null for nothing yet.</summary>
    private string? said;

    /// <summary>Tells of the searches whose results <paramref name="pane"/> shows, in <paramref name="window"/>.</summary>
    public SearchProgress(MainWindow window, SearchPane pane) {
        ArgumentNullException.ThrowIfNull(window);
        ArgumentNullException.ThrowIfNull(pane);

        this.window = window;
        this.pane = pane;
        timer.Elapsed += OnElapsed;
    }

    /// <summary>Whether the number may be said now.</summary>
    public required Func<bool> CanSay { get; init; }

    /// <summary>
    /// What waits until the number is shown next: WxKit's timer, or one tests fire themselves, so that nothing shows by
    /// itself however long a test takes. Setting it disposes the one before.
    /// </summary>
    internal IDelayTimer Timer {
        get => timer;
        set {
            ArgumentNullException.ThrowIfNull(value);

            timer.Elapsed -= OnElapsed;
            timer.Dispose();
            timer = value;
            timer.Elapsed += OnElapsed;
        }
    }

    /// <summary>A search starts, in place of the one before, if that hasn't ended.</summary>
    public void Start() {
        End();
        started = Stopwatch.GetTimestamp();
        nextSaid = SaidAfter;
        said = null;
        // TRANSLATORS: Shown on the search page until the search has ended.
        pane.ShowStatus(_("Searching..."));
        timer.Start(ShownInterval);
    }

    /// <summary>The search has ended, or was stopped: whoever knows how shows it.</summary>
    public void End() {
        timer.Stop();
        pane.ShowSearching(false);
    }

    /// <summary>Shows, and says if it's time to, how many results there are <paramref name="elapsed"/> after the start.</summary>
    internal void Show(TimeSpan elapsed) {
        if (!window.IsOpen) {
            return;
        }

        var status = _("Searching...");
        if (pane.Results.Files.Count > 0) {
            status = Sentences.Join(status, DescribeSoFar());
        }

        if (elapsed >= LongAfter) {
            pane.ShowSearching(true);
            // TRANSLATORS: Shown on the search page while a search takes long, after "Searching..." and the number of results
            // so far. Stop is the button there: name it as you translated it.
            status = Sentences.Join(status, _("Press Stop to end the search."));
        }

        pane.ShowStatus(status);
        if (elapsed < nextSaid) {
            return;
        }

        nextSaid = elapsed + SaidInterval;
        // The end is said wherever the user is by then; what comes before isn't worth it while they use another program.
        if (CanSay() && window.Notifications.IsAppActive() && DescribeSoFar() is var soFar && soFar != said) {
            said = soFar;
            window.Announcer.Announce(soFar, AnnouncementPriority.Medium);
        }
    }

    /// <inheritdoc/>
    public void Dispose() => timer.Dispose();

    private void OnElapsed(object? sender, EventArgs e) {
        // First, so that an end of the search as it's shown stops it.
        timer.Start(ShownInterval);
        Show(Stopwatch.GetElapsedTime(started));
    }

    /// <summary>"12,400 results in 3 files so far."</summary>
    private string DescribeSoFar() {
        var count = pane.Results.MatchCount;
        if (count == 0) {
            // TRANSLATORS: Said while a search goes on that has found nothing yet.
            return _("No results so far.");
        }

        // TRANSLATORS: Shown, and said now and then, while a search goes on: {0} is how many matches it has found, and {1} is
        // "{0} files", translated with its own plurals, as in "{0} results in {1}."
        return _n(
            "{0} result in {1} so far.",
            "{0} results in {1} so far.",
            count,
            count.ToString("N0", CultureInfo.CurrentCulture),
            SearchController.DescribeFiles(pane.Results.Files.Count)
        );
    }
}
