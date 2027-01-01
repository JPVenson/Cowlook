# 09 - Calendar and contacts

> cowlook | architecture | 2026-12-28 | status: draft v2, reduced to the scope of R1; built, with tasks and contacts beyond it

### State of the implementation, 2026-12-28 (WP-401 to WP-405, WP-410, WP-411)

Calendars, tasks, contacts, invitations and reminders work from the calendar server to the API and are checked with SOGo (G4) and Radicale. A line that begins
with **Today** says how the code differs from the section around it.

| Part | Today |
|---|---|
| `Cowlook.Core/Calendar`, `Cowlook.Core/Contacts`, `Cowlook.Core/Providers` | neutral model, interfaces, occurrence builder; NodaTime types |
| `Cowlook.Providers.Dav` | client, providers, line model with parser and editors, recurrence, zones. The quirks of 4.5 are the record `DavProfile` here, chosen with `DavDialect.Sogo` or `Generic`, and not in `Cowlook.Providers.Mailcow` |
| `Cowlook.Server/Services/Groupware` | engine and actors (9), reader (9.2), writer (9.3), invitations (10), reminders (11), calendars, events, tasks, contacts, suggestions |
| Tasks and contacts | `../specs/ui-06-tasks-and-people.md`; endpoints in 05, 5.17 and 5.21 |
| Not built | Digest and Bearer, second rules and `EXRULE` (marked, not expanded), RDATE with a period (only its start counts) |

This document specifies the server side of calendars, events, invitations, reminders and contacts. What R1 contains is fixed in `../plan/00-r1-core.md`: calendars and invitations belong to delivery **R1.2**, recipient suggestions (13) to **R1.0**; whatever comes later is marked "after R1", R2, R3 or "in-stack, on demand" (D-118). It applies D-25 to D-27 as narrowed by D-107, D-111 and D-114, and builds on D-10 (temporary app password), D-14 (providers and capability flags), D-16 (activation), D-24 and D-61 (ids) and D-41 (times).

Neighbouring documents: the user interface is `../specs/ui-05-calendar.md`; the Microsoft Graph provider is `13-microsoft-graph-provider.md`; the conventions shared by all providers, the account actor and its work classes are `04-providers-and-mail-sync.md`. Endpoints and the fields of events on the wire are defined in document 05, tables in 06, configuration keys in 12.

Evidence status. Statements about SOGo and mailcow were read in their source code and checked by a second reader (`../research/VERIFICATION.md`). G4 has executed the central ones; its result in `../plan/03-spikes.md` says which, and what is still open. "(G3)", "(G4)" and "(G9)" name the spikes. Numbers are constants with provisional values unless the text names a configuration key. C# fragments are sketches.

## 1. Requirements covered

| Requirement | Where in this document |
|---|---|
| REQ-CAL-01 (calendar module, server side) | 6, 8, 11 |
| REQ-CAL-02 (one or many calendars from the connected servers) | 3, 4, 5, 9; calendars of all accounts are served by one window query (8.4) |
| REQ-IMP-08 (calendar editing, recurrence, reminders) | 7, 8.7, 9.3, 9.4, 11 |
| REQ-IMP-09 (invitations; responding is must, D-77) | 10 |
| REQ-IMP-07 (recipient auto-complete, contacts) | 13 |
| REQ-CONN-01, REQ-CONN-02, REQ-CONN-03 | 4 (R2); 14.1 (R3); 3, 6, 13.4 |
| REQ-ARCH-02, REQ-ARCH-03, REQ-ARCH-04 | 3, 9 |
| REQ-DEP-01, REQ-IMP-11 (SOGo replacement, parity) | 5, 11, 12, 13.2 |
| REQ-AUTH-01, REQ-AUTH-02 | 4.2, 5.1 |
| REQ-IMP-04 (hostile content), calendar part only | 8.3, 10.2 |
| REQ-IMP-05 (near-real-time) | 9.1 |
| REQ-IMP-06 (per-user settings on the server) | 11.3 |

## 2. Scope, releases and placement

### 2.1 Features and releases

The tier inside R1.2 (must or should) is set by `../specs/ui-05-calendar.md`, section 20.

| Feature | Release |
|---|---|
| Suggestions from sent mail; address books and the global address book, read-only | R1.0 (address books *should*, at the latest with the DAV client of R1.2) |
| CalDAV against SOGo's public endpoint with the account's temporary app password: calendars, events, recurrence, exceptions, time zones | R1.2 |
| Create, change and delete events; "this occurrence", "whole series", *should:* "this and following" (8.7) | R1.2 |
| Invitations read when the message is opened; answers from mail and calendar; meetings organised with SOGo sending the mail | R1.2 |
| Reminder feed with snooze and dismiss for open clients; per-user calendar metadata (colour, order, visibility) | R1.2 |
| Calendars the account already subscribed to on SOGo, including group calendars; the notice about web calendars (12) | R1.2 |
| Creating, renaming and deleting calendars; subscribed web calendars, import of `.ics` files, opening a colleague's calendar, free/busy, categories, search in events, HTML descriptions | after R1 (D-114) |
| Generic CalDAV and CardDAV servers; organiser mail and replies sent by cowlook (mode `client`) | R2 (WP-503) |
| SOGo's trusted user header (in-stack) | on demand (D-118, WP-590) |
| Calendars, contacts and directory through Microsoft Graph | R3 |
| Tasks | built (WP-405, WP-412), although planned for later |
| Proposing a new time and taking over such a proposal | built (WP-410), although planned for later (10.4a) |
| E-mail reminders (**today** built for events at SOGo), birthday and holiday calendars (**today** built, `../specs/ui-05-calendar.md`, 3.6), adding attachments, managing shares, notifications while no client is open | later |
| Contact editing and a contacts module | built (WP-403, WP-412), although not scheduled (Q6) |

### 2.2 Placement in the solution (D-54)

| Project | Holds, for this document |
|---|---|
| `Cowlook.Contracts` | `CalendarCapabilities`, `CalendarLimits`, `SchedulingMode`, `TimeKind` and the API data types of document 05 |
| `Cowlook.Text` | `RecurrenceText`: the plain-language sentence for a recurrence in every shipped language (D-63), used by the client and, from R2, by invitation mail |
| `Cowlook.Core` | neutral model (6), provider interfaces (3), calendar service (commands, conflicts), calendar and contact synchronisation, occurrence builder, invitation service, reminder feed, suggestion index |
| `Cowlook.Providers.Dav` | `DavClient`, CalDAV and CardDAV providers, quirk profiles, the iCalendar and vCard line model with patcher, parser and iTIP builder, the implementations of `IRecurrenceExpander` and `ITimeZoneCatalog` |
| `Cowlook.Providers.Mailcow` | SOGo dialect: URL layout and quirk profile |
| `Cowlook.Providers.Imap` | the flag "has invitation" from mail synchronisation (document 04), fetch of a calendar part |
| `Cowlook.Rendering` | after R1: sanitising of HTML descriptions of events (D-45), MIME composition of invitation mail |
| `Cowlook.Providers.Graph` | the R3 provider (document 13) |

`Cowlook.Core` references no HTTP or XML DAV type (D-54); of libraries it references NodaTime only. `Cowlook.Providers.Mailcow` references `Cowlook.Providers.Dav` (D-63) and plugs into it through `DavQuirkProfile`. NodaTime is the date and zone library of the server projects, while `Cowlook.Contracts` uses only base-library types so that the WebAssembly client does not download it.

## 3. Provider interfaces and capability flags

### 3.1 Conventions

The calendar, contacts and directory providers are members of the provider set that document 04 defines per active account (D-14) and follow its rules: asynchronous methods, immutable snapshots, opaque remote keys, credentials requested from the credential provider for every connection, failures reported as `ProviderException` with a kind from its taxonomy, and read access to the cache only through a view the engine passes in.

### 3.2 Calendar provider

**Today** the provider moves whole texts and knows no commands. `ICollectionProvider` has `SyncAsync`, `FetchAsync`, `CreateAsync`, `UpdateAsync` and `DeleteAsync` for
calendars and address books alike; `ICalendarProvider` adds listing, creating, changing and deleting calendars and the range query. One provider serves
calendars and task lists; `Contents` says what a collection holds. A pure editor, `ICalendarObjectEditor`, turns a change into a new text (8.7), and the
calendar service combines the two. A write ends as `Applied`, `Conflict`, `Gone`, `AlreadyExists` or `Unconfirmed`: with the last one the connection broke, the object
has changed since, and the caller compares.

```csharp
namespace Cowlook.Core.Calendars;

public interface ICalendarProvider
{
    CalendarBackEndInfo Info { get; }

    // Collections. The list is also the cheap change probe (ChangeMarker).
    Task<IReadOnlyList<RemoteCalendar>> ListCalendarsAsync(CancellationToken ct);
    Task<RemoteCalendar> UpdateCalendarAsync(string calendarKey, CalendarPatch patch, CancellationToken ct);  // R1: colour only

    // Synchronisation of one collection. Batches may repeat items; the last batch carries the new checkpoint.
    IAsyncEnumerable<ObjectBatch> SyncAsync(ObjectSyncRequest request, CancellationToken ct);
    Task<IReadOnlyList<RemoteObject>> QueryRangeAsync(string calendarKey,
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken ct);

    // Writes. One command, one confirmed result (D-18).
    Task<CommandResult> ApplyAsync(CalendarCommand command, RemoteObject? current, CancellationToken ct);
}

// The provider compares the keys and versions on the server with those in the cache (5.3) and needs to see the latter.
// The view is implemented by the engine over the store, like ICachedFolderView for mail (04, 3.2).
public sealed record ObjectSyncRequest(string CollectionKey, SyncCheckpoint? Checkpoint,
    bool CompareAll,                           // compare versions even when the change marker is unchanged (5.3)
    ICachedObjectView Cache);

public interface ICachedObjectView
{
    IAsyncEnumerable<CachedObjectVersion> ReadAsync(CancellationToken ct);   // every object of the collection
}

public sealed record CachedObjectVersion(string Key, string? Version);

public sealed record CalendarBackEndInfo(
    SchedulingModes Scheduling,                // one mode per direction (D-27, 10.1)
    InboundScheduling Inbound,                 // BackEnd (Graph) or Cowlook: who applies scheduling mail that arrives (10.3)
    ExpansionMode Expansion,                   // Local: cowlook expands; Server: the provider delivers occurrences
    IReadOnlyList<string> OrganizerAddresses,  // addresses that can organise a meeting; on SOGo exactly one (10.7)
    IReadOnlyList<string> UserAddresses,       // addresses the back end recognises as this user in an attendee list
    bool SupportsFreeBusy, bool SupportsSharing);  // both false in R1

public enum SchedulingMode { Server, Client, None }
public sealed record SchedulingModes(SchedulingMode OrganizerMail, SchedulingMode Replies);

public sealed record RemoteCalendar(
    string Key, string Name, string? Description, string? Color, string? OwnerAddress,
    CalendarAccess Access,                     // Owner, ReadWrite, ReadOnly, FreeBusyOnly
    CalendarKind Kind,                         // Own, SharedWithMe, Subscription
    CalendarCapabilities Capabilities, CalendarLimits Limits,
    string? ChangeMarker);                     // opaque; differs when the content may have changed

public sealed record RemoteObject(string Key, string? Version, PayloadFormat Format, string Raw);

public sealed record ObjectBatch(
    IReadOnlyList<RemoteObject> Upserts, IReadOnlyList<string> RemovedKeys,
    IReadOnlyList<RemoteOccurrence>? Occurrences,  // only with ExpansionMode.Server
    SyncCheckpoint? Checkpoint);                   // the type of document 04, stored verbatim

public sealed record CommandResult(
    CommandOutcome Outcome,                    // Applied, Conflict, Gone
    IReadOnlyList<RemoteObject> Confirmed,     // Applied: state read back; Conflict: the current remote state
    IReadOnlyList<string> RemovedKeys,
    IReadOnlyList<OutgoingItip> Outgoing);     // mode Client only: messages cowlook must send
```

`PayloadFormat` is `ICalendar`, `VCard` or `GraphJson`. A provider translates each neutral command (8.7) into its protocol: the DAV provider patches the raw resource (7), the Graph provider issues its own calls. `current` is the cached state the command was built against; the provider uses its `Version` as the write precondition. A failed precondition is a result (`Conflict`), not an exception, because the calendar service resolves it (9.4).

After R1 follow creating, renaming and deleting calendars and two optional interfaces: free/busy (`GetFreeBusyAsync` for a list of addresses and a window) and sharing (list the calendars a colleague shares, subscribe to one, read and set grants).

### 3.3 Per-calendar capability flags

The flags are per calendar, not per account, because access rights and collection properties differ inside one account (D-14). The user interface hides or disables what a calendar cannot do.

```csharp
[Flags]
public enum CalendarCapabilities : long
{
    None = 0,
    WriteEvents         = 1 << 0,   // create, change, delete events
    ManageCalendar      = 1 << 1,   // rename, delete, description
    ServerColor         = 1 << 2,   // a free RGB colour is stored on the server
    FloatingTimes       = 1 << 3,
    FreeFormRecurrence  = 1 << 4,   // any RRULE; otherwise only the six patterns of 8.6
    ExtraDates          = 1 << 5,   // RDATE
    EmailReminders      = 1 << 6,
    ShowAsExtended      = 1 << 7,   // tentative, out of office, working elsewhere
    Classification      = 1 << 8,
    Categories          = 1 << 9,
    Attendees           = 1 << 10,  // off when nobody sends organiser mail, and on calendars of other users (10.7)
    FreeBusyLookup      = 1 << 11,
    Attachments         = 1 << 12,
    ProposeNewTime      = 1 << 13,
    HtmlDescription     = 1 << 14,
    ServerReminderState = 1 << 15,  // snooze and dismiss are stored by the back end
    SchedulingMessage   = 1 << 16,  // in mode Server the back end takes a message for answers and cancellations (rule below)
    Sharing             = 1 << 17
}

public sealed record CalendarLimits(int MaxReminders, int? MaxResourceBytes, int? MaxAttendees);
```

| Source | Flags (provisional) | Limits |
|---|---|---|
| SOGo calendar, write privilege | `WriteEvents`, `ServerColor`, `FreeFormRecurrence`, `ExtraDates`, `Classification`; for the owner also `Attendees`. After R1 `ManageCalendar`, `Categories`, `FreeBusyLookup` and `Sharing` | `MaxReminders` unlimited (int.MaxValue) |
| SOGo calendar, read privilege only | none of the write flags | |
| Generic CalDAV (R2) | from privileges, `supported-calendar-component-set` and the quirk profile | `max-resource-size` when advertised |
| ICS subscription (after R1) | `None` | |
| Microsoft Graph (R3) | `WriteEvents` by `canEdit`, `ShowAsExtended`, `Classification`, `Categories`, `Attendees`, `Attachments`, `HtmlDescription`, `ServerReminderState`, `SchedulingMessage`; no `FloatingTimes`, no `FreeFormRecurrence`, no `ProposeNewTime` (later) | `MaxReminders = 1` |

On SOGo four flags are off for a reason: `FloatingTimes`, because SOGo stores floating times as UTC (5.4); `SchedulingMessage`, because SOGo's own mail has neither a place for a message nor a choice of recipients (10.1); `ShowAsExtended`, because SOGo models only opaque and transparent; and `EmailReminders`, because cowlook does not create them. Existing show-as values, categories and e-mail reminders are preserved.

**Messages and recipients.** What a request may carry follows from the scheduling mode of its direction (10.1) and the flag `SchedulingMessage`. The server refuses the rest, and the UI hides it. In R1 both modes are `server` and the flag is off, so none of these members is allowed.

| Request | Allowed when |
|---|---|
| `message` with an invitation or update; `notify` (all, changed, none) | organiser mail is in mode `client` (R2) |
| `message` with a cancellation | organiser mail is in mode `client`, or `SchedulingMessage` is set (R3) |
| `message` and `sendReply` with an answer | replies are in mode `client`, or `SchedulingMessage` is set |

### 3.4 Contacts and directory

```csharp
namespace Cowlook.Core.Contacts;

public interface IContactsProvider
{
    Task<IReadOnlyList<RemoteAddressBook>> ListAddressBooksAsync(CancellationToken ct);
    IAsyncEnumerable<ObjectBatch> SyncAsync(ObjectSyncRequest request, CancellationToken ct);   // as in 3.2
}

public interface IDirectoryProvider            // online search: organisation directory of Graph (R3)
{
    Task<IReadOnlyList<DirectoryEntry>> SearchAsync(string text, int limit, CancellationToken ct);
}

public sealed record RemoteAddressBook(string Key, string Name,
    AddressBookKind Kind,                      // Personal, Shared, Collected, Directory
    bool Writable, string? ChangeMarker);

public sealed record DirectoryEntry(string Address, string DisplayName,
    DirectoryEntryKind Kind,                   // Person, Group, Resource, Room
    string? SourceKey);
```

### 3.5 Supporting interfaces

```csharp
public interface ICalendarObjectParser         // one per PayloadFormat; never throws on bad input
{
    PayloadFormat Format { get; }
    ParsedObject Parse(string raw, ParseLimits limits);       // events, recurrence input, flags, status
    ItipMessage? ParseItip(string raw, ParseLimits limits);   // method plus the same parsed content
}

public interface IRecurrenceExpander           // 8.1
{
    ExpansionResult Expand(RecurrenceInput series, ExpansionWindow window, ExpansionLimits limits);
}

public interface ITimeZoneCatalog              // 14.2
{
    ZoneResolution Resolve(string? sourceZoneId, string? embeddedDefinition);
    string? ToWindowsName(string ianaId);
    string BuildVTimeZone(string ianaId, DateTimeOffset earliestUtc);
    string DataVersion { get; }
}
```

`Cowlook.Core` calls the parser for every payload it stores (synchronisation, read-back, invitation mail) and whenever the parser version changes. This keeps one code path from raw payload to index for every source.

## 4. The DAV client

### 4.1 Shape

`DavClient` is cowlook's own client on `HttpClient` and `System.Xml.Linq` (D-26). It implements OPTIONS, PROPFIND, PROPPATCH, REPORT, MKCALENDAR, extended MKCOL, GET, PUT, DELETE and POST, and nothing above them; the CalDAV and CardDAV providers build the request bodies.

- One `SocketsHttpHandler` per back end, shared by all accounts: automatic redirects off, cookies off, no proxy, connection limit equal to the back end's request gate (5.5), automatic decompression on, certificate validation on. Connections are reused; credentials are attached per request.
- XML is read with DTD processing prohibited, no resolver and a size cap. Multistatus bodies are streamed.
- Every response `href` is normalised to a canonical absolute path (scheme and host removed, percent-encoding decoded and re-encoded in one form) before it is compared or stored. `calendar-multiget` and `addressbook-multiget` requests always send path-only hrefs.
- Protocol traces are off by default and never contain `Authorization` values or payloads (D-53).

### 4.2 Authentication

R1 uses Basic authentication with the mailbox address and the account's temporary app password, sent pre-emptively and only over TLS (D-25). A 401 means that the app password was deleted or switched off, or that the mailbox is inactive. Calendar work for the account stops at once, and the refusal is reported to the credential provider, which finds out which of the three it is and ends the sessions of the mailbox (D-99, D-103; document 03). A refused secret is never sent again, because mailcow counts failed DAV logins towards its bans; many refusals at once open the circuit breaker of the whole back end (D-13).

R2 adds Digest and Bearer for generic servers behind an interface `IDavAuthenticator` (apply credentials to a request; handle a challenge once).

### 4.3 Discovery (generic servers, R2)

1. Start from the configured calendar URL. The value `auto` means `/.well-known/caldav` on the configured host; a template such as `/dav/{user}/calendars/` skips steps 2 and 3.
2. `PROPFIND Depth: 0` for `current-user-principal`. Redirects are followed by hand (4.6).
3. `PROPFIND Depth: 0` on the principal for the calendar and address-book homes, `calendar-user-address-set` and the scheduling inbox and outbox.
4. `OPTIONS` on the calendar home; the `DAV:` header yields the compliance classes.
5. `PROPFIND Depth: 1` on each home for the collections and their properties.

The result is cached per account and discovered again after 24 hours, after a 404 on a home and after a credential change. Without a principal the configured URL is tried as the home; if that fails too the account has no calendar capability and its status says why.

The `sogo` profile skips discovery: the layout is fixed (5.2). It sends one `PROPFIND` on the principal for `calendar-user-address-set`, which section 10.7 needs.

### 4.4 Synchronisation strategy

The strategy is chosen per collection: `SyncCollection` (RFC 6578) when the server advertises it and the quirk profile trusts its tokens (R2); `CtagThenEtagDiff` when a collection tag exists, which is what SOGo uses (5.3); `EtagDiff`, a listing on every pass (R2). In R2 a collection is downgraded, and the downgrade remembered, when a report fails; an invalid sync token causes one full comparison and a fresh token.

Collections without VEVENT are ignored. `current-user-privilege-set` and `owner` yield access, kind and write flags; colour, description and size limit come from their properties.

### 4.5 Quirk profiles

A quirk profile is data, not a subclass. R1 ships `sogo`; R2 adds `generic` and further ones as servers are tested.

```csharp
public sealed record DavQuirkProfile(
    string Name,
    bool TrustSyncTokens,
    bool AlwaysReadBack,                 // GET after every PUT
    bool CreatePreconditionReliable,     // If-None-Match: * is honoured
    bool DeletePreconditionReliable,     // If-Match is honoured on DELETE
    bool QueryNeedsComponentFilter,
    int MultigetBatchSize,               // 50
    int MaxParallelRequests,             // per back end
    string UserAgent,
    ColorFormat ColorFormat,             // Rgb, RgbAlpha
    ContactListFormat ContactLists,      // SogoVList; R2: VCardGroup, AppleGroup
    bool StoresFloatingTimes,            // SOGo: false, it turns them into UTC (5.4)
    TimeSpan? FullListingInterval,       // compare ETags even when the tag is unchanged (5.3)
    InboundScheduling Inbound);          // who applies scheduling mail that arrives (10.3)
```

### 4.6 Redirects

.NET removes the `Authorization` header when it follows a redirect (R08), so the client follows redirects itself:

1. At most three hops per request; method and body are kept for 307 and 308, and for 301 and 302 on PROPFIND and REPORT.
2. Credentials are sent again only to the same scheme, host and port.
3. A permanent redirect during discovery replaces the stored base URL.
4. A redirect to another origin is refused in R1. In R2 it is followed only when the target host is on the back end's allow-list and passes the address checks of the hardened outbound client (D-47).

### 4.7 Errors

| Answer | Kind (document 04) | Client and provider behaviour | Problem code (05, 3.10) |
|---|---|---|---|
| 401 | `AuthenticationFailed` | 4.2 | `account-unavailable` |
| 403 or 409 with a `DAV:error` precondition | `Rejected`, `AlreadyExists`, `LimitExceeded` | mapped: `no-uid-conflict`, `supported-calendar-component`, `max-resource-size`; an invalid sync token is handled silently | `already-exists`, `limit-exceeded`, otherwise `provider-error` |
| 403 without a body | `PermissionDenied` | profile rule (5.6), otherwise a refusal | `permission-denied` |
| 404 on a resource | result `Gone` | the object is removed from the cache | `not-found` |
| 404 on a collection | `NotFound` | collections are listed again | `not-found` |
| 405 on MKCALENDAR | `AlreadyExists` | the name exists | `already-exists` |
| 412 | result `Conflict` | conflict path (9.4) | `conflict`, only when automatic merging fails |
| 413, 507 | `LimitExceeded`, `QuotaExceeded` | no retry | `limit-exceeded`, `over-quota` |
| 429, 503 | `Throttled` | `Retry-After` is honoured; exponential back-off with jitter; polling is rescheduled | `provider-busy` |
| other 5xx, time-out, connection or TLS failure | `Transient`, `Timeout`, `Unreachable`, `TlsFailure` | read requests are retried with back-off; a write is retried once only after the resource was read to find out whether the write was applied. A TLS failure is never answered by a retry without TLS | `provider-unreachable` |
| unsupported REPORT | handled inside | strategy downgrade (4.4) | none |
| malformed XML or payload | `ProtocolViolation` for a whole answer | a single bad resource is stored with a failed parse status and skipped; the pass continues | none; counted in diagnostics |

## 5. The SOGo dialect

SOGo stays mailcow's calendar and contact store (D-01); cowlook is one of its DAV clients. The dialect consists of a URL layout and the `sogo` quirk profile. It is part of the `mailcow` profile (D-14, D-55).

### 5.1 Access path (D-25)

| | SOGo's public DAV endpoint |
|---|---|
| Address | `https://{mailcow host}/SOGo/dav/`, the path every phone and desktop client uses |
| Identification | Basic authentication, mailbox address and temporary app password (D-10) |
| Who checks | mailcow's PHP checks the app password and its DAV permission on every request, without a cache; nginx then passes user and password on to SOGo. The mailbox's DAV switch does not limit an app password |
| Cost per request | SOGo's work plus one password-hash check in mailcow |
| After the app password was deleted | refused at once |
| mailcow's login log and ban counters | apply |
| SOGo's own mail | submitted by SOGo with the app password of the request; hence scheduling mode `server` (10.1) |

Rows without a word on G3 or G4 are read from source. G3 has shown that DAV accepts the app password and refuses it at once after its deletion. A request takes about 0.2 s whatever it asks (G4).

1. The app password is requested from the credential provider when a request is built and is never kept by the DAV layer. It is sent only over TLS, with certificate validation, to the configured host.
2. Without a credential there is no DAV work: polling for an account ends when its app password is deleted at the end of the last session (D-10, D-16).
3. Every calendar, object and address-book id of a request is checked against the session's principal and account before a DAV call is made (D-49).
4. cowlook has no DAV pass-through endpoint, and no header of a browser request is copied to a DAV request.

**In-stack (on demand, D-118).** SOGo's internal listener identifies the user by a trusted header, which cowlook would set from the server-side account record only and never send to another host. SOGo then has no credential for its own mail, which is lost without an error while the write succeeds; that variant therefore needs the scheduling mode `client` in both directions.

### 5.2 URL layout

`{user}` is the mailbox address, percent-encoded as one path segment. Both spellings of `@` are treated as equal when hrefs are compared.

| Path under `/SOGo/dav/` | Meaning |
|---|---|
| `{user}/` | principal and user home. The home also lists a `Mail` collection that makes SOGo log in to IMAP, so cowlook never lists the home and addresses the two folders below directly |
| `{user}/Calendar/` | calendar home; `personal/` is the default calendar and is created on first access (G4) |
| `{user}/Calendar/{id}/` | further calendars of the user |
| `{user}/Calendar/{owner}_{name}/` | a calendar of another user that this user subscribed to; rights come from `current-user-privilege-set`. How mailcow's group calendars appear here is unverified (G4) |
| `{user}/Contacts/` | address-book home with `personal/`, the `collected` book and the directory sources |
| `{user}/Contacts/{domain}/` | global address book of a domain (5.8) |
| `{user}/freebusy.ifb` | free/busy as a file |
| `public/...` | public access; not used |

### 5.3 Change detection

SOGo's collection tag and its `sync-token` property are the same value, the time of the last change in whole seconds, and SOGo practically never reports a token as invalid. D-25 therefore fixes change detection as collection tag plus ETag comparison; `sync-collection` is not used for SOGo.

1. Probe: one `PROPFIND Depth: 1` on `Calendar/` returns every collection with its tag, name, colour and privileges. This is `ListCalendarsAsync`.
2. Collections that appeared are added, collections that disappeared are removed with their objects, changed properties are updated.
3. For each collection whose tag differs from the stored one: `PROPFIND Depth: 1` for `getetag` gives the map of href to ETag.
4. The map is compared with the cached map. New and changed hrefs are fetched with `calendar-multiget` in batches of 50; hrefs that vanished, and hrefs answered with 404 inside a multiget, are removed.
5. Each batch is committed in one transaction (9.2). The new tag is stored only after the last batch, so an interrupted pass repeats the comparison. Processing is idempotent.

**The ETag alone is not enough on SOGo.** An object that was deleted and made again starts at the same ETag, so an unchanged ETag can hide another object (G4). Step 3 therefore also asks for `getlastmodified`, and an object that changed since the last pass is fetched whatever its ETag says.

Two safeguards cover changes that a tag hides. When a tag is less than three seconds older than the `Date` header of the answer that delivered it, the calendar is marked for another check and the next pass compares ETags even if the tag is unchanged. And once a day while the account is active every collection is compared by ETag whatever its tag says.

Address books use the same steps on `Contacts/` with `addressbook-multiget`; the global address book differs (5.8).

### 5.4 Writes and read-back

- Create: `PUT {collection}/{event id}.ics` with `If-None-Match: *`. The file name is derived from the client-minted event id (D-24), and so is the UID of an event cowlook creates, so a repeated create writes the same resource. SOGo ignores `If-None-Match: *` and overwrites, and answers a duplicate UID of an event with a bare 409 (G4), so the provider looks before it creates; on 409 the provider looks the UID up and returns the existing object when it is the one it tried to create.
- Update: `PUT` with `If-Match` and the cached ETag. SOGo answers a stale ETag with 412, **but creates an object again that was deleted meanwhile** (G4). The provider therefore reads the version immediately before each PUT, on SOGo. An update is three requests, about 0.6 s; a short race remains and is accepted.
- Delete: SOGo ignores a stale `If-Match` on DELETE and deletes (D-26). The profile reads the ETag immediately before the DELETE and reports a conflict when it differs. A short race remains and is accepted.
- `If-Match: *` creates a missing resource on SOGo and is never sent.
- **Move into another calendar:** DAV `MOVE`, on SOGo and elsewhere. Creating it there and deleting it here would send a cancellation and a new invitation to everybody. The id stays.
- **New calendars and address books** are named after the id of the client (UUID version 7), and cowlook recognises its own by that name. SOGo ignores the name in the request that creates
  an address book, so it is set in a second one.
- Floating times: SOGo stores them as UTC, which moves the event for everybody outside UTC (D-26). cowlook therefore never sends one to SOGo. Before a PUT, floating times of the resource (an object another program created) become zoned times in the user's display zone; all-day dates are not affected.
- Lost connection: a read is repeated once. A write is repeated once only after reading that it had no effect.
- Read-back: after every successful PUT the provider GETs the resource and returns that state, on every server, because Radicale rewrites as well. SOGo re-serialises objects and corrects them: classification, missing participation status and RSVP, time-zone definitions, `SEQUENCE`; it replaces a known organiser by the user's default identity (10.7) and removes an attendee that equals the organiser. It still answers the PUT with a strong ETag. The cache and the API answer always hold what the server holds (D-18).

### 5.5 Concurrency limits

mailcow gives SOGo 20 worker processes, shared with ActiveSync long polls and external DAV clients; one request occupies one worker (R08 F11). On the public endpoint each request also costs a password-hash check in mailcow's PHP, **for every app password of the mailbox**: about 0.17 s each, because mailcow tries them all. With eleven
left behind by tests a request took 2.06 s instead of 0.19 s and the first look at the server 20 s. People with many app passwords of their own will notice it. A rough calculation with 300 active users polling every 90 seconds came to about one processor core on the mailcow host; this is why the fast interval applies only while somebody looks at a calendar (D-25, 9.1).

- A gate per back end limits concurrent DAV requests from cowlook for all users together (`Dav:MaxConcurrentRequests`, default 4; G8 sets the number).
- Per account at most one synchronisation request and one interactive request run at a time.
- The account actor schedules DAV work in the work classes of document 04: user commands and the first window of a calendar the user opened pass the gate before probes and background passes.
- Requests are few and large: one probe per interval and account, multiget in batches of 50, no request per resource except the read-back.
- Polls are spread with jitter. When the 95th percentile of probe latency over five minutes exceeds 2 s the scheduler doubles the polling interval for that back end until latency recovers.
- A request that cowlook abandons keeps its gate slot until the answer arrives or 30 s have passed, because the SOGo worker stays busy.

### 5.6 Quirks handled by the `sogo` profile

| Quirk (read from source, G4) | Handling |
|---|---|
| No recurrence expansion on the server; a time-range query returns every series that has not ended | cowlook expands (8); time-range queries are only a pre-filter for the first window (9.1) |
| A query without a component filter matches nothing | every `calendar-query` filters on VEVENT |
| Answers vary with the User-Agent (Apple, DAVx5, Thunderbird, Android patterns) | one fixed User-Agent, `cowlook-dav/1`, that matches none of them (D-25) |
| Events and tasks share a collection | both are read and written; each query names the kinds it wants |
| Colour is `#RRGGBBFF`; the order property cannot be written | colour is read and written with the alpha suffix; order is kept in cowlook (11.3) |
| An attendee's PUT with a SEQUENCE lower than the stored one is refused with 403 | treated as a conflict: fetch, merge, retry once |
| Saving an attendee copy removes an older copy of the same UID in another calendar of the user | after a response from mail, all calendars of the account are probed |
| An attendee's DELETE is turned into a decline, unless the stored status is already declined | cowlook routes "delete" on a meeting the user does not organise through the decline flow (10.4) |
| A write that invites somebody who blocks invitations, or a resource that is occupied or not accessible, is refused as a whole with 409 and a text that names the person | reported as `permission-denied` with SOGo's text as `providerDiagnostic`; the UI shows it at the attendee field; nothing is stored |
| Mail is sent only for certain changes and never for past events | 10.1 |
| Notification mail for ACL and folder changes is enabled in mailcow | sent by SOGo |
| Contact lists are `VLIST` resources, contacts are vCard 3.0 | 13.1 |
| A server option can hide events older than a limit (not set by mailcow) | if history is missing, the installation guide names the option |

### 5.7 Functions behind SOGo's proprietary extensions (after R1)

**Today** listing, subscribing and rights are built for calendars (`SogoSharing`, behind `ICalendarSharing`) and address books (`SogoBookSharing`, behind `IContactsSharing`). Both use the requests of `SogoAcl` in `Cowlook.Providers.Dav`, and both were tried on mailcow with two people. What was found:

- `acl-query` is a REPORT on the calendar. `user-list` names people with entries, `roles` those of one person, `set-roles` replaces all of them, `remove-user` removes the entry. Everybody without an entry is the user `<default>`; without roles of their own the answer is what `SOGoCalendarDefaultRoles` says, on mailcow `PublicViewer`, `ConfidentialDAndTViewer`, `PrivateDAndTViewer`.
- **SOGo takes any name as a person**, also one that does not exist, and an alias is another name than its mailbox. `PROPFIND` on the principal tells: for somebody unknown the answer is about `anonymous`.
- `add-user` and `remove-user` send mail, because mailcow switches `SOGoACLsSendEMailNotifications` on; `set-roles` does not. cowlook uses `set-roles` alone to give access.
- A subscribed calendar appears in the own home as `{owner}_{name}` and its name ends with the owner in brackets, which cowlook leaves out. `unsubscribe` works on that address.
- Entries of a class somebody may only see the time of arrive without their title.
- **Address books** take the same requests. Their roles are `ObjectViewer`, `ObjectEditor`, `ObjectCreator` and `ObjectEraser`, one for each right, and nobody has any until the owner says so. A subscribed book is listed in the own home as
  `{owner}_{name}` (`plain_A_rig_D_test_personal`). For somebody who may only read, SOGo answers with an empty set of privileges and refuses writes with 403. Whoever may add but not change people sees a book that looks writable; the change is then refused.
- A book is renamed with PROPPATCH and deleted with DELETE. The own book `personal` can be renamed and not deleted.

These have no standard DAV equivalent on SOGo. They use requests in SOGo's own XML namespace (`urn:inverse:params:xml:ns:inverse-dav`) and will be isolated in `Cowlook.Providers.Mailcow` (read from source, unverified).

| Function | Mechanism | Release |
|---|---|---|
| List the calendars a colleague shares with the user | `PROPFIND Depth: 1` on that person's calendar home with the user's own credential | after R1 |
| Subscribe to, or unsubscribe from, another user's calendar | POST of a `subscribe` or `unsubscribe` element to the owner's collection; the collection then appears in the subscriber's home (5.2) | after R1 |
| Free/busy of other users | not the CalDAV report, which SOGo lacks; a scheduling POST of a VFREEBUSY request to the own `Calendar/personal/` | built (10.6) |
| Read and change who may see or edit a calendar | an `acl-query` document sent to the collection | built |

Not reachable over DAV at all: category colours, reloading SOGo's own web calendars, per-user preferences such as the default reminder, SOGo's snooze state. cowlook does not use SOGo's undocumented JSON endpoints (D-25) and keeps its own state for the items it needs (11.3).

### 5.8 The global address book

When a mailcow domain has its global address book enabled, SOGo lists a read-only collection `Contacts/{domain}/` typed as address book and directory. mailcow fills only the display name and the mailbox address. SOGo's search in this collection fails with 501, while listing and fetching work. Its ETags have no quotes, it has no tag, and it claims all privileges although it is read-only (G4). cowlook therefore lists and caches the book instead of searching it (D-26).

1. The collection is an address book of kind `Directory`. It is listed and fetched like any other (5.3), at the lowest priority, when the cached copy is older than one day.
2. Searching it means searching cowlook's suggestion index (13.4). No keystroke causes a DAV request.
3. A book with more than 5,000 entries is not copied and yields no suggestions; the account status says so.

### 5.9 SOGo's preferences

cowlook does not read SOGo's database (D-25). It starts with defaults and what the protocols expose; `02-mailcow-integration.md`, section 5.3, lists what that includes. A one-off, read-only import of preferences would be possible only in the in-stack variant (on demand) and is not specified here.

## 6. The provider-neutral model

### 6.1 Calendars

A calendar belongs to one account. What a user sees is this record overlaid with that user's metadata (11.3).

```csharp
public sealed record CalendarInfo(
    Guid Id, Guid AccountId, string RemoteKey,          // public id (D-24) and the provider's key
    string Name, string? Description, string? ServerColor, string? OwnerAddress,
    CalendarAccess Access, CalendarKind Kind,
    CalendarCapabilities Capabilities, CalendarLimits Limits,
    SchedulingModes Scheduling,                         // inherited from the back end (10.1)
    CalendarSyncState Sync);                            // strategy, position, last pass, last error
```

### 6.2 The four kinds of time

Every time value in the model and in the API carries its kind and zone (D-26, D-41).

| Kind | Meaning | iCalendar | Rule |
|---|---|---|---|
| `Utc` | an absolute instant | value ending in `Z` | shown in the viewer's display zone |
| `Zoned` | wall-clock time in a named zone | `TZID=` parameter | recurs in the wall-clock time of its own zone (8.5) |
| `Floating` | wall-clock time without a zone | no `Z`, no `TZID` | the same wall time in every zone; never written to SOGo (5.4) |
| `Date` | all-day | `VALUE=DATE` | a date, never an instant, never shifted |

The end is exclusive for every kind. A one-day all-day event ends on the following date. A missing end means one day for `Date` and zero length otherwise.

**Today** `EventTime` holds NodaTime values: the local time, the zone, the instant where there is one, the identifier found in the text and how the zone was found.

```csharp
public enum TimeKind { Utc, Zoned, Floating, Date }
public enum ZoneSource { None, Tzdb, WindowsName, EmbeddedDefinition, FixedOffsetFallback }

public sealed record EventTime(
    TimeKind Kind,
    DateTime Local,          // wall-clock value, unspecified kind; midnight for Date
    string? Zone,            // IANA id; null for Utc, Floating and Date
    string? SourceZoneId,    // the identifier found in the payload
    ZoneSource ZoneSource);
```

### 6.3 Objects, events and occurrences

```csharp
public sealed record CalendarObject(       // one stored resource: every component of one UID
    Guid Id, Guid CalendarId, string RemoteKey, string? RemoteVersion,
    string Uid, PayloadFormat Format, string Raw,
    ParseStatus Status,                    // Ok, Partial, Failed, TooLarge
    ObjectFlags Flags,                     // HasThisAndFuture, HasSeveralRules, OrphanExceptions,
                                           // ExpansionTruncated, ZoneFallback
    bool IsRecurring, EventTime? FirstStart, DateTimeOffset? SeriesEndUtc);   // null end: unbounded

public sealed record EventRecord(          // one per single event, series master or exception
    Guid ObjectId, string? RecurrenceKey, EventKind Kind,
    string Summary, string? Location, string? DescriptionText, string? DescriptionHtml,
    EventTime Start, EventTime End,
    EventStatus Status,                    // Confirmed, Tentative, Cancelled
    ShowAs ShowAs, Classification Classification,
    IReadOnlyList<string> Categories,
    Participant? Organizer, IReadOnlyList<Attendee> Attendees,
    MyParticipation Me,                    // role (None, Organizer, Attendee) and own response
    IReadOnlyList<Reminder> Reminders,
    RecurrenceSpec? Recurrence,            // series master only
    string? JoinUrl, IReadOnlyList<AttachmentRef> Attachments,
    int Sequence, DateTimeOffset? LastModifiedUtc);

public sealed record RecurrenceSpec(
    RecurrencePattern? Pattern,            // structured form when the rule fits 8.6, otherwise null
    IReadOnlyList<string> RuleTexts,       // RRULE values as found
    IReadOnlyList<EventTime> ExtraDates, IReadOnlyList<EventTime> ExcludedDates,
    bool HasUnsupportedParts);

public sealed record Occurrence(
    Guid ObjectId, string OccurrenceKey,
    EventTime Start, EventTime End,
    DateTimeOffset StartUtc, DateTimeOffset EndUtc,   // exact for Utc and Zoned, coarse for Floating and Date
    bool IsException);
```

The three levels are what D-26 names: the raw resource (`CalendarObject.Raw`), the parsed index (`EventRecord` rows) and the materialised occurrence window (`Occurrence` rows). The public id of a series or single event is `CalendarObject.Id`; events may be minted by the client (D-24).

### 6.4 Identity of an occurrence

An occurrence is identified by the series id and an occurrence key: the original start of the occurrence in the value type of the series master.

| Master start | Key format | Example |
|---|---|---|
| `Utc`, `Zoned` | the UTC instant | `20270329T070000Z` |
| `Floating` | the local value | `20270329T090000` |
| `Date` | the date | `20270329` |

The key stays the same when an exception moves the occurrence, and changes when the start of the series changes. The API form of times, keys and occurrence rows is in document 05, sections 3.5, 5.15 and 7.5. Three names differ there: `title` is `Summary`, `onlineMeetingUrl` is `JoinUrl`, and `isOrganizer` with `myResponse` is `Me`.

### 6.5 Attendees, reminders, show-as, classification, categories

```csharp
public sealed record Attendee(string Address, string? Name,
    AttendeeRole Role,                     // Required, Optional, Informational
    AttendeeKind Kind,                     // Individual, Group, Resource, Room, Unknown
    ResponseStatus Response,               // NeedsAction, Accepted, Tentative, Declined, Delegated
    bool ResponseRequested, string? SentBy);

public sealed record Reminder(string AlarmKey, ReminderAction Action,      // Display, Email
    ReminderAnchor Anchor, TimeSpan? Offset,   // relative to Start or End; negative means before
    DateTimeOffset? AbsoluteUtc);

public enum ShowAs { Free, Tentative, Busy, OutOfOffice, WorkingElsewhere, Unknown }
public enum Classification { Normal, Private, Confidential }
```

| Neutral | Read from iCalendar | Written to iCalendar | Graph (document 13) |
|---|---|---|---|
| Show-as | `X-MICROSOFT-CDO-BUSYSTATUS` when present, otherwise `TRANSP` (transparent is free, anything else busy) | always `TRANSP`; the X- property only with `ShowAsExtended`, or to keep an existing one consistent | `showAs` |
| Classification | `CLASS` | `CLASS` | `sensitivity`; `personal` reads as normal and is left unchanged |
| Status | `STATUS` | `STATUS` | `isCancelled`, `responseStatus` |
| Categories | all `CATEGORIES` values, merged | one `CATEGORIES` property | `categories`; colours from the master list |
| Organiser, my role | `ORGANIZER` and `ATTENDEE` matched against the account's calendar user addresses | 10 | `organizer`, `isOrganizer`, `responseStatus` |
| Attendee | `CN`, `ROLE`, `CUTYPE`, `PARTSTAT`, `RSVP`, `SENT-BY`; an address that is not `mailto:` is kept verbatim | the same parameters | `attendees` |
| Reminder | each `VALARM`; `AUDIO` counts as display; repeat settings are preserved, not interpreted | `VALARM` with `ACTION:DISPLAY` and a relative `TRIGGER` | one reminder |
| Description | `DESCRIPTION`; after R1 also `X-ALT-DESC` as HTML, sanitised before display (D-45) | `DESCRIPTION` only; an existing `X-ALT-DESC` is removed when the text is edited | `body` |
| Join link | `CONFERENCE`, `URL`, known vendor properties | not written in R1 | `onlineMeeting.joinUrl` |
| Attachments | `ATTACH`: links are shown as external links and never fetched by the server; inline data is served through the attachment helper (D-45) | not written in R1 | `attachments` |
| Everything else | stays in the raw resource | untouched | untouched |

The alarm key is the alarm's own `UID` when present, otherwise a hash of action, trigger and position; it identifies a reminder for snooze and dismiss (11.2). Categories are read, preserved and not shown in R1 (D-114).

## 7. Raw resources and the line-preserving patcher

### 7.1 Principle

A resource from a DAV server is stored exactly as received and is edited by changing only the content lines an edit touches (D-26). Neither Ical.Net line rewrites foreign data without loss: unknown values are re-escaped or cut, properties are reordered, and attendee addresses that are not `mailto:` are altered or dropped (R08 F04, read from source).

### 7.2 The line model

The line model is the only reader and writer of iCalendar and vCard text in cowlook.

1. Input is unfolded; each content line is kept as its original text together with a parsed view: name, parameters in order, raw value. Components nest by `BEGIN` and `END`.
2. On output a line that was not changed is written byte for byte as it arrived, with its original folding. Changed and new lines are escaped by the rules of the value type and folded at 75 octets without splitting a UTF-8 sequence. Line ends are CRLF.
3. Parsing is bounded by `ParseLimits`: total size, number of lines, line length, number of components, nesting depth. Violations produce the parse status `TooLarge` or `Failed`, never an exception that stops a synchronisation pass.
4. Input errors that have one obvious reading (bare LF, a missing final `END:VCALENDAR`) are tolerated on input and repaired on the next write.

### 7.3 Patch rules

| Rule | Detail |
|---|---|
| Scope | Only the properties named by the command change. Unknown properties, parameters and components are preserved, including their order |
| Operations | set, add or remove a property; set or remove a parameter; add or remove a component (exception VEVENT, VALARM) |
| Housekeeping | each changed VEVENT gets a new `DTSTAMP` and `LAST-MODIFIED`. When the user is the organiser and time, recurrence, location or status change, `SEQUENCE` is raised by one (RFC 5546); SOGo may raise it again, which the read-back absorbs |
| Zones | a time written by cowlook uses an IANA id as `TZID`; if the resource has no definition for it, a VTIMEZONE from `ITimeZoneCatalog` is added. Existing VTIMEZONE components and untouched time properties keep their identifiers |
| New objects | are built with the same line model, with cowlook's `PRODID`. The `PRODID` of a foreign object is not changed |
| Validation before PUT | exactly one UID in the resource; every VEVENT has a start; the size is within the calendar's limit; no `METHOD` property |

A golden-file suite guards the patcher: parsing and writing an untouched object is byte-identical, and each command changes exactly the expected lines (14.3).

### 7.4 Where Ical.Net is used and where not

| Task | Implementation |
|---|---|
| Reading properties into the index, writing, patching, parsing invitation mail | cowlook's line model. Ical.Net is not involved |
| Expanding a recurrence rule into start times | an evaluator of cowlook's own behind `IRecurrenceExpander` (8.1) |
| Building a VTIMEZONE for an IANA zone | NodaTime behind `ITimeZoneCatalog` |
| Resolving zone identifiers, matching exceptions and excluded dates, daylight-saving decisions for single values | cowlook code on NodaTime |

The expander never sees a foreign resource. It receives a skeleton that cowlook generates: a calendar with one event that has only a start, an end or duration, the rule lines and the extra dates, with identifiers already resolved (14.2). Odd properties therefore cannot break the library, and exchanging the library line touches one class. Two traits of the library do not matter for the same reason: 5.2.4 guesses zones from partial names, and 6.0 ignores exceptions with `RANGE=THISANDFUTURE`. G9 chooses between Ical.Net 5.2.4 and the 6.0 line; the plan assumes 6.0 because it resolves zones per calendar and matches by instant (R08). Ical.Net is referenced only by `Cowlook.Providers.Dav`, runs untrimmed on the server and never reaches the client.

### 7.5 vCards

vCards are stored raw in the same way, and read and changed on the same line model, without a library. `IContactCardEditor` creates and changes cards of the versions 3.0 and 4.0; SOGo stores 3.0 only. SOGo's `VLIST` resources are read and written (**today**; elsewhere a list is a card of the kind `group`, in version 3 with Apple's `X-ADDRESSBOOKSERVER-KIND`). SOGo writes a list anew, keeps names with commas and umlauts in the parameter `FN`, and drops every `CARD` line without a resource. The product uses reading first (Q6).

## 8. Recurrence

### 8.1 The expander interface

```csharp
public sealed record RecurrenceInput(
    EventTime Start, EventTime? End, TimeSpan? Duration,
    IReadOnlyList<string> RuleTexts,        // RRULE values
    IReadOnlyList<EventTime> ExtraDates,    // RDATE
    string? EmbeddedZoneDefinition);        // VTIMEZONE text when the zone exists only in the object

public sealed record ExpansionWindow(DateTimeOffset FromUtc, DateTimeOffset ToUtc);
public sealed record ExpansionLimits(int MaxOccurrences, int MaxUnmatchedSteps, TimeSpan TimeBudget);

public sealed record ExpansionResult(
    IReadOnlyList<EventTime> Starts,        // in the value type of the series start
    ExpansionStatus Status);                // Complete, Truncated, RuleUnsupported, Failed
```

The expander is a pure function and safe for parallel use. It returns starts only; ends are derived by the builder.

### 8.2 The occurrence builder

The builder is cowlook code in `Cowlook.Core`, so its result does not depend on the library version (R08 2.6).

The start of a series is always its first occurrence and counts, also when the rule does not hit it. A yearly rule with a day of the month and no month means the month of
the start.

1. Expand the series master for the window.
2. Remove excluded dates (`EXDATE`). Matching is by instant for `Utc` and `Zoned` values and by local value for `Floating` and `Date`. An excluded date written in UTC or in another zone than the master still matches by instant.
3. Replace each start that has an exception (a component with `RECURRENCE-ID`) by that exception's own start and end; matching uses the same rule. The occurrence keeps its key (6.4).
4. An exception with status cancelled stays an occurrence with that status. An excluded date produces no occurrence.
5. Exceptions without a master in the resource are legal and are materialised as single occurrences (`OrphanExceptions`).
6. An exception marked `RANGE=THISANDFUTURE` is treated as an exception of that one occurrence, and the object is flagged `HasThisAndFuture`. cowlook never writes that form.
7. Objects with a second rule or an `EXRULE` are flagged `HasSeveralRules`: the first rule is expanded, and the editor offers only "this occurrence" and delete.
8. End of an occurrence: when the master has an end, every occurrence has the same exact length; when it has a duration, the nominal duration is added in the event's zone (RFC 5545).

### 8.3 Limits

iCalendar from mail is untrusted, and a rule with a frequency of seconds is a cheap denial of service. All limits are constants.

| Limit | Default | Effect when reached |
|---|---|---|
| Occurrences per series and window | 2,000 | `ExpansionTruncated`; the series shows up to the limit |
| Steps without a match | 1,000 | `ExpansionTruncated` |
| Time budget per series | 250 ms | `ExpansionTruncated` |
| Frequencies below daily in invitation mail | not expanded | the first occurrence is shown; the object is flagged |
| Occurrences per on-demand request outside the window | 20,000 | the answer reports truncation |

### 8.4 The materialised occurrence window

- Window: from 12 months before today to 24 months after today, per account (constants).
- Query: a day, week or month view over any number of calendars and accounts is one range query on occurrence rows (D-26).
- `Floating` and `Date` rows store their local value as if it were UTC. A range query selects them with the range widened by 12 hours at its start and 14 hours at its end, then filters exactly in the viewer's display zone. The window query therefore needs the display zone.
- Outside the window the answer is expanded on demand from recurring objects whose series overlaps the requested range; the result is not stored. With `ExpansionMode.Server` the provider is asked instead.
- With `ExpansionMode.Server` (Microsoft Graph) the provider delivers occurrences with its batches and they enter the occurrence rows without passing the expander; the provider may cover a smaller window than cowlook's (document 13).

The occurrences of an object are rebuilt:

| Trigger | Scope |
|---|---|
| The object was created or changed by synchronisation or by an own write | that object, in the same transaction as the object and its index rows |
| The window moved: checked at account activation and once a day while the account is active | recurring objects that are unbounded or end after the old window end; rows before the new window start are dropped |
| `ITimeZoneCatalog.DataVersion` changed after an upgrade | all `Zoned` recurring objects, as a background job |
| The parser version or the expansion version (a constant in code) changed | all objects, as a background job; the raw resource is parsed again |
| The cache was purged and synchronised again (D-50) | everything, as part of the synchronisation |

A change of the user's display zone needs no rebuild.

### 8.5 Daylight-saving and zone rules

1. A series is expanded in the zone of its start and converted afterwards. A weekly 09:00 meeting in Europe/Berlin stays at 09:00 Berlin time across both transitions.
2. A local time that does not exist (the spring gap) takes the offset valid before the gap: 02:30 becomes 03:30 on that day only. A local time that exists twice is the first one (RFC 5545 section 3.3.5).
3. `Date` values are dates with an exclusive end. `Floating` values are never converted.
4. `UNTIL` is inclusive. cowlook writes it in UTC when the start is `Zoned` or `Utc` and as a date when the start is a date.
5. Day boundaries are local midnights converted to instants; 24 hours are never added.
6. Zone identifiers are resolved in the order of 14.2, and both the IANA id and the original identifier are stored.

The fixtures for these rules are written before the builder and are listed in 14.3.

### 8.6 Structured patterns

The editor offers six patterns and three ranges (R12 F10). A rule that is exactly one of these maps to `RecurrencePattern`. Any other rule is kept as text, shown as a read-only summary and preserved on save; the UI then allows changing everything except the recurrence.

| Pattern | Rule |
|---|---|
| daily, every n | `FREQ=DAILY;INTERVAL=n` |
| weekly, days, week start | `FREQ=WEEKLY;INTERVAL=n;BYDAY=...;WKST=...` |
| monthly on day d | `FREQ=MONTHLY;INTERVAL=n;BYMONTHDAY=d` |
| monthly on the first to fourth or last weekday | `FREQ=MONTHLY;INTERVAL=n;BYDAY=...;BYSETPOS=1..4 or -1` |
| yearly on month and day | `FREQ=YEARLY;INTERVAL=n;BYMONTH=m;BYMONTHDAY=d` |
| yearly on the nth weekday of a month | `FREQ=YEARLY;INTERVAL=n;BYMONTH=m;BYDAY=...;BYSETPOS=...` |
| range: end date, count, none | `UNTIL`, `COUNT`, neither |

`COUNT` and `BYSETPOS` must survive the mapping in both directions.

### 8.7 Edit commands

**Today** the third column of the table below exists as pure functions of `ICalendarObjectEditor`, and `EventService` calls them; there are no command records. The note of step 2 below is two columns of the old series (`split_key`, `split_into`), written before the new series is stored. After each synchronisation `SplitRepair` looks for notes: if the new series exists the old one is shortened, otherwise only the note goes, and the old series keeps all its appointments. If the mail server refuses that change, both series stay and the note goes. If the second write of the request itself is refused, the new series is deleted again. "All" leaves changed occurrences as they are, so one with a title of its own keeps it. "This and following" drops the exception of the chosen occurrence and resets the answers in the new series. An answer leaves `DTSTAMP` alone, because 10.3 orders messages by it.

The calendar service speaks commands, and each provider translates them. Every command carries the version of the object it was built on; repeating a command is safe (9.3). The fields of an event as the client writes them (`EventDraft`, `EventPatch`, `RecurrencePattern`, `Reminder`) are defined in document 05, section 5.15; the service validates them and maps them to the records of section 6.

```csharp
public abstract record CalendarCommand;

public sealed record CreateEvent(Guid CalendarId, Guid EventId, EventDraft Draft, Notify? Notify) : CalendarCommand;
public sealed record UpdateSeries(Guid EventId, string IfMatch, EventPatch Patch,
    ExceptionHandling Exceptions, Notify? Notify) : CalendarCommand;             // also single events
public sealed record UpdateOccurrence(Guid EventId, string IfMatch, string OccurrenceKey,
    EventPatch Patch, Notify? Notify) : CalendarCommand;
public sealed record DeleteOccurrence(Guid EventId, string IfMatch, string OccurrenceKey, Notify? Notify) : CalendarCommand;
public sealed record SplitSeries(Guid EventId, string IfMatch, string OccurrenceKey,
    Guid NewEventId, EventPatch Patch, Notify? Notify) : CalendarCommand;
public sealed record TruncateSeries(Guid EventId, string IfMatch, string OccurrenceKey, Notify? Notify) : CalendarCommand;
public sealed record DeleteEvent(Guid EventId, string IfMatch, Notify? Notify) : CalendarCommand;
public sealed record Respond(Guid EventId, string IfMatch, string? OccurrenceKey,
    ResponseStatus Response, string? Comment, bool SendReply) : CalendarCommand;
// IfMatch null: a new event. Response null: take over an update without answering (10.4).
public sealed record StoreInvitation(Guid CalendarId, Guid EventId, string? IfMatch, string ItipPayload,
    ResponseStatus? Response, string? Comment, bool SendReply) : CalendarCommand;
public sealed record ApplyAttendeeReply(Guid EventId, string IfMatch, string? OccurrenceKey,
    string AttendeeAddress, ResponseStatus Response) : CalendarCommand;          // 10.3
public sealed record MarkCancelled(Guid EventId, string IfMatch, string? OccurrenceKey) : CalendarCommand;   // 10.3

public enum ExceptionHandling { Fail, Shift, Drop }
// Notify, Comment and SendReply = false only where 3.3 allows them, hence never in R1.
public sealed record Notify(NotifyAudience Audience, string? Message);
```

Paths are those of document 05, section 5.15, relative to `events/{eventId}`.

| Command | API request | Translation to iCalendar |
|---|---|---|
| `CreateEvent` | `PUT` | new resource; with a recurrence, a master with the rule |
| `UpdateSeries` | `PATCH` | patch the master. If the start or the rule changes, existing exceptions and excluded dates no longer match. Without a choice (`Fail`) the answer is `exceptions-affected` with their number, so the UI can ask. `Shift` moves them by the same offset and is allowed only when nothing but the time of day changed. `Drop` removes them |
| `UpdateOccurrence` | `PATCH occurrences/{occurrenceKey}` | add an exception: a copy of the master without the rule properties, with `RECURRENCE-ID` equal to the original start in the master's value type, then the patch. An existing exception is patched |
| `DeleteOccurrence` | `DELETE occurrences/{occurrenceKey}` | add an excluded date in the master's value type and remove any exception for that key. For a meeting the user does not organise the UI uses `Respond` with decline |
| `SplitSeries` ("this and following") | the occurrence path with `?scope=thisAndFollowing`, `PATCH` | see below |
| `TruncateSeries` (delete this and following) | the same with `DELETE` | end the rule before the chosen occurrence; remove later exceptions and excluded dates |
| `DeleteEvent` | `DELETE` | delete the resource; for the organiser this is the cancellation (10.5) |
| `Respond` | `actions/respond`, or the response on an invitation message | patch the own `ATTENDEE` line of the master, or of the exception for one occurrence, which is created if needed (10.4) |
| `StoreInvitation` | the response, or `apply` with `add` or `update`, on an invitation message | create a resource from the invitation as received, without its `METHOD`, with the own participation status set; or replace the organiser's properties of the stored one (10.4) |
| `ApplyAttendeeReply`, `MarkCancelled` | `apply` with `reply` or `cancel` | patch only the participation status of the named `ATTENDEE` line in the organiser's copy; set the status of the event or occurrence to cancelled (10.3) |

`SplitSeries` never writes `RANGE=THISANDFUTURE`. Besides the repeated answer of 10.4, rule 3, it is the only command with two writes:

1. Build the new series: UID and resource name from `NewEventId`, a start at the chosen occurrence with the patch applied, the same rule. Exceptions and excluded dates at or after the split are moved into it. A `COUNT` rule is divided: the old series keeps the number of occurrences before the split, the new one gets the remainder.
2. Commit the note "being split at this occurrence into this new event" on the cached object of the old series.
3. PUT the new resource (a create).
4. Patch the old master with an `UNTIL` just before the chosen occurrence (or the reduced `COUNT`), remove the moved components, and PUT it with `If-Match`.
5. Commit both read-back states and remove the note.

**Recovery.** The new series is written first, because a crash in between then leaves duplicates that can be seen, not lost appointments. At account activation, and before any further command on that object, the service finishes every note it finds: if the new resource exists on the server, step 4 is carried out on the current version of the old series; if not, the note is removed. If step 4 is refused for another reason than an outdated version, the new resource is deleted again, the note is removed and the command fails. A repeated request with the same `NewEventId` continues at the step that is missing.

**Another second write (SOGo).** Where the server sends the mail and one write has changed more than one part of a meeting, for example a series that moved together with its changed occurrences, the writer sends the same text once more with `PRIORITY:0` added to the series, or taken away again
(`RepeatSeries`). Why: 10.1, rule 6. If this write fails nobody is told, and the attendees stay behind until the next change of the series. If somebody has given the series a priority of its own, it is left out.

On the first occurrence the command is executed as `UpdateSeries`. For meetings, `SplitSeries` and `TruncateSeries` are allowed only for the organiser.

## 9. Synchronisation, conflicts and outages

### 9.1 Scheduling without push

**Today** there is one speed. An actor for each account compares calendars and task lists every 60 seconds while somebody is here, address books every five minutes and the directory once a day; once a day every
version is compared, because the marker of the server can hide a change. The first look of a calendar takes 30 days back and 90 ahead first. After a failure it waits 30 seconds, doubling to 15 minutes, or as long as
the server says. An app password the server has refused is not sent again until there is another one. There is no `watch`, and a message with an invitation triggers nothing. Occurrences are stored from one year ago to two years ahead; further ones are worked out when
a view asks for them.

No DAV server in scope pushes changes. Polling is work of the account actor (document 04) and runs only while the account is active and a credential is available (D-10, D-16). D-25 sets two speeds, because every request costs mailcow a password check (5.5). The intervals are constants.

| Trigger | Action |
|---|---|
| Account activation | list collections; for each visible calendar fetch a first window (30 days back, 90 days ahead) with a time-range query so the view fills quickly; then the full pass at background priority; address books |
| A calendar view or the agenda pane is open in at least one client | calendar probe every 90 s with 20 % jitter. The client announces the open view with `calendars/actions/watch` and repeats the call while the view is visible; each announcement lasts at most 300 s |
| The view opens or its tab regains the focus | one probe at once, unless the last one is younger than 15 s |
| Account active, no calendar in view | calendar probe every 10 minutes |
| A message with the marker "invitation" arrives (10.2) | immediate calendar probe of that account |
| Timer while active, 15 min | address-book probe |
| Own write | no probe for the object, it was read back. When the write involved attendees on the same back end, their active accounts are probed |
| Linger time expired | polling stops; the app password is deleted (D-10) |

A probe is one request per account, not one per calendar (5.3). Failures back off exponentially with jitter from 30 s to 15 min and honour `Retry-After`. The first synchronisation commits in batches and announces a calendar when its pass is complete.

### 9.2 One pass

1. The provider yields batches (5.3 for SOGo) after comparing the server's list with the cached versions (3.2).
2. For each batch `Cowlook.Core` parses every payload, builds index rows and occurrences, and commits, in one transaction: the change counter, inserted, changed and deleted rows and, with the last batch, the collection's position, the counterpart of the per-folder checkpoint of D-17.
3. A payload that cannot be parsed is stored with a failed status and does not stop the pass. The same holds for one whose times nobody can mean, such as a zone of UTC+19 or a start in the year 1: whatever goes wrong with one object concerns this object only.
4. After the commit the event stream names the calendars that changed, and clients ask their open queries again (D-107).

### 9.3 Write flow

```mermaid
sequenceDiagram
    participant B as Browser
    participant A as API and calendar service
    participant P as DAV provider
    participant S as SOGo
    participant D as PostgreSQL
    B->>A: command (If-Match, patch)
    A->>D: load object (raw, remote ETag)
    A->>P: ApplyAsync(command, current)
    P->>S: PUT with If-Match
    S-->>P: 204 and ETag
    P->>S: GET (read-back)
    S-->>P: stored object, ETag
    P-->>A: confirmed object
    A->>D: one transaction with object, index, occurrences
    A-->>B: confirmed event
```

1. The API authorises the ids (D-49) and checks the command against the calendar's capability flags; a violation is refused with `unsupported-by-account`.
2. The version given by the client must match the cached object; otherwise the answer is `state-mismatch` with the current representation.
3. The provider applies the command with the cached remote version as precondition and reads the result back.
4. The confirmed state is committed; the browser, which showed the change optimistically, reconciles with the answer.
5. **Repeating is safe without a stored outcome** (D-107): a repeated create finds its own resource (5.4); a repeated change fails the version check, and the client sees in the returned object that its change is already there.
6. **After a crash** between the PUT and the commit nothing needs repair: the next pass finds the new ETag and loads the object. `SplitSeries` has its own rule (8.7).

### 9.4 Conflicts

**Today** as below. The answer 412 carries the present event, task or contact in `current`. Without `If-Match` a change applies to the present version. A write that comes right after sign-in waits until the server has said who the person is.

| Situation | Handling |
|---|---|
| The provider reports `Conflict`: the object changed since it was cached | the calendar service parses the current object and compares it with the cached base. If none of the fields in the user's patch changed remotely (typically an attendee answered), it applies the command again on the current object, once. If the same fields changed, or the second attempt also conflicts, it stores the current object and answers with a conflict that contains the server version and the user's patch. The UI offers to apply the user's change again, which sends the command on the new version, or to drop it. cowlook never overwrites unconditionally |
| `Gone` | the object was deleted elsewhere; the cache is updated and the answer is `not-found` |
| Create answered with 409 | 5.4 |
| Outcome unknown (time-out after the request was sent) | read the resource. If it holds the patched values, the write counts as applied; otherwise it is repeated once with the precondition |
| Delete on SOGo | 5.4 |

### 9.4a Moving to another account (**today**)

Within an account an event or a task moves at its server and keeps its id. Between two accounts there is no such command, so cowlook makes a copy and then deletes the original. Contacts always go this way, also between two address books of one account.

1. **The copy comes first.** Whatever breaks off leaves an entry twice and never loses one. The text goes over as it is, with everything cowlook does not know.
2. The entry gets a new id there, which the client has chosen (`newId`). The same request once more after a lost answer finds it and answers the same. If a try that broke off has left a copy under this id, it is replaced by what the original says now. An entry with the same UID that was there before under another name is not touched; then the answer is `already-exists`.
3. The original is deleted only if it is still the version that was copied. If somebody has changed it meanwhile, the copy goes again and the answer is `state-mismatch`.
4. **A meeting stays**, because its server would write a cancellation to everybody and the other one a new invitation. The answer is `unsupported-by-account`; the form does not offer the calendars of other accounts, and says why if people are added afterwards. An organiser without attendees, whom some servers write into every event, is left out.
5. Times without a zone get the one of the person (`zone`) if the other server does not know such times.
6. "My Day" goes along with a task, its place by hand does not.
7. A distribution list stays in its address book, because it names people there. A contact who leaves is missing in lists of the old one, as after a deletion.

Tried with Radicale in both directions, and with calendars of the test mailcow.

### 9.5 Outages

Editing in a browser without a connection is not part of R1. When the back end is unreachable a calendar command fails as retryable, nothing is written to the cache, and the browser rolls its optimistic change back. Calendar commands are not queued on the server (D-108).

## 10. Invitations

### 10.1 Scheduling modes (D-27)

A calendar back end has one mode for each of two directions: **organiser mail** (invitation, update, cancellation) and **replies**. The API exposes the pair per calendar as `scheduling` with `organizerMail` and `replies`.

| Mode | Who sends the mail | Used by |
|---|---|---|
| `server` | the back end; cowlook writes the plain calendar object and sends nothing | SOGo side-by-side for both directions (R1); Microsoft Graph (R3) |
| `client` | cowlook, through the send pipeline of document 07 | R2; design below |
| `none` | nobody: attendees cannot be edited, an answer is stored and the organiser is not told | generic servers without scheduling and without a mail transport (R2) |

`server` is the mode on SOGo because phones and desktop programs write to the same calendars and rely on it.

**What SOGo does in mode `server`** (rules 1 to 3 and 5 are confirmed by G4 for attendees in the same and in another domain of the server):

1. It mails an invitation to every added attendee, a cancellation to every removed one, and an update to all others only when start, end, title, location, status or recurrence changed, including an occurrence that was taken out. Such a change also resets every attendee's response to "needs action". Any other change, for example to the description or a reminder, sends no mail.
2. It sends no mail about an event whose end, or whose last occurrence, lies in the past, and no cancellation to somebody who had declined.
3. It mails a reply when the user's own participation status changes, when an attendee takes an occurrence out of a series, and when an attendee's copy is deleted that is not already declined. No property of the event stops a reply.
4. It never reports to a DAV client that a mail could not be sent. cowlook cannot detect it and does not claim "sent"; the UI says that the server notifies the attendees.
5. It writes the event into the calendars of attendees on the same server and removes it on cancellation, provided that the calendar's owner is the organiser and that the attendee takes part and belongs to a domain SOGo resolves for the user. Attendees of other domains on the same mailcow count as external: they receive mail only.

6. It passes on **one change per write** to attendees on the same server. If a series moves together with its changed occurrences, the organiser sees the new time and the attendees keep the old one. After a second write in which the series alone differs SOGo hands over everything, without another mail (seen on the test server, 2026-12-28; 8.7). The one mail about such a change names only one occurrence.

Consequences for the user: while SOGo sends, there is no personal message, no choice of recipients, no way to save a relevant change or answer without telling anybody, no report of a failed mail, and the mail carries SOGo's wording.

**Full design (R2, WP-503): organiser mail in mode `client`.** `SCHEDULE-AGENT=CLIENT` on the `ORGANIZER` property stops SOGo's invitations, updates and cancellations; RFC 6638 puts the parameter on the `ATTENDEE` properties instead, so the position is part of the quirk profile. cowlook then sends iTIP messages (`multipart/alternative` with a text and an HTML summary, a `text/calendar; method=...` part, and the same data as `.ics` attachment) through the outbox after the calendar write was confirmed; a failed mail sets the state `invitationNotSent` or `replyNotSent` on the event with a retry action and never reverts the write. The drawback is that the marker stays in the stored event: when another CalDAV client later changes that meeting, nobody is notified until cowlook writes it again. That is why `client` is an operator's choice on SOGo and not the default. Replies cannot be switched to `client` on SOGo's public endpoint, because nothing stops SOGo's own reply.

Who applies scheduling mail that arrives in the mailbox is a second property of the back end, `InboundScheduling`: `BackEnd` (Microsoft Graph does it itself) or `Cowlook` (10.3). SOGo is `Cowlook`, because it processes such mail only in its own mail interface.

### 10.2 Detecting and reading invitations (D-111)

1. **Marker in the list.** Mail synchronisation derives the marker from the body structure alone: a `text/calendar` part with a `method` parameter (document 04). No calendar data is fetched or parsed. The marker triggers a calendar probe (9.1), because SOGo has normally already stored an invitation from a colleague.
2. **Card.** When the user opens a marked message, the client asks for its invitation. The server fetches the calendar part, capped at 256 KiB, and parses it with the line model under `ParseLimits` and the limits of 8.3. The part never reaches a browser as markup.
3. Messages in Drafts, Sent, Junk and Trash show the details without actions.
   A definition of a time zone in the message may contain at most 100 changes and 24 rules, and only rules a clock can have; with others the zone counts as unknown.
4. REQUEST, REPLY, CANCEL and COUNTER are processed (COUNTER: 10.4a); REFRESH is shown read-only; other methods, and calendar parts without a method, are ordinary attachments.

### 10.3 Correlation and incoming replies and cancellations

1. The addresses that mean "me" are the account's calendar user addresses (`UserAddresses`; for DAV the `calendar-user-address-set`), the account's own address and the address in the delivery headers of the message.
2. The message is correlated by UID and `RECURRENCE-ID` with all calendars of the account. If the event exists, the card shows the stored state.
3. Messages about the same event are ordered by `SEQUENCE`, then `DTSTAMP` (RFC 5546); an older one is labelled outdated and offers no actions.
4. **Taking effect when opened.** Reading a card changes nothing. If one of the two rows applies, the card carries `applyOnOpen`, and the client issues `apply` by itself:

| Message | Condition | Effect |
|---|---|---|
| REPLY | current; the sender is an attendee of the stored event; the user organises it | `ApplyAttendeeReply` on the organiser's copy. SOGo sends no mail when an organiser's write changes nothing but attendees' answers (read from source, G4) |
| CANCEL | current; the sender is the organiser of the stored event | `MarkCancelled`: the event stays in the calendar, marked as cancelled; the user removes it |

   "Sender" is the From address, or the `SENT-BY` value where present. There is no condition on authentication results: neither effect removes anything, and both are visible in the message and in the event.
5. An **updated REQUEST** never changes the calendar by itself. The card shows what changed and offers the answers; an answer stores the update as well (10.4). If the time did not change, "Update calendar" stores it without an answer.
6. Applying is idempotent: a REPLY whose status equals the stored one changes nothing. This is the normal case for attendees on the same SOGo server, whose answer SOGo has already written into the organiser's copy. No record of processed messages is needed.
7. A reply or cancellation from anybody else is displayed with a warning and changes nothing. A reply never adds an attendee.
   **Who organises.** An event from a mail that names the reader as its organiser would make SOGo write to everybody a stranger has put on the list, in the name of the reader. Such a request cannot be stored or
   answered. A published event (`PUBLISH`) is stored without organiser and attendees, as a note to the reader. An update that names another organiser than the stored event is shown as from a foreign sender and is not offered.
   The time at which an answer was written is kept (`core.attendee_reply`), so an older mail that is opened later does not win.
8. An invitation is not written to a calendar before the user responds or chooses "Add to calendar". Outlook shows unanswered invitations as tentative; this is a deliberate deviation (D-43).
9. Where `InboundScheduling` is `BackEnd`, cowlook applies nothing.

Until the organiser opens a reply from outside, the tracking list does not show it. This is the price of parsing nothing unasked; SOGo, too, processes such mail only in its own mail interface.

### 10.4 Responding from the reading pane or the calendar

Content and wording of the card and of the response controls are in `../specs/ui-05-calendar.md`, sections 10.2 and 10.3.

1. The client sends the answer for a message or an event and, for an event not yet stored, the target calendar (default: the calendar of 11.3).
2. If the event is stored in the version of the message, the service issues `Respond`: the own `ATTENDEE` line is patched (participation status; `RSVP` removed) with `If-Match`. Otherwise it issues `StoreInvitation`: the invitation is stored as received, without its `METHOD` and with the own status set. The organiser's properties stay byte-identical in both cases.
3. SOGo mails the reply as a side effect of the write, for a first save as well as for a later change (G4). It does so only when the status changes. When an update has moved the meeting and the user gives the same answer as before, the provider therefore stores the update with the status "needs action" first and writes the answer second; the organiser receives an answerless reply before the real one (G4). After a crash between the two, the card asks for the answer again.
4. The `ATTENDEE` in the reply is always the invited address. It must be one of the `UserAddresses`; on SOGo that includes aliases. For an invitation that arrived through a catch-all or domain-wide permission SOGo does not recognise the user and sends no reply (D-26). The answer is stored, and the card says that the organiser was not informed.
5. A decline keeps the event in the calendar as declined; whether it is shown is the setting `calendar.showDeclined`. When the user deletes the declined copy afterwards, SOGo sends no second reply.
6. Removing a cancelled meeting that the user had accepted deletes an attendee's copy. SOGo then sends the organiser a decline (10.1, rule 3); this is harmless and cannot be avoided.
7. A conflict follows 9.4.

### 10.4a Proposing another time (COUNTER)

SOGo knows no counter-proposals: it neither writes nor reads them. Therefore the mail is one of cowlook's own, and it is an ordinary message that the user sees and sends.

1. **Writing.** The client makes a draft with `proposal` (`invitationMessageId` or `eventId`, `occurrenceKey`, start and end; 05, 5.8) and with subject and text in the language of the user. The server checks that the user is an attendee and not the organiser, addresses the draft to the organiser, writes from the address that was invited, and keeps the calendar part in `core.draft.proposal`. Changing the text does not change the part; deleting the draft deletes it.
2. **The part** (`SeriesEditor.Propose`) is the stored or received event with `METHOD:COUNTER` and the new time: UID, `RECURRENCE-ID` and `SEQUENCE` as they were, a new `DTSTAMP`, the organiser, of the attendees only the user with `PARTSTAT=TENTATIVE`, and `X-MS-OLK-ORIGINALSTART` and `-END` as Outlook writes them. Other attendees, the description and reminders are left out; the rules of recurrence stay when the whole series is meant. It is the last alternative of the message (`text/calendar; method=COUNTER`), so a program that does not know it shows the text.
3. **Reading.** The card needs the user to be the organiser of the stored event and the sender to be an attendee of it; otherwise the rules of 10.3 for foreign senders apply. Some programs name every attendee in a proposal; the one with the address of the sender counts. A proposal for an older `SEQUENCE` is outdated, unless its time is already the time of the meeting: then the card says so.
4. **Taking over** (`apply` with `change: "time"`) is a click, never `applyOnOpen`. It changes start and end of the event or of the one occurrence like any other edit, with `If-Match`, and in the zone the meeting has already; SOGo tells all attendees. Refusing is a reply by hand: a DECLINECOUNTER is not sent, because few programs read it.

### 10.5 Sending and updating as organiser

| Step | What cowlook writes (mode `server`) | What SOGo mails |
|---|---|---|
| Create a meeting | the object with `ORGANIZER` and `ATTENDEE` lines (needs action, `RSVP=TRUE`) | an invitation to everybody |
| Change time, recurrence, title, location | the patched object | an update to everybody |
| Change the attendee list | the patched object | an invitation to added, a cancellation to removed ones |
| Other changes | the patched object | nothing |
| Cancel | the deletion of the resource | a cancellation |
| "This and following" (8.7) | the new series, then the shortened old one | an invitation for the new series, an update for the old one |

For an event whose last occurrence has ended SOGo sends nothing.

### 10.6 Free/busy while organising (after R1)

Busy intervals for users on the same back end and "no information" for everybody else, on SOGo through the scheduling POST of 5.7. **Today** built (`ICalendarSharing.ListBusyAsync`, `POST busy-times/query`), tried on mailcow. What SOGo does:

- It answers for up to 50 people in about 0.2 s, for somebody it does not know with `3.7;Invalid Calendar User`. An alias is not known either.
- Every event that is not marked as free is `BUSY`, private and tentative ones too, without title. The person's own calendars count all, those they subscribed to do not.
- A whole day comes as midnight to 23:59:59 in UTC, wherever the person is. cowlook takes it as that day in the zone of the viewer.
- Whoever may sign in can ask about everybody at the server, in SOGo as well. The answer never has more than times.
- The event that is being changed is among the busy times of everybody who takes part. The client leaves out one period that is exactly the stored time.

### 10.7 Restrictions on organiser identity

D-26 limits organiser and reply identities to what the calendar back end accepts.

- **SOGo: always the default identity.** SOGo replaces any organiser address it knows for the user (the mailbox address, visible aliases, alias-domain twins, external sender addresses) by the user's default identity, normally the mailbox address. An alias can therefore not organise a meeting. With an address SOGo does not know (wildcard, catch-all, free-form) it does no scheduling at all: no entry in other calendars and no mail.
- `CalendarBackEndInfo.OrganizerAddresses` has exactly one entry on SOGo, the mailbox address, and the event form shows it as text. A user who made another address the default in SOGo's own preferences organises with that one; cowlook cannot read this and shows the organiser the read-back delivers (G4).
- On other back ends (R2) document 07 intersects the set with the user's usable fixed identities (`IIdentityService.GetOrganizerAddressesAsync`), and the form offers a choice when more than one remains. A wildcard identity or a free-form address is never offered, in any scheduling mode (D-21).
- A create or update whose organiser is outside the set is rejected with `organizer-not-allowed` before any request is sent.
- **Calendars of other users.** Meetings cannot be organised in a calendar another user shared, even with write access (`Attendees` off). SOGo would make the owner the organiser and submit the mail under the owner's address with the acting user's credential, which mailcow normally refuses, and nobody would notice (D-96; read from source, G4).
- On Microsoft Graph the organiser is always the mailbox.

## 11. Reminders and per-user calendar metadata

### 11.1 Reminder feed

**Today** the feed also has the reminders of tasks. Of several reminders of one event that are over only the last one is listed. Left out are events that ended more than a day ago, tasks whose reminder is older than 30 days, declined and cancelled events.
A reminder more than 35 days before an event is found only 35 days before it. Point 4 is simpler: the client asks again whenever events, tasks or reminders change.

SOGo sends only e-mail alarms, through its own job; display reminders are raised by cowlook for open clients.

1. The feed is computed on the server: occurrences in the window joined with the reminders of their events, minus dismissed ones, plus snoozed ones at their new time. The trigger instant is the occurrence start (or end) plus the offset, or the absolute time. For `Floating` and `Date` occurrences the instant is computed in the user's display zone.
2. Only calendars the user has visible and has not excluded from reminders contribute.
3. The client asks for the feed (everything due and not dismissed, and what becomes due within 24 hours) at start-up and whenever the event stream says that reminders changed, and sets its own timers. The server keeps no timer per reminder.
4. The server announces a change when an event with a reminder inside the 24 hours changes and when another client snoozes or dismisses.
5. Reminders are shown only while cowlook is open in a browser, as in Outlook on the web (Q22). E-mail alarms are preserved and sent by SOGo without cowlook; creating them is later.

### 11.2 Snooze and dismiss

The state is one row per reminder: dismissed at, or snoozed until. It is keyed by the durable calendar id, the UID, the occurrence key and the alarm key, not by the event id, so it survives a purge and re-synchronisation of the cache (D-61, D-62). On DAV back ends the state lives only in cowlook: phones keep their own, and cowlook does not write acknowledgements into the resource, because every such write to a meeting passes through SOGo's scheduling logic. On Graph the provider calls the back end (`ServerReminderState`). "Dismiss all" dismisses everything currently due.

### 11.3 Per-user calendar metadata

CalDAV cannot carry everything the calendar list shows, and SOGo keeps part of it in its own preferences. cowlook stores the following per account and calendar, keyed by the durable calendar id (D-61). The data is durable: it exists nowhere else (D-62).

| Item (field in 05, 5.14) | Written through to the back end |
|---|---|
| Colour: one of the 15 standard colours or one custom colour (`color`, `isAutoColor`; D-36) | DAV `calendar-color` when writable, as on SOGo, so other clients show the same colour; Graph only when the colour maps to its presets |
| Position in the list (`sortOrder`) | no; SOGo ignores a change of its order property without an error |
| Visible or hidden (`isVisible`) | no |
| Display-name override for a shared calendar (`nameOverride`) | no |
| Reminders on or off for this calendar (`remindersEnabled`) | no |
| Whether events here make the owner busy for others (`makesBusy`) | yes, `schedule-calendar-transp` (RFC 6638, 9.1); SOGo has it, Radicale has not |

Initial values come from the server (name, colour); a calendar without a colour gets one by the order of `../specs/ui-01-design-system.md`, section 4.2.

**Today** colour, name, order, visibility, reminders and the two defaults (for events and for tasks) are one row of `core.calendar_preference` for each calendar and change through `PATCH calendars/{calendarId}`. A colour or name is also written to the server where the person may manage the
calendar, and a colour another program sets is taken over. The display zone is that of the browser and comes with every request.

The default calendar for new events is `calendar.defaultCalendarId` in the settings document, like working hours, first day of the week, display zone, default reminder and default duration (`../specs/ui-04-settings-rules-and-view.md`, 5.2 and 5.5); without a value the default calendar of the primary account's back end applies. The server reads the display zone from there for 8.4 and 11.1.

## 12. Web calendars

**R1.2: a notice.** SOGo refreshes its web calendars only from its own user interface, so they stop changing once that interface is no longer used. Over DAV they appear as ordinary calendars (G4), and cowlook cannot tell them apart. The calendar module therefore shows a notice once, when a user opens it for the first time: calendars subscribed from the web in SOGo are refreshed only when SOGo's calendar is opened (`../specs/ui-05-calendar.md`, 11.7). The operator guide says the same.

### 12.1 Calendars from elsewhere (today)

A person can add calendars that are not at the account's own server. A *source* is either one calendar file at an address (`web`, read-only) or a user at another CalDAV server (`server`, all calendars, written as well). It belongs to one account and is stored in `core.calendar_source`; address and password are encrypted together.

**One list.** `CombinedCalendarProvider` stands in front of the provider of the own server and shows both as one list of calendars. Synchronisation, writes, search and reminders do not know the difference. Keys of a source begin with `source/{id}`, and a path of the own server begins with a slash. New calendars, contacts and everything about the person (addresses, who organises) always come from the own server.

| | Web | Server |
|---|---|---|
| Read | the whole file, with `If-None-Match` if the server gave an `ETag` | as in 5.3, with the dialect *generic*; a path with `/SOGo/dav/` gets the dialect of SOGo |
| How often while somebody is here | every 3 hours | every 5 minutes |
| Taken apart | by UID; each entry gets the zones it uses; tasks are left out; the version is a hash of the entry without `DTSTAMP`, which many servers write anew every time | - |
| Kind and rights | `Subscription`, none | `External`: writing, but no invitations, no new colour or name at the server, no deletion of the calendar |
| Limits | 10 MiB, 20,000 entries | 100 calendars, 20,000 entries for each, 10 MiB for an answer |

A person has at most 20 sources.

**Failures** stay with the source. It keeps what was read, `problem` says why, and the next attempt comes after 5 minutes, then 10, 20 and so on up to 6 hours. A refused password is tried again after a day only, because many servers lock out whoever repeats it. "Synchronise now" makes every source due that nobody has asked for a minute. The own server comes first in every pass, but if it is down, nothing is read from the sources either.

**Finding the calendars** follows 4.3. If the home of the calendars is on another host, as with large providers, that host is used if it lies in the same domain; the password goes there too and nowhere else.

**Between servers** an entry is copied and then deleted at its old place. The copy is taken back if the original has changed meanwhile. If nobody knows whether the deletion worked, both stay. An event with attendees is refused, because deleting it would cancel the meeting.

**Invitations** from the mail are stored in and compared with calendars of the own server only. An answer in a calendar of a source is refused, because nobody here would tell the organiser.

Not tried: a real provider on the Internet. Tests use Radicale, SOGo in the rig (found by the bare host name through `/.well-known/caldav`), a scripted server and files. That large providers name another host was tried only as a rule, not on a connection. Google gives its calendars only as a file (the secret address in iCal format); its CalDAV needs OAuth2, which is not built.

### 12.2 Import of a file (**today** built)

**Contacts** come from a file in the same way (`ContactImportService`). `ContactFileReader` brings every card to the version the address book takes: of a card in another version the lines of addresses, numbers, postal addresses, websites, birthday and picture are written anew, all others stay. Version 2.1 is translated first: types without a name, quoted-printable over several lines, base64 pictures. A contact without a UID gets one from its content. Lists come behind the people they name and are stored in the form of the server (SOGo: `VLIST`); a member the book does not have is added if the list gives an address.

**Export** (`ExportService`) writes what the cache has. A calendar becomes one `VCALENDAR` with one definition of each zone; a list of SOGo becomes a card of the kind `group`. **Today** an entry that cannot be parsed is not lost: the calendar then comes in a ZIP file, with each such entry beside it as the server has it and a text that says so (`LeftOutEntries`).


`CalendarImportService` takes a file apart as for a calendar from the web and creates every event in a calendar of the person, 25 at a time, so that other work of the account gets its turn.

1. An event whose UID is in that calendar already is left alone. The name of the resource comes from the UID, so a repeated or interrupted import makes nothing twice.
2. Where the person is organiser or attendee, organiser and attendees are removed, because SOGo would otherwise mail them (D-96). Alarms that would send mail are removed as well.
3. Times without a zone get the zone of the person, where the server cannot keep them as they are.
4. Texts with a bare comma are written as RFC 5545 wants them. Radicale drops everything behind such a comma, and other servers may, too.
5. An event the server refuses is counted and does not stop the others. If the server cannot be reached the import stops, and what is stored by then is shown.
6. Tasks in the file are left out.

Tried against Radicale and against SOGo on the test server: a meeting of the person arrives without its people, and nothing appears at the attendee.

### 12.3 Publishing a calendar (today)

`CalendarPublishingService` answers `GET /publish/{secret}.ics` without a session, if `Publishing:Calendars` allows it. It is for programs that subscribe to calendars.

1. The secret has 256 random bits. The store has its SHA-256 to find the calendar and the secret itself encrypted, so that its owner can see the address again. An unknown, renewed or withdrawn address answers 404 and nothing else.
2. Only the owner's own calendars at their server, with events of the last 90 days and everything to come. Tasks, cancelled events and what the owner has declined are left out.
3. `ICalendarObjectEditor.CreateCopy` makes the text: never people, reminders, categories or properties of programs. `titles` keeps times and title, `busy` only times, and then free events are left out. A private event is always `busy`, and one private occurrence makes the whole series so. Below `everything` the UID is replaced, because it can say where an event comes from.
4. Before it answers, the calendar server is asked for changes, at most every ten minutes for one account and for 15 seconds at most. So a calendar stays right although its owner uses only a phone.
5. `ETag` changes with the events, the name, the detail and the day. 60 requests a minute from one address are the limit (`RateLimits.Published`).

## 13. Contacts and recipient suggestions (R1.0)

### 13.1 Address-book synchronisation (read-only, *should*)

**Today** all of this works, and people can create, change and delete contacts and create address books; Q6 is answered by the module of `../specs/ui-06-tasks-and-people.md`. A directory above the limit of the server is not copied. If a server has no personal address book, cowlook makes one.

R1 reads contacts for auto-complete and does not edit them (Q6). It needs the DAV client; if that is not yet built, R1.0 ships with the harvested recipients of 13.3 and the address books follow with R1.2 (WP-212, WP-403).

1. `ListAddressBooksAsync` returns the user's personal book, books shared with the user, SOGo's `collected` book (addresses SOGo's web interface gathered) and the global address book (5.8).
2. All of them are synchronised with the steps of 5.3 and stored raw.
3. Index per contact: display name, name parts, nickname, all e-mail addresses with their preference, organisation, and for lists the members. Other properties stay in the raw card until a contact card is built.
4. A SOGo `VLIST` names member cards; cowlook resolves them to addresses. A list that is picked as a recipient is expanded to its members.
5. A contact that cannot be parsed is stored with a failed status and skipped.

### 13.2 Directory search

SOGo's global address book is cached (5.8). Online search exists for the organisation directory of Microsoft Graph (R3).

### 13.3 Harvested recipients

| Source | Rule |
|---|---|
| Mail sent through cowlook | after the mail server accepted a message, its To, Cc and Bcc addresses are recorded with a use count and the time of last use (document 07 hands them over) |
| Sent folder | once per account, at first activation, the cached envelopes of the newest 2,000 messages in the Sent folder are scanned |
| Correspondents | From addresses of messages that carry the answered flag; lowest weight; never from Junk or Trash |

**Today** the first row works. Instead of the other two, the senders of all received mail in the store are searched while somebody types, ranked by their number. Nothing is
excluded but what the person has removed.

Excluded: the user's own addresses, syntactically invalid addresses and role addresses that cannot receive replies (`noreply`, `no-reply`, `do-not-reply`, `mailer-daemon`, `postmaster`). A user can remove a suggestion. The entry stays in the index as hidden: it is no longer suggested from harvested sources, while an address-book contact with that address still is. Writing to the address again brings it back.

### 13.4 The suggestion index and its ranking

There is one index per principal (D-26), covering all accounts, deduplicated by normalised address: domain in lower case and in ASCII form, local part compared without case.

```csharp
public sealed record Suggestion(
    string Address, string DisplayName,
    SuggestionKinds Kinds,                 // Contact, Directory, SentTo, Correspondent, List
    Guid? ContactId, bool IsList,
    int UseCount, DateTimeOffset? LastUsedUtc, double Score);

public interface ISuggestionIndex
{
    Task<SuggestionPage> QueryAsync(Guid principalId, string text, SuggestionContext context, int limit, CancellationToken ct);
    Task RecordUseAsync(Guid principalId, Guid accountId, IReadOnlyList<string> addresses, DateTimeOffset when, CancellationToken ct);
    Task HideAsync(Guid principalId, string address, CancellationToken ct);
}
```

**Today** three sources are asked one after the other and make one list of at most eight addresses: contacts, in the tiers below and personal books before the directory; the people somebody wrote to (`cache.suggestion`), by use; senders of received mail.
What is typed must begin the address, the name or a word of the name. There is no common score. Distribution lists come first in the field, and choosing one adds its members.

- Name. The display name comes from the best source: address book, then directory, then the name most recently used in a sent message.
- Matching. The query is split into terms; every term must be a prefix of a token of the entry. Tokens are the words of the display name (lower case, diacritics folded), the local part, its segments, and the domain.
- Ranking. Own sending first, then address book, directory, correspondents:

```
score = 100 * matchTier        // 3: the display name starts with the query
                               // 2: a name word or the local part starts with a term
                               // 1: only the domain or a segment matches
      +  40 * frecency         // min(1, ln(1 + useCount) / ln(51)) * 2^(-daysSinceLastUse / 90)
      + sourceWeight           // 30 address book, 20 directory, 10 sent-to only, 0 correspondent
      +   5 if the entry is known to the account the user composes from
```

  Ties are broken by display name, then address. An ordering fixture fixes the weights.
- Flow. The query answers from the store at once. A second, online call exists only for accounts with an online directory (R3; `directorySearch`, 05, section 5.17).
- Consumers: the recipient fields of compose, the attendee picker and the address conditions of the rules editor.
- The index is rebuildable from address books and mail; after a purge of the cache a hidden entry can return.

## 14. Microsoft Graph, time-zone identifiers, test corpus and spikes

### 14.1 What Microsoft Graph changes (R3)

The neutral model, the store, the commands and the API stay the same; document 13 specifies the provider (its sections 6.7, 6.8 and 8.6 to 8.9). This document already allows for the differences: Graph JSON is the raw payload and there is no patcher; `ExpansionMode.Server` fills the occurrence rows without the expander (8.4); the flags leave out free-form recurrence and floating times and allow one reminder (3.3); reminder state lives in the back end (`ServerReminderState`); scheduling is `server` in both directions with `SchedulingMessage` set, and `InboundScheduling` is `BackEnd` (10.1). The account of a shared mailbox (D-94) has mail only and no calendar.

### 14.2 Time-zone identifiers

1. Stored form: an IANA identifier plus the identifier found in the payload (6.2).
2. Resolution order: the time-zone database identifier, including its aliases; the Windows name, through the mapping table of the time-zone library; the definition embedded in the object (VTIMEZONE); a fixed offset taken from the value, with the flag `ZoneFallback`, which the UI shows as a warning. Graph's custom-zone marker goes straight to the last step.
3. Written form: IANA identifiers on DAV, with a generated definition (7.3); Windows or IANA names as Graph accepts them.
4. The server uses one time-zone database, the one shipped with NodaTime, and records its version (8.4). The client keeps its own time-zone data (D-41) and receives UTC instants and event-zone wall times, so a different database version in the browser can affect only the conversion to the display zone.
5. The API never emits a Windows name.

### 14.3 Test corpus

The suites are written before the code they test (D-35, D-42). Large or externally licensed inputs are kept outside the repository; all personal data is synthetic.

| Suite | Content |
|---|---|
| Recurrence | every rule example of RFC 5545 with its expected dates; the recurrence suite that ships with Ical.Net, after a licence check; `COUNT`, `UNTIL`, `BYSETPOS`, extra and excluded dates |
| Zones and daylight saving | Europe/Berlin and America/New_York transitions, Australia/Lord_Howe (30-minute shift), Asia/Kathmandu (+05:45), Pacific/Apia (skipped day in 2011), all-day events seen from distant zones, one series across both transitions, the gap and overlap rules of 8.5 (R12 2.11) |
| Real-world objects | objects as SOGo stores them (captured in G4), Exchange and Outlook invitations with Windows zone names and custom definitions, Google, Apple and Thunderbird objects, REQUEST, REPLY, CANCEL and COUNTER messages |
| Hostile input | frequencies of seconds, huge counts, very long lines, deep nesting, a missing end, two rules, unknown zones, attendee addresses that are not `mailto:`, comma lists in unknown properties, an exception identified in UTC against a zoned master, exceptions without a master |
| Patcher golden files | byte-identical round trip of untouched objects; one expected difference per command |
| vCards | SOGo vCard 3.0, `VLIST`, groups, vCard 4, vCard 2.1 encodings |
| Protocol | recorded SOGo answers (G4); the full mailcow rig nightly (D-42); a Radicale container for the generic profile (R2) |
| Ranking | ordering cases for 13.4 |

### 14.4 What G4 must show

G4 runs against the public endpoint with an app password. The expected results are those read from source (5, 10.1).

| # | Observation on a real mailcow | Decides |
|---|---|---|
| a | PROPFIND, REPORT, PUT, DELETE, MKCALENDAR and PROPPATCH work for a mailbox; the first access creates the default calendar and address book; the answers for a deleted and a disabled app password and for an inactive mailbox | D-25, 5.1 |
| b | Latency of a probe and of a multiget of 50, including the share of mailcow's password check; behaviour with connection reuse; throughput at the request gate of 5.5 beside ActiveSync clients (with G8) | 5.5, 9.1 |
| c | Collection tag behaviour for create, change and delete, also for two changes within one second; ETag format; how `@` appears in hrefs; how group calendars and subscribed calendars appear in the home | 5.2, 5.3 |
| d | Difference between a PUT body and the stored object, including a time-zone definition generated by cowlook and a floating time; a stale concrete `If-Match` on PUT and on DELETE; `If-None-Match: *` on create; duplicate UID; lower `SEQUENCE` | 5.4, 5.6 |
| e | Invitation matrix: attendee (same domain, other domain on the same server, external) x action (create, change time, change description only, add or remove attendee, cancel, split a series, first attendee save, later status change, the two writes of 10.4 rule 3, delete of an accepted and of a declined copy, `ApplyAttendeeReply`, `MarkCancelled`, an event in the past). Recorded: every mail that leaves with sender and method, writes into other users' calendars, the stored object, added latency. The same once with the marker of 10.1, for R2 | D-27, 10.1 to 10.5 |
| f | The organiser as stored when the request names the mailbox address, an alias, an alias-domain twin, an external address or a wildcard-granted address; a different default identity in SOGo's preferences; replies under an alias; a meeting in a calendar of another user | D-26, 10.7 |
| g | A resource as attendee: automatic acceptance, refusal when occupied; an attendee who blocks invitations | 5.6 |
| h | The global address book: listing, multiget, collection tag; the collected book | 5.8, 13.1 |
| i | How an existing SOGo web calendar appears over DAV, and whether anything tells it apart | 12 |

Listing and subscribing to a colleague's calendars and free/busy are tried when they are built (after R1).

Decision rule (D-27). `server` stays if, in row (e) without the marker, every recipient gets exactly one correct mail for every action and `ApplyAttendeeReply` causes none. If SOGo's organiser mail is missing or wrong for actions that matter and the marker reliably suppresses it, mode `client` for organiser mail moves into R1.2. If neither works, the stop rule of `../plan/01-roadmap.md` applies.

### 14.5 What G9 must show

1. Both Ical.Net lines build and run on .NET 11.
2. Every generated skeleton parses in both lines.
3. The occurrence sets from the recurrence and zone suites of 14.3 equal the expected sets; every difference is listed per line.
4. The limits of 8.3 stop every hostile rule, and expansion can be abandoned between occurrences.
5. Expansion is safe on several threads; the 5.x line resolves zones through a process-wide static (R08).
6. Cost: materialising 10,000 mixed series for the window of 8.4 on one core. Target under 30 s; this bounds the rebuild jobs of 8.4.
7. A VTIMEZONE can be generated for every IANA zone of the zone suite. Its acceptance by SOGo is part of G4 row (d).

Outcome (2026-12-28): neither line. The evaluator of cowlook's own passes the suites of 14.3, a random comparison with 5.2.4 found the differences in the library, and zones and vCards need no library either (`../plan/03-spikes.md`, G9). Point 6 was not measured.

## 15. Acceptance criteria

"Rig" is the mailcow test server, "recorded" the recorded SOGo answers of 14.3.

**R1.0, suggestions**

| # | Criterion | Tested on |
|---|---|---|
| 1 | Typing two letters of a name returns suggestions within 100 ms without any DAV request, with addresses the user wrote to recently ranked first; where address books are built, entries of the global address book are among them. | unit, rig |
| 2 | A removed suggestion does not return from harvested sources until the user writes to the address again. | unit |

**R1.2, calendar**

| # | Criterion | Tested on |
|---|---|---|
| 3 | A user's SOGo calendars appear with name, colour and access right; every DAV request authenticates with the account's temporary app password. | rig |
| 4 | A DAV request is sent only for ids that the session's principal owns; a test that swaps ids between two principals gets a refusal and SOGo receives no request. | recorded |
| 5 | After a 401 cowlook sends no further DAV request with that password. | recorded |
| 6 | A change made by another client on SOGo is visible within one polling interval: 90 s plus jitter while a calendar view or the agenda pane is open, 10 minutes otherwise. Apart from own writes and the arrival of invitation mail, no other calendar request is sent between two probes. | rig, recorded |
| 7 | After any write the cached raw resource equals what a fresh GET returns. | rig |
| 8 | Editing one property of a foreign object changes only that property's lines and the housekeeping lines of 7.3, for every command. | unit (golden files) |
| 9 | A week view over ten calendars is answered by one range query on occurrence rows and contains no occurrence outside the requested range in the viewer's zone. | database test |
| 10 | Every fixture of the recurrence and zone suites passes, among them: a weekly series in Europe/Berlin keeps its local time across both transitions; an all-day event shows on the same date in Pacific/Auckland and America/Los_Angeles; a rule outside the six patterns is preserved on save. | unit |
| 11 | "This occurrence" creates an exception or an excluded date, "whole series" patches the master, "this and following" produces two series without `RANGE=THISANDFUTURE`; a phone or a second DAV client reads each result correctly. | rig |
| 12 | Killing the server at each step of `SplitSeries` leaves, after the next activation, either the unchanged old series or both parts complete, never a gap and never doubled occurrences. | recorded |
| 13 | A hostile rule does not occupy a worker for longer than the time budget and yields a flagged object. | unit |
| 14 | When an object changed remotely in fields the user did not touch, the user's edit succeeds without a prompt; when the same field changed, the user is asked, and nothing is overwritten without a precondition. | recorded |
| 15 | With the back end unreachable a calendar command fails as retryable and leaves the cache unchanged. | recorded |
| 16 | Synchronising a mailbox with invitation mail fetches and parses no calendar part. Opening one shows the card; accept, tentative and decline write the user's status, and every invitation can be answered without SOGo's interface. | recorded, rig |
| 17 | For one action of a user, exactly one invitation, update, cancellation or reply reaches each attendee or the organiser, for every cell of G4 row (e) without the marker, except the answerless reply of 10.4 rule 3. | rig |
| 18 | Opening a reply from an external attendee updates that attendee's status and causes no mail; opening a cancellation from the organiser marks the event; the same messages from anybody else, and any update, change nothing without a click. Opening a message twice, or in two tabs, changes nothing the second time. | recorded, rig |
| 19 | No request with an organiser other than the user's default identity leaves cowlook. A command with `notify`, `message` or `sendReply` is refused while both modes are `server`. | recorded |
| 20 | A due reminder appears in every open client; snooze or dismiss in one client updates the others; the state survives a purge and re-synchronisation of the cache. | end-to-end |
| 21 | A calendar colour changed in cowlook is visible to another CalDAV client of the same user. | rig |
| 22 | Tasks stored in a SOGo calendar are unchanged after any sequence of cowlook operations on that calendar. | rig |
| 23 | No floating time is ever sent to SOGo. | recorded |
| 24 | A failure of calendar or contact synchronisation for one account stops neither that account's mail nor any other account (D-38), except a refused app password, which ends the sessions of that mailbox. | recorded |

## 16. Needs from the API

Document 05 answers every need; the numbers are used by its coverage table.

| # | Need | Release |
|---|---|---|
| 1 | Calendars across accounts with access, kind, capabilities, limits, scheduling modes, synchronisation status and the user's metadata; changing colour, order, visibility | R1.2 |
| 2 | Event window query with the display zone; expanded occurrences; completeness | R1.2 |
| 3 | Event detail with attendees, reminders, recurrence, plain-text description, object flags, ETag | R1.2 |
| 4 | The commands of 8.7 with `If-Match`; the write model of an event (fields, times, recurrence pattern, reminders); confirmed objects; typed problems | R1.2 |
| 5 | Stream announcements for calendars (which one), reminders and suggestions | R1.0, R1.2 |
| 6 | Invitation marker in the list; invitation summary of a message with `applyOnOpen`; respond; `apply` with `add`, `update`, `reply`, `cancel`; remove a cancelled event | R1.2 |
| 7 | Reminder feed, snooze, dismiss | R1.2 |
| 8 | Suggestions, removing, list expansion | R1.0 |
| 9 | Announcement that a calendar is in view | R1.2 |
| 10 | Creating, renaming, deleting calendars; free/busy; subscriptions; `.ics` import; opening a colleague's calendar; categories; contact card | after R1 |
| 11 | Scheduling state of an event with retry | R2, with mode `client` |

## 17. Needs from storage

1. Rebuildable (R1.2): collections with their position; objects with raw text; event index; occurrences (6.1, 6.3); on an object the note of an unfinished split (8.7: occurrence key and new event id).
2. Rebuildable (R1.0): address books, contacts, suggestion index (13).
3. Durable (R1.2): calendar metadata (11.3) and reminder state (11.2), keyed by the durable calendar id (D-61).
4. One transaction covers an object, its index rows, its occurrences, the change counter and, with the last batch, the collection position (9.2). A cache purge removes the rebuildable rows only; a recreated mailbox loses the durable rows as well (D-67).

Not needed in R1: records of processed invitations, subscriptions, categories, queued invitation mail.

## 18. Configuration needs

| # | Need | Release |
|---|---|---|
| 1 | Root address of SOGo's DAV endpoint, if it is not the default below the mailcow address (`Dav:BaseUrl`) | R1.2, or with address books |
| 2 | The request gate (`Dav:MaxConcurrentRequests`) | as 1 |
| 3 | A switch for the calendar module (`Features:Calendar`) | R1.2 |
| 4 | Generic servers: endpoints, user name format, profile, scheduling modes, redirect targets | R2 |

All other numbers of this document are constants (D-115).

## 19. Open issues

1. **Large directories.** A global address book above 5,000 entries yields no suggestions (5.8). The limit is raised if G4 row (h) and G8 allow it.
2. **Reminder state is not shared with phones** (11.2). Acknowledging on the server is a write to a scheduling-relevant object on SOGo. Not scheduled.
3. **Web calendars** cannot be told apart from ordinary ones over DAV; the notice of 12 goes to every user, also to those who have none.

**Unverified**: what G4 lists as not covered (`../plan/03-spikes.md`), section 12, and the numbers in 5.5 and 9.1 (G8).
