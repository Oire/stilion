namespace Oire.Punctum.Utils.Constants;

/// <summary>
/// The IDs of MSAA's Dynamic Annotation (<c>IAccPropServices</c>), from <c>oleacc.h</c>, which names
/// a window's MSAA object without replacing it.
/// </summary>
internal static class ActiveAccessibility {
    /// <summary><c>CLSID_AccPropServices</c> (<c>oleacc.h</c>): the object that annotates windows.</summary>
    public const string ClsidAccPropServices = "B5F8350B-0548-48B1-A6EE-88BD00B4A5E7";

    /// <summary><c>IID_IAccPropServices</c> (<c>oleacc.h</c>).</summary>
    public const string IidAccPropServices = "6E26E776-04F0-495D-80E4-3330352E3169";

    /// <summary>
    /// <c>PROPID_ACC_NAME</c> (<c>oleacc.h</c>): the property an annotation sets in place of the
    /// object's own <c>accName</c>.
    /// </summary>
    public const string PropIdAccName = "608D3DF8-8128-4AA7-A428-F55E49267291";

    /// <summary><c>CHILDID_SELF</c> (<c>oleacc.h</c>): the object itself, not one of its children.</summary>
    public const int ChildIdSelf = 0;
}
