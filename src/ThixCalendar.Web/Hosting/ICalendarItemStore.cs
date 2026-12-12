namespace ThixCalendar.Web.Hosting;

/// <summary>A live item of ThixCalendar's sync as the host keeps it: its data (JSON, <see cref="Items.CalendarCollections.Json"/>), its hash, when the writer changed it, who wrote it.</summary>
public sealed record CalendarStoredItem(string Collection, string Key, string? Data, string? ContentHash, DateTime UpdatedAt, string? Source);

/// <summary>A change of an item: new data (with its hash), or a delete (a tombstone in the host's sync).</summary>
public sealed record CalendarItemChange(string Collection, string Key, string? Data, string? ContentHash, DateTimeOffset UpdatedAt, bool IsDeleted = false);

/// <summary>
/// The items of ThixCalendar in its host's sync, for one person (MatCloud: the general sync of app <c>calendar</c>). ThixCalendar's devices sync the same
/// items; whatever the business layer pushes reaches them at once. The host implements it once; the business layer never sees the host's tables.
/// </summary>
public interface ICalendarItemStore
{
    /// <summary>The live items (no tombstones) of a collection, all of them or those whose key begins with <paramref name="keyPrefix"/>.</summary>
    Task<IReadOnlyList<CalendarStoredItem>> ReadAsync(long personId, string collection, string? keyPrefix, CancellationToken ct);

    /// <summary>One live item, or null.</summary>
    Task<CalendarStoredItem?> FindAsync(long personId, string collection, string key, CancellationToken ct);

    /// <summary>The keys of the live items of a collection (with <paramref name="keyPrefix"/>) and their hashes – without the data.</summary>
    Task<IReadOnlyDictionary<string, string?>> HashesAsync(long personId, string collection, string? keyPrefix, CancellationToken ct);

    /// <summary>
    /// Writes the changes as <paramref name="writer"/> (a person in the browser, or <see cref="CalendarClient.Server"/>: then they are marked with the host's
    /// server source, and only the server may write the collections cloud-*). The host splits them into batches of its own size.
    /// </summary>
    Task PushAsync(CalendarActor writer, IReadOnlyList<CalendarItemChange> changes, CancellationToken ct);

    /// <summary>The newest revision of the person's items (the pages show it and wait for a newer one).</summary>
    Task<long> LatestAsync(long personId, CancellationToken ct);

    /// <summary>Waits until the person's items have a revision newer than <paramref name="since"/>, at most <paramref name="timeout"/>; the newest revision.</summary>
    Task<long> WaitAsync(CalendarActor actor, long since, TimeSpan timeout, CancellationToken ct);
}
