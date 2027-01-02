using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Security;
using Microsoft.Win32;
using Oire.Stilion.Utils.Constants;
using Serilog;
using InteropMethods = Oire.Stilion.Interop.NativeMethods;

namespace Oire.Stilion.Services.Associations;

/// <summary>Windows' own associations: the registry, and the shell for what opens a type and what a program is called.</summary>
/// <remarks>
/// <para>
/// Everything is written under <c>HKEY_CURRENT_USER</c>, also when Stilion is installed for everyone: Stilion's ProgID in
/// the type's <c>OpenWithProgids</c>, the type in Stilion's list (<see cref="App.CapabilitiesKey"/>), and the list's place in
/// <c>RegisteredApplications</c>. No default value is ever written, nor the user's choice (<c>UserChoice</c>).
/// </para>
/// <para>
/// The keys belong to other programs too. So a key that is there is opened, never made again, which would empty it; values of
/// Stilion's are deleted one by one; and a key goes only once nothing is left in it.
/// </para>
/// </remarks>
internal sealed class WindowsAssociationRegistry: IAssociationRegistry {
    private const string Classes = @"Software\Classes";
    private const string OpenWithProgIds = "OpenWithProgids";
    private const string RegisteredApplications = @"Software\RegisteredApplications";
    private const string FileAssociations = "FileAssociations";
    private const string Description = "ApplicationDescription";
    private const string OwnList = $@"{App.CapabilitiesKey}\{FileAssociations}";
    private const string FileExtensions = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts";
    private const string ProgId = "ProgId";
    private const string ApplicationsPrefix = @"Applications\";

    /// <summary>More characters than a program's name has.</summary>
    private const int NameLimit = 1024;

    /// <summary>Wraps the shell's object into an <see cref="IApplicationAssociationRegistration"/>.</summary>
    private static readonly StrategyBasedComWrappers ComWrappers = new();

    private readonly ILogger logger = Log.ForContext<WindowsAssociationRegistry>();
    private readonly RegistryKey user;
    private readonly RegistryKey machine;

    /// <summary>The computer's registry.</summary>
    public WindowsAssociationRegistry() : this(Registry.CurrentUser, Registry.LocalMachine) { }

    /// <summary>A registry whose two roots are <paramref name="user"/> and <paramref name="machine"/>: tests have keys of their own.</summary>
    internal WindowsAssociationRegistry(RegistryKey user, RegistryKey machine) {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentNullException.ThrowIfNull(machine);

        this.user = user;
        this.machine = machine;
    }

    /// <inheritdoc/>
    /// <remarks>
    /// Newer versions of Windows 11 keep the choice in <c>UserChoiceLatest</c>, often with the older <c>UserChoice</c>
    /// beside it, and where the two differ it's the newer one that holds.
    /// </remarks>
    public string? ReadUserChoice(string extension) {
        var key = $@"{FileExtensions}\{Checked(extension)}";
        return ReadText(user, $@"{key}\UserChoiceLatest\{ProgId}", ProgId) ?? ReadText(user, $@"{key}\UserChoice", ProgId);
    }

    /// <inheritdoc/>
    /// <remarks>Windows notes a type it's asked about in the user's <c>FileExts</c>, in a key with nothing in it.</remarks>
    public string? ReadCurrentDefault(string extension) {
        var result = QueryCurrentDefault(extension, out var progId);
        if (result >= 0) {
            return String.IsNullOrEmpty(progId) ? null : progId;
        }

        if (result != HResult.NoAssociation) {
            logger.Warning("File associations: Windows didn't say what opens {Extension} ({Result:X8})", extension, result);
        }

        return null;
    }

    /// <summary>
    /// Asks Windows what it opens <paramref name="extension"/> with (<see cref="ReadCurrentDefault"/>). Apart, since
    /// <see cref="ReadCurrentDefault"/> gives null both when nothing opens it and when Windows couldn't be asked.
    /// </summary>
    /// <returns>What the shell answered: <see cref="HResult.NoAssociation"/> when nothing opens it.</returns>
    internal static int QueryCurrentDefault(string extension, out string? progId) {
        Checked(extension);
        progId = null;
        Guid classId = new(AssociationQuery.ClsidApplicationAssociationRegistration);
        Guid interfaceId = new(AssociationQuery.IidApplicationAssociationRegistration);
        var result = InteropMethods.CoCreateInstance(
            in classId,
            0,
            ClassContext.InProcessServer,
            in interfaceId,
            out var pointer
        );
        if (result < 0) {
            return result;
        }

        IApplicationAssociationRegistration registration;
        try {
            // A wrapper of its own, so the final release touches no one else's.
            registration = (IApplicationAssociationRegistration)ComWrappers.GetOrCreateObjectForComInstance(
                pointer,
                CreateObjectFlags.UniqueInstance
            );
        } finally {
            Marshal.Release(pointer);
        }

        try {
            return registration.QueryCurrentDefault(
                extension,
                AssociationQuery.FileExtension,
                AssociationQuery.Effective,
                out progId
            );
        } finally {
            ((ComObject)(object)registration).FinalRelease();
        }
    }

    /// <summary>Takes away the empty key Windows made for <paramref name="extension"/> as it was asked about it; one with anything in it stays.</summary>
    internal void DeleteEmptyNote(string extension) => DeleteEmptyKeys(FileExtensions, Checked(extension));

    /// <inheritdoc/>
    public IReadOnlyList<string> ReadRegistered(string extension) {
        var key = $@"{Classes}\{Checked(extension)}";
        IEnumerable<string?> progIds = [
            ReadText(user, key, null),
            ReadText(machine, key, null),
            .. ReadValueNames(user, $@"{key}\{OpenWithProgIds}"),
            .. ReadValueNames(machine, $@"{key}\{OpenWithProgIds}"),
        ];
        return [.. progIds.OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).Where(IsThere)];
    }

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, IReadOnlyList<string>> ReadCapabilities() {
        Dictionary<string, List<string>> found = new(StringComparer.OrdinalIgnoreCase);
        foreach (var root in new[] { user, machine }) {
            foreach (var program in ReadValueNames(root, RegisteredApplications)) {
                try {
                    AddCapabilities(root, program, found);
                } catch (Exception error) when (
                    error is IOException or UnauthorizedAccessException or SecurityException or ArgumentException
                ) {
                    // Another program's mistake, such as a name longer than a key's may be, hides no other program.
                    logger.Debug(error, "File associations: the capabilities of {Program} couldn't be read", program);
                }
            }
        }

        return found.ToDictionary(
            static pair => pair.Key,
            static pair => (IReadOnlyList<string>)pair.Value,
            StringComparer.OrdinalIgnoreCase
        );
    }

    /// <inheritdoc/>
    public IReadOnlyDictionary<string, string> ReadOwnList() {
        Dictionary<string, string> list = new(StringComparer.OrdinalIgnoreCase);
        using var key = user.OpenSubKey(OwnList);
        foreach (var extension in key?.GetValueNames() ?? []) {
            if (IsExtension(extension) && key!.GetValue(extension) is string progId) {
                list[extension] = progId;
            }
        }

        return list;
    }

    /// <inheritdoc/>
    public string? ReadProgramName(string progId) {
        ArgumentException.ThrowIfNullOrEmpty(progId);

        // Windows knows what was picked in Open with by the executable, which isn't a ProgID to it.
        var isExecutable = progId.StartsWith(ApplicationsPrefix, StringComparison.OrdinalIgnoreCase);
        var text = new char[NameLimit];
        var length = (uint)text.Length;
        var result = NativeMethods.AssocQueryString(
            AssociationQuery.IgnoreUnknown | (isExecutable ? AssociationQuery.ByExecutableName : 0),
            AssociationQuery.FriendlyAppName,
            isExecutable ? progId[ApplicationsPrefix.Length..] : progId,
            null,
            text,
            ref length
        );
        if (result != HResult.Ok) {
            return null;
        }

        var end = Array.IndexOf(text, '\0');
        var name = new string(text, 0, end < 0 ? text.Length : end).Trim();
        return name.Length == 0 ? null : name;
    }

    /// <inheritdoc/>
    public void Register(string extension, string progId, string description) {
        Checked(extension);
        ArgumentException.ThrowIfNullOrEmpty(progId);
        ArgumentNullException.ThrowIfNull(description);
        if (!IsOwn(progId)) {
            throw new ArgumentException($"{progId} isn't a ProgID of Stilion's.", nameof(progId));
        }

        try {
            // The list comes first: whatever stops Stilion after it, the uninstaller and the page know of the type.
            using (var list = user.CreateSubKey(OwnList)) {
                list.SetValue(extension, progId);
            }

            using (var capabilities = user.CreateSubKey(App.CapabilitiesKey)) {
                capabilities.SetValue(Description, description);
            }

            using (var progIds = user.CreateSubKey($@"{Classes}\{extension}\{OpenWithProgIds}")) {
                // One it had from a version that took the type for another kind goes.
                foreach (var earlier in progIds.GetValueNames().Where(name => IsOwn(name) && !IsSame(name, progId))) {
                    progIds.DeleteValue(earlier, throwOnMissingValue: false);
                }

                progIds.SetValue(progId, String.Empty);
            }

            using var programs = user.CreateSubKey(RegisteredApplications);
            programs.SetValue(App.Name, App.CapabilitiesKey);
        } catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException) {
            try {
                Unregister(extension);
            } catch (Exception second) when (second is IOException or UnauthorizedAccessException or SecurityException) {
                logger.Warning(second, "File associations: what was written for {Extension} stays", extension);
            }

            throw;
        }
    }

    /// <inheritdoc/>
    public void Unregister(string extension) {
        var key = $@"{Classes}\{Checked(extension)}";
        // Opened to be written only when there's something to delete: another program's key may allow no more than reading.
        var own = ReadValueNames(user, $@"{key}\{OpenWithProgIds}").Where(IsOwn).ToList();
        if (own.Count > 0) {
            using var progIds = user.OpenSubKey($@"{key}\{OpenWithProgIds}", writable: true);
            own.ForEach(progId => progIds?.DeleteValue(progId, throwOnMissingValue: false));
        }

        // Also what is left of a registration that Windows refused half way.
        DeleteEmptyKeys(Classes, $@"{extension}\{OpenWithProgIds}");

        // Last, so that a type that couldn't be taken away stays listed.
        using (var list = user.OpenSubKey(OwnList, writable: true)) {
            list?.DeleteValue(extension, throwOnMissingValue: false);
            if (list is { ValueCount: > 0 }) {
                return;
            }
        }

        using (var programs = user.OpenSubKey(RegisteredApplications, writable: true)) {
            if (programs?.GetValue(App.Name) is string place && IsSame(place, App.CapabilitiesKey)) {
                programs.DeleteValue(App.Name, throwOnMissingValue: false);
            }
        }

        using (var capabilities = user.OpenSubKey(App.CapabilitiesKey, writable: true)) {
            capabilities?.DeleteValue(Description, throwOnMissingValue: false);
        }

        DeleteEmptyKeys("Software", OwnList["Software\\".Length..]);
    }

    /// <inheritdoc/>
    public void TellShell() => NativeMethods.SHChangeNotify(ShellChange.AssociationsChanged, ShellChange.ItemIdList, 0, 0);

    private static bool IsSame(string first, string second) => first.Equals(second, StringComparison.OrdinalIgnoreCase);

    private static bool IsOwn(string progId) => progId.StartsWith(App.ProgIdPrefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether a text is an extension with its dot, and so the name of one key, never of one below another.</summary>
    private static bool IsExtension(string text) => text.Length > 1 && text[0] == '.' && !text.Contains('\\');

    private static string Checked(string extension) {
        ArgumentException.ThrowIfNullOrEmpty(extension);
        return IsExtension(extension)
            ? extension
            : throw new ArgumentException($"{extension} isn't an extension with its dot.", nameof(extension));
    }

    private static string? ReadText(RegistryKey root, string path, string? name) {
        using var key = root.OpenSubKey(path);
        return key?.GetValue(name) is string { Length: > 0 } text ? text : null;
    }

    private static string[] ReadValueNames(RegistryKey root, string path) {
        using var key = root.OpenSubKey(path);
        return [.. key?.GetValueNames().Where(static name => name.Length > 0) ?? []];
    }

    /// <summary>Whether a ProgID exists: Windows ignores one that doesn't.</summary>
    private bool IsThere(string progId) {
        // No key's name is longer, and the registry would refuse even to look.
        const int nameLimit = 255;
        if (progId.Split('\\').Any(static part => part.Length is 0 or > nameLimit)) {
            return false;
        }

        using var ofUser = user.OpenSubKey($@"{Classes}\{progId}");
        using var ofMachine = machine.OpenSubKey($@"{Classes}\{progId}");
        return ofUser is not null || ofMachine is not null;
    }

    private void AddCapabilities(RegistryKey root, string program, Dictionary<string, List<string>> found) {
        var place = ReadText(root, RegisteredApplications, program);
        if (String.IsNullOrWhiteSpace(place) || IsSame(place, App.CapabilitiesKey)) {
            return;
        }

        using var associations = root.OpenSubKey($@"{place}\{FileAssociations}");
        foreach (var extension in associations?.GetValueNames() ?? []) {
            if (associations!.GetValue(extension) is not string { Length: > 0 } progId || !IsThere(progId)) {
                continue;
            }

            if (!found.TryGetValue(extension, out var progIds)) {
                found[extension] = progIds = [];
            }

            if (!progIds.Contains(progId, StringComparer.OrdinalIgnoreCase)) {
                progIds.Add(progId);
            }
        }
    }

    /// <summary>
    /// Deletes the key at <paramref name="path"/> below <paramref name="parent"/> when nothing is in it, then each key
    /// above it, up to <paramref name="parent"/> itself, which stays.
    /// </summary>
    private void DeleteEmptyKeys(string parent, string path) {
        try {
            while (path.Length > 0) {
                bool isThere;
                using (var key = user.OpenSubKey($@"{parent}\{path}")) {
                    if (key is { ValueCount: > 0 } or { SubKeyCount: > 0 }) {
                        return;
                    }

                    isThere = key is not null;
                }

                if (isThere) {
                    user.DeleteSubKey($@"{parent}\{path}", throwOnMissingSubKey: false);
                }

                path = path[..Math.Max(path.LastIndexOf('\\'), 0)];
            }
        } catch (Exception error) when (
            error is IOException or UnauthorizedAccessException or SecurityException or InvalidOperationException
        ) {
            // An empty key changes nothing, and what was asked is done. One that got a key meanwhile isn't empty anymore.
            logger.Warning(error, "File associations: an empty key stays, {Key}", $@"{parent}\{path}");
        }
    }
}
