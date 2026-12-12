using Microsoft.EntityFrameworkCore;
using ThixCalendar.Domain.Cloud;
using ThixCalendar.Domain.Models;
using ThixCalendar.Domain.Providers;
using ThixCalendar.Web.Data;
using ThixCalendar.Web.Hosting;

namespace ThixCalendar.Web.Business;

/// <summary>
/// The sync of one account the server keeps in step: a fresh access token from the kept sign-in (a new refresh token is kept at once), the calendars and
/// the events of the window from the provider, and only what changed goes into the items only the server writes (cloud-calendars, cloud-events; what the
/// provider no longer has becomes a tombstone), then the state into cloud-accounts. An account the user took back to the computers (or deleted) is let go:
/// its sign-in is forgotten, its items are removed.
/// </summary>
internal static class CalendarCloudSync
{
    /// <summary>The next sync of an account that needs a new sign-in: never (until it gets one).</summary>
    internal static readonly DateTime Never = new(9999, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>Syncs the connection now (the caller saves nothing; this does).</summary>
    public static async Task SyncAsync(CalendarStore store, CalendarKeys keys, CalendarConnection connection, CancellationToken ct)
    {
        var db = store.Db;
        db.ActingPersonId = connection.PersonId;
        var account = await CalendarItems.FindAsync<CalendarAccountItem>(store, connection.PersonId, CalendarCollections.Accounts, connection.Account, ct);
        if (account is null && connection.State == CalendarCloudState.Connecting && connection.UpdateDate > DateTime.UtcNow.AddMinutes(-15))
        {
            // Handed over just now: the item of the account may still be on its way from the device.
            connection.NextSync = DateTime.UtcNow.AddMinutes(1);
            await db.SaveChangesAsync(ct);
            return;
        }

        if (account is null || account.Data.SyncMode != CalendarSyncMode.Cloud || account.Data.Kind != connection.Kind)
        {
            await RemoveAsync(store, connection, ct);
            return;
        }

        if (connection.Kind == CalendarAccountKind.Ics)
        {
            connection.Url = account.Data.Url;
        }

        var now = DateTime.UtcNow;
        try
        {
            var provider = await ProviderAsync(db, keys, connection, ct);
            var items = await ChangesAsync(store, connection, provider, ct);
            await CalendarItems.PushAsync(store, CalendarActor.Server(connection.PersonId), items, ct);
            connection.State = CalendarCloudState.Ready;
            connection.Problem = string.Empty;
            connection.Failures = 0;
            connection.LastSync = now;
        }
        catch (ProviderException exception) when (exception.IsSignInExpired)
        {
            connection.State = CalendarCloudState.SignInRequired;
            connection.ProtectedToken = string.Empty;
            connection.Problem = Clip(exception.Message);
        }
        catch (ProviderException exception)
        {
            connection.State = connection.State == CalendarCloudState.Connecting && connection.Failures == 0 ? CalendarCloudState.Connecting : CalendarCloudState.Failing;
            connection.Failures++;
            connection.Problem = Clip(exception.Message);
            if (connection.Failures > 1)
            {
                connection.State = CalendarCloudState.Failing;
            }
        }

        connection.NextSync = connection.State switch
        {
            CalendarCloudState.SignInRequired => Never,
            CalendarCloudState.Ready => now.AddMinutes(await IntervalAsync(store, connection.PersonId, ct)),
            _ => now.AddMinutes(Math.Min(60, CalendarCollections.MinSyncMinutes << Math.Min(connection.Failures, 4))),
        };
        await db.SaveChangesAsync(ct);
        await WriteStateAsync(store, connection, ct);
    }

    /// <summary>The provider of the connection, signed in with a fresh access token.</summary>
    internal static async Task<ICalendarProvider> ProviderAsync(CalendarDb db, CalendarKeys keys, CalendarConnection connection, CancellationToken ct)
    {
        if (connection.Kind == CalendarAccountKind.Ics)
        {
            return new IcsProvider(connection.Url);
        }

        var profile = await keys.ProfileAsync(db, connection, ct)
                      ?? throw new ProviderException("Für Google fehlt dieser MatCloud die Registrierung von ThixCalendar – der Administrator richtet sie ein.");
        var refreshToken = keys.Unprotect(connection.ProtectedToken);
        if (refreshToken.Length == 0)
        {
            throw new ProviderException("Die Anmeldung fehlt – bitte neu anmelden.", isSignInExpired: true);
        }

        var tokens = await OAuthClient.RefreshAsync(profile, refreshToken, ct);
        if (tokens.RefreshToken is { Length: > 0 } rotated && rotated != refreshToken)
        {
            connection.ProtectedToken = keys.Protect(rotated);
            await db.SaveChangesAsync(ct); // the old one may be spent already: never lose the new one
        }

        var accessToken = tokens.AccessToken;
        Task<string> AccessToken(CancellationToken _) => Task.FromResult(accessToken);
        return connection.Kind == CalendarAccountKind.Microsoft ? new GraphProvider(AccessToken) : new GoogleProvider(AccessToken);
    }

    /// <summary>The calendars and events of the provider against the items of the account: only what differs.</summary>
    private static async Task<List<CalendarItemChange>> ChangesAsync(CalendarStore store, CalendarConnection connection, ICalendarProvider provider, CancellationToken ct)
    {
        var prefix = connection.Account + "/";
        var calendars = await provider.ListCalendarsAsync(ct);
        var items = new List<CalendarItemChange>();
        var known = await store.Items.HashesAsync(connection.PersonId, CalendarCollections.CloudCalendars, prefix, ct);
        var knownEvents = await store.Items.HashesAsync(connection.PersonId, CalendarCollections.CloudEvents, prefix, ct);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var seenEvents = new HashSet<string>(StringComparer.Ordinal);
        var from = DateTimeOffset.UtcNow.Date.AddDays(-CalendarCollections.WindowPastDays);
        var to = DateTimeOffset.UtcNow.Date.AddDays(CalendarCollections.WindowFutureDays + 1);
        foreach (var calendar in calendars)
        {
            var calendarKey = CalendarCollections.CalendarKey(connection.Account, calendar.RemoteId);
            if (!seen.Add(calendarKey))
            {
                continue;
            }

            Add(items, known, CalendarCollections.CloudCalendars, calendarKey, new CalendarCloudCalendar(
                connection.Account, calendar.RemoteId, calendar.Name, calendar.Color ?? CalendarColors.Default, calendar.IsReadOnly, calendar.IsPrimary,
                calendar.DefaultReminderMinutes));

            var info = new CalendarInfo
            {
                RemoteId = calendar.RemoteId,
                Name = calendar.Name,
                IsReadOnly = calendar.IsReadOnly,
                DefaultReminderMinutes = calendar.DefaultReminderMinutes,
            };
            foreach (var calendarEvent in await provider.ListEventsAsync(info, from, to, ct))
            {
                var eventKey = CalendarCollections.EventKey(calendarKey, calendarEvent.RemoteId);
                if (calendarEvent.RemoteId.Length > 0 && seenEvents.Add(eventKey))
                {
                    Add(items, knownEvents, CalendarCollections.CloudEvents, eventKey, CalendarItems.ToCloud(calendarKey, calendarEvent));
                }
            }
        }

        items.AddRange(known.Keys.Where(key => !seen.Contains(key)).Select(key => CalendarItems.Deleted(CalendarCollections.CloudCalendars, key)));
        items.AddRange(knownEvents.Keys.Where(key => !seenEvents.Contains(key)).Select(key => CalendarItems.Deleted(CalendarCollections.CloudEvents, key)));
        return items;
    }

    private static void Add<T>(List<CalendarItemChange> items, IReadOnlyDictionary<string, string?> known, string collection, string key, T data)
    {
        var item = CalendarItems.Item(collection, key, data);
        if (!known.TryGetValue(key, out var hash) || hash != item.ContentHash)
        {
            items.Add(item);
        }
    }

    /// <summary>Lets an account go: forgets its sign-in and removes everything the server wrote for it.</summary>
    internal static async Task RemoveAsync(CalendarStore store, CalendarConnection connection, CancellationToken ct)
    {
        var prefix = connection.Account + "/";
        var person = connection.PersonId;
        var gone = new List<CalendarItemChange>();
        if (await store.Items.FindAsync(person, CalendarCollections.CloudAccounts, connection.Account, ct) is not null)
        {
            gone.Add(CalendarItems.Deleted(CalendarCollections.CloudAccounts, connection.Account));
        }

        foreach (var collection in new[] { CalendarCollections.CloudCalendars, CalendarCollections.CloudEvents })
        {
            gone.AddRange((await CalendarItems.KeysAsync(store, person, collection, prefix, ct)).Select(key => CalendarItems.Deleted(collection, key)));
        }

        store.Db.Connections.Remove(connection);
        await store.Db.SaveChangesAsync(ct);
        await CalendarItems.PushAsync(store, CalendarActor.Server(person), gone, ct);
    }

    /// <summary>The state of the account for the devices and the pages; written when it changed (and the time of the last sync at most every hour).</summary>
    internal static async Task WriteStateAsync(CalendarStore store, CalendarConnection connection, CancellationToken ct)
    {
        var state = new CalendarCloudAccount(connection.Kind, connection.UserName, connection.State,
            connection.LastSync is { } last ? new DateTimeOffset(DateTime.SpecifyKind(last, DateTimeKind.Utc)) : null, connection.Problem);
        var current = await CalendarItems.FindAsync<CalendarCloudAccount>(store, connection.PersonId, CalendarCollections.CloudAccounts, connection.Account, ct);
        if (current is not null && current.Data with { LastSync = null } == state with { LastSync = null } &&
            (current.Data.LastSync is null) == (state.LastSync is null) &&
            (state.LastSync is null || state.LastSync - current.Data.LastSync < TimeSpan.FromHours(1)))
        {
            return;
        }

        await CalendarItems.PushAsync(store, CalendarActor.Server(connection.PersonId),
            [CalendarItems.Item(CalendarCollections.CloudAccounts, connection.Account, state)], ct);
    }

    /// <summary>The sync interval the user chose in ThixCalendar (at least <see cref="CalendarCollections.MinSyncMinutes"/>).</summary>
    private static async Task<int> IntervalAsync(CalendarStore store, long personId, CancellationToken ct)
    {
        var settings = await CalendarItems.FindAsync<CalendarSettingsItem>(store, personId, CalendarCollections.Settings, CalendarCollections.SettingsKey, ct);
        return Math.Max(CalendarCollections.MinSyncMinutes, settings?.Data.SyncIntervalMinutes ?? 15);
    }

    private static string Clip(string text) => text.Length <= 500 ? text : text[..500];
}
