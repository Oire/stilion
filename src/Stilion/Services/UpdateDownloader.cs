using System.Net;

namespace Oire.Stilion.Services;

/// <summary>
/// Reads what Stilion downloads: what an update needs from its server, small files whole and the installer into a
/// file, and the archives of tools (<see cref="Tools.ToolDownloader"/>). It reads only from the addresses it's allowed,
/// and never more than it was told to expect.
/// </summary>
/// <remarks>
/// A request is a plain GET of the address: no version, language, name, cookie or User-Agent goes with it.
/// </remarks>
internal sealed class UpdateDownloader: IDisposable {
    /// <summary>How long the server may stay silent before the read fails, unless a test gives less.</summary>
    internal static readonly TimeSpan DefaultSilenceLimit = TimeSpan.FromSeconds(30);

    /// <summary>How many times one address may lead to another.</summary>
    private const int MaximumRedirections = 5;

    private const int BufferSize = 81920;

    private readonly Func<Uri, bool> isAllowed;
    private readonly TimeSpan silenceLimit;

    // Made for the first check, not as Stilion starts.
    private readonly Lazy<HttpClient> client;

    /// <param name="isAllowed">Whether an address may be read.</param>
    /// <param name="silenceLimit">How long the server may stay silent; <see cref="DefaultSilenceLimit"/> when null.</param>
    public UpdateDownloader(Func<Uri, bool> isAllowed, TimeSpan? silenceLimit = null) {
        ArgumentNullException.ThrowIfNull(isAllowed);

        this.isAllowed = isAllowed;
        var limit = silenceLimit ?? DefaultSilenceLimit;
        this.silenceLimit = limit;
        client = new(() => new HttpClient(new SocketsHttpHandler {
            // Followed here instead, each address checked first.
            AllowAutoRedirect = false,
            UseCookies = false,
            ActivityHeadersPropagator = null,
            ConnectTimeout = limit,
        }) {
            // The silence limit instead: a long download is no failure.
            Timeout = Timeout.InfiniteTimeSpan,
        });
    }

    /// <summary>The whole of a small file.</summary>
    /// <exception cref="InvalidDataException">The address isn't allowed, or the file is larger than <paramref name="limit"/>.</exception>
    /// <exception cref="HttpRequestException">The server couldn't be reached, or has no such file.</exception>
    /// <exception cref="TimeoutException">The server stopped answering.</exception>
    public async Task<byte[]> ReadAsync(Uri address, int limit, CancellationToken cancellationToken) {
        using MemoryStream content = new();
        await CopyAsync(address, content, limit, static _ => { }, cancellationToken);
        return content.ToArray();
    }

    /// <summary>
    /// Writes a file of exactly <paramref name="size"/> bytes to <paramref name="destination"/>, telling
    /// <paramref name="progress"/> each percent that has arrived.
    /// </summary>
    /// <exception cref="InvalidDataException">The address isn't allowed, or the file has another size.</exception>
    /// <exception cref="HttpRequestException">The server couldn't be reached, or has no such file.</exception>
    /// <exception cref="TimeoutException">The server stopped answering.</exception>
    public async Task DownloadAsync(
        Uri address,
        Stream destination,
        long size,
        IProgress<int> progress,
        CancellationToken cancellationToken
    ) {
        ArgumentNullException.ThrowIfNull(progress);

        var told = -1;
        var received = await CopyAsync(address, destination, size, soFar => {
            var percent = (int)(soFar * 100 / size);
            if (percent != told) {
                told = percent;
                progress.Report(percent);
            }
        }, cancellationToken);
        if (received != size) {
            throw new InvalidDataException($"The file at {address} has {received} bytes, not the {size} expected.");
        }
    }

    /// <inheritdoc/>
    public void Dispose() {
        if (client.IsValueCreated) {
            client.Value.Dispose();
        }
    }

    /// <summary>Copies the file at <paramref name="address"/>, refusing it once it passes <paramref name="limit"/> bytes.</summary>
    /// <returns>How many bytes it has.</returns>
    private async Task<long> CopyAsync(
        Uri address,
        Stream destination,
        long limit,
        Action<long> received,
        CancellationToken cancellationToken
    ) {
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(destination);

        using var silence = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try {
            silence.CancelAfter(silenceLimit);
            using var response = await OpenAsync(address, silence.Token);
            if (response.Content.Headers.ContentLength > limit) {
                throw TooLarge(address, limit);
            }

            await using var content = await response.Content.ReadAsStreamAsync(silence.Token);
            var buffer = new byte[BufferSize];
            var total = 0L;
            while (true) {
                silence.CancelAfter(silenceLimit);
                var count = await content.ReadAsync(buffer, silence.Token);
                if (count == 0) {
                    return total;
                }

                total += count;
                // Before it's written: a server that never stops fills no disk.
                if (total > limit) {
                    throw TooLarge(address, limit);
                }

                await destination.WriteAsync(buffer.AsMemory(0, count), cancellationToken);
                received(total);
            }
        } catch (OperationCanceledException error) when (!cancellationToken.IsCancellationRequested) {
            throw new TimeoutException($"The server of {address} stopped answering.", error);
        }
    }

    /// <summary>The answer to a request for <paramref name="address"/>, or for the address it leads to.</summary>
    private async Task<HttpResponseMessage> OpenAsync(Uri address, CancellationToken cancellationToken) {
        for (var redirections = 0; ; redirections++) {
            if (!isAllowed(address)) {
                throw new InvalidDataException($"Not reading {address}: it isn't an HTTPS address.");
            }

            var response = await client.Value.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            var next = response.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect
                ? response.Headers.Location
                : null;
            if (next is null) {
                try {
                    return response.EnsureSuccessStatusCode();
                } catch {
                    response.Dispose();
                    throw;
                }
            }

            response.Dispose();
            if (redirections == MaximumRedirections) {
                throw new InvalidDataException($"{address} leads from one address to another without end.");
            }

            address = new Uri(address, next);
        }
    }

    private static InvalidDataException TooLarge(Uri address, long limit) =>
        new($"The file at {address} is larger than the {limit} bytes expected.");
}
