using System.Text.Json;
using System.Text.Json.Serialization;

namespace ThixCalendar.Web.Items;

/// <summary>
/// The JSON of ThixCalendar's items in the cloud (the records of ThixCalendar.Domain.Cloud): camelCase, enums as text, nulls left out – as MatCloud's
/// contract (CloudContract.Json) and the desktop app write them.
/// </summary>
public static class CalendarJson
{
    public static readonly JsonSerializerOptions Options = Create();

    private static JsonSerializerOptions Create()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };
        options.Converters.Add(new JsonStringEnumConverter());
        options.MakeReadOnly(populateMissingResolver: true);
        return options;
    }
}
