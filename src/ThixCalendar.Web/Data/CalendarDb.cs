using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using MatCloud.Contract;
using MatCloud.Contract.Calendar;

namespace ThixCalendar.Web.Data;

/// <summary>Which registration a Google sign-in belongs to (a refresh token works only with the client that issued it).</summary>
public enum CalendarTokenClient
{
    /// <summary>No sign-in (ICS).</summary>
    None = 0,

    /// <summary>ThixCalendar's registration: Microsoft's public client, Google's desktop client – what the apps hand over.</summary>
    App = 1,

    /// <summary>The Google web client of the installation (the sign-in in the browser).</summary>
    Web = 2,
}

/// <summary>
/// An account of ThixCalendar the server keeps in step (sync mode Cloud): the sign-in (protected with Data Protection, never shown, never logged) and
/// how the last sync went. Its account, calendars and events are items of the host's sync; this row is what only the server needs.
/// </summary>
public sealed class CalendarConnection
{
    public long Id { get; set; }

    /// <summary>The person (the host's account id).</summary>
    public long PersonId { get; set; }

    /// <summary>The SyncId of the account (collection accounts).</summary>
    public string Account { get; set; } = string.Empty;

    public CalendarAccountKind Kind { get; set; }

    /// <summary>The e-mail address of the online account.</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>The address of an ICS account.</summary>
    public string Url { get; set; } = string.Empty;

    /// <summary>The refresh token, protected (empty for ICS and after the provider refused it).</summary>
    public string ProtectedToken { get; set; } = string.Empty;

    public CalendarTokenClient Client { get; set; }

    public CalendarCloudState State { get; set; }

    public DateTime? LastSync { get; set; }

    /// <summary>When the worker syncs it next.</summary>
    public DateTime NextSync { get; set; }

    /// <summary>What went wrong last (for the person, German; never a token).</summary>
    public string Problem { get; set; } = string.Empty;

    /// <summary>Failed syncs in a row (the wait grows with them).</summary>
    public int Failures { get; set; }

    public DateTime CreateDate { get; set; }

    public long? CreateUserId { get; set; }

    public DateTime UpdateDate { get; set; }

    public long? UpdateUserId { get; set; }
}

/// <summary>A setting of the installation for ThixCalendar (the Google web client), as text; a secret is protected.</summary>
public sealed class CalendarSetting
{
    public string Key { get; set; } = string.Empty;

    public string Value { get; set; } = string.Empty;
}

/// <summary>
/// ThixCalendar's own data on the host's PostgreSQL, in the schema <see cref="Schema"/> with its own migration history
/// (<c>calendar.__EFMigrationsHistory</c>, MatDesign docs/PRODUCT-MODULES.md section 2). Its first migration takes over the table MatCloud's module
/// kept in <c>public</c> (with its rows) and the two settings of the Google web client. The business layer gets it through <see cref="Business.CalendarStore"/>;
/// a page never queries it.
/// </summary>
public sealed class CalendarDb(DbContextOptions<CalendarDb> options) : DbContext(options)
{
    public const string Schema = "calendar";

    public const string HistoryTable = "__EFMigrationsHistory";

    public DbSet<CalendarConnection> Connections => Set<CalendarConnection>();

    public DbSet<CalendarSetting> Settings => Set<CalendarSetting>();

    /// <summary>The person who changes something (the audit columns); null: the server.</summary>
    public long? ActingPersonId { get; set; }

    /// <summary>Configures the options for the host's PostgreSQL (the history table in ThixCalendar's schema).</summary>
    public static void Configure(DbContextOptionsBuilder builder, string connectionString) =>
        builder.UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(HistoryTable, Schema));

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasDefaultSchema(Schema);
        b.Entity<CalendarConnection>(e =>
        {
            e.ToTable("CalendarConnection");
            e.Property(x => x.PersonId).HasColumnName("UserId");
            e.HasIndex(x => new { x.PersonId, x.Account }).IsUnique().HasDatabaseName("IX_CalendarConnection_UserId_Account");
            e.HasIndex(x => x.NextSync).HasDatabaseName("IX_CalendarConnection_NextSync");
            e.Property(x => x.Account).HasMaxLength(64);
            e.Property(x => x.Kind).HasConversion<int>();
            e.Property(x => x.Client).HasConversion<int>();
            e.Property(x => x.State).HasConversion<int>();
            e.Property(x => x.UserName).HasMaxLength(320);
            e.Property(x => x.Url).HasMaxLength(2000);
            e.Property(x => x.Problem).HasMaxLength(500);
        });
        b.Entity<CalendarSetting>(e =>
        {
            e.ToTable("Setting");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(64);
            e.Property(x => x.Value).HasMaxLength(2000);
        });
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        Stamp();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        Stamp();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>Fills the audit columns of the connections.</summary>
    private void Stamp()
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries<CalendarConnection>())
        {
            var row = entry.Entity;
            switch (entry.State)
            {
                case EntityState.Added:
                    if (row.CreateDate == default)
                    {
                        row.CreateDate = now;
                    }

                    row.CreateUserId ??= ActingPersonId;
                    row.UpdateDate = now;
                    row.UpdateUserId = ActingPersonId ?? row.CreateUserId;
                    break;
                case EntityState.Modified:
                    row.UpdateDate = now;
                    row.UpdateUserId = ActingPersonId ?? row.UpdateUserId;
                    break;
            }
        }
    }
}

/// <summary>For <c>dotnet ef migrations add</c> in this project only (never connects).</summary>
internal sealed class CalendarDbDesignFactory : IDesignTimeDbContextFactory<CalendarDb>
{
    public CalendarDb CreateDbContext(string[] args)
    {
        var builder = new DbContextOptionsBuilder<CalendarDb>();
        CalendarDb.Configure(builder, "Host=localhost;Database=design");
        return new CalendarDb(builder.Options);
    }
}
