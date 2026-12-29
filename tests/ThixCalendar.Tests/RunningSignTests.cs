using ThixCalendar.Core.Business;

namespace ThixCalendar.Tests;

/// <summary>ThixMail finds ThixCalendar by a name both know (MailReminders in ThixOffice, whose tests hold the same names).</summary>
public sealed class RunningSignTests
{
    [Fact]
    public void ThixMail_knows_the_name() =>
        Assert.Equal(OperatingSystem.IsLinux() ? @"Global\ThixCalendar.SingleInstance." + Environment.UserName : "ThixCalendar.SingleInstance", RunningSign.Name);

    [Fact]
    public void The_sign_is_there_until_it_is_taken_down()
    {
        if (Mutex.TryOpenExisting(RunningSign.Name, out var real))
        {
            real.Dispose();
            return; // a ThixCalendar runs on this computer: its own sign stays
        }

        using (RunningSign.Show())
        {
            Assert.True(Mutex.TryOpenExisting(RunningSign.Name, out var sign));
            sign.Dispose();
        }

        Assert.False(Mutex.TryOpenExisting(RunningSign.Name, out _));
    }
}
