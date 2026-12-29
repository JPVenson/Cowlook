# 11 - Client architecture

> cowlook | architecture | 2026-12-28 | status: draft v2, cut to the R1 deliveries; mail, compose and settings are built with fewer parts

### State of the implementation, 2026-12-28

Mail, calendar, to-do list and people run on the three layers of `14-layered-architecture.md`. The target below is larger: six client projects, a component
library, stores, a command registry. Whether that is still wanted is row 23 of `../plan/08-autonomous-decisions.md`. A line that begins with **Today** says how the build
differs from the section around it.

| Subject | Today |
|---|---|
| Projects | `Cowlook.Client` (pages, components, styles, resources) and `Cowlook.Client.Core` (services, repositories). No `Cowlook.Text`, `Cowlook.UI*` |
| Components | plain HTML in `Components/Common`, `Mail`, `Calendars`, `Todo`, `Contacts`, `Settings` and `Shell`; no library |
| State | one service for each subject instead of a store: `Session`, `Settings`, `Mail`, `Reading`, `Selection`, `Live`, `Compose`, `Outbox`, `Sender`, `Filter`, `Category`, `SearchHistory`, `Calendar`, `Invitation`, `Reminder`, `Task`, `FlaggedMail`, `Contact`. Each has properties and an event `Changed`. What needs no server is a class of functions beside them: `DayLayout`, `LaneLayout`, `EventEdit`, `RecurrenceText`, `TaskOrder`, `TaskEdit` |
| Scripts | `Editor`, `Menu`, `Popover`, `MessageFrame`, `MessageCard` (print, windows), `MessageList`, `RecipientField`, `CalendarSurface`, `EventForm`, `ContactList`, `Shell` and `MailPage` (the lines between the panes), each a file beside its component and called through `ScriptModule`. The application goes on if one fails |
| Styles | `app.css` with the tokens, `settings.css`, `calendar.css`, `tasks.css`, `contacts.css`; no SCSS |

This document specifies how the WebAssembly application is built: what each client project of D-54 holds, how the application starts, how state is kept and synchronised, and how commands, components, JavaScript modules, themes, localisation, error handling, performance, accessibility and tests are organised. It applies D-30 to D-37, D-41, D-42, D-44, D-63, D-73, D-80 and D-88, and the client side of D-18, D-20, D-24, D-28, D-45, D-49, D-58, D-59, D-74 and D-76.

Referenced, not repeated: the shape of the API (`05-unified-api.md`), sessions and sign-in (`03-authentication-and-sessions.md`), the rendering pipeline and browser policy (`10-security.md`), token values and shell regions (`../specs/ui-01-design-system.md`), and what each screen shows (`../specs/ui-02-mail.md` to `../specs/ui-05-calendar.md`).

What R1 contains is decided in `../plan/00-r1-core.md`. The calendar parts belong to R1.2, the rules pages to R1.1, everything else to R1.0, unless a sentence or table row says "after R1", R2 or R3. Values marked *Proposed* are not in the decision log. See G12 in the spike log for what was checked in browsers.

## 1. Requirements covered

| Requirement | Where in this document |
|---|---|
| REQ-ARCH-01 | 3, 4: the WebAssembly application, its projects and its start-up |
| REQ-ARCH-02 | 3.2 (of the shared projects the client references only `Cowlook.Contracts` and `Cowlook.Text`), 8.1 (no secret and no mail content in browser storage) |
| REQ-ARCH-03 | 5.2, 6.2: stores and commands see accounts and capability flags, never protocols |
| REQ-ARCH-04, REQ-IMP-05 | 5.6: refresh loop driven by the event stream |
| REQ-CONN-03 | 5.2: every store is keyed by account from R1 on |
| REQ-UI-01 | 7 (component layering), 10 (theme) |
| REQ-UI-02 | 5.4, 7.4: folder tree, message list, reading-pane frame |
| REQ-UI-03 | 5.1 (form view models), 7.4 (settings dialog) |
| REQ-UI-04, REQ-IMP-06 | 5.2 (settings store), 10.2, 10.3 |
| REQ-UI-05 | 10 |
| REQ-CAL-01, REQ-CAL-02, REQ-IMP-08 | 5.5, 7.4, 9.2 |
| REQ-ID-01, REQ-ID-02, REQ-IMP-01 | 7.4 (compose host, From field), 9.1 |
| REQ-IMP-02 | 5.5, 6 |
| REQ-IMP-03 | 4.4, 5.4 (search results are a windowed source) |
| REQ-IMP-04 | 7.4 (sandboxed frame), 8.1 |
| REQ-IMP-07 | 7.4 (recipient picker) |
| REQ-IMP-09 | 3.3 (the invitation card and its slot) |
| REQ-IMP-14 | 11 |
| REQ-IMP-15 | 6.4, 14 |
| REQ-IMP-16 | 7.5 (layout modes) |

## 2. Principles

1. **The server holds the truth.** The client holds a bounded, discardable projection of it. A reload is a cold start and is always safe. R1 has no offline store, no service worker and no mail content in browser storage (requirements section 6).
2. **Logic lives outside Razor.** Whatever can be a pure function or a store is in `Cowlook.Client.Core` and is tested on the server runtime (D-37).
3. **Bulk content bypasses WebAssembly memory.** Message bodies, attachments, images and editor content move between browser and server directly; .NET handles ids, URLs and small status records (D-31).
4. **High-frequency input stays in JavaScript.** .NET receives one call per finished gesture (D-35).
5. **One definition per shared concept.** Commands in the registry, icons in the catalogue, tokens in SCSS, client URLs in `AppLocation`, API routes in `Cowlook.Contracts`.
6. **Volatile third-party surfaces are wrapped**: component library parts that are known to change, the editor engine, the calendar surface, the event stream (D-32, D-34, D-35, D-37).
7. **The UI obeys capability flags** (D-14). A feature that an account cannot do is hidden; a feature that does not apply to the current selection is disabled.

## 3. Client projects and dependency rules

### 3.1 What lives where

| Project | Holds | May reference |
|---|---|---|
| `Cowlook.Contracts` | API data types, event contracts, route constants, capability flags, problem codes, JSON source-generation context (D-54) | base class library only |
| `Cowlook.Text` | text that client and server both need: the plain-language description of a recurrence and of a rule, with its resources (D-63) | base class library only |
| `Cowlook.Client.Core` | typed API clients; `IEventStream` and its server-sent-event implementation; stores, entity caches, windowed sources; sync coordinator; pending-write projection; command registry with definitions, predicates and shortcut tables; `AppLocation`; form view models; time and format services; `DensityMetrics` (10.3); calendar layout, grid-time and palette libraries (D-35); interfaces for everything the logic needs from the browser or the UI (`INavigator`, `IDialogHost`, `IToastService`, `IAnnouncer`, `IFocusService`, `IThemeController`, `IUploadService`, `ITabChannel`, `IBrowserStorage`, `IPageLifecycle`); RESX resources for text produced by logic (command labels, date-group labels, problem messages) | `Cowlook.Contracts`; `Cowlook.Text`; `Microsoft.Extensions.*` abstractions (dependency injection, logging, localisation); `System.Net.ServerSentEvents`; the form view-model helper (5.1) |
| `Cowlook.UI` | SCSS tokens and the global stylesheet; the icon catalogue; wrappers around library components; generic cowlook components (7.4); slot contracts (3.3); JavaScript modules and the interop facades that implement the `Cowlook.Client.Core` interfaces; the `StoreComponent` base class; the localiser for the component library's own strings | `Cowlook.Client.Core`, `Cowlook.Contracts`, Fluent UI Blazor and its icon package |
| `Cowlook.UI.Mail` | folder pane, message list, reading pane, compose host, search results | `Cowlook.UI`, `Cowlook.Client.Core`, `Cowlook.Contracts` |
| `Cowlook.UI.Calendar` | calendar module, scheduler surface, month navigator, calendar list, event peek and form; for slots: invitation card, agenda pane, reminder window | same |
| `Cowlook.UI.Settings` | settings dialog and all its pages | same |
| `Cowlook.Client` | `Program.cs` (the only place where services are registered), `Routes.razor`, one thin `@page` component per route, `AppShell`, start-up orchestration (`AppStartup`), selection of the editor engine and the calendar surface | all of the above |

### 3.2 Dependency rules

```mermaid
flowchart TD
  Client[Cowlook.Client] --> Mail[Cowlook.UI.Mail]
  Client --> Cal[Cowlook.UI.Calendar]
  Client --> Set[Cowlook.UI.Settings]
  Mail --> UI[Cowlook.UI]
  Cal --> UI
  Set --> UI
  UI --> Core[Cowlook.Client.Core]
  Core --> Contracts[Cowlook.Contracts]
  Core --> Text[Cowlook.Text]
  Server[Cowlook.Server] -. serves and hosts .-> Client
```

1. No client project references `Cowlook.Core`, `Cowlook.Persistence`, `Cowlook.Rendering` or a provider project (D-54, D-63). The browser therefore cannot contain protocol code or credentials (REQ-ARCH-02).
2. `Cowlook.Client.Core` references neither `Microsoft.AspNetCore.Components*` nor `Microsoft.JSInterop` nor the component library. What it needs from the browser is an interface it defines; section 8.2 names the implementations.
3. The three feature libraries do not reference each other. What one of them shows inside another goes through a slot (3.3).
4. Only `Cowlook.Client` contains `@page` routes and service registrations. One routing assembly avoids registering routable assemblies on both server and client (R14 section 3.1).
5. Components never call an API client. They read stores, dispatch commands and call action services. The typed API clients add the headers of D-88 to every call, reads included: `Cowlook-Client` with the build id and, after the bootstrap, `Cowlook-Principal`. A module that calls the API itself (8.2) receives both values from its facade.
6. Services are registered scoped and no code keeps static mutable state. In the browser that is one instance per tab; it also keeps the libraries hostable on the server runtime (15.3).
7. All client libraries are trimmable. Trim analysers, the `Virtualize` comparer analyser (BL0011) and the guarded-interop analyser (BL0016) are errors (R13 section 2.6). The client HTTP code uses the generated ApiJson context in Cowlook.Contracts. Keep the SDK reflection default for framework startup. Forcing JsonSerializerIsReflectionEnabledByDefault to false broke boot on Blazor 11.0.1 (G12).

Rules 1 to 5 are enforced by architecture tests that inspect assembly references and by the project files themselves.

### 3.3 Pieces used by more than one feature

| Piece | Used by | Lives in |
|---|---|---|
| Recipient picker and address chips | compose, event form, rule editor | `Cowlook.UI` |
| Compose editor and engine adapters | compose, signatures, automatic replies, event description | `Cowlook.UI` |
| Sandboxed frame | reading pane, event description, signature preview | `Cowlook.UI` |
| Invitation card in the reading pane (REQ-IMP-09, D-77) | mail | `Cowlook.UI.Calendar`, placed by the reading pane through a slot |
| Agenda pane beside mail (R1.2 should, D-77), reminder window (R1.2) | shell | `Cowlook.UI.Calendar`, placed by `AppShell` through slots |
| Composing from the calendar (mail to attendees) | calendar | the command `mail.compose.new` plus navigation; no project reference |
| Settings pages for mail and calendar | settings | `Cowlook.UI.Settings` |
| Overlap layout, grid-time arithmetic | scheduler, event form, tests | `Cowlook.Client.Core` |
| Recurrence and rule descriptions | event form, invitation card, rules page, invitation mail written by the server | `Cowlook.Text` |

**Slots (D-63).** The library that offers a place and the library that fills it know only a contract in `Cowlook.UI`; `Cowlook.Client` connects them. The shape is *Proposed*.

```csharp
// Cowlook.UI
public sealed record Slot<TContext>(string Id) where TContext : class;

public static class Slots
{
    public static readonly Slot<InvitationContext> Invitation = new("mail.reading.invitation"); // account id, message id
    public static readonly Slot<AgendaContext>     Agenda     = new("shell.aside.agenda");
    public static readonly Slot<ReminderContext>   Reminders  = new("shell.reminders");
}

public interface ISlotContent<TContext> : IComponent where TContext : class { TContext Context { get; set; } }

// Cowlook.Client, composition root
services.AddSlot<InvitationCard, InvitationContext>(Slots.Invitation);
```

The host writes `<SlotOutlet Slot="Slots.Invitation" Context="…" />`. The outlet renders the registered component inside its own error boundary, and nothing when no component is registered or a capability flag or feature switch turns it off. A context carries ids, never objects of the other feature; the content reads its own stores.

The split into three feature assemblies keeps later lazy loading of Calendar and Settings possible. R1 does not rely on it (D-31): all client assemblies are part of the first load.

### 3.4 Names

These rules hold for all client code; `../specs/ui-01-design-system.md` section 10.2 adds the naming scheme of variables and classes.

1. C# types carry no product prefix: `CommandBar`, `PaneSplitter`, `Avatar`. The component library prefixes its own components with `Fluent`, so the two cannot be confused. A name that a public type of the library already uses (`ThemeMode`, `INotificationService`) is avoided by another word (`ThemeChoice`, `IToastService`), never by a prefix. The only exception is `CowlookIcons`.
2. Names that end up in the document share one name space with the library and with foreign markup, so they carry the prefix `cl`: custom properties `--cl-*`, attributes `data-cl-*`, classes `cl-*`, SCSS variables `$cl-*`, performance marks `cl:*`.
3. The attributes of the shell are:

| Attribute | On | Set by | Purpose |
|---|---|---|---|
| `data-cl-theme-pref` | `html` | host document | stored theme choice, for the splash (10.2) |
| `data-cl-density`, `data-cl-textsize` | root element of `AppShell` | `AppShell` | list metrics (10.3) |
| `data-cl-region` | every region | the region | region cycling (14.2) |
| `data-cl-swatch` | chips, dots, event cards | the component | palette key (`ui-01`, section 4) |

`data-theme` and `data-theme-color` on `body` belong to the library. Attributes and variables inside the mail frame are defined in `10-security.md`, sections 3.10 and 5.

## 4. Start-up, routing and deep links

### 4.1 What the client relies on from the host document and the sign-in page

`Cowlook.Server` renders the host document for every page request and sends it with `no-store` (D-30, D-39). The client depends on this contract; the server side is specified in `01-system-overview.md`, `03-authentication-and-sessions.md` and `10-security.md`.

| Element of the host document | Used for |
|---|---|
| `<base href>` computed per request | `/` on cowlook's own host name, the default (D-07). Every client URL and API URL is base-relative, and no client code contains a URL with a leading slash, so the same build also runs under a sub-path (in-stack variant). |
| Nonce on the inline import map; no other inline script | Content security policy (D-49) |
| `<html lang>` and the culture handed over by the framework | Section 11 |
| `<html data-cl-theme-pref="…">` and `<body data-theme="…" data-theme-color="…">`, filled from the principal's settings document and the configured brand colour | Theme before first paint (10.2) |
| Serialised authentication state: the display name only. The framework hands over name and role claims and nothing else (D-30). | `AuthorizeRouteView`. The principal id, accounts, capability flags and limits come from the bootstrap call. |
| `<meta>` values: the bootstrap URL taken from the route constants, the server build id | Early bootstrap call with its `Cowlook-Client` header (4.2), version check (12.5) |
| Static splash without script; its look is defined in `ui-01`, section 8.8 | First paint before the runtime has started |
| Links to fingerprinted stylesheets and framework preloads | Caching |

Sign-in happens outside the WebAssembly application (D-30). By default the browser is redirected to mailcow's OAuth2 login and back (D-10); the flows are in `03-authentication-and-sessions.md`. Three facts matter to the client. Every page that cowlook itself renders on the way (signed-out page, sign-in form where one is configured) preloads the framework files, so that the runtime is cached when the user arrives (R10 section 2.7; unverified, G12). After success the server redirects to the validated return URL, which is a client route. The client reaches the sign-in entry only by a full-page navigation to the path given in the route constants.

### 4.2 Boot sequence

```mermaid
sequenceDiagram
  participant B as Browser
  participant S as Cowlook.Server
  participant W as WebAssembly application
  B->>S: GET client route (session cookie)
  S-->>B: host document: splash, theme attributes, nonce, authentication state
  par
    B->>S: runtime and assemblies (immutable, cached after the first visit)
  and
    B->>S: bootstrap call started by the JavaScript initializer
  end
  B->>W: start runtime, Program.Main
  W->>W: register services, set culture and theme, render AppShell with skeleton panes
  W->>B: take over the bootstrap response (or issue the call itself)
  W->>W: hydrate stores in fixed order, state Ready
  W->>S: open event stream
  S-->>W: first event: state vector
  W->>S: ask again whatever differs
```

1. The browser requests a client route under the base path. Without a session the server answers with the sign-in page or the redirect of the configured session authenticator.
2. With a session the server returns the host document. The browser paints the splash in the stored theme (10.2).
3. The browser downloads runtime and assemblies. In parallel the JavaScript initializer of `Cowlook.UI` starts the bootstrap call with `fetch` and keeps the promise. *Proposed*; that an initializer of a Razor class library runs this early in this project shape is unverified (G12), and step 6 works without it.
4. `Program.Main` in `Cowlook.Client` registers services, deserialises the authentication state and sets the culture (section 11).
5. `IThemeController` corrects the theme if the library started with another one (10.2). Then `AppShell` replaces the splash by skeleton panes. Application state: `Booting`.
6. `AppStartup` obtains the bootstrap payload: it takes over the response started in step 3 through one interop call, or issues the call itself when that response is missing or failed. The payload includes the first window of the default folder; a deep link asks for the window of its own folder or, for a route without a message list, for none (`05`, section 5.1).
7. Stores are hydrated in this order:

| Order | Store | From the bootstrap payload | Effect |
|---|---|---|---|
| 1 | `SessionStore` | principal, session data with `features`, `limits` and `ui` (product name, links), accounts with connection state and capability flags | commands and capability checks work |
| 2 | `SettingsStore` | settings document and its version | theme reconciled (10.2); density, shortcut scheme and display zone applied |
| 3 | `FolderStore`, `IdentityStore`, `OutboxStore` | folders with roles and counters; identities, sender grants, signatures; outbox items | folder tree renders |
| 4 | `MailListStore` | first window: rows, groups, total, query state | message list renders |
| 5 | `CalendarStore` | calendars with per-user colour, order and visibility | calendar list renders; occurrences are requested when a surface asks for a range |
| 6 | `RefreshCoordinator` | state vector | ready for step 9 |

8. Application state `Ready`: the route component renders content and focus moves to the main region of the route (14.1).
9. The event stream opens. The server's first event is the state vector. The coordinator compares it with the hydrated vector and asks again for every type that differs, which closes the gap between steps 6 and 9.
10. Idle work, each step cancellable: prefetch the editor engine script, start the minute ticker and the reminder timers, compare the browser's time zone with the display zone (section 11).

A cold start therefore needs exactly one bootstrap call and one event-stream connection before the default route is usable.

### 4.3 Start-up states and failures

| Situation | Behaviour |
|---|---|
| WebAssembly is unavailable or blocked, or a start-up script fails | The splash stays. After 15 seconds a line revealed by a CSS animation delay offers a reload and names the requirement; it needs no script. Runtime failures show the framework's error bar. |
| Bootstrap answers 401 | Full-page navigation to the sign-in entry with the current location as return URL |
| Bootstrap fails on the network or with a server error | Shell-wide error state with a Retry button; automatic retries after 1, 2, 4, 8 and 15 seconds, then every 30 seconds |
| Bootstrap succeeds, an account needs attention or its back end is unreachable | The shell loads. The account's section in the folder pane shows a banner with the action named by the account's connection state; other accounts work. |
| A deep-linked folder, message, event or settings page does not exist or belongs to someone else | Empty state inside the pane ("This item is no longer available") with a link to the default folder. The shell stays usable. |
| The server build id differs from the client's own | One forced reload, guarded against loops by a flag in `sessionStorage` (12.5) |

### 4.4 Client routes and deep links

These are URLs handled by the client router, not API endpoints. All are relative to the base path. Ids are the public ids of D-24.

**Today** the routes are the empty one and `mail`, `mail/message/{id}` (one message, for a window of its own and for links), `mail/compose/{draftId}` (a message being written, with nothing around it), `calendar`, `tasks` and `people`. Folder and draft are not part of the address, so a reload of `mail` begins in the inbox.
`CalendarAddress` reads and writes the addresses of the calendar: `calendar/{view}/{date}` with `?days=` for the day view, `calendar/event/{id}` with `occ=` and `edit=`, and `calendar/event/new?start=&end=`. `tasks?task={id}` opens a task and then leaves the address.

| Route | Shows | Tier |
|---|---|---|
| (empty) | redirect to `mail`; also the target of the app link and of the optional entry redirects at mailcow (D-06) | R1.0 |
| `mail` | default folder: the inbox of the primary account | R1.0 |
| `mail/{folderId}` | a folder | R1.0 |
| `mail/{folderId}/m/{messageId}` | the folder with a message open | R1.0 |
| `mail/{folderId}/t/{threadId}` | the folder with a conversation open | R1.0 |
| `mail/{folderId}/draft/{draftId}` | inline compose in the reading-pane position | R1.0 |
| `mail/search?q=…&in=…` | search results; `in` is a folder id, an account id or `all` | R1.0 |
| `mail/message/{messageId}` | stand-alone reading view (open in new window, links from notifications) | after R1 |
| `mail/compose/{draftId}` | stand-alone compose view (pop-out) | after R1 |
| `calendar` | the default view from the settings document, at today | R1.2 |
| `calendar/{view}/{date}` | `view` is `day`, `workweek`, `week`, `month` or `agenda`; `date` is an ISO date; `?days=3` for multi-day | R1.2 |
| `calendar/event/{eventId}` | the event opened on its date; `?occ=` selects an occurrence, `?edit=1` opens the form | R1.2 |
| `calendar/event/new?start=…&end=…&calendar=…` | new event form | R1.2 |
| `settings` and `settings/{category}/{page}` | the settings dialog over the last module (over mail on a cold start); `settings/mail/rules/{ruleId}` opens a rule | R1.0 |

`Cowlook.Server` must answer every path under the base path that is neither an API route nor a static file with the host document.

### 4.5 Navigation rules

1. `AppLocation` in `Cowlook.Client.Core` is the only parser and printer of client URLs. It is a pure record with `Parse` and `ToRelativeUri`, tested for round trips. Route components convert their parameters to an `AppLocation` and pass it to `NavigationStore`. Code that navigates calls `INavigator.Go(location, replace)`.
2. The URL carries navigation state only: module, folder, open item, calendar view and date, settings page. Sort order, filter, selection and scroll position are store state.
3. History: changing module or folder pushes an entry. Changing the open item inside a folder replaces the entry, so Back does not step through every message read. Opening the settings dialog pushes an entry and closing it goes back.
4. Guards: a dirty form (settings page, event form, rule editor) holds back in-app navigation through the framework's location-changing handler and asks first; a dirty draft is saved without a question. The `beforeunload` prompt is armed only while *unsaved work* exists: a dirty draft or form, a running upload or a pending write.
5. The framework's focus-on-navigate helper is not used; section 14.1 defines where focus goes.
6. An unknown path renders a not-found page inside the shell.
7. Stand-alone views open in a new window and are separate application instances with their own start-up.

## 5. State

### 5.1 The store pattern

```csharp
// Cowlook.Client.Core
public abstract class Store<TState>(TState initial) where TState : class
{
    public TState State { get; private set; } = initial;
    public event Action? Changed;

    protected void Update(Func<TState, TState> reduce)
    {
        var next = reduce(State);
        if (ReferenceEquals(next, State)) return;      // nothing changed, nobody is notified
        State = next;
        Changed?.Invoke();
    }

    // Fine-grained subscription: onChange runs only when the selected value changes.
    public IDisposable Watch<T>(Func<TState, T> select, Action<T> onChange,
                                IEqualityComparer<T>? comparer = null) { /* … */ }
}

public sealed record MailListState(QueryKey Query, LoadState Load, int RowCount,
    SelectionState Selection, RowKey? Focused, ListViewOptions View);
```

1. State is an immutable record. Large keyed data (entity caches, position maps) lives beside the record in bounded mutable structures with their own change notification; the record holds ids and view state.
2. State changes only inside methods of the store. Asynchronous work lives in action services (`MailActions`, `ComposeActions`, `CalendarActions`, `SettingsActions`), which call API clients and then stores.
3. Stores are single-threaded by contract. In the browser there is one thread (D-31); tests drive a store from one thread.
4. Every load has an explicit `LoadState`: `Idle`, `Loading`, `Ready`, `Stale`, or `Failed` with the problem and a retryable flag. Every component can therefore render loading, empty and failure states.
5. Components derive from `StoreComponent` (in `Cowlook.UI`). It registers watches, requests at most one render per component for any number of notifications in one dispatcher turn, and disposes the watches with the component.
6. Form-like screens (compose header, event form, rule editor, settings pages) use a view model: an edit copy, validation, dirty tracking, explicit save and discard (D-37). *Proposed* helper: CommunityToolkit.Mvvm with its source generators (R14 section 2.5). It is not used inside stores.

### 5.2 Stores and their bounds

Every store that holds account data is keyed by account id from R1 on (D-12); R1 simply has one account per principal. Settings, the account list, identities, signatures, suggestions and trusted senders belong to the principal and follow the principal's own state tokens (D-58). All bounds are *Proposed* and are tuned by the list prototype (G13) and by G10. "Refresh" means section 5.6.

| Store or service | Holds | Bound | Fed by |
|---|---|---|---|
| `SessionStore` | principal, session data, accounts with connection state, synchronisation progress and capability flags | number of accounts | bootstrap, refresh |
| `ConnectivityStore` | `Online`, `Degraded`, `Offline`, `SessionEnded`; status of the event stream | fixed | event stream, HTTP handler |
| `SettingsStore` | the effective settings document, its version and the keys the user set explicitly (D-36) | one document | bootstrap, refresh, own writes |
| `FolderStore` | folder tree per account, roles, counters, favourites, expansion state | all folders | bootstrap, refresh |
| `MessageCache` | message and conversation summaries | 5,000 entries | windows, own writes, batch get |
| `MailListStore` | one `MessageListSource` per visible list: query, position map, groups, selection, focus | 30 pages of 100 positions per list | windowed queries, refresh |
| `ConversationStore` | metadata of opened conversations (API: threads): headers, recipients, attachment lists, body URLs | 50 conversations | on open |
| `ComposeStore` | open drafts: header fields, attachments, save state | 10 open drafts | user input, draft saves |
| `IdentityStore` | identities, sender grants, signatures | all | bootstrap, refresh |
| `SearchStore` | the active search, per-account progress, suggestions | one search | search calls |
| `PendingWriteStore` | optimistic writes in flight (5.5) | pinned until settled | action services |
| `OutboxStore` | sends with their stages, failed and undecided ones | 200 most recent | API, refresh |
| `CalendarStore` | calendars with capability flags and per-user colour, order, visibility | all calendars | bootstrap, refresh |
| `EventWindowCache` | expanded occurrences per date window, stale-while-revalidate (`ui-05`, section 18.3) | 6 windows or 10,000 occurrences | range queries, refresh |
| `ReminderStore` | due reminders and their timers | next 24 hours | reminder feed |
| `SuggestionCache` | recipient suggestions per typed prefix | 50 prefixes | suggestion calls |
| `NotificationStore` | toasts, banners, undo entries | 20 toasts, 10 undo entries | all |
| `CommandRegistry`, `ShortcutMap` | section 6 | static | code, settings |

Rules, automatic replies and forwarding are loaded on demand into form view models and are not kept in a long-lived store.

### 5.3 Bounded entity caches

```csharp
public sealed class EntityCache<TId, T>(int capacity) where TId : notnull where T : class
{
    public bool TryGet(TId id, [MaybeNullWhen(false)] out T value);  // marks the entry as recently used
    public void Upsert(IReadOnlyCollection<T> confirmed);            // only data confirmed by the server
    public void Remove(IReadOnlyCollection<TId> ids);
    public IDisposable Pin(IReadOnlyCollection<TId> ids);            // exempt from eviction while held
    public event Action<IReadOnlyCollection<TId>>? Changed;          // one notification per batch
}
```

- A cache contains only confirmed data. Optimistic values are never written into it (5.5).
- Above capacity the least recently used unpinned entries are evicted. Pins are held for the rows of visible windows, the selection, open items and the targets of pending writes.
- An evicted entity that is needed again is fetched with a batch get by ids. Eviction is therefore invisible except for a skeleton row.
- An id that answers `not-found` is removed. No other clean-up is needed after a purge on the server, because the new windows bring new ids.

### 5.4 The windowed data source

"Every list is windowed" (D-31) means: every list whose length depends on mailbox content is rendered through the framework's `Virtualize` component over an `IWindowedSource` (D-31, D-33): message lists, search results, the folder pane, the agenda, long pickers. Lists that are small by nature (rules, identities, calendars, settings navigation) render completely.

```csharp
public interface IWindowedSource<TRow>
{
    int RowCount { get; }                                    // rows of the flattened sequence
    ValueTask<IReadOnlyList<TRow>> GetRowsAsync(int start, int count, CancellationToken ct);
    int? IndexOf(RowKey key);
    event Action<SourceChange>? Changed;                     // RowsChanged or Reset
}

// the one set of row types; ui-02 uses it too
public abstract record ListRow(RowKey Key);
public sealed record GroupRow(RowKey Key, string Label, int Count, bool Collapsed) : ListRow(Key);
public sealed record ItemRow(RowKey Key, int Position, MessageSummaryView Item) : ListRow(Key);
public sealed record ChildRow(RowKey Key, int ParentPosition, MessageSummaryView Item) : ListRow(Key);
public sealed record StatusRow(RowKey Key, ListStatus Status) : ListRow(Key);
```

**Flattened sequence.** The server query knows *positions* of messages or conversations under a sort order. The list shows *rows*: group headers, items, the children of an expanded conversation and a trailing status row.

```
row 0  GroupRow  Today (3)
row 1  ItemRow   position 0
row 2  ItemRow   position 1      expanded conversation
row 3  ChildRow  of position 1
row 4  ChildRow  of position 1
row 5  ItemRow   position 2
row 6  GroupRow  Yesterday (12), collapsed
row 7  GroupRow  Last week (40)
row 8  ItemRow   position 15
…
row n  StatusRow older mail is still being synchronised
```

`FlatIndexMap` converts between row index and (group, position, child). Its inputs are the group table of the whole result (key, first position, count), which every window answer carries (D-74) because the client never holds all positions, and two client-side sets: collapsed groups and expanded conversations. It is a pure class.

**Serving a window.**

1. `Virtualize` asks for `count` rows from `start`.
2. The source maps rows to positions. Positions that are in the position map and whose summaries are in `MessageCache` are answered at once.
3. For missing positions the source waits 60 ms, which further scrolling cancels through the request's token, and then requests whole pages of 100 positions aligned to multiples of 100. Identical page requests are shared.
4. A page response carries ids with summaries, the total, the group table and the query state. If the query state differs from the one the map was built on, the map is rebuilt as described under invalidation.
5. Rows that are not available yet are drawn by the `Placeholder` template as skeleton rows of the estimated height.

`Virtualize` is configured with a row comparer over `RowKey`, an item size estimate from the density table (10.3) and a maximum item count of 200, because the default of 100 can be too small for a tall window with compact rows. The component scrolls to an index only; to show a given message the source first learns its position from the anchor form of the query.

**Invalidation.** A `change` event of type `message` that names a folder of the query or no folder, a confirmed write of the client, a change of sort or filter, and local midnight (date groups) invalidate the source.

1. The source marks itself stale and coalesces further triggers for 150 ms.
2. It queries again around an anchor: the focused row if it is visible, else the first visible row, else position 0. The anchor form of the query returns the anchor's new position.
3. It replaces position map and group table and raises `Changed(Reset)`; the list asks `Virtualize` to refresh.
4. Scroll stability: at the top of the list the anchor mode of `Virtualize` keeps the viewport at the top, so new mail appears. Elsewhere the component's detection of rows inserted above is expected to hold the viewport. Both are unverified in a browser; G13 decides whether the `list-gestures` module must restore the anchor row's offset itself.
5. The answer brings fresh summaries, so changed fields need no path of their own. If it has the same query state, nothing is replaced. An open conversation of the folder is read again as well.

**Today** `MailService` keeps rows by position and drops all pages when the query state changes or the folder is named in an event. The number of lines stays, so the scroll bar does not
jump. When mail arrives above, the script of the list notes the first visible row and puts it back to its place once the new rows are there. Conversations are not expanded in the list. A selection
is a set of loaded rows.

**Selection** has three shapes: an explicit set of ids; a range of positions in the current query state, which is resolved to ids through id-only windows when a command runs; and "everything matching the query, except these ids". The third shape is never resolved on the client: the server runs the command on the query. A longer id list is sent in portions of the limit that the session announces.

**Coverage.** When the query reports that older mail is not cached yet (D-17, first sync), a `StatusRow` ends the sequence. Requesting the window next to it makes the server prefer that range; no separate call exists.

### 5.5 Writes: optimistic projection and reconciliation

**R1 rule (D-107, D-108).** Every write is one request that waits for the confirmed result. Only `POST outbox` carries an operation id. An answer contains no tokens; what the write changed is asked again.

**Today** in mail read state and flag show at once; everything else shows when the server has answered. After every write the list is read again. A failed write is reported in
the status line and is not repeated. Calendar and tasks go further: what the server has said and what is on its way are kept apart, and the screen shows the second laid over the first. So every change shows at once, an answer in between cannot hide it, and one
that fails disappears by itself. A write without an answer is repeated by the calendar up to three times.

**Immediate writes** (read state, flag, pin, move, delete, archive, junk, folder changes, calendar event changes, settings):

1. A command handler calls an action service, for example `MailActions.MoveAsync(selection, sourceFolder, targetFolder)`. Move, delete, archive and junk always name the folder the user saw the message in, so that a repeat has no second effect (D-121).
2. The service registers a `PendingWrite` with its patches. There are three kinds: an entity patch (fields of a summary), a list patch (hide these ids from this query, so moved or deleted rows disappear at once) and a counter patch (unread count of a folder).
3. Readers never see the cache directly. They see a projection: the confirmed entity with the patches of all pending writes applied in order. The cache itself keeps confirmed data only.

```csharp
MessageSummaryView View(Guid id) =>
    pending.PatchesFor(id).Aggregate(Confirmed(id), (message, patch) => patch.Apply(message));
```

4. Focus and selection move according to the setting "after move or delete". An undo entry and its toast are created where the action has an inverse.
5. The API call is sent. Its outcome is handled as follows.

| Outcome | Reaction |
|---|---|
| Success | Upsert the confirmed objects, drop entity and counter patches, and ask the affected list again. **List patches stay until a window arrives that was requested after the confirmation**, so a moved row does not flash back. |
| Success for some items, errors for others | As above for the successful items; the patches of the others are removed. One toast names how many items failed and why. |
| `isComplete: false` (many messages) | Send the request again without the failed ids and show the progress; stop when a request changed nothing (`05`, 3.9 rule 6). |
| Definitive failure: a problem response, nothing applied | Remove the patches; the view reverts. A toast shows the problem title, with Retry when the problem is marked retryable. |
| Precondition failed: the object changed elsewhere (events, drafts, signatures, rules) | Remove the patches and take the current object from the answer, or fetch it. Form-like editors offer "Reload" or "Overwrite". |
| No response, timeout or `not-confirmed` | Keep the patches and send the same request again, at most 3 times within 30 seconds. It is safe to repeat (`05`, 3.9 rule 4), except for copies and uploads. Then remove the patches and show a toast with Retry. |

Data that arrives while a write is pending updates the confirmed entity; the projection applies the patch on top again. Targets of pending writes are pinned in their caches.

**Undo** is a compensating write, not a cancellation: the undo entry stores the inverse action (move back to the source folder, clear the flag) and runs it as a new write. This works because message ids survive moves (D-24). Permanent deletion has no undo and asks for confirmation first; a command on a whole query offers none.

**Sending.** The client mints the operation id when the user presses Send, and `OutboxStore` follows the item. A request lost on the network is repeated with the same id, so it cannot send twice. "Undo send" cancels the item inside its window. An item with an unknown outcome is shown with the choices the server offers; the client never submits it again by itself (D-18).

**Settings** are applied locally at once and sent as a partial update per setting. Continuous values such as pane widths are debounced by 500 ms.

**Calendar gestures** commit once (9.2): the pending patch moves the occurrence, the API call carries the object version and the edit scope, and a conflict snaps the occurrence back with a toast. For a recurring event the scope dialog is answered before the write starts.

### 5.6 The refresh loop

The stream says what changed; `RefreshCoordinator` asks the open queries again. Events, types and the call `GET states` are defined in `05`, section 6.

```
state:  tokens[scope][type]                                      # scope: the principal (D-58) or an account

on State(vector):                                                # first event of a connection, or GET states
    for each type whose token differs: refresh(scope, type, containers = any)
    tokens = vector

on Change(scope, type, token, containers, newMailIds):
    tokens[scope][type] = token
    refresh(scope, type, containers)
    if newMailIds: read them with messages/get and hand them to the notifications

refresh(scope, type, containers):
    for each open query of that type that touches the containers: mark it stale
    after 150 ms: request every stale query once; a mark set during a request repeats it once
```

**Today** `LiveService` is this loop. It reads the stream, compares the state vector at every connection, tells the service concerned, reconnects after 1 to 30 seconds, treats 45
seconds of silence as dead, and asks `GET states` when the stream cannot be opened. Services of pages that are not always open listen to its event `ChangeReceived` and read again only while their page is shown.

1. **Registration.** Stores and windowed sources register their open queries with type and containers. What is not open is only marked stale and read when it is opened.
2. **Lost events are harmless**, because every connection starts with the vector. Duplicated events cost one more query.
3. **Own writes** come back as events. The answer usually has the query state the list already asked for, and nothing is replaced.
4. **Effects.** Confirmed folder counters replace counter patches; `SettingsStore` applies theme and density again; `EventWindowCache` marks the windows of the named calendars stale and fetches the visible ones.
5. **First synchronisation.** Backfill moves no message token. Its progress arrives as a change of the account, at most every two seconds, and is shown in the status line of the list; while it advances, a list whose end is visible and incomplete is queried again.
6. **Reconnecting.** Back-off of 1, 2, 4, 8, 15 and 30 seconds with 20 % jitter, reset by the first received event. When neither an event nor a ping (D-79) arrives for twice the announced ping interval, the client aborts and reconnects. The browser's `online` event and a tab becoming visible trigger an immediate attempt.
7. **Degraded mode** (D-80): if the stream cannot be kept open while API calls succeed, or stays silent for ten seconds after it was opened (a proxy that buffers), the visible tab calls `GET states` every 30 seconds and keeps trying to open the stream.
8. **Session check and end.** The client repeats `GET session` at the interval the session announces. A 401 or the stream's session-ended event stops the loop (12.4). A request by the server to reconnect is followed at once, without back-off.

**Full design (after R1, if needed).** If asking again proves too expensive (G13), one `POST sync` with the whole vector returns changed objects; the coordinator is the only class that changes (`05`, 6.5).

```csharp
public interface IEventStream
{
    EventStreamStatus Status { get; }                        // Closed, Connecting, Open, BackingOff
    event Action<EventStreamStatus>? StatusChanged;
    IAsyncEnumerable<StreamEvent> ReadAllAsync(CancellationToken ct);   // reconnects internally
}
// StreamEvent: State(vector) | Change(scope, type, token, containers, newMailIds) | SessionEnded(reason) | ReconnectRequested(reason)
```

The R1 implementation reads the stream with `HttpClient` response streaming and the framework's server-sent-event parser (compiled and published for WebAssembly in R14's spike; behaviour in a browser behind nginx is part of G12).

### 5.7 Several browser tabs

**Today** only point 1 holds: there is no channel between tabs, and each tab shows its own notifications. What was searched for is remembered in one tab only (`SearchHistory`), and never stored.

1. Every tab is an independent application instance with its own stores and its own event stream (R10 section 2.4). Tabs converge through the server: a write made in one tab reaches the others as a `change` event. Two tabs editing the same draft are told apart by the version check of draft saves (`../specs/ui-03-compose-and-identities.md`, section 11); there is no lock and no read-only tab (D-90).
2. A `BroadcastChannel` named after the base path (`ITabChannel`, *Proposed*) carries what must not wait for the server or does not pass through it:
   - `signed-out`: every tab drops its state and navigates to the signed-out page.
   - `session-restored`: tabs waiting behind the session-ended overlay probe the session at once (12.4).
3. Effects that must happen once per browser, such as a notification sound or a desktop notification (should), are produced by the tab that holds a Web Lock named after the base path. Toasts are shown in every tab; dismissing or snoozing a reminder is server state and therefore closes it everywhere.
4. The reverse proxy belongs to the operator (D-04). With HTTP/2, which mailcow's nginx serves in the same-host recipe (R14 section 2.7), the number of streams per origin is no limit. Behind an HTTP/1.1 proxy a browser allows six connections per origin. If the navigation entry reports HTTP/1.1, a tab that has been hidden for 60 seconds closes its stream and synchronises when it becomes visible again (*Proposed*).
5. Browser storage is not a synchronisation channel. `localStorage` holds only the component library's theme record and device hints without personal content (8.1).

## 6. Command registry

**Today** there is none. A control carries the id of its command as `data-cl-command`, which tests use; label, icon, state and handler are in the component, so a
command that stands on several surfaces is written several times. `Shell` gives every key that no field has used to the open page (`ShellContext.Shortcut`), and `ShortcutHelp` lists them by hand.
`ShellContext` also asks questions, lets somebody choose a folder, and makes the rest unreachable while a dialog covers it. Menus are one component: `Menu.razor.js` puts them into the top layer of the browser, inside the window,
moves with arrows, Home, End and letters, and gives the focus back.

**Files that are dropped.** One module, `FileDrop.razor.js`, listens for the whole window as soon as the shell is there, because a file that misses its goal would otherwise take the place of the application. A page that takes files contains a `FileDrop`; an element with
`data-cl-files-into` and an id takes them for itself. The files wait in the browser until the dialog with its `FileChoice` is there, which gets them as if somebody had chosen them. The editor and the form of a contact stop the event before, so files for a message or a picture never reach the page.
`FileImport` in `Cowlook.Client.Core` sends several files one after the other, adds up what became of them and goes on behind a file that is no good.

### 6.1 Definition of a command

```csharp
// Cowlook.Client.Core
public sealed record CommandDefinition(
    string Id,                                            // "mail.reply"
    string LabelKey,                                      // resource key; accessible name and tooltip derive from it
    IconKey Icon,                                         // enum, resolved by the icon catalogue in Cowlook.UI
    string Group,                                         // "mail.respond": separators and overflow headings
    Func<CommandContext, CommandState> State,             // pure and synchronous
    Func<CommandContext, CommandArgs, ValueTask> Execute,
    IReadOnlyList<ShortcutBinding> Shortcuts,
    CommandKind Kind = CommandKind.Button,                // Button, Toggle, Split, Menu
    IReadOnlyList<string>? Children = null);              // entries of a split button or menu

public readonly record struct CommandState(bool Visible, bool Enabled, bool? Checked = null, string? ReasonKey = null);
public sealed record ShortcutBinding(ShortcutScheme Scheme, string Chord, string Scope,
                                     bool InText = false, bool BestEffort = false);
```

A command is defined exactly once, in `Cowlook.Client.Core`, beside the logic it calls. Definitions are registered at start-up; afterwards the registry is read-only. D-37 lists id, label resource, icon, group, enabled predicate, handler and shortcut per scheme. `CommandState` widens the enabled predicate by visibility and checked state, and `Kind` with `Children` describes split buttons and menus.

`IconKey` is an enum in `Cowlook.Client.Core` whose members are the keys of the catalogue in `ui-01`, section 7.2. `CowlookIcons` in `Cowlook.UI` maps every member to a statically constructed icon of the library's icon package in one `switch`; no icon is resolved by name, so trimming removes the rest (D-32). A test fails for an unmapped member and for a label key missing in English or German.

### 6.2 Context and enabling predicates

`CommandContext` is an immutable snapshot that `ICommandContextProvider` assembles from the stores whenever one of its inputs changes.

| Part | Content |
|---|---|
| Place | active module, focused region, open dialog |
| Mail selection | count, kind (message or conversation), common folder and its role, summary flags (any unread, any flagged), accounts involved |
| Open item | message or conversation in the reading pane; active draft and the editor's format state |
| Calendar selection | selected occurrence or time range and its calendar |
| Capabilities | capability flags of the accounts and calendars involved (D-14) |
| Environment | connectivity, layout mode, shortcut scheme, feature switches of the installation |

Predicates are pure functions from context to state and are tested as a matrix. Three rules apply to all of them. A command the account or calendar cannot perform returns `Visible = false`. A command that does not apply to the current selection returns `Enabled = false` and stays discoverable (R11 section 2.9). While connectivity is `Offline` or `SessionEnded`, every command that writes is disabled with a reason key.

### 6.3 Surfaces and dispatch

A surface is an ordered list of command ids and group separators with label mode and overflow priority, held as data: `SurfaceDefinition(Id, Items)`.

| Surface | Rendered by | Examples of surface ids |
|---|---|---|
| Command bar tab and its overflow | `CommandBar` | `mail.commandbar.home`, `mail.commandbar.view`, `compose.commandbar.format`, `calendar.commandbar.home` |
| Context menu | `CommandMenu` | `mail.list.context`, `mail.folder.context`, `calendar.event.context` |
| Hover actions | plain buttons drawn by the list | `mail.list.hover` |
| Action toolbar and "more" menu of the reading pane | `CommandBar` in compact mode, `CommandMenu` | `mail.reading.actions` |
| Shortcut overlay | `ShortcutOverlay` | generated from the bindings of the active scheme |
| Shortcut handler | `ShortcutRouter` | all bindings |

Which commands a surface contains is fixed by the UI specifications; this document fixes the mechanism. Adding a command to a surface is a data change and needs no component change.

Every surface and the shortcut router call `ICommandDispatcher.ExecuteAsync(id, args, source)`. The dispatcher evaluates the state again against the current context, which protects against stale buttons and late key presses; runs the handler inside a try/catch (12.1); and logs id, source and duration, never content.

### 6.4 Shortcut schemes

1. **Schemes.** `Web` (single letters), `Outlook` (Ctrl-based) and `Off` (navigation keys, Escape and region cycling only), following the two schemes Microsoft documents (R11 section 2.9). The scheme is part of the settings document; default is `Web` (`ui-01`, section 12.2).
2. **Scopes.** `global`, a region (`mail.folders`, `mail.list`, `mail.reading`, `calendar.surface`), `compose`, `dialog`. The innermost scope of the focused element wins.
3. **Matching** happens in the `shortcuts` module. On key down it builds the chord from the logical key and the modifiers, walks the scope chain and looks the chord up in a table that .NET pushes at start-up and whenever scheme or scopes change. Only a match is cancelled and forwarded, as one call that names the command id. Keys without a binding never reach .NET.

```json
{ "scheme": "web",
  "scopes": {
    "global":    { "?": "help.shortcuts", "Alt+Q": "search.focus" },
    "mail.list": { "R": "mail.reply", "Shift+R": "mail.replyAll", "Delete": "mail.delete",
                   "ArrowDown": "list.next", "Shift+ArrowDown": "list.extendDown" },
    "compose":   { "Ctrl+Enter": { "id": "compose.send", "inText": true } } } }
```

4. **Text-input guard.** A binding without Ctrl, Alt or Meta never fires while the focused element is editable. The module looks through shadow roots for the really focused element, because the library's inputs are custom elements (7.3), and treats the editor surface as editable.
5. **Auto-repeat.** While a call for a binding is unanswered, repeated key-down events are counted and delivered as one call with a repeat count.
6. **Reserved chords.** Bindings a browser may keep for itself carry `BestEffort`; the overlay then shows the alternative.
7. **Conflicts.** A start-up check and a unit test reject two commands with the same chord in the same scheme and overlapping scopes.
8. Movement inside virtualised lists (next row, extend selection) is expressed as commands of a hidden group, so that it uses the same path. Key sequences and key tips are later.

## 7. Component layering

### 7.1 Library component or cowlook component

A library component is used when all of the following hold: it is chrome with standard behaviour; its accessibility is not documented as missing; fewer than about 50 instances are on screen; the Fluent default look is acceptable, since its inside can be styled only through tokens and exposed parts.

A cowlook-owned component is written when one of the following holds: it is on a hot path (an instance per row, event or recipient); it carries Outlook-specific layout or behaviour (D-32); the library part has a documented accessibility gap (D-44); it needs virtualisation, drop targets or inline editing that the library lacks; the library announces a change of that API.

Cowlook-owned components are plain HTML elements with ARIA roles, styled only with tokens (section 10). They may contain library components for chrome, but never inside virtualised rows.

### 7.2 Use of library parts

| Library part | Use | Reason or note |
|---|---|---|
| Layout, stack, grid | direct, in `AppShell` only | |
| App bar | wrapped as `ModuleRail` | |
| Buttons, inputs, check box, switch, radio, field, label, link, badge, spinner, skeleton, tooltip, divider, popover, message bar | direct | never inside virtualised rows |
| Tabs | direct | command bar tabs, settings |
| Menu family | wrapped as `CommandMenu` | opened programmatically at the pointer or at an anchor |
| Dialog service, drawers, message boxes | wrapped as `IDialogHost` | the library advises against a dialog opened from a dialog |
| Toast service | wrapped by `ToastHost` | |
| Theme service | wrapped by `ThemeController` | 10.2 |
| Date picker | wrapped as `DateField` | culture and first day of week come from the settings document |
| Calendar, time picker | not used; `MonthNavigator`, `TimeField` | D-73; `../specs/ui-05-calendar.md`, sections 3.4 and 8 |
| Avatar | not used; cowlook's own `Avatar` | appears in rows; colours from `ui-01`, section 4.5 |
| Data grid | direct, for small tables | constant row height, no group rows |
| Sortable list | wrapped, for ordering rules | "Move up" and "Move down" are the keyboard path |
| Nav | direct, in the settings dialog | |
| Overflow | not used | announced as obsolete in 5.2 (R13); `CommandBar` owns its overflow |
| Multi-splitter | not used; `PaneHost` with `PaneSplitter` | documented as not accessible (D-44, D-73) |
| Tree view | not used; `FolderTree` | no drop targets, no virtualisation, a click also toggles expansion (D-73, R13) |
| Autocomplete | not used; `RecipientPicker` | accessibility documented as not implemented (D-44) |
| Wizard | not used | documented accessibility gap |
| File input | file choice only | bytes are sent by the `transfer` module (D-31) |
| Key-code service | not used; `shortcuts` module | no scopes and no cancelling per binding (R13) |

The library and its icon package are pinned to exact versions (D-32). An upgrade is one change set that also updates the snapshot tests of all wrappers (15.2).

### 7.3 Constraints from shadow DOM

1. Styling reaches the inside of a web component only through inherited properties, design tokens and `::part()`. `::part()` and `::deep` rules are written only in `Cowlook.UI`, at the places named in `ui-01`, section 10.3.
2. Events are retargeted: outside the shadow root the target is the host element. JavaScript modules use `composedPath()` and follow `shadowRoot.activeElement` to find the real target or the focused element.
3. Id references do not cross a shadow boundary. `aria-labelledby`, `for` and anchoring by id work only inside one tree; labels for library inputs go through the library's field component or `aria-label`.
4. A web component is a single stop in a roving-tabindex group; focus moves by focusing the host.
5. Drop targets on nested custom elements are unreliable (R13 section 2.5). cowlook's drag sources and drop targets are plain elements.
6. Component tests see the light DOM only (15.2); what a web component renders inside is checked end to end.
7. Custom elements are defined by the library's start-up script. Before that, cowlook shows only the static splash.

### 7.4 Cowlook-owned components

| Component (project) | Contract | States | Rules |
|---|---|---|---|
| `AppShell` (`Cowlook.Client`) | Hosts the header (search, settings, help, account menu), module rail, region host, aside slot for the agenda pane, toast host, settings dialog host, connectivity banner, session overlay and live announcer. One error boundary per region. | booting, ready, shell-wide error | landmarks (14.3) |
| `CommandBar` (`Cowlook.UI`) | Input: surface ids for its tabs; compact flag. Renders tabs, one toolbar row, split buttons, menus and the overflow under group headings (D-43: single row). Its module measures item widths and reports only a change of the overflow set. | no visible command: the bar collapses | `toolbar` with groups; one tab stop; roving focus in JavaScript |
| `PaneHost`, `PaneSplitter` (`Cowlook.UI`) | The host is the grid of a module's panes. Splitter input: orientation, minimum, maximum, bound size, collapsible. Output: the size, committed once per drag or key step. The drag runs in its module on a CSS variable. | expanded, collapsed | `separator`; without dragging: size presets in a context menu for the pointer, arrow keys, Enter, Home and End for the keyboard (D-44; `ui-01`, section 8.5) |
| `FolderTree` (`Cowlook.UI.Mail`) | Used by `FolderPane` and by `FolderPicker` ("Move to"). Reads `FolderStore`. Favourites, account sections and visible folders as one flattened sequence over `Virtualize`. Emits select, expand, context menu, drop of messages or folders, inline create and rename. | skeleton, account banner, empty account | `tree` with `aria-activedescendant`; type-ahead; every drop has a command equivalent |
| `MessageList` (`Cowlook.UI.Mail`) | Reads one `MessageListSource` (5.4). Row templates per layout (multi-row; single-row columns, should) and density. Emits focus, selection, open, context menu, drag start and hover-action commands. | skeleton rows, empty folder, empty filter result, failed with Retry, coverage status row, offline note | 14.3; rows are plain HTML; hover actions are outside the tab order and duplicate commands |
| `ReadingPane` (`Cowlook.UI.Mail`), `SandboxedFrame` (`Cowlook.UI`) | The pane reads `ConversationStore`: subject, one card per message with header, information bars, the invitation slot, attachment cards and, when expanded, a frame. Frame input: body URL, title, colour scheme, remote-content switch. Frame output: loaded with the metadata of the body, failed, link activated. The frame element with its sandbox value and inner policy is declared in one place and specified by `10-security.md` (D-45). | nothing selected, several selected, loading, body too large (offer plain text or download), failed, offline | each message is an `article`; the frame has a title; at most 20 live frames per conversation; the body never enters .NET |
| `RecipientPicker` (`Cowlook.UI`) | Input: bound recipients, suggestion source, validation. Free text is committed on Enter, Tab, comma, semicolon and blur; pasted lists are split; invalid entries remain as marked chips. Suggestion requests are debounced by 120 ms and stale ones cancelled. | empty, suggesting, no suggestion, invalid chip | `combobox` with `listbox`; chips removable by keyboard; "Move to Cc" style commands replace dragging chips |
| `ComposeHost` (`Cowlook.UI.Mail`), `ComposeEditor` (`Cowlook.UI`) | The host reads `ComposeStore` and shows the active draft: From field, recipient pickers, subject, attachments, editor, save state. The From field lists fixed identities and known addresses and, where the account's capability flags allow free entry, accepts a typed address without a prepared identity; the server checks it (D-21, `07-identities-and-sending.md`). Other open drafts appear as tabs (should). Editor: 9.1. | new, saving, saved at, save failed and retrying, changed in another tab, sending, send failed | Ctrl+Enter sends; Escape saves the draft and closes the surface, it never discards (`../specs/ui-03-compose-and-identities.md`, section 11.6); format commands come from the registry |
| `SchedulerSurface` (`Cowlook.UI.Calendar`) | Implements the surface contract of 9.2. | grid without events while loading, empty, failed, stale while revalidating | 14.3; G10 |
| `SettingsDialog` (`Cowlook.UI.Settings`) | Route-bound modal with three columns: categories with search, pages, page. A page is a form view model; Save and Discard appear when it is dirty. Sub-editors open as in-place panels or drawers. Pages are hidden by capability flags. | page loading, save failed, changed elsewhere | `dialog`; focus order: search, categories, pages, page |
| `ToastHost` (`Cowlook.UI`) | Implements `IToastService` on the library's toast primitive; policy in 12.3. | | `status` live region |
| `InfoBar`, `EmptyState`, `ErrorState`, `SkeletonBlock`, `Avatar`, `SlotOutlet` (`Cowlook.UI`) | Small shared parts; look and rules in `ui-01`, sections 4.5 and 11. | | |

### 7.5 Rendering rules and layout modes

1. No component instance per row, event card or chip. Rows are markup of the owning component, keyed by id. The scheduler has one component per day column and no element per time slot (D-35).
2. A pane renders again only through its watches. Pane components take no changing parameters and override `ShouldRender`, so a parent render does not cascade.
3. .NET never reads layout. Sizes that logic needs come from the density table (10.3) or from a module that reports changes.
4. `LayoutStore` holds the layout mode (`Wide`, `Desktop`, `TabletWide`, `TabletNarrow`, `Phone`), reported by media-query listeners of the `browser` module and only when it changes. Breakpoints and the layout per mode are in `ui-01`, section 8.6. R1.0 builds the first four as *must* and `Phone` for reading and answering mail as *should* (D-120): one pane at a time, no density and no split options. The calendar on a phone follows after R1.
5. Pane widths from the settings document are clamped to the limits of the current mode when rendering. The clamped value is not written back, so a tablet does not shrink the panes of a desktop.

## 8. JavaScript interop

### 8.1 Policy

1. Modules are plain JavaScript ES modules with JSDoc types. There is no bundler, no transpiler and no Node.js (D-42). Component-specific modules are collocated with the component; shared ones live under `wwwroot/js` of `Cowlook.UI`.
2. Interop uses asynchronous `IJSRuntime` calls and module references only. `[JSImport]` and in-process interop are not used in R1: hot paths stay entirely in JavaScript, and asynchronous facades keep components hostable on the server runtime (15.3).
3. Every module has one C# facade in `Cowlook.UI`, which implements an interface of `Cowlook.Client.Core` or serves one component. Feature code never calls `IJSRuntime`.
4. A gesture, however long, produces at most two calls into .NET: an optional start and the commit. No module sustains more than 10 calls per second. A call carries at most 16 kB, except the one-time hand-over of the bootstrap payload.
5. These never cross the boundary: pointer, mouse and touch moves, wheel and scroll, drag-over, resize and intersection observations, selection changes, input events and key strokes inside the editor, animation frames.
6. Mail bodies, attachment bytes, editor content and images never cross the boundary (D-31, D-59).
7. No `eval` and no script text built at run time. Sender markup reaches the browser in two places only: the `frame` module (D-45, D-59) and, for "edit quoted text", the editor adapter (D-76). A banned-API analyser forbids `MarkupString` and `innerHTML` helpers everywhere else (`10-security.md`, section 14.2).
8. Browser storage: `localStorage` holds the component library's theme record and an allow-list of device hints without personal content; `sessionStorage` holds the reload guard. No mail content, no token and no setting is stored in the browser (R15 section 2.6).

### 8.2 Modules

| Module | Facade or interface | Work done in JavaScript | Calls into .NET |
|---|---|---|---|
| `boot` (JavaScript initializer) | `AppStartup` | starts the bootstrap call, sets performance marks, reads the protocol of the navigation and `data-cl-theme-pref` | none; .NET collects the result once |
| `shortcuts` | `ShortcutRouter` | key capture on the document and on registered frame documents, scope chain, text-input guard, repeat coalescing | once per matched chord |
| `regions` | `IFocusService` | region cycling, focus memory per region, roving tabindex in fully rendered groups, focus-restore tokens | when the active region changes |
| `splitter`, `commandbar` (collocated) | `PaneSplitter`, `CommandBar` | pointer capture and live resize; width measurement | once per drag; when the overflow set changes |
| `list-gestures` | `MessageList`, `FolderTree` | drag source with a count badge, drop-target highlight, timer that expands a hovered folder, anchor-offset restore if needed (5.4) | on drop; when the timer fires |
| `frame` (collocated) | `SandboxedFrame` | fetches the body, which the API returns as JSON, and assigns its markup to the frame (D-59; embedding contract in `10-security.md`, section 3.10); sizes the frame from a resize observer; switches the colour scheme by attributes on the frame's root and activates the proxied image addresses when remote content is allowed; intercepts link clicks; registers the frame document with `shortcuts`; prints | loaded with metadata, or failed; link activated |
| `editor.rooster` (fallback `editor.squire`) | `IEditorEngine` | 9.1 | format state when it changes, at most 10 per second; dirty edge; save result |
| `calendar-engine` | `SchedulerSurface` | adapter around the wrapped engine (D-110): hands over occurrences, reports finished gestures and clicks. Own gesture modules only if G10 chooses an own surface | once per gesture |
| `transfer` | `IUploadService` | sends files from file input, drop and paste as request bodies, with abort; downloads through anchor elements | progress at most 4 per second per upload; done or failed |
| `browser` | `ITabChannel`, `IBrowserStorage`, `IPageLifecycle` | broadcast channel, Web Lock, visibility and online events, media-query listeners (layout mode, forced colours, reduced motion), clipboard write, document title, time-zone probe | on change only |
| Component library script | library services | theme, custom elements, popovers, toasts | defined by the library |

Whether a parent-side observer and key listener work on a script-less sandboxed frame in every engine, WebKit in particular, is unverified (G12). If they do not, the frame gets a fixed height with inner scrolling, and shortcuts work only after focus leaves the frame with Escape.

### 8.3 Vendored bundles

No package manager fetches JavaScript at build time. Third-party bundles are committed as prebuilt files (D-34).

- Location: `src/Cowlook.UI/wwwroot/vendor/{name}/{version}/`. One version per bundle.
- `vendor.lock.json` in the same project lists every file:

```json
{ "name": "roosterjs", "version": "<pinned by G11>", "license": "MIT",
  "source": "<registry tarball URL>", "licenseFile": "vendor/roosterjs/<version>/LICENSE",
  "files": [ { "path": "vendor/roosterjs/<version>/<bundle file>", "sha256": "<hex>" } ],
  "reviewedBy": "<name>", "reviewedOn": "<date>" }
```

- An MSBuild target recomputes the hashes on every build and fails on a difference, a missing file or a file under `vendor/` that is not listed.
- `scripts/vendor-update.sh` downloads a release into a quarantine directory, prints hashes and the difference to the current version, and changes nothing by itself. A person reviews and commits. Nothing from a bundle is executed during the build.
- Bundles are loaded on first use, as files of the application's own origin (D-49). A bundle in the classic script format is loaded through a script element by its adapter module; whether the pinned editor bundle can instead be imported as a module is checked in G11.
- Vendored: the editor engine and, for R1.2, the calendar engine chosen by G10. Only if G11 demands it: Squire, which additionally needs a sanitising function such as DOMPurify.

### 8.4 Guards

1. Every interop call is inside a try/catch (BL0016). Facades treat a disconnected runtime, a cancelled call and a missing element as normal during navigation and disposal, log anything else, and never throw into a render.
2. Facades are asynchronously disposable. Disposal calls the module's `dispose`, which removes all listeners through one abort controller per instance and stops every callback.
3. Modules return result objects for expected conditions instead of throwing, check that an element is still connected before touching it, and wrap their own calls into .NET in try/catch.
4. Callbacks from JavaScript arrive at `[JSInvokable]` methods of the facade, never of a component; the facade turns them into store calls or command dispatches.

## 9. Editor engine and calendar surface

### 9.1 The editor interface (D-34)

**Today** the engine is `Editor.razor.js`, cowlook's own on the editing commands of the browser, in a frame with a document of its own. It has the toolbar of ui-03 without tables, cleans what
is pasted, swaps the signature, uploads files itself and shows the text dark without saving that. Two rules below do not hold: the text is a string in .NET and an ordinary
member of the draft (rule 1), and the quoted original is part of the text (rule 3).

```csharp
// Cowlook.UI: engine-neutral contract, one implementation per engine
public interface IEditorEngine : IAsyncDisposable
{
    Task AttachAsync(ElementReference host, EditorOptions options);
    Task LoadAsync(EditorContent content);          // by URL (draft body, quoted original) or small inline HTML (signature)
    Task<EditorSaveResult> SaveAsync(EditorSaveRequest request);   // the engine sends the body to the server itself
    Task ExecuteAsync(EditorCommand command, string? argument = null);
    Task SetColorSchemeAsync(EditorColorScheme scheme);            // display only
    Task FocusAsync(EditorFocusTarget target);
    event Action<EditorFormatState>? FormatStateChanged;           // only on change, at most 10 per second
    event Action<bool>? DirtyChanged;                              // edge-triggered
}

// Cowlook.Client.Core: what ComposeStore needs from whatever edits the body
public interface IDraftBodySource
{
    bool IsDirty { get; }
    Task<DraftBodyRevision> FlushAsync(DraftSaveTarget target, CancellationToken ct);
}
```

`ComposeEditor` is the only component that talks to an engine; it implements `IDraftBodySource` for `ComposeStore`. Engines: `RoosterEditorEngine` (R1, provisional), `SquireEditorEngine` (fallback), and `PlainTextEditorEngine`, a text area without script that serves plain-text mode and component tests. The composition root registers one rich engine; the choice is made at build time.

Every engine obeys these rules:

1. `SaveAsync` sends the body to the draft resource from JavaScript, with the version that .NET passes in, and returns only version, size, text length and the ids of inline images. The body never becomes a .NET string.
2. The stored colours are the light ones. Dark mode is a display mapping of the engine and is never part of what is saved (D-34; verified in G11).
3. The quoted original of a reply or forward is not loaded (D-76). The form shows it as an opaque block and the server appends the original when sending. "Edit quoted text" makes the engine load a stricter rendition of the sanitised markup by URL; from then on it is ordinary content. The operator can switch this function off; the command is then hidden.
4. The signature is inserted as a marked block, so that changing the identity can replace it; the marker is defined in `../specs/ui-03-compose-and-identities.md`.
5. Pasted and inserted images are uploaded by the `transfer` module and referenced by URL while editing; the server turns them into inline parts.
6. The engine cleans pasted content, but the server sanitiser remains the authority for everything that is saved or sent (D-34).
7. Toolbar buttons are registry commands. Their checked state comes from `EditorFormatState` in the command context.

Autosave: `ComposeStore` calls `FlushAsync` when the draft is dirty, at the interval of the compose specification, as a single-flight write with the draft's version as precondition. A failed save is retried with back-off and shown as "save failed, retrying"; the content stays in the editor.

### 9.2 The calendar surface interface (D-35)

**Today** no engine is wrapped. `CalendarSurface` with `TimeGrid`, `MonthGrid` and `AgendaList` is cowlook's own; `DayLayout` and `LaneLayout` in `Cowlook.Client.Core` place the events, and `CalendarSurface.razor.js` follows the pointer and
reports a finished gesture with one call. Only the wall-clock times of the server are drawn, so the browser does no arithmetic with zones and every day has 24 hours (`../plan/08-autonomous-decisions.md`, row 25). There is no
`SurfaceModel`; the surface takes days, items and preferences as parameters and reports through `SurfaceActions`.

The contract, that is the model a surface draws and the events it reports, is defined in `../specs/ui-05-calendar.md`, section 18.2 (`SurfaceModel`, `ICalendarSurfaceEvents`, `GestureCommit`). This section fixes how it is hosted. Commands that act on the surface from outside use a small controller interface:

```csharp
public interface ICalendarSurfaceController                   // implemented by the surface
{
    Task ScrollToTimeAsync(TimeOnly time);
    Task FocusAsync(SurfaceFocusTarget target);                // an event or a time slot
    Task BeginMoveModeAsync(string occurrenceKey);             // move or resize with the keyboard (D-44)
}
```

A surface is a Razor component that derives from `CalendarSurfaceBase` in `Cowlook.UI`. The base class declares the parameters `Model` and `Events` and the controller interface. **R1.2 wraps an MIT engine** (EventCalendar or FullCalendar standard, chosen by G10) in `EngineSurface` (D-110). An own `SchedulerSurface` replaces it only if the prototype in G10 wins clearly; the calendar module does not change. The composition root names the component type.

Rules for every surface:

1. It does not call the API, own event data or open dialogs. It draws the model and reports intents.
2. Occurrences arrive expanded from the server (D-26). The calendar module builds the model from `EventWindowCache`, which converts API times, which carry kind and zone (D-41), into wall-clock ranges of the display zone with the grid-time library of `Cowlook.Client.Core`; the surface does no zone arithmetic.
3. A gesture runs in JavaScript and ends in one `GestureCommitted` call (5.5); if the write fails, the model reverts and the event snaps back. The dragged column does not render while a gesture is active.
4. Every change that can be made by dragging can also be made with the pointer alone through the "Change time" dialog, and with the keyboard in move mode (D-44; `ui-05`, section 7.5).
5. Overlap layout, lane packing and week numbers come from the pure libraries, whose fixture suite exists before the surface is built (D-35; fixtures in R12 section 2.11).

## 10. Theme, density and styles

### 10.1 CSS variables

**Today** the tokens are custom properties of `.cl-workspace` in `app.css`, each with its light and its dark value (`light-dark()`). `data-cl-theme` and `data-cl-density` on the same element
choose, and `data-cl-accent` the colour of the frame. No build check looks for literal colours, but one counts the braces of the style sheets.

Layers, names and values are defined in `../specs/ui-01-design-system.md`, sections 3, 4 and 6: Fluent alias tokens on `html`, written by the library's theme service; cowlook's semantic variables `--cl-*` on `body`, with the dark values under `body[data-theme="dark"]`; component variables. This section fixes the mechanism.

- Components use variables only. A build check rejects colour literals outside the token files.
- Layout uses logical properties, so a right-to-left language needs no rewrite.
- Every cowlook-owned component has a `forced-colors` block and honours `prefers-reduced-motion`, because the library has no high-contrast theme and its rules do not reach foreign components (D-36).

### 10.2 Theme: from the settings document to the first paint

The theme choice (light, dark, follow the system) is part of the settings document; the brand colour comes from the configuration (D-36). The library's theme service does the token work, but it keeps its own copy in `localStorage` and prefers it to the attribute in the document. cowlook reconciles the two:

1. The host document carries the choice twice: `<html data-cl-theme-pref="light|dark|system">` for cowlook's own style sheet and `<body data-theme="…" data-theme-color="…">` for the library. A user without a choice, and the sign-in page, get the installation's default.
2. The style sheet paints canvas and splash from `data-cl-theme-pref` with literal colours; `system` is resolved by a media query. The splash uses no library token, so a stale copy cannot flash.
3. The library's start-up script picks its theme in this order: its `localStorage` copy, `data-theme`, the operating system. It writes the alias tokens to `html`, sets `body[data-theme="dark"]` in dark mode and removes the attribute in light mode.
4. Before `AppShell` renders for the first time, `ThemeController` compares the library's choice with `data-cl-theme-pref` and calls the theme service if they differ, for example because the user changed the theme in another browser. The library then updates its copy.
5. After hydration, and whenever the settings document changes elsewhere, the controller compares again; other tabs and browsers follow without a reload.
6. A change by the user is applied through the theme service at once and saved as a settings write (5.5). If the save fails, the theme stays for this session and a toast offers Retry; the next start uses the stored value.
7. In "follow the system" mode the library listens to the system preference and updates the attribute; the controller raises `Changed`.
8. On every change `SandboxedFrame` switches the live frames, unless the user chose "show original colours" for a message (kept per message for the session, not saved) or the setting for a light reading pane is on, and `ComposeEditor` switches the editor's display scheme. In R1 the server only says whether a body can be dark (`meta.darkMode`): messages without colours of their own use the dark canvas, all others stay a light card, and the switch changes the canvas (D-113). Colour mapping by the server follows after R1.0.

If a call into the theme service fails, the controller logs it and the application continues with the theme the library applied. Steps 1 to 4 rest on reading the script of the 5.1.0 package and are unverified in a browser (G12). If the theme cannot be corrected before the first render, the fallback is to clear the library's copy at sign-in.

```csharp
// Cowlook.Client.Core; implemented by ThemeController in Cowlook.UI
public enum ThemeChoice { Light, Dark, System }

public interface IThemeController
{
    ThemeChoice Choice { get; }              // what the user chose
    bool IsDark { get; }                     // effective theme after resolving System
    event Action? Changed;
    ValueTask SetChoiceAsync(ThemeChoice choice, CancellationToken ct = default);
}
```

### 10.3 Density

Density (roomy, cozy, compact) and list text size are settings. `AppShell` writes them as `data-cl-density` and `data-cl-textsize` on its root element; rows take their heights from the variables of `ui-01`, section 6. The same numbers exist once in C# as `DensityMetrics` (`Cowlook.Client.Core`), which supplies the item-size estimate of `Virtualize`, the height of skeleton rows and the page arithmetic of keyboard navigation. A test extracts the custom properties from the compiled style sheet and compares them with `DensityMetrics`. Density applies to cowlook's lists only; library chrome keeps the sizes set once through the library's default values.

### 10.4 SCSS build

The file structure is in `ui-01`, section 10.1. Styles are compiled by an MSBuild task with a bundled Sass compiler (D-36; built in R14's spike). Generated CSS is not committed. Component styles are scoped by CSS isolation; feature projects reach the partials of `Cowlook.UI` through a load path in their compiler configuration. The global style sheet also styles the splash of the host document.

## 11. Localisation and time

1. **Resources.** Each UI library has RESX resources for the labels of its components. `Cowlook.Client.Core` has the resources for text produced by logic. English is the neutral language and German the first translation (D-41). A test fails when a key is missing in either language. The library's own strings are translated by an implementation of its localiser interface over cowlook's resources (R13 section 3).
2. **Culture.** The server chooses the culture from the settings document and hands it over at start-up; `Program.Main` sets it before the first render. That the framework transfers the server culture in this project shape is unverified (G12); the fallback is a `<meta>` value in the host document. Changing the language saves the setting and reloads the application once, because the runtime loads culture data and satellite assemblies at start (R14 section 2.4).
3. **Culture data.** The build ships the data shard that covers the shipped languages (D-41). According to R14 it contains English regions and `de-DE` but not, for example, `de-AT` or `de-CH`; regional formats outside the shard need the next larger shard (about 85 kB more), a build property. It changes only if the language list does (Q7).
4. **Problem text.** The client maps the problem code of an API error to its own resource and falls back to the title sent by the server.
5. **Times.** Every time in the API carries kind and zone (D-41; the four kinds are defined in `09-calendar-and-contacts.md`). Time-zone data stays in the client: the invariant time-zone switch must remain off, and a published-application test resolves `Europe/Berlin`. All conversion and formatting goes through two services in `Cowlook.Client.Core`: `DisplayClock` (display zone from the settings document, current time from `TimeProvider`) and `TimeFormatter` (list dates, relative times, ranges). Components never format a date themselves.
6. **Clock-driven updates.** One minute ticker drives the "now" line and relative times and pauses while the tab is hidden. At local midnight in the display zone the date groups of lists and "today" in the calendar are recalculated (5.4).
7. **Travelling.** At start-up the browser's zone is compared with the display zone; if they differ and the setting asks for it, the user is offered to switch (should).

## 12. Errors, toasts and network loss

### 12.1 Error path

1. API clients turn every non-success response into an `ApiException` carrying the problem details (code, retryable flag, retry delay, account id, trace id, field errors) and every transport failure into a `ConnectivityException`. An answer without a problem document, for example from a proxy, is classified by its status code alone. **Today** `ReadRetryHandler` repeats a read (`GET`, `/query`, `/get`, but not the stream) after 0.5 and 2 seconds if the connection failed or the server was busy; writes are never repeated there. What still failed is loaded again when the stream comes back.
2. Stores and action services catch what they expect and turn it into `LoadState.Failed`, into a reverted write, or into a notification.
3. The command dispatcher catches everything a handler lets through, logs it and shows a toast with the text for the problem code and the trace id.
4. One error boundary surrounds each region (folder pane, list, reading pane, compose, calendar surface, settings page) and each slot. A failed region shows the error state of `ui-01`, section 11.6; the others keep working.
5. Unhandled errors and boundary hits are posted to `diagnostics/client-errors` without content, rate-limited on both sides, unless the installation switched that off.

### 12.2 Reaction by kind of problem

The codes are those of `05`, section 3.10.

| Code | Reaction |
|---|---|
| `unauthenticated` | session end (12.4) |
| `principal-changed` | full reload: another person signed in in another tab |
| `csrf-rejected`, `permission-denied` | toast and log; the first is a defect or a proxy fault |
| `feature-disabled`, `unsupported-by-account` | toast; reload session and account, whose flags are stale |
| `not-found`, for a known entity | remove it from the caches; the pane shows "no longer available" |
| `account-needs-auth`, `account-unavailable` | banner on the account with the action its connection state names |
| `state-mismatch`, `conflict` | 5.5 |
| `validation-failed` | field errors in the form, focus on the first invalid field |
| `over-quota`, `limit-exceeded`, `payload-too-large`, `message-too-large`, `too-many-recipients` | dialog that names the limit |
| `rate-limited`, `queue-full`, `server-busy` | reads are retried once after the stated delay; writes show "try again in n seconds" |
| `provider-unreachable`, `provider-busy` | writes revert with Retry (5.5); reads keep showing stale data with a banner on the account |
| `not-confirmed` | 5.5: repeat, then Retry |
| `send-outcome-unknown` on an outbox item | shown in the outbox as unknown; the user decides (D-18) |
| `api-version-unsupported` | blocks further use until the reload (12.5) |
| any other code | acts on the status class and the retryable flag |

Codes of rules, sending and calendar are handled in the module specifications.

### 12.3 Toasts

`ToastHost` implements `IToastService`. `NotificationStore` holds the queue.

- Placement, number, life time and announcement: `../specs/ui-01-design-system.md`, section 11.4. Further toasts wait; identical messages collapse into one with a counter.
- `mail.undo` runs the latest undo entry while it is valid (the ten latest, for 10 minutes; *Proposed*), also after its toast has gone.
- An error that blocks the user is a dialog, not a toast.

### 12.4 Network loss and session end

**Today** there are two states: connected, or a note in the header that the connection is lost. When the session ends, the tab drops everything and goes to `/signed-out` with the
reason. There is no overlay, so what was typed in the last seconds before is lost.

`ConnectivityStore` derives its state from the event stream, from the outcome of API calls and, as a hint only, from the browser's online flag.

| State | Entered when | Behaviour |
|---|---|---|
| `Online` | stream open | normal |
| `Degraded` | stream down, API calls succeed | writes allowed; polling of 5.6 rule 7; a quiet note in the status line instead of the banner |
| `Offline` | stream down and the last API call failed on transport | banner "Connection lost, reconnecting" with "Retry now" after 5 seconds; commands that write are disabled; loaded lists and opened items stay readable; a body that was not loaded shows "not available without a connection" |
| `SessionEnded` | a 401, a 403 without a problem document (in-stack proxy), or the stream's session-ended event | below |

While offline, typing in a draft continues. Autosave retries with back-off, Send is disabled, and the `beforeunload` prompt protects the draft. Nothing is written to browser storage. A write whose response was lost is repeated (5.5). When the stream is back, the comparison of the state vector refreshes what changed, visible loads that had failed are requested again, and "Connection restored" is announced.

**Session end.** The server decides when a session is over and says why (`03-authentication-and-sessions.md`, sections 3.1 and 3.7). The client reacts:

1. The refresh loop and all API calls stop. An opaque overlay covers the shell and the message of the end reason is shown, so no mail content remains visible.
2. The client drops its state at once when there is no unsaved work (4.5 rule 4), and also, whatever is unsaved, when the reason is `signed-out`, `identity-changed` or `mailbox-unavailable`. It then navigates to the sign-in entry, or for `signed-out` and `mailbox-unavailable` to the signed-out page, because the sign-in entry would lead straight back to mailcow's login.
3. Otherwise the overlay offers "Sign in again", which opens the sign-in entry in a new tab. The waiting tab keeps draft, form and upload list in memory. With mailcow's OAuth2 login the new tab costs a confirmation click, plus a mailcow login if that session is gone too. The waiting tab probes `GET session` when it regains focus, on `session-restored` from the tab channel, and every 15 seconds.
4. If the probe reports the same principal, the overlay closes, the stream reconnects, the draft is saved and a dirty form can be saved as if nothing had happened; its version precondition still protects against a change made meanwhile. A different principal causes a full reload.
5. After 10 minutes without a valid session the state is dropped as in step 2 (*Proposed*; a constant, not a configuration value). A running upload whose request was refused is started again after step 4.
6. An explicit sign-out always drops the state at once, in every tab (5.7), and the browser goes to the address in the answer of the sign-out call.

### 12.5 Version skew

**Today** the id is sent and the client ignores it.

Every API response carries the server build id. If it differs from the client's own, a banner offers "Reload to update"; the client reloads by itself when no unsaved work exists and the tab is hidden or has been idle for a minute.

## 13. Performance and memory budgets

### 13.1 First load (D-31)

The budget is 4.5 MiB (4,718,592 bytes) of Brotli-compressed files for a cold start up to the first painted message list of the default route. Counted: runtime, all client assemblies (none is lazy in R1), culture and time-zone data, the component library's script and stylesheet, cowlook's stylesheets and start-up modules. Not counted and limited separately: the editor bundle (0.25 MiB, fetched on first compose or when idle).

| Group | Sub-budget (*Proposed*) | Basis |
|---|---|---|
| .NET runtime, framework assemblies, culture and time-zone data | 2.65 MiB | 2.57 MiB measured with authentication and JSON client (R14) |
| Component library with the framework assemblies it pulls in, script, stylesheet, trimmed icons | 0.75 MiB | about 0.7 MiB more than the same application without the library, 34 component types (R13) |
| cowlook assemblies (eight projects) | 0.80 MiB | not measured |
| cowlook stylesheets and start-up modules | 0.10 MiB | not measured |
| Reserve | 0.20 MiB | |

Measured basis (D-31): a four-page application with 34 library component types loads about 3.4 MB (3.26 MiB) at first visit. Roughly 1.2 MiB remain for the last three rows. The sub-budgets are replaced by measurements at the first vertical slice. If eight cowlook assemblies do not fit, lazy loading of Calendar and Settings (after G12) or relinking in CI needs a new decision. CI measures twice:

1. **Static.** After the Release publish of `Cowlook.Server` a check sums the compressed files of the start-up set per group, prints the table with the difference to the last build of the main branch, and fails above the total.
2. **Observed.** The end-to-end cold-start test records every response until the mark `cl:first-list-paint`, sums the transferred bytes, fails above the same total, and fails if the editor bundle was requested. This catches accidental eager loading.

### 13.2 Time and interaction budgets

All values are *Proposed* and unmeasured.

| Scenario | Budget | Validated by |
|---|---|---|
| Cold start to interactive, desktop, broadband | 3 s; 1.5 s with cached files (R14 section 3.4) | end-to-end marks |
| Message list over 50,000 rows: scrolling | no blank viewport longer than 100 ms; window served within 300 ms on a local network | G13 |
| Selection or flag change to paint | 50 ms | G13 |
| Held arrow key in the list | at least 20 rows per second, ending on the right row | G13 |
| Opening a cached conversation | header and cards within 100 ms; the body when the browser has fetched it | end-to-end marks |
| Calendar: layout, paint, drag and resize | `../specs/ui-05-calendar.md`, section 19 | G10 |
| Interop calls of any module | at most 10 per second sustained | counter in the facades, end to end |

Marks set by the client: `cl:boot`, `cl:runtime`, `cl:shell`, `cl:bootstrap`, `cl:first-list-paint`, `cl:interactive`. The end-to-end job reads them through the browser's performance interface, stores them as artefacts, warns above a budget and fails above twice the budget, because CI hardware is noisy.

### 13.3 Memory

The bounds of 5.2 apply, plus at most 20 live frames per conversation and 10 open drafts. *Proposed* ceilings after a soak run: 150 MB managed heap and 384 MB WebAssembly memory (R14 reports 256 to 512 MB as the recommended range). A nightly soak test scrolls 50,000 synthetic rows, opens 200 messages, walks 52 calendar weeks and switches modules 100 times. It reads heap and cache sizes through a diagnostics command that exists only in test builds and asserts the ceilings and that every cache is back within its bound.

## 14. Accessibility architecture

WCAG 2.2 AA is the target for cowlook-owned components (D-44). The architecture provides four mechanisms; widget details are in the UI specifications.

### 14.1 Focus management

1. `IFocusService` is the only way logic moves focus: `FocusRegion(id)`, `Focus(target)`, `Capture()` and `Restore(token)`.
2. Opening a dialog, drawer or menu captures the focused element; closing restores it. If that element is gone (a deleted row), focus goes to the element chosen by the "after move or delete" setting, else to the region.
3. After a route change that switches module, focus goes to the main region of the module. A change inside a module leaves focus where it is.
4. Fully rendered groups (command bar, tab lists, chips) use roving tabindex, handled in JavaScript. Virtualised widgets (message list, folder tree) keep focus on their container and name the active row with `aria-activedescendant` while it is rendered, so focus cannot be lost when a row is recycled; `aria-setsize` and `aria-posinset` give the position.
5. Buttons inside list rows are not tab stops; each duplicates a command reachable by shortcut and context menu.
6. `IAnnouncer` writes to a polite and an assertive live region in `AppShell` and coalesces messages (new mail, sync status, results of commands, range changes in the calendar).

### 14.2 Region cycling

Regions are elements with `data-cl-region`. Their list, their order and the keys belong to `../specs/ui-01-design-system.md`, sections 12.1 and 12.2; the order follows Outlook on the web and differs from the document order, so it is data of the `regions` module and not derived from the page. The module handles the keys entirely in JavaScript: it remembers the last focused element of each region, skips hidden regions, and tells .NET only that the active region changed. Key events inside a mail frame reach the same handlers through the registered frame document (8.2); Escape in a frame returns focus to the list.

### 14.3 Roles of the main widgets

| Widget | Roles and names | Keyboard model |
|---|---|---|
| Shell | `banner` containing `search`; `navigation` for the module rail; labelled regions for folder pane and message list; `main` for reading pane or calendar surface | region cycling |
| Command bar | `tablist`, `tab`, `tabpanel`; the panel is a `toolbar` with labelled groups; a split button is a button plus a menu button | one tab stop; arrows, Home, End; Alt+Down opens a split button |
| Folder tree | `tree`, `treeitem` with level, expanded and selected state; the name includes the unread count | arrows, Home, End, type-ahead, Enter opens, F2 renames |
| Message list | `listbox` with `option` rows and multi-selection in the multi-row layout, `grid` in the single-row layout (R11 section 2.9); the row name gives unread state, sender, subject, time and flags | arrows, Shift for ranges, Ctrl+A, Space, Enter, Delete |
| Reading pane | subject as heading; each message an `article`; an action `toolbar`; the body in a titled frame | Tab order; Escape returns to the list |
| Splitter | `separator` with value, minimum, maximum and controlled pane | arrows, Enter, Home, End |
| Dialogs | `dialog`, modal, labelled by the title | focus trap, Escape, focus returns to the opener |
| Recipient picker | `combobox` with a `listbox` popup; chips as list items with remove buttons | Down opens, Enter accepts, Backspace removes the last chip |
| Toasts, sync status | `status`; blocking problems are dialogs | reachable by region cycling |
| Scheduler | every event is focusable and named with title, time range, calendar, show-as, recurrence and response; month view and month navigator are `grid`s | one tab stop (a slot cursor follows after R1); details in `../specs/ui-05-calendar.md`, section 16 |

How group headers and expanded conversations are exposed in a flattened, virtualised list (header options inside the listbox, or the tree-grid pattern) is unverified with screen readers. `MessageList` therefore produces roles through one row-semantics class, and G13 is tested with a screen reader before the choice is fixed.

### 14.4 Further rules

- Every drag has a command that works by keyboard and with a pointer without dragging (D-44, WCAG 2.5.7): move messages ("Move to"), reorder folders and calendars ("Move up", "Move down"), resize panes (size presets), move and resize events ("Change time"), move recipients between fields ("Move to Cc").
- Colour as a cue, target size, focus ring, forced colours: `ui-01`, sections 5.6, 9.2 and 12.4.

### 14.5 Verification

Component tests assert roles, names and key handlers. The end-to-end job runs an automated accessibility scan on the mail, compose, calendar and settings screens in light and dark, and a keyboard-only walk through each main flow. Screen-reader checks are manual at each milestone.

## 15. Testing and debugging

### 15.1 Test layers

This table refines the levels of `../plan/04-test-strategy.md` for the client. **Today** the services are tested without a browser, against fakes and against the real server;
there are no component, visual or soak tests.

| Layer | Runs on | Covers |
|---|---|---|
| Logic (`Cowlook.Client.Core.Tests`, xUnit v3) | server runtime | stores and reducers; `FlatIndexMap` and windowed sources against a fake API; `RefreshCoordinator` against a scripted event stream; pending-write projection; command predicate matrix; shortcut conflicts; `AppLocation` round trips; time formatting; calendar layout and grid-time fixtures, some of them property-based (R12 section 2.11) |
| Contract (server integration tests) | server runtime, in-process host | the typed API clients against the real endpoints with fake providers; JSON round trips; tolerance for unknown enum values |
| Component (bUnit) | server runtime | markup, roles, key handlers; loading, empty and failed states of every cowlook-owned component; snapshots of all wrappers; facades against a fake JavaScript runtime |
| Architecture | server runtime | dependency rules of 3.2, banned APIs, resource keys in both languages, icon catalogue complete, vendored hashes |
| Publish | publish output | first-load budget (13.1), time-zone and culture data present |
| End to end (Playwright) | Chromium, Firefox and WebKit from the pinned browser container | main flows against the in-process host on a real port with fake providers; the JavaScript modules through a test page; accessibility scan; performance marks; the checks of G12 kept as permanent tests |
| Visual | same, Chromium | screenshots of mail, compose, calendar and settings at three widths, light and dark, three densities; compared with a threshold |
| Soak (nightly) | Chromium | memory bounds (13.3) |

### 15.2 Notes per layer

- **Stores on the server runtime.** `Cowlook.Client.Core` has no browser dependency, so tests construct stores with fakes: an in-memory API, a scripted `IEventStream`, a fake time provider, recording implementations of `INavigator`, `IToastService` and `IFocusService`. Breakpoints work in the ordinary debugger.
- **Components.** bUnit renders the light DOM only: a library web component appears as its tag with attributes, not with its inner structure. Tests of wrappers therefore assert parameters and events; visual effects are covered end to end. Every wrapper has a snapshot so that a library upgrade shows up as a difference.
- **JavaScript modules** have no test runner of their own, because there is no Node.js. A test page served only by the test host loads each module, and Playwright drives it.
- **Visual tests** run only in the pinned browser container, which also pins the fonts, so reference images are stable. Reference images live beside the tests.
- **Fake providers** produce deterministic mailboxes, including one with 50,000 messages, so that end-to-end runs need no mail server.

### 15.3 Limits of the dev container and how to work around them

| Limit | Workaround |
|---|---|
| The dev container has no browser and none of the libraries one needs (R14 section 2.10). | Playwright connects to a browser container (D-42). For manual testing the developer opens the forwarded port in the host's browser. |
| Debugging client-side C# is documented as unsupported for WSL and remote containers; whether the companion extension works here is unverified (R14). | Logic is debugged in the logic tests. Components are debugged in the workbench (below). The client logs structured messages to the browser console and, for errors, to `diagnostics/client-errors`. Playwright traces and videos are kept as CI artefacts. |
| File watching uses polling; the Sass watcher does not support WebAssembly projects (R14 section 2.9). | Styles are compiled on build; hot reload is used for C# and Razor only. |
| Debug builds load about 22 MB of untrimmed icon assemblies (R13). | Accepted in R1. If start-up in development hurts, the catalogue is fed from a generated subset; call sites do not change. |

**Component workbench** (*Proposed*): a development-only host under `tests/` renders single cowlook components with fake stores under interactive server rendering. Breakpoints in components then work with the ordinary debugger, and the visual tests can target one component. The workbench is never part of the image. It is the reason for rule 2 of 8.1 and rule 6 of 3.2.

## 16. Acceptance criteria

1. Architecture tests prove the rules of 3.2: `Cowlook.Client.Core` references no Razor, interop or component-library assembly; no feature library references another; no client project references a server-side project. The mail library builds and its reading pane works when no slot content is registered.
2. A Release publish stays within 4.5 MiB Brotli for the first load; the build fails above it. The observed cold start stays within the same total and does not request the editor bundle.
3. A cold start of the default route issues exactly one bootstrap call and opens exactly one event stream; folder tree and first list window render without a further API call.
4. Every route of 4.4 renders its target after a cold start and after a sign-in redirect. An unknown or foreign id produces the pane-level empty state, not an error page.
5. `RefreshCoordinator` tests pass for lost, duplicated and reordered events, reconnects, a purge on the server, a change during a running request and a silent stream. After each the stores equal those of a fresh start.
6. Pending-write tests pass for every row of the outcome table in 5.5 and for data arriving during a pending write; a moved row never reappears before the list was asked again. At no point does an entity cache contain an unconfirmed value.
7. With 50,000 synthetic messages the client holds at most 5,000 summaries and 3,000 positions per list, and the DOM holds at most the configured maximum of rows.
8. A command added to a surface definition appears in the command bar, its overflow, the context menu and the shortcut overlay without a component change. Every command has a label in English and German, a mapped icon and no chord conflict.
9. Single-letter shortcuts do not fire while focus is in a native input, a library input, or the editor; they do fire when focus is inside a mail frame.
10. During a pointer drag, scrolling and typing in the editor no interop call reaches .NET; a complete drag gesture produces at most two.
11. The .NET HTTP client never requests a message body, an attachment or a draft body; a test handler fails the run if it does.
12. A vendored file that differs from `vendor.lock.json`, or an unlisted file under `vendor/`, fails the build.
13. For a principal whose stored theme is dark, the first paint is dark, in an unused browser profile and in one whose library copy says light. A theme change in one tab reaches a second tab within two seconds and a second browser at its next start.
14. Switching density changes row heights without a reload; the compiled density variables equal `DensityMetrics`.
15. Every resource key exists in English and German. Changing the language reloads once. `Europe/Berlin` resolves in the published application. Date groups change at local midnight of the display zone.
16. With the network cut, the banner appears after 5 seconds, commands that write are disabled and typing in a draft continues. After reconnection the state vector is compared, the draft is saved and the banner disappears.
17. When the session ends, no mail content is visible within 5 seconds. After the same principal has signed in again in another tab, a dirty draft and a dirty event form are still present and can be saved; for a different principal the application reloads.
18. Signing out in one tab closes all tabs of the same browser. A draft open in two tabs can be edited in both; the second save of a stale version shows the conflict bar.
19. An exception thrown inside the reading pane leaves folder pane and list usable and is reported once.
20. A changed server build id leads to the reload banner, and to an automatic reload only when no unsaved work exists.
21. The accessibility scan reports no serious or critical finding on the four main screens in light and dark; region cycling visits all regions and returns to the previously focused element; every drag has a working equivalent by keyboard and by pointer.
22. Each cowlook-owned component of 7.4 has component tests for its loading, empty and failed states.
23. The outcomes of G10 to G13 are recorded before the scheduler surface, the compose editor, the reading pane and the message list are built on them.

## 17. Needs from the API

`05-unified-api.md` serves them: bootstrap and session probe (5.1), stream and state vector (6), windows with groups and coverage (3.7), renditions and image addresses (5.5, 5.7), uploads (5.7), drafts and seeds (5.8), outbox (5.9), settings (5.13), occurrence windows and the event write model (5.15), problem codes (3.10), the build id on every answer (3.3). The host document of 4.1 is rendered by `Cowlook.Server`.

## 18. Needs from storage

`06-data-model-and-storage.md` serves them: the settings document with its version (4.10), counters per type for the state vector (4.7), groups and conversations computed when asked (8.3), the outbox kept for seven days (9.1). Client errors are not stored; they go to the structured log.

## 19. Configuration needs

Answered in `12-configuration-and-operations.md`. What the client needs reaches it through the host document or the bootstrap payload, never through a file the browser reads.

1. Brand colour, product name, logo: `Ui:BrandColor`, `Ui:ProductName`, `Ui:BrandingDirectory`.
2. Defaults for users who have not chosen: `Ui:UserDefaults`.
3. Languages: `Ui:Cultures`, `Ui:DefaultCulture`. The culture-data shard is a build property.
4. Ping interval of the event stream: `Sync:Events:HeartbeatInterval`.
5. Limits shown to the user: `Hosting:MaxUploadSize`, `Send:MaxUndoInterval` and the limits of the mail server.
6. Client error reports: `Features:ClientErrorReports`.
7. The grace period after a session end (12.4) and
8. the automatic reload after an upgrade (12.5) are constants.
9. Per back end `Identities:AllowFreeFormFrom` and `RemoteContent:*`; the client receives them as capability flags and features.
10. Links: `Ui:HelpUrl`, `Ui:SupportUrl`, `Links:*`.

## 20. Open issues and conflicts

| # | Relates to | Issue |
|---|---|---|
| 1 | G12 | Unverified in this project shape: the early bootstrap call from an initializer, the culture hand-over, the theme sequence of 10.2, and listeners and observers of the parent on a script-less frame in WebKit. Fallbacks are named in 4.2, 8.2, 10.2 and section 11. |
| 2 | G13 | Fixed heights per density are the estimate; rows may grow with enlarged text. The list prototype measures the cost and settles anchor restoring and the roles of group headers (5.4, 14.3). |
| 3 | D-31 | The size of cowlook's own assemblies is not measured (13.1). |
| 4 | Not decided | Behaviour with several tabs (5.7), the slot shape (3.3), the grace period after a session end (12.4) and the time budgets of 13.2 are *Proposed*. |
| 5 | Q7 | English and German: the small culture-data shard has no Austrian or Swiss formats (section 11). |
