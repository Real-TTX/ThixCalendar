using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using MatCloud.Modules;
using ThixCalendar.Domain.Cloud;
using ThixCalendar.Web.Business;
using ThixCalendar.Web.Hosting;
using ThixCalendar.Web.Items;

namespace ThixCalendar.CloudModule;

/// <summary>
/// The API of ThixCalendar's devices in MatCloud's protocol (MatCloud.Contract CalendarContract: hand a sign-in over, let an account go, sync now, change
/// an event of an account MatCloud keeps): only a device of ThixCalendar while the app is on (MatCloud's guard <see cref="IDeviceRoutes.ForApp"/>),
/// answered by ThixCalendar.Web's business layer. Answers and errors in MatCloud's JSON (camelCase, enums as text, nulls left out;
/// an error is <c>{"message", "field"}</c>); a refusal of the business layer is 403 with its message.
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
                return Error(StatusCodes.Status403Forbidden, exception.Message);
            }
        });

        device.MapPut(Connections, async (HttpContext http, CalendarStore store, CalendarKeys keys) =>
            Answer(await CalendarConnections.HandOverAsync(store, keys, Actor(api, http), await BodyAsync<CalendarHandover>(http), http.RequestAborted)));
        device.MapPost(Disconnect, async (HttpContext http, CalendarStore store) =>
        {
            var request = await BodyAsync<CalendarAccountRequest>(http);
            var outcome = await CalendarConnections.DisconnectAsync(store, Actor(api, http), request?.Account, http.RequestAborted);
            return outcome.Ok ? Results.NoContent() : Error(StatusCodes.Status400BadRequest, outcome.Error ?? "Nicht gefunden.", outcome.Field);
        });
        device.MapPost(SyncNow, async (HttpContext http, CalendarStore store) =>
        {
            var request = await BodyAsync<CalendarAccountRequest>(http);
            await CalendarConnections.SyncNowAsync(store, Actor(api, http), request?.Account, http.RequestAborted);
            return Results.Accepted();
        });
        device.MapPost(EventChange, async (HttpContext http, CalendarStore store, CalendarKeys keys) =>
            Answer(await CalendarEvents.ChangeCloudAsync(store, keys, Actor(api, http), await BodyAsync<CalendarEventChange>(http), http.RequestAborted)));
    }

    /// <summary>The answer of an outcome: the value, 404, or 400 with the message at its field (as MatCloud's DeviceEndpoints.Answer).</summary>
    internal static IResult Answer<T>(Web.Hosting.Outcome<T> outcome)
    {
        if (outcome.NotFound)
        {
            return Error(StatusCodes.Status404NotFound, "Nicht gefunden.");
        }

        return outcome.Ok ? Results.Json(outcome.Value, CalendarJson.Options) : Error(StatusCodes.Status400BadRequest, outcome.Error!, outcome.Field);
    }

    internal static IResult Error(int status, string message, string? field = null) =>
        Results.Json(new ApiError(message, field), CalendarJson.Options, statusCode: status);

    /// <summary>The body in the contract's JSON (never the host's JSON options); null when there is none or it cannot be read.</summary>
    private static async Task<T?> BodyAsync<T>(HttpContext http) where T : class
    {
        if (http.Request.ContentLength is 0)
        {
            return null;
        }

        try
        {
            return await JsonSerializer.DeserializeAsync<T>(http.Request.Body, CalendarJson.Options, http.RequestAborted);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static CalendarActor Actor(IDeviceRoutes api, HttpContext http) => CloudActors.ToCalendar(api.ActorOf(http));

    private sealed record ApiError(string Message, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Field);
}
