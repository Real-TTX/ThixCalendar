namespace ThixCalendar.Domain.Providers;

/// <summary>
/// The log of the providers: the app points <see cref="Sink"/> at its own log (ThixCalendar: its log file, MatCloud: the worker's logger). The providers
/// never log tokens or the contents of events.
/// </summary>
public static class ProviderLog
{
    public static Action<string>? Sink { get; set; }

    /// <summary>Writes a warning; a log that fails (the logger of a host that has stopped) never breaks the sync.</summary>
    public static void Warning(string message)
    {
        try
        {
            Sink?.Invoke(message);
        }
        catch (Exception ex) when (ex is ObjectDisposedException or AggregateException)
        {
            // the log is gone; the warning with it
        }
    }
}
