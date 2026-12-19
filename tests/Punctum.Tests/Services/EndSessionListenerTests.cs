using AwesomeAssertions;
using Oire.Punctum.Services.Session;
using WindowMessage = Oire.Punctum.Utils.Constants.WindowMessage;

namespace Oire.Punctum.Tests.Services;

/// <summary>
/// The end of the session heard before the window's own handling: <c>WM_QUERYENDSESSION</c> and
/// <c>WM_ENDSESSION</c> on a message-only window of the test's own, never on a wxWidgets window,
/// whose <c>WM_QUERYENDSESSION</c> would close every window of the test run.
/// </summary>
public sealed class EndSessionListenerTests {
    /// <summary>
    /// Runs <paramref name="body"/> with a message-only window of the test's own, destroyed after,
    /// on the GUI thread.
    /// </summary>
    private static Task WithWindow(Action<nint> body) => Gui.Run(() => {
        var window = NativeMethods.CreateWindowEx(0, "STATIC", null, 0, 0, 0, 0, 0, NativeMethods.MessageOnlyParent, 0, 0, 0);
        window.Should().NotBe(0);
        try {
            body(window);
        } finally {
            NativeMethods.DestroyWindow(window);
        }
    });

    [Fact]
    public Task HearsTheQuestionAndTheEndOfTheSessionAndPassesThemOn() => WithWindow(window => {
        var queries = 0;
        List<bool> ends = [];
        using var listener = EndSessionListener.Attach(window, () => queries++, ends.Add);

        // DefWindowProc lets the session end: TRUE.
        NativeMethods.SendMessage(window, WindowMessage.WmQueryEndSession, 0, 0).Should().Be(1);
        NativeMethods.SendMessage(window, WindowMessage.WmEndSession, 0, 0);
        NativeMethods.SendMessage(window, WindowMessage.WmEndSession, 1, 0);

        queries.Should().Be(1);
        ends.Should().Equal(false, true);
        listener.IsAttached.Should().BeTrue();
    });

    [Fact]
    public Task AHandlerThatThrowsIsLoggedAndTheMessageGoesOn() => WithWindow(window => {
        using var listener = EndSessionListener.Attach(
            window,
            () => throw new InvalidOperationException("Broken."),
            _ => throw new InvalidOperationException("Broken.")
        );

        NativeMethods.SendMessage(window, WindowMessage.WmQueryEndSession, 0, 0).Should().Be(1);
        NativeMethods.SendMessage(window, WindowMessage.WmEndSession, 1, 0);
    });

    [Fact]
    public Task StopsListeningWhenDisposedOrWhenTheWindowGoes() => Gui.Run(() => {
        var queries = 0;
        var window = NativeMethods.CreateWindowEx(0, "STATIC", null, 0, 0, 0, 0, 0, NativeMethods.MessageOnlyParent, 0, 0, 0);
        var listener = EndSessionListener.Attach(window, () => queries++, _ => { });
        listener.Dispose();
        NativeMethods.SendMessage(window, WindowMessage.WmQueryEndSession, 0, 0);
        queries.Should().Be(0);
        listener.IsAttached.Should().BeFalse();

        var second = EndSessionListener.Attach(window, () => queries++, _ => { });
        NativeMethods.DestroyWindow(window);
        second.IsAttached.Should().BeFalse("it goes with the window");
        second.Dispose();
    });

    [Fact]
    public void RefusesAWindowWithNoHandle() =>
        ((Action)(() => EndSessionListener.Attach(0, () => { }, _ => { })))
            .Should().Throw<InvalidOperationException>();
}
