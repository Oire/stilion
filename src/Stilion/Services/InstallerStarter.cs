using System.ComponentModel;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32;
using Serilog;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Services;

/// <summary>
/// Starts the installer of an update (<c>installer/stilion.iss</c>) so that it installs without questions, over
/// the installation this copy runs from, then starts Stilion again.
/// </summary>
/// <remarks>
/// <para>
/// The installer asks Windows for administrator rights itself. Started with them from here, it couldn't start
/// Stilion again without them. So whether the user agreed is only known once the installer says that it's ready, or
/// ends: two mutexes tell each what the other does. Stilion holds <see cref="App.UpdatingMutex"/> from before the
/// installer starts until Stilion's process ends, which the installer waits for; the installer makes
/// <see cref="App.InstallerMutex"/> once it has the rights it needs.
/// </para>
/// <para>
/// No test starts an installer: they give a <see cref="StartProcess"/> of their own. Only an installer the user agreed
/// to can prove the rest.
/// </para>
/// </remarks>
internal sealed class InstallerStarter: IInstallerStarter {
    /// <summary>
    /// How long the user has to answer Windows, which takes no answer for a refusal after two minutes.
    /// </summary>
    internal static readonly TimeSpan AnswerLimit = TimeSpan.FromMinutes(3);

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    private readonly ILogger logger = Log.ForContext<InstallerStarter>();

    /// <summary>Held until the process ends, once an installer waits for that.</summary>
    private Mutex? updating;

    // Read when it's asked for, not as Stilion starts.
    private readonly Lazy<bool> needsAdministrator =
        new(static () => !IsInstalledForUser(AppContext.BaseDirectory, ReadUserFolder()));

    /// <summary>Starts the installer, null when Windows started no process; tests replace it.</summary>
    internal Func<ProcessStartInfo, Process?> StartProcess { get; init; } = Process.Start;

    /// <summary>The name of the mutex Stilion holds; tests have their own.</summary>
    internal string UpdatingMutex { get; init; } = App.UpdatingMutex;

    /// <summary>The name of the installer's mutex; tests have their own.</summary>
    internal string InstallerMutex { get; init; } = App.InstallerMutex;

    /// <inheritdoc/>
    public bool NeedsAdministrator => needsAdministrator.Value;

    /// <summary>
    /// The installer's command line: without questions but with its progress shown, so the time without Stilion isn't
    /// silent; for whoever Stilion is installed for now; as an update, which <c>stilion.iss</c> reads; and with a log,
    /// since its messages show nowhere.
    /// </summary>
    internal static IReadOnlyList<string> ArgumentsFor(bool needsAdministrator, string? logPath) => [
        "/SILENT",
        "/SUPPRESSMSGBOXES",
        "/NORESTART",
        needsAdministrator ? "/ALLUSERS" : "/CURRENTUSER",
        App.UpdateParameter,
        .. logPath is null ? (string[])[] : [$"/LOG={logPath}"],
    ];

    /// <summary>
    /// Whether <paramref name="folder"/>, the running copy's, is where Stilion was installed for this user alone,
    /// <paramref name="userFolder"/>, null when it wasn't.
    /// </summary>
    internal static bool IsInstalledForUser(string folder, string? userFolder) {
        ArgumentNullException.ThrowIfNull(folder);

        return !String.IsNullOrWhiteSpace(userFolder)
            && String.Equals(
                Path.TrimEndingDirectorySeparator(folder),
                Path.TrimEndingDirectorySeparator(userFolder),
                StringComparison.OrdinalIgnoreCase
            );
    }

    /// <summary>
    /// Waits until the installer <paramref name="isReady"/>, or <paramref name="hasEnded"/> without having been,
    /// or <paramref name="limit"/> passed.
    /// </summary>
    /// <returns>Whether it's ready.</returns>
    internal static async Task<bool> WaitUntilReadyAsync(Func<bool> isReady, Func<bool> hasEnded, TimeSpan limit) {
        ArgumentNullException.ThrowIfNull(isReady);
        ArgumentNullException.ThrowIfNull(hasEnded);

        var watch = Stopwatch.StartNew();
        while (true) {
            // Read before the other: an installer that ended just after it was ready can't have installed anything.
            var ended = hasEnded();
            if (ended || watch.Elapsed > limit) {
                return false;
            }

            if (isReady()) {
                return true;
            }

            await Task.Delay(PollInterval);
        }
    }

    /// <inheritdoc/>
    public async Task<bool> StartAsync(string path, string? logPath) {
        ArgumentException.ThrowIfNullOrEmpty(path);

        updating ??= CreateUpdatingMutex(UpdatingMutex);
        var isReady = false;
        try {
            // Through the shell, which starts an installer that needs rights of its own too.
            ProcessStartInfo start = new(path) { UseShellExecute = true };
            foreach (var argument in ArgumentsFor(NeedsAdministrator, logPath)) {
                start.ArgumentList.Add(argument);
            }

            // Off the GUI thread: Windows may take a while to look at the file.
            using var installer = await Task.Run(() => StartProcess(start));
            if (installer is null) {
                logger.Error("Windows started no process for the installer {Path}", path);
                return false;
            }

            isReady = await WaitUntilReadyAsync(IsInstallerReady, () => installer.HasExited, AnswerLimit);
            if (!isReady) {
                logger.Warning(
                    "The installer isn't running, so nothing is installed: {Outcome}",
                    installer.HasExited ? $"it ended with {installer.ExitCode}" : "it wasn't ready in time"
                );
                Stop(installer);
            }
        } catch (Win32Exception error) {
            // ERROR_CANCELLED among them: the user refused.
            logger.Warning(error, "Windows didn't start the installer {Path}", path);
        } finally {
            if (!isReady) {
                updating.Dispose();
                updating = null;
            }
        }

        return isReady;
    }

    /// <summary>
    /// The mutex the installer waits for, which the computer's administrators may look for too: when the user answers
    /// Windows with someone else's administrator account, the installer runs as that one, and Inno Setup takes a mutex
    /// it may not open for none.
    /// </summary>
    private static Mutex CreateUpdatingMutex(string name) {
        using var identity = WindowsIdentity.GetCurrent();
        MutexSecurity security = new();
        security.AddAccessRule(new MutexAccessRule(
            identity.User ?? throw new UnauthorizedAccessException("The user has no identifier."),
            MutexRights.FullControl,
            AccessControlType.Allow
        ));
        security.AddAccessRule(new MutexAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            MutexRights.Synchronize,
            AccessControlType.Allow
        ));
        return MutexAcl.Create(initiallyOwned: false, name, out _, security);
    }

    /// <summary>
    /// Whether the installer runs with the rights it needs. Those keep a Stilion without them from opening its
    /// mutex, which says all the same that it's there.
    /// </summary>
    private bool IsInstallerReady() {
        try {
            if (!Mutex.TryOpenExisting(InstallerMutex, out var mutex)) {
                return false;
            }

            mutex.Dispose();
            return true;
        } catch (UnauthorizedAccessException) {
            return true;
        }
    }

    /// <summary>Where Stilion was installed for this user alone, as Inno Setup wrote it; null when it wasn't.</summary>
    private static string? ReadUserFolder() {
        try {
            using var key = Registry.CurrentUser.OpenSubKey(
                $@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{App.InstallerId}_is1"
            );
            return key?.GetValue("InstallLocation") as string;
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) {
            Log.ForContext<InstallerStarter>().Warning(error, "Couldn't read where Stilion is installed");
            return null;
        }
    }

    /// <summary>Ends an installer that waits for an answer no longer wanted.</summary>
    private void Stop(Process installer) {
        try {
            if (!installer.HasExited) {
                installer.Kill(entireProcessTree: true);
            }
        } catch (Exception error) when (error is InvalidOperationException or Win32Exception or AggregateException) {
            logger.Warning(error, "Couldn't end the installer");
        }
    }
}
