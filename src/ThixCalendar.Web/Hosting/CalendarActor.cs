namespace ThixCalendar.Web.Hosting;

/// <summary>Where a request of the business layer comes from.</summary>
public enum CalendarClient
{
    /// <summary>The person in the browser (the pages and what they fetch).</summary>
    Browser = 0,

    /// <summary>A device of ThixCalendar itself (it hands sign-ins over and changes events of accounts the server keeps).</summary>
    OwnDevice = 1,

    /// <summary>A device of another app the host lets into ThixCalendar's data (ThixMail): it reaches the items through the host's sync only.</summary>
    GuestDevice = 2,

    /// <summary>The server itself (the sync of the accounts it keeps): what it writes is marked with the host's server source.</summary>
    Server = 3,
}

/// <summary>
/// Who asks ThixCalendar's business layer to do something – ThixCalendar's own idea of it, never the host's: the person (the host's account id is the
/// person id), whether they administer the installation, and from where they ask. A host turns its own actor into this one at the edge (MatCloud:
/// ThixCalendar.CloudModule).
/// </summary>
public sealed record CalendarActor(long PersonId, bool IsAdmin, CalendarClient Client, long? DeviceId = null, string? DeviceName = null)
{
    public bool IsBrowser => Client == CalendarClient.Browser;

    /// <summary>The browser or a device of ThixCalendar itself – not a guest (for what only ThixCalendar does: hand a sign-in over, change an event at the provider).</summary>
    public bool IsOwnApp => Client is CalendarClient.Browser or CalendarClient.OwnDevice;

    /// <summary>The server, writing for <paramref name="personId"/> (the sync of the accounts it keeps).</summary>
    public static CalendarActor Server(long personId) => new(personId, false, CalendarClient.Server);
}

/// <summary>The answer of a change in the business layer: what came out of it, or what is wrong (already worded for the person, in German).</summary>
public sealed record Outcome<T>(T? Value, string? Error, string? Field = null, bool NotFound = false)
{
    public bool Ok => Error is null && !NotFound;

    public static Outcome<T> Success(T value) => new(value, null);

    public static Outcome<T> Fail(string error, string? field = null) => new(default, error, field);

    /// <summary>The record does not exist or the actor may not see it: both answer the same (404), so nothing can be probed.</summary>
    public static Outcome<T> Missing() => new(default, null, null, true);
}

/// <summary>An outcome without a value.</summary>
public sealed record Outcome(string? Error, string? Field = null, bool NotFound = false)
{
    public bool Ok => Error is null && !NotFound;

    public static Outcome Success() => new((string?)null);

    public static Outcome Fail(string error, string? field = null) => new(error, field);

    public static Outcome Missing() => new(null, null, true);
}

/// <summary>Raised when an actor asks for something it may not do (a device in the browser's place, a guest, a person who is no administrator).</summary>
public sealed class CalendarNotAllowedException(string message) : Exception(message);
