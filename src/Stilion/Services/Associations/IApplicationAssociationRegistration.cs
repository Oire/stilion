using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using Oire.Stilion.Utils.Constants;

namespace Oire.Stilion.Services.Associations;

/// <summary>
/// The shell's <c>IApplicationAssociationRegistration</c> (<c>ShObjIdl_core.h</c>): which program opens a type of file.
/// </summary>
/// <remarks>
/// Since Windows 8 only <see cref="QueryCurrentDefault"/> works, by Microsoft's documentation. The source generator builds
/// the vtable in declaration order, so every method of the header is here in its exact place: the ones Stilion doesn't call
/// are placeholders named <c>Unused…</c>. The comment on each slot is its vtable index, counting <c>IUnknown</c>'s three.
/// </remarks>
[GeneratedComInterface(StringMarshalling = StringMarshalling.Utf16)]
[Guid(AssociationQuery.IidApplicationAssociationRegistration)]
internal partial interface IApplicationAssociationRegistration {
    /// <summary>
    /// Slot 3, <c>QueryCurrentDefault</c>: the ProgID Windows opens <paramref name="query"/> with, in memory that the
    /// marshaller frees; <see cref="HResult.NoAssociation"/> when there's none, or Windows would ask.
    /// </summary>
    [PreserveSig]
    int QueryCurrentDefault(string query, int queryType, int queryLevel, out string? association);

    /// <summary>Slot 4, <c>QueryAppIsDefault</c>.</summary>
    void UnusedQueryAppIsDefault();

    /// <summary>Slot 5, <c>QueryAppIsDefaultAll</c>.</summary>
    void UnusedQueryAppIsDefaultAll();

    /// <summary>Slot 6, <c>SetAppAsDefault</c>.</summary>
    void UnusedSetAppAsDefault();

    /// <summary>Slot 7, <c>SetAppAsDefaultAll</c>.</summary>
    void UnusedSetAppAsDefaultAll();

    /// <summary>Slot 8, <c>ClearUserAssociations</c>.</summary>
    void UnusedClearUserAssociations();
}
