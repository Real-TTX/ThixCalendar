using Microsoft.Extensions.DependencyInjection;
using MatUi.Razor;
using ThixCalendar.Web.Business;
using ThixCalendar.Web.Hosting;

namespace ThixCalendar.Web.Ui;

/// <summary>
/// What every page of the calendar needs, on MatUi's page model (messages after a redirect, the way back, errors at a field): the person (as ThixCalendar's
/// business layer knows them, from the host), the store to hand to the business layer (a page never queries it itself), the secrets.
/// </summary>
public abstract class CalendarPageModel : UiPageModel
{
    protected ICalendarHost Host => HttpContext.RequestServices.GetRequiredService<ICalendarHost>();

    protected CalendarStore Store => HttpContext.RequestServices.GetRequiredService<CalendarStore>();

    protected CalendarKeys Keys => HttpContext.RequestServices.GetRequiredService<CalendarKeys>();

    protected CalendarActor Actor => Host.Actor(HttpContext);
}
