using AwesomeAssertions;
using Oire.Punctum.Ui;
using WxKit;
using App = Oire.Punctum.Utils.Constants.App;

namespace Oire.Punctum.Tests.Ui;

public sealed class SpikeWindowTests {
    [Fact]
    public Task IsNamedAfterTheApp() => Gui.Run(() => {
        SpikeWindow window = new();
        try {
            window.Show();

            AccessibilityInfo.Of(window).Name.Should().Be(App.Name);
        } finally {
            window.Destroy();
        }
    });

    [Fact]
    public Task ShowsItsEditorAsATextControl() => Gui.Run(() => {
        SpikeWindow window = new();
        try {
            window.Show();

            var editor = AccessibilityInfo.Of(window.Editor);
            editor.Role.Should().Be(AccessibleRole.Text, editor.ToString());
        } finally {
            window.Destroy();
        }
    });

    [Fact]
    public Task GoesAwayWithoutAnUnhandledException() => Gui.Run(async () => {
        SpikeWindow window = new();
        window.Show();

        window.Destroy();
        // wxWidgets destroys a top-level window when it next goes idle.
        await Gui.WaitUntil(() => window.IsDisposed);

        Gui.TakeUnhandled().Should().BeEmpty();
        Gui.TakeAssertions().Should().BeEmpty();
    });
}
