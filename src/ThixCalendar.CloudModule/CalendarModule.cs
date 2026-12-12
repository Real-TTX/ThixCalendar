using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MatCloud.Modules;
using ThixCalendar.Web;
using ThixCalendar.Web.Business;
using ThixCalendar.Web.Data;
using ThixCalendar.Web.Hosting;

namespace ThixCalendar.CloudModule;

/// <summary>
/// ThixCalendar in MatCloud: the calendars of an account in the browser (pages <c>/Calendar</c> of ThixCalendar.Web) and the accounts MatCloud keeps in
/// step on the server (ThixCalendar.Web's worker). ThixCalendar keeps its data in the general sync (<see cref="UsesGeneralSync"/>); its own table
/// (the protected sign-ins and how the last sync went) is in ThixCalendar's schema <c>calendar</c> (<see cref="DbContexts"/>, migrated by MatCloud after
/// its own model).
/// </summary>
public sealed class CalendarModule : ICloudModule
{
    /// <summary>ThixCalendar's app id in MatCloud (MatCloud.Contract CloudApps.Calendar).</summary>
    public const string App = "calendar";

    /// <summary>The source MatCloud's own writes are marked with (the sync on the server); ThixCalendar's devices read it.</summary>
    public const string ServerSource = "MatCloud";

    /// <summary>The Data Protection purposes MatCloud's module protected the sign-ins with ("MatCloud.Calendar.Tokens"): kept, or they cannot be read.</summary>
    public const string ProtectionPurpose = "MatCloud.Calendar";

    public string AppId => App;

    public string Home => CalendarWeb.Home;

    public string Icon => "calendar";

    public string MenuTitle => "Kalender";

    public string MenuPartial => CalendarWeb.MenuPartial;

    public bool UsesGeneralSync => true;

    /// <summary>ThixMail shows the calendar of its account and answers invitations (MatCloud.Contract CalendarContract.GuestApps).</summary>
    public IReadOnlyList<string> GuestApps { get; } = ["mail"];

    public IReadOnlyList<Type> DbContexts { get; } = [typeof(CalendarDb)];

    /// <summary>ThixCalendar's own looks, in the head of every page under /Calendar (after MatUi and MatCloud's app.css).</summary>
    public IReadOnlyList<string> Stylesheets { get; } = [CalendarWeb.Stylesheet];

    public void AddServices(IServiceCollection services)
    {
        // ThixCalendar's providers (ThixCalendar.Domain) speak as MatCloud; set before the first request of any provider
        Domain.Providers.ProviderHttp.UserAgent = "ThixCalendar/MatCloud";
        services.AddThixCalendarWeb(options =>
        {
            options.ConnectionString = provider => provider.GetRequiredService<IModuleDatabase>().ConnectionString;
            options.ProtectionPurpose = ProtectionPurpose;
            options.GoogleAppSecret = Environment.GetEnvironmentVariable("MATCLOUD_CALENDAR_GOOGLE_SECRET");
            options.GoogleWebClientId = Environment.GetEnvironmentVariable("MATCLOUD_CALENDAR_GOOGLE_WEB_CLIENT_ID");
            options.GoogleWebClientSecret = Environment.GetEnvironmentVariable("MATCLOUD_CALENDAR_GOOGLE_WEB_CLIENT_SECRET");
            options.GoogleWebClientConfigurationName = "MATCLOUD_CALENDAR_GOOGLE_WEB_CLIENT_ID";
            options.RunWorker = Environment.GetEnvironmentVariable("MATCLOUD_CALENDAR_WORKER") != "off";
        });
        services.AddScoped<ICalendarHost, CloudCalendarHost>();
        services.AddScoped<ICalendarItemStore, CloudItemStore>();
    }

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        var api = routes.ServiceProvider.GetRequiredService<IDeviceRoutes>();
        Web.Api.CalendarEndpoints.MapDevice(api.ForApp(routes, App), http => CloudActors.ToCalendar(api.ActorOf(http)));
        Web.Api.CalendarEndpoints.MapLive(routes);
    }

    public Task<int> MaintainAsync(IServiceProvider services, CancellationToken ct) => Task.FromResult(0);

    public async Task DeleteDataAsync(IServiceProvider services, long userId, CancellationToken ct)
    {
        await CalendarWeb.DeletePersonAsync(services.GetRequiredService<CalendarStore>(), userId, ct);
        await services.GetRequiredService<IGeneralSync>().DeleteAsync(userId, App, ct);
    }

    public Task<AppUsage> UsageAsync(IServiceProvider services, long userId, CancellationToken ct)
        => services.GetRequiredService<IGeneralSync>().UsageAsync(userId, App, ct);

    public Task<AppUsage> TotalUsageAsync(IServiceProvider services, CancellationToken ct)
        => services.GetRequiredService<IGeneralSync>().TotalUsageAsync(App, ct);
}
