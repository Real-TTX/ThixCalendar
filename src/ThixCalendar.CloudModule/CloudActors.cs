using MatCloud.Modules;
using ThixCalendar.Web.Hosting;

namespace ThixCalendar.CloudModule;

/// <summary>MatCloud's actor and ThixCalendar's, both ways (the edge: MatCloud's actor never reaches ThixCalendar's business layer).</summary>
internal static class CloudActors
{
    /// <summary>The person in the browser (no device), a device of ThixCalendar, or a guest device (ThixMail).</summary>
    public static CalendarActor ToCalendar(Actor actor) => new(
        actor.UserId,
        actor.IsAdmin,
        actor.DeviceId is null ? CalendarClient.Browser : actor.IsOwnApp(CalendarModule.App) ? CalendarClient.OwnDevice : CalendarClient.GuestDevice,
        actor.DeviceId,
        actor.DeviceName);

    /// <summary>MatCloud's actor of a write: the server writes as "MatCloud" without a device; the browser as itself.</summary>
    public static Actor ToCloud(CalendarActor actor) => actor.Client switch
    {
        CalendarClient.Server => new Actor(actor.PersonId, false, null, CalendarModule.ServerSource),
        CalendarClient.Browser => new Actor(actor.PersonId, actor.IsAdmin),
        CalendarClient.OwnDevice => new Actor(actor.PersonId, actor.IsAdmin, actor.DeviceId, actor.DeviceName, CalendarModule.App),
        _ => throw new CalendarNotAllowedException("Dieses Gerät darf diese Daten nicht ändern."),
    };
}
