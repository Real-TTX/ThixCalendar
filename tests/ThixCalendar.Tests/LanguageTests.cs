using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.LogicalTree;
using Avalonia.Threading;
using Avalonia.VisualTree;
using MatDesktop;
using ThixCalendar.Core.Business;
using ThixCalendar.Core.Models;
using ThixCalendar.Dialogs;
using ThixCalendar.Pages;
using ThixCalendar.Reminders;

namespace ThixCalendar.Tests;

/// <summary>The tests that switch the language of the process run alone: every other test reads the German texts.</summary>
[CollectionDefinition(nameof(LanguageCollection), DisableParallelization = true)]
public sealed class LanguageCollection;

/// <summary>
/// ThixCalendar in English (MatDesign docs/LANGUAGES.md, section 6): every view of the calendar, the list of events, the accounts, the editors with every tab,
/// every tab of the settings, About, the reminder window and the choices of the pause show no German text: no ä, ö, ü or ß and none of the German words of
/// <see cref="GermanWord"/>. The texts read are what a person reads or hears: the text of a text block, the content and header of a control, the items of a combo box,
/// a watermark, a tooltip, the name for a screen reader, the title, description, label and hint of MatDesktop's rows and fields. Event titles, locations, notes,
/// calendar and account names of the sample are data (<see cref="SampleTexts"/>). With THIXCALENDAR_SCREENSHOTS set it keeps the English pictures (en-*.png).
/// </summary>
[Collection(nameof(LanguageCollection))]
public sealed partial class LanguageTests : IDisposable
{
    private static readonly string? ShotFolder = Environment.GetEnvironmentVariable("THIXCALENDAR_SCREENSHOTS");

    /// <summary>Texts that are German on purpose: the name of a language in itself.</summary>
    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal) { "Deutsch" };

    private readonly TestData _data;

    public LanguageTests()
    {
        App.ApplyLanguage("en");
        _data = new TestData();
    }

    public void Dispose()
    {
        App.ApplyLanguage("de");
        _data.Dispose();
    }

    [GeneratedRegex(@"[äöüÄÖÜß]|\b(?:und|oder|nicht|kein|keine|keinen|mit|ohne|für|bei|auf|von|vom|zum|zur|der|die|das|den|dem|des|ist|sind|wird|werden|alle|bis|seit|Termin|Termine|Kalender|Konto|Konten|Erinnerung|Erinnerungen|Einstellungen|Allgemein|Erweitert|Speichern|Zurück|Abbrechen|Neu|Neuer|Heute|Morgen|Gestern|Woche|Monat|Tag|Tage|Tagen|KW|Uhr|Strg|Ganztägig|ganztägig|Anmelden|Abmelden|Verbinden|Trennen|Synchronisieren|Synchronisierung|Minuten|Stunde|Stunden|vorher|Notizen|Ort)\b")]
    private static partial Regex GermanWord();

    [AvaloniaFact]
    public void Every_page_tab_editor_and_the_reminders_speak_english()
    {
        // a result kept once per process may have been made by an earlier German test: English again before looking (LANGUAGES.md 6c)
        App.ApplyLanguage("en");
        Assert.False(MatLanguage.IsGerman);
        SampleData.Create(DateTime.Today);
        // the pictures store the language they are drawn in, else the row Language offers a restart in them (LANGUAGES.md 6a)
        SettingsService.Update(settings => settings with { Language = MatLanguage.Setting });
        var data = SampleTexts();

        var found = new SortedSet<string>(StringComparer.Ordinal);
        SettingsService.Remember(settings => settings with { WindowWidth = 1440, WindowHeight = 900 });
        var window = new MainWindow { Width = 1440, Height = 900 };
        window.Show();
        Settle(window);

        void Look(Window shown, string where, string? picture = null)
        {
            Settle(shown);
            foreach (var text in TextsOf(shown))
            {
                if (!Allowed.Contains(text) && GermanWord().IsMatch(WithoutData(text, data)))
                {
                    found.Add($"{where}: {text}");
                }
            }

            if (picture is not null)
            {
                Save(shown, picture);
            }
        }

        foreach (var mode in new[] { CalendarViewMode.Week, CalendarViewMode.WorkWeek, CalendarViewMode.Month, CalendarViewMode.Day })
        {
            window.ShowCalendar(DateTime.Today, mode);
            Look(window, $"Calendar, {mode}", $"en-{mode.ToString().ToLowerInvariant()}");
        }

        window.ShowCalendar(DateTime.Today, CalendarViewMode.Week);
        window.ShowEvents();
        var events = Assert.IsType<EventsPage>(window.CurrentPage);
        events.PeriodFilter.SelectedIndex = 5; // every loaded event
        Look(window, "Events", "en-events");
        window.ShowAccounts();
        Look(window, "Accounts", "en-accounts");

        var first = CalendarService.Range(Ui.StartOfWeek(DateTime.Today).AddDays(-7), Ui.StartOfWeek(DateTime.Today).AddDays(14)).First(item => item.Event.MeetingUrl.Length > 0);
        window.OpenEvent(first.Event.Id);
        Settle(window);
        var editor = Assert.IsType<EventEditorPage>(window.CurrentPage);
        for (var tab = 0; tab < editor.Tabs.ItemCount; tab++)
        {
            editor.Tabs.SelectedIndex = tab;
            Look(window, $"Event editor, tab {tab}", tab == 0 ? "en-editor" : null);
        }

        window.NewEvent(DateTime.Today.AddHours(10));
        Look(window, "New event");

        window.OpenAccount(first.Account.Id);
        Settle(window);
        var account = Assert.IsType<AccountEditorPage>(window.CurrentPage);
        for (var tab = 0; tab < account.Tabs.ItemCount; tab++)
        {
            account.Tabs.SelectedIndex = tab;
            Look(window, $"Account editor, tab {tab}", tab == 1 ? "en-account" : null);
        }

        foreach (var kind in new[] { AccountKind.Local, AccountKind.Ics, AccountKind.Microsoft, AccountKind.Google })
        {
            window.OpenAccount(null, kind);
            Look(window, $"New account, {kind}");
        }

        foreach (var tab in new[] { SettingsPage.GeneralTab, SettingsPage.RemindersTab, SettingsPage.SyncTab, SettingsPage.CloudTab, SettingsPage.UpdatesTab, SettingsPage.AccessTab })
        {
            window.ShowSettings(tab);
            Look(window, $"Settings, {tab}", $"en-settings-{tab}");
        }

        window.ShowAbout();
        Look(window, "About", "en-about");
        window.IsExiting = true;
        window.Close();

        // the reminder in the corner and the start alert in the middle
        var now = DateTimeOffset.Now;
        var soon = first with { Event = first.Event with { Start = now.AddMinutes(10), End = now.AddMinutes(70) } };
        var starting = first with { Event = first.Event with { Start = now.AddSeconds(-20), End = now.AddMinutes(60) } };
        var allDay = first with { Event = first.Event with { IsAllDay = true, Start = new DateTimeOffset(DateTime.SpecifyKind(DateTime.Today, DateTimeKind.Unspecified), TimeSpan.Zero), End = new DateTimeOffset(DateTime.SpecifyKind(DateTime.Today.AddDays(1), DateTimeKind.Unspecified), TimeSpan.Zero) } };
        var reminders = new ReminderWindow();
        reminders.Show([new DueReminder(soon, ReminderStage.Before, now)]);
        Look(reminders, "Reminder", "en-reminder");
        reminders.Show([new DueReminder(starting, ReminderStage.Start, now), new DueReminder(soon, ReminderStage.Before, now), new DueReminder(allDay, ReminderStage.AllDay, now)]);
        Look(reminders, "Reminder at the start", "en-reminder-start");
        reminders.Close();

        foreach (var (label, _) in PauseDialog.Choices(now))
        {
            if (GermanWord().IsMatch(label))
            {
                found.Add($"Pause: {label}");
            }
        }

        Assert.True(found.Count == 0, "German texts in the English program:\n" + string.Join("\n", found));
    }

    [AvaloniaFact]
    public void The_setting_row_offers_the_system_deutsch_and_english_in_english()
    {
        App.ApplyLanguage("en");
        var page = new SettingsPage();
        var row = page.FindControl<MatLanguageRow>("LanguageRow")!;
        Assert.Equal(["Deutsch", "English"], row.Choice.Items.OfType<MatLanguageChoice>().Skip(1).Select(choice => choice.Label));
        Assert.StartsWith("Like the system", row.Choice.Items.OfType<MatLanguageChoice>().First().Label, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public void Dates_weeks_and_the_first_day_of_the_week_follow_the_culture()
    {
        var day = new DateTime(2026, 12, 16, 14, 32, 0); // a Wednesday
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("en-US");
            Assert.Equal(DayOfWeek.Sunday, Ui.FirstDayOfWeek);
            Assert.Equal(new DateTime(2026, 12, 13), Ui.StartOfWeek(day));
            Assert.Equal(new DateTime(2026, 12, 14), Ui.StartOfWorkWeek(day));
            Assert.Equal("Wednesday, December 16, 2026", Ui.LongDate(day));
            Assert.Equal("Dec 16", Ui.DayMonth(day));
            Assert.Equal("Dec 16, 2026", Ui.DayMonthYear(day));
            Assert.Equal("2:32 PM", Ui.Time(day).Replace(' ', ' ')); // ICU (macOS) writes a narrow no-break space before PM
            Assert.Equal("7 AM", Ui.HourLabel(7));
            Assert.Equal("Week 51", Ui.WeekLabel(Ui.Week(day)));

            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("de-DE");
            App.ApplyLanguage("de");
            Assert.Equal(DayOfWeek.Monday, Ui.FirstDayOfWeek);
            Assert.Equal(new DateTime(2026, 12, 14), Ui.StartOfWeek(day));
            Assert.Equal("Mittwoch, 16. Dezember 2026", Ui.LongDate(day));
            Assert.Equal("14. – 20. Dez. 2026", Ui.DateRange(new DateTime(2026, 12, 14), new DateTime(2026, 12, 20)));
            Assert.Equal("14:32", Ui.Time(day));
            Assert.Equal("07:00", Ui.HourLabel(7));
            Assert.Equal("KW 51", Ui.WeekLabel(Ui.Week(day)));
            Assert.Equal(53, Ui.Week(new DateTime(2026, 12, 31))); // ISO 8601: 2026 has 53 weeks
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
            App.ApplyLanguage("en");
        }
    }

    /// <summary>The person's own words in the sample: event titles, locations, notes, calendar and account names (data, German in the sample).</summary>
    private static List<string> SampleTexts()
    {
        var texts = new HashSet<string>(StringComparer.Ordinal);
        foreach (var account in AccountService.List())
        {
            texts.Add(account.Name);
            texts.Add(account.UserName);
            foreach (var calendar in AccountService.CalendarsOf(account.Id))
            {
                texts.Add(calendar.Name);
            }
        }

        foreach (var item in CalendarService.Range(DateTime.Today.AddDays(-60), DateTime.Today.AddDays(120)))
        {
            texts.Add(item.Event.Title);
            texts.Add(item.Event.Location);
            texts.Add(item.Event.Description);
        }

        return texts.Where(text => text is { Length: >= 3 }).OrderByDescending(text => text.Length).ToList();
    }

    private static string WithoutData(string text, List<string> data) =>
        data.Aggregate(text, (rest, name) => rest.Replace(name, "", StringComparison.Ordinal));

    private static void Settle(Window window)
    {
        for (var round = 0; round < 8; round++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Thread.Sleep(15);
        }

        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static void Save(Window window, string name)
    {
        if (ShotFolder is null)
        {
            return;
        }

        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        var frame = window.CaptureRenderedFrame();
        Assert.NotNull(frame);
        Directory.CreateDirectory(ShotFolder);
        frame.Save(Path.Combine(ShotFolder, $"{name}.png"));
    }

    /// <summary>What a person reads or hears in a window, as it is drawn now.</summary>
    private static IEnumerable<string> TextsOf(Window window)
    {
        var controls = window.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible)
            .Concat(window.GetLogicalDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible))
            .Distinct();
        foreach (var control in controls)
        {
            foreach (var text in TextsOf(control))
            {
                if (!string.IsNullOrWhiteSpace(text))
                {
                    yield return text.Trim();
                }
            }
        }
    }

    private static IEnumerable<string?> TextsOf(Control control)
    {
        yield return AutomationProperties.GetName(control);
        yield return ToolTip.GetTip(control) as string;
        switch (control)
        {
            case TextBlock block:
                yield return block.Text;
                break;
            case TextBox box:
                yield return box.Watermark;
                break;
            case MatSettingRow row:
                yield return row.Title;
                yield return row.Description;
                break;
            case MatFormField field:
                yield return field.Label;
                yield return field.Hint;
                break;
            case ComboBox combo:
                foreach (var item in combo.Items)
                {
                    yield return item as string;
                }

                break;
            case Avalonia.Controls.Primitives.HeaderedContentControl headered:
                yield return headered.Header as string;
                yield return headered.Content as string;
                break;
            case ContentControl content:
                yield return content.Content as string;
                break;
        }
    }
}
