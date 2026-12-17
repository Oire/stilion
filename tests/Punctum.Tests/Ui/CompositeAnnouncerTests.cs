using AwesomeAssertions;
using Oire.Punctum.Tests.Services;
using Oire.Punctum.Ui;
using Refractor;
using Serilog;
using WxKit;

namespace Oire.Punctum.Tests.Ui;

/// <summary>
/// The app's announcer: prism first, the fallback only when prism has no screen reader. As in
/// <see cref="PrismAnnouncerTests"/>, prism never picks a real screen reader here.
/// </summary>
public sealed class CompositeAnnouncerTests: IDisposable {
    private readonly RecordingBackends backends = new();
    private readonly CapturingAnnouncer fallback = new();
    private readonly ILogger logger = CollectingSink.CreateLogger().Logger;

    public void Dispose() => backends.Dispose();

    private PrismAnnouncer CreatePrism(BackendId id) =>
        new(prism => PrismAnnouncer.CreateInitialized(prism, id), backends.Registry, logger);

    [Fact]
    public Task AnnouncesThroughTheScreenReaderAlone() => Gui.Run(() => {
        using var prism = CreatePrism(backends.ScreenReader);
        CompositeAnnouncer announcer = new(prism, fallback);

        announcer.Announce("File saved.", AnnouncementPriority.Medium);

        backends.Spoken.Select(speech => speech.Text).Should().Equal("File saved.");
        fallback.Announced.Should().BeEmpty();
    });

    [Fact]
    public Task FallsBackWhenPrismHasNoScreenReader() => Gui.Run(() => {
        using var prism = CreatePrism(BackendId.NoSpeech);
        CompositeAnnouncer announcer = new(prism, fallback);

        announcer.Announce("File saved.", AnnouncementPriority.Low);
        announcer.Announce("Undo: hello.", AnnouncementPriority.High);

        fallback.Announced.Should()
            .Equal(("File saved.", AnnouncementPriority.Low), ("Undo: hello.", AnnouncementPriority.High));
    });

    [Fact]
    public Task FallsBackFromTheMessageAScreenReaderFailedOn() => Gui.Run(() => {
        using var prism = CreatePrism(backends.FailingScreenReader);
        CompositeAnnouncer announcer = new(prism, fallback);

        announcer.Announce("First.", AnnouncementPriority.Medium);
        announcer.Announce("Second.", AnnouncementPriority.Medium);

        fallback.Messages.Should().Equal("First.", "Second.");
    });

    [Fact]
    public Task NeverFallsBackForAnEmptyMessage() => Gui.Run(() => {
        using var prism = CreatePrism(backends.ScreenReader);
        CompositeAnnouncer announcer = new(prism, fallback);

        announcer.Announce("  ", AnnouncementPriority.Medium);

        fallback.Announced.Should().BeEmpty();
    });
}
