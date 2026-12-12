using MatCloud.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using ThixCalendar.Web.Business;
using ThixCalendar.Web.Hosting;
using ThixCalendar.Web.Items;

namespace ThixCalendar.CloudModule;

/// <summary>
/// The API of ThixCalendar's devices in MatCloud's protocol (MatCloud.Contract CalendarContract: hand a sign-in over, let an account go, sync now, change
/// an event of an account MatCloud keeps): only a device of ThixCalendar while the app is on (MatCloud's guard), answered by ThixCalendar.Web's business
/// layer. A refusal of the business layer is MatCloud's 403 with its message.
/// </summary>
internal static class CalendarDeviceApi
{
    public const string Connections = "/api/v1/calendar/connections";
    public const string Disconnect = "/api/v1/calendar/connections/remove";
    public const string SyncNow = "/api/v1/calendar/sync";
    public const string EventChange = "/api/v1/calendar/events";

    public static void Map(IEndpointRouteBuilder routes)
    {
        var api = routes.ServiceProvider.GetRequiredService<IDeviceRoutes>();
        var device = api.ForApp(routes, CalendarModule.App);
        device.AddEndpointFilter(async (context, next) =>
        {
            try
            {
                return await next(context);
            }
            catch (CalendarNotAllowedException exception)
            {
                return api.Error(StatusCodes.Status403Forbidden, exception.Message);
            }
        });

        device.MapPut(Connections, async (HttpContext http, CalendarStore store, CalendarKeys keys, CalendarHandover? handover) =>
            api.Answer(ToCloud(await CalendarConnections.HandOverAsync(store, keys, Actor(api, http), handover, http.RequestAborted))));
        device.MapPost(Disconnect, async (HttpContext http, CalendarStore store, CalendarAccountRequest? request) =>
        {
            var outcome = await CalendarConnections.DisconnectAsync(store, Actor(api, http), request?.Account, http.RequestAborted);
            return outcome.Ok ? Results.NoContent() : api.Error(StatusCodes.Status400BadRequest, outcome.Error ?? "Nicht gefunden.", outcome.Field);
        });
        device.MapPost(SyncNow, async (HttpContext http, CalendarStore store, CalendarAccountRequest? request) =>
        {
            await CalendarConnections.SyncNowAsync(store, Actor(api, http), request?.Account, http.RequestAborted);
            return Results.Accepted();
        });
        device.MapPost(EventChange, async (HttpContext http, CalendarStore store, CalendarKeys keys, CalendarEventChange? change) =>
            api.Answer(ToCloud(await CalendarEvents.ChangeCloudAsync(store, keys, Actor(api, http), change, http.RequestAborted))));
    }

    private static CalendarActor Actor(IDeviceRoutes api, HttpContext http) => CloudActors.ToCalendar(api.ActorOf(http));

    private static MatCloud.Modules.Outcome<T> ToCloud<T>(Web.Hosting.Outcome<T> outcome) => new(outcome.Value, outcome.Error, outcome.Field, outcome.NotFound);
}
