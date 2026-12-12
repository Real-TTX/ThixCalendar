using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ThixCalendar.Domain.Providers;
using ThixCalendar.Web;
using ThixCalendar.Web.Business;
using ThixCalendar.Web.Data;
using ThixCalendar.Web.Hosting;
using ThixCalendar.Domain.Cloud;
using ThixCalendar.Web.Items;

namespace ThixCalendar.Module.Tests;

/// <summary>
/// ThixCalendar's web side (moved from MatCloud's module Calendar with its tests): a device hands an account over, the server syncs it (Microsoft Graph
/// played by <see cref="FakeMicrosoft"/>), the devices read what only the server writes, events are changed at the provider first, an account goes back
/// to the computers. The host's sync is <see cref="FakeItemStore"/>; ThixCalendar's own table runs on a real PostgreSQL (THIXCALENDAR_TEST_DB). The
/// network never.
/// </summary>
[Collection(nameof(ProviderHttp))]
public sealed class CalendarTests : IDisposable
{
    private const long Anna = 41;

    private readonly FakeMicrosoft _microsoft = new();
    private readonly FakeItemStore _items = new();

    public CalendarTests()
    {
        CalendarWorker.Enabled = false;
        ProviderHttp.HandlerForTests = _microsoft;
    }

    public void Dispose() => ProviderHttp.HandlerForTests = null;

    /// <summary>The account as ThixCalendar pushes it (sync mode Cloud).</summary>
    private static CalendarItemChange Account(string key, CalendarSyncMode? mode = CalendarSyncMode.Cloud, DateTimeOffset? at = null)
    {
        var json = JsonSerializer.Serialize(new CalendarAccountItem(CalendarAccountKind.Microsoft, "Arbeit", "anna@firma.de", string.Empty, true, mode),
            CalendarJson.Options);
        return new CalendarItemChange(CalendarCollections.Accounts, key, json, null, at ?? DateTimeOffset.UtcNow.AddMinutes(-1));
    }

    private async Task<CalendarConnection> HandOverAsync(TestDatabase test, string account = "acc1")
    {
        _items.DevicePush(Anna, Account(account));
        var handed = await CalendarConnections.HandOverAsync(Build.Store(test, _items), Build.Keys(), Build.Device(Anna),
            new CalendarHandover(account, CalendarAccountKind.Microsoft, "anna@firma.de", "refresh-1"), CancellationToken.None);
        Assert.True(handed.Ok, handed.Error);
        return await test.NewContext().Connections.SingleAsync(c => c.Account == account);
    }

    private async Task SyncAsync(TestDatabase test, string account = "acc1")
    {
        var store = Build.Store(test, _items);
        var connection = await store.Db.Connections.SingleAsync(c => c.Account == account);
        await CalendarCloudSync.SyncAsync(store, Build.Keys(), connection, CancellationToken.None);
    }

    private IReadOnlyList<FakeItemStore.Entry> Items(string collection) => _items.All(Anna, collection);

    [DbFact]
    public async Task A_handed_over_account_is_synced_by_the_server_and_reaches_every_device()
    {
        await using var test = await TestDatabase.CreateAsync();
        var connection = await HandOverAsync(test);
        Assert.Equal(CalendarCloudState.Connecting, connection.State);
        Assert.NotEqual("refresh-1", connection.ProtectedToken); // protected, never stored as it is

        await SyncAsync(test);

        var calendar = Assert.Single(Items(CalendarCollections.CloudCalendars)).Item;
        Assert.Equal(CalendarCollections.CalendarKey("acc1", "CAL1"), calendar.Key);
        Assert.Equal("MatCloud", calendar.Source);
        var meeting = Assert.Single(Items(CalendarCollections.CloudEvents)).Item;
        Assert.Equal(CalendarCollections.EventKey(calendar.Key, "E1"), meeting.Key);
        var data = JsonSerializer.Deserialize<CalendarCloudEvent>(meeting.Data!, CalendarJson.Options)!;
        Assert.Equal("Team-Meeting", data.Title);
        Assert.Equal(calendar.Key, data.Calendar);
        var state = JsonSerializer.Deserialize<CalendarCloudAccount>(Assert.Single(Items(CalendarCollections.CloudAccounts)).Item.Data!, CalendarJson.Options)!;
        Assert.Equal(CalendarCloudState.Ready, state.State);

        // Microsoft rotated the refresh token: the new one is kept (and used next time)
        var stored = await test.NewContext().Connections.SingleAsync();
        Assert.Equal("refresh-2", Build.Keys().Unprotect(stored.ProtectedToken));
        Assert.True(stored.NextSync > DateTime.UtcNow.AddMinutes(4));
        Assert.Equal(Anna, stored.CreateUserId);
    }

    [DbFact]
    public async Task A_second_sync_writes_only_what_changed_and_removes_what_is_gone()
    {
        await using var test = await TestDatabase.CreateAsync();
        await HandOverAsync(test);
        await SyncAsync(test);
        var latest = await _items.LatestAsync(Anna, CancellationToken.None);

        await SyncAsync(test);
        Assert.Equal(latest, await _items.LatestAsync(Anna, CancellationToken.None)); // nothing changed: no new revision

        _microsoft.Events.Clear();
        await SyncAsync(test);
        Assert.True(Assert.Single(Items(CalendarCollections.CloudEvents)).IsDeleted);
    }

    [DbFact]
    public async Task A_refused_sign_in_asks_for_a_new_one_and_stops_syncing()
    {
        await using var test = await TestDatabase.CreateAsync();
        await HandOverAsync(test);
        _microsoft.RefuseTokens = true;

        await SyncAsync(test);

        var stored = await test.NewContext().Connections.SingleAsync();
        Assert.Equal(CalendarCloudState.SignInRequired, stored.State);
        Assert.Equal(string.Empty, stored.ProtectedToken);
        Assert.True(stored.NextSync > DateTime.UtcNow.AddYears(100));
        var state = JsonSerializer.Deserialize<CalendarCloudAccount>(Assert.Single(Items(CalendarCollections.CloudAccounts)).Item.Data!, CalendarJson.Options)!;
        Assert.Equal(CalendarCloudState.SignInRequired, state.State);
    }

    [DbFact]
    public async Task Back_to_the_computers_the_server_forgets_the_sign_in_and_its_items()
    {
        await using var test = await TestDatabase.CreateAsync();
        await HandOverAsync(test);
        await SyncAsync(test);

        // ThixCalendar switched the account back to the computers
        _items.DevicePush(Anna, Account("acc1", CalendarSyncMode.Computers, DateTimeOffset.UtcNow));
        await SyncAsync(test);

        Assert.Empty(await test.NewContext().Connections.ToListAsync());
        Assert.All(Items(CalendarCollections.CloudEvents), i => Assert.True(i.IsDeleted));
        Assert.All(Items(CalendarCollections.CloudCalendars), i => Assert.True(i.IsDeleted));
        Assert.All(Items(CalendarCollections.CloudAccounts), i => Assert.True(i.IsDeleted));
    }

    [DbFact]
    public async Task An_event_is_changed_at_Microsoft_first_then_in_the_items()
    {
        await using var test = await TestDatabase.CreateAsync();
        await HandOverAsync(test);
        await SyncAsync(test);
        var calendar = CalendarCollections.CalendarKey("acc1", "CAL1");
        var start = DateTimeOffset.UtcNow.Date.AddDays(3).AddHours(14);

        var created = await CalendarEvents.ChangeCloudAsync(Build.Store(test, _items), Build.Keys(), Build.Device(Anna),
            new CalendarEventChange(null, new CalendarCloudEvent { Calendar = calendar, Title = "Review", Start = start, End = start.AddHours(1) }), CancellationToken.None);

        Assert.True(created.Ok, created.Error);
        Assert.Equal(1, _microsoft.Created);
        Assert.Equal(CalendarCollections.EventKey(calendar, "NEW1"), created.Value!.Event);
        Assert.Contains(Items(CalendarCollections.CloudEvents), i => i.Item.Key == created.Value.Event && !i.IsDeleted);

        var deleted = await CalendarEvents.ChangeCloudAsync(Build.Store(test, _items), Build.Keys(), Build.Device(Anna),
            new CalendarEventChange(created.Value.Event, null, Delete: true), CancellationToken.None);
        Assert.True(deleted.Ok, deleted.Error);
        Assert.Equal(1, _microsoft.Deleted);
        Assert.True(Items(CalendarCollections.CloudEvents).Single(i => i.Item.Key == created.Value.Event).IsDeleted);
    }

    [DbFact]
    public async Task An_event_without_a_title_is_refused_before_Microsoft_is_asked()
    {
        await using var test = await TestDatabase.CreateAsync();
        await HandOverAsync(test);
        await SyncAsync(test);

        var outcome = await CalendarEvents.ChangeCloudAsync(Build.Store(test, _items), Build.Keys(), Build.Device(Anna),
            new CalendarEventChange(null, new CalendarCloudEvent { Calendar = CalendarCollections.CalendarKey("acc1", "CAL1"), Title = " " }), CancellationToken.None);

        Assert.False(outcome.Ok);
        Assert.Equal("Title", outcome.Field);
        Assert.Equal(0, _microsoft.Created);
    }

    [DbFact]
    public async Task A_guest_app_cannot_hand_over_or_change_events_and_a_device_not_use_the_pages()
    {
        await using var test = await TestDatabase.CreateAsync();
        var store = Build.Store(test, _items);

        await Assert.ThrowsAsync<CalendarNotAllowedException>(() => CalendarConnections.HandOverAsync(store, Build.Keys(), Build.Guest(Anna),
            new CalendarHandover("acc1", CalendarAccountKind.Microsoft, "anna@firma.de", "refresh-1"), CancellationToken.None));
        await Assert.ThrowsAsync<CalendarNotAllowedException>(() => CalendarEvents.ChangeCloudAsync(store, Build.Keys(), Build.Guest(Anna),
            new CalendarEventChange(null, new CalendarCloudEvent { Title = "x" }), CancellationToken.None));
        await Assert.ThrowsAsync<CalendarNotAllowedException>(() => CalendarPages.CalendarsAsync(store, Build.Device(Anna), CancellationToken.None));
        await Assert.ThrowsAsync<CalendarNotAllowedException>(() => CalendarAdmin.SaveGoogleWebClientAsync(store, Build.Keys(), Build.Browser(Anna), "x", "y",
            CancellationToken.None));
    }

    [DbFact]
    public async Task The_administrator_keeps_the_Google_web_client_protected_in_ThixCalendars_own_table()
    {
        await using var test = await TestDatabase.CreateAsync();
        var keys = Build.Keys();

        var saved = await CalendarAdmin.SaveGoogleWebClientAsync(Build.Store(test, _items), keys, Build.Browser(Anna, admin: true),
            "123.apps.googleusercontent.com", "web-secret", CancellationToken.None);

        Assert.True(saved.Ok, saved.Error);
        var rows = await test.NewContext().Settings.ToDictionaryAsync(s => s.Key, s => s.Value);
        Assert.Equal("123.apps.googleusercontent.com", rows[CalendarKeys.GoogleWebClientIdSetting]);
        Assert.NotEqual("web-secret", rows[CalendarKeys.GoogleWebClientSecretSetting]);
        Assert.Equal(new GoogleWebClient("123.apps.googleusercontent.com", "web-secret"), await keys.GoogleWebClientAsync(test.NewContext(), CancellationToken.None));
    }

    [DbFact]
    public async Task The_settings_of_the_browser_keep_what_ThixCalendar_wrote()
    {
        await using var test = await TestDatabase.CreateAsync();
        _items.DevicePush(Anna, new CalendarItemChange(CalendarCollections.Settings, CalendarCollections.SettingsKey,
            """{"dayStartHour":7,"defaultReminderMinutes":10,"syncIntervalMinutes":15}""", null, DateTimeOffset.UtcNow.AddMinutes(-1)));

        var saved = await CalendarPages.SaveSettingsAsync(Build.Store(test, _items), Build.Browser(Anna), CalendarSyncMode.Computers, 30, CancellationToken.None);

        Assert.True(saved.Ok, saved.Error);
        var item = Assert.Single(Items(CalendarCollections.Settings)).Item;
        var json = JsonNode.Parse(item.Data!)!;
        Assert.Equal(7, json["dayStartHour"]!.GetValue<int>());
        Assert.Equal(30, json["syncIntervalMinutes"]!.GetValue<int>());
        Assert.Equal("Computers", json["defaultSyncMode"]!.GetValue<string>());
        Assert.Equal(new CalendarPageSettings(CalendarSyncMode.Computers, 30),
            await CalendarPages.SettingsAsync(Build.Store(test, _items), Build.Browser(Anna), CancellationToken.None));
    }

    [DbFact]
    public async Task The_worker_syncs_what_is_due_only_while_the_app_is_on_and_erasure_removes_the_connections()
    {
        await using var test = await TestDatabase.CreateAsync();
        await HandOverAsync(test);
        var host = new FakeHost(Build.Browser(Anna)) { SwitchedOn = false };
        var services = Services(test, host);

        Assert.Equal(0, await CalendarWorker.RunOnceAsync(services, NullLogger.Instance, CancellationToken.None));
        host.SwitchedOn = true;
        Assert.Equal(1, await CalendarWorker.RunOnceAsync(services, NullLogger.Instance, CancellationToken.None));
        Assert.Equal(CalendarCloudState.Ready, (await test.NewContext().Connections.SingleAsync()).State);

        await CalendarWeb.DeletePersonAsync(Build.Store(test, _items), Anna, CancellationToken.None);
        Assert.Empty(await test.NewContext().Connections.ToListAsync());
    }

    private IServiceScopeFactory Services(TestDatabase test, FakeHost host)
    {
        var services = new ServiceCollection();
        services.AddSingleton<ICalendarHost>(host);
        services.AddSingleton<ICalendarItemStore>(_items);
        services.AddSingleton(Build.Protection);
        services.AddThixCalendarWeb(options =>
        {
            options.ConnectionString = _ => test.ConnectionString;
            options.ProtectionPurpose = "MatCloud.Calendar";
            options.RunWorker = false;
        });
        return services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>();
    }

    /// <summary>Microsoft's token endpoint and Graph, in memory.</summary>
    private sealed class FakeMicrosoft : HttpMessageHandler
    {
        public List<JsonObject> Events { get; } = [Event("E1", "Team-Meeting", DateTime.UtcNow.Date.AddDays(1).AddHours(8))];

        public bool RefuseTokens { get; set; }

        public int Created { get; private set; }

        public int Deleted { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            if (url.StartsWith("https://login.microsoftonline.com/", StringComparison.Ordinal))
            {
                return Task.FromResult(RefuseTokens
                    ? Json(new JsonObject { ["error"] = "invalid_grant", ["error_description"] = "AADSTS70000: revoked" }, HttpStatusCode.BadRequest)
                    : Json(new JsonObject { ["access_token"] = "access", ["refresh_token"] = "refresh-2", ["expires_in"] = 3600 }));
            }

            if (url.Contains("/me/calendars?", StringComparison.Ordinal))
            {
                return Task.FromResult(Json(new JsonObject
                {
                    ["value"] = new JsonArray(new JsonObject { ["id"] = "CAL1", ["name"] = "Kalender", ["hexColor"] = "#2F6FED", ["canEdit"] = true, ["isDefaultCalendar"] = true }),
                }));
            }

            if (url.Contains("/me/calendars/CAL1/calendarView", StringComparison.Ordinal))
            {
                return Task.FromResult(Json(new JsonObject { ["value"] = new JsonArray(Events.Select(e => (JsonNode)e.DeepClone()).ToArray()) }));
            }

            if (url.Contains("/me/calendars/CAL1/events", StringComparison.Ordinal) && request.Method == HttpMethod.Post)
            {
                Created++;
                return Task.FromResult(Json(Event("NEW1", "Review", DateTime.UtcNow.Date.AddDays(3).AddHours(14))));
            }

            if (url.Contains("/me/events/", StringComparison.Ordinal) && request.Method == HttpMethod.Delete)
            {
                Deleted++;
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("{}") });
        }

        private static JsonObject Event(string id, string title, DateTime utcStart) => new()
        {
            ["id"] = id,
            ["subject"] = title,
            ["isAllDay"] = false,
            ["start"] = new JsonObject { ["dateTime"] = utcStart.ToString("yyyy-MM-dd'T'HH:mm:ss.0000000"), ["timeZone"] = "UTC" },
            ["end"] = new JsonObject { ["dateTime"] = utcStart.AddHours(1).ToString("yyyy-MM-dd'T'HH:mm:ss.0000000"), ["timeZone"] = "UTC" },
            ["isReminderOn"] = true,
            ["reminderMinutesBeforeStart"] = 15,
            ["responseStatus"] = new JsonObject { ["response"] = "organizer" },
        };

        private static HttpResponseMessage Json(JsonNode node, HttpStatusCode status = HttpStatusCode.OK) =>
            new(status) { Content = new StringContent(node.ToJsonString(), Encoding.UTF8, "application/json") };
    }
}
