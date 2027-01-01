using System.Diagnostics;
using Oire.Stilion.Services;
using WxKit;

namespace Oire.Stilion.Tests;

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

    /// <summary>The GUI thread's ID, which any thread may read once <see cref="Start"/> has run.</summary>
    public static uint ThreadId { get; private set; }

    /// <summary>
    /// The test whose body ran last, or runs: for what ends the run from a thread that belongs to no test. Null before one.
    /// </summary>
    public static string? LastTest { get; private set; }

    /// <summary>
    /// How long a GUI body may take before the test fails: many times what the longest takes here, for a computer that does
    /// much else.
    /// </summary>
    public static TimeSpan Timeout { get; } = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Called once, on the GUI thread, before the runner starts. The event loop ends when the last
    /// top-level window goes, so a hidden frame outlives every test.
    /// </summary>
    public static void Start() {
        ThreadId = Ui.NativeMethods.GetCurrentThreadId();
        // Nobody is there to close wxWidgets' dialog, and a test would wait behind it for ever.
        if (!WxErrorCollector.Start()) {
            throw new InvalidOperationException("wxWidgets' errors can't be taken, so each would show a dialog.");
        }

        Ui.ForegroundBlocker.Install();
        _keeper = new Frame(null, "Stilion tests");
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
        // A fire-and-forget task that failed, found when it's collected: on whatever thread, at
        // whatever time, so it's reported with the next test that ends.
        TaskScheduler.UnobservedTaskException += (_, e) => {
            lock (Unhandled) {
                Unhandled.Add(e.Exception);
            }

            e.SetObserved();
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
    public static Task Run(Func<Task> body) => Run(body, Timeout);

    /// <summary>
    /// <see cref="Run(Func{Task})"/> with <paramref name="timeout"/> in place of <see cref="Timeout"/>: only for what Windows
    /// itself takes long for.
    /// </summary>
    public static Task Run(Func<Task> body, TimeSpan timeout) => Run(async () => {
        await body();
        return true;
    }, timeout);

    /// <summary>
    /// Runs <paramref name="body"/> on the GUI thread, continuations included, and returns its
    /// result. An exception that escapes an event handler while it runs fails the test, since
    /// nothing else would see it, and so does a failed wxWidgets assertion, which means the test,
    /// or Stilion, called wxWidgets wrongly. One that came after an earlier test's body ended, from
    /// its idle work, posted work or an <c>async void</c> handler's continuation, or a task whose
    /// failure no one observed, fails the next test, which says so: it's never dropped.
    /// </summary>
    /// <remarks>
    /// A body that takes longer than <see cref="Timeout"/> fails the test, but goes on running: an
    /// <c>await</c> can't be stopped from outside. The test ends only once the body has, or after
    /// another <see cref="Timeout"/>, so the body doesn't run beside the next test, color in its
    /// windows or share its grammars, and make it fail too. Every wait in a body has a bound, and
    /// <see cref="GuiThreadGuard"/> bounds the GUI thread, which those bounds need.
    /// </remarks>
    public static Task<T> Run<T>(Func<Task<T>> body) => Run(body, Timeout);

    /// <summary>
    /// <see cref="Run{T}(Func{Task{T}})"/> with <paramref name="timeout"/> in place of <see cref="Timeout"/>: only for what
    /// Windows itself takes long for.
    /// </summary>
    public static Task<T> Run<T>(Func<Task<T>> body, TimeSpan timeout) {
        var test = TestContext.Current.Test?.TestDisplayName;
        TaskCompletionSource<T> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Application.Post(async () => {
            LastTest = test;
            var leftUnhandled = TakeUnhandled();
            var leftAssertions = TakeAssertions();
            Task<T>? running = null;
            try {
                if (leftUnhandled.Length > 0) {
                    throw new AggregateException(
                        "An event handler threw after an earlier test's body ended, or a task's failure went unobserved.",
                        leftUnhandled
                    );
                }

                if (leftAssertions.Length > 0) {
                    throw new InvalidOperationException(
                        "A wxWidgets assertion failed after an earlier test's body ended:\n"
                            + String.Join("\n", leftAssertions.Select(assertion => assertion.ToString()))
                    );
                }

                // Every key up, whatever the user held when a window of the run last had the
                // foreground: a test's keys come with only the keys it holds itself.
                Ui.KeyPresser.ReleaseAll();
                running = body();
                var result = await running.WaitAsync(timeout);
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
            } catch (TimeoutException error) when (running is { IsCompleted: false }) {
                try {
                    await running.WaitAsync(timeout);
                } catch (Exception) {
                    // The test has failed already, on the time it took; what the body did after is beside the point.
                }

                // Still running: its own failure, when it comes, is this test's, which has failed
                // already, and mustn't fail the next one as unobserved.
                _ = running.ContinueWith(static task => task.Exception, TaskScheduler.Default);

                completion.SetException(error);
            } catch (Exception error) {
                completion.SetException(error);
            } finally {
                // Not a failure by itself: another program may have the clipboard open, and the call says so too.
                if (WxErrorCollector.Take() is { Length: > 0 } errors) {
                    Console.WriteLine($"wxWidgets logged in {test}: {errors}");
                }
            }
        });
        // More than a body that ran out of time takes to fail, twice its limit.
        return GuiThreadGuard.Watch(completion.Task, 3 * timeout);
    }

    /// <summary>
    /// Lets the event loop run until <paramref name="condition"/> holds, such as until a window
    /// wxWidgets destroys at idle time is gone.
    /// </summary>
    public static Task WaitUntil(Func<bool> condition) => WaitUntil(condition, Timeout);

    /// <summary>
    /// Lets the event loop run, and go idle, until <paramref name="condition"/> holds, for up to
    /// <paramref name="timeout"/>. A wait that may time out without failing the test, inside a
    /// <see cref="Run(Action)"/> body, takes a timeout well under <see cref="Timeout"/>, so it
    /// ends before the body does.
    /// </summary>
    /// <remarks>
    /// The loop goes idle once per turn, after the <c>await</c> resumes, as it does after each of the
    /// user's keys, even for a window in the background, which gets no message of its own.
    /// </remarks>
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

    /// <summary>
    /// The processor time the GUI thread has had: what a piece of work takes it, whatever else the computer does meanwhile.
    /// A test that holds work to a limit counts this, not the time that passed.
    /// </summary>
    public static TimeSpan ReadProcessorTime() {
        using var process = Process.GetCurrentProcess();
        return process.Threads.Cast<ProcessThread>().Single(static thread => thread.Id == ThreadId).TotalProcessorTime;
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
