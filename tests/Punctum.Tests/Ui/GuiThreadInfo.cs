using System.Runtime.InteropServices;

namespace Oire.Punctum.Tests.Ui;

/// <summary><c>GUITHREADINFO</c> (<c>WinUser.h</c>): a thread's active, focus and menu windows, and its modes.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct GuiThreadInfo {
    public uint Size;
    public uint Flags;
    public nint Active;
    public nint Focus;
    public nint Capture;
    public nint MenuOwner;
    public nint MoveSize;
    public nint Caret;
    public int CaretLeft;
    public int CaretTop;
    public int CaretRight;
    public int CaretBottom;
}
