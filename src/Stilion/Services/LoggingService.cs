using Oire.Stilion.Utils;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Compact;
using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Services;

/// <summary>
/// Logs to <c>logs\stilion-&lt;date&gt;.log</c>, one event per line in Serilog's compact JSON, a new
/// file each day. Configured in code: Serilog's configuration from settings finds its sinks by
/// reflection, which Native AOT doesn't allow.
/// </summary>
internal static class LoggingService {
    /// <summary>The log file's name; the file sink puts the date before the dot, one file a day.</summary>
    public const string FileName = $"{App.CommandName}-.log";

    /// <summary>How many daily files are kept; older ones are deleted.</summary>
    public const int RetainedFileCount = 14;

    /// <summary>The lowest level logged: Debug in a Debug build, Information otherwise.</summary>
    public const LogEventLevel MinimumLevel =
#if DEBUG
        LogEventLevel.Debug;
#else
        LogEventLevel.Information;
#endif

    /// <summary>
    /// A logger writing to <paramref name="logsFolder"/>. Each event is written as it's logged,
    /// unbuffered, so nothing is lost when the process dies; disposing the logger closes the file.
    /// </summary>
    public static Logger CreateLogger(string logsFolder) {
        ArgumentException.ThrowIfNullOrEmpty(logsFolder);

        return new LoggerConfiguration()
            .MinimumLevel.Is(MinimumLevel)
            .WriteTo.File(
                new CompactJsonFormatter(),
                Path.Combine(logsFolder, FileName),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: RetainedFileCount
            )
            .CreateLogger();
    }

    /// <summary>Makes <see cref="Log"/> write to the logs folder of <paramref name="folders"/>.</summary>
    public static void Start(AppFolders folders) {
        ArgumentNullException.ThrowIfNull(folders);

        Log.Logger = CreateLogger(folders.Logs);
    }

    /// <summary>Flushes and closes the log <see cref="Start"/> opened; <see cref="Log"/> then writes nowhere.</summary>
    public static void Stop() => Log.CloseAndFlush();
}
