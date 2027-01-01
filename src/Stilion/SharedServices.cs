using Oire.Stilion.Documents;
using Oire.Stilion.Notifications;
using Oire.Stilion.Services;
using Oire.Stilion.Services.Associations;
using Oire.Stilion.Tools;
using Oire.Stilion.Ui;
using Oire.Stilion.Utils;

namespace Oire.Stilion;

/// <summary>
/// The notifications, the updates, the ripgrep and the file associations every window shares, made as the settings and the way this copy was
/// started ask: the settings are read each time, so a check box in Settings is in force at once.
/// </summary>
/// <remarks>Every member must be called on the GUI thread.</remarks>
internal sealed class SharedServices: IDisposable {
    private readonly IToastPresenter? toasts;
    private readonly IUpdateService? updateService;
    private readonly UpdateScheduler? scheduler;

    /// <param name="folders">The app's folders.</param>
    /// <param name="settings">The settings, which every window shares.</param>
    /// <param name="isSeparateInstance">
    /// Whether this copy runs apart from the one in use (<c>--instance</c>): it shows no Windows notification, which
    /// the user would take to come from the other, and asks no server anything.
    /// </param>
    /// <param name="keepsSession">
    /// Whether this copy keeps the session: it alone looks for updates in the background, since no other can update
    /// Stilion without losing what isn't saved.
    /// </param>
    /// <param name="createToasts">Makes what shows Windows notifications, null when none can be; not called for a separate instance.</param>
    /// <param name="createUpdates">Makes what finds updates; not called for a separate instance.</param>
    /// <param name="associations">What says and changes which files open in Stilion.</param>
    /// <param name="timer">What the background check waits with; WxKit's timer when null.</param>
    /// <param name="clock">What time it is for the background check; the computer's when null.</param>
    public SharedServices(
        AppFolders folders,
        SettingsService settings,
        bool isSeparateInstance,
        bool keepsSession,
        Func<IToastPresenter?> createToasts,
        Func<IUpdateService> createUpdates,
        AssociationService associations,
        IDelayTimer? timer = null,
        TimeProvider? clock = null
    ) {
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(createToasts);
        ArgumentNullException.ThrowIfNull(createUpdates);
        ArgumentNullException.ThrowIfNull(associations);

        Associations = associations;
        toasts = isSeparateInstance ? null : createToasts();
        Notifications = new NotificationCenter(toasts, () => settings.Current.Notifications.Toasts);
        // A copy run apart too: it asks no server anything until the user presses the button.
        Ripgrep = new RipgrepController(new ToolDownloader(folders), Notifications);
        if (isSeparateInstance) {
            return;
        }

        updateService = createUpdates();
        Updates = new UpdateController(updateService, settings, Notifications);
        if (keepsSession) {
            scheduler = new UpdateScheduler(
                updateService,
                Updates.CheckInBackgroundAsync,
                () => settings.Current.Updates.CheckAutomatically,
                folders,
                timer,
                clock
            );
        }
    }

    /// <summary>The app's one center of notifications.</summary>
    public NotificationCenter Notifications { get; }

    /// <summary>What finds ripgrep for every window, and downloads it when the user asks.</summary>
    public RipgrepController Ripgrep { get; }

    /// <summary>Which files open in Stilion, for Settings.</summary>
    public AssociationService Associations { get; }

    /// <summary>The app's updates; null for a copy that never looks for any.</summary>
    public UpdateController? Updates { get; }

    /// <summary>
    /// Once every window is back (<paramref name="restored"/>), never while Stilion starts: tells how an update
    /// Stilion closed for ended, and starts looking for others in the background. Only the copy that keeps the
    /// session does either.
    /// </summary>
    public async Task StartAsync(Task restored) {
        ArgumentNullException.ThrowIfNull(restored);
        if (scheduler is null) {
            return;
        }

        await restored;
        Updates!.TellOfLastAttempt();
        scheduler.Start();
    }

    /// <summary>Ends what the windows shared, once the last of them went.</summary>
    public void Dispose() {
        (toasts as IDisposable)?.Dispose();
        scheduler?.Dispose();
        (updateService as IDisposable)?.Dispose();
        Ripgrep.Dispose();
    }
}
