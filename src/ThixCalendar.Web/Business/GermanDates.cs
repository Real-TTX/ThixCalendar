namespace ThixCalendar.Web.Business;

/// <summary>
/// The long German date of the calendar's day headings and event views ("Montag, 17. November 2026"). Only what MatUi's UiDates does not have (it
/// writes short months and relative days); the server runs without culture data, so CultureInfo("de-DE") is not there.
/// </summary>
public static class GermanDates
{
    private static readonly string[] Days = ["Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag"];

    private static readonly string[] Months = ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"];

    /// <summary>"Montag, 17. November 2026" (without the year: "Montag, 17. November").</summary>
    public static string Long(DateTime day, bool year = true) => $"{Days[(int)day.DayOfWeek]}, {day.Day}. {Months[day.Month - 1]}{(year ? " " + day.Year : string.Empty)}";
}
