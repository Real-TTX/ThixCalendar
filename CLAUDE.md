# CLAUDE.md

Guidance for working in this repository. Keep it in sync with the code: update it whenever architecture, interfaces or conventions change.

## What ThixCalendar is

A calendar for **Windows, macOS and Linux** (desktop app, tray / menu bar) that brings **Microsoft 365 / Outlook.com** (Graph),
**Google Calendar**, subscribed **ICS** addresses and calendars **on this computer** together – private and business in
one window. **The focus is the reminders** (owner's requirement: "Aktuell bekomme ich oft Termine nicht mit"): they stay
until answered, come again at the start (large, centred), play a sound (repeated), catch up after sleep, and join online
meetings with one click. UI in **German and English** (MatDesign docs/LANGUAGES.md): the system decides, the setting Sprache/Language
(Einstellungen › Allgemein) overrides it at the next start; code, comments and identifiers English. The mockup of the main window is
`docs/mockups/hauptfenster.png`; the sister project ThixClip (`../ThixClip`) is the reference for structure and look.
**MatCloud** (the cloud of all Thix apps, `../MatCloud`, app id `calendar`, the general sync) keeps the accounts, the own
calendars with their events, the reminder settings and the answers to reminders the same on every computer, and – per account,
the user's choice (**sync mode** "Auf den Computern" | "Über MatCloud", default for new accounts in Einstellungen › Cloud, it travels)
– it keeps Microsoft / Google / ICS accounts in step itself on the server (MatCloud's module Calendar, also a web app at
`/Calendar` – its code lives in THIS repository: `ThixCalendar.Web` + `ThixCalendar.CloudModule`, below): then the computers need
no sign-in, get the events from MatCloud and change them through it; **MatLauncher**
(`../ThixLauncher`, its catalog `AppCatalog`) installs ThixCalendar and hands over its MatCloud sign-in.
The sign-in at MatCloud starts with `https://matcloud.info` (`CloudService.DefaultServerUrl`) while no cloud was used yet; the address used before stays, also after signing out.

Stack: **.NET 10**, C#. **Avalonia 11.3** with **MatDesktop 0.6.8** (the desktop toolkit of MatDesign: Fluent in the colours of
the tokens, title bar, menu, tray, setup window), SQLite (Microsoft.Data.Sqlite), Ical.Net (ICS + recurrences), SkiaSharp
(tray badge). The desktop app follows MatDesign's rules DESK, TRAY and SETUP (MatDesign docs/DESKTOP.md).

## Build / run / test

- `dotnet build ThixCalendar.slnx` – expected: 0 warnings, 0 errors.
- **The domain is the package ThixCalendar.Domain** (`src/ThixCalendar.Domain`: the models of calendars and the providers; MatDesign
  `docs/DOMAIN-PACKAGES.md`). This repository takes it as a project; MatCloud's module Calendar (it syncs on the server with the same code) takes it
  as the NuGet package from GitHub Packages. A change there needs a new `<Version>` in `ThixCalendar.Domain.csproj`: `.github/workflows/domain.yml`
  publishes it on dev/main and tags `ThixCalendar.Domain/v<version>` (a change without one fails); then raise `ThixCalendarDomainVersion` in MatCloud.
  The package is trimmable (no reflection: JSON only through JsonNode). `Infrastructure/DomainHooks.cs` sets its user agent and log sink.
  `dotnet test tests/ThixCalendar.Domain.Tests`: Graph / Google / ICS read and written (`Events`, `Ics` are linked into ThixCalendar.Tests too).
- **The MatCloud module is built here** (MatDesign `docs/PRODUCT-MODULES.md`: the product delivers its MatCloud module). `src/ThixCalendar.Web`
  (Razor class library, layer "product": pages `/Calendar`, business layer, `CalendarWorker`, the Google / Microsoft / ICS connections, its own
  `CalendarDb` in schema `calendar` with its own migrations – the first one takes over MatCloud's old table `"CalendarConnection"` with its rows) knows
  nothing of MatCloud but its DATA contract (`src/ThixCalendar.Contract`, the one copy, compiled against with PrivateAssets, the host brings its own
  MatCloud.Contract.dll): who acts, the items of the sync, the layout and the public address come through its seam `Hosting/ICalendarHost` and
  `Hosting/ICalendarItemStore`. `src/ThixCalendar.CloudModule` (layer "adapter") implements MatCloud's contract `MatCloud.Modules` (`ICloudModule`) on
  that seam, gives the library MatCloud's guarded group for the device API `/api/v1/calendar/...` (`CalendarEndpoints.MapDevice`) and references nothing of MatCloud but the contract (the package
  `MatCloud.Modules`, `MatCloudModulesVersion` in `module.props`, from GitHub Packages: `nuget.config`, NUGET_AUTH_TOKEN). Both are packed under ONE version (`module.props`); `.github/workflows/module.yml` tests them (PostgreSQL
  service), publishes a new version from dev/main and tags `ThixCalendar.Module/v<version>`; MatCloud takes them by `ThixCalendarModuleVersion`.
  `dotnet test tests/ThixCalendar.Module.Tests` – business layer against `FakeItemStore` (the host's sync in memory) and a real PostgreSQL
  (`THIXCALENDAR_TEST_DB`, a connection string that may create databases; a throwaway container on ve-docker-2, never Docker Desktop here; without it
  those tests are skipped), the take-over migration, every page drawn in a bare host (`PageTests`), the adapter's translation and the layer rules (`RuleTests`). The pages are drawn with MatUi's Razor helpers (package `MatUi`,
  `MatUiVersion` in `module.props`: `<mat-field>`, `<mat-buttons>`, `_MatToolbar`, `_MatPager`, `_MatEmpty`, `_MatFormSummary`, `UiHtml`, `UiDates`,
  `UiPageModel`) plus their own `tcal-` classes (`wwwroot/css/calendar.css`, put into the head by the host: `ICloudModule.Stylesheets`), never the
  host's. The records of the items are the contract copy's (`MatCloud.Contract.Calendar`), never a second definition.
- `dotnet test tests/ThixCalendar.Tests` – reminder rules (pure `ReminderService.ComputeDue` with explicit times, and
  through the database), events / accounts / settings with validation and policies, Graph / Google / ICS parsing, sync
  against fake providers (`FakeHttp` replaces the network via `ProviderHttp.HandlerForTests`, `AccountService.SignInForTests`
  replaces the browser), the real OAuth loopback, event layout, time input, and the **UI rendered headless** (`UiTests`;
  with `THIXCALENDAR_SCREENSHOTS=<folder>` screenshots of every page and the reminder window in light and dark – look at
  them; `LanguageTests` adds the English ones). `InstallTests`: install / update / uninstall with the install options, the window after an update, and the command line (program, registry
  and autostart redirected). `CloudTests`: sign-in (browser, password, MatLauncher's hand-over) and two computers (two data
  folders) meeting in `FakeCloud` (MatCloud's general sync in memory). `CopyTests` hold the copies of MatDesktop and of the MatCloud contract.
  Tests never touch real data, Keychain, registry values or LaunchAgents (`TestData`), and never play a sound.
- **UI tests** (`[AvaloniaFact]`) run on the UI thread, so the app goes on only when the test lets it: through `Settle`, `WaitUntil` and `RunFor` of
  `UiLoop` (`using static ThixCalendar.Tests.UiLoop;`), never through a pump of their own. `Dispatcher.RunJobs` looks at the timers only after a job
  it ran: in a window at rest no `DispatcherTimer` fired. `TestData` begins and ends every test: it waits until the app of the UI test before is gone,
  and closes the windows a test left (`UiTestApp`; `UiTestAppTests` holds both). Every step that runs tests has `timeout-minutes` and
  `--blame-hang-timeout` (`WorkflowTests`): a test that hangs is named and ends the job.
- **Texts: German and English.** Every text a person reads is a pair, German first: `T("Speichern", "Save")` / `F("{0} Termine", "{0} events", n)` in
  `src/ThixCalendar` (global static using of `MatDesktop.MatLanguage`; `MatLanguage.T` in a generic class with a type parameter `T`), the same in
  `src/ThixCalendar.Core` (`CoreLanguage`) and in the domain package (`ThixCalendar.Domain.Languages`, internal `T`/`F`: German unless the program sets
  `Languages.Current` – MatCloud's module does not, so it keeps its German messages), `{mat:T Speichern, Save}` in AXAML. `App.ApplyLanguage` (in
  `App.Initialize`, from `AppSettings.Language`, which stays on this computer and never travels; `App.LanguageForTests` first) sets the cultures of the process and
  `Languages.Current`; `Program.Main` starts with `MatRestart.WaitForPrevious`. **Dates follow the culture** through `Ui`: `Ui.Time`, `Weekday`, `DayHeader`,
  `DayMonth`, `DayMonthYear`, `MonthYear`, `LongDate`, `DateRange`, `HourLabel` ("7 AM" with a 12-hour clock), `WeekLabel` ("KW 51" / "Week 51"); `Ui.Week` is
  ISO 8601 where the week starts on Monday with four days (Germany) and the culture's rule elsewhere, `Ui.StartOfWeek` / `FirstDayOfWeek` start the week and the month
  grid on the culture's day (Sunday in the US), `StartOfWorkWeek` is always a Monday; German output stays exactly as it was. The time field reads and writes 24-hour
  times in both languages. Data stays as it is: event titles, locations, notes, calendar and account names, ICS content, the sample data, the MatCloud items, logs and
  problem reports. Never change the German text of a pair without the tests (they read German: `GermanTexts` pins texts and de-DE formats;
  `THIXCALENDAR_TEST_SYSTEM_CULTURE=en-US` plays an English CI runner – run the tests once with it before a push); `LanguageTests` opens every view, tab, editor
  and the reminder window in English and fails for a German word (with `THIXCALENDAR_SCREENSHOTS` it keeps the English pictures `en-*.png`); the self test runs in German.
- Run with sample data: `THIXCALENDAR_DATA_DIR=<folder> THIXCALENDAR_SAMPLE_DATA=1 dotnet run --project src/ThixCalendar`
  (own instance, never meets the installed one; `SampleData` only fills an empty database in an override folder).
- The Windows publish (win-x64) is a **trimmed** single file (`TrimMode=partial`, Ical.Net rooted whole; about 40 MB).
  No `dynamic`, no built-in COM: COM goes through `[GeneratedComInterface]` (`Platform/Windows/ShellLink`).
  `ThixCalendar.exe --self-test <report>` checks the published program (JSON, SQLite, Ical.Net, provider JSON, token store,
  SkiaSharp, sound, COM, every window) in a temporary data folder; CI runs it after every Windows publish.
- `scripts/package-macos.sh` builds `ThixCalendar.app` (Info.plist, icns, ad-hoc signature), the update zip and the dmg.
- **Linux** (x86-64): `scripts/package-linux.sh` builds `ThixCalendar-linux-x64.tar.gz` with its `install.sh` (no root,
  `~/.local/opt/ThixCalendar`; the app's own values in `scripts/linux-app.conf`), `scripts/smoke-linux.sh` installs and starts it
  on an empty desktop in the CI job `linux`. The three scripts and `LinuxApp.cs` are COPIES from MatLauncher (`tools/linux`;
  package, places and limits: its docs/LINUX.md): never edit them here, change them there and run `node tools/linux/copy.mjs
  ../ThixCalendar`.
- Icons: `cd tools && npm install && node render-icons.js` renders `branding/*.svg` (Playwright's headless shell) into
  `branding/png` and `src/ThixCalendar/Assets`. The line icons of the app are MatDesktop's (every symbol of MatDesign's sprite,
  `<mat:MatIcon Icon="calendar"/>`). The few the sprite lacks (window, video, map-pin, bell-ring, bell-off, snooze,
  calendar-plus, today, rss) are drawn by `node tools/avalonia-icons.js` into `src/ThixCalendar/Themes/Icons.axaml` with keys
  `MatIcon.<name>`, so MatIcon finds them like its own (never edit that file by hand; better: add them to MatDesign's sprite).
- **MatDesktop** (`src/ThixCalendar/MatDesktop/`) is a COPY from MatDesign (branch `feature/desktop-and-services`,
  `src/MatDesktop`): never edit it here. Change it in MatDesign and copy again with
  `node tools/matdesktop-copy.js <path>/ThixCalendar/src/ThixCalendar` (there); `CopyTests` holds the files to `matdesktop.version`.
- **The MatCloud contract** (`src/ThixCalendar.Contract/MatCloud/`, project ThixCalendar.Contract, assembly and namespace `MatCloud.Contract`,
  AssemblyVersion 0.0.0.0) is a COPY, the one of this repository for the desktop app (ThixCalendar.Core) and the web side (ThixCalendar.Web): change
  it in MatCloud and copy again with `node ../MatCloud/tools/contract-copy.js src/ThixCalendar.Contract`. Run MatCloud locally with
  `../MatCloud/scripts/redeploy.ps1` (http://localhost:4950).

## Map

```
src/ThixCalendar.Domain (the domain package, no UI, no store) models and providers
  Models/               CalendarAccount (Kind Local/Microsoft/Google/Ics, State), CalendarInfo, CalendarEvent (absolute
                        Start/End; all-day = dates at midnight UTC, StartLocal/EndLocal; OccurrenceKey), EventItem,
                        EventQuery, CalendarColors
  Providers/            ICalendarProvider; GraphProvider (calendarView expanded, Prefer: local time zone + text body, PATCH
                        only changed fields), GoogleProvider (singleEvents, popup reminders, attendee answer), IcsProvider
                        (Ical.Net, read-only), OAuthClient (PKCE, loopback TcpListener on IPv4+IPv6, token refresh),
                        ProviderHttp (one HttpClient, JsonNode only, ProviderException, UserAgent), ProviderLog (Sink), MeetingLinks (Teams/Meet/Zoom/Webex)
src/ThixCalendar.Core   (no UI) business layer (static classes), infrastructure, native bits
  Models/               AppSettings (reminders, sync, app registrations, updates, MinimizeToTray = "Anwendung ins Tray
                        minimieren" (default on, stays on this computer), CloudSettings, the main window WindowX / WindowY /
                        WindowWidth / WindowHeight / WindowMode – MatDesktop's MatWindowPlacement, only SettingsService.Remember writes it),
                        BusinessException; an account has a SyncId, an own calendar and its events a key of their own (RemoteId)
  Business/             CalendarService (queries, save/delete – provider first, then the store; validation and permission:
                        read-only calendars, signed-out accounts, policies), AccountService (local / ICS / Microsoft / Google,
                        sign-in, access tokens in memory with refresh + rotation, MarkSignedOut), SyncService (loop every N
                        minutes + Kick, window −14 … +120 days, calendar reconcile, EnsureRangeAsync per month on demand),
                        ReminderService (ComputeDue: stages Before / Start / AllDay, answers per occurrence, missed window,
                        snooze, pause; Check/Dismiss/Snooze/Upcoming), SettingsService, AccessPolicy (LockConfiguration,
                        DisableOnlineAccounts, DisableUpdates), AutostartService (HKCU Run / LaunchAgent), RunningSign (Windows,
                        macOS: a named mutex that says ThixCalendar runs, ThixMail then shows no reminders; its name is agreed
                        with ThixOffice's MailReminders, which looks for the program itself on Linux), InstallService
                        (Windows self-installing exe), InstallerOptions (SETUP-08 of MatDesign: installer.json – embedded,
                        and as "installer" in the update manifest – says what the setup offers: desktop shortcut, autostart,
                        automatic updates, "Anwendung ins Tray minimieren" (minimizeToTray, on), file types (none: ThixCalendar opens no
                        files); the command line --quiet / --update / --configure [--desktop-shortcut=yes|no --autostart=yes|no
                        --automatic-updates=yes|no --minimize-to-tray=yes|no --file-types=…|none|default] [--start], a bare --autostart stays the start at sign-in, a wrong value =
                        exit code 2; Current/Apply; file types: Platform/Windows/FileAssociations in HKCU\Software\Classes,
                        Platform/Mac/MacFileAssociations with Launch Services), UpdateService + MacAppBundle (OTA from GitHub
                        releases; the restart says "--tray", a marker "show-window-after-update" in the update folder
                        brings the window back after an update asked for in the window or with the window open), SampleData,
                        CloudService (MatCloud: sign-in in the browser / with a password / MatLauncher's hand-over, the loop
                        pull -> push -> long poll, 401 signs out, 403 waits), CloudItems (what travels: settings, accounts
                        WITHOUT sign-ins, calendars – for online ones only what the user chose –, the events of the own
                        calendars, the answers to reminders; index cloud-sync.json; items that cannot be applied yet are parked;
                        the collections only MatCloud writes – cloud-accounts, cloud-calendars, cloud-events – come down for the
                        accounts MatCloud keeps and never go up), CloudCalendarProvider (the "provider" of such an account:
                        changes go through MatCloud, POST /api/v1/calendar/events), AccountService.SetSyncModeAsync (hand the
                        sign-in to MatCloud and forget it here / let it go back to the computers)
  Infrastructure/       CalendarStore (SQLite calendar.db: Account, Calendar, CalendarEvent, ReminderState; ReplaceEvents keeps
                        row ids of known remote keys), SettingsStore (settings.json), TokenStore (DPAPI / Keychain), AppPaths,
                        AppInfo (version, channel, built-in client ids), Log, ProblemReports (crash / hang reports), DomainHooks (the
                        package's user agent and log sink)
  Platform/             Chime (own two-note WAV via winmm on Windows, afplay "Glass" on macOS), WindowActivation, Windows/ShellLink,
                        Windows/FileAssociations, Mac/MacFileAssociations (install options)
src/ThixCalendar        (Avalonia app)
  Program / App         start-up: ProblemReports first, self test, Windows setup mode, single instance (MatSingleInstance), tray (its
                        icon only with "Anwendung ins Tray minimieren" on; off, "--autostart" / "--tray" show the window as well and
                        MainWindow.ExitRequested ends the app; macOS: ShowInDock = not the option),
                        sync, MatCloud (+ MatLauncher's sign-in), reminders; Initialize installs MatDesktop's theme with
                        ThixCalendar's accent (#AE410C, text #CD4D0B; the icon's #EA580C), then Themes/Icons.axaml and Themes/Theme.axaml; ApplyTheme =
                        MatTheme.SetAppearance; ToggleReminderPauseAsync, ExitApplication. The menu of the program on macOS
                        is MatDesktop's (`DisableDefaultApplicationMenuItems = true` in Program's MacOSPlatformOptions – not
                        `UseMatAppMenu()`, which those options would undo –, `MatAppMenu.Install` in Initialize): "Über ThixCalendar"
                        opens the main window on About, "Einstellungen …" (⌘,) on the settings, "ThixCalendar beenden" (⌘Q)
                        ends it like the tray's "Beenden"
  TrayBehavior          "Anwendung ins Tray minimieren" (AppSettings.MinimizeToTray): Title / Description (the words of Einstellungen,
                        the setup and MatLauncher), ApplyTrayIcon (the tray icon shown or hidden – the TrayIcon object stays for
                        the notifications), ApplyDock (macOS: NSApplication's activation policy – in the Dock only while the window
                        is shown, always with the option off)
  MatDesktop/           COPY of MatDesign's desktop toolkit (never edited here): MatTheme, MatWindow, MatTitleBar, MatNav,
                        MatIcon, MatSettingRow/MatFormField, MatTray/MatTrayMenu, MatNotification, MatSetupWindow, MatVersion …
  MainWindow            a MatWindow like ThixClip that starts where it was (MatWindow.RestorePlacement: off the screens connected now
                        centred in its default size, maximised or full screen again on the screen where it was – else the primary one – with
                        normal bounds that fit; PlacementChanged → SettingsService.Remember): MatTitleBar (logo and word mark, search over all events → "Termine",
                        "Neuer Termin", caption buttons on Windows / traffic lights on macOS), MatNav (Kalender, Termine,
                        Konten, Einstellungen; at its foot "Meine Kalender" with coloured switches, MiniMonth – only where it
                        does not push the calendars out (FitMenuFoot) –, the state of the reminders and of MatCloud; version =
                        about, fold with Ctrl/Cmd+B), the page beside it; a back stack for the editors; keyboard (OnPreviewKeyDown);
                        the X, Alt+F4 and Cmd+W go through CloseToTrayOrExit (option on: hidden into the tray, out of the Dock;
                        off: ExitRequested – App ends ThixCalendar like "Beenden")
  Pages/                CalendarPage (the grid gets the room – owner's requirement: ONE slim toolbar with ‹ Heute ›,
                        period + KW, segments Tag | Arbeitswoche | Woche | Monat, sync, filter with accounts and
                        calendars; no big title, no chips row), EventsPage (CRUD list: the header search,
                        toolbar calendar / period / sort, list, Pager, actions), EventEditorPage (tabs Termin | Notizen | Erinnerung),
                        AccountsPage (CRUD list), AccountEditorPage (tabs Allgemein | Kalender), SettingsPage (tabs Allgemein – with
                        "Anwendung ins Tray minimieren" after the autostart –,
                        Erinnerungen | Synchronisierung | Cloud | Updates | Erweitert – own app registrations folded there for
                        admins; Cloud in SettingsPage.Cloud.cs: like ThixClip, in the browser first, user name and password
                        second), AboutPage
  Controls/             ONE code base per control: TimeGridView (+ DayColumnPanel, EventLayout lanes), MonthView, MiniMonth,
                        EventVisuals (block, chip, tool tip), Pager, TimeField, ColorSwatches, AccountMark, ActionBar,
                        FormErrors (controls:FormErrors.Field on a MatFormField = BusinessException.Field), InfoBar, IconLabel
                        (a sprite icon by name and a text)
  Reminders/            ReminderCoordinator (10 s check off the UI thread, sound + repeat, test reminder, answers),
                        ReminderWindow (topmost, never activated, corner; centred with "Beginnt jetzt" at the start)
  Tray/                 TrayIcon (shown only with "Anwendung ins Tray minimieren" on; badge: red = reminders waiting, amber =
                        paused; next events; pause; sync; quit), TrayIconImages, NotificationToast
  Setup/                SetupWindow (Windows install / update / uninstall assistant; its options follow installer.json, the tray
                        option after the autostart)
  Dialogs/              ConfirmDialog, SignInDialog (waits for the browser sign-in), PauseDialog, ProblemReportDialog
src/ThixCalendar.Contract  MatCloud/: COPY of MatCloud's contract (never edited here): CloudContract, CloudApps, Devices, Handoff, Sync, Calendar/
                        (the calendar's records), Clip/, MatCloudClient – assembly MatCloud.Contract, for ThixCalendar.Core and ThixCalendar.Web
src/ThixCalendar.Web    (Razor class library, MatCloud module "product" – of MatCloud only its data contract)
  Hosting/              the seam: CalendarActor (Browser / OwnDevice / GuestDevice / Server), ICalendarHost, ICalendarItemStore, Outcome,
                        CalendarWebOptions (connection, Data Protection purpose, Google secrets, worker on/off)
  Data/                 CalendarDb (schema calendar: CalendarConnection, Setting), Migrations/ (TakeOverFromMatCloud)
  Business/             CalendarStore (db + items), CalendarItems, CalendarCloudSync, CalendarConnections, CalendarEvents, CalendarPages,
                        CalendarAdmin, CalendarKeys, CalendarWorker, GermanDates
  Api/                  CalendarEndpoints.MapDevice (the device API on the host's guarded group), MapLive (/live/calendar: long poll, the Microsoft code)
  Pages/                Calendar/* (Index, Events, Event, Accounts, Connect, Google, Settings), Shared/_Calendar*
  Ui/                   CalendarPageModel (on MatUi's UiPageModel)
  CalendarWeb.cs        AddThixCalendarWeb, MigrateAsync, DeletePersonAsync, Home, Stylesheet, MenuPartial
src/ThixCalendar.CloudModule (the adapter on MatCloud.Modules) CalendarModule, CloudCalendarHost, CloudItemStore, CloudActors
tests/ThixCalendar.Module.Tests
tests/ThixCalendar.Tests
```

## Conventions

- **Microsoft C# coding conventions**, file-scoped namespaces, `_camelCase` fields, human-readable names, early returns.
- **Business layer = static classes.** UI never touches `CalendarStore`, `SettingsStore`, files, registry or HTTP; pages
  never query. Validation **and permission checks** (AccessPolicy, read-only calendars, account state) live in the
  business layer. Errors are `BusinessException(message, field)`; the UI shows them at the `MatFormField` whose
  `controls:FormErrors.Field` is that `Field`.
  Provider failures (`ProviderException`) are turned into `BusinessException` at the service boundary.
- **Relational rules** (SQLite): PascalCase tables/columns, key `Id` (64 bit), `CreateDate`, `CreateUserId`, `UpdateDate`,
  `UpdateUserId`, `UpdateState` (1 created, 2 updated). Rows are deleted for real (the providers are the truth).
- **MatCloud rules** (CloudItems): the general sync, last writer wins by `UpdatedAt`, a delete leaves a tombstone. Sign-ins at
  Microsoft and Google never travel between computers (an account "Auf den Computern" from another computer arrives as
  "Anmeldung nötig"); only the hand-over to MatCloud (sync mode Cloud, PUT /api/v1/calendar/connections) gives one away – and only
  one of ThixCalendar's own registration (MatCloud refreshes it with the same client id); this computer forgets it then. An
  account MatCloud keeps is never synced here (SyncService skips it) and its events are MatCloud's (cloud-events); the calendars of
  Microsoft, Google and ICS stay theirs (only shown / reminders / an own colour travel); an answer to a reminder travels by its
  occurrence as every computer names it (calendar key : event key : start). What cannot be applied yet is parked, never deleted.
- **Providers are the truth**: a change goes to Microsoft / Google first; only what they accepted is stored. Graph gets only
  the changed fields (formatted notes are never overwritten unless the notes changed). Never log event contents, passwords
  or tokens.
- **Reminders must not be missed**: never auto-close a reminder, never steal the keyboard (`ShowActivated = false`), keep
  answers per occurrence (`OccurrenceKey`), keep the rules in `ReminderService.ComputeDue` (pure, tested). That is why
  "Anwendung ins Tray minimieren" is on by default (installer.json, `AppSettings.MinimizeToTray`): closing the window only hides
  it; with the option off closing ends ThixCalendar – and its reminders – like "Beenden".
- **UI rules:** toolbar above lists (search, filter, sort), paging below the list, actions below, left-aligned, positive to
  negative, delete with a gap; buttons in one row (Speichern, …, Zurück … gap … Löschen); icons where they help; tabs for
  areas of one item; hide what does not apply (times for all-day events, URL only for ICS); cards keep their distance;
  the about page opens from the version bottom left. **Colours only from MatDesktop's theme** (DESK-02):
  `{DynamicResource Mat.Surface}`, `Mat.TextMuted`, `Mat.Accent` … in XAML, `control.Use(property, "Mat.TextMuted")` (or
  `Ui.Brush`) in code; named looks are MatDesktop's control themes (`MatButton.Primary`, `.Danger`, `.Link`, `MatText.PageTitle`,
  `MatCard`, `MatSearchBox` …); ThixCalendar's own few (Segment, RoundButton, PlainRow, SubtleCard) in `Themes/Theme.axaml`
  use only Mat.* tokens. The calendar colours are data: `Ui.SolidBrush` / `Ui.Tint`. Icon-only buttons get `AutomationProperties.Name`.
  Several instances of a control on one page must work (no static state in controls).
- **Avalonia:** ControlThemes cannot contain descendant selectors – put those styles on the page. `Panel.Render` is
  sealed (draw in a child, see `DayColumnPanel.HourLines`). Rows built in code must not set colours locally that a page
  style should change (`Border.row`).
- **Platforms:** one code base. Differences behind `OperatingSystem.IsWindows()/IsMacOS()`. macOS cannot be checked from
  the Windows machine: CI builds and tests it, the owner tries it on a Mac (menu bar, Keychain, sound, LaunchAgent).
- Edit text files with the editor tools or Node/`[IO.File]` with UTF-8: Windows PowerShell 5.1 `Get-Content`/`Set-Content`
  double-encode umlauts.

## Versioning, branches, CI

- `Directory.Build.props` holds major/minor. CI sets `Channel`, `BuildNumber` (GitHub run number of the workflow),
  `BuildDate`: release `0.1.42-20261115` (main), nightly `nightly-43-20261115` (dev), local `local-20261115` (everything else).
- Branches: `main` = release, `dev` = nightly. **Commits are authored by Matthias Schmoldt only – no co-author trailers, no
  other names, no "generated with" lines.**
- `.github/workflows/desktop.yml` (every branch): Windows (test, publish win-x64 single file = `ThixCalendarSetup.exe`, self
  test), macOS (test, publish osx-arm64 + osx-x64, `package-macos.sh` → dmg/zip), Linux (test, publish linux-x64, `package-linux.sh` → tar.gz, `smoke-linux.sh`), publish (manifest
  `thixcalendar-update.json` with `"installer"` = installer.json, rolling releases `release-channel` / `nightly-channel`,
  versioned release `v<version>` on main).
  The **Microsoft and Google client ids are built in** (`Directory.Build.props`; Entra multi-tenant + personal, Google desktop
  client; a public client id is no secret). Google's client secret comes ONLY from the repository secret
  `THIXCALENDAR_GOOGLE_CLIENT_SECRET` (GitHub push protection blocks it in git); without it Google counts as not set up
  (`AccountService.IsConfigured`). `THIXCALENDAR_MICROSOFT_CLIENT_ID` / `_GOOGLE_CLIENT_ID` override (MSBuild reads them from
  the environment); local builds read secrets.local.props (ignored by git, template secrets.local.props.example). **Users never enter client ids: they just sign in**
  (owner's requirement) – the registration is the publisher's one-time job (docs/APP-REGISTRIERUNG.md).
