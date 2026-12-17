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
public sealed class LiveRegionAnnouncerTests {
    [Fact]
    public void RefusesNoLiveRegion() {
        var create = () => new LiveRegionAnnouncer(null!);

        create.Should().Throw<ArgumentNullException>();
    }

    [Fact]
    public async Task RaisesAUiAutomationNotificationWithTheMessage() {
        Assert.SkipWhen(
            NativeMethods.IsScreenReaderRunning(),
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
            var element = AutomationElement.FromHandle(await Gui.Run(() => region.NativeHandle));
            AutomationEventHandler onNotification = (_, e) => {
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
