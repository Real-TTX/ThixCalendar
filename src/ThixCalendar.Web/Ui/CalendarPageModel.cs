using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.Extensions.DependencyInjection;
using ThixCalendar.Web.Business;
using ThixCalendar.Web.Hosting;

namespace ThixCalendar.Web.Ui;

/// <summary>
/// What every page of the calendar needs: the person (as ThixCalendar's business layer knows them, from the host), the store to hand to the business
/// layer (a page never queries it itself), the secrets, the messages after a redirect.
/// </summary>
public abstract class CalendarPageModel : PageModel
{
    protected ICalendarHost Host => HttpContext.RequestServices.GetRequiredService<ICalendarHost>();

    protected CalendarStore Store => HttpContext.RequestServices.GetRequiredService<CalendarStore>();

    protected CalendarKeys Keys => HttpContext.RequestServices.GetRequiredService<CalendarKeys>();

    protected CalendarActor Actor => Host.Actor(HttpContext);

    protected void Flash(string message) => Host.Flash(HttpContext, message, error: false);

    protected void FlashError(string message) => Host.Flash(HttpContext, message, error: true);

    /// <summary>Back to where the person came from, only to an address of this app.</summary>
    protected IActionResult Back(string? returnUrl, string fallback)
        => !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : LocalRedirect(fallback);

    /// <summary>Writes the error of an outcome at its field (or at the top of the form).</summary>
    protected void AddError(string? field, string? message) => ModelState.AddModelError(field ?? string.Empty, message ?? "Das hat nicht geklappt.");
}
