using MatCloud.Modules;
using ThixCalendar.Web.Hosting;

namespace ThixCalendar.CloudModule;

/// <summary>
/// ThixCalendar's items are the general sync of app <c>calendar</c>: the store of ThixCalendar.Web on MatCloud's <see cref="IGeneralSync"/>. MatCloud
/// gives a collection whole (live items only); a key prefix is filtered here. The server's writes are marked "MatCloud" (an actor without a device).
/// </summary>
internal sealed class CloudItemStore(IGeneralSync sync) : ICalendarItemStore
{
    public async Task<IReadOnlyList<CalendarStoredItem>> ReadAsync(long personId, string collection, string? keyPrefix, CancellationToken ct)
        => (await LiveAsync(personId, collection, keyPrefix, ct)).Select(ToStored).ToList();

    public async Task<CalendarStoredItem?> FindAsync(long personId, string collection, string key, CancellationToken ct)
        => (await LiveAsync(personId, collection, null, ct)).Where(i => i.Key == key).Select(ToStored).FirstOrDefault();

    public async Task<IReadOnlyDictionary<string, string?>> HashesAsync(long personId, string collection, string? keyPrefix, CancellationToken ct)
        => (await LiveAsync(personId, collection, keyPrefix, ct)).ToDictionary(i => i.Key, i => i.ContentHash, StringComparer.Ordinal);

    public async Task PushAsync(CalendarActor writer, IReadOnlyList<CalendarItemChange> changes, CancellationToken ct)
    {
        var actor = CloudActors.ToCloud(writer);
        foreach (var batch in changes.Chunk(MaxBatchSize))
        {
            await sync.PushAsync(actor, CalendarModule.App,
                batch.Select(c => new SyncEntry(c.Collection, c.Key, c.Data, c.ContentHash, c.UpdatedAt, c.IsDeleted)).ToList(), ct);
        }
    }

    public Task<long> LatestAsync(long personId, CancellationToken ct) => sync.LatestAsync(personId, CalendarModule.App, ct);

    public Task<long> WaitAsync(CalendarActor actor, long since, TimeSpan timeout, CancellationToken ct)
        => sync.WaitAsync(CloudActors.ToCloud(actor), CalendarModule.App, since, timeout, ct);

    /// <summary>The batch of a device push (MatCloud.Contract SyncContract.MaxBatchSize): every batch wakes the devices, as the module did before.</summary>
    internal const int MaxBatchSize = 200;

    private async Task<IEnumerable<SyncEntry>> LiveAsync(long personId, string collection, string? keyPrefix, CancellationToken ct)
        => (await sync.ItemsAsync(new Actor(personId, false), CalendarModule.App, collection, ct))
            .Where(i => !i.IsDeleted && (keyPrefix is null || i.Key.StartsWith(keyPrefix, StringComparison.Ordinal)));

    private static CalendarStoredItem ToStored(SyncEntry item) =>
        new(item.Collection, item.Key, item.Data, item.ContentHash, item.UpdatedAt.UtcDateTime, item.Source);
}
