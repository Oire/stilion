using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Oire.Stilion.Engine.Search;

/// <summary>Gathers matches, or files, into batches as they come, so the window isn't told of each one.</summary>
/// <param name="size">The most items in a batch.</param>
/// <param name="interval">How long a batch waits for more after its first item.</param>
/// <param name="firstAtOnce">
/// Whether the first batch doesn't wait: it's given with its first item, and with those that came along with that.
/// </param>
internal sealed class SearchBatcher(int size, TimeSpan interval, bool firstAtOnce) {
    /// <summary>
    /// Reads <paramref name="items"/> to their end. A batch is never empty, and comes when it's full, when
    /// its time is over, however long the next item takes, or at the end.
    /// </summary>
    public async IAsyncEnumerable<IReadOnlyList<T>> BatchAsync<T>(
        ChannelReader<T> items,
        [EnumeratorCancellation] CancellationToken cancellationToken = default
    ) {
        ArgumentNullException.ThrowIfNull(items);

        var isAtOnce = firstAtOnce;
        var available = items.WaitToReadAsync(cancellationToken).AsTask();
        while (await available.ConfigureAwait(false)) {
            List<T> batch = [];
            var due = isAtOnce ? Task.CompletedTask : Task.Delay(interval, cancellationToken);
            isAtOnce = false;
            do {
                while (batch.Count < size && items.TryRead(out var item)) {
                    batch.Add(item);
                }

                // When the time is over first, this wait goes on for the next batch.
                available = items.WaitToReadAsync(cancellationToken).AsTask();
            } while (batch.Count < size
                && await Task.WhenAny(available, due).ConfigureAwait(false) == available
                && await available.ConfigureAwait(false));

            // Canceling ends the time too: nothing more comes then.
            cancellationToken.ThrowIfCancellationRequested();
            yield return batch;
        }
    }
}
