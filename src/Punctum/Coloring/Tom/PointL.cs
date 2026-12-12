using System.Runtime.InteropServices;

namespace Oire.Punctum.Coloring.Tom;

/// <summary>
/// Win32's <c>POINTL</c> (<c>windef.h</c>): a point in client coordinates, which a RichEdit
/// control's <c>EM_CHARFROMPOS</c> takes a pointer to.
/// </summary>
/// <param name="X">The distance from the left edge, in pixels.</param>
/// <param name="Y">The distance from the top edge, in pixels.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct PointL(int X, int Y);
