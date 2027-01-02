using System.Security;
using Oire.Stilion.Utils.Constants;
using Serilog;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Services.Associations;

/// <summary>
/// Says which files Windows opens in Stilion, and registers Stilion for a type or takes that away, for the user alone.
/// </summary>
/// <remarks>
/// <para>
/// Registering only adds Stilion to the programs Windows knows for the type. It opens the type from then on when there is
/// no other; otherwise Windows asks the user at the next such file. Nothing is ever made the default, and what the user
/// chose in Windows is read, never changed nor worked around.
/// </para>
/// <para>
/// Nothing is kept here: each reading is Windows' own state of that moment, and <see cref="Apply"/> looks again at the
/// user's choice before each change.
/// </para>
/// </remarks>
internal sealed class AssociationService {
    /// <summary>What Windows itself registers Stilion as, once the user picked <c>stilion.exe</c> in Open with.</summary>
    private const string OpenWithProgId = $@"Applications\{App.CommandName}.exe";

    /// <summary>Default apps in Windows' Settings, as Windows opens an address.</summary>
    private const string SettingsAddress = "ms-settings:defaultapps";

    /// <summary>The build of the first version of Windows 11, whose Settings have a page for each program there.</summary>
    private const int FirstWindows11Build = 22000;

    private readonly ILogger logger = Log.ForContext<AssociationService>();
    private readonly IAssociationRegistry registry;

    /// <param name="registry">What Windows knows.</param>
    /// <param name="installation">Who this copy is installed for (<see cref="InstalledCopy.Find()"/>).</param>
    public AssociationService(IAssociationRegistry registry, InstallationScope installation) {
        ArgumentNullException.ThrowIfNull(registry);

        this.registry = registry;
        CanChange = installation != InstallationScope.None;
    }

    /// <summary>The service of a check run, such as <c>--smoke</c>, which changes nothing.</summary>
    public static AssociationService ForCheckRun() => new(new WindowsAssociationRegistry(), InstallationScope.None);

    /// <summary>
    /// Whether this copy may change anything: only the installed one, since the ProgIDs are the installer's and open
    /// files in that one.
    /// </summary>
    public bool CanChange { get; }

    /// <summary>What Windows opens each of <paramref name="extensions"/> with now, in their order.</summary>
    public IReadOnlyList<FileAssociation> Read(IEnumerable<string> extensions) {
        ArgumentNullException.ThrowIfNull(extensions);

        // Once for all of them: there may be hundreds of programs with Capabilities.
        var capabilities = ReadOrNull(registry.ReadCapabilities) ?? new Dictionary<string, IReadOnlyList<string>>();
        var own = ReadOrNull(registry.ReadOwnList) ?? new Dictionary<string, string>();
        return [.. extensions.Select(extension => Read(extension, capabilities, own))];
    }

    /// <summary>The extensions Stilion is registered for that no kind has: those the user typed.</summary>
    public IReadOnlyList<string> ReadOtherExtensions() {
        var ofKinds = FileKindCatalog.GetKinds().SelectMany(static kind => kind.Extensions).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var own = ReadOrNull(registry.ReadOwnList)?.Keys ?? [];
        return [.. own.Where(extension => !ofKinds.Contains(extension)).Order(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// The address of Stilion's own page under Default apps in Windows' Settings, or of Default apps itself when that page
    /// isn't there, before Windows 11 and while Stilion is registered for nothing, or lacks one of
    /// <paramref name="extensions"/>: it lists only the types Stilion is registered for.
    /// </summary>
    /// <param name="extensions">The types the user wants to change there; none when they may want any.</param>
    public string GetSettingsAddress(IReadOnlyCollection<string> extensions) =>
        GetSettingsAddress(extensions, Environment.OSVersion.Version.Build);

    /// <inheritdoc cref="GetSettingsAddress(IReadOnlyCollection{String})"/>
    /// <param name="extensions">The types the user wants to change there; none when they may want any.</param>
    /// <param name="build">The build of Windows.</param>
    internal string GetSettingsAddress(IReadOnlyCollection<string> extensions, int build) =>
        build >= FirstWindows11Build
            && ReadOrNull(registry.ReadOwnList) is { Count: > 0 } own
            && extensions.All(extension => own.Keys.Contains(extension, StringComparer.OrdinalIgnoreCase))
            ? $"{SettingsAddress}?registeredAppUser={App.Name}"
            : SettingsAddress;

    /// <summary>
    /// Registers Stilion for the types <paramref name="added"/>, and takes that away for <paramref name="removed"/>, each
    /// on its own: what fails for one doesn't stop the others. File Explorer is told once, at the end.
    /// </summary>
    /// <remarks>
    /// A type the user chose another program for isn't registered, and one they chose Stilion for isn't taken away,
    /// since Stilion would go on opening it.
    /// </remarks>
    public AssociationChanges Apply(IEnumerable<string> added, IEnumerable<string> removed) {
        ArgumentNullException.ThrowIfNull(added);
        ArgumentNullException.ThrowIfNull(removed);

        List<(string Extension, bool IsAdded)> changes = [
            .. added.Select(static extension => (extension, true)),
            .. removed.Select(static extension => (extension, false)),
        ];
        if (!CanChange) {
            logger.Error("File associations: this copy isn't the installed one, so nothing is changed");
            return new AssociationChanges([], [], [.. changes.Select(static change => change.Extension)]);
        }

        var progIds = FileKindCatalog.GetKinds()
            .SelectMany(static kind => kind.Extensions, static (kind, extension) => (extension, kind.ProgId))
            .ToDictionary(static pair => pair.extension, static pair => pair.ProgId, StringComparer.OrdinalIgnoreCase);
        // TRANSLATORS: Also shown by Windows' settings, on Stilion's page of Default apps.
        var description = _("A light, fast, accessible code editor.");
        List<string> done = [];
        List<string> leftToWindows = [];
        List<string> failed = [];
        var isWritten = false;
        foreach (var (extension, isAdded) in changes) {
            try {
                var choice = registry.ReadUserChoice(extension);
                var isStilionChosen = choice is not null && IsStilion(choice);
                if (isAdded && isStilionChosen) {
                    // Stilion opens it already.
                    done.Add(extension);
                    continue;
                }

                // To add what another program opens, or to take away what Stilion opens, would change nothing.
                if (isAdded ? choice is not null : isStilionChosen) {
                    leftToWindows.Add(extension);
                    continue;
                }

                isWritten = true;
                if (isAdded) {
                    registry.Register(extension, progIds.GetValueOrDefault(extension, FileKindCatalog.OtherProgId), description);
                } else {
                    registry.Unregister(extension);
                }

                done.Add(extension);
            } catch (Exception error) when (IsRefusal(error)) {
                logger.Warning(error, "File associations: {Extension} couldn't be changed", extension);
                failed.Add(extension);
            }
        }

        if (isWritten) {
            registry.TellShell();
        }

        logger.Information(
            "File associations: {Done} changed, {LeftToWindows} left to Windows, {Failed} failed",
            done.Count,
            leftToWindows.Count,
            failed.Count
        );
        return new AssociationChanges(done, leftToWindows, failed);
    }

    private FileAssociation Read(
        string extension,
        IReadOnlyDictionary<string, IReadOnlyList<string>> capabilities,
        IReadOnlyDictionary<string, string> own
    ) {
        var isListed = own.ContainsKey(extension);
        try {
            var registered = registry.ReadRegistered(extension);
            var isRegistered = isListed || registered.Any(IsStilion);
            if (registry.ReadUserChoice(extension) is { } choice) {
                return IsStilion(choice)
                    ? new FileAssociation(extension, AssociationState.ChosenStilion, isRegistered, null)
                    : new FileAssociation(extension, AssociationState.ChosenOther, isRegistered, registry.ReadProgramName(choice));
            }

            // What opens the type now comes first, so that it's the one named.
            var current = registry.ReadCurrentDefault(extension);
            List<string> others = [
                .. new[] { current }.OfType<string>()
                    .Concat(registered)
                    .Concat(capabilities.GetValueOrDefault(extension, []))
                    .Where(static progId => !IsStilion(progId)),
            ];
            if (others.Count > 0) {
                var program = others.Select(registry.ReadProgramName).FirstOrDefault(static name => name is not null);
                return new FileAssociation(extension, AssociationState.OtherProgram, isRegistered, program);
            }

            var isOpened = isRegistered || (current is not null && IsStilion(current));
            return new FileAssociation(
                extension,
                isOpened ? AssociationState.StilionAlone : AssociationState.NoProgram,
                isRegistered,
                null
            );
        } catch (Exception error) when (IsRefusal(error)) {
            // Taken for another program's, never for free: a change looks at it again, and says so when it fails too.
            logger.Warning(error, "File associations: what opens {Extension} couldn't be read", extension);
            return new FileAssociation(extension, AssociationState.OtherProgram, isListed, null);
        }
    }

    private T? ReadOrNull<T>(Func<T> read) where T : class {
        try {
            return read();
        } catch (Exception error) when (IsRefusal(error)) {
            logger.Warning(error, "File associations: what programs registered couldn't be read");
            return null;
        }
    }

    private static bool IsStilion(string progId) =>
        progId.StartsWith(App.ProgIdPrefix, StringComparison.OrdinalIgnoreCase)
            || progId.Equals(OpenWithProgId, StringComparison.OrdinalIgnoreCase);

    private static bool IsRefusal(Exception error) => error is IOException or UnauthorizedAccessException or SecurityException;
}
