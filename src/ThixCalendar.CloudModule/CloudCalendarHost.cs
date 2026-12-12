using Microsoft.AspNetCore.Http;
using MatCloud.Modules;
using ThixCalendar.Web.Hosting;

namespace ThixCalendar.CloudModule;

/// <summary>ThixCalendar.Web's seam on MatCloud's host services: the signed-in account, the switch of the app, the public address, the shell.</summary>
internal sealed class CloudCalendarHost(ICloudAccounts accounts, ICloudAppSwitch apps, IModuleShell shell) : ICalendarHost
{
    public CalendarActor Actor(HttpContext http) =>
        CloudActors.ToCalendar(accounts.Current ?? throw new CalendarNotAllowedException("Bitte anmelden."));

    public Task<bool> IsSwitchedOnAsync(CancellationToken ct) => apps.IsEnabledAsync(CalendarModule.App, ct);

    public async Task<string> PublicAddressAsync(HttpContext http, CancellationToken ct)
        => (await shell.PublicUrlAsync(http, ct) ?? $"{http.Request.Scheme}://{http.Request.Host}").TrimEnd('/');

    public string Layout => shell.Layout;
}
