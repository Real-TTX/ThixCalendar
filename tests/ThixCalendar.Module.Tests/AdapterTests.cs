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
        Assert.Equal(["acc1/a/b"], (await store.HashesAsync(5, "cloud-events", "acc1/", CancellationToken.None)).Keys);
        Assert.Empty(await store.ReadAsync(5, "cloud-events", "acc2/", CancellationToken.None));
    }

    [Fact]
    public async Task A_long_push_goes_in_batches_of_a_device_push()
    {
        var sync = new FakeSync();
        var changes = Enumerable.Range(0, 450).Select(i => new CalendarItemChange("cloud-events", $"acc1/a/{i}", "{}", "h", DateTimeOffset.UnixEpoch)).ToList();

        await new CloudItemStore(sync).PushAsync(CalendarActor.Server(5), changes, CancellationToken.None);

        Assert.Equal(450, (await sync.ItemsAsync(new Actor(5, false), "calendar", "cloud-events")).Count);
    }

    [Fact]
    public void A_device_answer_is_MatClouds_JSON()
    {
        var error = ThixCalendar.Web.Api.CalendarEndpoints.Error(400, "Das Konto fehlt.", "account");
        var ok = ThixCalendar.Web.Api.CalendarEndpoints.Answer(ThixCalendar.Web.Hosting.Outcome<MatCloud.Contract.Calendar.CalendarCloudAccount>.Success(
            new(MatCloud.Contract.Calendar.CalendarAccountKind.Microsoft, "a@b.de", MatCloud.Contract.Calendar.CalendarCloudState.Ready, null)));

        Assert.Equal(400, ((Microsoft.AspNetCore.Http.IStatusCodeHttpResult)error).StatusCode);
        Assert.Equal(404, ((Microsoft.AspNetCore.Http.IStatusCodeHttpResult)ThixCalendar.Web.Api.CalendarEndpoints.Answer(ThixCalendar.Web.Hosting.Outcome<string>.Missing())).StatusCode);
        Assert.NotNull(ok);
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
        private readonly List<(long User, SyncEntry Item)> _items = [];

        public string? LastApp { get; private set; }

        public Actor? LastActor { get; private set; }

        public Task<IReadOnlyList<SyncEntry>> ItemsAsync(Actor actor, string appId, string collection, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<SyncEntry>>(_items.Where(i => i.User == actor.UserId && i.Item.Collection == collection && !i.Item.IsDeleted)
                .Select(i => i.Item).ToList());

        public Task<IReadOnlyList<SyncWrite>> PushAsync(Actor actor, string appId, IReadOnlyList<SyncEntry> items, CancellationToken ct = default)
        {
            (LastActor, LastApp) = (actor, appId);
            _items.AddRange(items.Select(i => (actor.UserId, i with { Source = actor.Source })));
            return Task.FromResult<IReadOnlyList<SyncWrite>>([.. items.Select(i => new SyncWrite(i.Collection, i.Key, 1, true))]);
        }

        public Task<IReadOnlyList<SyncWrite>> ChangeAsync(Actor actor, string appId, Func<Task<IReadOnlyList<SyncEntry>>> change, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<long> LatestAsync(long userId, string appId, CancellationToken ct = default) => Task.FromResult(0L);

        public Task<long> WaitAsync(Actor actor, string appId, long since, TimeSpan timeout, CancellationToken ct = default) => Task.FromResult(0L);

        public Task<AppUsage> UsageAsync(long userId, string appId, CancellationToken ct = default) => Task.FromResult(AppUsage.None);

        public Task<AppUsage> TotalUsageAsync(string appId, CancellationToken ct = default) => Task.FromResult(AppUsage.None);

        public Task DeleteAsync(long userId, string appId, CancellationToken ct = default) => Task.CompletedTask;
    }
}
