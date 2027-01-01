using System.Runtime.InteropServices;

namespace Oire.Stilion.Ui;

/// <summary><c>TVHITTESTINFO</c> (<c>CommCtrl.h</c>): a point in a tree, and what the tree says is there.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct TreeHitTest {
    public int X;
    public int Y;
    public uint Flags;
    public nint Item;
}
