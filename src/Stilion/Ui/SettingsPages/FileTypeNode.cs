using Oire.Stilion.Services.Associations;
using WxKit;

namespace Oire.Stilion.Ui.SettingsPages;

/// <summary>A type of file in the <see cref="AssociationTree"/>, such as <c>.cs</c>, under its kind.</summary>
internal sealed class FileTypeNode {
    /// <summary>Creates the node of <paramref name="association"/>, its box as Windows has it.</summary>
    public FileTypeNode(FileKindNode kind, FileAssociation association) {
        ArgumentNullException.ThrowIfNull(kind);
        ArgumentNullException.ThrowIfNull(association);

        Kind = kind;
        Association = association;
        IsChecked = association.IsChecked;
    }

    /// <summary>The kind it's under.</summary>
    public FileKindNode Kind { get; }

    /// <summary>What Windows opens it with, as it was last read.</summary>
    public FileAssociation Association { get; set; }

    /// <summary>Whether its box is checked.</summary>
    public bool IsChecked { get; set; }

    /// <summary>Whether the user changed its box, and that isn't applied yet.</summary>
    public bool IsChanged => IsChecked != Association.IsChecked;

    /// <summary>Its item in the tree.</summary>
    public TreeItemId Item { get; set; }
}
