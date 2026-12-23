using System.Runtime.InteropServices;

namespace Oire.Stilion.Tests.Notifications;

/// <summary><c>PROPVARIANT</c> (<c>propidl.h</c>), 24 bytes, for a text of the type <c>VT_BSTR</c>.</summary>
[StructLayout(LayoutKind.Explicit, Size = 24)]
internal struct BstrVariant {
    [FieldOffset(0)]
    public ushort Type;

    [FieldOffset(8)]
    public nint Text;
}
