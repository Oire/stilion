using System.Net;
using System.Net.Sockets;
using AwesomeAssertions;

namespace Oire.Stilion.Tests.Services;

/// <summary>The tests' own server: how it stops must never fail a test that has nothing to do with it.</summary>
public sealed class UpdateServerTests {
    [Fact]
    public async Task StoppedBetweenTwoConnectionsItJustEnds() {
        HeldContext context = new();
        var before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(context);
        UpdateServer server;
        try {
            server = new();
        } finally {
            SynchronizationContext.SetSynchronizationContext(before);
        }

        using TcpClient client = new();
        await client.ConnectAsync(IPEndPoint.Parse(server.Authority), TestContext.Current.CancellationToken);
        SpinWait.SpinUntil(() => !context.Posted.IsEmpty, TimeSpan.FromSeconds(5)).Should().BeTrue("the connection was taken");

        // The server hasn't come to its next accept yet.
        server.Dispose();
        while (context.Posted.TryDequeue(out var posted)) {
            posted.Callback(posted.State);
        }

        server.Serving.IsCompletedSuccessfully.Should().BeTrue();
    }
}
