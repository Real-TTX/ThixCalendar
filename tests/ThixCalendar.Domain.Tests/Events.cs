namespace ThixCalendar.Domain.Tests;

/// <summary>Events for tests in local wall-clock time (also compiled into ThixCalendar.Tests, as a link).</summary>
internal static class Events
{
    public static CalendarEvent At(long calendarId, DateTime localStart, double hours = 1, string title = "Termin", int? reminder = null) => new()
    {
        CalendarId = calendarId,
        Title = title,
        Start = CalendarEvent.FromLocal(localStart),
        End = CalendarEvent.FromLocal(localStart.AddHours(hours)),
        ReminderMinutes = reminder,
    };

    public static CalendarEvent AllDay(long calendarId, DateTime day, int days = 1, string title = "Urlaub") => new()
    {
        CalendarId = calendarId,
        Title = title,
        IsAllDay = true,
        Start = CalendarEvent.AllDayDate(day),
        End = CalendarEvent.AllDayDate(day.AddDays(days)),
    };
}
