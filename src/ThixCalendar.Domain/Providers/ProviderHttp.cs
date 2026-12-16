using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace ThixCalendar.Domain.Providers;

/// <summary>A provider refused or failed. <see cref="IsSignInExpired"/>: the account has to sign in again.</summary>
public sealed class ProviderException(string message, bool isSignInExpired = false, Exception? inner = null) : Exception(message, inner)
{
    public bool IsSignInExpired { get; } = isSignInExpired;
}

/// <summary>
/// The one HTTP client of the calendar providers (Graph, Google, ICS, the OAuth token endpoints). JSON goes through
/// JsonNode: no reflection, nothing a trimmed build could lose. Tests replace the network with <see cref="HandlerForTests"/>.
/// </summary>
public static class ProviderHttp
{
    private static readonly object Gate = new();
    private static HttpClient? _client;
    private static HttpMessageHandler? _clientHandler;

    /// <summary>Tests answer every request themselves (null = the network).</summary>
    public static HttpMessageHandler? HandlerForTests { get; set; }

    /// <summary>
    /// The user agent of every request: the app sets it once at its start, before the first request (ThixCalendar: <c>ThixCalendar/&lt;build&gt;</c>,
    /// MatCloud: <c>ThixCalendar/MatCloud</c>).
    /// </summary>
    public static string UserAgent { get; set; } = "ThixCalendar";

    public static HttpClient Client
    {
        get
        {
            lock (Gate)
            {
                if (_client is not null && _clientHandler == HandlerForTests)
                {
                    return _client;
                }

                _client = HandlerForTests is null
                    ? new HttpClient(new SocketsHttpHandler { AutomaticDecompression = DecompressionMethods.All, PooledConnectionLifetime = TimeSpan.FromMinutes(10) })
                    : new HttpClient(HandlerForTests, disposeHandler: false);
                _client.Timeout = TimeSpan.FromSeconds(60);
                _client.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
                _clientHandler = HandlerForTests;
                return _client;
            }
        }
    }

    /// <summary>Sends a JSON request with a bearer token; returns the JSON answer (an empty object for 204).</summary>
    public static async Task<JsonNode> SendJsonAsync(HttpMethod method, string url, string accessToken, JsonNode? body, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? headers = null, bool ignoreNotFound = false)
    {
        using var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        foreach (var (name, value) in headers ?? new Dictionary<string, string>())
        {
            request.Headers.TryAddWithoutValidation(name, value);
        }

        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        HttpResponseMessage response;
        try
        {
            response = await Client.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new ProviderException(T("Keine Verbindung zum Kalenderdienst.", "No connection to the calendar service."), inner: exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ProviderException(T("Der Kalenderdienst antwortet nicht (Zeitüberschreitung).", "The calendar service is not answering (timeout)."), inner: exception);
        }

        using (response)
        {
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text) ?? new JsonObject();
            }

            if (ignoreNotFound && response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            {
                return new JsonObject();
            }

            throw Failure(response.StatusCode, text);
        }
    }

    /// <summary>A plain GET without authentication (ICS addresses).</summary>
    public static async Task<string> GetTextAsync(string url, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await Client.GetAsync(url, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new ProviderException(response.StatusCode == HttpStatusCode.NotFound
                    ? T("Die Kalenderadresse gibt es nicht (mehr).", "The calendar address does not exist (anymore).")
                    : F("Die Kalenderadresse antwortet mit {0} {1}.", "The calendar address answers with {0} {1}.", (int)response.StatusCode, response.ReasonPhrase));
            }

            return await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new ProviderException(T("Die Kalenderadresse ist nicht erreichbar.", "The calendar address is not reachable."), inner: exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ProviderException(T("Die Kalenderadresse antwortet nicht (Zeitüberschreitung).", "The calendar address is not answering (timeout)."), inner: exception);
        }
    }

    /// <summary>A form POST (OAuth token endpoints); returns the JSON answer, also for errors (they carry "error").</summary>
    public static async Task<(HttpStatusCode Status, JsonNode Body)> PostFormAsync(string url, IReadOnlyDictionary<string, string> form, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await Client.PostAsync(url, new FormUrlEncodedContent(form), cancellationToken);
            var text = await response.Content.ReadAsStringAsync(cancellationToken);
            JsonNode body;
            try
            {
                body = JsonNode.Parse(text) ?? new JsonObject();
            }
            catch (System.Text.Json.JsonException)
            {
                body = new JsonObject { ["error"] = "invalid_response", ["error_description"] = text.Length > 200 ? text[..200] : text };
            }

            return (response.StatusCode, body);
        }
        catch (HttpRequestException exception)
        {
            throw new ProviderException(T("Der Anmeldedienst ist nicht erreichbar.", "The sign-in service is not reachable."), inner: exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ProviderException(T("Der Anmeldedienst antwortet nicht (Zeitüberschreitung).", "The sign-in service is not answering (timeout)."), inner: exception);
        }
    }

    private static ProviderException Failure(HttpStatusCode status, string body)
    {
        var detail = ErrorDetail(body);
        return status switch
        {
            HttpStatusCode.Unauthorized => new ProviderException(T("Die Anmeldung ist abgelaufen – bitte neu anmelden.", "The sign-in has expired – please sign in again."), isSignInExpired: true),
            HttpStatusCode.Forbidden => new ProviderException(T("Keine Berechtigung für diesen Kalender.", "No permission for this calendar.") + detail),
            HttpStatusCode.NotFound => new ProviderException(T("Der Termin oder Kalender wurde nicht gefunden (inzwischen gelöscht?).", "The event or calendar was not found (deleted in the meantime?).") + detail),
            HttpStatusCode.TooManyRequests => new ProviderException(T("Der Kalenderdienst bittet um eine Pause – der nächste Abgleich versucht es wieder.", "The calendar service asks for a pause – the next sync tries again.")),
            >= HttpStatusCode.InternalServerError => new ProviderException(F("Der Kalenderdienst hat einen Fehler ({0}).", "The calendar service has an error ({0}).", (int)status) + detail),
            _ => new ProviderException(F("Der Kalenderdienst lehnt die Anfrage ab ({0}).", "The calendar service rejects the request ({0}).", (int)status) + detail),
        };
    }

    /// <summary>The message of a Graph / Google error body, if there is one.</summary>
    private static string ErrorDetail(string body)
    {
        try
        {
            var message = JsonNode.Parse(body)?["error"]?["message"]?.GetValue<string>();
            return string.IsNullOrWhiteSpace(message) ? "" : $" ({message})";
        }
        catch (Exception exception) when (exception is System.Text.Json.JsonException or InvalidOperationException)
        {
            return "";
        }
    }
}
