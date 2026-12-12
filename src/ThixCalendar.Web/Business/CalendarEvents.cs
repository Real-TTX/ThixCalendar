using Microsoft.EntityFrameworkCore;
using ThixCalendar.Domain.Cloud;
using ThixCalendar.Domain.Models;
using ThixCalendar.Domain.Providers;
using ThixCalendar.Web.Data;
using ThixCalendar.Web.Hosting;

namespace ThixCalendar.Web.Business;

/// <summary>
/// Changes events. Of an account MatCloud keeps in step (cloud-events): at the provider first, then what the provider stored goes into the items – the
/// same rule as in ThixCalendar ("the providers are the truth"). Of an own calendar (events): straight into the items of the general sync.
/// </summary>
public static class CalendarEvents
{
    public const int MaxTitleLength = 500;
    public const int MaxTextLength = 100_000;

    /// <summary>A device of ThixCalendar (or the browser) changes an event of an account MatCloud keeps in step.</summary>
    public static async Task<Outcome<CalendarEventChangeResult>> ChangeCloudAsync(CalendarStore store, CalendarKeys keys, CalendarActor actor, CalendarEventChange? change,
        CancellationToken ct)
    {
        CalendarItems.RequireOwnApp(actor);

        if (change is null || (change.Event is null && change.Data is null) || (!change.Delete && change.Data is null))
        {
            return Outcome<CalendarEventChangeResult>.Fail("Der Termin fehlt.", "data");
        }

        var existing = change.Event is null ? null
            : await CalendarItems.FindAsync<CalendarCloudEvent>(store, actor.PersonId, CalendarCollections.CloudEvents, change.Event, ct);
        if (change.Event is not null && existing is null)
        {
            return Outcome<CalendarEventChangeResult>.Missing();
        }

        if (!change.Delete && Validate(change.Data!) is { } problem)
        {
            return Outcome<CalendarEventChangeResult>.Fail(problem.Message, problem.Field);
        }

        var calendarKey = change.Data?.Calendar is { Length: > 0 } target && !change.Delete ? target : existing!.Data.Calendar;
        var calendar = await CalendarItems.FindAsync<CalendarCloudCalendar>(store, actor.PersonId, CalendarCollections.CloudCalendars, calendarKey, ct);
        var account = calendarKey.Split('/')[0];
        var connection = await store.Db.Connections.FirstOrDefaultAsync(c => c.PersonId == actor.PersonId && c.Account == account, ct);
        if (calendar is null || connection is null)
        {
            return Outcome<CalendarEventChangeResult>.Fail("MatCloud hält diesen Kalender nicht (mehr) – das Konto läuft über die Computer.", "calendar");
        }

        if (connection.State == CalendarCloudState.SignInRequired)
        {
            return Outcome<CalendarEventChangeResult>.Fail("Das Konto braucht eine neue Anmeldung, bevor sich Termine ändern lassen.", "calendar");
        }

        if (calendar.Data.IsReadOnly || connection.Kind == CalendarAccountKind.Ics)
        {
            return Outcome<CalendarEventChangeResult>.Fail("Dieser Kalender lässt sich nur lesen.", "calendar");
        }

        store.Db.ActingPersonId = actor.PersonId;
        try
        {
            var provider = await CalendarCloudSync.ProviderAsync(store.Db, keys, connection, ct);
            var info = Info(calendar.Data);
            var server = CalendarActor.Server(actor.PersonId);
            if (change.Delete)
            {
                await provider.DeleteEventAsync(info, CalendarItems.FromCloud(existing!.Data), ct);
                await CalendarItems.PushAsync(store, server, [CalendarItems.Deleted(CalendarCollections.CloudEvents, existing.Key)], ct);
                return Outcome<CalendarEventChangeResult>.Success(new CalendarEventChangeResult(existing.Key, null));
            }

            var wanted = CalendarItems.FromCloud(change.Data! with { Calendar = calendarKey });
            CalendarEvent stored;
            var items = new List<CalendarItemChange>();
            if (existing is null)
            {
                stored = await provider.CreateEventAsync(info, wanted with { RemoteId = string.Empty }, ct);
            }
            else if (existing.Data.Calendar != calendarKey)
            {
                // Into another calendar: created there, then removed from the old one (the providers cannot move between calendars of every kind).
                stored = await provider.CreateEventAsync(info, wanted with { RemoteId = string.Empty }, ct);
                var oldCalendar = await CalendarItems.FindAsync<CalendarCloudCalendar>(store, actor.PersonId, CalendarCollections.CloudCalendars, existing.Data.Calendar, ct);
                if (oldCalendar is not null)
                {
                    await provider.DeleteEventAsync(Info(oldCalendar.Data), CalendarItems.FromCloud(existing.Data), ct);
                }

                items.Add(CalendarItems.Deleted(CalendarCollections.CloudEvents, existing.Key));
            }
            else
            {
                stored = await provider.UpdateEventAsync(info, CalendarItems.FromCloud(existing.Data), wanted with { RemoteId = existing.Data.RemoteId }, ct);
            }

            var key = CalendarCollections.EventKey(calendarKey, stored.RemoteId);
            if (existing is not null && existing.Key != key && !items.Any(i => i.Key == existing.Key))
            {
                items.Add(CalendarItems.Deleted(CalendarCollections.CloudEvents, existing.Key));
            }

            var data = CalendarItems.ToCloud(calendarKey, stored);
            items.Add(CalendarItems.Item(CalendarCollections.CloudEvents, key, data));
            await CalendarItems.PushAsync(store, server, items, ct);
            return Outcome<CalendarEventChangeResult>.Success(new CalendarEventChangeResult(key, data));
        }
        catch (ProviderException exception)
        {
            if (exception.IsSignInExpired)
            {
                connection.State = CalendarCloudState.SignInRequired;
                connection.ProtectedToken = string.Empty;
                connection.Problem = exception.Message;
                connection.NextSync = CalendarCloudSync.Never;
                await store.Db.SaveChangesAsync(ct);
                await CalendarCloudSync.WriteStateAsync(store, connection, ct);
            }

            return Outcome<CalendarEventChangeResult>.Fail(exception.Message, "data");
        }
    }

    /// <summary>The browser saves an event of an own calendar ("Eigene Kalender"): <paramref name="key"/> null creates one.</summary>
    public static async Task<Outcome<string>> SaveOwnAsync(CalendarStore store, CalendarActor actor, string? key, CalendarEventItem data, CancellationToken ct)
    {
        CalendarItems.RequireBrowser(actor);
        var calendar = await CalendarItems.FindAsync<CalendarCalendarItem>(store, actor.PersonId, CalendarCollections.Calendars, data.Calendar, ct);
        var account = calendar is null ? null
            : await CalendarItems.FindAsync<CalendarAccountItem>(store, actor.PersonId, CalendarCollections.Accounts, data.Calendar.Split('/')[0], ct);
        if (account?.Data.Kind != CalendarAccountKind.Local)
        {
            return Outcome<string>.Fail("Den Kalender gibt es nicht.", "Calendar");
        }

        if (Validate(data.Title, data.Start, data.End, data.Location, data.Description) is { } problem)
        {
            return Outcome<string>.Fail(problem.Message, problem.Field);
        }

        if (key is not null && await CalendarItems.FindAsync<CalendarEventItem>(store, actor.PersonId, CalendarCollections.Events, key, ct) is null)
        {
            return Outcome<string>.Missing();
        }

        key ??= CalendarItems.NewKey();
        var meeting = MeetingLinks.Find(data.Location, data.Description);
        await CalendarItems.PushAsync(store, actor, [CalendarItems.Item(CalendarCollections.Events, key, data with
        {
            Start = data.Start.ToUniversalTime(),
            End = data.End.ToUniversalTime(),
            MeetingUrl = data.MeetingUrl.Length > 0 ? data.MeetingUrl : meeting,
        })], ct);
        return Outcome<string>.Success(key);
    }

    public static async Task<Outcome> DeleteOwnAsync(CalendarStore store, CalendarActor actor, string key, CancellationToken ct)
    {
        CalendarItems.RequireBrowser(actor);
        if (await CalendarItems.FindAsync<CalendarEventItem>(store, actor.PersonId, CalendarCollections.Events, key, ct) is null)
        {
            return Outcome.Missing();
        }

        await CalendarItems.PushAsync(store, actor, [CalendarItems.Deleted(CalendarCollections.Events, key)], ct);
        return Outcome.Success();
    }

    public static (string Message, string Field)? Validate(CalendarCloudEvent data) =>
        Validate(data.Title, data.Start, data.End, data.Location, data.Description);

    public static (string Message, string Field)? Validate(string title, DateTimeOffset start, DateTimeOffset end, string location, string description)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return ("Der Titel fehlt.", "Title");
        }

        if (title.Length > MaxTitleLength)
        {
            return ($"Der Titel hat höchstens {MaxTitleLength} Zeichen.", "Title");
        }

        if (end < start)
        {
            return ("Das Ende liegt vor dem Beginn.", "End");
        }

        if (location.Length > MaxTitleLength)
        {
            return ($"Der Ort hat höchstens {MaxTitleLength} Zeichen.", "Location");
        }

        return description.Length > MaxTextLength ? ($"Die Notizen haben höchstens {MaxTextLength / 1000}.000 Zeichen.", "Description") : null;
    }

    private static CalendarInfo Info(CalendarCloudCalendar calendar) => new()
    {
        RemoteId = calendar.RemoteId,
        Name = calendar.Name,
        IsReadOnly = calendar.IsReadOnly,
        IsPrimary = calendar.IsPrimary,
        DefaultReminderMinutes = calendar.DefaultReminderMinutes,
    };

}
