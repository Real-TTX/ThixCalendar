using System.Reflection;
using System.Text.Json;
using Contract = MatCloud.Contract;
using Items = ThixCalendar.Domain.Cloud;

namespace ThixCalendar.Module.Tests;

/// <summary>
/// The records of ThixCalendar.Domain.Cloud (the one definition the web side uses) are the very JSON of MatCloud's contract the desktop app speaks
/// (its copy, ThixCalendar.Core/MatCloud): the same collections, keys, constants and records, field by field, written with ThixCalendar.Web's
/// CalendarJson. If MatCloud's contract changes the calendar's records, this fails until the domain follows.
/// </summary>
public sealed class FormatTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 12, 9, 30, 0, TimeSpan.Zero);

    public static TheoryData<object> Samples() =>
    [
        new Items.CalendarSettingsItem { DefaultSyncMode = Items.CalendarSyncMode.Cloud, SyncIntervalMinutes = 30 },
        new Items.CalendarAccountItem(Items.CalendarAccountKind.Google, "Privat", "anna@gmail.com", "", true, Items.CalendarSyncMode.Computers),
        new Items.CalendarAccountItem(Items.CalendarAccountKind.Ics, "Feiertage", "", "https://example.org/a.ics", false),
        new Items.CalendarCalendarItem("CAL1", "Kalender", "#2F6FED", true, false, 15, 3),
        new Items.CalendarEventItem("acc1/abc", "Review", At, At.AddHours(1), false, "Raum 2", "Notizen", "https://teams.example/x", 10, Items.CalendarEventStatus.Tentative),
        new Items.CalendarCloudAccount(Items.CalendarAccountKind.Microsoft, "anna@firma.de", Items.CalendarCloudState.Failing, At, "Zeitüberschreitung"),
        new Items.CalendarCloudCalendar("acc1", "CAL1", "Kalender", "#2F6FED", true, true, null),
        new Items.CalendarCloudEvent
        {
            Calendar = "acc1/abc", RemoteId = "E1", Title = "Team", Start = At, End = At.AddHours(1), IsAllDay = false, Location = "Online", Description = "x",
            MeetingUrl = "https://meet.example/y", WebLink = "https://outlook.example/z", Organizer = "ben@firma.de", ReminderMinutes = 15,
            Status = Items.CalendarEventStatus.Cancelled, Response = Items.CalendarResponse.Declined, IsRecurring = true,
        },
        new Items.CalendarHandover("acc1", Items.CalendarAccountKind.Microsoft, "anna@firma.de", "refresh", ""),
        new Items.CalendarAccountRequest("acc1"),
        new Items.CalendarEventChange("acc1/abc/def", new Items.CalendarCloudEvent { Title = "x", Start = At, End = At }, Delete: true),
        new Items.CalendarEventChangeResult("acc1/abc/def", null),
    ];

    [Theory]
    [MemberData(nameof(Samples))]
    public void A_record_reads_and_writes_as_the_contract_of_the_desktop_app(object sample)
    {
        var contractType = typeof(Contract.Calendar.CalendarContract).Assembly.GetType("MatCloud.Contract.Calendar." + sample.GetType().Name)
                           ?? throw new InvalidOperationException($"MatCloud's contract has no {sample.GetType().Name}.");
        var json = JsonSerializer.Serialize(sample, sample.GetType(), ThixCalendar.Web.Items.CalendarJson.Options);

        var asContract = JsonSerializer.Deserialize(json, contractType, Contract.CloudContract.Json);
        var back = JsonSerializer.Serialize(asContract, contractType, Contract.CloudContract.Json);

        Assert.Equal(json, back);
        Assert.Equal(Names(contractType), Names(sample.GetType()));
    }

    [Fact]
    public void The_collections_keys_and_registrations_are_the_contracts()
    {
        Assert.Equal(Constants(typeof(Contract.Calendar.CalendarContract)), Constants(typeof(Items.CalendarCollections)));
        Assert.Equal(Contract.Calendar.CalendarContract.CalendarKey("acc1", "CAL1"), Items.CalendarCollections.CalendarKey("acc1", "CAL1"));
        Assert.Equal(Contract.Calendar.CalendarContract.EventKey("acc1/x", "E1"), Items.CalendarCollections.EventKey("acc1/x", "E1"));
        foreach (var name in new[] { "CalendarSyncMode", "CalendarAccountKind", "CalendarEventStatus", "CalendarResponse", "CalendarCloudState" })
        {
            var contract = typeof(Contract.Calendar.CalendarContract).Assembly.GetType("MatCloud.Contract.Calendar." + name)!;
            var web = typeof(Items.CalendarCollections).Assembly.GetType("ThixCalendar.Domain.Cloud." + name)!;
            Assert.Equal(Enum.GetNames(contract).Zip(Enum.GetValuesAsUnderlyingType(contract).Cast<object>()).Select(p => $"{p.First}={p.Second}"),
                Enum.GetNames(web).Zip(Enum.GetValuesAsUnderlyingType(web).Cast<object>()).Select(p => $"{p.First}={p.Second}"));
        }
    }

    private static IEnumerable<string> Names(Type type) =>
        type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.Name != "EqualityContract").Select(p => $"{p.Name}:{p.PropertyType.Name}").Order();

    /// <summary>The string and number constants (the device API's addresses and the guest apps are MatCloud's protocol: the adapter's).</summary>
    private static IEnumerable<string> Constants(Type type) =>
        type.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral && !f.Name.StartsWith("Connections", StringComparison.Ordinal) &&
                                                                              f.Name is not ("Disconnect" or "SyncNow" or "EventChange"))
            .Select(f => $"{f.Name}={f.GetRawConstantValue()}").Order();
}
