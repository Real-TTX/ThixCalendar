using Microsoft.AspNetCore.Mvc;
using MatUi.Razor;
using ThixCalendar.Web.Business;
using ThixCalendar.Web.Ui;

namespace ThixCalendar.Web.Pages.Calendar;

/// <summary>Where Google sends the browser back after the sign-in (the redirect address of this MatCloud's Google web client): connects and goes to "Konten".</summary>
public sealed class GoogleModel : CalendarPageModel
{
    public async Task<IActionResult> OnGetAsync(string? state, string? code, string? error)
    {
        var outcome = await CalendarConnections.FinishGoogleAsync(Store, Keys, Actor, state, code, error, HttpContext.RequestAborted);
        if (outcome.Ok)
        {
            Flash("Das Google-Konto ist verbunden – MatCloud gleicht es jetzt ab.");
        }
        else
        {
            FlashError(outcome.Error ?? "Die Anmeldung bei Google hat nicht geklappt.");
        }

        return Redirect("/Calendar/Accounts");
    }
}
