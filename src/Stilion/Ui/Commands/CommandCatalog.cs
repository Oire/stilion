namespace Oire.Stilion.Ui.Commands;

/// <summary>
/// Every command of a window, each an <see cref="AppCommand"/>: the menus are built from it
/// (<see cref="MenuBuilder"/>), and the command palette lists it (<see cref="ListEnabled"/>). A command is added
/// only once it works.
/// </summary>
/// <remarks>
/// It refuses what the house rules forbid, so a command that breaks one fails every test that
/// builds the window: a label without a mnemonic, an id or a shortcut taken twice, Ctrl+Alt with a
/// letter (on layouts with AltGr, Ctrl+Alt is AltGr, and the shortcut would swallow a letter the
/// user types, as AltGr+O is ó in Polish), Ctrl+Alt with an arrow (some graphics drivers rotate the
/// screen with it, and NVDA and JAWS move through tables with it), F1, which is kept for Help, User
/// Manual (Phase 7), and Alt+1 to Alt+9, which are kept for the open documents on the Window menu
/// (<see cref="WindowMenu"/>).
/// A shortcut may be a chord of two keystrokes, such as "Ctrl+K S", which <see cref="ChordHandler"/>
/// waits for; a keystroke that starts a chord is no command's shortcut of its own. A command's extra
/// shortcuts (<see cref="AppCommand.ExtraShortcuts"/>) follow the same rules, and are single
/// keystrokes, which the window's accelerators take.
/// </remarks>
internal sealed class CommandCatalog {
    private const string ControlName = "Ctrl";
    private const string AltName = "Alt";
    private const string ShiftName = "Shift";

    /// <summary>The key kept for Help, User Manual.</summary>
    private const string HelpKey = "F1";

    /// <summary>The arrow keys, as <see cref="Normalize"/> writes them.</summary>
    private static readonly string[] ArrowKeys = ["LEFT", "RIGHT", "UP", "DOWN"];

    private readonly List<AppCommand> commands = [];
    private readonly Dictionary<CommandId, AppCommand> byId = [];
    private readonly Dictionary<string, AppCommand> byShortcut = new(StringComparer.Ordinal);
    private readonly HashSet<string> chordStarts = new(StringComparer.Ordinal);

    /// <summary>The commands chosen in the command palette since the window opened, the last one first.</summary>
    private readonly List<CommandId> recentlyUsed = [];

    /// <summary>The commands, in the order they were added.</summary>
    public IReadOnlyList<AppCommand> Commands => commands;

    /// <summary>Adds <paramref name="command"/>.</summary>
    /// <exception cref="ArgumentException">
    /// The command breaks a rule: its label has no mnemonic, its id or one of its shortcuts is taken,
    /// a shortcut is Ctrl+Alt with a letter or an arrow, F1, or Alt with a digit from 1 to 9, or an extra shortcut
    /// is a chord.
    /// </exception>
    public void Add(AppCommand command) {
        ArgumentNullException.ThrowIfNull(command);

        if (!HasMnemonic(command.Label)) {
            throw new ArgumentException(
                $"The label of {command.Id}, \"{command.Label}\", has no mnemonic: an ampersand before a letter.",
                nameof(command)
            );
        }

        if (byId.ContainsKey(command.Id)) {
            throw new ArgumentException($"The command {command.Id} is in the catalog already.", nameof(command));
        }

        List<string> shortcuts = [];
        if (command.Shortcut is not null) {
            shortcuts.Add(CheckNewShortcut(command, command.Shortcut, shortcuts));
        }

        foreach (var extra in command.ExtraShortcuts) {
            var shortcut = CheckNewShortcut(command, extra, shortcuts);
            if (shortcut.Contains(' ', StringComparison.Ordinal)) {
                throw new ArgumentException(
                    $"The extra shortcut {extra} of {command.Id} is a chord; only its main shortcut may be one.",
                    nameof(command)
                );
            }

            shortcuts.Add(shortcut);
        }

        commands.Add(command);
        byId.Add(command.Id, command);
        foreach (var shortcut in shortcuts) {
            byShortcut.Add(shortcut, command);
            if (shortcut.Split(' ') is [var first, _]) {
                chordStarts.Add(first);
            }
        }
    }

    /// <summary>
    /// <paramref name="shortcut"/> of <paramref name="command"/>, normalized, once checked against the
    /// house rules, the catalog's shortcuts, and <paramref name="earlier"/>, the command's own
    /// shortcuts checked before it.
    /// </summary>
    /// <exception cref="ArgumentException">The shortcut breaks a rule, or is taken.</exception>
    private string CheckNewShortcut(AppCommand command, string shortcut, List<string> earlier) {
        var normalized = Normalize(shortcut);
        CheckShortcut(command.Id, normalized);
        if (byShortcut.TryGetValue(normalized, out var other)) {
            throw new ArgumentException(
                $"The shortcut {shortcut} of {command.Id} is {other.Id}'s already.",
                nameof(command)
            );
        }

        if (earlier.Contains(normalized)) {
            throw new ArgumentException($"The shortcut {shortcut} of {command.Id} is given twice.", nameof(command));
        }

        CheckChord(command.Id, normalized);
        return normalized;
    }

    /// <summary>
    /// Whether <paramref name="keystroke"/>, such as "Ctrl+K", is the first keystroke of a chord: a
    /// shortcut of two keystrokes, such as Save All's "Ctrl+K S".
    /// </summary>
    public bool StartsChord(string keystroke) => chordStarts.Contains(Normalize(keystroke));

    /// <summary>
    /// The command whose shortcut is <paramref name="shortcut"/>, written any way
    /// <see cref="Normalize"/> takes, or null when no command has it.
    /// </summary>
    public AppCommand? FindByShortcut(string shortcut) => byShortcut.GetValueOrDefault(Normalize(shortcut));

    /// <summary>The command with <paramref name="id"/>, or null when the catalog has none.</summary>
    public AppCommand? Find(CommandId id) => byId.GetValueOrDefault(id);

    /// <summary>The command with <paramref name="id"/>, or null when the catalog has none.</summary>
    /// <param name="id">A menu item's id, which may be no command's.</param>
    public AppCommand? Find(int id) => Enum.IsDefined((CommandId)id) ? Find((CommandId)id) : null;

    /// <summary>
    /// The commands that can be done now: those chosen in the command palette (<see cref="NoteUsed"/>), the last one
    /// first, then the rest as the menus have them. Must be called on the GUI thread, with the focus where the command
    /// would run: some can be done only there.
    /// </summary>
    public IReadOnlyList<AppCommand> ListEnabled() => [
        .. commands.Where(static command => command.CanRun)
            .OrderBy(command => recentlyUsed.IndexOf(command.Id) is var index and >= 0 ? index : Int32.MaxValue)
            .ThenBy(static command => command.Menu)
            .ThenBy(static command => command.Group),
    ];

    /// <summary>
    /// Notes that the command with <paramref name="id"/> was chosen in the command palette, which lists it first from
    /// then on, for as long as the window is open. What a menu or a shortcut runs doesn't count: the user has a way to
    /// it already.
    /// </summary>
    public void NoteUsed(CommandId id) {
        recentlyUsed.Remove(id);
        recentlyUsed.Insert(0, id);
    }

    /// <summary>
    /// Runs the command with <paramref name="id"/> if it can be done now, and says whether it ran.
    /// One that can't be done does what it does when refused (<see cref="AppCommand.Refused"/>),
    /// such as saying why. Must be called on the GUI thread.
    /// </summary>
    public bool Run(CommandId id) {
        if (Find(id) is not { } command) {
            return false;
        }

        if (!command.CanRun) {
            command.Refused?.Invoke();
            return false;
        }

        command.Run();
        return true;
    }

    /// <summary>
    /// Whether <paramref name="label"/> has a mnemonic: an ampersand before a character other than
    /// another ampersand, which stands for itself.
    /// </summary>
    internal static bool HasMnemonic(string? label) {
        if (String.IsNullOrEmpty(label)) {
            return false;
        }

        for (var i = 0; i < label.Length - 1; i++) {
            if (label[i] != '&') {
                continue;
            }

            if (label[i + 1] != '&') {
                return !Char.IsWhiteSpace(label[i + 1]);
            }

            // "&&" is an ampersand shown as such.
            i++;
        }

        return false;
    }

    /// <summary>
    /// <paramref name="shortcut"/> written one way, so two ways of writing the same keys compare
    /// equal: each keystroke's modifiers in the order Ctrl, Alt, Shift, then its key in capitals,
    /// keystrokes (of a chord, such as "Ctrl+K S") apart by a space.
    /// </summary>
    /// <exception cref="ArgumentException">A keystroke has no key.</exception>
    internal static string Normalize(string shortcut) {
        ArgumentException.ThrowIfNullOrWhiteSpace(shortcut);

        return String.Join(' ', shortcut.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(NormalizeKeystroke));
    }

    private static string NormalizeKeystroke(string keystroke) {
        // "Ctrl++" is Ctrl and the plus key.
        var isPlusKey = keystroke.EndsWith("++", StringComparison.Ordinal) || keystroke == "+";
        var parts = (isPlusKey ? keystroke[..^1] : keystroke)
            .Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();
        if (isPlusKey) {
            parts.Add("+");
        }

        if (parts.Count == 0) {
            throw new ArgumentException($"The keystroke \"{keystroke}\" has no key.", nameof(keystroke));
        }

        var key = parts[^1].ToUpperInvariant();
        var modifiers = parts.Take(parts.Count - 1)
            .Select(modifier => modifier.ToUpperInvariant())
            .ToHashSet(StringComparer.Ordinal);
        List<string> written = [];
        if (modifiers.Contains("CTRL") || modifiers.Contains("CONTROL")) {
            written.Add(ControlName);
        }

        if (modifiers.Contains("ALT")) {
            written.Add(AltName);
        }

        if (modifiers.Contains("SHIFT")) {
            written.Add(ShiftName);
        }

        written.Add(key);
        return String.Join('+', written);
    }

    /// <summary>
    /// Refuses a chord of more than two keystrokes, a keystroke that is a command's shortcut and
    /// starts a chord too, which would leave the chord's second key never waited for, and a chord
    /// started by another command's shortcut, in a normalized shortcut.
    /// </summary>
    private void CheckChord(CommandId id, string shortcut) {
        var keystrokes = shortcut.Split(' ');
        if (keystrokes.Length > 2) {
            throw new ArgumentException(
                $"The shortcut {shortcut} of {id} has more than two keystrokes.",
                nameof(shortcut)
            );
        }

        if (keystrokes.Length == 2 && byShortcut.TryGetValue(keystrokes[0], out var taken)) {
            throw new ArgumentException(
                $"The shortcut {shortcut} of {id} starts with {taken.Id}'s shortcut.",
                nameof(shortcut)
            );
        }

        if (keystrokes.Length == 1 && chordStarts.Contains(shortcut)) {
            throw new ArgumentException(
                $"The shortcut {shortcut} of {id} starts a chord already.",
                nameof(shortcut)
            );
        }
    }

    /// <summary>
    /// Refuses Ctrl+Alt with a letter or an arrow, F1, and Alt+1 to Alt+9, in a normalized shortcut.
    /// </summary>
    private static void CheckShortcut(CommandId id, string shortcut) {
        foreach (var keystroke in shortcut.Split(' ')) {
            var parts = keystroke.Split('+');
            var key = parts[^1];
            var isCtrlAlt = parts.Contains(ControlName) && parts.Contains(AltName);
            if (isCtrlAlt && key is [var letter] && Char.IsLetter(letter)) {
                throw new ArgumentException(
                    $"The shortcut {shortcut} of {id} is Ctrl+Alt with a letter, which AltGr types on some layouts.",
                    nameof(shortcut)
                );
            }

            if (isCtrlAlt && ArrowKeys.Contains(key)) {
                throw new ArgumentException(
                    $"The shortcut {shortcut} of {id} is Ctrl+Alt with an arrow, which screen readers and drivers take.",
                    nameof(shortcut)
                );
            }

            if (keystroke == HelpKey) {
                throw new ArgumentException(
                    $"The shortcut {shortcut} of {id} is F1, which is kept for Help, User Manual.",
                    nameof(shortcut)
                );
            }

            if (parts is [AltName, [>= '1' and <= '9']]) {
                throw new ArgumentException(
                    $"The shortcut {shortcut} of {id} is kept for the open documents on the Window menu.",
                    nameof(shortcut)
                );
            }
        }
    }
}
