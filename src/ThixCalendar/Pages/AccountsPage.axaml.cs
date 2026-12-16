using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using ThixCalendar.Controls;
using ThixCalendar.Core.Business;
using ThixCalendar.Core.Models;
using ThixCalendar.Dialogs;
using MatDesktop;

namespace ThixCalendar.Pages;

/// <summary>
/// The accounts with their state. Adding an online account opens the provider's sign-in in the browser
/// (<see cref="SignInDialog"/> waits for it); an ICS subscription or a local calendar opens the account editor.
/// </summary>
public partial class AccountsPage : UserControl, IRefreshable
{
    private static string[] Kinds => [T("Alle Arten", "All kinds"), "Microsoft 365", T("Google Kalender", "Google Calendar"), T("ICS-Abo", "ICS subscription"), T("Eigene Kalender", "Own calendars")];
    private static string[] Sorts => [T("Name", "Name"), T("Art", "Kind"), T("Letzte Synchronisierung", "Last sync")];

    public AccountsPage()
    {
        InitializeComponent();
        KindFilter.ItemsSource = Kinds;
        KindFilter.SelectedIndex = 0;
        SortChoice.ItemsSource = Sorts;
        SortChoice.SelectedIndex = 0;
        SearchBox.TextChanged += (_, _) => Refresh();
        KindFilter.SelectionChanged += (_, _) => Refresh();
        SortChoice.SelectionChanged += (_, _) => Refresh();
        AccountList.SelectionChanged += (_, _) => RefreshActions();
        AccountList.DoubleTapped += (_, e) =>
        {
            if (e.Source is Visual visual && visual.FindAncestorOfType<ListBoxItem>() is not null)
            {
                EditSelected();
            }
        };
        AccountList.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                EditSelected();
            }
        };
        Refresh();
    }

    private MainWindow? Window => Ui.WindowOf(this) as MainWindow;

    private CalendarAccount? Selected => (AccountList.SelectedItem as Control)?.Tag as CalendarAccount;

    public void Refresh()
    {
        if (KindFilter.SelectedIndex < 0 || SortChoice.SelectedIndex < 0)
        {
            return;
        }

        var all = AccountService.List();
        var calendars = CalendarService.Calendars();
        var words = (SearchBox.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var kind = KindFilter.SelectedIndex switch
        {
            1 => AccountKind.Microsoft,
            2 => AccountKind.Google,
            3 => AccountKind.Ics,
            4 => AccountKind.Local,
            _ => (AccountKind?)null,
        };
        var accounts = all
            .Where(account => kind is null || account.Kind == kind)
            .Where(account => words.All(word => account.Name.Contains(word, StringComparison.CurrentCultureIgnoreCase) ||
                                                account.UserName.Contains(word, StringComparison.CurrentCultureIgnoreCase) ||
                                                account.Url.Contains(word, StringComparison.OrdinalIgnoreCase)));
        accounts = SortChoice.SelectedIndex switch
        {
            1 => accounts.OrderBy(account => account.Kind).ThenBy(account => account.Name, StringComparer.CurrentCultureIgnoreCase),
            2 => accounts.OrderByDescending(account => account.LastSync),
            _ => accounts.OrderBy(account => account.Name, StringComparer.CurrentCultureIgnoreCase),
        };

        var keep = Selected?.Id;
        var rows = accounts.Select(account => Row(account, calendars.Count(calendar => calendar.AccountId == account.Id))).ToList();
        AccountList.ItemsSource = rows;
        AccountList.SelectedItem = rows.FirstOrDefault(row => (row.Tag as CalendarAccount)?.Id == keep) ?? rows.FirstOrDefault();
        EmptyCard.IsVisible = all.Count == 0;
        AccountList.IsVisible = all.Count > 0;
        CountText.Text = all.Count == 1 ? T("1 Konto", "1 account") : F("{0} Konten", "{0} accounts", all.Count);
        RefreshActions();
    }

    private static Control Row(CalendarAccount account, int calendarCount)
    {
        var mark = new AccountMark { Kind = account.Kind, Width = 26, Height = 26, Margin = new Thickness(4, 0, 16, 0) };
        var subtitle = account.Kind switch
        {
            AccountKind.Ics => account.Url,
            AccountKind.Local => T("Nur auf diesem Computer", "Only on this computer"),
            _ => account.UserName,
        };
        var names = new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = account.Name, FontSize = 15, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = $"{account.KindName} · {subtitle}", FontSize = 12.5, Foreground = Ui.Brush("Mat.TextMuted"), TextTrimming = TextTrimming.CharacterEllipsis },
            },
        };
        var (stateText, stateBrush, stateIcon) = account.State switch
        {
            AccountState.SignedOut => (T("Abgemeldet – neu anmelden", "Signed out – sign in again"), "Mat.Danger", "alert"),
            AccountState.Error => (T("Nicht erreichbar", "Not reachable"), "Mat.Warning", "alert"),
            AccountState.New => (T("Wird eingerichtet …", "Setting up …"), "Mat.Accent", "refresh"),
            _ => (account.Kind == AccountKind.Local ? T("Bereit", "Ready") : account.LastSync is { } last ? F("Synchronisiert {0}", "Synced {0}", Ui.FormatDateTime(last)) : T("Bereit", "Ready"), "Mat.Success", "check-circle"),
        };
        var state = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(16, 0, 8, 0),
            Children =
            {
                new MatIcon { Icon = stateIcon, Size = 15, Foreground = Ui.Brush(stateBrush) },
                new TextBlock { Text = stateText, FontSize = 13, Foreground = Ui.Brush(stateBrush), VerticalAlignment = VerticalAlignment.Center },
            },
        };
        if (account.LastError.Length > 0)
        {
            ToolTip.SetTip(state, account.LastError);
        }

        var count = new TextBlock
        {
            Text = calendarCount == 1 ? T("1 Kalender", "1 calendar") : F("{0} Kalender", "{0} calendars", calendarCount),
            FontSize = 13,
            Foreground = Ui.Brush("Mat.TextMuted"),
            VerticalAlignment = VerticalAlignment.Center,
            Width = 90,
            TextAlignment = TextAlignment.Right,
        };
        DockPanel.SetDock(mark, Dock.Left);
        DockPanel.SetDock(count, Dock.Right);
        DockPanel.SetDock(state, Dock.Right);
        return new Border
        {
            Classes = { "row" },
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(12, 12),
            Margin = new Thickness(0, 0, 0, 6),
            Child = new DockPanel { Children = { mark, count, state, names } },
            Tag = account,
        };
    }

    private void RefreshActions()
    {
        var account = Selected;
        EditButton.IsEnabled = account is not null;
        RemoveButton.IsEnabled = account is not null;
        SyncButton.IsVisible = account is { Kind: not AccountKind.Local };
        ReconnectButton.IsVisible = account is { IsOnline: true };
        ReconnectButton.Theme = account?.State == AccountState.SignedOut ? Ui.Theme("MatButton.Warning") : null;
    }

    private void EditSelected()
    {
        if (Selected is { } account)
        {
            Window?.OpenAccount(account.Id);
        }
    }

    private async Task AddOnlineAsync(AccountKind kind)
    {
        if (Window is not { } window)
        {
            return;
        }

        Message.Hide();
        var account = await SignInDialog.RunAsync(window, kind, null);
        if (account is not null)
        {
            var calendarCount = CalendarService.Calendars().Count(calendar => calendar.AccountId == account.Id);
            Message.Show(calendarCount == 1
                ? F("„{0}“ ist verbunden (1 Kalender).", "“{0}” is connected (1 calendar).", account.Name)
                : F("„{0}“ ist verbunden ({1} Kalender).", "“{0}” is connected ({1} calendars).", account.Name, calendarCount), InfoSeverity.Success);
            Refresh();
        }
    }

    private async void OnAddMicrosoftClick(object? sender, RoutedEventArgs e) => await AddOnlineAsync(AccountKind.Microsoft);

    private async void OnAddGoogleClick(object? sender, RoutedEventArgs e) => await AddOnlineAsync(AccountKind.Google);

    private void OnAddIcsClick(object? sender, RoutedEventArgs e) => Window?.OpenAccount(null, AccountKind.Ics);

    private void OnAddLocalClick(object? sender, RoutedEventArgs e) => Window?.OpenAccount(null, AccountKind.Local);

    private void OnEditClick(object? sender, RoutedEventArgs e) => EditSelected();

    private async void OnReconnectClick(object? sender, RoutedEventArgs e)
    {
        if (Selected is { IsOnline: true } account && Window is { } window && await SignInDialog.RunAsync(window, account.Kind, account.Id) is { } done)
        {
            Message.Show(F("„{0}“ ist wieder angemeldet.", "“{0}” is signed in again.", done.Name), InfoSeverity.Success);
            Refresh();
        }
    }

    private async void OnSyncClick(object? sender, RoutedEventArgs e)
    {
        if (Selected is not { } account)
        {
            return;
        }

        SyncButton.IsEnabled = false;
        try
        {
            await SyncService.SyncAccountAsync(account.Id);
            var after = AccountService.Get(account.Id);
            Message.Show(after?.State == AccountState.Ok ? F("„{0}“ ist synchronisiert.", "“{0}” is synced.", account.Name) : after?.LastError ?? "", after?.State == AccountState.Ok ? InfoSeverity.Success : InfoSeverity.Warning);
        }
        finally
        {
            SyncButton.IsEnabled = true;
            Refresh();
        }
    }

    private async void OnRemoveClick(object? sender, RoutedEventArgs e)
    {
        if (Selected is not { } account || Window is not { } window)
        {
            return;
        }

        var text = account.Kind == AccountKind.Local
            ? F("„{0}“ und alle seine Termine werden gelöscht. Das lässt sich nicht rückgängig machen.", "“{0}” and all its events will be deleted. This cannot be undone.", account.Name)
            : F("„{0}“ wird von diesem Computer entfernt (Kalender, Termine, Anmeldung). Bei {1} selbst bleibt alles, wie es ist.", "“{0}” will be removed from this computer (calendars, events, sign-in). At {1} itself everything stays as it is.", account.Name, account.KindName);
        if (!await ConfirmDialog.AskAsync(window, T("Konto entfernen?", "Remove account?"), text, T("Entfernen", "Remove"), isDestructive: true))
        {
            return;
        }

        try
        {
            AccountService.Remove(account.Id);
            Message.Show(F("„{0}“ wurde entfernt.", "“{0}” was removed.", account.Name), InfoSeverity.Success);
        }
        catch (BusinessException exception)
        {
            Message.Show(exception.Message, InfoSeverity.Error);
        }

        Refresh();
    }
}
