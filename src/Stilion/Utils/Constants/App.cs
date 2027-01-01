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

    /// <summary>
    /// The AppUserModelID Windows knows the installed app by, which its notifications belong to: the
    /// installer's Start menu shortcut (<see cref="ToastShortcutPath"/>) carries it.
    /// </summary>
    public const string AppUserModelId = $"{ManufacturerNameShort}.{Name}";

    /// <summary>
    /// What the ProgID of each kind of file begins with, under which Windows knows the kinds Stilion opens
    /// (<see cref="Services.Associations.FileKindCatalog"/>). It never changes, as the user's associations name it.
    /// </summary>
    public const string ProgIdPrefix = $"{ManufacturerNameShort}.{Name}.";

    /// <summary>
    /// Stilion's <c>Capabilities</c>, a key under <c>HKEY_CURRENT_USER</c> with the types the user had it registered for
    /// (<see cref="Services.Associations.WindowsAssociationRegistry"/>), which the uninstaller takes away. The user's
    /// <c>Software\RegisteredApplications</c> names it under <see cref="Name"/>.
    /// </summary>
    public const string CapabilitiesKey = $@"Software\{ManufacturerNameShort}\{Name}\Capabilities";

    /// <summary>
    /// The Start menu shortcut the installer makes, which Windows notifications need, relative to the Start
    /// menu's Programs folder.
    /// </summary>
    public const string ToastShortcutPath = $@"{ManufacturerNameShort}\{Name}.lnk";

    /// <summary>
    /// The list of versions updates are found in, a NetSparkle appcast; its signature is at the same address with
    /// <c>.signature</c> after it. Nothing is there before version 1.
    /// </summary>
    public const string AppcastUrl = "https://stilion.oire.dev/appcast.xml";

    /// <summary>
    /// The Ed25519 public key the appcast and the installers are signed with, base64 of 32 bytes: what the
    /// <c>.pub</c> file in the maintainer's <c>keys/</c> holds (docs/architecture/releasing.md). It never changes:
    /// installed copies take only what is signed with it.
    /// </summary>
    public const string UpdatePublicKey = "WB8BDFXCBt1C16KBg0dS9wEJzszl35nuKnyHSpeiJ2Q=";

    /// <summary>The installer's <c>AppId</c>, which Windows' list of installed apps knows Stilion by.</summary>
    public const string InstallerId = "{5090A553-DEF5-4B00-BD5F-7CF38FBB7D8F}";

    /// <summary>Tells the installer that Stilion started it, to update itself.</summary>
    public const string UpdateParameter = "/UPDATE";

    /// <summary>What Stilion holds while an installer it started waits for it to close.</summary>
    public const string UpdatingMutex = $"{ManufacturerNameShort}.{Name}.Updating";

    /// <summary>What the installer holds once it's ready to update Stilion.</summary>
    public const string InstallerMutex = $"{ManufacturerNameShort}.{Name}.Installer";
}
