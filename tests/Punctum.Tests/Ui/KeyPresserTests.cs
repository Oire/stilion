using AwesomeAssertions;
using Oire.Punctum.Utils.Constants;
using WxKit;
using TomNativeMethods = Oire.Punctum.Coloring.Tom.NativeMethods;

namespace Oire.Punctum.Tests.Ui;

/// <summary>
/// <see cref="KeyPresser"/>'s keys come with the keys the test holds and no other, whatever the GUI
/// thread's keyboard state says: a key the user held when a window of the run last had the
/// foreground stays down in it, and RichEdit reads it.
/// </summary>
public sealed class KeyPresserTests {
    private const string Text = "one two three";

    /// <summary>The bit of a key's state that says it is down.</summary>
    private const byte Down = 0x80;

    /// <summary>A key down's flags: a repeat count of 1.</summary>
    private const nint Press = 1;

    /// <summary>A key up's flags: a repeat count of 1, the previous state and the transition set.</summary>
    private static readonly nint Release = unchecked((nint)0xC0000001);

    /// <summary>
    /// Shows a RichEdit control holding <see cref="Text"/> with the insertion point at its start,
    /// with <paramref name="stuck"/> left down in the GUI thread's keyboard state, as a key the user
    /// held would be, runs <paramref name="body"/>, and sets every key up again.
    /// </summary>
    private static Task WithEditor(int[] stuck, Action<TextCtrl> body) => Gui.Run(() => {
        Frame frame = new(null, nameof(KeyPresserTests));
        try {
            TextCtrl editor = new(frame, style: TextCtrlStyle.MultiLine | TextCtrlStyle.Rich2);
            frame.ShowWithoutActivating();
            editor.ChangeValue(Text);
            editor.SetSelection(0, 0);
            LeaveDown(stuck);
            body(editor);
        } finally {
            KeyPresser.ReleaseAll();
            frame.Destroy();
        }
    });

    /// <summary>Sets <paramref name="keys"/> down in the GUI thread's keyboard state, beside what's down already.</summary>
    private static void LeaveDown(params int[] keys) {
        var state = new byte[256];
        NativeMethods.GetKeyboardState(state).Should().BeTrue();
        foreach (var key in keys) {
            state[key] |= Down;
        }

        NativeMethods.SetKeyboardState(state).Should().BeTrue();
    }

    /// <summary>Whether <paramref name="key"/> is down in the GUI thread's keyboard state.</summary>
    private static bool IsDown(int key) {
        var state = new byte[256];
        NativeMethods.GetKeyboardState(state).Should().BeTrue();
        return (state[key] & Down) != 0;
    }

    // The control: RichEdit reads the thread's state, so a key sent with Ctrl left down in it moves a word.
    [Fact]
    public Task AKeySentAsItIsComesWithACtrlLeftDown() => WithEditor([VirtualKey.Control], editor => {
        TomNativeMethods.SendMessage(editor.NativeHandle, KeyPresser.KeyDown, KeyPresser.Right, Press);
        TomNativeMethods.SendMessage(editor.NativeHandle, KeyPresser.KeyUp, KeyPresser.Right, Release);

        editor.InsertionPoint.Should().Be(Text.IndexOf("two", StringComparison.Ordinal), "Ctrl+Right moves a word");
    });

    [Fact]
    public Task AKeyComesWithNoKeyTheTestDoesntHold() =>
        WithEditor([VirtualKey.Control, VirtualKey.Shift, VirtualKey.Menu], editor => {
            KeyPresser.PressKey(editor.NativeHandle, KeyPresser.Right);

            editor.InsertionPoint.Should().Be(1, "Right alone moves a character");
            editor.SelectionLength.Should().Be(0);
            IsDown(VirtualKey.Control).Should().BeFalse("every key is up after the press");
        });

    [Fact]
    public Task AKeyWithShiftComesWithShiftAlone() => WithEditor([VirtualKey.Control], editor => {
        KeyPresser.PressKeyWithShift(editor.NativeHandle, KeyPresser.Right);

        editor.SelectionStart.Should().Be(0);
        editor.SelectionLength.Should().Be(1, "Shift+Right selects a character");
        IsDown(VirtualKey.Shift).Should().BeFalse();
    });

    [Fact]
    public Task WithControlDownHoldsCtrlAlone() => WithEditor([VirtualKey.Shift], _ => {
        bool[] seen = [];
        KeyPresser.WithControlDown(() => seen = [IsDown(VirtualKey.Control), IsDown(VirtualKey.Shift)]);

        seen.Should().Equal([true, false]);
        IsDown(VirtualKey.Control).Should().BeFalse();
    });

    [Fact]
    public async Task EachTestStartsWithEveryKeyUp() {
        await Gui.Run(() => LeaveDown(VirtualKey.Control, VirtualKey.Shift));

        var down = await Gui.Run(() => IsDown(VirtualKey.Control) || IsDown(VirtualKey.Shift));

        down.Should().BeFalse("Gui.Run sets every key up before a body");
    }
}
