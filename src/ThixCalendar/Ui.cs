using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using ThixCalendar.Core.Infrastructure;
using ThixCalendar.Core.Models;
using MatDesktop;

namespace ThixCalendar;

/// <summary>Small helpers for code-built UI: theme resources by key, the UI thread, colours, dates in the language in force.</summary>
internal static class Ui
{
    /// <summary>
    /// The culture of the dates and numbers a person reads: the one <c>MatLanguage.Apply</c> chose at the start (German: the system's German formats or de-DE;
    /// English: English with the region of the system, en-DE, or en-US). Weekday and month names, the first day of the week and the week numbers follow it.
    /// </summary>
    public static CultureInfo Culture => CultureInfo.CurrentCulture;

    /// <summary>The first day of a week in the calendar (Monday in Germany, Sunday in the US).</summary>
    public static DayOfWeek FirstDayOfWeek => Culture.DateTimeFormat.FirstDayOfWeek;

    /// <summary>The last day of a week in the calendar.</summary>
    public static DayOfWeek LastDayOfWeek => (DayOfWeek)(((int)FirstDayOfWeek + 6) % 7);

    private static WindowIcon? _appIcon;

    /// <summary>The icon of every window (MatThemeOptions.Icon) and of the setup.</summary>
    public static WindowIcon AppIcon => _appIcon ??= new WindowIcon(Avalonia.Platform.AssetLoader.Open(new Uri("avares://ThixCalendar/Assets/thixcalendar.ico")));

    private static Avalonia.Media.Imaging.Bitmap? _logo;

    /// <summary>The logo of the title bar, the setup and the dialogs.</summary>
    public static Avalonia.Media.Imaging.Bitmap Logo => _logo ??= new Avalonia.Media.Imaging.Bitmap(Avalonia.Platform.AssetLoader.Open(new Uri("avares://ThixCalendar/Assets/logo-256.png")));

    public static object Resource(string key) =>
        Application.Current!.TryGetResource(key, Application.Current.ActualThemeVariant, out var value) && value is not null
            ? value
            : throw new InvalidOperationException($"Resource {key} is missing (MatDesktop or Themes/*.axaml).");

    public static IBrush Brush(string key) => (IBrush)Resource(key);

    /// <summary>An icon of MatDesktop's sprite as a geometry ("calendar"; ThixCalendar's own few in Themes/Icons.axaml).</summary>
    public static Geometry Icon(string name) => MatDesktop.MatIcon.Find(name) ?? throw new InvalidOperationException($"The icon {name} is missing in the sprite.");

    /// <summary>A named look (ControlTheme) such as "MatButton.Primary" or "MatText.Muted".</summary>
    public static ControlTheme Theme(string key) => (ControlTheme)Resource(key);

    /// <summary>Runs the action on the UI thread (events of the business layer come from any thread).</summary>
    public static void Post(Action action) => Dispatcher.UIThread.Post(action);

    /// <summary>The window that hosts a control (null while it is not shown).</summary>
    public static Window? WindowOf(Control control) => TopLevel.GetTopLevel(control) as Window;

    /// <summary>Ctrl on Windows, Cmd on macOS: the modifier of the app's own shortcuts.</summary>
    public static KeyModifiersName CommandKey => OperatingSystem.IsMacOS() ? new("⌘", Avalonia.Input.KeyModifiers.Meta) : new(T("Strg", "Ctrl"), Avalonia.Input.KeyModifiers.Control);

    public static bool IsDark => Application.Current?.ActualThemeVariant == ThemeVariant.Dark;

    /// <summary>A calendar colour ("#RRGGBB").</summary>
    public static Color ColorOf(string hex) => Color.TryParse(hex, out var color) ? color : Color.Parse(CalendarColors.Default);

    public static IBrush SolidBrush(string hex) => new SolidColorBrush(ColorOf(hex));

    /// <summary>The soft fill of an event in its calendar colour (stronger in the dark theme).</summary>
    public static IBrush Tint(string hex, double? opacity = null) =>
        new SolidColorBrush(ColorOf(hex), opacity ?? (Resource("EventTintOpacity") is double value ? value : 0.16));

    /// <summary>Opens a web address or a folder with the program the system uses for it (browser, Explorer, Finder).</summary>
    public static void OpenExternal(string pathOrUrl)
    {
        try
        {
            var startInfo = OperatingSystem.IsMacOS()
                ? new System.Diagnostics.ProcessStartInfo("open") { ArgumentList = { pathOrUrl }, UseShellExecute = false }
                : OperatingSystem.IsLinux()
                    ? new System.Diagnostics.ProcessStartInfo("xdg-open") { ArgumentList = { pathOrUrl }, UseShellExecute = false }
                    : new System.Diagnostics.ProcessStartInfo(pathOrUrl) { UseShellExecute = true };
            System.Diagnostics.Process.Start(startInfo)?.Dispose();
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Log.Warning($"Could not open {pathOrUrl}: {exception.Message}");
        }
    }

    /// <summary>A time of day a person reads: "13:47" (German, and English with a 24-hour region), "1:47 PM" (en-US).</summary>
    public static string Time(DateTime value) => IsGerman ? value.ToString("HH:mm", Culture) : value.ToString("t", Culture);

    /// <summary>A time of day a person reads, in local time.</summary>
    public static string Time(DateTimeOffset value) => Time(value.LocalDateTime);

    /// <summary>The label of an hour in the time grid: "07:00", or "7 AM" with a 12-hour clock.</summary>
    public static string HourLabel(int hour)
    {
        if (IsGerman || !Culture.DateTimeFormat.ShortTimePattern.Contains('h'))
        {
            return $"{hour:00}:00";
        }

        return new DateTime(2000, 1, 1, hour % 24, 0, 0).ToString("h tt", Culture);
    }

    /// <summary>The short name of the weekday as the culture writes it: "Mo.", "Mon".</summary>
    public static string Weekday(DateTime day) => day.ToString("ddd", Culture);

    /// <summary>The head of a day column: "Mo. 14.", "Mon 14".</summary>
    public static string DayHeader(DateTime day) => IsGerman ? day.ToString("ddd d.", Culture) : day.ToString("ddd d", Culture);

    /// <summary>"14. Dez.", "Dec 14" (en-US), "14 Dec" (en-DE).</summary>
    public static string DayMonth(DateTime day) => IsGerman ? day.ToString("d. MMM", Culture) : day.ToString(EnglishDayMonth, Culture);

    /// <summary>"14. Dez. 2026", "Dec 14, 2026" (en-US), "14 Dec 2026" (en-DE).</summary>
    public static string DayMonthYear(DateTime day) => IsGerman ? day.ToString("d. MMM yyyy", Culture) : day.ToString(EnglishDayMonthYear, Culture);

    /// <summary>"Dezember 2026", "December 2026".</summary>
    public static string MonthYear(DateTime day) => day.ToString("MMMM yyyy", Culture);

    /// <summary>A period of days: "14. – 20. Dez. 2026", "Dec 14 – Dec 20, 2026".</summary>
    public static string DateRange(DateTime from, DateTime to)
    {
        if (from.Year != to.Year)
        {
            return $"{DayMonthYear(from)} – {DayMonthYear(to)}";
        }

        if (IsGerman && from.Month == to.Month)
        {
            return $"{from.ToString("%d", Culture)}. – {DayMonthYear(to)}";
        }

        return $"{DayMonth(from)} – {DayMonthYear(to)}";
    }

    // the culture's month-day pattern with the short month name ("MMMM d" → "MMM d"; en-DE "d MMMM" → "d MMM")
    private static string EnglishDayMonth => Culture.DateTimeFormat.MonthDayPattern.Replace("MMMM", "MMM");

    // the culture's long date without the weekday and with the short month name ("dddd, MMMM d, yyyy" → "MMM d, yyyy")
    private static string EnglishDayMonthYear => Culture.DateTimeFormat.LongDatePattern.Replace("dddd, ", "").Replace("dddd ", "").Replace("MMMM", "MMM");

    /// <summary>"Heute, 13:47" / "Gestern, 13:47" / "12.11.2026, 13:47".</summary>
    public static string FormatDateTime(DateTimeOffset value)
    {
        var local = value.ToLocalTime();
        if (local.Date == DateTime.Today)
        {
            return F("Heute, {0}", "Today, {0}", Time(local.DateTime));
        }

        if (local.Date == DateTime.Today.AddDays(-1))
        {
            return F("Gestern, {0}", "Yesterday, {0}", Time(local.DateTime));
        }

        return IsGerman ? local.ToString("dd.MM.yyyy, HH:mm", Culture) : $"{local.DateTime.ToString("d", Culture)}, {Time(local.DateTime)}";
    }

    /// <summary>"Heute", "Morgen", "Gestern" or "Mo., 20. Jan.".</summary>
    public static string DayName(DateTime day)
    {
        var today = DateTime.Today;
        if (day.Date == today)
        {
            return T("Heute", "Today");
        }

        if (day.Date == today.AddDays(1))
        {
            return T("Morgen", "Tomorrow");
        }

        if (day.Date == today.AddDays(-1))
        {
            return T("Gestern", "Yesterday");
        }

        return day.Year == today.Year ? $"{Weekday(day)}, {DayMonth(day)}" : $"{Weekday(day)}, {DayMonthYear(day)}";
    }

    /// <summary>"Montag, 20. Januar 2025", "Monday, January 20, 2025".</summary>
    public static string LongDate(DateTime day) => IsGerman ? day.ToString("dddd, d. MMMM yyyy", Culture) : day.ToString("D", Culture);

    /// <summary>The time of an event: "08:00 – 09:00", "Ganztägig", "20.–22. Jan. (ganztägig)", "Mo 22:00 – Di 01:00".</summary>
    public static string TimeRange(CalendarEvent calendarEvent)
    {
        var start = calendarEvent.StartLocal;
        var end = calendarEvent.EndLocal;
        if (calendarEvent.IsAllDay)
        {
            var lastDay = end.AddDays(-1);
            return lastDay <= start ? T("Ganztägig", "All day") : F("{0} – {1} (ganztägig)", "{0} – {1} (all day)", DayMonth(start), DayMonth(lastDay));
        }

        if (end <= start)
        {
            return Time(start);
        }

        return start.Date == end.Date || (end.TimeOfDay == TimeSpan.Zero && end.Date == start.Date.AddDays(1))
            ? $"{Time(start)} – {Time(end)}"
            : $"{Weekday(start)} {Time(start)} – {Weekday(end)} {Time(end)}";
    }

    /// <summary>When it happens, said for a reminder: "in 10 Min.", "jetzt", "läuft seit 5 Min.", "heute ganztägig".</summary>
    public static string Relative(CalendarEvent calendarEvent, DateTimeOffset now)
    {
        if (calendarEvent.IsAllDay)
        {
            return calendarEvent.StartLocal.Date == now.LocalDateTime.Date ? T("Heute, ganztägig", "Today, all day") : F("{0}, ganztägig", "{0}, all day", DayName(calendarEvent.StartLocal));
        }

        var until = calendarEvent.Start - now;
        if (until.TotalSeconds > 59)
        {
            return F("in {0}", "in {0}", Duration(until));
        }

        if (until.TotalSeconds > -60)
        {
            return T("beginnt jetzt", "starts now");
        }

        return calendarEvent.End > now ? F("läuft seit {0}", "started {0} ago", Duration(-until)) : T("vorbei", "over");
    }

    /// <summary>"5 Min.", "1 Std. 20 Min.", "2 Tagen" ("5 min", "1 hr 20 min", "2 days").</summary>
    public static string Duration(TimeSpan span)
    {
        if (span.TotalDays >= 1.5)
        {
            return F("{0} Tagen", "{0} days", Math.Round(span.TotalDays));
        }

        var minutes = (int)Math.Round(span.TotalMinutes);
        if (minutes < 60)
        {
            return F("{0} Min.", "{0} min", Math.Max(1, minutes));
        }

        var hours = minutes / 60;
        var rest = minutes % 60;
        return rest == 0 ? F("{0} Std.", "{0} hr", hours) : F("{0} Std. {1} Min.", "{0} hr {1} min", hours, rest);
    }

    /// <summary>"10 Minuten vorher", "Zum Beginn", "1 Tag vorher".</summary>
    public static string ReminderText(int minutes) => minutes switch
    {
        0 => T("Zum Beginn", "At start time"),
        1 => T("1 Minute vorher", "1 minute before"),
        < 60 => F("{0} Minuten vorher", "{0} minutes before", minutes),
        60 => T("1 Stunde vorher", "1 hour before"),
        < 1440 when minutes % 60 == 0 => F("{0} Stunden vorher", "{0} hours before", minutes / 60),
        1440 => T("1 Tag vorher", "1 day before"),
        _ when minutes % 1440 == 0 => F("{0} Tage vorher", "{0} days before", minutes / 1440),
        _ => F("{0} Minuten vorher", "{0} minutes before", minutes),
    };

    /// <summary>"KW 51" / "Week 51": the week number of the culture (ISO 8601 where the week starts on Monday and the first week has four days, as in Germany).</summary>
    public static string WeekLabel(int week) => F("KW {0}", "Week {0}", week);

    /// <summary>The week number of the culture: ISO 8601 where the week starts on Monday and the first week has four days (Germany), else the culture's rule (US: the week of 1 January, from Sunday).</summary>
    public static int Week(DateTime day)
    {
        var format = Culture.DateTimeFormat;
        return format.FirstDayOfWeek == DayOfWeek.Monday && format.CalendarWeekRule == CalendarWeekRule.FirstFourDayWeek
            ? ISOWeek.GetWeekOfYear(day)
            : Culture.Calendar.GetWeekOfYear(day, format.CalendarWeekRule, format.FirstDayOfWeek);
    }

    /// <summary>The first day of the week of the day (<see cref="FirstDayOfWeek"/>: Monday in Germany, Sunday in the US).</summary>
    public static DateTime StartOfWeek(DateTime day) => day.Date.AddDays(-(((int)day.DayOfWeek - (int)FirstDayOfWeek + 7) % 7));

    /// <summary>The Monday the work week (Monday to Friday) of the day's week starts on.</summary>
    public static DateTime StartOfWorkWeek(DateTime day)
    {
        var start = StartOfWeek(day);
        while (start.DayOfWeek != DayOfWeek.Monday)
        {
            start = start.AddDays(1);
        }

        return start;
    }
}

/// <summary>The name and the modifier of the command key of the platform.</summary>
internal sealed record KeyModifiersName(string Name, Avalonia.Input.KeyModifiers Modifier);
