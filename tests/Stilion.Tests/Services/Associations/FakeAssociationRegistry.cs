using Oire.Stilion.Services;
using Oire.Stilion.Services.Associations;
using Oire.Stilion.Utils.Constants;

namespace Oire.Stilion.Tests.Services.Associations;

/// <summary>
/// An <see cref="IAssociationRegistry"/> that holds associations of the test's own, never the user's. A test says what
/// Windows has in the public collections, and reads there what Stilion changed.
/// </summary>
internal sealed class FakeAssociationRegistry: IAssociationRegistry {
    /// <summary>The service of an installed copy over a registry with nothing in it, for a window whose associations don't matter.</summary>
    public static AssociationService CreateService() => new(new FakeAssociationRegistry(), InstallationScope.User);

    /// <summary>The ProgID the user chose for each extension.</summary>
    public Dictionary<string, string> Choices { get; } = [];

    /// <summary>The ProgIDs registered for each extension, Stilion's too.</summary>
    public Dictionary<string, List<string>> Registered { get; } = [];

    /// <summary>The ProgIDs other programs' capabilities name for each extension.</summary>
    public Dictionary<string, IReadOnlyList<string>> Capabilities { get; } = [];

    /// <summary>Stilion's own list.</summary>
    public Dictionary<string, string> OwnList { get; } = [];

    /// <summary>What each ProgID's program is called.</summary>
    public Dictionary<string, string> Names { get; } = [];

    /// <summary>What Windows says it opens an extension with; the only one registered when there's nothing here.</summary>
    public Dictionary<string, string> Defaults { get; } = [];

    /// <summary>The extensions whose registrations can't be changed.</summary>
    public HashSet<string> Unwritable { get; } = [];

    /// <summary>The extensions nothing can be read of.</summary>
    public HashSet<string> Unreadable { get; } = [];

    /// <summary>What was written, in order.</summary>
    public List<string> Writes { get; } = [];

    /// <summary>The description Stilion gave itself last.</summary>
    public string? Description { get; private set; }

    public string? ReadUserChoice(string extension) =>
        Unreadable.Contains(extension) ? throw new UnauthorizedAccessException("Denied.") : Choices.GetValueOrDefault(extension);

    public string? ReadCurrentDefault(string extension) =>
        ReadUserChoice(extension)
            ?? Defaults.GetValueOrDefault(extension)
            ?? (Registered.GetValueOrDefault(extension) is [var single] ? single : null);

    public IReadOnlyList<string> ReadRegistered(string extension) =>
        Unreadable.Contains(extension) ? throw new IOException("Broken.") : Registered.GetValueOrDefault(extension, []);

    public IReadOnlyDictionary<string, IReadOnlyList<string>> ReadCapabilities() => Capabilities;

    public IReadOnlyDictionary<string, string> ReadOwnList() => OwnList;

    public string? ReadProgramName(string progId) => Names.GetValueOrDefault(progId);

    public void Register(string extension, string progId, string description) {
        ThrowIfUnwritable(extension);
        Writes.Add($"+{extension} {progId[App.ProgIdPrefix.Length..]}");
        Description = description;
        OwnList[extension] = progId;
        if (!Registered.TryGetValue(extension, out var progIds)) {
            Registered[extension] = progIds = [];
        }

        progIds.Add(progId);
    }

    public void Unregister(string extension) {
        ThrowIfUnwritable(extension);
        Writes.Add($"-{extension}");
        OwnList.Remove(extension);
        Registered.GetValueOrDefault(extension)?.RemoveAll(static progId => progId.StartsWith(App.ProgIdPrefix, StringComparison.Ordinal));
    }

    public void TellShell() => Writes.Add("told");

    private void ThrowIfUnwritable(string extension) {
        if (Unwritable.Contains(extension)) {
            throw new UnauthorizedAccessException("Denied.");
        }
    }
}
