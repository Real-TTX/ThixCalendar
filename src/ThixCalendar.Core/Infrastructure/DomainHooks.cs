namespace ThixCalendar.Core.Infrastructure;

/// <summary>
/// The domain package (ThixCalendar.Domain: the providers) speaks as this app: its user agent carries the build number, its warnings go into the log
/// file. Set when ThixCalendar.Core is loaded, before any provider is asked.
/// </summary>
internal static class DomainHooks
{
    [System.Runtime.CompilerServices.ModuleInitializer]
    internal static void Connect()
    {
        ProviderHttp.UserAgent = $"ThixCalendar/{AppInfo.BuildNumber}";
        ProviderLog.Sink = Log.Warning;
    }
}
