using System.Threading.Channels;
using AwesomeAssertions;
using Oire.Stilion.Engine.Search;

namespace Oire.Stilion.Engine.Tests.Search;

/// <summary>When a batch of matches is given.</summary>
public sealed class SearchBatcherTests {
    /// <summary>Longer than any test takes.</summary>
    private static readonly TimeSpan Never = TimeSpan.FromHours(1);

    private readonly Channel<SearchMatch> matches = Channel.CreateUnbounded<SearchMatch>();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private void Write(int count) {
        for (var line = 1; line <= count; line++) {
            matches.Writer.TryWrite(new("a.txt", line, 1, 1, "a")).Should().BeTrue();
        }
    }

    [Fact]
    public async Task GivesFullBatchesThenTheRest() {
        Write(450);
        matches.Writer.Complete();

        List<int> sizes = [];
        await foreach (var batch in new SearchBatcher(200, Never, firstAtOnce: false).BatchAsync(matches.Reader, Token)) {
            sizes.Add(batch.Count);
        }

        sizes.Should().Equal(200, 200, 50);
    }

    // With a time that is never over, only the first batch comes before it's full.
    [Fact]
    public async Task GivesTheFirstAtOnceWhenAskedAndTheLaterOnesInFull() {
        await using var batches = new SearchBatcher(200, Never, firstAtOnce: true)
            .BatchAsync(matches.Reader, Token)
            .GetAsyncEnumerator(Token);

        Write(3);
        (await batches.MoveNextAsync()).Should().BeTrue();
        batches.Current.Should().HaveCount(3, "it goes with what is there");

        var next = batches.MoveNextAsync().AsTask();
        Write(1);
        next.IsCompleted.Should().BeFalse();
        Write(199);
        (await next).Should().BeTrue();
        batches.Current.Should().HaveCount(200);

        Write(1);
        matches.Writer.Complete();
        (await batches.MoveNextAsync()).Should().BeTrue();
        batches.Current.Should().ContainSingle();
        (await batches.MoveNextAsync()).Should().BeFalse();
    }

    [Fact]
    public async Task TheFirstWaitsForItsFirstMatchAndIsNeverTooLarge() {
        await using var batches = new SearchBatcher(200, Never, firstAtOnce: true)
            .BatchAsync(matches.Reader, Token)
            .GetAsyncEnumerator(Token);

        var next = batches.MoveNextAsync().AsTask();
        next.IsCompleted.Should().BeFalse("there's no match yet");
        Write(1);
        (await next).Should().BeTrue();
        batches.Current.Should().ContainSingle();

        await using var many = new SearchBatcher(2, Never, firstAtOnce: true)
            .BatchAsync(matches.Reader, Token)
            .GetAsyncEnumerator(Token);
        Write(3);
        (await many.MoveNextAsync()).Should().BeTrue();
        many.Current.Should().HaveCount(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task GivesNoBatchWithoutMatches(bool firstAtOnce) {
        matches.Writer.Complete();

        await using var batches = new SearchBatcher(200, Never, firstAtOnce).BatchAsync(matches.Reader, Token).GetAsyncEnumerator(Token);

        (await batches.MoveNextAsync()).Should().BeFalse();
    }

    // The search goes on, and finds nothing more until the batch was given.
    [Fact]
    public async Task GivesWhatItHasWhenTheTimeIsOver() {
        await using var batches = new SearchBatcher(200, TimeSpan.FromMilliseconds(50), firstAtOnce: false)
            .BatchAsync(matches.Reader, Token)
            .GetAsyncEnumerator(Token);

        Write(3);
        (await batches.MoveNextAsync()).Should().BeTrue();
        batches.Current.Should().HaveCount(3);

        Write(2);
        (await batches.MoveNextAsync()).Should().BeTrue();
        batches.Current.Should().HaveCount(2);

        matches.Writer.Complete();
        (await batches.MoveNextAsync()).Should().BeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task StopsWaitingWhenCanceled(int count) {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        Write(count);

        var next = async () => {
            await foreach (var _ in new SearchBatcher(200, Never, firstAtOnce: false).BatchAsync(matches.Reader, source.Token)) { }
        };
        var waiting = next();
        await source.CancelAsync();

        await FluentActions.Awaiting(() => waiting).Should().ThrowAsync<OperationCanceledException>();
    }
}
