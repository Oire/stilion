using Oire.Stilion.Notifications;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Configuration;
using Oire.Stilion.Ui;
using Oire.Stilion.Utils;
using Serilog;
using WxKit;

namespace Oire.Stilion.Documents;

/// <summary>
/// Saves a window's documents by themselves, as VS Code's <c>files.autoSave</c> does, when the
/// settings say so (<see cref="FilesSettings.AutoSave"/>): a while after the last edit
/// (<see cref="AutoSaveMode.AfterDelay"/>), or when the focus leaves a document's editor, for another
/// pane, a dialog or another application (<see cref="AutoSaveMode.OnFocusChange"/>).
/// </summary>
/// <remarks>
/// <para>
/// Each save goes the way Save does (<see cref="DocumentService.SaveAutomaticallyAsync"/>), for a
/// document that has a file and is modified, and only one that may save itself without a question:
/// an untitled document is left to hot exit, and a read-only, binary or <c>Lossy</c> one, one whose
/// encoding can't hold its text, or one whose file was deleted, waits for the user's own Save. After a
/// delay, the text isn't tidied as its <c>.editorconfig</c> files say, so it doesn't change under the
/// caret while the user types; on focus change it is, as with Save.
/// </para>
/// <para>
/// Nothing saves while its answer is the user's to give, or another change is under way: while closing
/// the document asks whether to save it, while Save or Save As works on it or asks, while a question
/// about its file changed on disk waits, while the explorer renames or deletes, or while an input method
/// composes text in it (<see cref="IsOnHold"/>, <see cref="IsComposing"/>). A save after a delay held so
/// is tried again after another delay; one on focus change waits for the next focus change.
/// </para>
/// <para>
/// The user has left a document only when the focus is gone from it for good, and because of something they did. As a dialog
/// closes, the focus may come back, go and come back again in one step; and a dialog that came by itself, such as the one of
/// a file that opens slowly, takes the focus from a user who went nowhere. Nor is a document to be tidied under the
/// caret of a user who came back to it while a slow save of another was written. So where the focus is counts as the
/// document's own save begins, once it has settled and the saves before are done, and a loss while such a dialog is open
/// waits for that to go (<see cref="BeginInterruption"/>). A document the user is in stays modified until they leave it.
/// </para>
/// <para>
/// A save that works says nothing: the <c>*</c> leaves the tab and the title. One that fails opens no
/// dialog: the status bar says why, and so does a notification, posted once, which tells the user and
/// stays on the Notifications page until a save of that document works or its tab closes; the text stays,
/// still modified, and later saves try again without a word.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class AutoSaver: IDisposable {
    private readonly EditorTabs tabs;
    private readonly DocumentService documents;
    private readonly SettingsService settings;
    private readonly NotificationCenter notifications;
    private readonly INotificationWindow window;
    private readonly ILogger logger = Log.ForContext<AutoSaver>();

    /// <summary>The pages edited since their last save after a delay, which the next one saves.</summary>
    private readonly HashSet<EditorPage> due = [];

    /// <summary>The pages whose save failed, each with the notification that says so, until one of their saves works.</summary>
    private readonly Dictionary<EditorPage, Notification> failed = [];

    /// <summary>The pages the focus left that wait for the dialogs that came by themselves to go.</summary>
    private readonly HashSet<EditorPage> left = [];

    /// <summary>How many dialogs that came by themselves are open.</summary>
    private int interruptions;

    private IDelayTimer timer;
    private readonly SerialTasks saving = new();
    private bool isDisposed;

    /// <summary>
    /// Saves <paramref name="tabs"/>' documents through <paramref name="documents"/> as
    /// <paramref name="settings"/> say, telling a failure through <paramref name="notifications"/>, as one of
    /// <paramref name="window"/>, which the documents are in.
    /// </summary>
    public AutoSaver(
        EditorTabs tabs,
        DocumentService documents,
        SettingsService settings,
        NotificationCenter notifications,
        INotificationWindow window
    ) {
        ArgumentNullException.ThrowIfNull(tabs);
        ArgumentNullException.ThrowIfNull(documents);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(notifications);
        ArgumentNullException.ThrowIfNull(window);

        this.tabs = tabs;
        this.documents = documents;
        this.settings = settings;
        this.notifications = notifications;
        this.window = window;
        timer = new DelayTimer();
        timer.Elapsed += OnElapsed;

        foreach (var page in tabs.Pages) {
            Follow(page);
        }

        tabs.PageAdded += OnPageAdded;
        tabs.PageEdited += OnPageEdited;
        tabs.PagesChanged += OnPagesChanged;
        documents.DocumentChanged += OnDocumentChanged;
        documents.Saved += OnSaved;
        settings.Changed += OnSettingsChanged;
    }

    /// <summary>Puts a message in the status bar; the window sets it.</summary>
    internal Action<string> ShowMessage { get; set; } = static _ => { };

    /// <summary>
    /// Whether a page's document mustn't save itself now for a reason the window knows: a question
    /// about its file changed on disk waits, or the explorer is renaming or deleting. The window sets it.
    /// </summary>
    internal Func<EditorPage, bool> IsOnHold { get; set; } = static _ => false;

    /// <summary>
    /// Whether an input method is composing text in a page's editor (<see cref="EditorPage.IsComposing"/>);
    /// tests replace it, since only a real input method composes.
    /// </summary>
    internal Func<EditorPage, bool> IsComposing { get; set; } = static page => page.IsComposing;

    /// <summary>
    /// What waits the delay after the last edit: WxKit's timer, or one a test fires itself. Setting it
    /// disposes the one before, and starts the new one when a save is due.
    /// </summary>
    internal IDelayTimer Timer {
        get => timer;
        set {
            ArgumentNullException.ThrowIfNull(value);
            if (ReferenceEquals(value, timer)) {
                return;
            }

            timer.Elapsed -= OnElapsed;
            timer.Dispose();
            timer = value;
            timer.Elapsed += OnElapsed;
            if (due.Count > 0 && Mode == AutoSaveMode.AfterDelay) {
                StartTimer();
            }
        }
    }

    /// <summary>When documents save themselves, as the settings say now.</summary>
    internal AutoSaveMode Mode => settings.Current.Files.AutoSave;

    /// <summary>
    /// How long after the last edit documents save themselves with <see cref="AutoSaveMode.AfterDelay"/>:
    /// the settings' delay, within <see cref="FilesSettings.MinimumAutoSaveDelayMilliseconds"/> and
    /// <see cref="FilesSettings.MaximumAutoSaveDelayMilliseconds"/>.
    /// </summary>
    internal TimeSpan Delay => TimeSpan.FromMilliseconds(Math.Clamp(
        settings.Current.Files.AutoSaveDelayMilliseconds,
        FilesSettings.MinimumAutoSaveDelayMilliseconds,
        FilesSettings.MaximumAutoSaveDelayMilliseconds
    ));

    /// <summary>The pages a save after a delay will save, edited since their last one.</summary>
    internal IReadOnlyCollection<EditorPage> Due => due;

    /// <summary>The saves begun so far and the ones they wait for, done once every one is: for tests to await.</summary>
    internal Task Saving => saving.Current;

    /// <summary>How many saves were tried, for tests to wait on: each one this saver began and ended.</summary>
    internal int SavesTried { get; private set; }

    /// <summary>
    /// Saves now, without tidying, every page edited since its last save after a delay that may save
    /// itself; one held keeps its turn, and is tried again after another delay. The timer calls it.
    /// </summary>
    /// <returns>A task that completes once the saves are done.</returns>
    internal Task SaveDueAsync() {
        if (isDisposed || Mode != AutoSaveMode.AfterDelay) {
            due.Clear();
            return saving.Current;
        }

        List<EditorPage> now = [];
        var isAnyHeld = false;
        foreach (var page in tabs.Pages.Where(due.Contains).ToList()) {
            if (IsHeld(page)) {
                isAnyHeld = true;
                continue;
            }

            due.Remove(page);
            now.Add(page);
        }

        // Closed since.
        due.IntersectWith(tabs.Pages);
        if (isAnyHeld) {
            StartTimer();
        }

        foreach (var page in now) {
            Run(page, tidies: false);
        }

        return saving.Current;
    }

    /// <summary>
    /// The focus left <paramref name="page"/>'s editor: saves it after the saves begun before, tidied as Save does, unless
    /// it's held, or the focus is back in it by then. While a dialog that came by itself is open, it waits for that to go
    /// (<see cref="EndInterruption"/>).
    /// </summary>
    /// <returns>A task that completes once the save is done.</returns>
    internal Task SaveOnFocusChangeAsync(EditorPage page) {
        ArgumentNullException.ThrowIfNull(page);

        if (isDisposed || Mode != AutoSaveMode.OnFocusChange || page.IsDisposed || !tabs.Pages.Contains(page)) {
            return saving.Current;
        }

        if (interruptions > 0) {
            left.Add(page);
            return saving.Current;
        }

        if (IsHeld(page)) {
            logger.Debug("Not saving {Path} as the focus left it: it's held", page.Document.Path);
            return saving.Current;
        }

        Run(page, tidies: true);
        return saving.Current;
    }

    /// <summary>
    /// A dialog is about to come by itself, not as the answer to something the user just did. Until
    /// <see cref="EndInterruption"/>, no document is saved because the focus left it. Call it before the dialog is made,
    /// which may take the focus.
    /// </summary>
    internal void BeginInterruption() => interruptions++;

    /// <summary>
    /// The dialog <see cref="BeginInterruption"/> told of is gone, and the focus is where it goes on: saves the documents the
    /// focus left meanwhile, or just before, but not one that has it again.
    /// </summary>
    internal void EndInterruption() {
        interruptions--;
        if (interruptions > 0) {
            return;
        }

        List<EditorPage> waiting = [.. left];
        left.Clear();
        foreach (var page in waiting) {
            _ = SaveOnFocusChangeAsync(page);
        }
    }

    /// <summary>Stops the timer and follows nothing more.</summary>
    public void Dispose() {
        if (isDisposed) {
            return;
        }

        isDisposed = true;
        tabs.PageAdded -= OnPageAdded;
        tabs.PageEdited -= OnPageEdited;
        tabs.PagesChanged -= OnPagesChanged;
        documents.DocumentChanged -= OnDocumentChanged;
        documents.Saved -= OnSaved;
        settings.Changed -= OnSettingsChanged;
        timer.Elapsed -= OnElapsed;
        timer.Dispose();
        due.Clear();
        left.Clear();
        failed.Clear();
    }

    /// <summary>
    /// Whether <paramref name="page"/>'s document mustn't save itself now, though it may otherwise:
    /// its tab is asking whether to save, a save by hand or its question is under way, a question
    /// about its file changed on disk waits, the explorer is renaming or deleting, or an input method
    /// composes in it.
    /// </summary>
    private bool IsHeld(EditorPage page) =>
        tabs.IsClosing(page) || documents.IsSaving(page) || IsOnHold(page) || IsComposing(page);

    /// <summary>Saves <paramref name="page"/> after the saves begun before, if it may still save itself then.</summary>
    private void Run(EditorPage page, bool tidies) {
        saving.Run(() => SaveAsync(page, tidies));
    }

    /// <summary>
    /// Saves <paramref name="page"/> without a question; a failure is said and shown once, until a save
    /// of the document works. A page held by now, while the saves before it ran, isn't saved: after a
    /// delay, it keeps its turn and is tried again after another delay. Nor is one saved as the focus left it that has the
    /// focus again: the next loss saves it.
    /// </summary>
    private async Task SaveAsync(EditorPage page, bool tidies) {
        if (isDisposed || page.IsDisposed || !tabs.Pages.Contains(page) || !documents.CanSaveAutomatically(page)) {
            return;
        }

        if (tidies && interruptions > 0) {
            left.Add(page);
            return;
        }

        // Nothing is awaited from here until the text is taken.
        if (tidies && page.Editor.HasFocus) {
            logger.Debug("Not saving {Path}: the user is back in it", page.Document.Path);
            return;
        }

        if (IsHeld(page)) {
            logger.Debug("Not saving {Path}: it became held while the saves before it ran", page.Document.Path);
            if (!tidies && Mode == AutoSaveMode.AfterDelay) {
                due.Add(page);
                StartTimer();
            }

            return;
        }

        SaveOutcome outcome;
        try {
            outcome = await documents.SaveAutomaticallyAsync(page, tidies);
        } finally {
            SavesTried++;
        }

        if (isDisposed || outcome.Failure is not { } failure || failed.ContainsKey(page)) {
            return;
        }

        // Closed during the write, with Don't Save: the user chose to lose that text.
        if (page.IsDisposed || !tabs.Pages.Contains(page)) {
            logger.Information("An automatic save of a document closed meanwhile failed: {Failure}", failure);
            return;
        }

        ShowMessage(failure);
        Notification notification = new() { Message = failure, Severity = NotificationSeverity.Error, Window = window };
        failed.Add(page, notification);
        notifications.Post(notification);
    }

    /// <summary>(Re)starts waiting the delay, logging when the system couldn't start a timer.</summary>
    private void StartTimer() {
        if (!timer.Start(Delay)) {
            logger.Warning("Unable to start the timer that saves files after a delay");
        }
    }

    /// <summary>Follows the focus leaving <paramref name="page"/>'s editor.</summary>
    private void Follow(EditorPage page) {
        page.Editor.LostFocus += (_, e) => {
            e.Skip();
            if (isDisposed || Mode != AutoSaveMode.OnFocusChange) {
                return;
            }

            // Once the focus has gone where it's going, a dialog over the window included; not at all
            // when the application is exiting.
            Application.TryPost(() => _ = SaveOnFocusChangeAsync(page));
        };
    }

    private void OnPageAdded(object? sender, EditorPage page) => Follow(page);

    /// <summary>An edit: with a save after a delay, the page is due, and the delay starts again.</summary>
    private void OnPageEdited(object? sender, EventArgs e) {
        if (sender is EditorPage page) {
            MarkDue(page);
        }
    }

    /// <summary>
    /// A document's file, format or modified flag changed other than by an edit, such as its line
    /// endings: modified so, it's due as after an edit.
    /// </summary>
    private void OnDocumentChanged(object? sender, EditorPage page) {
        if (!page.IsDisposed && page.Document.IsModified) {
            MarkDue(page);
        }
    }

    private void MarkDue(EditorPage page) {
        if (isDisposed || Mode != AutoSaveMode.AfterDelay) {
            return;
        }

        due.Add(page);
        StartTimer();
    }

    /// <summary>A save of the document worked, by hand or by itself: a failure is told again when one comes.</summary>
    private void OnSaved(object? sender, EditorPage page) {
        if (failed.Remove(page, out var notification)) {
            // What the status bar and the notification said of the failure is no longer so.
            ShowMessage(String.Empty);
            notifications.Dismiss(notification);
        }
    }

    /// <summary>Forgets the pages that closed, and what was said of their saves.</summary>
    private void OnPagesChanged(object? sender, EventArgs e) {
        due.IntersectWith(tabs.Pages);
        foreach (var page in failed.Keys.Except(tabs.Pages).ToList()) {
            failed.Remove(page, out var notification);
            notifications.Dismiss(notification!);
        }
    }

    /// <summary>
    /// The settings changed: away from saving after a delay, nothing is due any more; with a new delay,
    /// what's due waits it from now.
    /// </summary>
    private void OnSettingsChanged(object? sender, SettingsChangedEventArgs e) {
        if (isDisposed || e.Section != SettingsSection.Files) {
            return;
        }

        if (Mode != AutoSaveMode.AfterDelay) {
            timer.Stop();
            due.Clear();
        } else if (due.Count > 0) {
            StartTimer();
        }
    }

    private void OnElapsed(object? sender, EventArgs e) => _ = SaveDueAsync();
}
