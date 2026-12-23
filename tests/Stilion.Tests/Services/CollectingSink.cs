using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace Oire.Stilion.Tests.Services;

/// <summary>A Serilog sink that keeps every event in memory, for tests that check what was logged.</summary>
internal sealed class CollectingSink: ILogEventSink {
    private readonly Lock gate = new();
    private readonly List<LogEvent> events = [];

    /// <summary>The events logged so far, oldest first.</summary>
    public IReadOnlyList<LogEvent> Events {
        get {
            lock (gate) {
                return [.. events];
            }
        }
    }

    /// <summary>A logger that writes every level to a new sink.</summary>
    public static (ILogger Logger, CollectingSink Sink) CreateLogger() {
        CollectingSink sink = new();

        return (new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(sink).CreateLogger(), sink);
    }

    public void Emit(LogEvent logEvent) {
        lock (gate) {
            events.Add(logEvent);
        }
    }
}
