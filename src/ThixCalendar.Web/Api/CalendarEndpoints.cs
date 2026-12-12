using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using ThixCalendar.Web.Business;
using ThixCalendar.Web.Hosting;

namespace ThixCalendar.Web.Api;

/// <summary>
/// What the pages fetch with the cookie of the browser (<c>/live/calendar</c>: the long poll of the live pages, the poll of the sign-in at Microsoft with a
/// code). The API of ThixCalendar's devices (hand a sign-in over, let an account go, sync now, change an event) is the host's protocol: the host maps it
/// behind its own guard and calls the business layer (<see cref="CalendarConnections"/>, <see cref="CalendarEvents"/>).
/// </summary>
public static class CalendarEndpoints
{
    /// <summary>The longest a long poll waits (seconds).</summary>
    public const int MaxWaitSeconds = 30;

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
}
