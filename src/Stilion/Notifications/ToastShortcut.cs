using App = Oire.Stilion.Utils.Constants.App;

namespace Oire.Stilion.Notifications;

/// <summary>
/// The Start menu shortcut the installer makes, which carries <see cref="App.AppUserModelId"/>: Windows shows
/// an application's notifications only with one.
/// </summary>
/// <remarks>
/// wxWidgets makes the shortcut when the path it's given doesn't exist, pointing at the running program. So a
/// copy with none, such as one that was built and never installed, shows no Windows notifications rather than
/// leave a shortcut in the user's Start menu.
/// </remarks>
internal static class ToastShortcut {
    /// <summary>
    /// The shortcut's full path: in <paramref name="commonPrograms"/> when Stilion was installed for every
    /// user, or else in <paramref name="userPrograms"/>; null when it's in neither.
    /// </summary>
    /// <param name="commonPrograms">The Programs folder of every user's Start menu; empty when there's none.</param>
    /// <param name="userPrograms">The Programs folder of the user's own Start menu; empty when there's none.</param>
    /// <param name="exists">Whether a file exists.</param>
    internal static string? Find(string commonPrograms, string userPrograms, Func<string, bool> exists) {
        ArgumentNullException.ThrowIfNull(commonPrograms);
        ArgumentNullException.ThrowIfNull(userPrograms);
        ArgumentNullException.ThrowIfNull(exists);

        return new[] { commonPrograms, userPrograms }
            // A relative path would be taken from the Start menu's own folder, and made there.
            .Where(Path.IsPathFullyQualified)
            .Select(programs => Path.Combine(programs, App.ToastShortcutPath))
            .FirstOrDefault(exists);
    }

    /// <summary>The shortcut on this computer; null when Stilion isn't installed.</summary>
    public static string? Find() => Find(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms),
        Environment.GetFolderPath(Environment.SpecialFolder.Programs),
        File.Exists
    );
}
