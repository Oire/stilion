using System.Windows.Automation;
using AwesomeAssertions;
using Oire.Punctum.Coloring;
using Oire.Punctum.Tests.Accessibility;
using Oire.Punctum.Ui;
using Oire.Punctum.Utils.Constants;
using WxKit;
using TomNativeMethods = Oire.Punctum.Coloring.Tom.NativeMethods;

namespace Oire.Punctum.Tests.Coloring;

/// <summary>
/// The spike window refuses its editor's own UI Automation provider, and UI Automation clients and
/// screen readers still find the editor: UI Automation through its MSAA-based proxy, MSAA as
/// before. That coloring is then silent is in <see cref="ColoringSilenceTests"/>.
/// </summary>
public sealed class UiaProviderBlockerTests {
    /// <summary>A few short lines, with the line breaks the control keeps.</summary>
    private const string Text = "class Sample {\n    int count; // a note\n}";

    [Fact]
    public Task TheSpikeWindowRefusesItsEditorsOwnProvider() => Gui.Run(() => {
        SpikeWindow window = new();
        try {
            var handle = window.Editor.NativeHandle;

            window.UiaProviderBlocker.IsBlocking.Should().BeTrue();
            UiaProviderBlocker.IsSubclassed(handle).Should().BeTrue();
            // UI Automation asks with the object ID in lParam; on 64-bit Windows it may come with or
            // without the sign extended.
            ((long)TomNativeMethods.SendMessage(handle, WindowMessage.WmGetObject, 0, ObjectId.UiaRoot)).Should().Be(0);
            ((long)TomNativeMethods.SendMessage(handle, WindowMessage.WmGetObject, 0, unchecked((nint)(uint)ObjectId.UiaRoot)))
                .Should().Be(0);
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
        SpikeWindow? window = null;
        var handle = await Gui.Run(() => {
            window = new SpikeWindow();
            if (!isRefused) {
                window.UiaProviderBlocker.Dispose();
            }

            window.Show();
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
        SpikeWindow window = new();
        try {
            window.ShowWithEditorFocused();
            window.ShowText(Text, ".cs");
            var handle = window.Editor.NativeHandle;

            var client = MsaaReader.Read(handle, ObjectId.Client);
            var caret = MsaaReader.Read(handle, WinEvent.ObjectIdCaret);

            client.Role.Should().Be(MsaaReader.RoleText);
            client.Name.Should().BeNullOrEmpty("the spike window's editor has no label");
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
        SpikeWindow window = new();
        try {
            window.ShowWithEditorFocused();
            window.ShowText(Text, ".cs");
            using WinEventRecorder recorder = new(window.Editor.NativeHandle);

            window.Editor.WriteText("x");

            await Gui.WaitUntil(() =>
                recorder.Announced.Any(recorded =>
                    recorded.EventType == WinEvent.ObjectLocationChange && recorded.ObjectId == WinEvent.ObjectIdCaret
                )
                && recorder.Announced.Any(recorded => recorded.EventType == WinEvent.ObjectTextSelectionChanged)
            );
        } finally {
            window.Destroy();
        }
    });

    [Fact]
    public Task DisposeHandsTheProviderBack() => Gui.Run(() => {
        SpikeWindow window = new();
        try {
            var blocker = window.UiaProviderBlocker;

            blocker.Dispose();
            blocker.Dispose();

            blocker.IsBlocking.Should().BeFalse();
            UiaProviderBlocker.IsSubclassed(window.Editor.NativeHandle).Should().BeFalse();
        } finally {
            window.Destroy();
        }
    });

    // The subclass removes itself on WM_NCDESTROY, as comctl32 asks, so destroying the control
    // first is fine, and Dispose afterwards does nothing.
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
