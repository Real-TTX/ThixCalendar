using MatCloud.Modules;
using ThixCalendar.Web.Hosting;

namespace ThixCalendar.CloudModule;

/// <summary>ThixCalendar's items are the general sync of app <c>calendar</c>: the store of ThixCalendar.Web on MatCloud's general sync.</summary>
internal sealed class CloudItemStore(IGeneralSync sync) : ICalendarItemStore
{
    public async Task<IReadOnlyList<CalendarStoredItem>> ReadAsync(long personId, string collection, string? keyPrefix, CancellationToken ct)
        => (await sync.ReadAsync(personId, CalendarModule.App, collection, keyPrefix, ct)).Select(ToStored).ToList();

    public async Task<CalendarStoredItem?> FindAsync(long personId, string collection, string key, CancellationToken ct)
        => (await sync.ReadAsync(personId, CalendarModule.App, collection, key, ct)).Where(i => i.Key == key).Select(ToStored).FirstOrDefault();

    public Task<IReadOnlyDictionary<string, string?>> HashesAsync(long personId, string collection, string? keyPrefix, CancellationToken ct)
        => sync.HashesAsync(personId, CalendarModule.App, collection, keyPrefix, ct);

    public Task PushAsync(CalendarActor writer, IReadOnlyList<CalendarItemChange> changes, CancellationToken ct)
        => sync.PushAsync(CloudActors.ToCloud(writer), CalendarModule.App,
            changes.Select(c => new ModuleSyncItem(c.Collection, c.Key, c.Data, c.ContentHash, c.UpdatedAt, c.IsDeleted)).ToList(), ct);

    public Task<long> LatestAsync(long personId, CancellationToken ct) => sync.LatestAsync(personId, CalendarModule.App, ct);

    public Task<long> WaitAsync(CalendarActor actor, long since, TimeSpan timeout, CancellationToken ct)
        => sync.WaitAsync(CloudActors.ToCloud(actor), CalendarModule.App, since, timeout, ct);

    private static CalendarStoredItem ToStored(ModuleSyncItem item) =>
        new(item.Collection, item.Key, item.Data, item.ContentHash, item.UpdatedAt.UtcDateTime, item.Source);
}
