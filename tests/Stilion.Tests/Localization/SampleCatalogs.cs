namespace Oire.Stilion.Tests.Localization;

/// <summary>Small catalogs with one thing wrong each, or nothing, which prove the checks of the real ones.</summary>
internal static class SampleCatalogs {
    private const string Header = """
        msgid ""
        msgstr ""
        "Content-Type: text/plain; charset=UTF-8\n"
        "Plural-Forms: nplurals=2; plural=(n != 1);\n"


        """;

    /// <summary>The template the samples below are made from.</summary>
    public static PoCatalog Template { get; } = PoCatalog.Parse(Header + """
        msgid "&File"
        msgstr ""

        #, csharp-format
        msgid "{0} tab"
        msgid_plural "{0} tabs"
        msgstr[0] ""
        msgstr[1] ""
        """);

    /// <summary>A catalog with nothing wrong, in Hebrew, with an obsolete entry, which doesn't count.</summary>
    public static PoCatalog Good { get; } = PoCatalog.Parse(GoodText);

    /// <summary>A fuzzy entry, which msgfmt leaves out.</summary>
    public static PoCatalog Fuzzy { get; } = GoodWith("msgid \"&File\"", "#, fuzzy\nmsgid \"&File\"");

    /// <summary>A header still as the template has it, with no number of plural forms.</summary>
    public static PoCatalog NoPluralForms { get; } = GoodWith("nplurals=2", "nplurals=INTEGER");

    /// <summary>An entry with no translation.</summary>
    public static PoCatalog Empty { get; } = GoodWith("&קובץ", String.Empty);

    /// <summary>A plural with one of its two forms not translated.</summary>
    public static PoCatalog EmptyForm { get; } = GoodWith("{0} לשוניות", String.Empty);

    /// <summary>A string of the template that isn't there.</summary>
    public static PoCatalog Missing { get; } = GoodWith("&File", "&Fail");

    /// <summary>The text wxWidgets writes itself, translated in Stilion's catalog; wxWidgets has none for Hebrew.</summary>
    public static PoCatalog Stock { get; } = PoCatalog.Parse(Header + """
        msgid "OK"
        msgstr "אישור"

        msgid "Cancel"
        msgstr "ביטול"

        msgid "&Apply"
        msgstr "ה&חלה"

        msgid "About %s"
        msgstr "אודות %s"
        """);

    /// <summary>Letters taken twice on the menu bar, on the File menu and in a question, and a button with none.</summary>
    public static PoCatalog Clashing { get; } = PoCatalog.Parse(Header + """
        msgid "&File"
        msgstr "&Файл"

        msgid "&Edit"
        msgstr "Зм&фнити"

        msgid "&Save"
        msgstr "Збереге&nня"

        msgid "&Find Next"
        msgstr "Шукати далі"
        """);

    /// <summary><see cref="Good"/> with <paramref name="changed"/> in place of <paramref name="original"/>.</summary>
    private static PoCatalog GoodWith(string original, string changed) =>
        PoCatalog.Parse(GoodText.Replace(original, changed, StringComparison.Ordinal));

    private const string GoodText = Header + """
        msgid "&File"
        msgstr "&קובץ"

        #, csharp-format
        msgid "{0} tab"
        msgid_plural "{0} tabs"
        msgstr[0] "לשונית {0}"
        msgstr[1] "{0} לשוניות"

        #~ msgid "Gone"
        #~ msgstr ""
        """;
}
