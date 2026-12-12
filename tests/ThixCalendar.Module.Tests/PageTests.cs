using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ThixCalendar.Web;
using ThixCalendar.Web.Business;
using ThixCalendar.Web.Hosting;
using ThixCalendar.Web.Items;

namespace ThixCalendar.Module.Tests;

/// <summary>
/// Every page of ThixCalendar.Web drawn in a host that is not MatCloud (a bare ASP.NET Core app with the fake seam and the layout _TestLayout of this
/// project): the pages need nothing of MatCloud, keep their addresses under /Calendar, and show what the business layer gives them.
/// </summary>
[Collection(nameof(Domain.Providers.ProviderHttp))]
public sealed class PageTests
{
    private const long Anna = 41;

    private static async Task<(WebApplication App, HttpClient Client, FakeItemStore Items)> StartAsync(TestDatabase test, bool admin = false)
    {
        CalendarWorker.Enabled = false;
        var items = new FakeItemStore();
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(PageTests).Assembly.GetName().Name,
            EnvironmentName = Environments.Development,
        });
        builder.WebHost.UseTestServer();
        builder.Services.AddRazorPages();
        builder.Services.AddSingleton<ICalendarHost>(new FakeHost(Build.Browser(Anna, admin)) { });
        builder.Services.AddSingleton<ICalendarItemStore>(items);
        builder.Services.AddSingleton(Build.Protection);
        builder.Services.AddThixCalendarWeb(options =>
        {
            options.ConnectionString = _ => test.ConnectionString;
            options.RunWorker = false;
        });
        var app = builder.Build();
        app.MapRazorPages();
        await app.StartAsync();
        return (app, app.GetTestClient(), items);
    }

    private static void Seed(FakeItemStore items)
    {
        string Json<T>(T value) => JsonSerializer.Serialize(value, CalendarCollections.Json);
        var calendar = CalendarCollections.CalendarKey("own", "privat");
        var start = DateTimeOffset.UtcNow.Date.AddDays(1).AddHours(9);
        items.DevicePush(Anna, new CalendarItemChange(CalendarCollections.Accounts, "own",
            Json(new CalendarAccountItem(CalendarAccountKind.Local, "Eigene Kalender", "", "", true)), null, DateTimeOffset.UtcNow));
        items.DevicePush(Anna, new CalendarItemChange(CalendarCollections.Calendars, calendar,
            Json(new CalendarCalendarItem("privat", "Privat", "#2F6FED", true, true, null, 0)), null, DateTimeOffset.UtcNow));
        items.DevicePush(Anna, new CalendarItemChange(CalendarCollections.Events, "e1",
            Json(new CalendarEventItem(calendar, "Zahnarzt", start, start.AddHours(1), false, "Praxis", "", "", null, CalendarEventStatus.Confirmed)), null,
            DateTimeOffset.UtcNow));
        items.DevicePush(Anna, new CalendarItemChange(CalendarCollections.Accounts, "ics1",
            Json(new CalendarAccountItem(CalendarAccountKind.Ics, "Feiertage", "", "https://example.org/f.ics", true, CalendarSyncMode.Computers)), null,
            DateTimeOffset.UtcNow));
    }

    [DbFact]
    public async Task Every_page_draws_in_a_host_that_is_not_MatCloud()
    {
        await using var test = await TestDatabase.CreateAsync();
        var (app, client, items) = await StartAsync(test, admin: true);
        await using var _ = app;
        Seed(items);

        foreach (var (path, text) in new[]
                 {
                     ("/Calendar", "Meine Kalender"),
                     ("/Calendar/Events?period=7", "Zahnarzt"),
                     ("/Calendar/Accounts", "Feiertage"),
                     ("/Calendar/Settings", "Google im Browser"),
                     ("/Calendar/Event", "Neuer Termin"),
                     ("/Calendar/Event?key=e1&src=own", "Zahnarzt"),
                     ("/Calendar/Connect", "Code holen"),
                 })
        {
            var answer = await client.GetAsync(path);
            var html = await answer.Content.ReadAsStringAsync();
            Assert.True(answer.StatusCode == HttpStatusCode.OK, $"{path}: {(int)answer.StatusCode} {html[..Math.Min(html.Length, 2000)]}");
            Assert.Contains(text, html);
            Assert.Contains("data-test-main", html); // in the host's layout
            Assert.DoesNotContain("MatCloud.Apps", html);
        }

        var events = await client.GetStringAsync($"/Calendar?handler=Events&from={DateTime.UtcNow.Date:yyyy-MM-dd}&to={DateTime.UtcNow.Date.AddDays(6):yyyy-MM-dd}");
        Assert.Contains("\"title\":\"Zahnarzt\"", events);
        Assert.Contains("/Calendar/Event?key=e1\\u0026src=own", events);
    }

    [DbFact]
    public async Task The_pages_carry_their_own_scripts_and_stylesheet()
    {
        await using var test = await TestDatabase.CreateAsync();
        var (app, client, items) = await StartAsync(test);
        await using var _ = app;
        Seed(items);

        var html = await client.GetStringAsync("/Calendar");
        Assert.Contains("/_content/ThixCalendar.Web/js/calendar-schedule.js", html);
        Assert.Contains("/_content/ThixCalendar.Web/css/calendar.css", html);
        Assert.DoesNotContain("Google im Browser", await client.GetStringAsync("/Calendar/Settings")); // only for administrators
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/Calendar/Event?key=nope&src=own")).StatusCode);
    }
}
