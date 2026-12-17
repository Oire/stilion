namespace Oire.Punctum.Services.Configuration;

/// <summary>When files save themselves, as VS Code's <c>files.autoSave</c>.</summary>
internal enum AutoSaveMode {
    /// <summary>Never; the default, since hot exit already keeps unsaved text.</summary>
    Off,

    /// <summary>A while after the last change (<see cref="FilesSettings.AutoSaveDelayMilliseconds"/>).</summary>
    AfterDelay,

    /// <summary>When the focus leaves the editor.</summary>
    OnFocusChange,
}
