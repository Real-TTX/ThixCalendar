using Avalonia.Controls;
using Avalonia.Platform;
using MatDesktop;
using ThixCalendar.Core.Business;
using ThixCalendar.Core.Models;
using ThixCalendar.Reminders;
using AvaloniaTrayIcon = Avalonia.Controls.TrayIcon;

namespace ThixCalendar.Tray;

/// <summary>
/// The icon in the notification area (Windows) or the menu bar (macOS) – ThixCalendar's home while the window is closed.
/// Waiting reminders put a red badge on it; the tool tip names the next event. Menu: open, today's next events, open
/// reminders, new event, pause reminders, sync, settings, update, quit. Windows: a click opens the window, the right
/// button the menu. macOS: the glyph is a template image (the menu bar colours it), every click opens the menu.
/// </summary>
internal sealed class TrayIcon : IDisposable
{
    private const int UpcomingCount = 6;

    private readonly AvaloniaTrayIcon _trayIcon;
    private readonly NativeMenu _menu = new();
    private readonly App _app;
    private readonly IDisposable? _host;
    private readonly WindowIcon _normalIcon;
    private readonly WindowIcon _alertIcon;
    private readonly WindowIcon _pausedIcon;
    private readonly Avalonia.Threading.DispatcherTimer _clock = new() { Interval = TimeSpan.FromMinutes(1) };
    private bool _updateAvailable;

    public TrayIcon(App app)
    {
        _app = app;
        var asset = new Uri(OperatingSystem.IsMacOS() ? "avares://ThixCalendar/Assets/tray-macos.png" : "avares://ThixCalendar/Assets/tray-windows.ico");
        _normalIcon = new WindowIcon(AssetLoader.Open(asset));
        _alertIcon = TrayIconImages.WithBadge(asset, isTemplate: OperatingSystem.IsMacOS(), TrayBadge.Alert) ?? _normalIcon;
        _pausedIcon = TrayIconImages.WithBadge(asset, isTemplate: OperatingSystem.IsMacOS(), TrayBadge.Paused) ?? _normalIcon;
        _trayIcon = new AvaloniaTrayIcon { Icon = _normalIcon, ToolTipText = "ThixCalendar", Menu = _menu, IsVisible = true };
        if (OperatingSystem.IsMacOS())
        {
            MacOSProperties.SetIsTemplateIcon(_trayIcon, true);
        }

        _trayIcon.Clicked += (_, _) =>
        {
            if (ReminderCoordinator.Waiting.Count > 0)
            {
                _app.ShowReminders();
            }

            _app.ShowMainWindow();
        };
        _menu.Opening += (_, _) => BuildMenu();
        AvaloniaTrayIcon.SetIcons(app, [_trayIcon]);
        ReminderCoordinator.Changed += OnChanged;
        SettingsService.Changed += OnSettingsChanged;
        CalendarService.Changed += OnChanged;
        _clock.Tick += (_, _) => Refresh();
        _clock.Start();
        Refresh();
        BuildMenu();
        _host = OperatingSystem.IsLinux() ? MatTrayHost.Watch(AnnounceAgain) : null;
    }

    public void SetUpdateAvailable(bool available)
    {
        _updateAvailable = available;
        BuildMenu();
    }

    public void ShowNotification(string title, string text, bool isWarning = false) =>
        NotificationToast.Show(title, text, isWarning, () => _app.ShowMainWindow());

    public void Dispose()
    {
        _clock.Stop();
        ReminderCoordinator.Changed -= OnChanged;
        SettingsService.Changed -= OnSettingsChanged;
        CalendarService.Changed -= OnChanged;
        _host?.Dispose();
        _trayIcon.IsVisible = false;
        _trayIcon.Dispose();
    }

    /// <summary>The panel of a Linux desktop started anew and knows no icon (MatDesktop's MatTray does the same); one that the setting hides stays hidden.</summary>
    private void AnnounceAgain()
    {
        if (_trayIcon.IsVisible)
        {
            _trayIcon.IsVisible = false;
            _trayIcon.IsVisible = true;
        }
    }

    private void OnChanged(object? sender, EventArgs e) => Ui.Post(() =>
    {
        Refresh();
        BuildMenu();
    });

    private void OnSettingsChanged(object? sender, AppSettings e) => OnChanged(sender, EventArgs.Empty);

    /// <summary>Badge and tool tip: waiting reminders, a pause, or the next event.</summary>
    private void Refresh()
    {
        var now = DateTimeOffset.Now;
        var waiting = ReminderCoordinator.Waiting.Count;
        var paused = SettingsService.Get().RemindersPausedUntil is { } until && until > now ? until : (DateTimeOffset?)null;
        _trayIcon.Icon = waiting > 0 ? _alertIcon : paused is not null ? _pausedIcon : _normalIcon;
        string tip;
        if (waiting > 0)
        {
            tip = waiting == 1 ? T("ThixCalendar – 1 offene Erinnerung", "ThixCalendar – 1 open reminder") : F("ThixCalendar – {0} offene Erinnerungen", "ThixCalendar – {0} open reminders", waiting);
        }
        else if (paused is { } end)
        {
            tip = F("ThixCalendar – Erinnerungen pausiert bis {0}", "ThixCalendar – reminders paused until {0}", Ui.Time(end));
        }
        else
        {
            var next = ReminderService.Upcoming(now, 1).FirstOrDefault(item => !item.Event.IsAllDay);
            tip = next is null ? T("ThixCalendar – keine Termine in Sicht", "ThixCalendar – no upcoming events") : $"ThixCalendar – {Ui.Time(next.Event.StartLocal)} {Shorten(next.Event.Title, 40)} ({Ui.Relative(next.Event, now)})";
        }

        _trayIcon.ToolTipText = tip;
    }

    private void BuildMenu()
    {
        _menu.Items.Clear();
        var now = DateTimeOffset.Now;
        _menu.Items.Add(Item(T("ThixCalendar öffnen", "Open ThixCalendar"), () => _app.ShowMainWindow()));
        var waiting = ReminderCoordinator.Waiting.Count;
        if (waiting > 0)
        {
            _menu.Items.Add(Item(waiting == 1 ? T("1 offene Erinnerung anzeigen", "Show 1 open reminder") : F("{0} offene Erinnerungen anzeigen", "Show {0} open reminders", waiting), _app.ShowReminders));
        }

        _menu.Items.Add(new NativeMenuItemSeparator());
        var upcoming = ReminderService.Upcoming(now, UpcomingCount);
        _menu.Items.Add(new NativeMenuItem(T("Als Nächstes", "Next")) { IsEnabled = false });
        if (upcoming.Count == 0)
        {
            _menu.Items.Add(new NativeMenuItem(T("Keine Termine in den nächsten 7 Tagen", "No events in the next 7 days")) { IsEnabled = false });
        }

        foreach (var item in upcoming)
        {
            var calendarEvent = item.Event;
            var day = calendarEvent.StartLocal.Date == DateTime.Today ? "" : Ui.Weekday(calendarEvent.StartLocal) + " ";
            var time = calendarEvent.IsAllDay ? T("ganztägig", "all day") : Ui.Time(calendarEvent.StartLocal);
            var id = calendarEvent.Id;
            _menu.Items.Add(Item($"{day}{time}\t{Shorten(calendarEvent.Title, 44)}", () => _app.ShowMainWindow(window => window.OpenEvent(id))));
            if (calendarEvent.MeetingUrl.Length > 0 && !calendarEvent.IsAllDay && calendarEvent.Start - now < TimeSpan.FromMinutes(30) && calendarEvent.End > now)
            {
                var url = calendarEvent.MeetingUrl;
                _menu.Items.Add(Item(F("      ↳ {0} beitreten", "      ↳ Join {0}", ThixCalendar.Domain.Providers.MeetingLinks.ServiceName(url)), () => Ui.OpenExternal(url)));
            }
        }

        _menu.Items.Add(new NativeMenuItemSeparator());
        _menu.Items.Add(Item(T("Neuer Termin …", "New event …"), () => _app.ShowMainWindow(window => window.NewEvent())));
        _menu.Items.Add(ReminderService.IsPaused(now)
            ? Item(F("Erinnerungen fortsetzen (pausiert bis {0})", "Resume reminders (paused until {0})", Ui.Time(SettingsService.Get().RemindersPausedUntil!.Value)), () => _ = _app.ToggleReminderPauseAsync())
            : Item(T("Erinnerungen pausieren …", "Pause reminders …"), () => _ = _app.ToggleReminderPauseAsync()));
        if (CalendarService.Accounts().Any(account => account.Kind != AccountKind.Local))
        {
            _menu.Items.Add(Item(T("Jetzt synchronisieren", "Sync now"), SyncService.Kick));
        }

        _menu.Items.Add(Item(T("Einstellungen …", "Settings …"), () => _app.ShowMainWindow(window => window.ShowSettings())));
        if (_updateAvailable)
        {
            _menu.Items.Add(Item(T("Update installieren …", "Install update …"), () => _app.ShowMainWindow(window => window.ShowSettings(Pages.SettingsPage.UpdatesTab))));
        }

        _menu.Items.Add(new NativeMenuItemSeparator());
        _menu.Items.Add(Item(T("Beenden", "Quit"), () => _app.ExitApplication()));
    }

    private static string Shorten(string text, int length) => text.Length <= length ? text : text[..(length - 1)] + "…";

    private static NativeMenuItem Item(string header, Action action) => new(header) { Command = new RelayCommand(action) };

    /// <summary>Menu items run their action through a command (works on Windows and in the macOS menu bar).</summary>
    private sealed class RelayCommand(Action action) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => Ui.Post(action);
    }
}
