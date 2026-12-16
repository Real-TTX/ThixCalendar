using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using ThixCalendar.Controls;
using ThixCalendar.Core.Business;
using ThixCalendar.Core.Infrastructure;
using MatDesktop;

namespace ThixCalendar.Dialogs;

/// <summary>
/// Shown at start when ThixCalendar crashed or hung last time (<see cref="ProblemReports"/>): what happened, the whole report
/// to read and copy, the log folder. Several reports: the newest one, the others are named.
/// </summary>
public sealed class ProblemReportDialog : MatWindow
{
    private ProblemReportDialog(IReadOnlyList<ProblemReport> reports)
    {
        var report = reports[^1];
        Title = report.IsHang ? T("ThixCalendar hat nicht reagiert", "ThixCalendar stopped responding") : T("ThixCalendar wurde unerwartet beendet", "ThixCalendar quit unexpectedly");
        Width = 640;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;
        this[!BackgroundProperty] = this.GetResourceObservable("Mat.Surface").ToBinding();

        var heading = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal,
            Spacing = 10,
            Margin = new Thickness(0, 0, 0, 8),
            Children =
            {
                new MatIcon { Icon = "alert", Size = 22, Foreground = Ui.Brush(report.IsHang ? "Mat.Warning" : "Mat.Danger") },
                new TextBlock { Text = Title, FontSize = 17, FontWeight = FontWeight.SemiBold, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center },
            },
        };

        var others = reports.Count - 1;
        var intro = new TextBlock
        {
            Text = F("Am {0} um {1} Uhr. Der Bericht unten hilft, die Ursache zu finden – kopiere ihn oder öffne den Protokollordner.",
                       "On {0} at {1}. The report below helps to find the cause – copy it or open the log folder.", report.Time.ToString("d", Ui.Culture), Ui.Time(report.Time)) +
                   (others == 0 ? "" : others == 1
                       ? T(" Dazu ein weiterer Bericht seit dem letzten Start.", " Plus one more report since the last start.")
                       : F(" Dazu {0} weitere Berichte seit dem letzten Start.", " Plus {0} more reports since the last start.", others)),
            TextWrapping = TextWrapping.Wrap,
            Foreground = Ui.Brush("Mat.TextMuted"),
            Margin = new Thickness(0, 0, 0, 12),
        };

        var details = new TextBox
        {
            Text = report.Text,
            IsReadOnly = true,
            TextWrapping = TextWrapping.NoWrap,
            AcceptsReturn = true,
            FontFamily = new FontFamily("Cascadia Mono, Consolas, Menlo, monospace"),
            FontSize = 12,
            Height = 280,
            Margin = new Thickness(0, 0, 0, 18),
        };
        ScrollViewer.SetHorizontalScrollBarVisibility(details, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
        AutomationProperties.SetName(details, T("Bericht", "Report"));

        var copy = new Button { Content = new IconLabel { Icon = "copy", Text = T("Bericht kopieren", "Copy report") }, Theme = Ui.Theme("MatButton.Primary") };
        copy.Click += async (_, _) =>
        {
            if (Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(report.Text);
                ((IconLabel)copy.Content!).Text = T("Kopiert", "Copied");
            }
        };

        var folder = new Button { Content = new IconLabel { Icon = "external", Text = T("Protokollordner öffnen", "Open log folder") } };
        folder.Click += (_, _) => Ui.OpenExternal(AppPaths.LogDirectory);

        var close = new Button { Content = new IconLabel { Icon = "x", Text = T("Schließen", "Close") }, IsCancel = true, IsDefault = true };
        close.Click += (_, _) => Close();

        Content = new StackPanel
        {
            Margin = new Thickness(24, 22),
            Children = { heading, intro, details, new ActionBar { Children = { copy, folder, close } } },
        };
    }

    /// <summary>Shows the reports of the last run, if there are any (start-up); returns the dialog (null: nothing to say).</summary>
    public static ProblemReportDialog? ShowUnseen()
    {
        var reports = ProblemReports.TakeUnseen();
        if (reports.Count == 0)
        {
            return null;
        }

        var dialog = new ProblemReportDialog(reports);
        dialog.Show();
        return dialog;
    }
}
