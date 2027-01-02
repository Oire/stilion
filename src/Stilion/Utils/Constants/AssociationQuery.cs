namespace Oire.Stilion.Utils.Constants;

/// <summary>What Stilion asks Windows of the programs that open files, from <c>ShObjIdl_core.h</c> and <c>Shlwapi.h</c>.</summary>
internal static class AssociationQuery {
    /// <summary><c>CLSID_ApplicationAssociationRegistration</c> (<c>ShObjIdl_core.h</c>).</summary>
    public const string ClsidApplicationAssociationRegistration = "591209C7-767B-42B2-9FBA-44EE4615F2C7";

    /// <summary><c>IID_IApplicationAssociationRegistration</c> (<c>ShObjIdl_core.h</c>).</summary>
    public const string IidApplicationAssociationRegistration = "4E530B0A-E611-4C77-A3AC-9031D022281B";

    /// <summary><c>AT_FILEEXTENSION</c> (<c>ShObjIdl_core.h</c>, <c>ASSOCIATIONTYPE</c>): the query is an extension, with its dot.</summary>
    public const int FileExtension = 0;

    /// <summary><c>AL_EFFECTIVE</c> (<c>ShObjIdl_core.h</c>, <c>ASSOCIATIONLEVEL</c>): what holds for the user, whoever set it.</summary>
    public const int Effective = 1;

    /// <summary><c>ASSOCF_INIT_BYEXENAME</c> (<c>Shlwapi.h</c>): the name is an executable's, under <c>Applications</c>, not a ProgID.</summary>
    public const uint ByExecutableName = 0x2;

    /// <summary>
    /// <c>ASSOCF_INIT_IGNOREUNKNOWN</c> (<c>Shlwapi.h</c>): fail for what Windows doesn't know, rather than answer for its
    /// own question which program to use.
    /// </summary>
    public const uint IgnoreUnknown = 0x400;

    /// <summary><c>ASSOCSTR_FRIENDLYAPPNAME</c> (<c>Shlwapi.h</c>): the program's name, as Windows shows it.</summary>
    public const int FriendlyAppName = 4;
}
