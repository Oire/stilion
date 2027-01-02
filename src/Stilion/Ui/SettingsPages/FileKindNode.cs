using Oire.Stilion.Services.Associations;
using WxKit;

namespace Oire.Stilion.Ui.SettingsPages;

/// <summary>A kind of file in the <see cref="AssociationTree"/>, such as C#, a branch with its types under it.</summary>
internal sealed class FileKindNode {
    /// <summary>Creates the node of <paramref name="kind"/>, with no types yet.</summary>
    public FileKindNode(FileKind kind) {
        ArgumentNullException.ThrowIfNull(kind);

        Kind = kind;
    }

    /// <summary>The kind.</summary>
    public FileKind Kind { get; }

    /// <summary>Its types, in the order of the tree.</summary>
    public List<FileTypeNode> Types { get; } = [];

    /// <summary>What its box shows, which its types alone decide.</summary>
    public TreeCheckState State =>
        Types.TrueForAll(static type => type.IsChecked) ? TreeCheckState.Checked
            : Types.Exists(static type => type.IsChecked) ? TreeCheckState.Partly
            : TreeCheckState.Unchecked;

    /// <summary>Its item in the tree.</summary>
    public TreeItemId Item { get; set; }
}
