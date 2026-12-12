namespace Oire.Punctum.Tests.Accessibility;

/// <summary>What MSAA reports of one object of a window, as <see cref="MsaaReader"/> read it.</summary>
/// <param name="Role">Its role, a <c>ROLE_SYSTEM_*</c> value (<c>oleacc.h</c>).</param>
/// <param name="Name">Its name, or null when it has none.</param>
/// <param name="Value">Its value, an edit control's text, or null when it has none.</param>
internal sealed record MsaaObject(int Role, string? Name, string? Value);
