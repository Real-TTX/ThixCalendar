using MatCloud.Modules;
using Microsoft.AspNetCore.Http;
using ThixCalendar.Web.Hosting;

namespace ThixCalendar.CloudModule;

/// <summary>ThixCalendar.Web's seam on MatCloud's host services: the signed-in account, the switch of the app, the public address, the shell.</summary>
internal sealed class CloudCalendarHost(IModuleHost host) : ICalendarHost
{
    public CalendarActor Actor(HttpContext http) => CloudActors.ToCalendar(host.CurrentActor(http));

    public Task<bool> IsSwitchedOnAsync(CancellationToken ct) => host.IsEnabledAsync(CalendarModule.App, ct);

    public Task<string> PublicAddressAsync(HttpContext http, CancellationToken ct) => host.BaseUrlAsync(http, ct);

    public string Layout => host.Layout;

    public void Flash(HttpContext http, string message, bool error) => host.Flash(http, message, error);
}
