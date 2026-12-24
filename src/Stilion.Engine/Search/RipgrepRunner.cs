using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading.Channels;

namespace Oire.Stilion.Engine.Search;

/// <summary>
/// Runs ripgrep in a folder and gives what it finds in batches: starts it, reads both of its outputs, makes out how it
/// ended, and stops it when the batches are left or canceled.
/// </summary>
/// <param name="executable">ripgrep's full path.</param>
/// <param name="onProblem">Told, for the log, of what ripgrep went on without. It may be called on any thread.</param>
internal sealed class RipgrepRunner(string executable, Action<string> onProblem) {
    /// <summary>How many lines of ripgrep's messages are kept: it writes one for each file it can't read.</summary>
    internal const int MessageLimit = 50;

    /// <summary>How long a batch waits for more after its first item.</summary>
    private static readonly TimeSpan BatchInterval = TimeSpan.FromMilliseconds(50);

    /// <summary>
    /// How many items wait for the reader of the batches before ripgrep's output is left unread, and ripgrep waits.
    /// </summary>
    private const int ItemsAhead = 1_000;

    /// <summary>ripgrep's exit code when it refused its arguments, and when it couldn't read some of the files.</summary>
    private const int ErrorExitCode = 2;

    /// <summary>What ripgrep's messages begin with.</summary>
    private const string MessagePrefix = "rg: ";

    /// <summary>What begins the line that says what is wrong with a regular expression, after it is shown.</summary>
    private const string PatternErrorPrefix = "error: ";

    /// <summary>
    /// Runs ripgrep in <paramref name="root"/>, and again without an exclude it can't read, as the explorer does with
    /// one: a mistake in the settings mustn't stop every search.
    /// </summary>
    /// <param name="root">The folder's full path.</param>
    /// <param name="excludes">The patterns of the files the settings leave out.</param>
    /// <param name="argumentsFor">The arguments, for the excludes ripgrep can read.</param>
    /// <param name="read">
    /// Reads ripgrep's standard output into the channel, to its end or until canceled. It gives whether the output says
    /// that ripgrep got to the end rather than refused its arguments; null when the output can't say.
    /// </param>
    /// <param name="batchSize">The most items in a batch.</param>
    /// <param name="cancellationToken">Stops ripgrep, as leaving the batches does.</param>
    /// <exception cref="SearchException">ripgrep refused its arguments.</exception>
    /// <exception cref="IOException">ripgrep didn't start, or didn't get to its end.</exception>
    public async IAsyncEnumerable<IReadOnlyList<T>> RunAsync<T>(
        string root,
        IReadOnlyList<string> excludes,
        Func<IReadOnlyList<string>, IReadOnlyList<string>> argumentsFor,
        Func<Stream, ChannelWriter<T>, CancellationToken, Task<bool?>> read,
        int batchSize,
        [EnumeratorCancellation] CancellationToken cancellationToken = default
    ) {
        while (true) {
            string? refusal = null;
            var batches = RunOnceAsync(
                root,
                argumentsFor(excludes),
                read,
                batchSize,
                reason => refusal = reason,
                cancellationToken
            );
            await foreach (var batch in batches.ConfigureAwait(false)) {
                yield return batch;
            }

            if (refusal is null) {
                yield break;
            }

            // ripgrep names the first pattern it can't read, and refuses before it finds anything.
            var readable = excludes.Where(pattern => !RipgrepArguments.IsRefusedExclude(pattern, refusal)).ToList();
            if (readable.Count == excludes.Count) {
                throw new SearchException(refusal);
            }

            onProblem($"An exclude of the settings was left out: {refusal}");
            excludes = readable;
        }
    }

    private async IAsyncEnumerable<IReadOnlyList<T>> RunOnceAsync<T>(
        string root,
        IReadOnlyList<string> arguments,
        Func<Stream, ChannelWriter<T>, CancellationToken, Task<bool?>> read,
        int batchSize,
        Action<string> onRefusal,
        [EnumeratorCancellation] CancellationToken cancellationToken
    ) {
        using var process = await StartAsync(root, arguments, cancellationToken).ConfigureAwait(false);
        using CancellationTokenSource stopping = new();
        var items = Channel.CreateBounded<T>(
            new BoundedChannelOptions(ItemsAhead) { SingleReader = true, SingleWriter = true }
        );
        // Both at once: ripgrep waits when either pipe is full.
        var reading = ReadItemsAsync(process.StandardOutput.BaseStream, items.Writer, read, stopping.Token);
        var messages = ReadMessagesAsync(process.StandardError);
        try {
            SearchBatcher batcher = new(batchSize, BatchInterval);
            await foreach (var batch in batcher.BatchAsync(items.Reader, cancellationToken).ConfigureAwait(false)) {
                yield return batch;
            }

            var isComplete = await reading.ConfigureAwait(false);
            await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            Report(await messages.ConfigureAwait(false), isComplete, process.ExitCode, onRefusal);
        } finally {
            await StopAsync(process, stopping, Task.WhenAll(reading, messages)).ConfigureAwait(false);
        }
    }

    private async Task<Process> StartAsync(
        string root,
        IReadOnlyList<string> arguments,
        CancellationToken cancellationToken
    ) {
        ProcessStartInfo info = new(executable, arguments) {
            WorkingDirectory = root,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardErrorEncoding = Encoding.UTF8,
        };
        try {
            // Starting a process takes long enough to be felt on the GUI thread.
            var process = await Task.Run(() => Process.Start(info), cancellationToken).ConfigureAwait(false)
                ?? throw new IOException("ripgrep didn't start.");
            process.StandardInput.Close();
            return process;
        } catch (Win32Exception exception) {
            throw new IOException($"ripgrep didn't start: {exception.Message}", exception);
        }
    }

    /// <summary>Reads ripgrep's standard output, and closes <paramref name="writer"/> at its end.</summary>
    private static async Task<bool?> ReadItemsAsync<T>(
        Stream output,
        ChannelWriter<T> writer,
        Func<Stream, ChannelWriter<T>, CancellationToken, Task<bool?>> read,
        CancellationToken cancellationToken
    ) {
        try {
            return await read(output, writer, cancellationToken).ConfigureAwait(false);
        } finally {
            writer.Complete();
        }
    }

    /// <summary>Reads ripgrep's standard error to its end, and gives its first lines.</summary>
    private static async Task<IReadOnlyList<string>> ReadMessagesAsync(StreamReader error) {
        List<string> lines = [];
        while (await error.ReadLineAsync().ConfigureAwait(false) is { } line) {
            if (lines.Count < MessageLimit && line.Length > 0) {
                lines.Add(line);
            }
        }

        return lines;
    }

    /// <summary>
    /// Tells of the files ripgrep couldn't read, or that it refused its arguments: its exit code is the same for both.
    /// </summary>
    private void Report(IReadOnlyList<string> messages, bool? isComplete, int exitCode, Action<string> onRefusal) {
        // What it can't read is under ".", the folder it's given.
        isComplete ??= exitCode < ErrorExitCode && exitCode >= 0
            || exitCode == ErrorExitCode && messages.Any(message => message.StartsWith(MessagePrefix + ".", StringComparison.Ordinal));
        if (isComplete.Value) {
            foreach (var message in messages) {
                onProblem(message);
            }
        } else if (exitCode == ErrorExitCode && ReasonIn(messages) is { } reason) {
            onRefusal(reason);
        } else {
            throw new IOException(
                $"ripgrep stopped with exit code {exitCode}{(messages is [var first, ..] ? $": {first}" : ".")}"
            );
        }
    }

    /// <summary>
    /// The one line that says why ripgrep refused its arguments. For a regular expression it writes "regex parse
    /// error:", the expression with a mark under the place, the reason after "error: ", and at times advice on its
    /// options; for anything else, the reason first.
    /// </summary>
    private static string? ReasonIn(IReadOnlyList<string> messages) {
        if (messages.LastOrDefault(line => line.StartsWith(PatternErrorPrefix, StringComparison.Ordinal)) is { } line) {
            return line[PatternErrorPrefix.Length..];
        }

        return messages is not [var first, ..] ? null
            : first.StartsWith(MessagePrefix, StringComparison.Ordinal) ? first[MessagePrefix.Length..]
            : first;
    }

    /// <summary>Stops ripgrep, when it still runs, and waits until nothing reads from it.</summary>
    private async Task StopAsync(Process process, CancellationTokenSource stopping, Task reading) {
        await stopping.CancelAsync().ConfigureAwait(false);
        if (!process.HasExited) {
            try {
                // Not on the thread of whoever canceled, which may be the GUI's: it looks through every process.
                await Task.Run(() => process.Kill(entireProcessTree: true)).ConfigureAwait(false);
            } catch (Exception exception) when (exception is Win32Exception or AggregateException) {
                // The readers would wait for it: they end when it does.
                onProblem($"ripgrep couldn't be stopped: {exception.Message}");
                return;
            }
        }

        // Its current folder can't be deleted on Windows until it's gone. A read can't be canceled there either; it ends
        // with the process.
        await process.WaitForExitAsync().ConfigureAwait(false);
        await reading.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }
}
