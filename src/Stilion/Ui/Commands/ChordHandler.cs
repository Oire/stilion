using WxKit;
using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.Commands;

/// <summary>
/// Runs the commands whose shortcut is a chord of two keystrokes, such as Save All's "Ctrl+K S":
/// after the first keystroke, the status bar says the second is awaited, and so does the screen
/// reader, which reads no status bar by itself; the next key runs the chord's command, or says that
/// the chord is no command. Escape, as the second key, cancels it.
/// </summary>
/// <remarks>
/// <para>
/// A window gives it every key before the focused control does (<see cref="Window.CharHook"/>),
/// and lets a key it doesn't take go on. A modifier key pressed alone, such as Ctrl pressed again
/// for "Ctrl+K Ctrl+O", neither completes nor cancels a chord.
/// </para>
/// <para>Every member must be called on the GUI thread.</para>
/// </remarks>
internal sealed class ChordHandler {
    private readonly CommandCatalog catalog;
    private readonly Action<string> showMessage;
    private readonly IAnnouncer announcer;

    /// <summary>Waits for the chords of <paramref name="catalog"/>'s commands.</summary>
    /// <param name="catalog">The commands, which say what starts a chord.</param>
    /// <param name="showMessage">Puts a message in the status bar; an empty one clears it.</param>
    /// <param name="announcer">Says that a chord's second key is awaited, and when a chord is no command.</param>
    public ChordHandler(CommandCatalog catalog, Action<string> showMessage, IAnnouncer announcer) {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(showMessage);
        ArgumentNullException.ThrowIfNull(announcer);

        this.catalog = catalog;
        this.showMessage = showMessage;
        this.announcer = announcer;
    }

    /// <summary>The first keystroke of the chord awaiting its second, such as "Ctrl+K"; null when none is.</summary>
    public string? Pending { get; private set; }

    /// <summary>
    /// Takes the key <paramref name="key"/> pressed with <paramref name="modifiers"/>: the first
    /// keystroke of a chord, which then waits for its second, or the second, which runs its
    /// command, cancels the chord (Escape), or is no command, which is said.
    /// </summary>
    /// <returns>Whether the key was taken; one that wasn't goes on to the focused control.</returns>
    public bool HandleKey(KeyCode key, KeyModifiers modifiers) {
        if (KeystrokeOf(key, modifiers) is not { } keystroke) {
            return false;
        }

        if (Pending is not { } first) {
            if (!catalog.StartsChord(keystroke)) {
                return false;
            }

            Pending = keystroke;
            // TRANSLATORS: {0} is the first shortcut of two, such as Ctrl+K in Ctrl+K S.
            var waiting = _("{0} was pressed. Waiting for the second key.", KeyNames.Show(keystroke));
            showMessage(waiting);
            // Queued, not interrupting: the second key's own message cuts it short.
            announcer.Announce(waiting, AnnouncementPriority.Medium);
            return true;
        }

        Pending = null;
        showMessage(String.Empty);
        if (key == KeyCode.Escape && modifiers == KeyModifiers.None) {
            return true;
        }

        var chord = first + " " + keystroke;
        if (catalog.FindByShortcut(chord) is { } command) {
            catalog.Run(command.Id);
            return true;
        }

        // TRANSLATORS: {0} is two shortcuts pressed one after the other, such as Ctrl+K X.
        var message = _("{0} isn't a command.", KeyNames.Show(chord));
        showMessage(message);
        announcer.Announce(message, AnnouncementPriority.High);
        return true;
    }

    /// <summary>Forgets the chord awaiting its second key, if one is, and clears its message.</summary>
    public void Cancel() {
        if (Pending is null) {
            return;
        }

        Pending = null;
        showMessage(String.Empty);
    }

    /// <summary>
    /// The keystroke <paramref name="key"/> with <paramref name="modifiers"/> makes, written as
    /// <see cref="CommandCatalog.Normalize"/> writes it, such as "Ctrl+K" or "S"; null for a modifier
    /// key pressed alone, or no key.
    /// </summary>
    internal static string? KeystrokeOf(KeyCode key, KeyModifiers modifiers) {
        if (key is KeyCode.None or KeyCode.Shift or KeyCode.Control or KeyCode.Alt
            or KeyCode.WindowsLeft or KeyCode.WindowsRight or KeyCode.WindowsMenu) {
            return null;
        }

        var code = (int)key;
        var name = key switch {
            KeyCode.Space => "Space",
            KeyCode.Tab => "Tab",
            KeyCode.Return => "Enter",
            KeyCode.Escape => "Esc",
            >= KeyCode.F1 and <= KeyCode.F24 => "F" + (key - KeyCode.F1 + 1),
            // The keypad's arrows, with Num Lock off, are the arrows, as Windows' accelerators take them.
            KeyCode.NumpadLeft => "Left",
            KeyCode.NumpadRight => "Right",
            KeyCode.NumpadUp => "Up",
            KeyCode.NumpadDown => "Down",
            // Letters, digits and punctuation: wxWidgets gives a letter's key as its capital.
            _ when code is > ' ' and < 0x7F => ((char)code).ToString(),
            _ => key.ToString(),
        };

        List<string> parts = [];
        if (modifiers.HasFlag(KeyModifiers.Control)) {
            parts.Add("Ctrl");
        }

        if (modifiers.HasFlag(KeyModifiers.Alt)) {
            parts.Add("Alt");
        }

        if (modifiers.HasFlag(KeyModifiers.Shift)) {
            parts.Add("Shift");
        }

        parts.Add(name);
        return CommandCatalog.Normalize(String.Join('+', parts));
    }
}
