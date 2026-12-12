using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ThixCalendar.Web.Hosting;

namespace ThixCalendar.Web.Business;

/// <summary>
/// Keeps the accounts in step that the server holds: every 30 seconds (or at once when <see cref="Wake"/> is called – a hand-over, "Jetzt abgleichen") it
/// syncs the connections that are due, each in a fresh scope, one after the other. Not while ThixCalendar is switched off in the installation
/// (<see cref="ICalendarHost.IsSwitchedOnAsync"/>).
/// </summary>
public sealed class CalendarWorker(IServiceScopeFactory scopes, ILogger<CalendarWorker> logger) : BackgroundService
{
    /// <summary>The most accounts of one round (the rest follow in the next).</summary>
    public const int RoundSize = 20;

    private static readonly SemaphoreSlim Signal = new(0, 1);

    /// <summary>Tests switch the loop off and call <see cref="RunOnceAsync"/> themselves.</summary>
    public static bool Enabled { get; set; } = true;

    public static void Wake()
    {
        if (Signal.CurrentCount == 0)
        {
            try
            {
                Signal.Release();
            }
            catch (SemaphoreFullException)
            {
                // woken already
            }
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        Action<string> sink = message => logger.LogWarning("Calendar provider: {Message}", message);
        Domain.Providers.ProviderLog.Sink = sink;
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                if (Enabled)
                {
                    try
                    {
                        await RunOnceAsync(scopes, logger, stoppingToken);
                    }
                    catch (Exception ex) when (ex is not OperationCanceledException)
                    {
                        logger.LogWarning(ex, "The calendar sync failed; it tries again later.");
                    }
                }

                await Signal.WaitAsync(TimeSpan.FromSeconds(30), stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // the app stops
        }
        finally
        {
            // the logger goes with the app: the providers must not write into it afterwards (another host, the tests)
            if (Domain.Providers.ProviderLog.Sink == sink)
            {
                Domain.Providers.ProviderLog.Sink = null;
            }
        }
    }

    /// <summary>Syncs the connections that are due; returns how many.</summary>
    public static async Task<int> RunOnceAsync(IServiceScopeFactory scopes, ILogger logger, CancellationToken ct)
    {
        List<long> due;
        using (var scope = scopes.CreateScope())
        {
            if (!await scope.ServiceProvider.GetRequiredService<ICalendarHost>().IsSwitchedOnAsync(ct))
            {
                return 0;
            }

            var db = scope.ServiceProvider.GetRequiredService<CalendarStore>().Db;
            var now = DateTime.UtcNow;
            due = await db.Connections.AsNoTracking().Where(c => c.NextSync <= now).OrderBy(c => c.NextSync).Take(RoundSize)
                .Select(c => c.Id).ToListAsync(ct);
        }

        foreach (var id in due)
        {
            using var scope = scopes.CreateScope();
            var store = scope.ServiceProvider.GetRequiredService<CalendarStore>();
            var keys = scope.ServiceProvider.GetRequiredService<CalendarKeys>();
            var connection = await store.Db.Connections.FirstOrDefaultAsync(c => c.Id == id, ct);
            if (connection is null)
            {
                continue;
            }

            try
            {
                await CalendarCloudSync.SyncAsync(store, keys, connection, ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "The calendar account {Id} could not be synced.", id);
                await store.Db.Connections.Where(c => c.Id == id)
                    .ExecuteUpdateAsync(s => s.SetProperty(c => c.NextSync, DateTime.UtcNow.AddMinutes(15)), ct);
            }
        }

        return due.Count;
    }
}
