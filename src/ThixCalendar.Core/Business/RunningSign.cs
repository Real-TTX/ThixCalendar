using ThixCalendar.Core.Infrastructure;

namespace ThixCalendar.Core.Business;

/// <summary>
/// Says that ThixCalendar runs: a named mutex that is there as long as the program. ThixMail looks for it (MailReminders in ThixOffice) and shows no
/// reminders of its own then, so nothing reminds twice. Nobody waits for the mutex. The name is agreed with ThixMail: change it in both or in none.
/// </summary>
public static class RunningSign
{
    /// <summary>
    /// The name. On Linux .NET keeps a plain name per session of the kernel, and a desktop starts every program in a session of its own: there it is one for
    /// the whole computer, with the user in it.
    /// </summary>
    public static string Name { get; } = OperatingSystem.IsLinux()
        ? @"Global\ThixCalendar.SingleInstance." + string.Concat(Environment.UserName.Select(sign => char.IsAsciiLetterOrDigit(sign) ? sign : '_'))
        : "ThixCalendar.SingleInstance";

    /// <summary>Puts the sign up; disposing it takes it down, and so does the end of the program. Null when the system refuses: ThixMail then reminds as well.</summary>
    public static IDisposable? Show()
    {
        try
        {
            return new Mutex(initiallyOwned: false, Name);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
        {
            Log.Warning($"ThixMail cannot see that ThixCalendar runs: {exception.Message}");
            return null;
        }
    }
}
