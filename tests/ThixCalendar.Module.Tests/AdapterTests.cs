using MatCloud.Modules;
using ThixCalendar.CloudModule;
using ThixCalendar.Web.Data;
using ThixCalendar.Web.Hosting;

namespace ThixCalendar.Module.Tests;

/// <summary>The adapter only translates: MatCloud's actor into ThixCalendar's and back, ThixCalendar's item store onto the general sync, the module's facts.</summary>
public sealed class AdapterTests
{
    [Fact]
    public void MatClouds_actor_becomes_ThixCalendars_browser_own_device_or_guest()
    {
        Assert.Equal(new CalendarActor(5, true, CalendarClient.Browser), CloudActors.ToCalendar(new Actor(5, true)));
        Assert.Equal(new CalendarActor(5, false, CalendarClient.OwnDevice, 7, "ANNA-PC"), CloudActors.ToCalendar(new Actor(5, false, 7, "ANNA-PC", "calendar")));
        Assert.Equal(CalendarClient.GuestDevice, CloudActors.ToCalendar(new Actor(5, false, 9, "ANNA-MAIL", "mail")).Client);
    }

    [Fact]
    public void The_server_writes_as_MatCloud_without_a_device_and_a_guest_never_writes()
    {
        Assert.Equal(new Actor(5, false, null, "MatCloud"), CloudActors.ToCloud(CalendarActor.Server(5)));
        Assert.Equal(new Actor(5, true), CloudActors.ToCloud(new CalendarActor(5, true, CalendarClient.Browser)));
        Assert.Throws<CalendarNotAllowedException>(() => CloudActors.ToCloud(new CalendarActor(5, false, CalendarClient.GuestDevice, 9)));
    }

    [Fact]
    public async Task The_item_store_is_the_general_sync_of_app_calendar()
    {
        var sync = new FakeSync();
        var store = new CloudItemStore(sync);

        await store.PushAsync(CalendarActor.Server(5), [new CalendarItemChange("cloud-events", "acc1/a/b", "{}", "h", DateTimeOffset.UnixEpoch)], CancellationToken.None);
        var found = await store.FindAsync(5, "cloud-events", "acc1/a/b", CancellationToken.None);

        Assert.Equal(("calendar", "MatCloud"), (sync.LastApp, sync.LastActor!.Source));
        Assert.Equal(new CalendarStoredItem("cloud-events", "acc1/a/b", "{}", "h", DateTime.UnixEpoch, "MatCloud"), found);
        Assert.Null(await store.FindAsync(5, "cloud-events", "acc1/a", CancellationToken.None)); // a key, not a prefix
    }

    [Fact]
    public void The_module_is_ThixCalendar_at_Calendar_with_ThixMail_as_its_guest_and_its_own_schema()
    {
        ICloudModule module = new CalendarModule();
        Assert.Equal(("calendar", "/Calendar", "_CalendarMenu", true), (module.AppId, module.Home, module.MenuPartial, module.UsesGeneralSync));
        Assert.Equal(["mail"], module.GuestApps);
        Assert.Equal([typeof(CalendarDb)], module.DbContexts);
        Assert.Equal(["/_content/ThixCalendar.Web/css/calendar.css"], module.Stylesheets);
    }

    private sealed class FakeSync : IGeneralSync
    {
        private readonly List<(long User, ModuleSyncItem Item)> _items = [];

        public string? LastApp { get; private set; }

        public Actor? LastActor { get; private set; }

        public Task<IReadOnlyList<ModuleSyncItem>> ReadAsync(long userId, string app, string collection, string? keyPrefix, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<ModuleSyncItem>>(_items.Where(i => i.User == userId && i.Item.Collection == collection && !i.Item.IsDeleted &&
                                                                              (keyPrefix is null || i.Item.Key.StartsWith(keyPrefix, StringComparison.Ordinal)))
                .Select(i => i.Item).ToList());

        public Task<IReadOnlyDictionary<string, string?>> HashesAsync(long userId, string app, string collection, string? keyPrefix, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task PushAsync(Actor actor, string app, IReadOnlyList<ModuleSyncItem> items, CancellationToken ct)
        {
            (LastActor, LastApp) = (actor, app);
            _items.AddRange(items.Select(i => (actor.UserId, i with { Source = actor.Source })));
            return Task.CompletedTask;
        }

        public Task<long> LatestAsync(long userId, string app, CancellationToken ct) => Task.FromResult(0L);

        public Task<long> WaitAsync(Actor actor, string app, long since, TimeSpan timeout, CancellationToken ct) => Task.FromResult(0L);

        public Task<AppUsage> UsageAsync(long userId, string app, CancellationToken ct) => Task.FromResult(AppUsage.None);

        public Task<AppUsage> TotalUsageAsync(string app, CancellationToken ct) => Task.FromResult(AppUsage.None);

        public Task DeleteAsync(long userId, string app, CancellationToken ct) => Task.CompletedTask;
    }
}
