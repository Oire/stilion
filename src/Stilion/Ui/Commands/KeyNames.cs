using static Oire.Stilion.Utils.Translation;

namespace Oire.Stilion.Ui.Commands;

/// <summary>
/// The names of keys as the interface language has them on its keyboards, such as "Strg" for Ctrl in German and
/// "Maj" for Shift in French, for every shortcut the user sees or hears: menus, sentences, chord messages. In the
/// code a shortcut is always written in English, as <see cref="CommandCatalog.Normalize"/> writes it.
/// </summary>
/// <remarks>
/// The names and their context, "keyboard key", are wxWidgets' own: it makes an item's accelerator of the text
/// after the tab, taking each key by its English name or by what the catalogs give for that name in that context,
/// Stilion's first. So what the menu shows is what wxWidgets reads, and one of these under another name or in
/// another context would leave the shortcut dead in the languages that translate it.
/// </remarks>
internal static class KeyNames {
    /// <summary>
    /// <paramref name="shortcut"/>, such as "Ctrl+Shift+N" or a chord such as "Ctrl+K Right", with its keys in the
    /// interface language; a letter, a digit, a sign and a function key stay as they are.
    /// </summary>
    public static string Show(string shortcut) {
        ArgumentException.ThrowIfNullOrWhiteSpace(shortcut);

        return String.Join(' ', shortcut.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(ShowKeystroke));
    }

    private static string ShowKeystroke(string keystroke) {
        // "Ctrl++" is Ctrl and the plus key.
        var end = keystroke.LastIndexOf('+', keystroke.Length - 1);
        if (end == keystroke.Length - 1) {
            end--;
        }

        return end <= 0
            ? NameOf(keystroke)
            : String.Join('+', keystroke[..end].Split('+').Select(NameOf)) + "+" + NameOf(keystroke[(end + 1)..]);
    }

    private static string NameOf(string key) => key.ToUpperInvariant() switch {
        // TRANSLATORS: Here and below: a key, as it is printed on this language's usual keyboard, in menus and in
        // sentences, such as Strg+N in German. Leave the English where the keyboards have it.
        "CTRL" => _p("keyboard key", "Ctrl"),
        "ALT" => _p("keyboard key", "Alt"),
        "SHIFT" => _p("keyboard key", "Shift"),
        "DELETE" => _p("keyboard key", "Delete"),
        "INSERT" => _p("keyboard key", "Insert"),
        "BACK" or "BACKSPACE" => _p("keyboard key", "Backspace"),
        "ENTER" => _p("keyboard key", "Enter"),
        "ESC" => _p("keyboard key", "Esc"),
        "SPACE" => _p("keyboard key", "Space"),
        "TAB" => _p("keyboard key", "Tab"),
        "HOME" => _p("keyboard key", "Home"),
        "END" => _p("keyboard key", "End"),
        "PAGEUP" => _p("keyboard key", "Page Up"),
        "PAGEDOWN" => _p("keyboard key", "Page Down"),
        // TRANSLATORS: The left arrow key.
        "LEFT" => _p("keyboard key", "Left"),
        // TRANSLATORS: The right arrow key.
        "RIGHT" => _p("keyboard key", "Right"),
        // TRANSLATORS: The up arrow key.
        "UP" => _p("keyboard key", "Up"),
        // TRANSLATORS: The down arrow key.
        "DOWN" => _p("keyboard key", "Down"),
        _ => key,
    };
}
