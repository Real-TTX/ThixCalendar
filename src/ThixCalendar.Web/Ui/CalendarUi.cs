using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Html;

namespace ThixCalendar.Web.Ui;

/// <summary>Small helpers for the markup of MatUi on the pages of this library: icons of the page's sprite (MatUi's, <c>#mat-i-&lt;name&gt;</c>), numbers.</summary>
public static partial class CalendarUi
{
    [GeneratedRegex("^[a-z0-9-]+$")]
    private static partial Regex NameRegex();

    /// <summary>An icon from the page's inline sprite.</summary>
    public static IHtmlContent Icon(string name, string? extraClass = null)
    {
        if (!NameRegex().IsMatch(name))
        {
            throw new ArgumentException($"'{name}' is not an icon name.", nameof(name));
        }

        var cls = string.IsNullOrEmpty(extraClass) ? "mat-icon" : $"mat-icon {extraClass}";
        return new HtmlString($"<svg class=\"{cls}\" aria-hidden=\"true\" focusable=\"false\"><use href=\"#mat-i-{name}\"></use></svg>");
    }

    /// <summary>A number with a German thousands separator (12.345).</summary>
    public static string Number(long value)
    {
        var text = value.ToString(CultureInfo.InvariantCulture);
        var sb = new StringBuilder();
        for (var i = 0; i < text.Length; i++)
        {
            if (i > 0 && (text.Length - i) % 3 == 0 && text[i - 1] != '-')
            {
                sb.Append('.');
            }

            sb.Append(text[i]);
        }

        return sb.ToString();
    }
}

/// <summary>Dates as the pages show them: in the time zone of the server (<c>TZ</c>, Europe/Berlin in MatCloud's image), in German. The data keeps UTC.</summary>
public static class CalendarDates
{
    public static TimeZoneInfo Zone { get; } = TimeZoneInfo.Local;

    public static DateTime Local(DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), Zone);

    /// <summary>A full stamp: "14.11.2026, 13:47".</summary>
    public static string Stamp(DateTime? utc) => utc is null ? "–" : Local(utc.Value).ToString("dd.MM.yyyy, HH:mm", CultureInfo.InvariantCulture);
}
