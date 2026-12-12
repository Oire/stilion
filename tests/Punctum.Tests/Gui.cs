using WxKit;

namespace Oire.Punctum.Tests;

/// <summary>
/// Runs test code on the GUI thread, and keeps the application alive between tests. Adapted from
/// WxKit's own test project (https://github.com/trypsynth/wxkit, <c>tests/WxKit.Tests/Gui.cs</c>).
/// </summary>
/// <remarks>
/// Only GUI code belongs in a <see cref="Run(Action)"/> body. A body that takes longer than
/// <see cref="Timeout"/> fails, in a Debug build too.
/// </remarks>
internal static class Gui {
    private static readonly List<Exception> Unhandled = [];
    private static readonly List<AssertFailedEventArgs> Assertions = [];
    private static Frame? _keeper;

    /// <summary>How long a GUI body may take before the test fails.</summary>
    public static TimeSpan Timeout { get; } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Called once, on the GUI thread, before the runner starts. The event loop ends when the last
    /// top-level window goes, so a hidden frame outlives every test.
    /// </summary>
    public static void Start() {
        _keeper = new Frame(null, "Punctum tests");
        Application.UnhandledException += (_, e) => {
            lock (Unhandled) {
                Unhandled.Add(e.Exception);
            }

            e.Handled = true;
        };
        Application.AssertFailed += (_, e) => {
            lock (Assertions) {
                Assertions.Add(e);
            }

            e.Handled = true;
        };
    }

    /// <summary>
    /// Ends the event loop once the runner is done. Exiting directly, rather than waiting for the
    /// last window to go, means a test that leaks a window cannot keep the run from ending.
    /// </summary>
    public static void Stop() => Application.Post(() => {
        _keeper?.Destroy();
        Application.Exit();
    });

    /// <summary>Runs <paramref name="body"/> on the GUI thread.</summary>
    public static Task Run(Action body) => Run(() => {
        body();
        return Task.CompletedTask;
    });

    /// <summary>Runs <paramref name="body"/> on the GUI thread and returns its result.</summary>
    public static Task<T> Run<T>(Func<T> body) => Run(() => Task.FromResult(body()));

    /// <summary>Runs <paramref name="body"/> on the GUI thread, continuations included.</summary>
    public static Task Run(Func<Task> body) => Run(async () => {
        await body();
        return true;
    });

    /// <summary>
    /// Runs <paramref name="body"/> on the GUI thread, continuations included, and returns its
    /// result. An exception that escapes an event handler while it runs fails the test, since
    /// nothing else would see it, and so does a failed wxWidgets assertion, which means the test,
    /// or Punctum, called wxWidgets wrongly.
    /// </summary>
    public static Task<T> Run<T>(Func<Task<T>> body) {
        TaskCompletionSource<T> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Application.Post(async () => {
            TakeUnhandled();
            TakeAssertions();
            try {
                var result = await body().WaitAsync(Timeout);
                var unhandled = TakeUnhandled();
                if (unhandled.Length > 0) {
                    throw new AggregateException("An event handler threw.", unhandled);
                }

                var assertions = TakeAssertions();
                if (assertions.Length > 0) {
                    throw new InvalidOperationException(
                        String.Join("\n", assertions.Select(assertion => assertion.ToString()))
                    );
                }

                completion.SetResult(result);
            } catch (Exception error) {
                completion.SetException(error);
            }
        });
        return completion.Task;
    }

    /// <summary>
    /// Lets the event loop run until <paramref name="condition"/> holds, such as until a window
    /// wxWidgets destroys at idle time is gone.
    /// </summary>
    public static Task WaitUntil(Func<bool> condition) => WaitUntil(condition, Timeout);

    /// <summary>
    /// Lets the event loop run until <paramref name="condition"/> holds, for up to
    /// <paramref name="timeout"/>. A wait that may time out without failing the test, inside a
    /// <see cref="Run(Action)"/> body, takes a timeout well under <see cref="Timeout"/>, so it
    /// ends before the body does.
    /// </summary>
    /// <exception cref="TimeoutException">The condition didn't hold in time.</exception>
    public static async Task WaitUntil(Func<bool> condition, TimeSpan timeout) {
        var deadline = DateTime.UtcNow + timeout;
        while (!condition()) {
            if (DateTime.UtcNow > deadline) {
                throw new TimeoutException("The condition did not hold in time.");
            }

            await Task.Delay(10);
        }
    }

    /// <summary>
    /// Lets the event loop run until <paramref name="condition"/> holds, for up to
    /// <paramref name="timeout"/>, and otherwise fails with what <paramref name="describe"/> says:
    /// the step that didn't finish and the state it left, read when the wait gave up.
    /// </summary>
    /// <exception cref="TimeoutException">The condition didn't hold in time.</exception>
    public static async Task WaitUntil(Func<bool> condition, TimeSpan timeout, Func<string> describe) {
        try {
            await WaitUntil(condition, timeout);
        } catch (TimeoutException error) {
            throw new TimeoutException(describe(), error);
        }
    }

    /// <summary>The exceptions that escaped event handlers since the last call.</summary>
    public static Exception[] TakeUnhandled() {
        lock (Unhandled) {
            Exception[] taken = [.. Unhandled];
            Unhandled.Clear();
            return taken;
        }
    }

    /// <summary>The wxWidgets assertions that failed since the last call, for a test that expects one.</summary>
    public static AssertFailedEventArgs[] TakeAssertions() {
        lock (Assertions) {
            AssertFailedEventArgs[] taken = [.. Assertions];
            Assertions.Clear();
            return taken;
        }
    }
}
