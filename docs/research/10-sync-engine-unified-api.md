# 10 - Sync engine, cache store and the single unified API (prior art and design)

> cowlook research report | 2026-12-26 | status: draft, not yet cross-verified

Conventions. Cloned sources are cited as `repo/path:line`, relative to `/home/vscode/cowlook/research/`. Sources fetched from the web today carry a tag (`[nylas]`, `[mailspring]`, `[jmap-proxy]`, an RFC number with its section) that section 6 resolves. **UNVERIFIED** marks a statement I could not confirm from a primary source in this pass. Numbers marked *estimate* are planning assumptions that a spike has to measure.

## 1. Executive summary

- **The architecture has precedent, and one precedent is nearly the same product.** New Outlook copies third-party mailboxes into Microsoft's data centres so that its server-side features work on that copy. The MIT-licensed JMAP Proxy (`jmapio/jmap-perl`, active in November 2026) syncs IMAP, CalDAV and CardDAV into a per-account store and exposes one API with server-sent events. Both confirm the working interpretation.
- **Recommended API style: resource-oriented REST with OpenAPI, using JMAP's semantics but not JMAP's wire format.** Take from JMAP the immutable ids, per-type state tokens, `/changes`, id-window queries, blobs and the wildcard identity. Do not implement RFC 8620/8621 literally: JMAP is scoped to one account per call, so it gives no unified inbox; its call envelope is hard to type in C#; a NuGet search finds no .NET JMAP server library; JMAP for Calendars is still not an RFC.
- **Push: server-sent events that carry only "state changed" tokens; the client then pulls.** A lost event costs nothing, reconnect is the same code path as cold start, and it needs no WebSocket configuration in mailcow's nginx. SignalR stays an option behind an interface.
- **Ids: server-assigned UUIDv7, never `folder+UID` and never a content hash.** A message is one copy in one folder (the Outlook and Graph model). Its IMAP location is an attribute that is re-keyed in place on a move, using the UID map MailKit returns. A header fingerprint is only a matcher for moves made by other clients.
- **Change tracking: one modification sequence per account, a state per data type, and tombstones.** The sequence is allocated under a row lock so commit order equals sequence order. This is the JMAP Proxy design and it maps directly to PostgreSQL.
- **Writes in two tiers.** Mutations of existing objects execute at once and return the confirmed result. Send, send-later and bulk work go to a durable queue. Every write carries a client-generated operation id that is also the idempotency key. An SMTP send with an unknown outcome is never retried automatically.
- **Store: PostgreSQL only, metadata first.** Envelopes, flags and structure cost about 1.5 to 2 kB per message (*estimate*). Bodies and attachments are fetched lazily into a per-account disk cache with LRU eviction. SQLite support is not worth it in version 1.
- **Search: PostgreSQL full-text search over cached envelope metadata, body search delegated to the mail server.** mailcow's Dovecot runs the Flatcurve full-text plugin, so IMAP `SEARCH` is fast there.
- **Orchestration: one owner (actor) per connected account with a priority mailbox.** Actors start on login or when a push stream opens, linger after the last stream closes, and are supervised with backoff. Single instance is the assumption; the seams for scale-out are an ownership lease, the database-backed queue and a publish/subscribe abstraction.
- **First login on a 50,000-message mailbox:** folder tree and the newest 50 Inbox rows within 1 s, any visible message openable and the whole Inbox known at flag level within 3 s, about 5,000 envelopes plus calendar, contacts and rules within 10 s, the rest in the background (*estimates*).
- **The client needs windowed id queries, a bounded entity cache and named projections.** An IndexedDB cache should wait.
- **Four things can sink this design and need early spikes or decisions:** a recreated mailbox must never see the previous owner's cache; the cache weakens mailcow's encryption at rest; the server needs a credential to work while the user is logged out; Dovecot's connection and process limits bound the number of active users.

## 2. Findings

### 2.1 Prior art (question 1)

**Table A. Identity, sync state and change feed**

| System | Account, folder and message identity | Sync state | Change feed to the client |
|---|---|---|---|
| **Wino Mail** (desktop, .NET, SQLite) | Local `Guid` for account, folder and message copy (`Wino-Mail/src/Wino.Core.Domain/Entities/Mail/MailCopy.cs:20-21`). The IMAP id is `{FolderId}_{UID}` (`Wino-Mail/src/Wino.Services/Extensions/MailkitClientExtensions.cs:124-125`). A move deletes the row and syncs a new one (`Wino-Mail/src/Wino.Providers.Imap/Synchronizers/ImapSynchronizer.cs:287-296`). | Per folder: `UidValidity`, `HighestModeSeq`, `HighestKnownUid`, `LastUidReconcileUtc`, and a Graph `DeltaToken` (`Wino-Mail/src/Wino.Core.Domain/Entities/Mail/MailItemFolder.cs:141-151`). Per account: delta identifiers (`.../Shared/MailAccount.cs:47-59`). Full UID reconcile every 12 h (`Wino-Mail/src/Wino.Providers.Imap/AGENTS.md:31`). | In-process messages tagged `ClientUpdated`, `ClientReverted` or `Server` (`Wino-Mail/src/Wino.Core.Domain/Enums/EntityUpdateSource.cs:6-21`). No tokens; the UI and the engine share one process. |
| **Nextcloud Mail** (PHP, any SQL) | Auto-increment row ids. A message row is `(mailbox_id, uid)` (`nextcloud-mail/lib/Db/Message.php:99-104`). `remote_id` was added in 2026 for JMAP accounts (`nextcloud-mail/lib/Migration/Version5011Date20260401000003.php:22`). | Three sync tokens and three lock timestamps per mailbox (`nextcloud-mail/lib/Db/Mailbox.php:27-38`). A UIDVALIDITY change wipes the mailbox cache (`nextcloud-mail/lib/Service/Sync/ImapToDbSynchronizer.php:265-270`). | The client posts the ids it knows; the server answers new, changed and vanished (`nextcloud-mail/lib/Service/Sync/SyncService.php:90-99`, `:205-206`). Every known message is returned as "changed" (`:189` is a TODO). |
| **Roundcube** (cache layer only) | Cache key is `(user_id, mailbox name, uid)` (`roundcubemail/SQL/postgres.initial.sql:289-298`). No ids of its own. | Stored UIDVALIDITY, UIDNEXT and HIGHESTMODSEQ, validated against the server on every use (`roundcubemail/program/lib/Roundcube/rcube_imap_cache.php:834-898`). Message cache is off by default, TTL 10 days (`roundcubemail/config/defaults.inc.php:249-259`). | None. It is a read-through cache, not a sync engine. |
| **Nylas sync-engine** (Python, MySQL) | Random `public_id` on every object. A message row is separate from its IMAP locations: `ImapUid(account, folder, msg_uid) -> message` (`[nylas] inbox/models/backends/imap.py:77-93`, `:208`), so the public id survives a move. | `ImapFolderInfo` (uidvalidity, highestmodseq, uidnext) and a per-folder state machine `initial / poll / uidinvalid` (`[nylas] .../imap.py:214-248`, `:337-358`; `[nylas] inbox/mailsync/backends/imap/generic.py:8-50`). | An append-only transaction log per account, written in the ORM flush hook, "maintains a total ordering" (`[nylas] inbox/models/transaction.py:10-21`, `:75-84`). `/delta`, `/delta/longpoll`, `/delta/streaming` with a cursor (`[nylas] inbox/api/ns_api.py:1720-1840`). |
| **Mailspring-Sync** (C++, SQLite) | Message id is a hash of account, date, subject, recipients and Message-ID (`[mailspring] MailSync/MailUtils.cpp:753-827`). | CONDSTORE where available, otherwise shallow and deep scans of the UID space (`[mailspring] README.md:61-67`). | Every saved model is emitted as a JSON delta on stdout, buffered and collapsed (`[mailspring] README.md:40-46`; `MailSync/DeltaStream.hpp:14`). |
| **JMAP Proxy** (Perl, SQLite per account) | Message id is the server's RFC 8474 EMAILID when offered, else a SHA-1 of ENVELOPE plus size (`[jmap-proxy] JMAP/ImapDB.pm:3593-3600`). Separate `imessages(ifolderid, uid)` and `jmessages(msgid)` tables (`:6528-6545`; `JMAP/DB.pm:1439-1462`). | Per folder: uidvalidity, uidfirst, uidnext, highestmodseq (`[jmap-proxy] JMAP/ImapDB.pm:6506-6520`). A folder is skipped when STATUS shows no change (`:3449-3470`). | JMAP: one `jhighestmodseq` per account, bumped once per transaction, a `jstate<Type>` string per type, rows carry `jcreated`, `jmodseq`, `active` (`[jmap-proxy] JMAP/DB.pm:330-339`, `:291-306`, `:1523-1543`). |
| **EmailEngine** (Node, Redis, no content store) | IMAP `id` packs a folder number and the UID; a move gives a new id. `emailId` exists only with OBJECTID or Gmail ([EmailEngine ids]). | Full indexer: one Redis entry per message (UID, flags, MODSEQ). Fast indexer: UIDNEXT only, no deletions or flag changes ([EmailEngine indexers]). | Webhooks (`messageNew`, `messageDeleted`, `messageUpdated`). The pages read describe no cursor or replay. |
| **Cypht** (PHP) | None of its own. | None; it queries every server live and caches folder lists and message lists in the session ([Cypht features]). | None. |
| **JMAP** (specification) | Ids are server-assigned and immutable (RFC 8620 section 1.2). An Email keeps its id across mailboxes; `threadId` is immutable (RFC 8621 sections 3 and 4.1.1). | Not specified (server internal). | `Foo/changes` since a state string, with `hasMoreChanges` and `cannotCalculateChanges` (RFC 8620 section 5.2); `Foo/query` plus `queryChanges` (sections 5.5 and 5.6). |

**Table B. Writes, threading, search, outbox and push**

| System | Write operations | Threading | Search | Outbox and send-later | Push |
|---|---|---|---|---|---|
| **Wino Mail** | Optimistic in memory only; "The database changes only after the server confirms"; no offline or retry queue (`Wino-Mail/src/Wino.Core/AGENTS.md:11-16`, `:34`). Requests are batched per account and IMAP order is preserved (`Wino-Mail/src/Wino.Core/Synchronizers/WinoSynchronizer.cs:470-472`). | Server thread id, else root of References, else In-Reply-To, else own Message-ID (`Wino-Mail/src/Wino.Services/Extensions/MailkitClientExtensions.cs:180-205`). | Local SQL over headers, plus a local full-text index fed by a background MIME download at 60 messages a minute for IMAP (`Wino-Mail/docs/decisions.md:26`). | Local `ScheduledSend` queue only where the server cannot hold a message; sent once, never retried (`Wino-Mail/src/Wino.Core.Domain/Entities/Mail/ScheduledSend.cs:7-11`). | IMAP IDLE plus timers of 3 min (mail) and 5 min (calendar) on desktop (`Wino-Mail/src/Wino.Core/AGENTS.md:84`); a relay that says only "something changed" on phones (`Wino-Mail/docs/push-relay-design.md:14-17`). |
| **Nextcloud Mail** | Synchronous pass-through inside the HTTP request. | Full JWZ rebuild over all messages of the account after each sync with new or vanished mail (`nextcloud-mail/lib/Listener/AccountSynchronizedThreadUpdaterListener.php:59-61`). | Headers and flags from the database; body terms via IMAP SEARCH and intersected (`nextcloud-mail/lib/Service/Search/MailSearch.php:151-162`); no body search across mailboxes (`:167`). | `LocalMessage` table for drafts and outgoing mail with `send_at` and a per-stage status; worker every 5 min; retries for 24 h; an indeterminate SMTP error is terminal (`nextcloud-mail/lib/Db/LocalMessage.php:68-88`; `lib/Service/OutboxService.php:30`; `lib/Send/Chain.php:35-42`). | None. The browser polls every 30 s (`nextcloud-mail/src/App.vue:70-98`); cron syncs every 15 min to 6 h depending on a UI heartbeat (`nextcloud-mail/lib/BackgroundJob/SyncJob.php:98-117`). |
| **Nylas sync-engine** | Optimistic at the server: the API changes the row and writes an `ActionLog` entry; a syncback service executes it, serialised per account, up to 20 tries (`[nylas] inbox/models/action_log.py:11-38`; `inbox/transactions/actions.py:85`, `:109`). | Same cleaned subject and at least two shared participants; capped at 500 messages (`[nylas] inbox/util/threading.py:8-46`). | Delegated to a search backend per provider (`[nylas] inbox/api/ns_api.py:472-484`). | Synchronous `/send`; saving the sent copy is a queued action (`[nylas] inbox/api/ns_api.py:1545-1556`). | Long poll that re-reads the database every second (`[nylas] inbox/api/ns_api.py:81-82`). IDLE for 30 s at a time because IDLE misses flag changes (`[nylas] .../generic.py:95-105`). |
| **Mailspring-Sync** | Durable task queue with a local phase (optimistic database write) and a remote phase; a 24-hour sync lock keeps sync from reverting the optimistic value (`[mailspring] README.md:47-53`; `MailSync/TaskProcessor.cpp:1141-1144`). Tasks found in the `local` state at launch are deleted (`:731-739`). | A `ThreadReference` table maps Message-IDs to a thread; a new message joins the first match (`[mailspring] docs/CODE_REVIEW_MAILPROCESSOR.md:157`). | Not examined. | Not in the engine; plugin metadata is synced through the vendor's service (`[mailspring] README.md:89-95`). | Foreground thread idles on the primary folder; background thread iterates folders (`[mailspring] README.md:61-67`). |
| **JMAP Proxy** | JMAP `/set`, confirmed. | In-Reply-To and Message-ID lookup in `ithread`, else a new thread (`[jmap-proxy] JMAP/ImapDB.pm:3618-3632`). | Local tables (not examined in detail). | FUTURERELEASE emulated: a copy in `outbox/`, a timer, retry after one minute, timers re-armed at start ([jmap-proxy] ARCHITECTURE.md, "Held submissions"). | EventSource connections live in the parent process; workers emit `push` notices with type and state ([jmap-proxy] ARCHITECTURE.md, "Push"). Sync polls every 30 s. |
| **JMAP** | `/set` with `ifInState` and per-item errors (RFC 8620 section 5.3). | Suggested: a shared id in Message-ID, In-Reply-To or References, and the same base subject (RFC 8621 section 3). | `Email/query` filters and `SearchSnippet/get`. | `EmailSubmission` with `sendAt` and `undoStatus` pending, final or canceled (RFC 8621 section 7). | `StateChange` over EventSource or a push subscription (RFC 8620 sections 7.1 to 7.3). |
| **New Outlook** | Not documented. | Not documented. | Server-side on the mirrored copy ([MS cloud sync]). | Not documented. | Not documented. |

Two notes on the tables. Microsoft describes the new Outlook model in one sentence: "a copy of your email, calendar, and contacts will be synchronized between your email provider and Microsoft data centers" ([MS cloud sync]); the page gives no protocol detail. Stalwart is not listed because it is a mail server, not an aggregator: it is the system of record and offers JMAP for mail, Sieve, calendars and contacts next to IMAP, CalDAV and CardDAV ([Stalwart readme]). For cowlook it is a possible future backend, and evidence that one JMAP-shaped API can cover mail, calendar and contacts.

Licences: Wino Mail GPL-3.0 (`Wino-Mail/LICENSE.md:1-2`); Nextcloud Mail AGPL-3.0 (`nextcloud-mail/COPYING:1-2`); Roundcube GPL-3.0-or-later (`roundcubemail/program/lib/Roundcube/rcube_imap_cache.php:9-10`); Nylas sync-engine AGPL-3.0, archived; Mailspring-Sync GPL-3.0; Cypht LGPL-2.1; Stalwart AGPL-3.0 or a commercial licence; EmailEngine a proprietary licence that forbids production use without a paid key ([EmailEngine licence]); JMAP Proxy MIT; MailKit MIT (`MailKit/LICENSE:1`). Unless cowlook is itself released under a compatible copyleft licence, only the MIT sources may be copied. Everything else is reference for ideas.

**Lessons and failure modes**

- **L1. Location-derived ids break on every move.** Wino and EmailEngine show it. EmailEngine tells its users to keep the Message-ID next to every id.
- **L2. Content-derived ids freeze their algorithm and hide duplicates.** Mailspring: "changing this will cause duplicate messages to appear in threads and message metadata to be lost" (`[mailspring] MailSync/MailUtils.cpp:755-756`) and "two messages in an account can have the same ID and Mailspring will only show one" (`[mailspring] README.md:85-87`).
- **L3. Separate the message from its location.** Nylas, JMAP Proxy and the current Mailspring all ended up with a location table.
- **L4. A cache keyed by `(folder, uid)` is IMAP-shaped for good.** Nextcloud Mail now invents UIDs for JMAP messages (`nextcloud-mail/lib/JMAP/JmapMessageConnector.php:98-109`).
- **L5. A "known ids" diff scales with the client's window, not with the number of changes,** and cannot tell changed from unchanged. A cursor or state token can.
- **L6. A sequence-ordered change log needs one writer per account.** Nylas warns that two instances on one database "could go really badly" (`[nylas] inbox/transactions/actions.py:5-7`).
- **L7. A durable optimistic write needs protection from the next sync pass.** Mailspring's 24-hour lock and Nylas's `actions_pending` message state (`[nylas] inbox/models/message.py:117-139`) both exist for this. Wino avoids the problem by refusing to persist unconfirmed state.
- **L8. Sending is the one operation that must be a persisted stage machine.** Nextcloud keeps the stage so that a failed copy to Sent never causes a second SMTP send (`nextcloud-mail/lib/Send/SendHandler.php:38-42`).
- **L9. A full thread rebuild after every sync does not scale and makes thread ids unstable.** Thread incrementally through a reference table.
- **L10. Subject-plus-participants threading merges unrelated mail,** hence Nylas's 500-message cap.
- **L11. A single-column timestamp cursor skips rows that share the timestamp** (`nextcloud-mail/lib/Db/MessageMapper.php:1068-1071`). Wino uses `(date, id)` (`Wino-Mail/src/Wino.Services/MailService.cs:648-654`, `:675`).
- **L12. Initial sync must be chunked, resumable and newest first.** Nextcloud caps a run at 5,000 messages in chunks of 500 and resumes (`nextcloud-mail/lib/Service/Sync/ImapToDbSynchronizer.php:60-61`, `:389`). JMAP Proxy syncs 50 Inbox messages at signup and backfills 500 per step with a 10 s pause (`[jmap-proxy] JMAP/ImapDB.pm:3502-3540`; ARCHITECTURE.md, "Sync and backfill").
- **L13. Backfill must not generate push events,** or the client reloads thousands of times (`[jmap-proxy] JMAP/DB.pm:307-308`).
- **L14. Counters must be maintained by delta.** The JMAP Proxy source notes that "marking one message read used to recount the whole mailbox" (`[jmap-proxy] JMAP/DB.pm:249-256`).
- **L15. A checkpoint may advance only in the transaction that applied its batch,** and appliers must be idempotent (`Wino-Mail/docs/calendar-reliability-review-2026-09-10.md:17`). The same review lists deletions decided from a first page only (`:40-46`), children arriving before their series master (`:48-52`), no reconciliation after an expired token (`:62-69`), and remote ids compared with SQL `LIKE` (`:16`).
- **L16. Polling inside web requests is the weak point of the PHP webmails.** A long-running .NET host removes it.
- **L17. Without CONDSTORE, flag changes on old mail are found slowly or never.** mailcow's Dovecot has CONDSTORE; other servers need a periodic reconcile.

### 2.2 API style (question 2)

| Criterion | A. REST + OpenAPI with JMAP-like state | B. Real JMAP | C. SignalR hub as the API | D. gRPC-Web |
|---|---|---|---|---|
| Typed Blazor client, shared contracts assembly | Good: C# records, source-generated JSON, thin typed `HttpClient` | Poor: heterogeneous method-call tuples, back-references, patch objects keyed by JSON pointer | Good: typed hubs | Good, but protobuf reflection is hostile to trimming |
| Aggregation across accounts | Free to define cross-account queries | Poor: most methods take one mandatory `accountId` (RFC 8620 section 1.6.2); a unified inbox is a client-side merge without stable paging | Free | Free |
| Optimistic UI | Operation id, ETag, new state in every response | `ifInState`, creation ids; no idempotency key | An invocation in flight is lost on reconnect | Same as A, less tooling |
| Incremental sync after reconnect | `/sync` with a state vector | `/changes` per type and account | Must be built anyway | Must be built anyway |
| Blob upload and download | Native HTTP: `Range`, `ETag`, `<img src>`, streaming | Native HTTP (RFC 8620 section 6) | Needs HTTP beside the hub; an incoming hub message is limited to 32 KB by default ([SignalR config]) | Awkward; no browser caching |
| Testability | `WebApplicationFactory`, curl, OpenAPI snapshot | The reference test suite is Perl | Harder than HTTP | Fair |
| Third-party clients | OpenAPI 3.2 is generated by default in .NET 11 ([ASP.NET 11 notes]) | Best in theory; the JMAP client ecosystem was not surveyed here, and mailcow users keep IMAP for other clients | Poor | Fair |
| Cost and risk | Moderate | High: Email/set from JSON body structure, import, parse, submission envelopes, query changes. A NuGet search for "jmap" returns only client libraries (Mailozaurr.Jmap, JmapNet, JmapKit; [NuGet search]). JMAP for Calendars is draft 36 in the RFC Editor queue ([datatracker]) | Low at first, then sticky sessions and state per connection | The gRPC Swagger package is deprecated in .NET 11 ([ASP.NET 11 notes]) |

**Recommendation: option A.** Keep the data model compatible with JMAP (immutable ids, one state per type, changes, blobs, submission states) so that a JMAP facade can be added later as an adapter, if third-party demand appears. mailcow's own roadmap lists JMAP ("Support for the JMAP protocol.") under "Planned" ([mailcow roadmap]). Third-party JMAP access would then come from mailcow itself, and cowlook should expect JMAP as a future provider on the same footing as IMAP and Graph. That is a second reason to keep the store free of IMAP-shaped keys (lesson L4).

Alternative noted for the architecture phase: run the MIT JMAP Proxy as the sync engine and make the ASP.NET Core server a JMAP client. I advise against it as a dependency: it adds a Perl runtime, has no Microsoft Graph provider, polls every 30 s instead of using IDLE, requires CONDSTORE (`[jmap-proxy] README.md:47`), and contradicts the request for an ASP.NET Core server that handles sync. It is the best reference implementation to study and to compare against.

**Top-level resource map** (base path `/api/v1`, problem details on error, state tokens in every list and mutation response)

| Area | Resources | Notes |
|---|---|---|
| Session | `GET /session`, `GET /bootstrap` | Session lists user, accounts with status and capabilities, limits and the state vector (model: RFC 8620 section 2). Bootstrap adds folders, identities, settings and the first Inbox window for first paint. |
| Accounts | `GET /accounts`, `GET /accounts/{id}`, `POST /accounts/{id}/actions/resync` | Status includes sync progress and coverage watermarks. |
| Identities | `/identities`, `/identities/{id}` | `email` may be `*@example.org`, as in RFC 8621 section 6: "the client may use any valid address ending in that domain". |
| Folders | `/folders`, `/folders/{id}`, `POST /folders/{id}/actions/{empty,markAllRead}`, `GET /views` | Views are the unified folders (all inboxes, flagged, favourites). |
| Messages | `POST /messages/query`, `POST /messages/get`, `GET /messages/{id}`, `GET /messages/{id}/body`, `GET /messages/{id}/raw`, `POST /messages/batch` | Query returns an id window with `queryState`, `total` and coverage. Batch carries flag, keyword, move, copy, delete, junk and archive operations with per-item results. |
| Threads | `GET /threads/{id}`, `POST /threads/get` | Thread actions go through `/messages/batch` with thread ids. |
| Blobs | `POST /blobs`, `GET /blobs/{id}`, `GET /messages/{id}/attachments/{part}` | Range and conditional requests are built into ASP.NET Core file results ([minimal API responses]). |
| Drafts | `PUT /drafts/{id}`, `POST /drafts` (reply or forward template), `DELETE /drafts/{id}` | Client-generated id; `If-Match`. |
| Outbox and send | `POST /outbox`, `GET /outbox`, `PATCH` and `DELETE /outbox/{id}` | `sendAt` and an undo window; states as in JMAP `undoStatus`. |
| Search | `POST /search/messages`, `GET /search/{sid}`, `GET /search/suggest` | Local hits at once, provider hits merged as they arrive. |
| Rules | `GET` and `PUT /accounts/{id}/rules`, `.../rules/raw`, `.../rules/validate`, `.../auto-reply` | The rule set is replaced as a whole, because a Sieve script is one unit. |
| Settings | `GET` and `PATCH /settings`, `/accounts/{id}/settings` | Owned by cowlook, therefore authoritative data. |
| Calendars and events | `/calendars`, `POST /events/query`, `/events/{id}`, `POST /events/{id}/actions/respond`, `POST /freebusy/query` | The query expands recurrences inside a mandatory window and returns synthetic occurrence ids with a base event id, as JMAP Calendars does ([JMAP calendars] section 5.11). |
| Contacts | `/addressbooks`, `POST /contacts/query`, `/contacts/{id}`, `GET /contacts/suggest` | |
| Sync and push | `POST /sync`, `GET /push/events`, `GET /operations/{id}` | See 2.3 and 2.4. |

### 2.3 Ids, state, idempotency, errors, paging, field selection, batching (question 3)

**Ids.** Use UUIDv7 for every public id, encoded as 22 characters of base64url after a one-letter type prefix (RFC 8620 section 1.2 recommends an alphabetic prefix). PostgreSQL has `uuidv7()` ([PostgreSQL uuid]). The client may mint the id of a draft, event, contact, rule or operation. That removes the temporary-id remapping that Wino (`localDraft_` prefix, `Wino-Mail/src/Wino.Core.Domain/Constants.cs:20`) and JMAP creation ids need.

| Case | How the id stays stable |
|---|---|
| Move made through cowlook | `MoveToAsync` returns a `UniqueIdMap` of old to new UID (`MailKit/MailKit/IMailFolder.cs:3764`; `MailKit/MailKit/UniqueIdMap.cs:41`). The row keeps its id; folder and UID are updated in one transaction. |
| Move made by another client | If the server offers OBJECTID, match on `EmailId` (`MailKit/MailKit/IMessageSummary.cs:350`). Otherwise match a vanished row to a new row by fingerprint (Message-ID, internal date, size) inside one sync pass. No match means delete plus create. |
| UIDVALIDITY change | Re-attach by fingerprint, then drop the rows that did not match. |
| Folder rename | Own renames update the row. A foreign rename is matched by unchanged UIDVALIDITY and UIDNEXT (**UNVERIFIED** that Dovecot keeps UIDVALIDITY across RENAME). |
| Graph | Request immutable ids on every request, including the inner requests of a batch (`Wino-Mail/docs/calendar-reliability-review-2026-09-10.md:21-27`). |

Dovecot 2.3.21.1 does not advertise OBJECTID according to report 04 of this series, which cites the Dovecot source; a third-party test reports the same for Dovecot 2.4.2 ([OBJECTID check]). The fingerprint path is therefore the normal path on mailcow. User-visible message state that only cowlook knows (pin, snooze) must be stored as an IMAP keyword or keyed by the fingerprint, so that it survives a cache purge.

**State tokens.** Each account has a `modseq`. The first statement of every write transaction is `UPDATE account SET modseq = modseq + 1 WHERE id = ... RETURNING modseq`; the row lock serialises writers of that account, so commit order equals sequence order (lesson L6). Rows carry `created_modseq` and `updated_modseq`; deletions go to a tombstone table. The state of a type is the modseq of its last change, prefixed with a cache generation: `"3.18422"`. `POST /sync` takes the client's vector `{account: {type: state}}` and returns, per type, `created`, `updated`, `destroyed`, `newState`, `hasMore` (RFC 8620 section 5.2), with the objects embedded for the first-party client. When tombstones older than the client's state were pruned, the answer is `cannot-calculate-changes` and the client drops that type's cache. Deleting a folder, resetting a folder or purging an account emits one coarse reset event instead of one tombstone per message.

**ETags.** A resource ETag derives from `(id, updated_modseq)`. `If-Match` is required on drafts, events, contacts, rules and settings. Flag and move operations use no precondition, because they are idempotent "set to" operations. Blob ETags are content hashes with immutable caching.

**Idempotency.** Every mutating request carries a client-generated operation id, as the path of `PUT /operations/{id}` or in an `Idempotency-Key` header. That header is still an Internet-Draft (draft 09, November 2026; [datatracker]). The server stores `(user, key, request hash, outcome)`. A repeat with the same hash returns the stored outcome; a different hash is rejected with 422.

**Errors.** RFC 9457 problem details through `AddProblemDetails()` and `IProblemDetailsService`. Extensions: `code`, `accountId`, `retryable`, `retryAfter`, `traceId`, `errors` and a sanitised `providerDiagnostic`. Typical mappings: `account-needs-auth` 409, `cannot-calculate-changes` 410, `state-mismatch` 412, `over-quota` 507, `provider-unreachable` 503 with `Retry-After`, queue full 429. Items of a batch fail individually with the same shape.

**Pagination.** The list primitive is the JMAP query: `position` or `anchor` plus `anchorOffset`, `limit`, optional `calculateTotal`, and a `queryState` (RFC 8620 section 5.5). The sort key is always `(received_at, id)` or another immutable key with the id as tie-breaker (lesson L11). Every response carries a **coverage watermark**: the oldest date down to which all folders of the view are completely cached. Simple lists (contacts, outbox) use an opaque keyset cursor.

**Field selection.** Offer two or three named projections per resource (`summary`, `detail`), each a distinct DTO. Free property lists as in JMAP make every property nullable in a typed client.

**Batching.** Batch get by ids, batch mutate with per-item results, and the bootstrap endpoint. No generic method-call batching with back-references. For queries with large bodies, HTTP QUERY (RFC 10008, June 2026) is described in OpenAPI by .NET 11; POST is the safe choice behind proxies.

### 2.4 Real-time (question 4)

| Aspect | Server-sent events | SignalR |
|---|---|---|
| .NET 11 support | `TypedResults.ServerSentEvents` with `SseItem<T>` (event type, id, reconnection interval); described in OpenAPI 3.2 ([minimal API responses]) | First class; .NET 11 adds authentication refresh without dropping the connection ([ASP.NET 11 notes]) |
| Blazor WASM client | `HttpClient` response streaming is on by default; parse with `SseParser<T>` ([call web API]; [SseParser]) | `HubConnection` with automatic and stateful reconnect ([SignalR config]) |
| Proxy needs | Buffering off, read timeout above the ping interval. mailcow's nginx already serves HTTP/2 (`mailcow-dockerized/data/conf/nginx/templates/nginx.conf.j2:103`), so streams are multiplexed | WebSocket upgrade headers |
| Fan-out per user | An in-process hub keyed by user id | `Clients.User(id)` reaches all connections of a user ([SignalR groups]) |
| Scale-out | Any instance can serve the stream; needs cross-instance publish/subscribe | Sticky sessions are required unless every client uses WebSockets only with `SkipNegotiation`; a Redis backplane does not remove that ([SignalR scale]) |
| Risk | Reconnect logic is ours (about 30 lines) | Invites request/response and per-connection state on the hub |

**Recommendation: server-sent events, plus a long-poll fallback on the same hub.**

1. The client opens `GET /push/events?types=*&ping=30`.
2. The server at once sends one `state` event with the full state vector. It is small: accounts times types.
3. The client compares the vector with its own and calls `POST /sync` for what differs.
4. After every commit the account actor publishes `(account, type, state)`. The hub coalesces per subscriber into a "latest state" set and flushes every 100 to 200 ms. Memory per subscriber is bounded and no queue can grow.
5. A `ping` event every 30 s. The client reconnects with jittered backoff after two missed pings.
6. A reconnect is step 1 again. `Last-Event-ID` is not needed, because "It doesn't matter if some push events are dropped" (RFC 8620 section 7).

Backfill does not publish (lesson L13); it reports progress on the account resource. Each tab and device has its own stream. The number of open streams per user is also the signal for the activation policy in 2.6.

### 2.5 Server-side store (question 5)

**Schema sketch (PostgreSQL)**

```
app_user(id, principal UNIQUE, last_seen_at, user_modseq)
account(id, user_id, server_key, kind, remote_principal, status, incarnation,
        cache_generation, modseq, min_changes_modseq, type_states jsonb,
        last_activated_at, purge_after)
credential_handle(account_id, kind, protected_blob, expires_at)   -- policy decision, see section 5
folder(id, account_id, parent_id, remote_path, role, name, uidvalidity, uidnext,
       highestmodseq, total, unread, total_threads, unread_threads,
       backfill_low_uid, backfill_complete, last_reconcile_at, my_rights, *_modseq)
message(id, account_id, folder_id, imap_uid, remote_id, thread_id, received_at, sent_at,
        size, flags, keywords text[], from_ jsonb, to_ jsonb, cc jsonb, subject, preview,
        message_id_hash, fingerprint, structure jsonb, has_attachments,
        search tsvector GENERATED, pending_ops, *_modseq)
        UNIQUE(folder_id, imap_uid); INDEX(folder_id, received_at DESC, id DESC);
        INDEX(account_id, updated_modseq); INDEX(thread_id); GIN(search)
thread(id, account_id, subject_base, last_message_at, *_modseq)
thread_ref(account_id, message_id_hash, thread_id)
thread_folder(thread_id, folder_id, latest_message_id, latest_at, count, unread)
attachment(message_id, part_path, filename, content_type, size, content_id, is_inline)
blob(account_id, sha256, size, media_type, last_access_at, pinned_until)
tombstone(account_id, type, id, deleted_modseq)
identity(id, user_id, account_id, email, name, reply_to, signature_html, source,
         is_default, sent_folder_id, *_modseq)                    -- email may be '*@domain'
rule(id, account_id, position, name, enabled, conditions jsonb, actions jsonb,
     provider_ref, sync_status, *_modseq)
setting(user_id, scope_id, key, value jsonb, updated_modseq)
calendar(id, account_id, remote_href, name, color, access, sync_token, *_modseq)
calendar_resource(id, calendar_id, remote_href, etag, uid, ical text, is_recurring,
                  first_start, last_end, summary, *_modseq)
calendar_occurrence(resource_id, recurrence_id, start_utc, end_utc, all_day, is_override)
addressbook(id, account_id, remote_href, name, sync_token, *_modseq)
contact(id, addressbook_id, remote_href, etag, uid, vcard text, display_name, emails text[],
        search tsvector, *_modseq)
operation(id, user_id, account_id, type, payload jsonb, request_hash, state, attempts,
          not_before, lease_owner, lease_until, result jsonb, error jsonb)
outbox_item(id, account_id, identity_id, draft_id, raw_sha256, message_id_header,
            mail_from, rcpt_to text[], send_at, stage, smtp_response, attempts)
draft(id, account_id, identity_id, source_message_id, mode, recipients jsonb, subject,
      body_html, attachments jsonb, remote_uid, dirty, updated_at)
sync_checkpoint(account_id, scope, cursor text)                    -- Graph delta links, DAV tokens
```

Unified views read through the per-folder index and merge the top N of each folder (`UNION ALL` of limited sub-queries). Drafts follow Nextcloud: autosave writes only the database, and a draft untouched for a few minutes is appended to the IMAP Drafts folder (`nextcloud-mail/lib/Db/LocalMessageMapper.php:213-227`).

**Authoritative or rebuildable.** Only a few tables hold data that exists nowhere else: `setting`, user-created `identity` rows, `draft` rows not yet uploaded, `outbox_item`, `operation`, and `credential_handle` if that table is used. Everything else can be rebuilt from the mail, DAV and Graph servers. Backups and upgrade migrations need care only for the first group. This assumes calendars and contacts stay on a DAV server, which is what report 05 recommends for mailcow (SOGo remains the DAV backend).

**Eager or lazy**

| Data | Policy |
|---|---|
| Folder tree, counters, identities, active rules, calendar and address-book lists | Eager at activation |
| Envelopes, flags, body structure, preview | Eager but progressive: head of Inbox, rest of Inbox, Sent and Drafts, other folders, newest first, down to a configurable horizon |
| Calendar events | Eager for a window around today, then everything; occurrences materialised for a bounded range |
| Contacts | Eager (small) |
| Body parts | Lazy on open, plus prefetch for the top visible unread rows |
| Attachments and raw MIME | Lazy; streamed through and stored only below a size cap |
| Sanitised HTML | Not persisted. Derived per read with a small memory cache, so a sanitiser change needs no migration. Wino had to rule that such changes apply "to new or newly fetched mail only" (`Wino-Mail/docs/decisions.md:22`). |

**Blob cache.** Files under `{cacheRoot}/{accountId}/{sha256 prefix}/{sha256}`, metadata in `blob`. Evict by least recent use when a global or per-account quota is exceeded. Never evict a blob referenced by a draft or an outbox item. Write `last_access_at` at most hourly. Share one download per blob among concurrent requests and let interactive requests go first, as Wino's `MimeDownloadCoordinator` does (`Wino-Mail/src/Wino.Core/Services/MimeDownloadCoordinator.cs:23-31`). Keeping blobs per account makes a purge one directory delete and avoids a cross-user side channel.

**Search**

| Tier | Mechanism | Scope |
|---|---|---|
| 0 | PostgreSQL `tsvector` over subject, participants, preview and attachment names, with a GIN index ([Npgsql FTS]); `simple` configuration; trigram index for substrings | All accounts, instantly, merged and sorted consistently |
| 1 | Body terms delegated per account: IMAP `SEARCH`, which on mailcow is backed by Flatcurve (`mailcow-dockerized/data/conf/dovecot/conf.d/fts.conf:3-8`; Junk and Trash are excluded from auto-indexing, `:4-5`), or Graph `$search` | Results are mapped to cached ids and merged; the response reports each account as pending, done, failed or unsupported |
| 2 (later, opt-in) | Local body index for servers with weak search | Requires downloading every body |

PostgreSQL limits a `tsvector` to 1 MB ([PostgreSQL FTS limits]); that is irrelevant for metadata. A filter syntax tree modelled on the JMAP filter conditions translates to SQL, to IMAP search keys and to Graph filters.

**Retention and purge**

- An account removed from configuration, or one that cannot authenticate, stops syncing and is purged after a grace period.
- An inactive user loses bodies first, then metadata; the next login resyncs.
- **Incarnation check.** At every login, compare a mailbox identity marker (at least the Inbox UIDVALIDITY) with the stored one. If it differs, purge before serving anything. Without this, a new mailbox created under a deleted user's address would be shown the previous owner's cache.
- Purge runs as a background job in batches, then removes the account's blob directory.

**Size estimates** (*estimates*; assumptions: 1.0 to 1.3 kB heap plus 0.4 to 0.7 kB of indexes per message, 20 kB average body text and HTML, 75 kB average raw message)

| Per 50,000-message mailbox | Size |
|---|---|
| Metadata including indexes and search vector | 75 to 100 MB |
| All bodies, if cached | about 1 GB |
| All raw MIME, if cached | about 3.75 GB |
| Default blob quota suggested | 250 MB per account |

One thousand such mailboxes would need 75 to 100 GB for metadata alone. The metadata horizon and eviction of inactive users are therefore product decisions, not tuning.

**SQLite for tiny installs: not in version 1.** It would double migrations and the test matrix, needs a second search implementation (FTS5), and has one writer per file. JMAP Proxy uses one file per account and still adds a file lock because "sqlite locking isn't as robust as you might hope" (`[jmap-proxy] JMAP/DB.pm:212-213`). Reusing mailcow's MariaDB would couple cowlook to mailcow internals.

### 2.6 Sync orchestration in ASP.NET Core (question 6)

**Shape.** One `AccountSupervisor` (a `BackgroundService`) owns a registry of `AccountActor` instances. An actor is the only component that talks to its account's servers. It reads commands from a priority mailbox; `Channel.CreateUnboundedPrioritized<T>` exists for this ([channels]). Priorities: interactive fetch, user operation, live sync, backfill, body prefetch. Backfill runs in chunks of a few hundred messages, so an interactive command waits for at most one chunk.

**States.** Starting, Priming (folder list and priority windows), Live (IDLE and polling, queue drained), Backfilling (cooperative), Lingering, Stopped; and Faulted (reconnect with jittered backoff) or NeedsAuth (stop and report).

| Concern | Recommendation | Prior art |
|---|---|---|
| Activation | On login, on an open push stream, when a durable operation is due, or when an account is marked always-on | JMAP Proxy keeps a worker alive while it has push listeners ([jmap-proxy] ARCHITECTURE.md, "Push") |
| Linger | 10 to 15 min after the last stream closes, then disconnect. Optional slow polling for recently active users | JMAP Proxy reaps idle workers after 300 s ([jmap-proxy] ARCHITECTURE.md, "Lifecycle"); Nextcloud polls at 15 min, 1 h or 6 h by last use (`nextcloud-mail/lib/BackgroundJob/SyncJob.php:105-113`) |
| Connections per IMAP account | One IDLE connection on the Inbox and one work connection opened on demand; at most 3; configurable per server | Wino pools 5 and warns that raising limits "can lock a user out" (`Wino-Mail/src/Wino.Providers.Imap/AGENTS.md:28-33`) |
| IDLE and polling | Re-issue IDLE before 29 min (RFC 2177). Poll other folders through one status listing every 2 to 5 min and sync only folders whose counters or modseq changed | JMAP Proxy compares STATUS before touching a folder (`[jmap-proxy] JMAP/ImapDB.pm:3469`) |
| Budgets | Global cap on concurrent backfills, per-server connection cap, one write at a time per account, batches of 500 rows per transaction | Nextcloud persists in chunks of 500 (`nextcloud-mail/lib/Service/Sync/ImapToDbSynchronizer.php:61`) |
| Backpressure | Bounded hand-off between the IMAP reader and the database writer, so a slow database slows the socket. Bounded operation queue per account, 429 when full. Push coalesces instead of queueing | |
| Supervision | Classify errors: transient (backoff up to 5 min), authentication (stop), folder-level poison (quarantine the folder, continue). An unhandled exception in a `BackgroundService` stops the host by default ([BackgroundService behaviour]), so actor failures must be caught by the supervisor | Wino collects issues per sync flow (`Wino-Mail/src/Wino.Core/Synchronizers/BaseSynchronizer.cs:53-60`) |
| Graceful shutdown | On `ApplicationStopping`: refuse new operations with 503, finish the command in flight, log out, end streams. All state is in the database, so a hard kill is safe | JMAP Proxy drains in the same order ([jmap-proxy] ARCHITECTURE.md, "Lifecycle") |
| Restart recovery | Operations left `running` are reconciled, not re-run. See the table below | Mailspring deletes tasks stuck in the local phase (`[mailspring] MailSync/TaskProcessor.cpp:731-739`) |

mailcow's Dovecot allows 500 connections per user and address (`mailcow-dockerized/data/conf/dovecot/dovecot.conf:267`), but the `imap` service sets no process limit (`:152-156`), so Dovecot's default applies: 1024 sessions for the whole server according to report 04 (not checked by me). Three connections per active user consume that budget quickly.

**Recovery by operation type**

| Operation | Idempotent? | Recovery after a crash |
|---|---|---|
| Set flags or keywords | Yes | Run again |
| Move, delete | No | If the source UID is gone, look for the fingerprint in the target; then resync both folders |
| Save draft | No | Search Drafts for the Message-ID that cowlook generated |
| Send | No | Staged: `queued`, `submitting`, `submitted`, `saving_copy`, `done`. A crash in `submitting` yields `unknown`; never resend automatically (lesson L8) |
| Create event or contact over DAV | Yes, by design | `PUT` to a client-chosen href with a client-chosen UID; a repeat writes the same resource. `If-None-Match: *` cannot be relied on with SOGo (report 05) |
| Create through Graph | Yes, with a transaction id | Wino matches a repeated create through `TransactionId` (`Wino-Mail/docs/calendar-reliability-review-2026-09-10.md:15`); Mailspring posts with a `transactionId` (`[mailspring] CLAUDE.md:342`) |
| Replace Sieve script | Yes | Upload and activate again |

**Write model.** Tier 1: flag, move, delete, folder and event changes run at once on the actor; the request waits for the confirmed result, typically milliseconds on mailcow. An `operation` row is written first, for idempotency, recovery and metrics. If the provider is unreachable, the request fails as retryable and the client reverts. This follows Wino's rule and avoids guessed state in the cache. Tier 2: send, send-later, bulk operations and anything sent with `Prefer: respond-async` are durable, retried with backoff, and visible under `/outbox` and `/operations`.

**Single instance and scale-out.** Ship one instance. Scale-out would need: an ownership lease per account with a fencing token (advisory lock or lease row); cross-instance notification for push and for queued operations (PostgreSQL `NOTIFY` carries under 8,000 bytes, [PostgreSQL notify]; mailcow also runs Redis); a shared blob store; shared data-protection keys; distributed budgets.

**Observability.** One `Meter` and one `ActivitySource` for the sync engine. Gauges: active actors, IDLE connections, push subscribers, queue depths. Counters: messages synced, operations by type and outcome, provider errors by class, reconnects. Histograms: sync pass duration, operation latency, push latency, time to first window. MailKit ships metrics such as `mailkit.net.socket.connect.count` and activities (`MailKit/Telemetry.md:5-9`). ASP.NET Core 11 emits OpenTelemetry-conformant server spans without an instrumentation package ([ASP.NET 11 notes]). Health endpoints: `/health/live` (process), `/health/ready` (database reachable, migrations applied, blob directory writable).

### 2.7 First-run budget (question 7)

Time zero is the moment the login is accepted. The IMAP connection that verified the password is kept and becomes the actor's first connection. All durations are *estimates* for mailcow on the same Docker network.

| By | The user sees | Server work |
|---|---|---|
| 1 s | Shell, folder tree with unread counts, newest 50 Inbox rows with preview, "syncing" indicator | One extended LIST with status, SELECT Inbox, one FETCH of the top UIDs (envelope, flags, size, structure, preview), one database batch, bootstrap response |
| 3 s | Any visible message opens in under 300 ms. Inbox totals and unread filter are exact. The next pages scroll. Compose works | Body parts on demand plus prefetch of the top 10. A flags-only scan of all 50,000 UIDs (about 2 MB). The next 500 envelopes. Identities and settings |
| 10 s | Several thousand Inbox rows scroll and are searchable locally. Sent and Drafts show their heads. Calendar shows the current months. Recipient autocomplete and rules work | Inbox backfill in chunks of 500 (about 5,000 rows). Heads of other key folders. CalDAV sync of the window. CardDAV sync. ManageSieve read. Incremental threading |
| 1 to 3 min | Everything listed, searchable and threaded; progress shown per account | Remaining envelopes, newest first, round-robin over folders. No push events from backfill |
| Never eagerly | | Bodies, attachments, raw MIME |

Scrolling or searching beyond the cached range raises the priority of that UID range, and the response reports the coverage watermark, so the UI can show "older mail is still loading". On a later login the first paint comes from the cache and a QRESYNC delta follows.

The one-second target covers the server only. On a cold browser the download and start of the WebAssembly runtime dominates. Mitigations for topic 14: preload the runtime on the login page, and start the account actor at login so the bootstrap response is ready when the application has booted.

### 2.8 Client-side considerations (question 8)

- **Normalised store.** Entities in dictionaries by id, lists as id arrays with `queryState` and coverage. Keep a bounded number of message summaries (a few thousand): 50,000 summaries would cost tens of MB of managed heap in the browser (*estimate*).
- **Virtualised lists.** Blazor's `Virtualize` asks for `(startIndex, count)` and a total. The id-window query provides both. Positions are stable inside one `queryState`; a state change is applied as explicit inserts and removals with scroll anchoring. Version 1 can re-run the cheap id query after a state change (500 ids are about 13 kB) and diff on the client; server-side `queryChanges` can follow if profiling asks for it.
- **Conversation view.** `collapseThreads` (RFC 8621 section 4.4) is served from `thread_folder`.
- **Optimistic operations.** Mint the operation id, apply the patch locally, send. On success merge the server object and the new state token; when the push event later announces that same state, no fetch is needed. On failure apply the inverse patch and show the problem title. Server data arriving for an entity with a pending operation is applied first, then the pending patch is applied again.
- **IndexedDB cache.** State tokens make it easy to add later. Defer it: it stores mail on shared computers, it needs JS interop or a web worker, and browsers may evict it. .NET 11 adds `IHostedService` in WebAssembly and a `blazorwebworker` template, which would host it ([ASP.NET 11 notes]). Keep only theme and layout in local storage for a flicker-free start.
- **Shared contracts.** One `Contracts` assembly with records and a source-generated JSON context. The OpenAPI document is generated for third parties and snapshot-tested.

## 3. Implications and recommendations for cowlook

| Decision | Options | Recommended | Main trade-off |
|---|---|---|---|
| API style | REST with JMAP semantics; real JMAP; SignalR hub; gRPC-Web | REST with JMAP semantics | Gives up JMAP clients; a facade can be added later |
| Push | SSE; SignalR; polling | SSE plus long-poll fallback, behind an interface | Own reconnect loop |
| Message model | One row per copy in a folder; JMAP "one email, many mailboxes" | One row per copy | Gmail labels over IMAP need de-duplication later |
| Ids | UUIDv7 surrogate; content hash; folder plus UID | UUIDv7 surrogate with fingerprint matching | Ids do not survive a cache purge |
| Change tracking | Per-account modseq with tombstones; append-only log; known-ids diff | Per-account modseq with tombstones | Tombstone pruning forces an occasional refetch |
| Writes | Confirmed; durable optimistic; two tiers | Two tiers | Two code paths |
| Store | PostgreSQL; plus SQLite; mailcow's MariaDB | PostgreSQL only | One more container |
| Cache depth | Metadata only; plus bodies; everything | Metadata eager, bodies in a bounded cache | First open of an old message costs a round trip |
| Search | Local only; delegated only; hybrid | Hybrid | Body hits arrive later than header hits |
| Orchestration | Actor per account; job scheduler; sync inside requests | Actor per account, activated by sessions | In-process state, single instance |
| Threading | Incremental reference table; full rebuild; server THREAD | Incremental reference table with a subject check | Rare thread merges need re-pointing |

Suggested order of work: (1) store, modseq and `/sync` with a fake provider; (2) the IMAP actor with priming and backfill; (3) SSE; (4) the two-tier write path and outbox; (5) search; (6) calendar and contacts on the same change machinery; (7) Graph provider.

## 4. Risks, unknowns, and what needs an empirical spike

| # | Risk or unknown | Severity | Spike or mitigation |
|---|---|---|---|
| 1 | A recreated mailbox sees the previous owner's cached mail | High | Incarnation check at login; test delete and recreate on mailcow |
| 2 | The cache stores mail metadata and bodies in plaintext, while mailcow encrypts mail at rest (`mailcow-dockerized/data/conf/dovecot/dovecot.conf:236-238`) | High | Decide cache depth; consider an encrypted blob cache and volume; hand to topic 15 |
| 3 | A credential may be missing when the user is logged out, so send-later and background sync cannot run | High | Product decision (section 5). On mailcow, report 02 recommends master-user impersonation, which removes the problem there (`mailcow-dockerized/data/Dockerfiles/dovecot/docker-entrypoint.sh:180-226`); other IMAP and Graph accounts still need a stored credential or token |
| 4 | Store growth on large installs | Medium | Measure bytes per message with real mailboxes; horizon and eviction settings |
| 5 | Dovecot process and connection limits with many active users | Medium | Measure; document the tuning; keep the work connection short-lived |
| 6 | First-run timings are estimates | Medium | Benchmark a 50,000-message Inbox on mailcow: extended LIST, flags scan, envelope fetch rate, insert rate |
| 7 | Foreign moves change ids, because Dovecot has no OBJECTID | Medium | Measure the fingerprint match rate on real mailboxes; test whether Dovecot's `X-GUID` survives a move (MailKit has no fetch item for it) |
| 8 | Row-lock allocation of modseq becomes a bottleneck during backfill | Low | Load test; batch size tuning |
| 9 | WebAssembly heap and garbage-collection pauses with large lists | Medium | Prototype the list with 50,000 ids and a bounded summary cache |
| 10 | SSE through mailcow's nginx (buffering, timeouts) and through intercepting proxies | Low | Test with the real template; keep the long-poll fallback |
| 11 | Thread quality on real mail | Low | Compare against Dovecot `THREAD=REFS` on sample mailboxes |

Not verified in this pass: the default of `HostOptions.ShutdownTimeout`; whether Postfix in mailcow supports FUTURERELEASE; whether Npgsql 11 supports PostgreSQL 19, the version the current PostgreSQL documentation describes; the operational maturity of JMAP Proxy.

## 5. Open questions for the product owner

1. **Work while logged out.** Should send-later, new-mail detection and rules that Sieve cannot express run when the user has no open session? On mailcow this is possible without storing passwords (master-user impersonation, report 02). For other IMAP and Microsoft 365 accounts it requires a stored, encrypted credential or refresh token per account.
2. **How much mail may the server keep?** Metadata only, or bodies too; for how long after the last login; is an encrypted cache required?
3. **Additional accounts.** Are other IMAP and Microsoft 365 accounts attached by each user in the UI (which needs credential storage and a small dialog), or mapped by the administrator in configuration?
4. **Third-party API clients.** Is a documented REST API enough, or is JMAP compatibility a goal?
5. **Expected scale.** How many mailboxes and how many simultaneously active users should one instance carry? This sets the horizon defaults and whether scale-out seams are worth building now.
6. **Undo send and offline use.** Is an undo window of a few seconds wanted, and is working offline in the browser in scope at all?

## 6. Source index

Cloned repositories (read-only, under `/home/vscode/cowlook/research/`): Wino-Mail@da19d39, nextcloud-mail@5d0a91f, roundcubemail@59c64c8, mailcow-dockerized@2dbcac6, MailKit@ef48b9f. Files are cited inline.

Web sources, all accessed 2026-12-26:

| Tag | Source |
|---|---|
| RFC 8620, RFC 8621 | https://www.rfc-editor.org/rfc/rfc8620.txt , https://www.rfc-editor.org/rfc/rfc8621.txt |
| [JMAP calendars] | https://www.ietf.org/archive/id/draft-ietf-jmap-calendars-36.txt |
| [datatracker] | https://datatracker.ietf.org/doc/draft-ietf-jmap-calendars/ (revision 36, "RFC Ed Queue"); JMAP Contacts is RFC 9610, JMAP Sieve RFC 9661, JMAP Sharing RFC 9670, WebSocket RFC 8887, Blob RFC 9404; https://datatracker.ietf.org/doc/draft-ietf-httpapi-idempotency-key-header/ (draft 09); https://datatracker.ietf.org/doc/draft-ietf-httpbis-safe-method-w-body/ (published as RFC 10008) |
| [jmap-proxy] | https://github.com/jmapio/jmap-perl (master; README.md, ARCHITECTURE.md, LICENSE, JMAP/DB.pm, JMAP/ImapDB.pm) |
| [nylas] | https://github.com/nylas/sync-engine (master, archived; files under `inbox/`) |
| [mailspring] | https://github.com/Foundry376/Mailspring-Sync (master; README.md, CLAUDE.md, docs/CODE_REVIEW_MAILPROCESSOR.md, MailSync/MailUtils.cpp, MailSync/TaskProcessor.cpp, MailSync/DeltaStream.hpp) |
| [EmailEngine ids], [EmailEngine indexers], [EmailEngine licence] | https://learn.emailengine.app/docs/receiving/ids-explained , https://learn.emailengine.app/docs/accounts/imap-indexers , https://github.com/postalsys/emailengine/blob/master/LICENSE_EMAILENGINE.txt |
| [Cypht features] | https://www.cypht.org/features/ |
| [MS cloud sync] | https://support.microsoft.com/en-us/office/sync-your-account-in-outlook-to-the-microsoft-cloud-985f9e19-d308-4e85-9d1d-0c6f32f8e981 |
| [OBJECTID check] | https://github.com/woodchen-ink/czlmail/pull/52 (secondary source) |
| [mailcow roadmap] | https://mailcow.email/roadmap/ ("Planned": JMAP, API for domain admins and users; "In development": Dovecot 2.4) |
| [NuGet search] | https://azuresearch-usnc.nuget.org/query?q=jmap |
| [ASP.NET 11 notes] | https://learn.microsoft.com/en-us/aspnet/core/release-notes/aspnetcore-11 (updated 2026-11-23) |
| [minimal API responses] | https://learn.microsoft.com/en-us/aspnet/core/fundamentals/minimal-apis/responses?view=aspnetcore-11.0 |
| [call web API] | https://learn.microsoft.com/en-us/aspnet/core/blazor/call-web-api?view=aspnetcore-11.0 ("Response streaming is enabled by default.") |
| [SseParser] | https://learn.microsoft.com/en-us/dotnet/api/system.net.serversentevents.sseparser-1 |
| [SignalR scale], [SignalR groups], [SignalR config] | https://learn.microsoft.com/en-us/aspnet/core/signalr/scale , .../signalr/groups , .../signalr/configuration |
| [channels] | https://learn.microsoft.com/en-us/dotnet/api/system.threading.channels.channel.createunboundedprioritized |
| [BackgroundService behaviour] | https://learn.microsoft.com/en-us/dotnet/api/microsoft.extensions.hosting.backgroundserviceexceptionbehavior |
| [Npgsql FTS] | https://www.npgsql.org/efcore/mapping/full-text-search.html |
| [PostgreSQL uuid], [PostgreSQL notify], [PostgreSQL FTS limits] | https://www.postgresql.org/docs/current/functions-uuid.html , .../sql-notify.html , .../textsearch-limitations.html |
| Licence metadata, [Stalwart readme] | GitHub repository API for nylas/sync-engine, Foundry376/Mailspring-Sync, cypht-org/cypht, jmapio/jmap-perl; https://github.com/stalwartlabs/stalwart (README: protocol list and "License") |

Scratch copies of the fetched files are under `/home/vscode/cowlook/tmp/sync-api/`. Reports 02, 04, 05 and 06 of this series (drafts in the same directory) were read for cross-checks; where a statement rests on one of them, the text says so.
