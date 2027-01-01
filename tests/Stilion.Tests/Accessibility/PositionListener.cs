using System.Runtime.InteropServices;
using Oire.Stilion.Utils.Constants;
using WxKit;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Tests.Accessibility;

/// <summary>
/// Asks a tree what JAWS asks it each time the user comes to an item, to say which one it is of how many: four questions
/// about each item beside it. It asks in context, as JAWS does, so the key waits for the answers, and counts them.
/// </summary>
/// <remarks>
/// Measured with JAWS in the foreground: a key kept the window for 0.1 to 0.16 seconds with 50 to 2,000 items side by side,
/// 0.32 with 5,000 and 1.6 with 20,000, which took it 100,000 messages. So a test holds the time by the number of questions,
/// which is the same on every computer. Create it and dispose of it on the GUI thread.
/// </remarks>
internal sealed class PositionListener: IDisposable {
    /// <summary>How many questions JAWS asks about each item.</summary>
    public const int QuestionsPerItem = 4;

    /// <summary><c>TVGN_NEXT</c> (<c>CommCtrl.h</c>): the next item beside one.</summary>
    private const int Next = 0x0001;

    /// <summary><c>TVGN_PREVIOUS</c> (<c>CommCtrl.h</c>): the item beside one, before it.</summary>
    private const int Previous = 0x0002;

    /// <summary><c>TVGN_PARENT</c> (<c>CommCtrl.h</c>): the item one is under.</summary>
    private const int Parent = 0x0003;

    /// <summary><c>TVGN_CHILD</c> (<c>CommCtrl.h</c>): the first item under one.</summary>
    private const int Child = 0x0004;

    /// <summary><c>TVGN_CARET</c> (<c>CommCtrl.h</c>): the selected item.</summary>
    private const int Selected = 0x0009;

    // Kept in a field so the delegate outlives the hook that calls it.
    private readonly WinEventProc callback;
    private readonly nint tree;
    private nint hook;

    /// <summary>Starts listening to <paramref name="tree"/>, a tree's window.</summary>
    /// <exception cref="InvalidOperationException">Not on the GUI thread, or the hook couldn't be set.</exception>
    public PositionListener(nint tree) {
        Application.VerifyAccess();
        this.tree = tree;
        callback = OnFocus;
        hook = NativeMethods.SetWinEventHook(
            WinEvent.ObjectFocus,
            WinEvent.ObjectFocus,
            NativeLibrary.GetMainProgramHandle(),
            Marshal.GetFunctionPointerForDelegate(callback),
            (uint)Environment.ProcessId,
            0,
            WinEvent.InContext
        );
        if (hook == 0) {
            throw new InvalidOperationException($"SetWinEventHook failed (error {Marshal.GetLastPInvokeError()}).");
        }
    }

    /// <summary>How many questions it asked about the items beside the last one the user came to.</summary>
    public int Questions { get; private set; }

    /// <summary>Forgets what it asked until now.</summary>
    public void Clear() => Questions = 0;

    /// <summary>Stops listening.</summary>
    public void Dispose() {
        if (hook != 0) {
            NativeMethods.UnhookWinEvent(hook);
            hook = 0;
        }

        GC.KeepAlive(callback);
    }

    private void OnFocus(
        nint eventHook,
        uint eventType,
        nint eventWindow,
        int objectId,
        int childId,
        uint threadId,
        uint time
    ) {
        if (eventWindow != tree || childId == 0) {
            return;
        }

        Questions = 0;
        var (previous, next) = Ask(InteropMethods.SendMessage(tree, TreeView.GetNextItem, Selected, 0));
        while (previous != 0) {
            previous = Ask(previous).Previous;
        }

        while (next != 0) {
            next = Ask(next).Next;
        }
    }

    private (nint Previous, nint Next) Ask(nint item) {
        Questions += QuestionsPerItem;
        InteropMethods.SendMessage(tree, TreeView.GetNextItem, Parent, item);
        InteropMethods.SendMessage(tree, TreeView.GetNextItem, Child, item);
        return (
            InteropMethods.SendMessage(tree, TreeView.GetNextItem, Previous, item),
            InteropMethods.SendMessage(tree, TreeView.GetNextItem, Next, item)
        );
    }
}
