using System.Text.Json;
using MatCloud.Contract;
using MatCloud.Contract.Calendar;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using ThixCalendar.Web.Business;
using ThixCalendar.Web.Hosting;

namespace ThixCalendar.Web.Api;

/// <summary>
/// The routes of ThixCalendar's web side. <see cref="MapDevice"/>: the API of ThixCalendar's devices (MatCloud.Contract CalendarContract: hand a sign-in
/// over, let an account go, sync now, change an event of an account the server keeps), on a route group the host guards (MatCloud: only a device of
/// ThixCalendar while the app is on); bodies, answers and errors in the contract's JSON, a refusal of the business layer is 403 with its message.
/// <see cref="MapLive"/>: what the pages fetch with the cookie of the browser (<c>/live/calendar</c>: the long poll of the live pages, the poll of the
/// sign-in at Microsoft with a code).
/// </summary>
public static class CalendarEndpoints
{
    /// <summary>The longest a long poll waits (seconds; MatCloud.Contract CloudContract.MaxWaitSeconds).</summary>
    public const int MaxWaitSeconds = 30;

    /// <summary>Maps the device API on <paramref name="device"/> (a group the host guards); <paramref name="actorOf"/> turns the request's device into the actor.</summary>
    public static void MapDevice(RouteGroupBuilder device, Func<HttpContext, CalendarActor> actorOf)
    {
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

        device.MapPut(CalendarContract.Connections, async (HttpContext http, CalendarStore store, CalendarKeys keys) =>
            Answer(await CalendarConnections.HandOverAsync(store, keys, actorOf(http), await BodyAsync<CalendarHandover>(http), http.RequestAborted)));
        device.MapPost(CalendarContract.Disconnect, async (HttpContext http, CalendarStore store) =>
        {
            var request = await BodyAsync<CalendarAccountRequest>(http);
            var outcome = await CalendarConnections.DisconnectAsync(store, actorOf(http), request?.Account, http.RequestAborted);
            return outcome.Ok ? Results.NoContent() : Error(StatusCodes.Status400BadRequest, outcome.Error ?? "Nicht gefunden.", outcome.Field);
        });
        device.MapPost(CalendarContract.SyncNow, async (HttpContext http, CalendarStore store) =>
        {
            var request = await BodyAsync<CalendarAccountRequest>(http);
            await CalendarConnections.SyncNowAsync(store, actorOf(http), request?.Account, http.RequestAborted);
            return Results.Accepted();
        });
        device.MapPost(CalendarContract.EventChange, async (HttpContext http, CalendarStore store, CalendarKeys keys) =>
            Answer(await CalendarEvents.ChangeCloudAsync(store, keys, actorOf(http), await BodyAsync<CalendarEventChange>(http), http.RequestAborted)));
    }

    public static void MapLive(IEndpointRouteBuilder routes)
    {
        var live = routes.MapGroup("/live/calendar").RequireAuthorization();
        live.MapGet("/revision", async (HttpContext http, ICalendarHost host, CalendarStore store, long? since, int? timeout) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            try
            {
                var wait = TimeSpan.FromSeconds(Math.Clamp(timeout ?? 25, 1, MaxWaitSeconds));
                var latest = await store.Items.WaitAsync(host.Actor(http), since ?? 0, wait, http.RequestAborted);
                return Results.Json(new { latest });
            }
            catch (OperationCanceledException) when (http.RequestAborted.IsCancellationRequested)
            {
                return Results.Empty;
            }
        });
        live.MapGet("/microsoft/{id}", async (HttpContext http, ICalendarHost host, CalendarStore store, CalendarKeys keys, string id) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var outcome = await CalendarConnections.PollMicrosoftAsync(store, keys, host.Actor(http), id, http.RequestAborted);
            return outcome.Ok
                ? Results.Json(new { done = outcome.Value is not null, account = outcome.Value })
                : Results.Json(new { done = true, message = outcome.Error }, statusCode: StatusCodes.Status400BadRequest);
        });
    }

    /// <summary>The answer of an outcome: the value, 404, or 400 with the message at its field (as MatCloud's device routes answer).</summary>
    internal static IResult Answer<T>(Outcome<T> outcome)
    {
        if (outcome.NotFound)
        {
            return Error(StatusCodes.Status404NotFound, "Nicht gefunden.");
        }

        return outcome.Ok ? Results.Json(outcome.Value, CloudContract.Json) : Error(StatusCodes.Status400BadRequest, outcome.Error!, outcome.Field);
    }

    internal static IResult Error(int status, string message, string? field = null) =>
        Results.Json(new ApiError(message, field), CloudContract.Json, statusCode: status);

    /// <summary>The body in the contract's JSON (never the host's JSON options); null when there is none or it cannot be read.</summary>
    private static async Task<T?> BodyAsync<T>(HttpContext http) where T : class
    {
        if (http.Request.ContentLength is 0)
        {
            return null;
        }

        try
        {
            return await JsonSerializer.DeserializeAsync<T>(http.Request.Body, CloudContract.Json, http.RequestAborted);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
