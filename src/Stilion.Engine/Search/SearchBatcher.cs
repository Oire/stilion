using System.Runtime.CompilerServices;
using System.Threading.Channels;

namespace Oire.Stilion.Engine.Search;

/// <summary>Gathers matches into batches as they come, so the window isn't told of each one.</summary>
/// <param name="size">The most matches in a batch.</param>
/// <param name="interval">How long a batch waits for more after its first match.</param>
internal sealed class SearchBatcher(int size, TimeSpan interval) {
    /// <summary>
    /// Reads <paramref name="matches"/> to their end. A batch is never empty, and comes when it's full, when
    /// its time is over, however long the next match takes, or at the end.
    /// </summary>
    public async IAsyncEnumerable<IReadOnlyList<SearchMatch>> BatchAsync(
        ChannelReader<SearchMatch> matches,
        [EnumeratorCancellation] CancellationToken cancellationToken = default
    ) {
        ArgumentNullException.ThrowIfNull(matches);

        var available = matches.WaitToReadAsync(cancellationToken).AsTask();
        while (await available.ConfigureAwait(false)) {
            List<SearchMatch> batch = [];
            var due = Task.Delay(interval, cancellationToken);
            do {
                while (batch.Count < size && matches.TryRead(out var match)) {
                    batch.Add(match);
                }

                // When the time is over first, this wait goes on for the next batch.
                available = matches.WaitToReadAsync(cancellationToken).AsTask();
            } while (batch.Count < size
                && await Task.WhenAny(available, due).ConfigureAwait(false) == available
                && await available.ConfigureAwait(false));

            // Canceling ends the time too: nothing more comes then.
            cancellationToken.ThrowIfCancellationRequested();
            yield return batch;
        }
    }
}
