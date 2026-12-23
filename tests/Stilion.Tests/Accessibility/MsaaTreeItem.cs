namespace Oire.Stilion.Tests.Accessibility;

/// <summary>What MSAA reports of one item of a tree view, as <see cref="MsaaReader"/> read it.</summary>
/// <param name="Role">Its role, a <c>ROLE_SYSTEM_*</c> value (<c>oleacc.h</c>).</param>
/// <param name="Name">Its name, the item's text, or null when it has none.</param>
/// <param name="Value">Its value, a tree item's level, or null when it has none.</param>
/// <param name="State">Its state, <c>STATE_SYSTEM_*</c> flags (<c>oleacc.h</c>), such as expanded or collapsed.</param>
internal sealed record MsaaTreeItem(int Role, string? Name, string? Value, int State);
