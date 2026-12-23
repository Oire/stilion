namespace Oire.Stilion.Ui.Dialogs;

/// <summary>How the user answered <see cref="SaveChangesDialog"/>.</summary>
internal enum SaveChangesAnswer {
    /// <summary>Save the changes, then go on.</summary>
    Save,

    /// <summary>Go on without saving: the changes are lost.</summary>
    DontSave,

    /// <summary>Don't go on: the document stays as it is. Escape answers this.</summary>
    Cancel,
}
