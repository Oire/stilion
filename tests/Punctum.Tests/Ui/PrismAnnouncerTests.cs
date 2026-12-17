using AwesomeAssertions;
using Oire.Punctum.Tests.Services;
using Oire.Punctum.Ui;
using Refractor;
using Serilog;
using Serilog.Events;
using WxKit;

namespace Oire.Punctum.Tests.Ui;

/// <summary>
/// The announcer through prism. No test lets prism pick its best backend, which on the developer's
/// machine is JAWS: each one asks for prism's silent No Speech backend or a <see cref="RecordingBackend"/>
/// by id, so a real screen reader never speaks.
/// </summary>
public sealed class PrismAnnouncerTests: IDisposable {
    private readonly RecordingBackends backends = new();
    private readonly ILogger logger;
    private readonly CollectingSink sink;

    public PrismAnnouncerTests() => (logger, sink) = CollectingSink.CreateLogger();

    public void Dispose() => backends.Dispose();

    private PrismAnnouncer CreateAnnouncer(BackendId id) =>
        new(prism => PrismAnnouncer.CreateInitialized(prism, id), backends.Registry, logger);

    private IEnumerable<LogEvent> Warnings => sink.Events.Where(logged => logged.Level == LogEventLevel.Warning);

    [Fact]
    public Task SpeaksThroughAScreenReader() => Gui.Run(() => {
        using var announcer = CreateAnnouncer(backends.ScreenReader);

        announcer.IsScreenReader.Should().BeTrue();
        announcer.BackendName.Should().Be("Recording screen reader");
        announcer.TryAnnounce("File saved.", AnnouncementPriority.Medium).Should().BeTrue();

        backends.Spoken.Should().Equal(new RecordedSpeech("Recording screen reader", "Speak", "File saved.", false));
    });

    [Fact]
    public Task InterruptsOnlyAtHighPriority() => Gui.Run(() => {
        using var announcer = CreateAnnouncer(backends.ScreenReader);

        announcer.Announce("Low.", AnnouncementPriority.Low);
        announcer.Announce("Medium.", AnnouncementPriority.Medium);
        announcer.Announce("High.", AnnouncementPriority.High);

        backends.Spoken.Select(speech => (speech.Text, speech.Interrupt))
            .Should()
            .Equal(("Low.", false), ("Medium.", false), ("High.", true));
    });

    [Fact]
    public Task SendsSpeechAndBrailleTogetherWhenTheScreenReaderTakesBoth() => Gui.Run(() => {
        using var announcer = CreateAnnouncer(backends.BrailleScreenReader);

        announcer.Announce("Undo: hello.", AnnouncementPriority.High);

        backends.Spoken.Should()
            .Equal(new RecordedSpeech("Recording braille screen reader", "Output", "Undo: hello.", true));
    });

    [Fact]
    public Task SpeaksNothingThroughNoSpeech() => Gui.Run(() => {
        using var announcer = CreateAnnouncer(BackendId.NoSpeech);

        // prism's No Speech backend is neither a screen reader nor a speech engine, so it's refused.
        announcer.BackendName.Should().Be("No Speech");
        announcer.IsScreenReader.Should().BeFalse();
        announcer.TryAnnounce("File saved.", AnnouncementPriority.High).Should().BeFalse();
        Warnings.Should().BeEmpty();
    });

    [Fact]
    public Task SpeaksNothingThroughASpeechEngine() => Gui.Run(() => {
        using var announcer = CreateAnnouncer(backends.SpeechEngine);

        announcer.IsScreenReader.Should().BeFalse();
        announcer.TryAnnounce("File saved.", AnnouncementPriority.High).Should().BeFalse();
        announcer.Announce("File saved.", AnnouncementPriority.Medium);

        backends.Spoken.Should().BeEmpty();
    });

    // Why CompositeAnnouncer falls back to the live region: prism has no Narrator backend, and the UI
    // Automation backend, the one that reaches Narrator, is never prism's best pick. If a later prism
    // picks it, the fallback needs looking at again.
    [Fact]
    public void ReachesNarratorOnlyThroughABackendPrismNeverPicksByItself() {
        using Prism prism = new();
        var names = prism.GetBackendIds().Select(prism.GetBackendName).ToList();
        using var uia = prism.Create(BackendId.Uia);

        names.Should()
            .NotContain(name => name != null && name.Contains("Narrator", StringComparison.OrdinalIgnoreCase));
        uia.GetFeatures().Should().HaveFlag(BackendFeatures.IsScreenReader)
            .And.HaveFlag(BackendFeatures.RequiresExplicitSelection);
    }

    [Fact]
    public Task LogsAFailingBackendOnceAndGoesQuiet() => Gui.Run(() => {
        using var announcer = CreateAnnouncer(backends.FailingScreenReader);
        announcer.IsScreenReader.Should().BeTrue();

        var announce = () => {
            announcer.Announce("First.", AnnouncementPriority.Medium);
            announcer.Announce("Second.", AnnouncementPriority.Medium);
        };

        announce.Should().NotThrow();
        announcer.TryAnnounce("Third.", AnnouncementPriority.Medium).Should().BeFalse();
        announcer.IsScreenReader.Should().BeFalse();
        backends.Spoken.Select(speech => speech.Text).Should().Equal("First.");
        Warnings.Should().ContainSingle()
            .Which.Exception.Should().BeOfType<PrismException>();
    });

    [Fact]
    public Task LogsABackendThatDoesNotStartAndStaysQuiet() => Gui.Run(() => {
        using PrismAnnouncer announcer = new(
            _ => throw new PrismException(PrismError.BackendNotAvailable),
            backends.Registry,
            logger
        );

        announcer.IsScreenReader.Should().BeFalse();
        announcer.BackendName.Should().BeNull();
        announcer.TryAnnounce("File saved.", AnnouncementPriority.Medium).Should().BeFalse();
        Warnings.Should().ContainSingle();
    });

    [Fact]
    public Task TakesAnEmptyMessageWithoutSpeaking() => Gui.Run(() => {
        using var announcer = CreateAnnouncer(backends.ScreenReader);

        announcer.TryAnnounce(" \n ", AnnouncementPriority.High).Should().BeTrue();

        backends.Spoken.Should().BeEmpty();
    });

    [Fact]
    public Task LeavesOutANulCharacter() => Gui.Run(() => {
        using var announcer = CreateAnnouncer(backends.ScreenReader);

        announcer.Announce("a\0b", AnnouncementPriority.Medium);

        backends.Spoken.Select(speech => speech.Text).Should().Equal("a b");
        Warnings.Should().BeEmpty();
    });

    [Fact]
    public async Task RefusesAnAnnouncementFromAnotherThread() {
        var announcer = await Gui.Run(() => CreateAnnouncer(backends.ScreenReader));
        try {
            var announce = () => announcer.Announce("File saved.", AnnouncementPriority.Medium);

            announce.Should().Throw<InvalidOperationException>();
            backends.Spoken.Should().BeEmpty();
        } finally {
            await Gui.Run(announcer.Dispose);
        }
    }

    [Fact]
    public void RefusesToStartOnAnotherThread() {
        var create = () => CreateAnnouncer(backends.ScreenReader);

        create.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public Task PicksTheBackendAgainWhenAScreenReaderStartsOrStops() => Gui.Run(async () => {
        // The first pick finds no screen reader; after the change, one is running.
        var picks = 0;
        using PrismAnnouncer announcer = new(
            prism => PrismAnnouncer.CreateInitialized(
                prism,
                ++picks == 1 ? BackendId.NoSpeech : backends.ScreenReader
            ),
            backends.Registry,
            logger
        );
        announcer.IsScreenReader.Should().BeFalse();

        // prism reports a change on its poll thread.
        await Task.Run(() => announcer.OnAvailabilityChanged(backends.ScreenReader, "Recording screen reader", true));
        await Gui.WaitUntil(() => picks == 2);

        announcer.IsScreenReader.Should().BeTrue();
        announcer.Announce("File saved.", AnnouncementPriority.Medium);
        backends.Spoken.Select(speech => speech.Text).Should().Equal("File saved.");
    });

    [Fact]
    public Task IgnoresAChangeReportedAfterItWasDisposed() => Gui.Run(async () => {
        var picks = 0;
        PrismAnnouncer announcer = new(
            prism => {
                picks++;
                return PrismAnnouncer.CreateInitialized(prism, BackendId.NoSpeech);
            },
            backends.Registry,
            logger
        );
        announcer.Dispose();

        await Task.Run(() => announcer.OnAvailabilityChanged(BackendId.NoSpeech, "No Speech", true));
        // Lets the posted pick run, if it were to.
        await Task.Delay(100, TestContext.Current.CancellationToken);

        picks.Should().Be(1);
    });
}
