using Avalonia;
using Avalonia.Controls;
using MatDesktop;

namespace ThixCalendar;

internal static class Program
{
    /// <summary>
    /// One program for everything (App decides): the application and - on Windows - its setup.
    /// The application ends through "Beenden" (tray / menu bar) – when its window closes only with "Anwendung ins Tray minimieren"
    /// off (TrayBehavior): with it on, the reminders keep coming while the window is closed.
    /// </summary>
    [STAThread]
    public static int Main(string[] args)
    {
        // "Jetzt neu starten" of the setting Sprache: wait until the old process has ended, so this one is the first instance.
        args = MatDesktop.MatRestart.WaitForPrevious(args);

        // First of all: no error ends ThixCalendar without a report (and on Windows a message box).
        ThixCalendar.Core.Infrastructure.ProblemReports.Install(showMessageBox: !args.Contains(SelfTest.Argument));

        // The self test works in a fresh folder of its own (before anything reads the data folder).
        if (args.Contains(SelfTest.Argument))
        {
            Environment.SetEnvironmentVariable(ThixCalendar.Core.Infrastructure.AppPaths.DataDirectoryVariable,
                Path.Combine(Path.GetTempPath(), "thixcalendar-self-test", Guid.NewGuid().ToString("N")));
        }

        // A Mac opens no window while its display sleeps (Avalonia cannot start): the start waits until somebody wakes it.
        MatDesktop.MatDisplay.WaitUntilOn(args);
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, ShutdownMode.OnExplicitShutdown);
    }

    /// <summary>Also used by the XAML previewer.</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .UseMatFonts()
            // "Anwendung ins Tray minimieren" on: it starts in the menu bar only, the Dock shows it while its window is open (TrayBehavior);
            // off: an ordinary app in the Dock.
            // macOS: the menu of the program has its own items in German (ausblenden, beenden …), MatAppMenu reads DisableDefaultApplicationMenuItems;
            // not UseMatAppMenu(): Avalonia keeps only the last MacOSPlatformOptions
            .With(new MacOSPlatformOptions { ShowInDock = !ThixCalendar.Core.Business.SettingsService.Get().MinimizeToTray, DisableDefaultApplicationMenuItems = true })
            .With(new Win32PlatformOptions { OverlayPopups = true })
            .LogToTrace();
}
