using System.Windows.Automation;
using AwesomeAssertions;
using Oire.Punctum.Ui;
using WxKit;

namespace Oire.Punctum.Tests.Ui;

/// <summary>
/// The fallback announcer, through a window's live region: what Narrator hears. Its UI Automation
/// notification goes to every UI Automation client, a running screen reader included, so the test that
/// raises one skips while a screen reader runs; CI, with none, runs it.
/// </summary>
/// <remarks>
/// To run it on a machine with a screen reader, run the test executable on a desktop of its own, which
/// the screen reader doesn't follow, with <c>PUNCTUM_TEST_IGNORE_SCREEN_READER=1</c> set: the skip reads
/// <c>SPI_GETSCREENREADER</c>, which is the same on every desktop. Never set it on the screen reader's
/// own desktop, where the screen reader would speak the notification.
/// </remarks>
public sealed class LiveRegionAnnouncerTests {
    /// <summary>
    /// Set to <c>1</c>, the test runs even though a screen reader runs; for a run on a desktop of its
    /// own only.
    /// </summary>
    private const string IgnoreScreenReader = "PUNCTUM_TEST_IGNORE_SCREEN_READER";

    [Fact]
    public void RefusesNoLiveRegion() {
        var create = () => new LiveRegionAnnouncer(null!);

        create.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task RaisesAUiAutomationNotificationWithTheMessage() {
        Assert.SkipWhen(
            NativeMethods.IsScreenReaderRunning()
                && Environment.GetEnvironmentVariable(IgnoreScreenReader) != "1",
            "A screen reader is running, and would speak the notification."
        );

        var (frame, region, announcer) = await Gui.Run(() => {
            Frame frame = new(null, "Live region announcer");
            LiveRegion region = new(frame);
            region.Prepare();
            frame.ShowWithoutActivating();
            return (frame, region, new LiveRegionAnnouncer(region));
        });
        try {
            List<string> heard = [];
            // The UI Automation client runs off the GUI thread, which it calls into.
            var regionHandle = await Gui.Run(() => region.NativeHandle);
            var element = AutomationElement.FromHandle(regionHandle);
            // A client in the provider's own process, as this one is, hears each notification twice:
            // once from the live region's provider itself, an element with no window handle, and once
            // through the window that hosts it, which is all a client in another process, Narrator
            // included, hears. Only the second counts, so a notification raised twice still shows.
            AutomationEventHandler onNotification = (sender, e) => {
                if (sender is not AutomationElement source || source.Current.NativeWindowHandle != regionHandle) {
                    return;
                }

                lock (heard) {
                    heard.Add(
                        e is NotificationEventArgs notification
                            ? notification.DisplayString
                            : e.EventId.ProgrammaticName
                    );
                }
            };
            Automation.AddAutomationEventHandler(
                AutomationElement.NotificationEvent,
                element,
                TreeScope.Element,
                onNotification
            );
            try {
                await Gui.Run(() => announcer.Announce("File saved.", AnnouncementPriority.Medium));

                var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
                while (DateTime.UtcNow < deadline) {
                    lock (heard) {
                        if (heard.Count > 0) {
                            break;
                        }
                    }

                    await Task.Delay(10, TestContext.Current.CancellationToken);
                }

                // A second notification, if one was raised, comes right after the first.
                await Task.Delay(250, TestContext.Current.CancellationToken);
                lock (heard) {
                    heard.Should().Equal("File saved.");
                }
            } finally {
                Automation.RemoveAutomationEventHandler(AutomationElement.NotificationEvent, element, onNotification);
            }
        } finally {
            await Gui.Run(() => frame.Destroy());
        }
    }
}
