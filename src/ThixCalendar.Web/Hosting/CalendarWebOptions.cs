using System.Reflection;

namespace ThixCalendar.Web.Hosting;

/// <summary>
/// What a host sets once when it adds ThixCalendar's web side (<see cref="CalendarWeb.AddThixCalendarWeb"/>). Nothing here is read from the
/// environment by the library itself: the host decides where its configuration comes from.
/// </summary>
public sealed class CalendarWebOptions
{
    /// <summary>The connection string of the host's PostgreSQL; ThixCalendar's tables live in its own schema there (<see cref="Data.CalendarDb.Schema"/>).</summary>
    public Func<IServiceProvider, string>? ConnectionString { get; set; }

    /// <summary>
    /// The start of the Data Protection purposes the sign-ins and the installation's secrets are protected with ("&lt;prefix&gt;.Tokens",
    /// "&lt;prefix&gt;.Settings"). A host that protected them before keeps its own prefix, or they cannot be read any more.
    /// </summary>
    public string ProtectionPurpose { get; set; } = "ThixCalendar.Web";

    /// <summary>
    /// The secret of ThixCalendar's Google desktop client (refreshes the Google sign-ins the apps hand over). Null: the one built into this library
    /// (assembly metadata ThixCalendarGoogleClientSecret, from the repository secret THIXCALENDAR_GOOGLE_CLIENT_SECRET at its build), else none.
    /// </summary>
    public string? GoogleAppSecret { get; set; }

    /// <summary>The Google web client of the installation from the host's configuration (then the administrator cannot change it on the settings page).</summary>
    public string? GoogleWebClientId { get; set; }

    public string? GoogleWebClientSecret { get; set; }

    /// <summary>The name of the host's setting the Google web client comes from (shown to the administrator), or null.</summary>
    public string? GoogleWebClientConfigurationName { get; set; }

    /// <summary>Whether the background sync of the accounts the server keeps runs (a host's tests switch it off).</summary>
    public bool RunWorker { get; set; } = true;

    internal string BuiltInGoogleAppSecret() =>
        typeof(CalendarWebOptions).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "ThixCalendarGoogleClientSecret")?.Value ?? string.Empty;
}
