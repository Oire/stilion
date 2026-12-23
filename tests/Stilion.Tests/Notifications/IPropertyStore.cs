using System.Runtime.InteropServices;

namespace Oire.Stilion.Tests.Notifications;

/// <summary>
/// <c>IPropertyStore</c> (<c>propsys.h</c>), every method in the header's order; <see cref="InnoShortcut"/> calls the last
/// two alone.
/// </summary>
[ComImport]
[Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPropertyStore {
    void GetCount(out uint count);

    void GetAt(uint index, nint key);

    void GetValue(in PropertyKey key, nint value);

    void SetValue(in PropertyKey key, in BstrVariant value);

    void Commit();
}
