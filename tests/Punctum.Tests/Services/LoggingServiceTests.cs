using System.Runtime.CompilerServices;
using System.Text.Json;
using AwesomeAssertions;
using Oire.Punctum.Services;
using Oire.Punctum.Utils;
using Serilog;
using Serilog.Events;

namespace Oire.Punctum.Tests.Services;

public sealed class LoggingServiceTests: IDisposable {
    /// <summary>A folder of this test's own, so the user's logs are never touched.</summary>
    private readonly string folder = Path.Combine(
        AppContext.BaseDirectory,
        "LoggingServiceTests",
        Guid.NewGuid().ToString("N")
    );

    private string LogsFolder => Path.Combine(folder, "logs");

    public void Dispose() {
        if (Directory.Exists(folder)) {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Logs through a logger of the test's own, then closes it so the file can be read.</summary>
    private void LogWith(Action<ILogger> log) {
        using var logger = LoggingService.CreateLogger(LogsFolder);
        log(logger);
    }

    /// <summary>Every event in the log files, each a compact JSON object.</summary>
    private List<JsonElement> ReadEvents() => Directory.GetFiles(LogsFolder, "punctum-*.log")
        .SelectMany(File.ReadAllLines)
        .Where(static line => line.Length > 0)
        .Select(static line => JsonElement.Parse(line))
        .ToList();

    [Fact]
    public void WritesAMessageToTheLogsFolder() {
        LogWith(static logger => logger.Information("Opened {File}", "a.cs"));

        var logged = ReadEvents().Should().ContainSingle().Subject;
        logged.GetProperty("@mt").GetString().Should().Be("Opened {File}");
        logged.GetProperty("File").GetString().Should().Be("a.cs");
        logged.TryGetProperty("@t", out _).Should().BeTrue("every event has its time");
    }

    [Fact]
    public void StartsAFileForEachDay() {
        LogWith(static logger => logger.Information("Started"));

        Directory.GetFiles(LogsFolder).Select(Path.GetFileName).Should().ContainSingle()
            .Which.Should().MatchRegex(@"^punctum-\d{8}\.log$");
    }

    [Fact]
    public void KeepsTwoWeeksOfFiles() => LoggingService.RetainedFileCount.Should().Be(14);

    [Fact]
    public void LogsAnExceptionsTypeMessageAndStackTrace() {
        var exception = Thrown();

        LogWith(logger => logger.Error(exception, "Unhandled exception on the GUI thread"));

        var logged = ReadEvents().Should().ContainSingle().Subject;
        logged.GetProperty("@l").GetString().Should().Be("Error");
        var details = logged.GetProperty("@x").GetString();
        details.Should().Contain(typeof(InvalidOperationException).FullName)
            .And.Contain("The test's own failure.")
            .And.Contain(nameof(Thrown), "the stack trace names the method that threw");
    }

    [Fact]
    public void LogsTheLevelsOfTheBuild() {
        LogWith(static logger => {
            logger.Verbose("Too fine to keep");
            logger.Debug("Kept in a Debug build");
            logger.Information("Always kept");
        });

        var templates = ReadEvents().Select(static logged => logged.GetProperty("@mt").GetString());
#if DEBUG
        LoggingService.MinimumLevel.Should().Be(LogEventLevel.Debug);
        templates.Should().Equal("Kept in a Debug build", "Always kept");
#else
        LoggingService.MinimumLevel.Should().Be(LogEventLevel.Information);
        templates.Should().Equal("Always kept");
#endif
    }

    [Fact]
    public void CreatesTheLogsFolderWhenMissing() {
        Directory.Exists(LogsFolder).Should().BeFalse();

        LogWith(static logger => logger.Information("Started"));

        ReadEvents().Should().ContainSingle();
    }

    [Fact]
    public void StartPointsTheSharedLogAtTheFoldersLogsAndStopClosesIt() {
        AppFolders folders = new(Path.Combine(folder, "Roaming"), Path.Combine(folder, "Local"));

        try {
            LoggingService.Start(folders);
            Log.Information("Through the shared log");
        } finally {
            LoggingService.Stop();
        }

        Log.Information("After the log was closed");

        var file = Directory.GetFiles(folders.Logs).Should().ContainSingle().Subject;
        File.ReadAllLines(file).Should().ContainSingle()
            .Which.Should().Contain("Through the shared log");
    }

    [Fact]
    public void RejectsAnEmptyFolder() {
        var create = () => LoggingService.CreateLogger("");

        create.Should().Throw<ArgumentException>();
    }

    /// <summary>An exception thrown and caught, so it has a stack trace, as a real one does.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static InvalidOperationException Thrown() {
        try {
            throw new InvalidOperationException("The test's own failure.");
        } catch (InvalidOperationException ex) {
            return ex;
        }
    }
}
