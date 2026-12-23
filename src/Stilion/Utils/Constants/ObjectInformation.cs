namespace Oire.Stilion.Utils.Constants;

/// <summary>What <c>NtQueryObject</c> can say of a handle, from <c>winternl.h</c>.</summary>
internal static class ObjectInformation {
    /// <summary><c>ObjectBasicInformation</c> (<c>winternl.h</c>): what the handle may do, among others.</summary>
    public const int Basic = 0;

    /// <summary><c>ObjectTypeInformation</c> (<c>winternl.h</c>): the name of the kind of object it is.</summary>
    public const int Type = 2;

    /// <summary>That name for a file, a pipe or a console.</summary>
    public const string FileTypeName = "File";
}
