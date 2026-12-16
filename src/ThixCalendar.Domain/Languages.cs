using System.Globalization;

namespace ThixCalendar.Domain;

/// <summary>
/// The language of the texts of this package that reach a person (the messages of a <see cref="Providers.ProviderException"/>, the page the browser shows after a
/// sign-in), German or English (MatDesign docs/LANGUAGES.md). German unless the program says otherwise: ThixCalendar sets <see cref="Current"/> once at its start
/// (<c>Languages.Current = MatLanguage.Code</c>); MatCloud's module, which does not set it, keeps the German texts it always had.
/// </summary>
public static class Languages
{
    /// <summary>German.</summary>
    public const string German = "de";

    /// <summary>English.</summary>
    public const string English = "en";

    /// <summary>"de" or "en" (anything else is English).</summary>
    public static string Current { get; set; } = German;

    /// <summary>True while the texts are German.</summary>
    public static bool IsGerman => string.Equals(Current, German, StringComparison.OrdinalIgnoreCase);

    /// <summary>A text in the language in force, German first.</summary>
    internal static string T(string de, string en) => IsGerman ? de : en;

    /// <summary>A text with values (<c>{0}</c>), formatted in the culture in force.</summary>
    internal static string F(string de, string en, params object?[] values) => string.Format(CultureInfo.CurrentCulture, T(de, en), values);
}
