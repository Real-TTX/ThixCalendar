// STAND-IN of MatCloud.Modules 1.0 (see the project file): the members the concept names, as far as ThixCalendar's adapter needs them.
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace MatCloud.Modules;

/// <summary>The major of the contract an adapter was built for; MatCloud refuses a module of another major.</summary>
public static class ModuleContract
{
    public const int Major = 1;
}

/// <summary>Who acts: a person in the browser, or a device of an app.</summary>
public sealed record Actor(long UserId, bool IsAdmin, long? DeviceId = null, string? DeviceName = null, string? App = null)
{
    public string Source => DeviceName ?? "Web";

    /// <summary>The browser of the account or a device of exactly <paramref name="app"/> (the grants do not count).</summary>
    public bool IsOwnApp(string app) => DeviceId is null || App == app;
}

/// <summary>What an app keeps for one account.</summary>
public sealed record AppUsage(long Items, long Bytes, DateTime? LastChange)
{
    public static readonly AppUsage None = new(0, 0, null);
}

/// <summary>An outcome of a change: its value, or what is wrong.</summary>
public sealed record Outcome<T>(T? Value, string? Error, string? Field = null, bool NotFound = false)
{
    public bool Ok => Error is null && !NotFound;
}

/// <summary>An app module of MatCloud.</summary>
public interface ICloudModule
{
    int ContractMajor => ModuleContract.Major;

    string AppId { get; }

    string Home { get; }

    string Icon { get; }

    string MenuTitle { get; }

    string MenuPartial { get; }

    long? MaxRequestBodyBytes { get; }

    bool UsesGeneralSync => false;

    IReadOnlyList<string> GuestApps => [];

    IReadOnlyList<string> ReadingGuestApps => [];

    /// <summary>The module's own stylesheets, put into the head of its pages.</summary>
    IReadOnlyList<string> Stylesheets => [];

    /// <summary>The module's own DbContexts (own schema, own migration history), migrated after MatCloud's model.</summary>
    IReadOnlyList<Type> DbContexts => [];

    void AddServices(IServiceCollection services);

    void MapEndpoints(IEndpointRouteBuilder routes);

    Task<int> MaintainAsync(IServiceProvider services, CancellationToken ct);

    Task DeleteDataAsync(IServiceProvider services, long userId, CancellationToken ct);

    Task<AppUsage> UsageAsync(IServiceProvider services, long userId, CancellationToken ct);

    Task<AppUsage> TotalUsageAsync(IServiceProvider services, CancellationToken ct);
}

/// <summary>An item of the general sync.</summary>
public sealed record ModuleSyncItem(string Collection, string Key, string? Data, string? ContentHash, DateTimeOffset UpdatedAt, bool IsDeleted = false, string? Source = null);

/// <summary>The general sync of the module's own app (a module that is a web client of it).</summary>
public interface IGeneralSync
{
    Task<IReadOnlyList<ModuleSyncItem>> ReadAsync(long userId, string app, string collection, string? keyPrefix, CancellationToken ct);

    Task<IReadOnlyDictionary<string, string?>> HashesAsync(long userId, string app, string collection, string? keyPrefix, CancellationToken ct);

    Task PushAsync(Actor actor, string app, IReadOnlyList<ModuleSyncItem> items, CancellationToken ct);

    Task<long> LatestAsync(long userId, string app, CancellationToken ct);

    Task<long> WaitAsync(Actor actor, string app, long since, TimeSpan timeout, CancellationToken ct);

    Task<AppUsage> UsageAsync(long userId, string app, CancellationToken ct);

    Task<AppUsage> TotalUsageAsync(string app, CancellationToken ct);

    Task DeleteAsync(long userId, string app, CancellationToken ct);
}

/// <summary>The host's answers for a module: who acts in the browser, whether an app is on, the public address, the shell.</summary>
public interface IModuleHost
{
    Actor CurrentActor(HttpContext http);

    Task<bool> IsEnabledAsync(string app, CancellationToken ct);

    Task<string> BaseUrlAsync(HttpContext http, CancellationToken ct);

    string Layout { get; }

    void Flash(HttpContext http, string message, bool error);

    /// <summary>The connection string of MatCloud's database (a module's own DbContext runs on it, in its own schema).</summary>
    string ConnectionString { get; }
}

/// <summary>The device routes of a module.</summary>
public interface IDeviceRoutes
{
    /// <summary>The group for the device routes of an app: a valid device token, a device of this app (or a guest, with <paramref name="guests"/>), the app on.</summary>
    RouteGroupBuilder ForApp(IEndpointRouteBuilder routes, string app, bool guests = false);

    Actor ActorOf(HttpContext http);

    IResult Answer<T>(Outcome<T> outcome);

    IResult Error(int status, string message, string? field = null);
}
