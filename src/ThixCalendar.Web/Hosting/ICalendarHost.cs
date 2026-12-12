using Microsoft.AspNetCore.Http;

namespace ThixCalendar.Web.Hosting;

/// <summary>
/// The few answers ThixCalendar's web side needs from the server that hosts it (MatDesign docs/PRODUCT-MODULES.md: the seam). A host implements it once
/// (MatCloud: ThixCalendar.CloudModule) and registers it as a scoped service; the pages ask it, the business layer gets what it answered.
/// </summary>
public interface ICalendarHost
{
    /// <summary>The person signed in in the browser of this request (the pages are behind the host's sign-in).</summary>
    CalendarActor Actor(HttpContext http);

    /// <summary>Whether ThixCalendar is switched on in this installation (the worker syncs nothing while it is off).</summary>
    Task<bool> IsSwitchedOnAsync(CancellationToken ct);

    /// <summary>The public address of this installation, without a slash at the end (the redirect address of the Google sign-in).</summary>
    Task<string> PublicAddressAsync(HttpContext http, CancellationToken ct);

    /// <summary>The layout the pages are drawn in (the host's shell: its menu, top bar, the toolkit MatUi, the stylesheet of this library).</summary>
    string Layout { get; }

    /// <summary>A message for the person after a redirect (a toast of the host's shell); <paramref name="error"/>: it went wrong.</summary>
    void Flash(HttpContext http, string message, bool error);
}
