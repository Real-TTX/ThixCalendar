namespace ThixCalendar.Domain.Tests;

/// <summary>iCalendar samples.</summary>
internal static class Ics
{
    /// <summary>One holiday in ten days (inside the synchronised window whenever the tests run).</summary>
    public static DateTime HolidayDate => DateTime.Today.AddDays(10);

    public static string Holidays => $"""
        BEGIN:VCALENDAR
        VERSION:2.0
        PRODID:-//Test//Feiertage//DE
        X-WR-CALNAME:Feiertage
        BEGIN:VEVENT
        UID:feiertag@test
        DTSTAMP:20260101T000000Z
        DTSTART;VALUE=DATE:{HolidayDate:yyyyMMdd}
        DTEND;VALUE=DATE:{HolidayDate.AddDays(1):yyyyMMdd}
        SUMMARY:Feiertag
        END:VEVENT
        END:VCALENDAR
        """;

    public const string Weekly = """
        BEGIN:VCALENDAR
        VERSION:2.0
        PRODID:-//Test//Weekly//DE
        BEGIN:VEVENT
        UID:weekly@test
        DTSTAMP:20261101T000000Z
        DTSTART:20261102T080000Z
        DTEND:20261102T090000Z
        RRULE:FREQ=WEEKLY;COUNT=4
        EXDATE:20261109T080000Z
        SUMMARY:Jour fixe
        BEGIN:VALARM
        ACTION:DISPLAY
        TRIGGER:-PT15M
        DESCRIPTION:Reminder
        END:VALARM
        END:VEVENT
        BEGIN:VEVENT
        UID:bettag@test
        DTSTAMP:20261101T000000Z
        DTSTART;VALUE=DATE:20261118
        DTEND;VALUE=DATE:20261119
        SUMMARY:Buß- und Bettag
        END:VEVENT
        BEGIN:VEVENT
        UID:online@test
        DTSTAMP:20261101T000000Z
        DTSTART:20261120T130000Z
        DTEND:20261120T133000Z
        SUMMARY:Online
        DESCRIPTION:Teams: https://teams.microsoft.com/l/meetup-join/abc
        END:VEVENT
        END:VCALENDAR
        """;
}
