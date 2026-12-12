using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using ThixCalendar.Web.Business;
using ThixCalendar.Web.Data;
using ThixCalendar.Web.Hosting;

namespace ThixCalendar.Web;

/// <summary>
/// How a host adds ThixCalendar's web side: its services (<see cref="AddThixCalendarWeb"/>), its routes (<see cref="Api.CalendarEndpoints"/>), its pages
/// (this assembly's Razor pages under <see cref="Home"/>), its database (<see cref="MigrateAsync"/>). The host brings <see cref="ICalendarHost"/> and
/// <see cref="ICalendarItemStore"/> (scoped).
/// </summary>
public static class CalendarWeb
{
    /// <summary>The address of the pages.</summary>
    public const string Home = "/Calendar";

    /// <summary>The stylesheet of the pages (a static web asset of this library); the host puts it into the head of the pages (MatCloud: ICloudModule.Stylesheets).</summary>
    public const string Stylesheet = "/_content/ThixCalendar.Web/css/calendar.css";

    /// <summary>The partial (Pages/Shared) that draws the entries of the menu; its model is whether it is the menu shown.</summary>
    public const string MenuPartial = "_CalendarMenu";

    /// <summary>Adds the services: the database (<see cref="CalendarDb"/>), the store, the secrets and – unless switched off – the background sync.</summary>
    public static IServiceCollection AddThixCalendarWeb(this IServiceCollection services, Action<CalendarWebOptions> configure)
    {
        var options = new CalendarWebOptions();
        configure(options);
        if (options.ConnectionString is null)
        {
            throw new InvalidOperationException("ThixCalendar.Web needs the connection string of the host's database (CalendarWebOptions.ConnectionString).");
        }

        services.Configure(configure);
        services.AddDbContext<CalendarDb>((provider, builder) => CalendarDb.Configure(builder, options.ConnectionString(provider)));
        services.TryAddScoped<CalendarStore>();
        services.TryAddSingleton<CalendarKeys>();
        if (options.RunWorker)
        {
            services.AddHostedService<CalendarWorker>();
        }

        return services;
    }

    /// <summary>Brings ThixCalendar's schema up to date (its own migration history; the first one takes over the tables MatCloud's module kept).</summary>
    public static async Task MigrateAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<CalendarDb>().Database.MigrateAsync(ct);
    }

    /// <summary>Removes for good what ThixCalendar keeps of a person in its own tables (the host removes the items of its sync itself).</summary>
    public static async Task DeletePersonAsync(CalendarStore store, long personId, CancellationToken ct)
        => await store.Db.Connections.Where(c => c.PersonId == personId).ExecuteDeleteAsync(ct);
}
