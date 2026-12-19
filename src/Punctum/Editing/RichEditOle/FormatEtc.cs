using System.Runtime.InteropServices;
using Oire.Punctum.Utils.Constants;

namespace Oire.Punctum.Editing.RichEditOle;

/// <summary>
/// <c>FORMATETC</c> (<c>objidl.h</c>): a format a data object may hold data in, asked of it with
/// <see cref="IDataObject.QueryGetData"/>.
/// </summary>
/// <param name="Format">The clipboard format, a <c>CF_*</c> value such as <see cref="ClipboardFormat.UnicodeText"/>.</param>
/// <param name="TargetDevice">The device the data is for (<c>DVTARGETDEVICE*</c>); 0 for none.</param>
/// <param name="Aspect">The view of the data, such as <see cref="DataTransfer.DvAspectContent"/>.</param>
/// <param name="Index">Which piece of data across page boundaries; -1 for all of it.</param>
/// <param name="Medium">The storage medium, such as <see cref="DataTransfer.TymedHGlobal"/>.</param>
[StructLayout(LayoutKind.Sequential)]
internal readonly record struct FormatEtc(ushort Format, nint TargetDevice, int Aspect, int Index, int Medium);
