namespace ThixCalendar.Core.Infrastructure;

/// <summary>
/// The domain package (ThixCalendar.Domain: the providers) speaks as this app: its user agent carries the build number, its warnings go into the log
/// file. Set when ThixCalendar.Core is loaded, before any provider is asked.
/// </summary>
internal static class DomainHooks
{
#pragma warning disable CA2255 // the domain package must speak as this app before any provider is asked
    [System.Runtime.CompilerServices.ModuleInitializer]
#pragma warning restore CA2255
    internal static void Connect()
    {
        ProviderHttp.UserAgent = $"ThixCalendar/{AppInfo.BuildNumber}";
        ProviderLog.Sink = Log.Warning;
    }
}
