using WxKit;

namespace Oire.Stilion.Utils;

/// <summary>
/// The functions every string the user sees goes through: WxKit's (<see cref="Gettext"/>), which translate it and
/// put the values in, each name, path or piece of code among them kept in one piece in a right-to-left interface
/// (<see cref="RightToLeftText"/>). Import them with <c>using static Oire.Stilion.Utils.Translation;</c>, never
/// WxKit's own; WxKit's extractor finds them by their names.
/// </summary>
internal static class Translation {
    /// <summary>The translation of <paramref name="text"/>.</summary>
    public static string _(string text) => Gettext._(text);

    /// <summary>The translation of <paramref name="text"/>, with <paramref name="values"/> in place of its placeholders.</summary>
    public static string _(string text, params object[] values) => Gettext._(text, Shown(values));

    /// <summary>The form of a string for <paramref name="count"/>.</summary>
    public static string _n(string singular, string plural, long count) => Gettext._n(singular, plural, count);

    /// <summary>The form of a string for <paramref name="count"/>, with <paramref name="values"/> in place of its placeholders.</summary>
    public static string _n(string singular, string plural, long count, params object[] values) =>
        Gettext._n(singular, plural, count, Shown(values));

    /// <summary>The translation of <paramref name="text"/> in the sense <paramref name="context"/> gives it.</summary>
    public static string _p(string context, string text) => Gettext._p(context, text);

    /// <summary>
    /// The translation of <paramref name="text"/> in the sense <paramref name="context"/> gives it, with
    /// <paramref name="values"/> in place of its placeholders.
    /// </summary>
    public static string _p(string context, string text, params object[] values) => Gettext._p(context, text, Shown(values));

    /// <summary>
    /// The form of a string for <paramref name="count"/>, in the sense <paramref name="context"/> gives it, with
    /// <paramref name="values"/> in place of its placeholders.
    /// </summary>
    public static string _pn(string context, string singular, string plural, long count, params object[] values) =>
        Gettext._pn(context, singular, plural, count, Shown(values));

    private static object[] Shown(object[] values) => RightToLeftText.IsOn
        ? [.. values.Select(static value => value is string text ? RightToLeftText.Show(text) : value)]
        : values;
}
