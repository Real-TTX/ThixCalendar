using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ThixCalendar.Domain.Cloud;
using ThixCalendar.Domain.Models;
using ThixCalendar.Web.Data;
using ThixCalendar.Web.Hosting;
using ThixCalendar.Web.Items;

namespace ThixCalendar.Web.Business;

/// <summary>
/// What the business layer works on, for one request or one round of the worker: ThixCalendar's own tables (<see cref="Db"/>) and its items in the
/// host's sync (<see cref="Items"/>). Scoped; the host gives the item store, the library the database.
/// </summary>
public sealed class CalendarStore(CalendarDb db, ICalendarItemStore items)
{
    public CalendarDb Db { get; } = db;

    public ICalendarItemStore Items { get; } = items;
}

/// <summary>A live item of ThixCalendar's sync, its data read.</summary>
public sealed record CalendarRow<T>(string Key, T Data, DateTime UpdatedDate, string? Source, string Hash);

/// <summary>
/// The items of ThixCalendar in the host's sync: reading them for one person and writing them through <see cref="ICalendarItemStore.PushAsync"/>, so every
/// device of ThixCalendar sees a change at once. The JSON is ThixCalendar's (<see cref="CalendarJson.Options"/>).
/// </summary>
internal static class CalendarItems
{
    public static async Task<List<CalendarRow<T>>> ReadAsync<T>(CalendarStore store, long personId, string collection, CancellationToken ct)
    {
        var rows = await store.Items.ReadAsync(personId, collection, null, ct);
        return rows.Select(Read<T>).OfType<CalendarRow<T>>().ToList();
    }

    public static async Task<CalendarRow<T>?> FindAsync<T>(CalendarStore store, long personId, string collection, string key, CancellationToken ct)
    {
        var row = await store.Items.FindAsync(personId, collection, key, ct);
        return row is null ? null : Read<T>(row);
    }

    /// <summary>The keys of the live items of a collection (with a key prefix).</summary>
    public static async Task<IReadOnlyList<string>> KeysAsync(CalendarStore store, long personId, string collection, string? prefix, CancellationToken ct)
        => (await store.Items.HashesAsync(personId, collection, prefix, ct)).Keys.ToList();

    public static CalendarRow<T>? Read<T>(CalendarStoredItem row)
    {
        try
        {
            return row.Data is null || JsonSerializer.Deserialize<T>(row.Data, CalendarJson.Options) is not { } data
                ? null
                : new CalendarRow<T>(row.Key, data, row.UpdatedAt, row.Source, row.ContentHash ?? Hash(row.Data));
        }
        catch (JsonException)
        {
            return null; // an item of a newer ThixCalendar this server does not understand: left alone
        }
    }

    public static CalendarItemChange Item<T>(string collection, string key, T data)
    {
        var json = JsonSerializer.Serialize(data, CalendarJson.Options);
        return new CalendarItemChange(collection, key, json, Hash(json), DateTimeOffset.UtcNow);
    }

    public static CalendarItemChange Deleted(string collection, string key) => new(collection, key, null, null, DateTimeOffset.UtcNow, IsDeleted: true);

    /// <summary>Pushes the items (the host splits them into batches; the devices wake after each).</summary>
    public static Task PushAsync(CalendarStore store, CalendarActor actor, IReadOnlyList<CalendarItemChange> items, CancellationToken ct)
        => items.Count == 0 ? Task.CompletedTask : store.Items.PushAsync(actor, items, ct);

    public static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    /// <summary>A new key as ThixCalendar makes them (accounts, own calendars and events).</summary>
    public static string NewKey() => Guid.NewGuid().ToString("N");

    // ===== events: the provider's shape and the cloud's =====

    public static CalendarCloudEvent ToCloud(string calendarKey, CalendarEvent e) => new()
    {
        Calendar = calendarKey,
        RemoteId = e.RemoteId,
        Title = e.Title,
        Start = e.Start.ToUniversalTime(),
        End = e.End.ToUniversalTime(),
        IsAllDay = e.IsAllDay,
        Location = e.Location,
        Description = e.Description,
        MeetingUrl = e.MeetingUrl,
        WebLink = e.WebLink,
        Organizer = e.Organizer,
        ReminderMinutes = e.ReminderMinutes,
        Status = (CalendarEventStatus)(int)e.Status,
        Response = (CalendarResponse)(int)e.Response,
        IsRecurring = e.IsRecurring,
    };

    public static CalendarEvent FromCloud(CalendarCloudEvent e) => new()
    {
        RemoteId = e.RemoteId,
        Title = e.Title,
        Start = e.Start,
        End = e.End,
        IsAllDay = e.IsAllDay,
        Location = e.Location,
        Description = e.Description,
        MeetingUrl = e.MeetingUrl,
        WebLink = e.WebLink,
        Organizer = e.Organizer,
        ReminderMinutes = e.ReminderMinutes,
        Status = (EventStatus)(int)e.Status,
        Response = (ResponseStatus)(int)e.Response,
        IsRecurring = e.IsRecurring,
    };

    /// <summary>Only the person themselves: their browser or a device of ThixCalendar (a guest app reaches the items through the host's sync only).</summary>
    public static void RequireOwnApp(CalendarActor actor)
    {
        if (!actor.IsOwnApp)
        {
            throw new CalendarNotAllowedException("Dieses Gerät darf diese Daten nicht lesen.");
        }
    }

    public static void RequireBrowser(CalendarActor actor)
    {
        if (!actor.IsBrowser)
        {
            throw new CalendarNotAllowedException("Nur im Browser.");
        }
    }
}
