using Refractor;
using Serilog;
using WxKit;

namespace Oire.Punctum.Ui;

/// <summary>
/// Announces through the running screen reader, by way of prism (Refractor): JAWS, NVDA, ZoomText and
/// the others prism finds. It speaks only when prism's best backend is a screen reader, never through a
/// speech engine such as OneCore or SAPI, so with no screen reader it stays silent.
/// </summary>
/// <remarks>
/// <para>
/// It follows screen readers starting and stopping: prism's availability polling reports each change on
/// a thread of its own, and the best backend is created again on the GUI thread. A backend that fails is
/// logged once and dropped, and the announcer stays quiet until the next change; it never throws for a
/// backend's failure.
/// </para>
/// <para>
/// prism reaches Narrator only through its UI Automation backend, which it never picks as the best one,
/// so with Narrator alone this announcer is silent; <see cref="CompositeAnnouncer"/> falls back to the
/// window's <see cref="LiveRegion"/> then. Every member must be called on the GUI thread.
/// </para>
/// </remarks>
internal sealed class PrismAnnouncer: IAnnouncer, IDisposable {
    private readonly Func<Prism, Backend> createBackend;
    private readonly ILogger logger;
    private readonly Prism? prism;
    private Backend? backend;
    private bool prefersOutput;
    private bool disposed;

    /// <summary>Starts prism and picks its best backend.</summary>
    /// <param name="logger">Where problems are logged; Serilog's shared logger when null.</param>
    /// <exception cref="InvalidOperationException">Not on the GUI thread.</exception>
    public PrismAnnouncer(ILogger? logger = null) : this(static prism => prism.CreateBest(), null, logger) {
    }

    /// <summary>
    /// Starts prism with <paramref name="registry"/> and has <paramref name="createBackend"/> pick the
    /// backend, so tests use a backend that never makes a real screen reader speak.
    /// </summary>
    /// <param name="createBackend">Returns an initialized backend; called again after each availability change.</param>
    /// <param name="registry">The backends prism knows, custom ones included; prism's built-in set when null.</param>
    /// <param name="logger">Where problems are logged; Serilog's shared logger when null.</param>
    /// <exception cref="InvalidOperationException">Not on the GUI thread.</exception>
    internal PrismAnnouncer(Func<Prism, Backend> createBackend, Registry? registry, ILogger? logger) {
        ArgumentNullException.ThrowIfNull(createBackend);
        VerifyGuiThread();

        this.createBackend = createBackend;
        this.logger = (logger ?? Log.Logger).ForContext<PrismAnnouncer>();
        try {
            prism = new Prism(new PrismOptions { Registry = registry, AvailabilityChanged = OnAvailabilityChanged });
        } catch (PrismException ex) {
            this.logger.Warning(ex, "Announcer: prism didn't start; announcements through it stay silent");

            return;
        }

        StartBackend();
    }

    /// <summary>Whether announcements reach a screen reader: the best backend is one, and it hasn't failed.</summary>
    public bool IsScreenReader => backend is not null;

    /// <summary>The name of the backend prism picked last, such as <c>JAWS</c>, or null when none started.</summary>
    public string? BackendName { get; private set; }

    /// <summary>
    /// Announces <paramref name="message"/> through the screen reader, if one is running; otherwise does
    /// nothing. <see cref="AnnouncementPriority.High"/> interrupts what the screen reader is saying.
    /// </summary>
    /// <exception cref="InvalidOperationException">Not on the GUI thread.</exception>
    public void Announce(string message, AnnouncementPriority priority) => TryAnnounce(message, priority);

    /// <summary>
    /// Announces <paramref name="message"/> through the screen reader, if one is running, as speech and,
    /// where the backend takes it, braille. <see cref="AnnouncementPriority.High"/> interrupts what the
    /// screen reader is saying; the other priorities queue behind it.
    /// </summary>
    /// <returns>
    /// Whether a screen reader took it: false when prism's best backend isn't a screen reader, or it
    /// failed just now. An empty message is taken, as there is nothing to say.
    /// </returns>
    /// <exception cref="InvalidOperationException">Not on the GUI thread.</exception>
    public bool TryAnnounce(string message, AnnouncementPriority priority) {
        ArgumentNullException.ThrowIfNull(message);
        VerifyGuiThread();

        if (backend is null) {
            return false;
        }

        // prism refuses a string with a NUL in it.
        var text = message.Replace('\0', ' ').Trim();
        if (text.Length == 0) {
            return true;
        }

        var interrupt = priority == AnnouncementPriority.High;
        try {
            if (prefersOutput) {
                backend.Output(text, interrupt);
            } else {
                backend.Speak(text, interrupt);
            }

            return true;
        } catch (PrismException ex) {
            logger.Warning(
                ex,
                "Announcer: {Backend} failed to speak; silent until a screen reader starts or stops",
                BackendName
            );
            ReleaseBackend();

            return false;
        }
    }

    /// <summary>Stops prism and its polling, and releases the backend.</summary>
    /// <exception cref="InvalidOperationException">Not on the GUI thread.</exception>
    public void Dispose() {
        VerifyGuiThread();
        if (disposed) {
            return;
        }

        disposed = true;
        ReleaseBackend();
        prism?.Dispose();
    }

    /// <summary>A new backend of <paramref name="id"/>, initialized; for tests and the smoke run.</summary>
    internal static Backend CreateInitialized(Prism prism, BackendId id) {
        ArgumentNullException.ThrowIfNull(prism);

        var created = prism.Create(id);
        try {
            created.Initialize();

            return created;
        } catch {
            created.Dispose();
            throw;
        }
    }

    /// <summary>
    /// prism's report that a backend became available or unavailable, on prism's poll thread: the best
    /// backend is picked again on the GUI thread.
    /// </summary>
    internal void OnAvailabilityChanged(BackendId id, string name, bool isAvailable) {
        try {
            Application.Post(() => {
                if (disposed) {
                    return;
                }

                logger.Information(
                    "Announcer: {Name} became {State}; picking the best backend again",
                    name,
                    isAvailable ? "available" : "unavailable"
                );
                StartBackend();
            });
        } catch (InvalidOperationException) {
            // The application has stopped; there's nothing left to announce in.
        }
    }

    /// <summary>Has <see cref="createBackend"/> pick a backend, keeping it only if it's a screen reader.</summary>
    private void StartBackend() {
        ReleaseBackend();
        if (prism is null) {
            return;
        }

        Backend? started = null;
        try {
            started = createBackend(prism);
            BackendName = started.Name;
            var features = started.GetFeatures();
            if (!features.HasFlag(BackendFeatures.IsScreenReader)) {
                logger.Information(
                    "Announcer: the best backend, {Backend}, isn't a screen reader; prism stays silent",
                    BackendName
                );
                started.Dispose();

                return;
            }

            prefersOutput = features.HasFlag(BackendFeatures.Output);
            backend = started;
            logger.Information("Announcer: announcing through {Backend}", BackendName);
        } catch (PrismException ex) {
            started?.Dispose();
            BackendName = null;
            logger.Warning(ex, "Announcer: no backend started; announcements through prism stay silent");
        }
    }

    private void ReleaseBackend() {
        backend?.Dispose();
        backend = null;
    }

    private static void VerifyGuiThread() {
        if (!Application.IsGuiThread) {
            throw new InvalidOperationException("The announcer must be used on the GUI thread.");
        }
    }
}
