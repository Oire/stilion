namespace Oire.Stilion.Utils.Constants;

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
    public const string Name = "Stilion";
    public const string ManufacturerNameShort = "Oire";

    /// <summary>
    /// The product name in lower case: the executable and its command, and what the names of the log and
    /// temporary files begin with. The same as the project's <c>AssemblyName</c>.
    /// </summary>
    public const string CommandName = "stilion";

    /// <summary>
    /// The name the running copy of the app claims (<c>WxKit.SingleInstance</c>): a copy started while
    /// it runs hands it the command line and exits, so one process keeps the session and the backups.
    /// WxKit adds the user's name to it, so each user has a running copy of their own.
    /// </summary>
    public const string InstanceName = $"{ManufacturerNameShort}.{Name}";
}
