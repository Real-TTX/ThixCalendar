using System.Collections.Concurrent;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using ThixCalendar.Web.Business;
using ThixCalendar.Web.Data;
using ThixCalendar.Web.Hosting;
using ThixCalendar.Web.Items;

namespace ThixCalendar.Module.Tests;

/// <summary>A test that needs PostgreSQL: it runs when <c>THIXCALENDAR_TEST_DB</c> names a server (a connection string with the right to create databases), else it is skipped.</summary>
public sealed class DbFactAttribute : FactAttribute
{
    public DbFactAttribute()
    {
        if (TestDatabase.Admin is null)
        {
            Skip = "THIXCALENDAR_TEST_DB is not set (a PostgreSQL connection string with the right to create databases).";
        }
    }
}

/// <summary>A database of its own for one test, dropped afterwards. <see cref="CreateAsync"/> migrates it unless told not to (the migration tests set it up first).</summary>
public sealed class TestDatabase : IAsyncDisposable
{
    private readonly string _name = "thixcalendar_t_" + Guid.NewGuid().ToString("N")[..12];

    private TestDatabase()
    {
    }

    public static string? Admin => Environment.GetEnvironmentVariable("THIXCALENDAR_TEST_DB");

    public string ConnectionString { get; private set; } = string.Empty;

    public static async Task<TestDatabase> CreateAsync(bool migrate = true)
    {
        var test = new TestDatabase();
        await using (var admin = new NpgsqlConnection(Admin))
        {
            await admin.OpenAsync();
            await using var create = new NpgsqlCommand($"CREATE DATABASE \"{test._name}\"", admin);
            await create.ExecuteNonQueryAsync();
        }

        test.ConnectionString = new NpgsqlConnectionStringBuilder(Admin) { Database = test._name, Timeout = 30 }.ConnectionString;
        if (migrate)
        {
            await test.MigrateAsync();
        }

        return test;
    }

    public async Task MigrateAsync()
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var db = NewContext();
                await db.Database.MigrateAsync();
                return;
            }
            catch (NpgsqlException) when (attempt < 3)
            {
                // a server that has just created the database may refuse the first connection for a moment
                NpgsqlConnection.ClearAllPools();
                await Task.Delay(1000);
            }
        }
    }

    public CalendarDb NewContext()
    {
        var builder = new DbContextOptionsBuilder<CalendarDb>();
        CalendarDb.Configure(builder, ConnectionString);
        return new CalendarDb(builder.Options);
    }

    public async Task ExecuteAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync();
    }

    public async Task<object?> ScalarAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }

    public async ValueTask DisposeAsync()
    {
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(Admin);
        await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_name}\" WITH (FORCE)", admin);
        await drop.ExecuteNonQueryAsync();
    }
}

/// <summary>
/// The host's sync in memory, as MatCloud's general sync behaves for ThixCalendar's items: one revision counter, a write keeps a tombstone for a delete,
/// only the server writes the collections cloud-*, the source of a write is the device, "Web" or the server's source.
/// </summary>
public sealed class FakeItemStore : ICalendarItemStore
{
    public const string ServerSource = "MatCloud";

    private readonly ConcurrentDictionary<(long Person, string Collection, string Key), Entry> _items = new();
    private long _revision;

    public sealed record Entry(CalendarStoredItem Item, bool IsDeleted, long Revision);

    /// <summary>Every entry, tombstones too (what a device would get from the changes).</summary>
    public IReadOnlyList<Entry> All(long person, string collection) =>
        _items.Where(i => i.Key.Person == person && i.Key.Collection == collection).Select(i => i.Value).OrderBy(e => e.Revision).ToList();

    /// <summary>A device of ThixCalendar pushes (as MatCloud's sync takes it: never into cloud-*).</summary>
    public bool DevicePush(long person, CalendarItemChange change, string device = "ANNA-PC")
    {
        if (change.Collection.StartsWith("cloud-", StringComparison.Ordinal))
        {
            return false;
        }

        Write(person, change, device);
        return true;
    }

    public Task<IReadOnlyList<CalendarStoredItem>> ReadAsync(long personId, string collection, string? keyPrefix, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<CalendarStoredItem>>(Live(personId, collection, keyPrefix).Select(e => e.Item).ToList());

    public Task<CalendarStoredItem?> FindAsync(long personId, string collection, string key, CancellationToken ct) =>
        Task.FromResult(_items.TryGetValue((personId, collection, key), out var entry) && !entry.IsDeleted ? entry.Item : null);

    public Task<IReadOnlyDictionary<string, string?>> HashesAsync(long personId, string collection, string? keyPrefix, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<string, string?>>(Live(personId, collection, keyPrefix).ToDictionary(e => e.Item.Key, e => e.Item.ContentHash, StringComparer.Ordinal));

    public Task PushAsync(CalendarActor writer, IReadOnlyList<CalendarItemChange> changes, CancellationToken ct)
    {
        foreach (var change in changes)
        {
            if (change.Collection.StartsWith("cloud-", StringComparison.Ordinal) && writer.Client != CalendarClient.Server)
            {
                continue;
            }

            Write(writer.PersonId, change, writer.Client == CalendarClient.Server ? ServerSource : writer.DeviceName ?? "Web");
        }

        return Task.CompletedTask;
    }

    public Task<long> LatestAsync(long personId, CancellationToken ct) =>
        Task.FromResult(_items.Where(i => i.Key.Person == personId).Select(i => i.Value.Revision).DefaultIfEmpty(0).Max());

    public Task<long> WaitAsync(CalendarActor actor, long since, TimeSpan timeout, CancellationToken ct) => LatestAsync(actor.PersonId, ct);

    private IEnumerable<Entry> Live(long person, string collection, string? prefix) =>
        _items.Where(i => i.Key.Person == person && i.Key.Collection == collection && !i.Value.IsDeleted &&
                          (prefix is null || i.Key.Key.StartsWith(prefix, StringComparison.Ordinal)))
            .Select(i => i.Value);

    private void Write(long person, CalendarItemChange change, string source)
    {
        var revision = Interlocked.Increment(ref _revision);
        var item = new CalendarStoredItem(change.Collection, change.Key, change.IsDeleted ? null : change.Data, change.IsDeleted ? null : change.ContentHash,
            change.UpdatedAt.UtcDateTime, source);
        _items[(person, change.Collection, change.Key)] = new Entry(item, change.IsDeleted, revision);
    }
}

/// <summary>The host's answers, fixed.</summary>
public sealed class FakeHost(CalendarActor actor) : ICalendarHost
{
    public bool SwitchedOn { get; set; } = true;

    public List<(string Message, bool Error)> Flashes { get; } = [];

    public CalendarActor Actor(HttpContext http) => actor;

    public Task<bool> IsSwitchedOnAsync(CancellationToken ct) => Task.FromResult(SwitchedOn);

    public Task<string> PublicAddressAsync(HttpContext http, CancellationToken ct) => Task.FromResult("https://cloud.example");

    public string Layout { get; init; } = "_TestLayout";

    public void Flash(HttpContext http, string message, bool error) => Flashes.Add((message, error));
}

/// <summary>What the tests build the business layer from.</summary>
public static class Build
{
    public static readonly IDataProtectionProvider Protection = DataProtectionProvider.Create("ThixCalendar.Module.Tests");

    public static CalendarKeys Keys(string purpose = "MatCloud.Calendar", string? googleAppSecret = "google-app-secret") =>
        new(Protection, Options.Create(new CalendarWebOptions { ProtectionPurpose = purpose, GoogleAppSecret = googleAppSecret }));

    public static CalendarStore Store(TestDatabase test, FakeItemStore items) => new(test.NewContext(), items);

    public static CalendarActor Browser(long person, bool admin = false) => new(person, admin, CalendarClient.Browser);

    public static CalendarActor Device(long person, string name = "ANNA-PC") => new(person, false, CalendarClient.OwnDevice, 7, name);

    public static CalendarActor Guest(long person) => new(person, false, CalendarClient.GuestDevice, 9, "ANNA-MAIL");
}
