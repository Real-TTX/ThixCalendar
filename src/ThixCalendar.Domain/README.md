# ThixCalendar.Domain

The domain of [ThixCalendar](https://github.com/Real-TTX/ThixCalendar), once for the desktop app and MatCloud's module Calendar:

- `ThixCalendar.Domain.Models` – `CalendarAccount`, `CalendarInfo`, `CalendarEvent`, `EventQuery`, the kinds and states, `CalendarColors`
- `ThixCalendar.Domain.Providers` – `GraphProvider` (Microsoft 365), `GoogleProvider`, `IcsProvider`, `OAuthClient` (sign-in, refresh, the profiles),
  `ProviderHttp` (the one HTTP client, `UserAgent`), `ProviderLog` (`Sink`), `MeetingLinks`, `ProviderException`
- `ThixCalendar.Domain.Languages` (2.1.0) – the language of the messages a person reads (`ProviderException`, the page after a sign-in): German by default,
  English after `Languages.Current = "en"` (ThixCalendar sets it at its start; a host that does not keeps the German texts)

JSON only through `JsonNode` (no reflection, trimmable). ThixCalendar takes it as a project, MatCloud as the NuGet package from GitHub Packages.
The rules: MatDesign `docs/DOMAIN-PACKAGES.md`.
