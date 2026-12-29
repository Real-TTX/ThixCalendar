using ThixCalendar.Core.Infrastructure;

namespace ThixCalendar.Core.Business;

/// <summary>
/// Says on Windows and macOS that ThixCalendar runs: a named mutex that is there as long as the program. ThixMail looks for it (MailReminders in ThixOffice)
/// and shows no reminders of its own then, so nothing reminds twice. Nobody waits for the mutex. The name is agreed with ThixMail: change it in both or in
/// none. On Linux ThixMail looks for the running program instead: .NET keeps a mutex there per session of the kernel or in a folder that is not the same in
/// two versions of .NET.
/// </summary>
public static class RunningSign
{
    public const string Name = "ThixCalendar.SingleInstance";

    /// <summary>Puts the sign up; disposing it takes it down, and so does the end of the program. Null when the system refuses: ThixMail then reminds as well.</summary>
    public static IDisposable? Show()
    {
        if (OperatingSystem.IsLinux())
        {
            return null;
        }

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
