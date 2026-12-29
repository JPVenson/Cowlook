# 08 - CalDAV, CardDAV and iCalendar/vCard in .NET; SOGo as the DAV server; a provider-neutral calendar and contacts model

> cowlook research report | 2026-12-26 | status: draft, not yet cross-verified

Path prefixes: `sogo/` = sogo@9e2adee, `mc/` = mailcow-dockerized@2dbcac6, `mcdocs/` = mailcow-dockerized-docs@9798373, `ical5/` = ical.net tag v5.2.4 (9efe46c), `ical6/` = ical.net tag v6.0.0-pre.3 (a222570), `wino/` = Wino-Mail@da19d39, `ncmail/` = nextcloud-mail@5d0a91f. Claims rest on source or documentation read today unless marked UNVERIFIED or "secondary sources"; nothing was executed. "Source reading" marks conclusions that still need a test run.

## 1. Executive summary

- **No .NET CalDAV/CardDAV client library is worth depending on.** The NuGet candidates have almost no adoption and `WebDav.Client` has no REPORT or MKCALENDAR. Build a thin DAV client on `HttpClient` and `System.Xml.Linq`, as Wino-Mail does.
- **Ical.Net is the only serious iCalendar library, but it is a reader, not a faithful writer.** Neither 5.2.4 nor 6.0.0-pre.3 round-trips foreign data losslessly and neither evaluates `RECURRENCE-ID;RANGE=THISANDFUTURE`.
- **Write path: patch the stored raw resource at content-line level**, changing only the touched properties. Wino-Mail arrived at the same design.
- **Ical.Net version: plan for the v6 line** (override matching by instant, per-calendar time-zone provider with VTIMEZONE fallback) behind an internal interface, with 5.2.4 as fallback. Feeding the library only a "recurrence skeleton" makes the choice low-risk.
- **SOGo is a complete CalDAV/CardDAV backend**: sync-collection, ctag, multiget, time-range queries, MKCALENDAR, PROPPATCH, VTODO, a searchable global address book and a proprietary DAV API for ACLs and subscriptions.
- **SOGo schedules on the server and mails iMIP itself; a CalDAV client cannot reliably switch that off.** For SOGo calendars cowlook writes the calendar object and never sends REQUEST, REPLY or CANCEL mail.
- **SOGo does not process inbound iMIP automatically**; accept and decline exist only in SOGo's own mail UI. cowlook must implement RSVP from the reading pane.
- **In mailcow the calendars and contacts live inside SOGo.** "Replacing SOGo" can only mean replacing its web UI; the container has to stay as headless DAV and ActiveSync backend unless a DAV server role is added to the scope.
- **SOGo web-calendar subscriptions refresh only when SOGo's UI asks.** Without that UI they go stale; cowlook needs its own ICS subscription feature.
- **Storage: raw resource + parsed index + materialised occurrence window** in PostgreSQL with four time kinds (UTC, zoned, floating, date). Graph events fit the same tables.
- **Sync without push:** one `PROPFIND Depth: 1` on the calendar home per poll, then sync-collection and multiget for changed collections. mailcow gives SOGo 20 workers, shared with ActiveSync, so concurrency must be capped. Background polling needs a stored credential or a trusted channel, which collides with pure pass-through authentication.
- **Contacts:** one per-user suggestion index fed by CardDAV books, GAL search, harvested recipients and Graph people, ranked by frecency.

## 2. Findings

### 2.1 .NET library survey

| Layer | Candidates (NuGet and GitHub data fetched today) | Verdict |
|---|---|---|
| WebDAV | `WebDav.Client` 2.9.0 (MIT, 2025-03-30, 3.6 M downloads): Propfind, Proppatch, Mkcol, Put, Delete, Lock, Search only | No REPORT or MKCALENDAR; insufficient |
| CalDAV/CardDAV client | `jvilalta.CalDAV` 2.3.0 (4 stars), `HaemmerElectronics.SeppPenner.CalDAVNet` 1.1.0 (fork of archived `markatk/CalDAV.NET`), `AMWD.Protocols.CalDAV`/`.CardDAV` 0.1.1 (0 stars), `BrandUp.CardDav.Client` 1.0.14 (2022); commercial: nsoftware IPWorks, ITHit.Collab | **Build.** No sign of sync-collection, scheduling or quirk handling in the free ones |
| iCalendar | `Ical.Net` 5.2.4 / 6.0.0-pre.3 (MIT, 43 M downloads, 987 stars, pushed today). Watch list: `ClosureOSS.Calendare.VSyntaxReader` 0.7.1 (server-oriented, 0 stars), `Meziantou.Framework.Scheduling` (RRULE only) | **Reuse Ical.Net** as recurrence and time-zone engine |
| vCard | `FolkerKinzel.VCards` 8.2.0 (MIT, 2026-07-12, net10.0, vCard 2.1/3.0/4.0, RFC 6868/9554); `vCardLib.dll` 6.3.2; `MixERP.Net.VCards` (2017) | **Reuse FolkerKinzel.VCards**; add a small parser for SOGo `VLIST` |
| Time zones | NodaTime 3.3.7 TZDB with `TzdbDateTimeZoneSource` Windows mapping (already used inside Ical.Net) | Reuse; no extra package |

Prior art to read but not copy: Wino-Mail (GPL-3.0, .NET 11; own client about 2.8 k lines, ICS mutator 1.9 k, DAV engines 7 k; `wino/src/Wino.Services/CalDav*.cs`, `wino/src/Wino.Providers.Dav/`) and Outlook CalDav Synchronizer (AGPL-3.0).

**Ical.Net 5.2.4 versus 6.0.0-pre.3**

| Aspect | 5.2.4 (stable, 2026-10-31) | 6.0.0-pre.3 (2026-12-07; pre.1 2026-10-05) |
|---|---|---|
| Targets | net8.0, net6.0, netstandard2.x (`ical5/Ical.Net/Ical.Net.csproj:3`) | net10.0, net8.0, netstandard2.0 (`ical6/Ical.Net/Ical.Net.csproj:3`) |
| Date-time | `CalDateTime` wraps `DateTime` with arithmetic, `Value`, `AsUtc` | Non-arithmetic value; conversion through NodaTime (`release-notes.md`, 6.0.0-pre.1) |
| Occurrences | `GetOccurrences(CalDateTime? start)` -> `Occurrence.Period` | `GetOccurrences(DateTimeZone, Instant?)` -> `Start`/`End` as `ZonedDateTime` |
| Override matching | Key `(Uid, DateTime)` from `RecurrenceId.Value` without zone normalisation (`ical5/Ical.Net/Calendar.cs:225-229,265`): an override with RECURRENCE-ID in UTC against a DTSTART with TZID does not match and shows twice (source reading) | Key `(Uid, Instant)` (`ical6/Ical.Net/Calendar.cs:243,314`) |
| Time zones | Process-global static resolver, fuzzy matching, unknown TZID throws, VTIMEZONE bodies unused (`ical5/Ical.Net/DefaultTimeZoneResolver.cs`, `TimeZoneResolvers.cs:16-22`) | Per-calendar provider: TZDB with Windows ids and aliases, then the calendar's own VTIMEZONEs (`ical6/Ical.Net/Calendar.cs:464`, `CalendarTimeZoneProviders.cs:115-164`) |
| Rules | Several RRULEs and EXRULE (obsolete) | One RRULE; EXRULE removed |
| THISANDFUTURE | Not evaluated | Not evaluated: "Only ThisInstance is supported for now" (`ical6/Ical.Net/Calendar.cs:251,296`; issue #455, open since 2019) |
| Unknown properties | One string, re-escaped as TEXT on write (`ical5/Ical.Net/Serialization/DataTypes/StringSerializer.cs:392-413`) | New reader takes "a single TEXT value from a comma-separated list" (`ical6/Ical.Net/Serialization/CalendarReader.cs:729`, `ConverterMap.cs:25`), so `X-FOO:a,b` keeps `a`; properties are sorted alphabetically by default (`CalendarSerializerOptions.cs:33`) (source reading) |
| Non-`mailto:` attendees | `mailto:` prepended to any value; failures swallowed and the attendee dropped (`ical5/.../AttendeeSerializer.cs:28-52`) | Same prefixing, but a failure aborts the whole calendar (`ical6/.../Converters/AttendeeConverter.cs:18-33`; PR #1069, open 2026-12-24) |
| DST | Evaluates wall-clock values, resolves leniently (`ical5/Ical.Net/Utility/DateUtil.cs:66-80`) | New engine had a drift bug after DST gaps, fixed in pre.2 and pre.3 (#1016, #1031) |
| Other | Open bug #985 (repeated BYMONTH with COUNT) | Public API still shrinking (pre.3 made evaluators internal) |
| Both | Lazy, unbounded enumeration for open-ended rules; guard `EvaluationOptions.MaxUnmatchedIncrementsLimit`; reflection based, PR #977 reports silently wrong output under trimming | |

No benchmark figures are published in the repository; the release notes claim reduced allocations and a faster UTF-8 serializer for v6. Ical.Net belongs on the server only, untrimmed.

### 2.2 Minimal but correct CalDAV client flow

| # | Step | Request and rules |
|---|---|---|
| 1 | Bootstrap | Configured URL, else `/.well-known/caldav`; `PROPFIND Depth: 0` for `DAV:current-user-principal` (RFC 6764 s.6, RFC 5397). Follow redirects by hand: .NET clears `Authorization` on redirect (dotnet/runtime `RedirectHandler.cs:53`) and mailcow answers the well-known URL with a 301 (`mc/data/conf/nginx/templates/sites-default.conf.j2:88-89`). Cache the principal URL. |
| 2 | Principal | `PROPFIND Depth: 0`: `calendar-home-set` (RFC 4791 s.6.2.1), `calendar-user-address-set`, `schedule-inbox-URL`, `schedule-outbox-URL` (RFC 6638 s.2), `addressbook-home-set`. `OPTIONS` for the `DAV:` header (`calendar-auto-schedule`, `calendar-managed-attachments`). |
| 3 | Collections | `PROPFIND Depth: 1` on the home: `resourcetype`, `displayname`, `calendar-description`, `calendar-timezone`, `supported-calendar-component-set`, `current-user-privilege-set`, `owner`, `supported-report-set`, `sync-token`, CS `getctag`, Apple `calendar-color` and `calendar-order`, `schedule-calendar-transp`, `max-resource-size`. Keep `C:calendar` resource types only; read-only when write privileges are missing. |
| 4 | Initial sync | `REPORT sync-collection`, empty token, `sync-level 1`, `Depth: 0`, property `getetag` (RFC 6578 s.3.2). Fallback: `PROPFIND Depth: 1 getetag`. |
| 5 | Download | `calendar-multiget` (RFC 4791 s.7.9) in batches of about 50, hrefs as absolute paths (iCloud rejects absolute URLs, `wino/src/Wino.Services/CalDavClient.Sync.cs:335-345`); match answers by normalised href; fallback GET. |
| 6 | Incremental | Compare `getctag`/`sync-token` from step 3; for changed collections `sync-collection` with the stored token. Handle 207 with a 507 entry (truncated, repeat with the new token, RFC 6578 s.3.6) and `DAV:valid-sync-token` (full etag diff). Without sync-collection: etag listing and diff. |
| 7 | Range query | `calendar-query` with `time-range` (RFC 4791 s.7.8, s.9.9) only for history outside the cached window. Never rely on `expand`. |
| 8 | Write | Create: `PUT <collection>/<uuid>.ics` with `If-None-Match: *`; update and delete with `If-Match`. One resource holds all components of one UID and no METHOD (RFC 4791 s.4.1). Re-read after every write: a server that altered the data must not return a strong ETag (s.5.3.4), yet SOGo does. |
| 9 | Manage | `MKCALENDAR` (s.5.3.1) or extended MKCOL (RFC 5689); `PROPPATCH` name, colour, description; `DELETE` collection. |
| 10 | Free-busy | Others: POST a VFREEBUSY REQUEST to the schedule outbox (RFC 6638). Own collection: `free-busy-query` (RFC 4791 s.7.10). Support varies. |
| 11 | Scheduling | Implicit (RFC 6638): organiser PUTs the event with ATTENDEEs, attendee PUTs only the own PARTSTAT, the server delivers. `SCHEDULE-AGENT=CLIENT` (s.7.1) takes over, `Schedule-Reply: F` (s.8.1) deletes silently. One mode per backend, never both. |
| 12 | Attachments | URL `ATTACH`, small inline base64, or managed attachments (RFC 8607) when advertised. |
| 13 | Errors | 401: stop and flag the account. 403/409: read the `DAV:error` precondition (`no-uid-conflict`, `supported-calendar-component`, `max-resource-size`). 404 gone. 412 conflict path. 429/503 honour `Retry-After`. Unsupported REPORT: downgrade the strategy and remember it. Parse XML with DTDs prohibited. |

**CardDAV differences (RFC 6352):** `/.well-known/carddav`; `addressbook-home-set` (s.7.1.1); `CARD:addressbook` collections with `supported-address-data` and `max-resource-size`; the same sync with `addressbook-multiget` (s.8.7); search by `addressbook-query` (s.8.6) with `limit/nresults` (s.10.6); collections created by extended MKCOL (s.6.3.1); vCard 3.0 is mandatory.

### 2.3 SOGo specifics (SOGo 5.12.14 as shipped by mailcow)

| Topic | Behaviour | Evidence |
|---|---|---|
| URLs | `/SOGo/dav/<user>/` principal, `Calendar/<id>/`, `Contacts/<id>/`, default id `personal`; SRV with TXT `path=/SOGo/dav/` | `mcdocs/docs/client/client-manual.en.md:18-24`, `docs/getstarted/prerequisite-dns.en.md:64-67` |
| Reports | `calendar-query`, `calendar-multiget`, `addressbook-query`, `addressbook-multiget`, `sync-collection`, `expand-property`, principal searches; no `free-busy-query` | `sogo/SoObjects/SOGo/DAVReportMap.plist:3-23` |
| Compliance | `calendar-access, calendar-schedule, calendar-auto-schedule, calendar-proxy, calendar-query-extended, extended-mkcol`; no managed attachments | `sogo/SoObjects/SOGo/SOGoObject.m:1240-1250` |
| Sync token | Bare integer (seconds of last change), identical to the ctag, not a URI as RFC 6578 s.3.2 requires; deletions reported as 404 from tombstones; no `limit` | `sogo/SoObjects/SOGo/SOGoGCSFolder.m:916-925,1269-1296,1431-1432,1489-1495`; SOPE `DAVPropMap.plist:147,180` |
| ETag | Version counter `"gcs<n>"`, returned on PUT although SOGo re-serialises the object, raises SEQUENCE and fixes PARTSTAT, RSVP and ORGANIZER | `sogo/SoObjects/SOGo/SOGoContentObject.m:409-412`; `sogo/SoObjects/Appointments/SOGoAppointmentObject.m:1210,2144-2180,2964` |
| Collection properties | `calendar-color` as `#RRGGBBFF`, writable; `calendar-order` read-only (set fails silently); description and `schedule-calendar-transp` writable; VEVENT, VFREEBUSY and VTODO share one collection | `sogo/SoObjects/Appointments/SOGoAppointmentFolder.m:2080-2129,2612-2643,2703-2729` |
| MKCALENDAR | Supported; 405 if the name exists | `sogo/SoObjects/Appointments/SOGoAppointmentFolders.m:389-425` |
| Time-range query | No expansion: every recurring event whose series has not ended before the range start is returned; a query with only the outer `VCALENDAR` comp-filter matches nothing (source reading) | `SOGoAppointmentFolder.m:1906,1949-1962,2188-2189` |
| Free-busy | POST VFREEBUSY to the outbox (the `personal` calendar), or GET `freebusy.ifb` | `SOGoAppointmentFolder.m:2436-2571`; `sogo/SoObjects/Appointments/SOGoUserFolder+Appointments.m:186-194`; `sogo/Documentation/SOGoInstallationGuide.asciidoc:3482` |
| Subscribed calendars | Extra children of the subscriber's home named `<owner>_<folder>`; rights via `current-user-privilege-set` | `sogo/SoObjects/SOGo/SOGoParentFolder.m:561-599`, `SOGoGCSFolder.m:158-165` |
| Sharing over DAV | Proprietary but complete: `POST` of `<acl-query xmlns="urn:inverse:params:xml:ns:inverse-dav">` (`set-roles`, `add-user`, `remove-user`, `user-list`, `roles`) and `<subscribe/>`, `<unsubscribe/>` | `sogo/SoObjects/SOGo/SOGoObject.m:1382-1530`, `SOGoGCSFolder.m:1078-1140`, `sogo/Tests/lib/utilities.js:59-153` |
| Web calendars | Normal folders whose content is fetched only by a UI action or at UI login | `SOGoAppointmentFolders.m:156-204,583-621`; `sogo/UI/Scheduler/UIxCalFolderActions.m:138-156` |
| Scheduling | On PUT and DELETE SOGo writes into local attendees' calendars and mails invitations, updates, cancellations and replies; an attendee's delete becomes DECLINED | `SOGoAppointmentObject.m:2449-2846,1968-2040`; `mc/data/conf/sogo/sogo.conf:10` |
| Suppression | Non-standard and incomplete: organiser mails stop only with `SCHEDULE-AGENT` on ORGANIZER; a first attendee PUT checks the user's ATTENDEE; a later PARTSTAT change always mails. Also `X-SOGo-Send-Appointment-Notifications` and a per-user preference | `SOGoAppointmentObject.m:555-570,2541,2555,1612-1708`; `sogo/SoObjects/Appointments/SOGoCalendarComponent.m:801,1055-1058` |
| Mail format | `multipart/mixed` with `text/calendar; method=...`, header `x-sogo-message-type`; SMTP AUTH as the acting user | `SOGoCalendarComponent.m:751-774,886-895`; `sogo/SoObjects/SOGo/SOGoMailer.m:356-386` |
| Inbound iMIP | Interactive only: mail-UI actions accept, decline, tentative, delegate, add, delete | `sogo/UI/MailPartViewers/UIxMailPartICalActions.m:300-403` |
| Status codes | 409 duplicate UID, 403 "sequences don't match", 409 resource conflict, 412 when the organiser's copy vanished (switched off in mailcow) | `SOGoAppointmentObject.m:2502-2505,2772-2775,2920-2933`; `mc/data/conf/sogo/sogo.conf:23` |
| Address books | Home lists `personal`, collected and system sources. The GAL is `Contacts/<domain>/` when the mailcow domain has GAL enabled, typed `addressbook` plus `directory` and announced as `directory-gateway` | `sogo/SoObjects/Contacts/SOGoContactFolders.m:154-198`, `SOGoContactSourceFolder.m:140-158`, `SOGoUserFolder+Contacts.m:59-84`; `mc/data/Dockerfiles/sogo/bootstrap-sogo.sh:99-104` |
| Contact search | `addressbook-query` on fn, n, email, mail, tel, org, adr; always substring match | `sogo/SoObjects/Contacts/SOGoFolder+CardDAV.m:159-177,220-223` (GAL test disabled, `sogo/Tests/spec/CardDAVSpec.js:177`) |
| Contact data | vCard 3.0 as `text/x-vcard`; lists are proprietary `VLIST` resources | `sogo/SOPE/NGCards/NGVCard.m:48`, `sogo/SoObjects/Contacts/SOGoContactGCSList.m:102` |
| Client sniffing | Answers change for User-Agents with Apple strings or `DAVx5` (subscribed calendars hidden) | `sogo/SoObjects/SOGo/WORequest+SOGo.m:122-144`, `SOGoAppointmentFolders.m:206-237` |
| UI-only | Category colours, web-calendar reload, user preferences | `sogo/UI/PreferencesUI/UIxJSONPreferences.m:287` |

**Access in mailcow.** DAV requests pass nginx `auth_request` to `sogo-auth.php`, which validates Basic credentials for service `DAV` (mailbox password or an app password with DAV access) (`mc/data/web/sogo-auth.php:25-52`, `mc/data/web/inc/functions.auth.inc.php:536-541`). SOGo itself runs with `SOGoTrustProxyAuthentication = YES` and takes the user from the `x-webobjects-remote-user` header without a password (`mc/data/Dockerfiles/sogo/bootstrap-sogo.sh:49-50`, `sogo/Main/SOGo.m:351-356`, `sogo/SoObjects/SOGo/SOGoProxyAuthenticator.m:51-55`). A container on the mailcow network could thus reach `sogo:20000` as any user, but SOGo's own iMIP sending would then lack an SMTP password.

### 2.4 Other servers and the configuration model

| Server | Endpoint and discovery | Auth | Sync | Scheduling and notes |
|---|---|---|---|---|
| Nextcloud | `/remote.php/dav/`, well-known redirect | Basic, app password | sync-collection, but not on every collection (federated shares) | Server-side with iMIP; inbox, outbox, birthday and subscription collections in the home (secondary sources) |
| Baïkal | `/dav.php/` | **Digest by default**, Basic optional (`Standard.php:39,82`) | sabre sync | Schedule and IMip plugins |
| Radicale | `/<user>/<collection>/` | htpasswd, IMAP, LDAP, proxy header | Sync tokens that expire (`max_sync_token_age`) | Optional outgoing iMIP only: "incoming attendee replies and RFC 6638 inbox/outbox handling are not provided" |
| Stalwart | `/dav/cal/<account>/`, `/dav/card/<account>/`, well-known 307 | Not stated in the DAV docs | RFC 6578 | `calendar-auto-schedule` |
| Fastmail | `caldav.fastmail.com`, `carddav.fastmail.com` | App password required | yes | Server-side (UNVERIFIED) |
| iCloud | `caldav.icloud.com`, `contacts.icloud.com`, shard hosts | App-specific password | yes | Server-side; path-only multiget hrefs (secondary sources) |
| Google | `apidata.googleusercontent.com/caldav/v2/<id>/events` | **OAuth 2.0 only** | ctag, RFC 6578 | No MKCALENDAR, VTODO or free-busy; inbox "always empty" |
| Microsoft 365 | No DAV | | | Graph provider, topic 09 |

**Configuration per mail server (proposal):**
- `dav.calendarUrl`, `dav.contactsUrl`: absolute URL, `auto` (well-known on the mail host), or a home template such as `/SOGo/dav/{user}/Calendar/`.
- `dav.auth`: `basic`, `digest`, `bearer` or `trusted-header`; user-name format `{email}` or `{localpart}`.
- `dav.profile`: `generic` or `sogo` (quirks, Inverse ACL API).
- `dav.scheduling`: `auto` (from the `DAV:` header), `server`, `client`, `none`.
- `dav.sync`: strategy `auto`, active and idle poll seconds, multiget batch size, maximum parallel requests.
- `dav.freeBusy`: `outbox`, `report`, `none`; `dav.features`: tasks, directory gateway.
- TLS options for internal HTTP and a fixed, neutral User-Agent.

### 2.5 Provider-neutral model and storage

| Neutral concept | iCalendar / CalDAV | Microsoft Graph v1.0 |
|---|---|---|
| Calendar | Collection properties (2.2 step 3); free RGB colour | `calendar`: `name`, `color` (preset enum), `hexColor` (read-only), `canEdit`, `canShare`, `isSharedWithMe` |
| Series key | href + etag, UID | `id` (immutable id), `iCalUId`, `changeKey` |
| Kind | Master or single VEVENT | `type`: `singleInstance`, `seriesMaster` |
| Override | VEVENT with the same UID and a RECURRENCE-ID | `type: exception`, `seriesMasterId`, `originalStart` |
| Cancelled occurrence | EXDATE, or override with STATUS:CANCELLED | `cancelledOccurrences`; absent from `instances` |
| Occurrence key | RECURRENCE-ID (instant, local date-time or date) | `originalStart` (UTC) |
| Time kind | `utc`, `zoned`, `floating`, `date` (DTEND exclusive) | `dateTimeTimeZone`; `isAllDay` means midnight to midnight; no floating |
| Zone id | IANA, Windows names, custom VTIMEZONE | Windows names plus a list of IANA names; `originalStartTimeZone` |
| Recurrence | RRULE, RDATE, EXDATE | `patternedRecurrence`: six pattern types, three range types (a strict subset) |
| Attendee | ATTENDEE with CN, ROLE, CUTYPE, PARTSTAT, RSVP | `attendees[]`: required, optional, resource; `status.response` |
| Organiser, my role | ORGANIZER matched against `calendar-user-address-set` | `organizer`, `isOrganizer`, `responseStatus` |
| Reminders | Any number of VALARMs (RFC 9074 extensions) | One: `isReminderOn`, `reminderMinutesBeforeStart` |
| Show-as | TRANSP plus `X-MICROSOFT-CDO-BUSYSTATUS` (FREE, TENTATIVE, BUSY, OOF) | `showAs` (adds `workingElsewhere`) |
| Private | CLASS | `sensitivity` |
| Categories | CATEGORIES; RFC 7986 COLOR; colour map is client data | `categories` plus the `outlookCategory` list |
| Location, conferencing | LOCATION, GEO; RFC 7986 CONFERENCE, vendor X- properties | `location(s)`, `onlineMeeting.joinUrl` |
| Attachments | ATTACH (URL or inline), RFC 8607 | `attachments` |
| Everything else | Kept in the raw resource | Open extensions |

Rules:
- The client API speaks only the neutral model. Edits are commands (`UpdateSeries`, `UpdateOccurrence(key)`, `DeleteOccurrence(key)`, `SplitSeries(key)`, `Respond(scope, status)`) that each provider translates.
- Capabilities are explicit per calendar (several reminders, floating times, arbitrary RRULE, free colour, attachments, server scheduling) so the UI can disable what a provider cannot express.
- Zone ids are stored as IANA ids plus the original TZID string. Resolution order: TZDB id, Windows mapping, the object's own VTIMEZONE, then a fixed offset with a warning flag.

**Storage (PostgreSQL):**
1. `calendar`: provider data and sync state (ctag, sync-token, strategy, last sync, error).
2. `calendar_object`: href, etag, raw payload (ICS text or Graph JSON), UID, component kind, parse status, `is_recurring`, `first_start`, `series_end` (null when unbounded).
3. `calendar_event`: one row per master or override with the indexed fields (summary, location, time kind, local start and end, zone id, status, show-as, class, organiser, my status, categories, alarm flag, rule text).
4. `calendar_occurrence`: materialised instances inside a horizon (for example one year back and two years ahead, advanced nightly): occurrence key, `start_utc`, `end_utc`, local values, time kind; indexed by `(calendar_id, start_utc)` and by end.

Range queries for day, week and month views read only table 4, across any number of calendars and accounts. Date and floating rows carry coarse UTC bounds, are selected with the range widened by the maximum offset span and filtered exactly in the viewer's zone. Requests outside the horizon expand on demand from rows with `is_recurring` and `series_end >= range start`. SOGo uses the same split (content blob plus quick table with `c_startdate`, `c_enddate`, `c_iscycle`, `c_cycleenddate`; `sogo/SOPE/GDLContentStore/appointment.ocs`). For Graph, table 4 is filled from `calendarView` (topic 09).

### 2.6 Recurrence correctness

- **Expand in the event's own zone**, convert afterwards. RFC 5545 s.3.3.5: a non-existent local time takes the offset before the gap (02:30 becomes 03:30 on that day only); an ambiguous one is the first occurrence.
- **All-day** events are dates with an exclusive end, never instants. **Floating** times show the same wall time in every zone.
- **Overrides and EXDATE** are matched by instant for zoned values and by local value for dates and floating times; tolerate a RECURRENCE-ID in UTC or another zone. cowlook should do this matching itself on top of per-component expansion, so the result does not depend on the library version. Overrides without a master are legal (RFC 4791 s.4.1) and must display.
- **Edit one occurrence:** add an override VEVENT (the master without rule properties, RECURRENCE-ID = original start in the master's value type). **Delete one:** add an EXDATE and drop any override. **Edit the series:** patch the master; if the start time or the rule changes, existing overrides and EXDATEs no longer match and are shifted or dropped after confirmation.
- **This and following:** split. Put UNTIL on the old master just before the chosen occurrence and create a new series with a new UID, moving later overrides across. Never write `RANGE=THISANDFUTURE`. On read, treat such an override as a single-instance override and flag the object.
- **Limits:** bound enumeration by the window, set `MaxUnmatchedIncrementsLimit`, cap instances per series, enforce a time budget. Invitation mail is untrusted and a `FREQ=SECONDLY` rule is a cheap denial of service. Flag objects with a second RRULE or EXRULE as partially supported.
- **SEQUENCE:** the organiser raises it for time, rule and status changes (RFC 5546 s.2.1.4); SOGo also raises it itself.

### 2.7 Invitations

1. **Detect** during mail sync: any `text/calendar` part; METHOD from the Content-Type parameter (RFC 6047 s.2.4), else from the body. Act on REQUEST, REPLY and CANCEL; show COUNTER and REFRESH read-only. Skip Drafts, Sent, Junk and Trash. Nextcloud Mail uses these rules (`ncmail/lib/IMAP/ImapMessageFetcher.php:305-346`, `ncmail/lib/Service/IMipService.php:90-106`).
2. **Correlate** by UID and RECURRENCE-ID against all calendars of the account and show the stored state if the event exists; SOGo will already have inserted invitations from local organisers. Order by SEQUENCE, then DTSTAMP (RFC 5546 s.2.1.5), and label outdated mails.
3. **RSVP** from the reading pane writes the attendee copy: patch only the own PARTSTAT with `If-Match`, or store the invitation without METHOD with `If-None-Match: *`.
4. **Who mails the REPLY** follows `dav.scheduling`. `server` (SOGo, Nextcloud, Fastmail, iCloud, Graph): nobody on our side. `client` (plain IMAP, Radicale, local calendars): cowlook sends the iTIP REPLY by SMTP from the invited identity and marks the stored copy `SCHEDULE-AGENT=CLIENT`. Wino-Mail implements both modes and reverts the calendar write when sending fails (`wino/src/Wino.Services/MailInvitationIcs.cs:22-27`, `wino/src/Wino.Providers.Dav/Synchronizers/CalDav/CalDavSynchronizationEngine.Invitations.cs:17-21`).
5. **As organiser** the same switch applies: server mode only writes the event; client mode sends REQUEST, updates and CANCEL and applies incoming REPLY mails after checking that the sender is an attendee.
6. **Double processing** is prevented by this single switch, by never auto-applying mail in server mode, and by recording processed message ids per calendar object.
7. **Trust:** apply a CANCEL or REPLY only when the sender matches the ORGANIZER or an ATTENDEE; otherwise display only.

On SOGo the organiser must be one of the user's `calendar-user-address-set` addresses (`sogo/SoObjects/Appointments/SOGoUserFolder+Appointments.m:51-96`); with any other identity SOGo does not see the owner as organiser and sends nothing. mailcow feeds SOGo the mailbox address, SOGo-visible aliases, alias-domain addresses and external sender ACL entries, and excludes catch-all and wildcard (`@domain`) entries (`mc/data/web/inc/init_db.inc.php:39-58`, `mc/data/web/inc/functions.inc.php:1010-1020`). A wildcard "send as any" identity can therefore never organise a meeting on a SOGo calendar.

### 2.8 Sync scheduling, conflicts, offline edits

- **No standard push.** WebDAV-Push is an individual draft with few servers and SOGo has none.
- **Intervals:** with an open browser session check ctags every 60 to 120 s (one request per account), right after own writes, on tab focus and when the calendar opens. Without sessions drop to 15 to 30 min and pause after some hours. Back off exponentially with jitter and honour `Retry-After`.
- **Mail as trigger:** an arriving iMIP message (IMAP IDLE is push) starts an immediate calendar sync of that account.
- **Load:** mailcow sets `WOWorkersCount = "20"` (`mc/data/conf/sogo/sogo.conf:8`) and ActiveSync pings occupy workers for long periods. Allow only a few concurrent DAV requests per server and stagger users.
- **412:** keep the user's edit as a field-level patch. Re-fetch, re-apply if the server changed other fields (typically an attendee answered), retry once, otherwise ask "keep mine or take theirs". 404 means deleted remotely.
- **Offline:** version 1 needs no browser-offline editing. A server-side outbox (command, base etag, attempts) covers upstream outages; the UI shows the pending state and rolls back on permanent failure.
- **Reminders:** display alarms must be raised by cowlook (web notifications); SOGo only mails e-mail alarms (`mc/data/conf/sogo/sogo.conf:14`).

### 2.9 Contacts for recipient auto-complete

| Source | Access | Remarks |
|---|---|---|
| CardDAV address books (personal, shared, SOGo "collected") | Synchronised into the cache | Editable; lists expand to members |
| Global address book | SOGo: debounced `addressbook-query` on the `directory` collection; optional full cache for small domains | Read-only; mailcow per-domain GAL switch |
| Harvested recipients | To, Cc and Bcc of mail sent through cowlook, plus a one-off scan of Sent envelopes | Per user, removable, with count and last use |
| Correspondents | From addresses of answered or non-junk mail | Lowest weight |
| Graph | `/me/people`, `/me/contacts` | Topic 09 |

Unified suggestion: `{displayName, address (normalised), kinds[], contactRef?, useCount, lastUsed, isList}` in one per-user table, deduplicated by address, the name taken from the best source (address book, GAL, header). Ranking: frecency of own sending, then address book, GAL, correspondents. Search is a prefix match on name tokens, local part and domain in PostgreSQL; remote GAL hits merge in asynchronously. The contact module keeps the raw vCard and edits it through FolkerKinzel.VCards, which keeps unknown properties in `VCard.NonStandards` and writes them only with `VcfOpts.WriteNonStandardProperties` (`Models/Properties/NonStandardProperty.cs`); if a round-trip test shows losses, vCards are patched at line level like calendar objects.

## 3. Implications and recommendations for cowlook

| Decision | Options | Recommendation |
|---|---|---|
| DAV client | Third-party library, or own client | **Own `DavClient`** (PROPFIND, PROPPATCH, REPORT, MKCALENDAR, extended MKCOL, PUT, DELETE, POST) with capability detection, quirk profiles, manual redirects and Basic, Digest, Bearer and trusted-header authentication |
| iCalendar document | Ical.Net object model, or own lossless line model | **Own content-line model** (unfold, parse, patch, fold) as the only reader and writer of properties; it is needed for the patcher anyway |
| Recurrence engine | Ical.Net 5.2.4, 6.0-pre, other | **Ical.Net v6 line behind `IRecurrenceExpander`**, fed a skeleton (VTIMEZONEs plus UID, DTSTART, DTEND or DURATION, RRULE, RDATE, EXDATE per component) so that odd properties cannot break parsing. Decide at feature freeze; 5.2.4 is the fallback |
| SOGo's role in mailcow | (a) keep SOGo headless, (b) own CalDAV/CardDAV server, (c) another DAV server | **(a) for version 1.** (b) and (c) are separate projects with data migration and loss of ActiveSync |
| Scheduling | Always server, always client, or per backend | **Per backend**; `server` for the `sogo` profile |
| Store | Expand on demand, or materialised window | **Raw + index + occurrence window** |
| Subscriptions | SOGo web calendars, or own feature | **Own read-only ICS subscriptions** fetched by the server (`REFRESH-INTERVAL`, RFC 7986 s.5.7) |
| Sharing | SOGo UI endpoints, or Inverse DAV API | **Inverse DAV `acl-query` and `subscribe`** for the `sogo` profile; no sharing UI elsewhere at first |
| Contacts | Per-source lookups, or unified index | **Unified suggestion index** plus the CardDAV cache |

Suggested order: DAV client and discovery; read-only calendar sync into the store; views; simple writes; recurrence edits; invitations; sharing and free-busy. Contacts and auto-complete can run in parallel once the DAV client exists.

## 4. Risks, unknowns, and what needs an empirical spike

1. **Ical.Net correctness** (high). Spike: a corpus of real objects (SOGo, Exchange and Outlook iMIP, Google, Apple, Thunderbird, and the libical recurrence suite shipped with Ical.Net) through 5.2.4 and 6.0-pre; compare parse failures and occurrences. The comma truncation, attendee and override findings above are source reading.
2. **SOGo scheduling side effects** (high). Spike on a mailcow test instance: PUT as organiser and as attendee, internal and external, with and without `SCHEDULE-AGENT`; record which mails leave, how the stored object differs from the request, and what an alias or send-as organiser causes.
3. **Credentials for background sync** (high, topic 02). Basic pass-through needs the password or an app password at every poll, also when no session is open. The trusted-header route needs none but makes cowlook fully trusted and breaks SOGo's iMIP sending.
4. **SOGo capacity** (medium): measure worker use under polling for many users.
5. **GAL over CardDAV** (medium): the upstream test for `addressbook-query` on a source folder is disabled; verify on mailcow.
6. **Sync-token granularity** (low): second-resolution tokens repeat items, so processing must be idempotent. `SOGoDAVCalendarStartTimeLimit` (unset in mailcow) would hide old events.
7. **v6 release date** (medium): none published (UNVERIFIED).
8. **Licences:** Wino-Mail is GPL-3.0 and Outlook CalDav Synchronizer AGPL-3.0.
9. **New attack surface** (medium, topic 15): server-side fetching of subscription URLs is an SSRF vector, and iCalendar from mail is untrusted input (rule expansion, HTML descriptions, attachment URLs, spoofed CANCEL or REPLY).
10. **Not verified:** how Outlook implements "this and following", scheduling details of iCloud and Fastmail, Nextcloud specifics.

## 5. Open questions for the product owner

1. May the SOGo container keep running without its UI as calendar, contact and ActiveSync backend, or must SOGo be removed entirely (which adds a CalDAV/CardDAV server and data migration to the scope)?
2. Must phones and desktop clients keep synchronising the same calendars and contacts (CalDAV, CardDAV, ActiveSync)?
3. Are tasks (VTODO) part of version 1? SOGo stores them in the same calendars.
4. Is sharing of calendars and address books between users required in version 1 (on SOGo only possible through its proprietary DAV API)?
5. For plain IMAP servers without a DAV endpoint: should cowlook offer local calendars and contacts kept only in its own database, with cowlook sending the invitations?
6. Which licence will cowlook have? It decides whether GPL prior art may be reused as code.

## 6. Source index

Cloned sources (read-only):
- sogo@9e2adee (2026-12-16): `SoObjects/SOGo/{DAVReportMap.plist,SOGoGCSFolder.m,SOGoObject.m,SOGoParentFolder.m,SOGoContentObject.m,SOGoMailer.m,SOGoProxyAuthenticator.m,WORequest+SOGo.m}`, `SoObjects/Appointments/{SOGoAppointmentObject.m,SOGoAppointmentFolder.m,SOGoAppointmentFolders.m,SOGoCalendarComponent.m,SOGoUserFolder+Appointments.m,SOGoWebAppointmentFolder.m}`, `SoObjects/Contacts/{SOGoFolder+CardDAV.m,SOGoContactFolders.m,SOGoContactSourceFolder.m,SOGoContactGCSList.m,SOGoUserFolder+Contacts.m}`, `SOPE/NGCards/{NGVCard.m,NGVList.m}`, `SOPE/GDLContentStore/appointment.ocs`, `UI/MailPartViewers/UIxMailPartICalActions.m`, `UI/Scheduler/UIxCalFolderActions.m`, `UI/PreferencesUI/UIxJSONPreferences.m`, `Main/SOGo.m`, `Tests/spec/*.js`, `Tests/lib/{WebDAV.js,utilities.js}`, `Documentation/SOGoInstallationGuide.asciidoc`
- mailcow-dockerized@2dbcac6 (2026-12-17): `data/conf/sogo/sogo.conf`, `data/conf/nginx/templates/sites-default.conf.j2`, `data/web/sogo-auth.php`, `data/web/inc/{functions.auth.inc.php,functions.inc.php,init_db.inc.php}`, `data/Dockerfiles/sogo/bootstrap-sogo.sh`
- mailcow-dockerized-docs@9798373: `docs/client/client-manual.en.md`, `docs/getstarted/prerequisite-dns.en.md`, `docs/troubleshooting/debug-admin_login_sogo.en.md`
- ical.net: main@f1c8c1b (`readme.md`, `release-notes.md`, `release-notes-v5.md`); tags cloned today to `/home/vscode/cowlook/research/ical.net-v5.2.4` (9efe46c) and `/home/vscode/cowlook/research/ical.net-v6.0.0-pre.3` (a222570)
- Wino-Mail@da19d39: `src/Wino.Services/{CalDavClient.cs,CalDavClient.Sync.cs,CalDavIcsMutator*.cs,MailInvitationIcs.cs}`, `src/Wino.Providers.Dav/` (`AGENTS.md`, `Synchronizers/CalDav/*`), `Directory.Packages.props`, `docs/calendar-reliability-review-2026-09-10.md`, `LICENSE.md`
- nextcloud-mail@5d0a91f: `lib/Service/IMipService.php`, `lib/IMAP/ImapMessageFetcher.php`, `src/util/imip.js`

Web (all accessed 2026-12-26):
- RFC texts, https://www.rfc-editor.org/rfc/rfcNNNN.txt : 4791, 6352, 6578, 6638, 6764, 5397, 5545, 5546, 6047, 7986, 5689, 8607, 9074
- SOPE property map: https://raw.githubusercontent.com/Alinto/sope/master/sope-appserver/NGObjWeb/DAVPropMap.plist (last change cb56694, 2020-10-07)
- .NET redirect handling: https://raw.githubusercontent.com/dotnet/runtime/main/src/libraries/System.Net.Http/src/System/Net/Http/SocketsHttpHandler/RedirectHandler.cs
- NuGet search and registration API (https://azuresearch-usnc.nuget.org/query , https://api.nuget.org/v3/registration5-gz-semver2/ ); GitHub API for repository statistics and ical.net issues #455, #969, #977, #985, #1016, #1031, #1069
- https://raw.githubusercontent.com/skazantsev/WebDavClient/main/src/WebDav.Client/IWebDavClient.cs ; https://github.com/FolkerKinzel/VCards ; https://github.com/closureOSS/calendare.vsyntaxreader
- Microsoft Graph resources `event`, `calendar`, `dateTimeTimeZone`, `recurrencePattern`: https://learn.microsoft.com/en-us/graph/api/resources/event?view=graph-rest-1.0 (and siblings); MS-OXCICAL busy status: https://learn.microsoft.com/en-us/openspecs/exchange_server_protocols/ms-oxcical/cd68eae7-ed65-4dd3-8ea7-ad585c76c736
- Google CalDAV: https://developers.google.com/workspace/calendar/caldav/v2/guide
- Stalwart: https://stalw.art/docs/collaboration/webdav/
- Radicale: https://raw.githubusercontent.com/Kozea/Radicale/master/DOCUMENTATION.md
- Baïkal: https://raw.githubusercontent.com/sabre-io/Baikal/master/Core/Frameworks/Baikal/Model/Config/Standard.php
- Fastmail: https://www.fastmail.com/help/articles/1500000278342
- iCloud and Nextcloud: secondary sources only (https://cli.nylas.com/guides/icloud-caldav-settings , https://github.com/nextcloud/server/issues/68529 )
- WebDAV-Push: https://github.com/bitfireAT/nc_ext_dav_push , https://manual.davx5.com/webdav_push.html , https://github.com/stalwartlabs/stalwart/issues/1663
