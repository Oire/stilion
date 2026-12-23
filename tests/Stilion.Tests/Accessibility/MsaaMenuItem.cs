namespace Oire.Stilion.Tests.Accessibility;

/// <summary>What MSAA reports of one item of a menu, as <see cref="MsaaReader.ReadMenuItems"/> read it.</summary>
/// <param name="Role">Its role, a <c>ROLE_SYSTEM_*</c> value (<c>oleacc.h</c>), such as <see cref="MsaaReader.RoleMenuItem"/>.</param>
/// <param name="Name">Its name, the item's text without its mnemonic's ampersand, or null when it has none.</param>
/// <param name="KeyboardShortcut">Its mnemonic, as MSAA reports it, or null when it has none.</param>
/// <param name="State">Its state, <c>STATE_SYSTEM_*</c> flags (<c>oleacc.h</c>).</param>
internal sealed record MsaaMenuItem(int Role, string? Name, string? KeyboardShortcut, int State) {
    /// <summary><c>STATE_SYSTEM_UNAVAILABLE</c> (<c>oleacc.h</c>): the item is disabled.</summary>
    public const int StateUnavailable = 0x1;

    /// <summary>Whether the item is enabled: its state hasn't <see cref="StateUnavailable"/>.</summary>
    public bool IsEnabled => (State & StateUnavailable) == 0;
}
