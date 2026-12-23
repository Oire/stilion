using System.Runtime.InteropServices;

namespace Oire.Stilion.Coloring.Tom;

/// <summary>
/// Win32's <c>RECTL</c> (<c>windef.h</c>), laid out as <c>RECT</c>: a rectangle in client
/// coordinates, which a RichEdit control's <c>EM_GETRECT</c> writes its formatting rectangle to.
/// </summary>
/// <param name="Left">The left edge, in pixels.</param>
/// <param name="Top">The top edge, in pixels.</param>
/// <param name="Right">The right edge, in pixels, just outside the rectangle.</param>
/// <param name="Bottom">The bottom edge, in pixels, just outside the rectangle.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct RectL(int Left, int Top, int Right, int Bottom);
