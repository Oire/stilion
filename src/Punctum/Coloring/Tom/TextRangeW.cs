using System.Runtime.InteropServices;

namespace Oire.Punctum.Coloring.Tom;

/// <summary>
/// Win32's <c>TEXTRANGEW</c> (<c>richedit.h</c>): the range of characters a RichEdit control's
/// <c>EM_GETTEXTRANGE</c> copies, and the buffer it copies them to.
/// </summary>
/// <param name="Min">The first character's position: <c>chrg.cpMin</c>.</param>
/// <param name="Max">The position just after the last character: <c>chrg.cpMax</c>.</param>
/// <param name="Text">
/// The buffer, room for the characters and a terminating null: <c>lpstrText</c>.
/// </param>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct TextRangeW(int Min, int Max, nint Text);
