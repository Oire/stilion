namespace Oire.Punctum.Services.Configuration;

/// <summary>The order Ctrl+Tab and Ctrl+Shift+Tab go through the open tabs in.</summary>
internal enum CtrlTabOrder {
    /// <summary>The tab used last first, as VS Code does; the default.</summary>
    MostRecentlyUsed,

    /// <summary>The order the tabs stand in, left to right.</summary>
    TabOrder,
}
