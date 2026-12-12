using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using MatCloud.Contract;
using MatCloud.Contract.Calendar;
using ThixCalendar.Domain.Providers;
using ThixCalendar.Web.Data;
using ThixCalendar.Web.Hosting;

namespace ThixCalendar.Web.Business;

/// <summary>The Google web client of the installation (the sign-in in the browser), as the administrator entered it.</summary>
public sealed record GoogleWebClient(string ClientId, string ClientSecret)
{
    public bool IsSet => ClientId.Length > 0 && ClientSecret.Length > 0;
}

/// <summary>
/// The secrets of ThixCalendar's web side (a singleton): protects the refresh tokens (Data Protection, the host's keys), knows ThixCalendar's
/// registrations (Microsoft: a public client; Google: the desktop client, its secret from the build or the host's configuration) and the Google web
/// client of the installation (from the host's configuration, else what the administrator entered: <see cref="CalendarSetting"/>, the secret protected).
/// </summary>
public sealed class CalendarKeys
{
    public const string GoogleWebClientIdSetting = "Calendar.GoogleWebClientId";
    public const string GoogleWebClientSecretSetting = "Calendar.GoogleWebClientSecret";

    private readonly IDataProtector _tokens;
    private readonly IDataProtector _settings;
    private readonly CalendarWebOptions _options;

    public CalendarKeys(IDataProtectionProvider protection, IOptions<CalendarWebOptions> options)
    {
        _options = options.Value;
        _tokens = protection.CreateProtector(_options.ProtectionPurpose + ".Tokens");
        _settings = protection.CreateProtector(_options.ProtectionPurpose + ".Settings");
        GoogleAppSecret = _options.GoogleAppSecret is { Length: > 0 } secret ? secret : _options.BuiltInGoogleAppSecret();
    }

    /// <summary>The secret of ThixCalendar's Google desktop client ("" when there is none: handed-over Google sign-ins cannot be kept then).</summary>
    public string GoogleAppSecret { get; }

    /// <summary>Whether the Google web client comes from the host's configuration (then the page cannot change it).</summary>
    public bool GoogleWebClientFromConfiguration => _options.GoogleWebClientId is { Length: > 0 };

    /// <summary>Where the host's configuration of the Google web client lives (named in the message of the settings page), or null.</summary>
    public string? GoogleWebClientConfigurationName => _options.GoogleWebClientConfigurationName;

    public string Protect(string token) => token.Length == 0 ? string.Empty : _tokens.Protect(token);

    /// <summary>The token, or "" when it cannot be read (other keys): the account then needs a new sign-in.</summary>
    public string Unprotect(string protectedToken)
    {
        if (protectedToken.Length == 0)
        {
            return string.Empty;
        }

        try
        {
            return _tokens.Unprotect(protectedToken);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return string.Empty;
        }
    }

    /// <summary>The registration a refresh token of <paramref name="connection"/> is refreshed with.</summary>
    internal async Task<OAuthProfile?> ProfileAsync(CalendarDb db, CalendarConnection connection, CancellationToken ct) => connection.Kind switch
    {
        CalendarAccountKind.Microsoft => OAuthProfile.Microsoft(CalendarContract.MicrosoftClientId),
        CalendarAccountKind.Google when connection.Client == CalendarTokenClient.Web =>
            await GoogleWebClientAsync(db, ct) is { IsSet: true } web ? OAuthProfile.Google(web.ClientId, web.ClientSecret) : null,
        CalendarAccountKind.Google => GoogleAppSecret.Length > 0 ? OAuthProfile.Google(CalendarContract.GoogleClientId, GoogleAppSecret) : null,
        _ => null,
    };

    public async Task<GoogleWebClient> GoogleWebClientAsync(CalendarDb db, CancellationToken ct)
    {
        if (_options.GoogleWebClientId is { Length: > 0 } id && _options.GoogleWebClientSecret is { Length: > 0 } secret)
        {
            return new GoogleWebClient(id, secret);
        }

        var settings = await db.Settings.AsNoTracking()
            .Where(s => s.Key == GoogleWebClientIdSetting || s.Key == GoogleWebClientSecretSetting)
            .ToDictionaryAsync(s => s.Key, s => s.Value, ct);
        var storedSecret = settings.GetValueOrDefault(GoogleWebClientSecretSetting) ?? string.Empty;
        try
        {
            storedSecret = storedSecret.Length == 0 ? string.Empty : _settings.Unprotect(storedSecret);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            storedSecret = string.Empty;
        }

        return new GoogleWebClient(settings.GetValueOrDefault(GoogleWebClientIdSetting) ?? string.Empty, storedSecret);
    }

    internal string ProtectSetting(string value) => value.Length == 0 ? string.Empty : _settings.Protect(value);
}
