namespace Oire.Punctum.Utils.Constants;

/// <summary>
/// Application-wide identity constants.
/// </summary>
/// <remarks>
/// Named <c>App</c> rather than <c>Application</c> on purpose: an <c>Application</c> here would
/// shadow <see cref="WxKit.Application"/> in every file that imports this namespace.
/// </remarks>
internal static class App {
    /// <summary>
    /// Product name. Titles the main window, and will drive the data folder and the gettext domain.
    /// </summary>
    public const string Name = "Punctum";
    public const string ManufacturerNameShort = "Oire";
}
