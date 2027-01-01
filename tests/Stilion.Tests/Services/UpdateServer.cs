using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Oire.Stilion.Tests.Services;

/// <summary>
/// A small HTTP server on this computer alone, the only one a test of updates or tools ever asks: it answers with what
/// the test put at each path, and keeps every request as it came, to the last header.
/// </summary>
internal sealed class UpdateServer: IDisposable {
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stopping = new();
    private readonly Lock gate = new();
    private readonly List<string> requests = [];

    /// <summary>
    /// What is at each path: the whole answer, headers included, whether the server then goes silent, and in what
    /// pieces it comes, each after a pause; null for all at once.
    /// </summary>
    private readonly Dictionary<string, (byte[] Answer, bool IsStalling, (int Size, TimeSpan Pause)? Pieces)> answers = [];

    public UpdateServer() {
        listener.Start();
        Serving = ServeAsync();
    }

    /// <summary>Ends once the server took its last connection; it fails with what stopped it but <see cref="Dispose"/>.</summary>
    public Task Serving { get; }

    /// <summary>The server's host and port, as a request names it.</summary>
    public string Authority => listener.LocalEndpoint.ToString()!;

    /// <summary>The requests so far, oldest first, each its lines.</summary>
    public IReadOnlyList<string> Requests {
        get {
            lock (gate) {
                return [.. requests];
            }
        }
    }

    /// <summary>The address of <paramref name="path"/> on this server.</summary>
    public Uri AddressOf(string path) => new($"http://{Authority}{path}");

    /// <summary>
    /// Puts <paramref name="content"/> at <paramref name="path"/>. Without <paramref name="saysLength"/>, the answer
    /// ends as the connection does, its size unsaid.
    /// </summary>
    public void Put(string path, byte[] content, bool saysLength = true) =>
        Answer(path, "200 OK", saysLength ? $"Content-Length: {content.Length}\r\n" : String.Empty, content);

    /// <summary>Puts at <paramref name="path"/> an answer that leads to <paramref name="address"/>.</summary>
    public void Redirect(string path, string address) =>
        Answer(path, "302 Found", $"Location: {address}\r\nContent-Length: 0\r\n", []);

    /// <summary>
    /// Puts at <paramref name="path"/> a file of <paramref name="size"/> bytes of which only <paramref name="part"/>
    /// ever comes.
    /// </summary>
    public void Stall(string path, long size, byte[] part) =>
        Answer(path, "200 OK", $"Content-Length: {size}\r\n", part, isStalling: true);

    /// <summary>
    /// Puts at <paramref name="path"/> a file of <paramref name="size"/> bytes whose connection ends after
    /// <paramref name="part"/>.
    /// </summary>
    public void PutCut(string path, long size, byte[] part) =>
        Answer(path, "200 OK", $"Content-Length: {size}\r\n", part);

    /// <summary>
    /// Puts <paramref name="content"/> at <paramref name="path"/>, which comes <paramref name="size"/> bytes at a
    /// time, with a <paramref name="pause"/> before each: the server is slow, but never silent for long.
    /// </summary>
    public void Trickle(string path, byte[] content, int size, TimeSpan pause) =>
        Answer(path, "200 OK", $"Content-Length: {content.Length}\r\n", content, pieces: (size, pause));

    /// <inheritdoc/>
    public void Dispose() {
        stopping.Cancel();
        listener.Stop();
        stopping.Dispose();
    }

    private void Answer(
        string path,
        string status,
        string headers,
        byte[] content,
        bool isStalling = false,
        (int Size, TimeSpan Pause)? pieces = null
    ) {
        lock (gate) {
            answers[path] = (
                [.. Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\n{headers}Connection: close\r\n\r\n"), .. content],
                isStalling,
                pieces
            );
        }
    }

    private async Task ServeAsync() {
        var token = stopping.Token;
        try {
            while (true) {
                var client = await listener.AcceptTcpClientAsync(token);
                _ = AnswerAsync(client, token);
            }
        } catch (Exception error) when (
            error is OperationCanceledException or SocketException
            || (error is InvalidOperationException && token.IsCancellationRequested)
        ) {
            // The test ended. Between two accepts, the listener says that it isn't listening before it looks at the token.
        }
    }

    private async Task AnswerAsync(TcpClient client, CancellationToken token) {
        using (client) {
            try {
                var stream = client.GetStream();
                StringBuilder request = new();
                var buffer = new byte[4096];
                while (!request.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal)) {
                    var count = await stream.ReadAsync(buffer, token);
                    if (count == 0) {
                        return;
                    }

                    request.Append(Encoding.ASCII.GetString(buffer, 0, count));
                }

                (byte[] Answer, bool IsStalling, (int Size, TimeSpan Pause)? Pieces) answer;
                lock (gate) {
                    requests.Add(request.ToString());
                    if (!answers.TryGetValue(request.ToString().Split(' ')[1], out answer)) {
                        answer = ("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray(), false, null);
                    }
                }

                if (answer.Pieces is { } pieces) {
                    foreach (var piece in answer.Answer.Chunk(pieces.Size)) {
                        await Task.Delay(pieces.Pause, token);
                        await stream.WriteAsync(piece, token);
                    }
                } else {
                    await stream.WriteAsync(answer.Answer, token);
                }

                if (answer.IsStalling) {
                    await Task.Delay(Timeout.Infinite, token);
                }
            } catch (Exception error) when (error is OperationCanceledException or IOException or ObjectDisposedException) {
                // The client went away, as when it refuses the rest, or the test ended.
            }
        }
    }
}
