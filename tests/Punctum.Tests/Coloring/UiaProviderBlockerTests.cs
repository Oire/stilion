using System.Windows.Automation;
using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Tests.Accessibility;
using Oire.Punctum.Tests.Ui;
using Oire.Punctum.Ui;
using Oire.Punctum.Utils.Constants;
using WxKit;
using TomNativeMethods = Oire.Punctum.Coloring.Tom.NativeMethods;

namespace Oire.Punctum.Tests.Coloring;

/// <summary>
/// The main window refuses its editor's own UI Automation provider, and UI Automation clients and
/// screen readers still find the editor: UI Automation through its own RichEdit proxy
/// (UIAutomationCore), MSAA as before. That coloring is then silent is in
/// <see cref="ColoringSilenceTests"/>.
/// </summary>
public sealed class UiaProviderBlockerTests {
    /// <summary>A few short lines, with the line breaks the control keeps.</summary>
    private const string Text = "class Sample {\n    int count; // a note\n}";

    /// <summary>
    /// What the editor answers <c>WM_GETOBJECT</c> for <c>UiaRootObjectId</c> with, the object ID
    /// sign-extended in <c>lParam</c>, as UI Automation sends it.
    /// </summary>
    private static long AskForTheProvider(nint handle) =>
        TomNativeMethods.SendMessage(handle, WindowMessage.WmGetObject, 0, ObjectId.UiaRoot);

    [Fact]
    public Task TheMainWindowRefusesItsEditorsOwnProvider() => Gui.Run(() => {
        var window = MainWindowBuilder.Build();
        try {
            var handle = window.Editor.NativeHandle;

            window.Page.UiaProviderBlocker.IsBlocking.Should().BeTrue();
            UiaProviderBlocker.IsSubclassed(handle).Should().BeTrue();
            AskForTheProvider(handle).Should().Be(0);
        } finally {
            window.Destroy();
        }
    });

    // With its own provider, RichEdit also offers the Value pattern; UI Automation's proxy offers
    // the Text pattern but no Value pattern. Both read the editor as a document.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UiaClientsStillReadTheEditor(bool isRefused) {
        MainWindow? window = null;
        var handle = await Gui.Run(() => {
            window = MainWindowBuilder.Build();
            if (!isRefused) {
                window.Page.UiaProviderBlocker.Dispose();
            }

            window.ShowWithoutActivating();
            window.ShowText(Text, ".cs");
            return window.Editor.NativeHandle;
        });
        try {
            // Off the GUI thread: a UI Automation client calling its own process's GUI thread from
            // that thread deadlocks.
            var element = AutomationElement.FromHandle(handle);

            element.Current.ControlType.Should().Be(ControlType.Document);
            element.TryGetCurrentPattern(TextPattern.Pattern, out var textPattern).Should().BeTrue();
            ((TextPattern)textPattern).DocumentRange.GetText(-1).Should().Contain("int count; // a note");
            element.TryGetCurrentPattern(ValuePattern.Pattern, out _).Should().Be(!isRefused);
        } finally {
            await Gui.Run(() => window?.Destroy());
        }
    }

    // JAWS and NVDA read RichEdit through MSAA (and TOM), which refusing the UI Automation provider
    // leaves alone: WM_GETOBJECT for OBJID_CLIENT still reaches the control.
    [Fact]
    public Task MsaaReadsTheEditorsRoleNameValueAndCaret() => Gui.Run(() => {
        var window = MainWindowBuilder.Build();
        try {
            MainWindowBuilder.ShowInBackground(window);
            window.ShowText(Text, ".cs");
            var handle = window.Editor.NativeHandle;

            var client = MsaaReader.Read(handle, ObjectId.Client);
            var caret = MsaaReader.Read(handle, ObjectId.Caret);

            client.Role.Should().Be(MsaaReader.RoleText);
            client.Name.Should().Be("Untitled 1", "the editor page names its editor after its document");
            client.Value.Should().NotBeNull();
            // RichEdit's own line break is \r.
            client.Value!.ReplaceLineEndings("\n").TrimEnd('\n').Should().Be(Text);
            caret.Role.Should().Be(MsaaReader.RoleCaret);
            AccessibilityInfo.Of(window.Editor).Role.Should().Be(AccessibleRole.Text);
        } finally {
            window.Destroy();
        }
    });

    [Fact]
    public Task TypingStillMovesTheCaretAndTheSelectionForMsaa() => Gui.Run(async () => {
        var window = MainWindowBuilder.Build();
        try {
            MainWindowBuilder.ShowInBackground(window);
            window.ShowText(Text, ".cs");
            using WinEventRecorder recorder = new(window.Editor.NativeHandle);

            window.Editor.WriteText("x");

            await Gui.WaitUntil(() =>
                recorder.Announced.Any(recorded =>
                    recorded.EventType == WinEvent.ObjectLocationChange && recorded.ObjectId == ObjectId.Caret
                )
                && recorder.Announced.Any(recorded => recorded.EventType == WinEvent.ObjectTextSelectionChanged)
            );
        } finally {
            window.Destroy();
        }
    });

    // RichEdit answers the request with a provider of its own, so the 0 the blocker answers is the
    // blocker's. RichEdit releases what it handed out when its window goes, as a UI Automation
    // provider must. (It answers 0 itself when the object ID comes zero-extended, so that form,
    // which the blocker refuses too, can't be told apart here.)
    [Fact]
    public Task DisposeHandsTheProviderBack() => Gui.Run(() => {
        var window = MainWindowBuilder.Build();
        try {
            var blocker = window.Page.UiaProviderBlocker;

            blocker.Dispose();
            blocker.Dispose();

            blocker.IsBlocking.Should().BeFalse();
            UiaProviderBlocker.IsSubclassed(window.Editor.NativeHandle).Should().BeFalse();
            AskForTheProvider(window.Editor.NativeHandle).Should().NotBe(0, "RichEdit hands out its own provider");
        } finally {
            window.Destroy();
        }
    });

    // Destroying the control with the subclass in place is fine, and Dispose afterwards does
    // nothing. That the subclass removes itself on WM_NCDESTROY, as comctl32 asks, isn't tested:
    // once the window is gone there's no handle left to ask about it.
    [Fact]
    public Task TheControlCanBeDestroyedWithTheProviderRefused() => Gui.Run(async () => {
        Frame frame = new(null, "Refused");
        TextCtrl control = new(frame, style: TextCtrlStyle.MultiLine | TextCtrlStyle.Rich2);
        var blocker = UiaProviderBlocker.Attach(control);
        blocker.IsBlocking.Should().BeTrue();

        frame.Destroy();
        await Gui.WaitUntil(() => control.IsDisposed);

        blocker.IsBlocking.Should().BeFalse();
        blocker.Dispose();
    });

    [Fact]
    public void AttachRejectsNull() {
        var attach = () => UiaProviderBlocker.Attach(null!);

        attach.Should().Throw<ArgumentNullException>();
    }
}
