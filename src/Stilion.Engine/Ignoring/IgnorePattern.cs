namespace Oire.Stilion.Engine.Ignoring;

/// <summary>
/// One line of a <c>.gitignore</c> file, or one exclude setting, read as git reads it
/// (<see href="https://git-scm.com/docs/gitignore"/>): what it matches, whether it re-includes what
/// it matches (<c>!</c>), whether it matches folders only (a trailing <c>/</c>), and whether it
/// matches a name at any depth (no <c>/</c> but a trailing one) or a path relative to the folder of
/// its file (a <c>/</c> at the start or in the middle).
/// </summary>
/// <remarks>
/// Matching follows git's own <c>wildmatch</c>: <c>*</c> matches anything but a <c>/</c>, <c>?</c>
/// one character but a <c>/</c>, <c>[a-z]</c> one of a set (<c>[!...]</c> or <c>[^...]</c> one
/// outside it, with POSIX classes such as <c>[:digit:]</c>), and a backslash makes the next
/// character stand for itself. A <c>**</c> between slashes, or at the start before one, or at the
/// end after one, matches any number of folders, none included; any other run of stars is one star.
/// </remarks>
public sealed class IgnorePattern {
    private const int Match = 0;
    private const int NoMatch = 1;
    private const int AbortAll = -1;
    private const int AbortToStarStar = -2;

    /// <summary>Creates a pattern already split from its line (<see cref="GitIgnoreParser.ParseLine"/>).</summary>
    /// <param name="glob">
    /// What the pattern matches, without its <c>!</c>, its trailing <c>/</c> or its leading <c>/</c>.
    /// </param>
    /// <param name="isNegated">Whether it re-includes what it matches.</param>
    /// <param name="isFolderOnly">Whether it matches folders only.</param>
    /// <param name="matchesNameAtAnyDepth">
    /// Whether it matches the last part of a path at any depth, rather than the whole path relative to
    /// the folder of its file.
    /// </param>
    internal IgnorePattern(string glob, bool isNegated, bool isFolderOnly, bool matchesNameAtAnyDepth) {
        ArgumentException.ThrowIfNullOrEmpty(glob);

        Glob = glob;
        IsNegated = isNegated;
        IsFolderOnly = isFolderOnly;
        MatchesNameAtAnyDepth = matchesNameAtAnyDepth;
    }

    /// <summary>
    /// What the pattern matches, without its <c>!</c>, its trailing <c>/</c> or its leading <c>/</c>;
    /// backslashes still escape what follows them.
    /// </summary>
    public string Glob { get; }

    /// <summary>Whether the pattern re-includes what it matches: it began with <c>!</c>.</summary>
    public bool IsNegated { get; }

    /// <summary>Whether the pattern matches folders only: it ended with <c>/</c>.</summary>
    public bool IsFolderOnly { get; }

    /// <summary>
    /// Whether the pattern matches the last part of a path at any depth below the folder of its file:
    /// it had no <c>/</c> but a trailing one. Otherwise it matches the whole path relative to that folder.
    /// </summary>
    public bool MatchesNameAtAnyDepth { get; }

    /// <summary>
    /// Whether the pattern matches <paramref name="relativePath"/>, a path relative to the folder of
    /// the pattern's file, its parts apart by <c>/</c>, such as <c>src/main.cs</c>.
    /// </summary>
    /// <param name="relativePath">The path, relative to the pattern's folder, with <c>/</c> between its parts.</param>
    /// <param name="isFolder">Whether the path names a folder (or a link to one).</param>
    /// <param name="ignoreCase">Whether letter case is ignored, as git does where <c>core.ignoreCase</c> is set.</param>
    public bool Matches(string relativePath, bool isFolder, bool ignoreCase) {
        ArgumentException.ThrowIfNullOrEmpty(relativePath);

        if (IsFolderOnly && !isFolder) {
            return false;
        }

        if (MatchesNameAtAnyDepth) {
            var name = relativePath[(relativePath.LastIndexOf('/') + 1)..];
            return WildMatch(Glob, name, pathName: false, ignoreCase);
        }

        return WildMatch(Glob, relativePath, pathName: true, ignoreCase);
    }

    /// <summary>
    /// Whether <paramref name="glob"/> matches the whole of <paramref name="text"/>, as git's
    /// <c>wildmatch</c> decides; with <paramref name="pathName"/>, wildcards never match a <c>/</c>
    /// and <c>**</c> matches across folders (git's <c>WM_PATHNAME</c>).
    /// </summary>
    internal static bool WildMatch(string glob, string text, bool pathName, bool ignoreCase) {
        ArgumentNullException.ThrowIfNull(glob);
        ArgumentNullException.ThrowIfNull(text);

        return DoWild(glob, 0, text, 0, pathName, ignoreCase) == Match;
    }

    /// <summary>
    /// git's <c>dowild</c>, from <c>wildmatch.c</c>: matches <paramref name="glob"/> from
    /// <paramref name="pi"/> against <paramref name="text"/> from <paramref name="ti"/>, giving
    /// <see cref="Match"/>, <see cref="NoMatch"/>, or one of the aborts that tell an outer star
    /// there's no point trying further.
    /// </summary>
    private static int DoWild(string glob, int pi, string text, int ti, bool pathName, bool ignoreCase) {
        for (; pi < glob.Length; ti++, pi++) {
            var pCh = glob[pi];
            if (ti >= text.Length && pCh != '*') {
                return AbortAll;
            }

            var tCh = Fold(At(text, ti), ignoreCase);
            switch (pCh) {
                case '?':
                    if (pathName && tCh == '/') {
                        return NoMatch;
                    }

                    continue;
                case '*':
                    var result = MatchStars(glob, ref pi, text, ref ti, pathName, ignoreCase);
                    if (result is { } decided) {
                        return decided;
                    }

                    // A single star before a slash skipped to the next slash of the text, which the
                    // loop takes with the pattern's.
                    continue;
                case '[':
                    if (MatchSet(glob, ref pi, tCh, ignoreCase) is var matched && matched != Match) {
                        return matched;
                    }

                    if (pathName && tCh == '/') {
                        return NoMatch;
                    }

                    continue;
                case '\\':
                    // The next character stands for itself; a backslash at the end matches nothing.
                    pi++;
                    if (pi >= glob.Length || tCh != Fold(glob[pi], ignoreCase)) {
                        return NoMatch;
                    }

                    continue;
                default:
                    if (tCh != Fold(pCh, ignoreCase)) {
                        return NoMatch;
                    }

                    continue;
            }
        }

        return ti < text.Length ? NoMatch : Match;
    }

    /// <summary>
    /// The stars starting at <paramref name="pi"/>: the result of the whole match when they decide
    /// it, or null when a single star before a slash moved <paramref name="ti"/> to the text's next
    /// slash and <paramref name="pi"/> to the pattern's, for the loop to go on.
    /// </summary>
    private static int? MatchStars(string glob, ref int pi, string text, ref int ti, bool pathName, bool ignoreCase) {
        var next = pi + 1;
        while (next < glob.Length && glob[next] == '*') {
            next++;
        }

        bool matchSlash;
        if (next - pi >= 2) {
            var before = pi - 1;
            var isWholePart = (before < 0 || glob[before] == '/')
                && (next == glob.Length
                    || glob[next] == '/'
                    || (glob[next] == '\\' && next + 1 < glob.Length && glob[next + 1] == '/'));
            if (isWholePart) {
                // "foo/**/bar" matches "foo/bar": try the rest with no folder for the stars.
                if (next < glob.Length && glob[next] == '/'
                    && DoWild(glob, next + 1, text, ti, pathName, ignoreCase) == Match) {
                    return Match;
                }

                matchSlash = true;
            } else {
                matchSlash = !pathName;
            }
        } else {
            matchSlash = !pathName;
        }

        pi = next;
        if (pi == glob.Length) {
            // Trailing "**" matches everything; a trailing "*" only what has no more slashes.
            return !matchSlash && text.IndexOf('/', ti) >= 0 ? NoMatch : Match;
        }

        if (!matchSlash && glob[pi] == '/') {
            // A single star then a slash matches up to the text's next slash.
            var slash = text.IndexOf('/', ti);
            if (slash < 0) {
                return NoMatch;
            }

            ti = slash;
            return null;
        }

        while (ti < text.Length) {
            if (!IsGlobSpecial(glob[pi])) {
                // What the star takes ends before the next literal character.
                var literal = Fold(glob[pi], ignoreCase);
                while (ti < text.Length && (matchSlash || text[ti] != '/')) {
                    if (Fold(text[ti], ignoreCase) == literal) {
                        break;
                    }

                    ti++;
                }

                if (ti >= text.Length || Fold(text[ti], ignoreCase) != literal) {
                    return NoMatch;
                }
            }

            var matched = DoWild(glob, pi, text, ti, pathName, ignoreCase);
            if (matched != NoMatch) {
                if (!matchSlash || matched != AbortToStarStar) {
                    return matched;
                }
            } else if (!matchSlash && text[ti] == '/') {
                return AbortToStarStar;
            }

            ti++;
        }

        return AbortAll;
    }

    /// <summary>
    /// The set starting at the <c>[</c> at <paramref name="pi"/>, leaving <paramref name="pi"/> at its
    /// closing <c>]</c>: <see cref="Match"/> when <paramref name="tCh"/> is in it (or outside it, for a
    /// negated set), <see cref="NoMatch"/> when it isn't, <see cref="AbortAll"/> for a set never closed.
    /// </summary>
    private static int MatchSet(string glob, ref int pi, char tCh, bool ignoreCase) {
        pi++;
        var pCh = At(glob, pi);
        if (pCh == '^') {
            pCh = '!';
        }

        var negated = pCh == '!';
        if (negated) {
            pi++;
            pCh = At(glob, pi);
        }

        var previous = '\0';
        var matched = false;
        while (true) {
            if (pCh == '\0') {
                return AbortAll;
            }

            if (pCh == '\\') {
                pi++;
                pCh = At(glob, pi);
                if (pCh == '\0') {
                    return AbortAll;
                }

                matched |= SameCharacter(tCh, pCh, ignoreCase);
            } else if (pCh == '-' && previous != '\0' && At(glob, pi + 1) is not ('\0' or ']')) {
                pi++;
                pCh = At(glob, pi);
                if (pCh == '\\') {
                    pi++;
                    pCh = At(glob, pi);
                    if (pCh == '\0') {
                        return AbortAll;
                    }
                }

                if (tCh >= previous && tCh <= pCh) {
                    matched = true;
                } else if (ignoreCase && Char.IsLower(tCh)) {
                    var upper = Char.ToUpperInvariant(tCh);
                    matched |= upper >= previous && upper <= pCh;
                }

                // A range ends what a dash can follow.
                pCh = '\0';
            } else if (pCh == '[' && At(glob, pi + 1) == ':') {
                var start = pi + 2;
                var end = start;
                while (At(glob, end) is not ('\0' or ']')) {
                    end++;
                }

                if (At(glob, end) == '\0') {
                    return AbortAll;
                }

                var length = end - start - 1;
                if (length < 0 || glob[end - 1] != ':') {
                    // No ":]": the "[" is a character of the set.
                    matched |= tCh == '[';
                } else {
                    if (ClassHas(glob.Substring(start, length), tCh, ignoreCase) is not { } inClass) {
                        return AbortAll;
                    }

                    matched |= inClass;
                    pi = end;
                    pCh = '\0';
                }
            } else {
                matched |= SameCharacter(tCh, pCh, ignoreCase);
            }

            previous = pCh;
            pi++;
            pCh = At(glob, pi);
            if (pCh == ']') {
                break;
            }
        }

        return matched == negated ? NoMatch : Match;
    }

    /// <summary>
    /// Whether <paramref name="c"/> is in the POSIX class <paramref name="name"/>, such as
    /// <c>digit</c>; null for a class git doesn't know.
    /// </summary>
    private static bool? ClassHas(string name, char c, bool ignoreCase) => name switch {
        "alnum" => Char.IsAsciiLetterOrDigit(c),
        "alpha" => Char.IsAsciiLetter(c),
        "blank" => c is ' ' or '\t',
        "cntrl" => Char.IsControl(c),
        "digit" => Char.IsAsciiDigit(c),
        "graph" => c is > ' ' and < '\x7F',
        "lower" => Char.IsAsciiLetterLower(c) || (ignoreCase && Char.IsAsciiLetterUpper(c)),
        "print" => c is >= ' ' and < '\x7F',
        "punct" => c is > ' ' and < '\x7F' && !Char.IsAsciiLetterOrDigit(c),
        "space" => c is ' ' or '\t' or '\n' or '\r' or '\f' or '\v',
        "upper" => Char.IsAsciiLetterUpper(c) || (ignoreCase && Char.IsAsciiLetterLower(c)),
        "xdigit" => Char.IsAsciiHexDigit(c),
        _ => null,
    };

    /// <summary>git's glob specials: what a star can't skip to as a plain character.</summary>
    private static bool IsGlobSpecial(char c) => c is '*' or '?' or '[' or '\\';

    private static bool SameCharacter(char tCh, char pCh, bool ignoreCase) => tCh == Fold(pCh, ignoreCase);

    private static char Fold(char c, bool ignoreCase) => ignoreCase ? Char.ToLowerInvariant(c) : c;

    /// <summary>The character at <paramref name="index"/>, or <c>\0</c> past the end, as C's strings end.</summary>
    private static char At(string text, int index) => index < text.Length ? text[index] : '\0';
}
