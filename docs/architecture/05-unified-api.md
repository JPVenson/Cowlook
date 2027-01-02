# 05 Unified API

> cowlook | architecture | 2026-12-28 | status: draft v2, cut to the R1 deliveries; mail, sending and rules are built

### State of the implementation, 2026-12-28

The table lists every path the server has. `src/Cowlook.Contracts/openapi.v1.json` has the exact shapes and is compared with the
server in every test run. A line that begins with **Today** in the sections below says where a path, a name or a rule differs from the
target.

| Paths | State |
|---|---|
| `GET session`, `sessions`, `bootstrap`, `accounts`, `states`, `stream`; `POST session/sign-out`, `sessions/actions/end-all`, `diagnostics/client-errors`; `DELETE sessions/{sessionId}` | as in 5.1, 5.2 and 6, with fewer members |
| `GET accounts/{accountId}/storage`; `POST accounts/{accountId}/actions/sync` (all folders of the account, without `folderIds` and without calendars) | 5.2 |
| `GET`, `POST accounts/{accountId}/temporary-addresses`; `PUT`, `DELETE .../{address}` | 5.2 |
| `GET`, `PATCH accounts/{accountId}/protection`; `GET accounts/{accountId}/rooms`; `GET`, `POST accounts/{accountId}/mail-fetches`; `PATCH`, `DELETE .../{fetchId}` | 5.2, 5.9 |
| `GET accounts/{accountId}/newsletters`; `GET`, `POST accounts/{accountId}/clean-ups`; `DELETE .../{cleanUpId}` | 5.2 |
| `GET accounts/{accountId}/quarantine`, `.../{itemId}/preview`; `POST .../{itemId}/actions/release`; `DELETE .../{itemId}` | 5.2 |
| `GET`, `PATCH settings` | as in 5.13, for the keys that exist (ui-04, 5) |
| `GET`, `PUT`, `DELETE folders/{folderId}/shares`, `calendars/{calendarId}/sharing`; `GET`, `POST shared-calendars`, `POST busy-times/query` | sharing and busy times, below |
| `GET`, `POST folders`; `PATCH`, `DELETE folders/{folderId}`; `POST .../actions/empty`, `.../actions/mark-all-read`, `.../actions/undo-mark-all-read` | as in 5.4, with fewer members |
| `POST messages/query`, `messages/get`, `messages/batch`; `GET messages/{messageId}`, `.../body`, `.../headers`, `threads/{threadId}` | 5.5, 5.6 |
| `GET messages/{messageId}/invitation`; `POST .../invitation/actions/respond`, `apply`; `POST messages/{messageId}/actions/unsubscribe`, `answer-receipt` | 5.5 |
| `GET`, `PUT categories` | 5.5 |
| `GET messages/{messageId}/parts/{partId}`, `.../parts/{partId}/text`, `.../raw`, `.../attachments/archive`; `GET images/parts/{messageId}/{partId}`, `images/drafts/{draftId}/{attachmentId}`, `images/signatures/{pictureId}`, `images/remote/{token}` | 5.7 |
| `GET`, `POST`, `DELETE trusted-senders`; `DELETE trusted-senders/{address}` | 5.5; the address is the key |
| `GET`, `POST drafts`; `GET`, `PUT`, `DELETE drafts/{draftId}`; `POST .../attachments`, `.../actions/send`, `.../actions/store-copy`; `DELETE .../attachments/{attachmentId}` | 5.8, 5.9 |
| `POST texts/actions/clean`, `show-pictures` | 5.8; for somebody who writes HTML: what of it can be sent, with the names of what is left out, and where its pictures from the Internet can be seen. Nothing is stored |
| `GET outbox`; `POST outbox/{operationId}/actions/cancel`, `reschedule`, `resolve`, `store-sent-copy`; `GET outbox/{operationId}/message` | 5.9 |
| `GET senders`; `POST senders/actions/check`; `PUT identities`, `signatures`; `POST signatures/pictures`; `DELETE identities/{identityId}`, `signatures/{signatureId}` | 5.3 |
| `GET people`; `DELETE people/{address}`; `GET`, `POST address-books`; `PATCH`, `DELETE address-books/{addressBookId}`; `GET`, `PUT`, `DELETE address-books/{addressBookId}/access`; `GET`, `POST shared-address-books`; `POST contacts/query`, `contacts`; `GET`, `PATCH`, `DELETE contacts/{contactId}`; `POST .../actions/move-contact`; `GET contacts/{contactId}/photo` | 5.17 |
| `GET`, `POST calendars`; `PATCH`, `DELETE calendars/{calendarId}`; `POST calendars/actions/refresh` | 5.14 |
| `POST events/query`, `events/search`, `events`; `GET`, `PATCH`, `DELETE events/{eventId}`; `POST .../actions/respond`, `move-event` | 5.15 |
| `GET reminders`; `POST reminders/actions/snooze`, `dismiss` | 5.16 |
| `GET task-lists`; `POST tasks/query`, `tasks`, `tasks/actions/arrange`; `GET`, `PATCH`, `DELETE tasks/{taskId}`; `POST .../actions/complete`, `reopen`, `move-task` | 5.21 |
| `GET`, `PUT accounts/{accountId}/rules`, `auto-reply`, `forwarding`; `GET .../rules/script`; `POST .../rules/actions/take-over`, `release`, `restore`, and `match`, which counts existing mail a rule applies to (08, 12) | 5.11, 5.12 |
| `POST accounts/{accountId}/sogo-import/actions/preview`, `accounts/{accountId}/sogo-import` | 5.12a |

Every other path of section 5 answers 404. Outside of the API there are `GET /login`, `/signed-out`, `/status`, `POST /reports/csp`, the two addresses
`/auth/oauth/{backendId}/start` and `/callback`, and in Development, with a plain mail server, `POST /auth/dev-sign-in`.

Errors follow 3.10: every problem has `type`, `title`, `status` and `code`. `validation-failed` adds `errors` with a JSON
Pointer per finding. Codes and header names are constants in `ProblemCodes` and `ApiHeaders`. Null members are not written.
The request filter runs before rate limiter and model binding, so a refused caller uses up nothing and learns nothing about
the model. In Development the document is at `/openapi/v1.json`.

This document is the complete contract between the WebAssembly client (`Cowlook.Client`, `Cowlook.Client.Core`) and the server (`Cowlook.Server`). It is the only document that defines HTTP endpoints and the names of the contracts. Database tables are defined in `06-data-model-and-storage.md`, configuration keys in `12-configuration-and-operations.md`. The meaning of the fields of a feature area (rule model, event model, identity model, settings keys) is owned by the document of that area; this document fixes paths, methods, envelopes, names, semantics and errors.

Reading aids:

- **Delivery labels.** R1 arrives in three deliveries (D-100): **R1.0** mail, **R1.1** rules, **R1.2** calendar. **after R1** is designed but not built in R1; **R2** (more servers), **R3** (Microsoft Graph) and **in-stack** (only on demand, D-118) are later still. A server answers a route that is not built with 404.
- **Proposed** marks a choice that is not in the decision log. **unverified**, or a spike id (G1 to G13), marks behaviour that nobody executed.
- "(08, 3.5)" means section 3.5 of the architecture document with that number.
- What belongs to R1 is decided in `../plan/00-r1-core.md`, which also owns the interface between server and broker (its section 3.3).

## 1. Requirements covered

| Requirement | Where |
|---|---|
| REQ-ARCH-02, REQ-ARCH-03 (browser talks only to the server and holds no mail credential; one unified API) | 3.2, 3.11, 4, 5 |
| REQ-ARCH-04, REQ-IMP-05 (server-side synchronisation, near-real-time arrival) | 6 |
| REQ-CONN-01 to REQ-CONN-03 (several back ends, aggregated) | 4, 5.2 |
| REQ-AUTH-01 to REQ-AUTH-03 (pass-through, configuration files, no configuration UI) | 5.1, 5.2, 5.19 |
| REQ-UI-02, REQ-IMP-02 (folder view, message and folder actions) | 5.4 to 5.7 |
| REQ-UI-03, REQ-IMP-10 (rules, automatic replies, forwarding) | 5.11, 5.12 |
| REQ-UI-04, REQ-UI-05, REQ-IMP-06 (view settings, dark mode, settings on the server) | 5.13 |
| REQ-CAL-01, REQ-CAL-02, REQ-IMP-08, REQ-IMP-09 (calendar, editing, invitations) | 5.5, 5.14 to 5.16 |
| REQ-ID-01, REQ-ID-02 (identities, wildcard identities) | 5.3, 5.8, 5.9 |
| REQ-IMP-01, REQ-IMP-07 (compose, sending, recipient auto-complete) | 5.7 to 5.9, 5.17 |
| REQ-IMP-03, REQ-IMP-04, REQ-IMP-13 (search; safe rendering; health check) | 5.10; 5.5, 5.7; 5.19 |

## 2. Principles

1. One resource-oriented HTTP API with JMAP semantics but not JMAP's wire format (D-28). There is no generic batch call with back-references and no free property selection.
2. Every mail, calendar and contact resource belongs to exactly one account; requests may span accounts (D-12).
3. Reads are answered from the server's store (D-23) and do not wait for a back end. Exceptions: message body, headers and attachments; directory search and body search; the sender check; the rule set and the mailbox settings.
4. Writes are executed against the back end at once and answered with the confirmed result. Only sending is a durable operation (D-18, D-108).
5. Every data type has a state token. The event stream says what changed, and the client asks its open queries again (D-107; section 6).
6. The client decides what to offer from capability flags, never from the back-end type (D-14).
7. Message bodies, attachments and images never pass through WebAssembly memory (D-31, D-59). No response contains a mail-server credential or token (D-48).

## 3. Conventions

### 3.1 Base path, versions and URL forms

- The API root is `api/v1` below the application base path. The base path is `/` on cowlook's own host name (default); only the in-stack sub-path uses another one (D-07). Paths in sections 5.1 to 5.18 are relative to the API root. Paths in section 5.19 start with `/` and are relative to the base path.
- The client builds API URLs base-relative (`api/v1/...`, no leading slash), so that they resolve against the per-request `<base href>` in every attachment variant and proxy style (D-39).
- URLs that the server puts into payloads are absolute paths without scheme and host. The client uses them unchanged, except for the grant of 5.5.
- The major version is part of the path; section 9 gives the compatibility rules.
- Path style: lower-case kebab-case segments, plural collection names, non-CRUD verbs as `actions/<verb>`. Collections are flat at the top level and filtered by account (`accountId` query parameter, repeatable). Documents that exist once per account are nested under `accounts/{accountId}/`.
- Bodies are `application/json; charset=utf-8`. The exceptions are content endpoints, blob upload (`application/octet-stream`) and the event stream. Other request types give 415 `unsupported-media-type`.
- A JSON answer is always an object. A collection answer is `{ "items": [ ... ] }`. A write answer is an object named after its resource. State tokens appear only in the bootstrap, in `GET states` and on the stream.
- JSON responses carry `Cache-Control: no-store` and `X-Content-Type-Options: nosniff`. The renditions of 5.5 are the only JSON answers with a conditional GET.

### 3.2 Authentication and request protection

1. The API authenticates by the session cookie only (D-49): no bearer tokens, no API keys, no CORS policy.
2. An unauthenticated API request is answered with 401 and a problem document, never with a redirect or an HTML page (D-39).
3. **Custom header.** Every request that script sends to the API carries `Cowlook-Client: <client build id>`; without it the answer is 403 `csrf-rejected`. D-49 asks for the header on state-changing calls; requiring it on reads as well blocks cross-site inclusion of JSON at no cost. *Proposed.* No header of this API is named `X-API-Key` or `X-Cowlook-Bridge` (in-stack).
4. **Fetch metadata.** The rules per route class are in 10, 9.4: `same-origin` for everything script sends, `Sec-Fetch-Dest: image` for the image routes, `same-origin` or `none` for downloads.
5. **Exceptions (D-69).** Only these routes are exempt from rules 3 and 4, and each has its own protection:

| Route (5.19) | Why the filter cannot apply | Protection |
|---|---|---|
| `GET /auth/oauth/{backendId}/callback`, `GET /auth/graph/callback` | cross-site top-level navigation | single-use `state` bound to a correlation cookie; for a link also to the session |
| `POST /hooks/graph/{backendId}` | called by Microsoft's servers | per-subscription secret, own rate limit |
| `POST /auth/login` | HTML form | antiforgery token of the framework |
| `POST /reports/csp` | sent by the browser without the header | writes only a log entry; size cap and rate limit |

6. **Principal check.** After the bootstrap every API request also carries `Cowlook-Principal: <principal id>`. If the cookie meanwhile belongs to another principal (new sign-in in another tab), the answer is 409 `principal-changed` and nothing is executed. *Proposed.*
7. **Authorisation.** Every id in a path, query or body is resolved through the session's principal. An unknown id and an id of another principal both give 404 `not-found`. A request that names several ids fails as a whole if one container or account is foreign; message ids in a batch fail one by one.
8. **Proxy-generated rejections.** In the in-stack variant nginx may reject a request before cowlook sees it. Client rule: any 401, and any 403 whose body is not a problem document, means that the session is gone (status codes of the bridge: G2).

### 3.3 Endpoint classes and headers

| Class | Meaning | `Cowlook-Client` | Notes |
|---|---|---|---|
| read | JSON read, including `POST .../query` | required | never changes user data |
| write | immediate, confirmed write | required | answers 200, 201 or 204 (3.9) |
| queued | durable operation; in R1 only `POST outbox` | required | needs `Cowlook-Operation-Id`; answers 202 with the item |
| simple | state change that changes no mailbox data: session endpoints, reports, hints | required | |
| content | bytes that the browser loads itself (`<img>`, download link) | not possible | 5.7 |
| stream | the event stream | required | 6.2 |
| page | navigation and external endpoints (5.19) | no | 3.2 rule 5 |

| Request header | Use |
|---|---|
| `Cowlook-Client` | build id of the client; its presence is the custom header of D-49 |
| `Cowlook-Principal` | 3.2 rule 6 |
| `Cowlook-Operation-Id` | client-generated id of a send (3.9) |
| `If-Match`, `If-None-Match` | preconditions with ETags (3.8) |

| Response header | Use |
|---|---|
| `Cowlook-Build` | build id of the server on every API response, including the event stream. A client whose own id differs offers a reload (11, 12.5). |
| `ETag` | on single-resource responses; the same value is the `etag` property of the resource |
| `Location` | on 201 and 202 |
| `Retry-After` | on 429 and 503, in seconds |
| `Deprecation`, `Sunset` | on deprecated endpoints (section 9) |

Text that the server generates (quote headers, invitation mail) follows the language in the settings document.

### 3.4 Ids

- All public ids are UUID version 7 (RFC 9562) and are assigned by the server (D-24). On the wire an id is the canonical lower-case 36-character string; in `Cowlook.Contracts` it is a `Guid`, and the property name carries the type (`folderId`, `messageId`). *Proposed* for the wire form.
- The client may mint the ids of drafts, events, contacts and operations with `Guid.CreateVersion7()`. An id that is not version 7 gives 400, an id already in use 409 `already-exists`.
- An id alone identifies the resource and its account. A creating request names `accountId` unless a parent id implies it.
- A message is one copy in one folder (D-24). Its id survives flag changes, moves made through cowlook and folder renames. In R1 a message moved by another program is a new message with a new id; recognising such moves by fingerprint follows in R2 (04, 8.10). A copy gets a new id.

| Lifetime | Resources |
|---|---|
| Durable: survives a cache purge and a re-sync | account, session, identity, signature, category, remembered sender, draft, operation, trusted sender, rule; and the containers folder, calendar and address book (D-61) |
| Cache-scoped: valid until the cache of the account or folder is discarded (D-17, D-50) | message, thread, event, contact; uploaded blobs until they expire |

When a cache was purged, its cache-scoped ids answer `not-found` and the client drops them (6.4 rule 6). A mailbox that was recreated under the same address inherits no id of either class (D-67).

Other identifiers are opaque strings issued by the server: `backendId` (the id from the configuration file), `partId`, `occurrenceKey` (3.5), `reminderId`, `searchId`, state tokens, ETags and query states.

### 3.5 Times and zones

**Instant.** A point on the time line: RFC 3339 in UTC with the suffix `Z`, for example `2026-12-26T21:04:11Z`. Used for everything except calendar times. `DateTimeOffset` in the contracts.

**Event time.** Calendar start and end values are objects with a kind (D-26, contract `EventTime`):

| `kind` | Properties | Meaning |
|---|---|---|
| `utc` | `utc` | an instant without a zone of its own |
| `zoned` | `local`, `zone`, `utc`; optional `sourceZone` | wall-clock time in an IANA zone; `utc` is the resolved instant; `sourceZone` keeps the original zone id when it was not an IANA id |
| `floating` | `local` | the same wall-clock time in every zone |
| `date` | `date` | all-day; an end date is exclusive |

- Zone ids are IANA ids. Windows zone names never appear in the API. `local` is a string `yyyy-MM-ddTHH:mm:ss`, a date `yyyy-MM-dd`.
- In a request a `zoned` value carries `local` and `zone` only; the server resolves the instant. A local time that the zone skips is moved forward, an ambiguous one takes the earlier offset, and the answer shows the result.
- The display zone is a user setting (D-41). Requests whose result depends on it carry it explicitly as `zone`. The server never guesses the zone from the browser. The client converts instants to the display zone itself.
- Durations are integers with the unit in the property name (`undoSeconds`, `minutesBefore`).
- An **occurrence key** identifies one occurrence of a recurring event by its original start in iCalendar basic form: `20270315T080000Z` for series with `utc` or `zoned` times, `20270315T090000` for `floating`, `20270315` for `date`. It is a position in the series, not an id: it changes when the start time of the series changes, and the client must not keep it beyond the `etag` of the event.

### 3.6 Projections (field selection)

| Resource | Projections | Selected by |
|---|---|---|
| message | `ids`, `summary` (list row), `detail` (reading-pane header) | `view` in `messages/query` and `messages/get`; `?view=` on the single read |
| event | occurrence `summary` (window row), event `detail` | endpoint |
| contact | `summary`, `detail` | endpoint |

All others have one projection. The message body is a separate endpoint (5.5).

### 3.7 Windowed queries

`messages/query` is the reference (D-33); `contacts/query` follows the same rules.

| Request property | Meaning |
|---|---|
| `scope` | `folderIds` with optional `includeSubfolders` (R1); or `searchId` (R1, 5.10); or `role` with optional `accountIds`, or `accountIds` alone for all mail of these accounts without junk and trash (both R2) |
| `filter` | conditions that must all match: `text`, `from`, `to`, `cc`, `participants`, `subject`, `hasAttachments`, `isUnread`, `isFlagged`, `isPinned`, `isToMe`, `hasInvitation`, `categoryIds` (after R1), `importance`, `minSize`, `maxSize`, `after`, `before`, `threadId`; plus `anyOf` (list of filters) and `not` (filter) |
| `sort` | `by`: `receivedAt` (default), `sentAt`, `from`, `to`, `subject`, `size`, `importance`, `category`; `descending`; `pinnedFirst` |
| `collapseThreads` | one row per thread inside the scope (conversation view) |
| `groupBy` | `none` or `date`; `date` needs `sort.by: receivedAt` |
| `zone`, `firstDayOfWeek` | display zone and `monday` … `sunday`; required when `groupBy` is `date` |
| `position` | zero-based index of the first row wanted |
| `anchorId`, `anchorOffset` | alternative to `position`: the window starts `anchorOffset` rows from the row with this id (negative values are rows before it) |
| `limit` | number of rows; the client asks for pages of 100. At most `limits.maxWindow` for `summary`, `limits.maxWindowIds` for `ids` |
| `view` | `ids` or `summary` |
| `ifQueryState` | optional; when it equals the current query state the server may leave out `groups` |

| Response property | Meaning |
|---|---|
| `queryState` | opaque token of the result. It changes whenever the result may have changed, including by backfill. |
| `total` | exact number of rows of the whole result (capped for search sessions, 5.10) |
| `position` | index of the first returned row |
| `anchorFound` | false when the anchor row is no longer in the result; the window then starts at the requested `position` (default 0) |
| `ids` | row ids in order: message ids, or thread ids when `collapseThreads` is set |
| `items` | with `view: summary`: per row `rowId`, `message` (the newest message of the row in the scope) and, when collapsed, `thread` with the aggregate (5.6) |
| `groups` | with `groupBy: date`: the group table of the **whole** result (D-74), each group with `key`, `position` and `count`. Keys are neutral (`pinned`, `today`, `yesterday`, `thisWeek`, `lastWeek`, `thisMonth`, `lastMonth`, then one `month:yyyy-MM` per earlier month); `../specs/ui-02-mail.md`, 8.6, defines them, empty groups are left out, the client localises them and computes the row index of its headers from them. |
| `coverage` | how far back the cache is complete for this scope (section 4) |

**Today** a scope names folders only. The filter knows `text`, `from`, `to`, `subject`, `isUnread`, `isFlagged`, `isPinned`,
`hasAttachments`, `isToMe`, `hasInvitation`, `isImportant`, `category`, `after`, `before`, `minSize`, `fileName` and `isInBody`; the words of `text` are also looked for in the names of attachments; the order knows
`receivedAt`, `from`, `subject`, `size` and `importance`. A page has at most 200 rows and can begin at a row (`anchorId`, `anchorOffset`), which keeps the list
still while mail arrives above it. The answer has `isComplete` instead of `coverage`,
and `wasBodySearched`; there is no view `ids`. The order of a list is kept in memory for five minutes.

Rules:

1. **Order.** Rows are ordered by the sort key and then by id, so the order is total, also across accounts.
2. **Position stability.** Two windows with the same `queryState` agree on every position they share. Positions from answers with different `queryState` values must not be combined.
3. **Client procedure.** The client keeps, per open list, `queryState`, `total`, `groups` and a sparse map from position to id. When an answer shows a new `queryState`, it discards the map (not its entity cache) and requests the visible window again with `anchorId` set to the first visible row. After a `change` event for a folder in the scope it does the same (11, 5.4).
4. **Older mail.** A window that reaches the last cached row of a folder whose coverage is incomplete raises the priority of the next older range in the sync engine (04, 8.1). No separate call exists.
5. There is no "query changes" call; spike G13 checks that running a window again is cheap enough.
6. **Conversations.** With `collapseThreads`, `total`, positions and group counts count conversations. A row stands for the messages of the thread that are in the scope; its counts, senders and marks cover these messages only (5.6).

Small collections (folders, identities, calendars, categories, accounts) are returned whole. The outbox uses `limit` and an opaque `after` cursor and returns `next` (null at the end).

Rows without a preview text (04, 8.13) trigger fetching it; the client learns of it through the event stream like any other change.

### 3.8 State tokens, ETags and preconditions

- A **state token** is an opaque ASCII string of at most 64 characters. Clients only compare tokens for equality. There is one token per data type and scope; a scope is the principal or one account (6.1), each with its own change counter (D-20, D-58).
- An **ETag** is an opaque quoted string per resource. It changes whenever something the client may edit changes. For drafts it is the revision of the user's content: `mailboxCopy`, `lockedByOperationId` and `senderVerdict` change without it.
- `If-Match` is required on `PUT` and `DELETE` of drafts, events, contacts and signatures, on `PATCH` and the actions `cancel` and `respond` of events, and on `PUT` of the rule set, the documents of 5.12 and calendar sharing. A missing header gives 428 `precondition-required`, a stale one 412 `state-mismatch` with `currentEtag`.
- **Today** `If-Match` is required for the rule set, the automatic reply and the forwarding, where `*` stands for any version. It is
  optional for drafts, settings, events, tasks and contacts: a draft saved without it overwrites, which is how somebody keeps their own version after a
  conflict. Calendars, tasks and contacts use neither `If-None-Match` nor `PUT`: creating is a `POST` with an id of the client, and the same request again
  answers with the same object. Such an id must be a UUID of version 7 (`NewId`), because cowlook recognises its own objects at the calendar server by it;
  others give `validation-failed`. `PATCH` bodies are the changed members themselves.
- `PATCH` requests carry field-level changes as `{ "set": { ... }, "clear": [ "property", ... ] }`. Except for events `If-Match` is optional on `PATCH`; without it the server applies the fields to the current version. The settings document is patched with JSON Merge Patch (RFC 7396) instead.
- Actions on messages use no ETag. What takes a message out of a folder names that folder instead (D-121; 3.9 rule 4).
- `If-None-Match: *` on a `PUT` with a client-minted id means "create only".

### 3.9 Writes and repetition

1. **Immediate writes** wait for the result of the back end and answer with the confirmed object. The store never holds an unconfirmed value.
2. If the back end is unreachable or refuses, the answer is a problem (3.10) and nothing is changed in the store.
3. If the back end does not confirm within 15 seconds (04, 10.2), the answer is 504 `not-confirmed`. The command is not cancelled (D-15); if it takes effect, the stream announces it.
4. **Repeating is safe (D-107).** After a lost answer or a retryable problem the client sends the same request again, at most three times within 30 seconds. No outcome is stored for writes other than sends:

| Write | Why a repeat does no harm |
|---|---|
| Read state, flag, pin | the target state is already reached |
| Move, delete, archive, junk, not junk | the request names the source folder (D-121). A message that is no longer there counts as `done`, and nothing happens. Without this a repeated delete would find the message in the trash and remove it for good, because ids survive a move (D-24) |
| Deleting a folder | the request names the parent folder, for the same reason |
| `PUT` with a client-minted id and `If-None-Match: *` | the second one answers `already-exists`; the client reads the object |
| `PUT`, `PATCH`, `DELETE` with `If-Match` | the second one answers `state-mismatch` with the current object, which shows the change |
| Creating a folder, identity, signature or trusted sender | names, patterns and addresses are unique: `already-exists`, or the existing entry |
| Settings patch | the same values again |
| Copying messages, uploading a file | *not* repeated automatically, because it could leave a duplicate; the user is asked. An unused upload expires. |

5. **Sending** is the exception. `POST outbox` carries `Cowlook-Operation-Id`, a UUID version 7 minted by the client, which becomes the id of the item.
   - An accepted send is stored under its id. The same request again answers with the stored item, also while the first one is still being processed, and never sends twice.
   - The same id for another draft or version gives 422 `idempotency-mismatch`.
   - A refused request stores nothing. The client may correct the cause and use the same id again.
   - The item is kept for seven days after it ended (06, 9.1).
6. **Actions on many messages** run inside the request, in chunks (D-108). After about 20 seconds the server finishes the running chunk and answers with `isComplete: false` and `remaining`; the client sends the request again and shows the progress. Messages that failed are named in the answer, and the client leaves them out of the next request. It stops when a request changed nothing. Closing the browser stops the work after the current request; what is done stays done.

**Today** rules 3, 5 and 6 are simpler. There is no limit of 15 seconds and no `not-confirmed`. The draft carries the send: the first
request locks it, and the same request again returns the item that locked it, so no operation id is needed. The lock is part of the version of the draft:
after it no late change and no second request is accepted (`draft-locked`), and of two requests at the same moment both get the one item. A batch answers when
everything is done, without `isComplete`.

**Full design (after R1, if needed):** a stored outcome per operation id for every write, and durable operations with progress for actions on many messages and for rule runs (`operations`, 5.9).

### 3.10 Errors

Errors are problem details (RFC 9457, `application/problem+json`, contract `Problem`). No API error is ever an HTML page (D-39).

| Member | Content |
|---|---|
| `type` | `urn:cowlook:problem:<code>` |
| `title`, `detail` | English diagnostic text. The client localises by `code` and shows `detail` only as supporting text. |
| `status`, `code` | the HTTP status; the code from the catalogue below (constant in `ProblemCodes`) |
| `traceId`, `accountId` | trace id of the request; the account concerned, when there is one |
| `retryable`, `retryAfter` | whether the same request may succeed later without a change; seconds, mirrors `Retry-After` |
| `errors` | for `validation-failed`: list of `pointer` (JSON Pointer into the request body), `code`, `detail`; for rules also `itemId` and `line` |
| `providerDiagnostic` | sanitised text from the back end (SMTP reply, Sieve error line); never a credential |
| further members | named in the catalogue |

The built-in validation reports CLR property names; the server converts them to JSON Pointers (unverified how in .NET 11). Item results of a batch and the `problem` and `warnings` of operations use the same object.

**Today** `Problem` also has `reason`, `currentEtag`, `state`, `itemId`, `line` and `providerDiagnostic`, and no `accountId`. The codes are the
constants of `ProblemCodes`. A refusal of the mail server is `provider-refused` (422), not `provider-error`. `sender-not-granted` and
`sender-denied` answer 422, `no-recipients` (422) is new, `access-ended` ends a message in the outbox whose access was taken away. `storage-low` (507)
refuses uploads while the disk is almost full (06, 9.1). Calendars, tasks and contacts add `exceptions-affected` (409, with `count`), `recurrence-unsupported`
and `unsupported-by-account` (422), and their 412 carries the fresh object in `current`.

Codes of errors, reasons and warnings are kebab-case strings; state values are camelCase. "R" means retryable.

| Code | Status | R | Meaning, extra members, client reaction |
|---|---|---|---|
| `unauthenticated` | 401 | no | No valid session. `reason`: `none` or an end reason of 5.19. Session-ended overlay (11, 12.4). |
| `principal-changed` | 409 | no | The cookie belongs to another principal (3.2 rule 6). Reload the application. |
| `csrf-rejected` | 403 | no | Custom header or fetch-metadata check failed. |
| `feature-disabled` | 403 | no | Switched off by the operator (12, 4.15); `feature`. |
| `not-found` | 404 | no | Unknown id, or id of another principal, or deleted meanwhile. Drop the id. |
| `bad-request`, `operation-id-required`, `validation-failed` | 400 | no | Malformed request; send without operation id; input failed validation (`errors`). |
| `already-exists` | 409 | no | A name or a client-minted id is taken. |
| `conflict` | 409 | no | The request contradicts the current state: item or section is read-only, or a merge with a change on the back end failed; `current`. |
| `state-mismatch` | 412 | no | `If-Match` did not match; `currentEtag`; for rules, mailbox settings and events also `current` (the fresh representation) and `externalEdit`. |
| `precondition-required` | 428 | no | `If-Match` is missing. |
| `idempotency-mismatch` | 422 | no | 3.9 rule 5. |
| `not-confirmed` | 504 | yes | The back end did not confirm in time. The change may still take effect (3.9 rule 3). |
| `too-late` | 409 | no | The operation can no longer be cancelled or changed; `state`, `stage`. |
| `draft-locked` | 409 | no | A send operation owns the draft; `operationId`. |
| `text-refused` | 422 | no | The text of a message, a signature or a template is too long or nested too deeply to be cleaned. What was stored stays. |
| `unsupported-by-account` | 422 | no | The capability flags of the account or calendar do not allow the action; `capability`. |
| `cross-account-not-supported` | 422 | no | Source and target belong to different accounts (**today** not used). |
| `limit-exceeded` | 422 | no | A published limit was exceeded; `limit`, `actual`, `maximum`. |
| `payload-too-large`, `unsupported-media-type` | 413, 415 | no | Request body too large (`maximum` in bytes), or of a type that is not accepted. |
| `rate-limited`, `queue-full` | 429 | yes | A rate limit of cowlook or of the back end; the outbox of the account is full. |
| `server-busy` | 503 | yes | Renderer or connection slots exhausted, or the server is stopping. |
| `account-needs-auth` | 409 | no | The user must renew the credential of the account; `connection` (5.2). |
| `account-unavailable` | 503 | yes | A server-held credential fails or the mailbox cannot be opened; only the operator or time helps. |
| `permission-missing` | 403 | no | A permission was not granted at Microsoft (R3); `feature`. |
| `permission-denied` | 403 | no | The back end, a folder right or a read-only calendar forbids the action. |
| `over-quota` | 507 | no | The mailbox or script quota is exhausted. |
| `provider-unreachable`, `provider-busy` | 503 | yes | The back end cannot be reached; it asks to wait. Nothing was changed. |
| `provider-error` | 502 | no | The back end gave an unexpected answer; `providerDiagnostic`. |
| `configuration-error` | 503 | no | API key, client secret or bridge misconfigured. Details only in the log. |
| `not-ready` | 503 | yes | The data needs a back-end read that has not finished. |
| `sender-not-granted`, `sender-denied` | 403 | no | No sender grant covers the From address and the check refused it; the server refused it at submission (D-21). `address`. |
| `sender-invalid` | 422 | no | The server does not accept this address form; `address`. |
| `sender-enforcement-unavailable` | 403 | no | Sends from other addresses are stopped because the server does not enforce sender rights (07, 5.7). |
| `message-too-large`, `too-many-recipients` | 422 | no | Limit of the mail server; `actual`, `maximum`. |
| `attachment-unavailable` | 422 | no | An attachment taken from another message can no longer be read; `names`. |
| `rules-foreign-script` | 409 | no | Another Sieve script is active; a take-over decision is needed (5.11). |
| `rules-script-rejected` | 422 | no | The server rejected the generated script; `itemId`, `line`, `providerDiagnostic`. |
| `policy-violation` | 422 | no | A redirect target is not allowed (08, 13.3); `targets`, `allowedDomains`. |
| `run-not-possible`, `run-busy` | 422, 409 | no, yes | after R1: the rule cannot be run on this folder; a run is active. |
| `recurrence-unsupported` | 422 | no | The calendar cannot store this recurrence. |
| `exceptions-affected` | 409 | no | The change would orphan changed or deleted occurrences; `count`. Send again with `exceptions` (5.15). |
| `organizer-not-allowed` | 422 | no | The organiser is not one of the account's organiser addresses; `address`. |
| `api-version-unsupported` | 410 | no | The API major version was retired. Reload the application. |
| `internal-error` | 500 | no | Unexpected failure; report `traceId`. |

Only in operations, item results and warnings: `recipient-refused` (`addresses`), `message-refused`, `send-outcome-unknown`, `sent-copy-not-saved`, `invitation-not-sent`.

A client that meets an unknown code acts on the status class and `retryable`. The mapping of server replies is in 07, section 10, and 08, section 16.

### 3.11 Capability discovery

Capabilities travel with the resource they describe: `features`, `limits` and `ui` of the session (5.1), `capabilities` of the account (5.2), `rights` of the folder (5.4), `capabilities` and `limits` of the calendar (5.14).

A flag that is absent means "not supported". Clients ignore flags they do not know. The server enforces every flag itself and answers `unsupported-by-account`.

### 3.12 Rate limits and size limits

One policy of the built-in limiter (D-38) per row. The rates are starting values until G8 and can be changed (12, 4.14); the concurrency limits are constants.

| Policy | Partition | Applies to | Rate | Concurrent |
|---|---|---|---|---|
| `SignIn` | client address | `/login`, `/auth/oauth/*`; the form has its own throttle (03, 6.4) | 30 per 10 min | |
| `Read` | principal | class read | 600 per min | |
| `Write` | principal | classes write, queued and simple | 300 per min | |
| `Send`, `SendRecipients` | account | `POST outbox` | 30 per min; 500 recipients per hour | |
| `Search` | principal | `search`, `recipients/directory` | 30 per min | 3 open sessions |
| `Probe` | principal | `senders/actions/check` when it probes; besides the budgets of 07 | 10 per min | |
| `Content` | principal | content endpoints except the proxy | 1,200 per min | |
| `RemoteContent` | principal | `images/remote` | 300 per min | 8 |
| `Diagnostics` | session, else client address | `diagnostics/client-errors`, `/reports/csp` | 10 per min | |
| (none) | principal | `POST blobs`; the event stream | | 4; 10 |

**Today** the policies are `SignIn`, `Read`, `Write`, `Send`, `Content` and `Diagnostics` with these rates, each for the person or, without
a session, the address. Exports of folders, calendars and address books have `Export` with 20 per min, and a person saves one folder at a time (`ExportTurns`). The sender check counts as `Read`, uploads as `Write`, proxied pictures as `Content`. Nothing limits requests at
the same time or recipients for each hour.

A rejected request gets 429 `rate-limited` with `Retry-After`; a page answers with one sentence instead. The windows are fixed. A request that the request filter refuses does not count, otherwise a foreign page could use up somebody's allowance. An IPv6 client counts by its /64. Loopback is not limited (*Proposed*): behind a proxy on the same machine whose headers are not trusted, all clients would share one allowance. Size limits are published in `limits` (5.1) and in the account's capabilities, so that the client can check before it sends.

## 4. Multi-account requests

R1 has one account per principal, with shared mailboxes as folders of that account (D-12); the contract is multi-account from the start.

1. **Addressing.** Collection reads return the resources of all accounts and accept `accountId` filters. Every resource carries `accountId`.
2. **Queries across accounts.** A scope may name folders of several accounts. The query runs over the store in one read snapshot. Positions and paging are as stable as for one account. The `queryState` changes when any contributing folder changes.
3. **Coverage.** Each folder has a watermark: the date down to which its cache is complete (first sync is newest-first, D-17). `coverage` has `isComplete`, `completeDownTo` (the latest watermark of all folders in scope: the merged result is complete only for rows newer than that) and `accounts` (per account `connectionState`, `syncState` and `completeDownTo`). Older rows are still returned; the client marks the boundary.
4. **Accounts that are not live.** An account whose `connection.state` is not `active` does not fail a read across accounts: its cached data is served. A write to it fails with `account-needs-auth`, `account-unavailable` or `provider-unreachable`.
5. **Writes across accounts.** `messages/batch` accepts ids of several accounts. Each account executes its part independently, and the answer has one result per item; there is no atomicity across accounts. **Today** a message can be moved or copied into a folder of another account (5.6, batch).
6. **Identities.** An identity belongs to one account and fixes the transport. No From address spans accounts.
7. **Duplicates.** A message that exists in two accounts is two rows.
8. **Calendar and search.** The event window merges the calendars of all accounts (REQ-CAL-02). Search merges the cached metadata of all accounts; body search runs and reports per account (5.10).

## 5. Resource map

Columns: method, path relative to `api/v1`, purpose, class (3.3), release.

### 5.1 Session and bootstrap

| Method | Path | Purpose | Class | Delivery |
|---|---|---|---|---|
| GET | `session` | The session (below). Also the periodic session check and the probe after a session end. Cheap and free of side effects. | read | R1.0 |
| GET | `bootstrap` | Everything for the first paint in one answer (below); `?window=<folderId>` or `none`. | read | R1.0 |
| POST | `session/sign-out` | Ends this session, clears the cookie and answers with `Clear-Site-Data` and `nextUrl`, which leads through mailcow's sign-out (D-104; 03, 3.6). With sends that are still waiting it answers `pendingSends` first and needs `confirm: true` (D-105). `purgeCachedData` is after R1. | simple | R1.0 |
| GET | `sessions` | **Today**: the sessions of the principal that have not ended, the asking one first: `id`, `signedInAt`, `lastUsedAt`, `isCurrent`, `isSharedComputer`, `browser` and `system` as codes, both left out if unknown. No address (10, 11.4). | read | R1.0 |
| DELETE | `sessions/{sessionId}` | **Today**: ends one session at once, with its event stream. 404 for one that has ended, is unknown or belongs to somebody else. | simple | R1.0 |
| POST | `sessions/actions/end-all` | Sign out everywhere; `pendingSends` and `confirm` as above. | simple | R1.0 |
| GET, PUT, DELETE | `session/notices` | **Today**: whether this browser is told about news while no tab is open. `GET` answers with `state` (`on`, `off`, `sharedComputer`, `unavailable`) and the public key of the server, `PUT` takes address, key and secret the browser got from its push service, zone, language and `showsDetails`. | simple | after R1 |
| POST | `session/notices/actions/test` | Sends an example to this browser; `isTaken` says whether the push service has taken it. | simple | after R1 |
| POST | `diagnostics/client-errors` | Unhandled errors and performance marks (build, route, exception type, stack hash; never content). Also accepted without a session. | simple | R1.0 |

**Session.** `id`, `principal` (`id`, `name`, `displayName`), `authenticator` (`mailcowOAuth`, `mailcowSession`, `passThroughForm`, `openIdConnect`), `createdAt`, `expiresAt` (absolute limit), `revalidateSeconds` (how often the client calls `GET session`: 45 with the bridge, otherwise 300), `server` (`build`, `time`) and:

| Object | Members |
|---|---|
| `features` | `clientErrorReports`, `desktopNotifications`, `externalSenderTag`, `inlinePreviews`, `quoteEditing` (D-76), `remoteContent`, `senderAllowList`; after R1 `accountLinking`, `calendarSubscriptions`, `userCachePurge`. Rules, calendar, automatic replies and forwarding are account capabilities (5.2). |
| `limits` | `heartbeatSeconds`, `maxAttachmentsPerDraft`, `maxBatchImmediate`, `maxBodyBytes`, `maxEventWindowDays`, `maxImportBytes`, `maxOccurrences`, `maxSearchResults`, `maxSignatureBytes`, `maxTrustedSenders`, `maxUndoSeconds`, `maxUploadBytes`, `maxWindow`, `maxWindowIds` |
| `ui` | `productName`, `brandColor`, `logoUrl`, `helpUrl`, `supportUrl`, `cultures`. What the shell needs before it starts is also in the host document (11, 4.1). |

**Bootstrap** returns `session`, `accounts`, `folders`, `identities`, `senderGrants` with the discovery state, `signatures`, `calendars` (from R1.2), `outbox` (as in 5.9), `settings`, the `states` vector (6.3), and `firstWindow`: the window request the server derived from the settings (by default the inbox of the primary account) with its answer. It comes from the store. At the very first sign-in the server waits a bounded time for the priming of the primary account (D-17), then answers with what it has and `sync.state: priming`. A member whose work package is not built yet is an empty list.

**Today** the bootstrap has `session`, `accounts`, `folders`, `settings` and `states`; the rest is asked for when it is needed. Signing out
does not mention waiting messages.

**End of a session.** A new sign-in happens on the pages of 5.19 and never revives the old session. A waiting tab probes `GET session` and continues when the principal id is the same (11, 12.4); there is no re-authentication call.

### 5.2 Accounts and capabilities

| Method | Path | Purpose | Class | Delivery |
|---|---|---|---|---|
| GET | `accounts` | All accounts of the principal. | read | R1.0 |
| GET | `accounts/{accountId}` | One account; progress of the first synchronisation. | read | after R1 |
| POST | `accounts/{accountId}/actions/sync` | "Synchronise now": checks all folders and calendars, or the given `folderIds`. Answers 204 at once; progress is the account's `sync`. A full reconcile and a rebuild are operator commands (12, 7.2). | simple | R1.0 |
| GET | `accounts/{accountId}/import-report` | What the one-off import of SOGo preferences wrote and dropped (D-25). | read | in-stack |
| GET | `back-ends` | Back ends from the configuration that the principal may link, with the link method. | read | R2 |
| POST | `accounts` | Links a further account (D-12): `backendId` with `credentials` for an IMAP back end, or without them, which returns the `redirectUrl` of the OAuth sign-in (R3). | write | R2 |
| POST | `accounts/{accountId}/actions/reauthenticate` | Resolves `attentionRequired`: `credentials`, or `redirectUrl` in the answer. | write | R2 |
| DELETE | `accounts/{accountId}` | Removes a linked account and purges its cache. | queued | R2 |

**Today** these four are built for `imap`. `GET back-ends` answers `id`, `name`, `hasRules`, `hasCalendars`, `signIn` (`password` or `redirect`). For `redirect` there is `POST accounts/actions/authorize` with `backendId` and, for a new consent, `accountId`; the answer has `redirectUrl`, and the browser comes back to `/mail?linked=…` with `ok`, `state-invalid`, `consent-missing`, `mailbox-closed`, `other-account` or a problem code (13, section 0). The `connection` of such an account has the action `redirect` instead of `enterPassword`. `POST accounts` takes `id` (made by the client, so a repetition does no harm), `backendId`, `address`, `password` and `userName`? if the server wants another name;
`POST accounts/{accountId}/actions/reauthenticate` takes `password`. All three writes answer with the list of accounts. Codes: `credentials-refused`, `already-exists`, `sender-not-granted` (the address is not that of the mailbox), `limit-exceeded`, `rate-limited`, `provider-unreachable`, and `policy-violation` for removing the account somebody signs in with.
A draft has its account: `POST drafts` takes `accountId`, and a save with another `accountId` moves the draft there with its files. Calls about rules answer `unsupported-by-account` for a server without ManageSieve, calls about calendars and contacts for one without DAV, and calls about sharing folders for every added mailbox. Events, tasks and contacts move from one account to another too (09, 9.4a).

An account has `id`, `backendId`, `backendType`, `address`, `displayName`, `isPrimary`, `origin` (`signIn`, `sameCredentials`, `linked`, `configured`), `accountKind` (`work`, `personal`; R3), `internalDomains` (12, 4.5), `quota` (`usedBytes`, `limitBytes`), `capabilities` and:

| Object | Members |
|---|---|
| `connection` | `state` (`active`, `attentionRequired`, `unavailable`), `reason` (`credential-rejected`, `credential-missing`, `reauthentication-required`, `consent-required`, `back-end-unreachable`, `back-end-fault`), `action` (`enterPassword`, `redirect`, `contactAdministrator`), `since`, `missingFeatures` (R3). Meaning: 03, section 9; 13, 5.3. |
| `sync` | `state` (`stopped`, `starting`, `priming`, `backfilling`, `live`, `reconnecting`, `faulted`), `isPolling`, `done`, `total`, `completeDownTo`, `problem`. Published at most every two seconds. |
| `mailFlow` | facts for banners: `autoReply` (`off`, `scheduled`, `active`), `redirectTargets` (5.11), `rulesState` |
| `links` | absolute addresses of the back end's own pages, built by the server (`../specs/ui-04-settings-rules-and-view.md`, section 13): `settings`, `security`, `aliases`, `temporaryAliases`, `spamFilter`, `quarantine`, `appPasswords`, `importJobs`, `pushNotifications`, `deviceProfiles`, `legacyWebmail`. An absent link is not offered. |

A change of any of these objects moves the `account` token.

**Today** an account has `id`, `backendId`, `backendType`, `address`, `displayName`, `isPrimary`, `origin`, `connection`, `sync` and `links` (ui-04, 13). `capabilities` is a
flat list of yes and no that is the same for every account; its `calendar` still says no, and nothing reads it. What rules can do is part of the rule set (5.11). There is no `quota`: `GET accounts/{accountId}/storage`
asks the mail server and answers `usedBytes`, `limitBytes` (both absent if it does not tell) and `folders` with `folderId`, `messages` and `bytes`, the largest first. The sizes of the folders come from the store.

**Today** `accounts/{accountId}/quarantine` has what the spam filter has held back (02, 5.5): `id` (a number of mailcow), `sender`, `subject`, `heldAt`, `score`, `reason` (`rejected`, `virus`, or `junk` if a copy is in Junk Email) and
`canRelease`, the latest first. `preview` answers `from`, `to`, `subject`, `sentAt`, `html` for the frame of a message (text only, without links; absent if the message is too large) and the names of the `files`. Releasing something that is gone
answers `not-found`, deleting it 204. Both are audited (`quarantine.released`, `quarantine.deleted`). Without the capability `quarantine` every call answers `unsupported-by-account`.

**Today** `accounts/{accountId}/temporary-addresses` has the addresses mailcow has made up (02, 5.6): `address`, `description`, `createdAt`, `endsAt` (null for never), the latest first. `POST` with `days` (1 to 3,650, or null) and `description` makes one, `PUT .../{address}` with `days` gives it another end from now on, `DELETE .../{address}` ends it; each answers with the whole list. `limit-exceeded` beyond 100, `unsupported-by-account` without the capability `temporaryAddresses`.

**Today** `accounts/{accountId}/protection` is the spam filter of the mail server for the mailbox (02, 5.7): `strictness` (`usual`, `strict`, `lenient`, or `own`, which can only be read), `junkScore`, `refuseScore`, `senders` with `pattern`, `isTrusted` and `isForDomain`, `heldBackMail` (`never`, `hourly`, `daily`, `weekly`), `heldBackKinds` (`refused`, `junk`, `all`), `encryptedArrival`, `encryptedSending`. `PATCH` changes what it names and answers with everything; `sender` with `pattern` and `isTrusted` lists one sender, or forgets it with null. `validation-failed` for what is no address and no domain, `unsupported-by-account` without the capability `spamFilter`.

**Today** `accounts/{accountId}/mail-fetches` is the mail the mail server fetches from somewhere else (02, 5.9): `sources` with `id`, `name`, `description`, and `items` with `id`, `sourceName`, `userName`, `state` (`waiting`, `running`, `done`, `credentials`, `unreachable`, `full`, `failed`), `intervalMinutes`, `maxAgeDays`, `folder`, `isActive`. `POST` with `sourceId`, `userName`, `password`, `intervalMinutes` (20, 60, 1,440), `maxAgeDays` and `folder` begins, `PATCH .../{fetchId}` with `isActive` or `password` changes, `DELETE .../{fetchId}` ends it; each answers with everything. `already-exists` if that mail is fetched already, if there are five, or if the source is not for this mailbox.

**Today** `accounts/{accountId}/newsletters` lists at most 200 senders whose messages have the header `List-Unsubscribe`: `address`, `name`, `count`, `unreadCount`, `latestAt` and `latestId`. Junk, trash, sent messages and drafts do not count, and neither does what was read into the cache before cowlook asked for that header. How to leave is in `info.unsubscribe` of the newest message.

`accounts/{accountId}/clean-ups` is what the server clears away once a day (`../specs/ui-02-mail.md`, 8.15): `folderId`, `kind` (`older` with `days`, or `newest`), `sender` or null, `lastRunAt`, `removed`. Every change answers with the whole list. `bad-request` for drafts, snoozed messages, `newest` without a sender, and a sender in the trash or junk folder; `not-found` for a folder of somebody else; `unsupported-by-account` for trash and junk on a server without `SAVEDATE`; `limit-exceeded` beyond 200.

**Today** `accounts/{accountId}/dmarc` is what others report about mail in the name of a domain (08, 12a). `PUT` with `address` and `afterReading` (`keep`, `markRead`, `trash`) lets the server look for reports, `DELETE` ends it and forgets the numbers, 204 also if there was nothing. `GET` takes `domain` (without it the one with most mail) and `days` (1 to 365, 30 if absent). Both `GET` and `PUT` answer `setup` (null if nobody has asked for it; `lastRunAt` is null until the server has looked), `domains`, `domain`, `days`, `totals`, `timeline` (without gaps, by day, beyond 92 days by week), `sources` (at most 100), `reports` (the latest 50), `warnings` with `code`, `level`, `subject`, `count`, `detail`, and `record` with `state` (`ok`, `missing`, `addressMissing`, `notAuthorized`, `unknown`), `name`, `text`, `wanted`, `wantedName`. `validation-failed` for what is no mail address.

Capability flags are grouped. The document in the last column owns the meaning; the spelling here is binding.

| Group | Flags | Owner |
|---|---|---|
| `mail` | `keywords`, `categories` and `pin` (each `server`, `local` or `none`; `local` means kept in cowlook only, D-75), `categoryColorsOnServer`, `maxCategories`, `flagStates`, `reportJunk`, `archive`, `expungeSelected`, `sharedFolders`, `bodySearch` (`none`, `unindexed`, `indexed`), `rawMessage`, `quota`, `internationalAddresses` | 04, 4 |
| `send` (**today** `maxMessageBytes` is in the answer of `senders`) | `freeFormFrom`, `wildcardIdentities`, `userDefinedIdentities`, `senderProbe`, `displayNameLocked`, `undoSend`, `sendLater`, `sentCopyByServer`, `maxMessageBytes`, `maxAttachmentBytes`, `maxRecipients`, `maxIdentities` | 07, 11 |
| `rules`, `autoReply`, `forwarding`, `senderLists` | as in 08, 3.5, including `rules.state`, `rules.limits.maxScriptBytes`, `forwarding.maxAddresses` and `senderLists.blocked` / `.safe` | 08, 3.5 |
| `calendar` | `supported`, `scheduling` (5.14), `organizerAddresses`, `createCalendars`, `subscriptions`, `openShared`, `manageSharing`, `freeBusy` | 09, 3 |
| `contacts` | `addressBooks`, `directorySearch`, `writable` | 09, 3.4 |

- `send.freeFormFrom` is true where the operator allows typed addresses and the back end can check them (D-21). It does not promise that an address is allowed.
- `send.undoSend` is true whenever the operator's maximum is above zero; an undo window always completes inside the linger, also after sign-out (D-60).
- `send.sendLater` is true only where the operator enabled work while signed out for the back end (D-60).

### 5.3 Senders: grants, identities, remembered addresses, signatures

| Method | Path | Purpose | Class | Delivery |
|---|---|---|---|---|
| GET | `senders` | **Today** the one answer for the From field and its settings: `identities`, `signatures`, `domains` to complete a typed name with, and `canType`. | read | R1.0 |
| PUT | `identities`, `signatures` | **Today** adds or changes one; without `id` it is new. Every write answers with the whole of `GET senders`. | write | R1.0 |
| GET | `sender-grants` | Sender grants (07, 3.3) and per account `discovery`: `mode`, `refreshedAt`, `isStale`, `enforcement`. Read-only (D-21). | read | R1.0 |
| POST | `sender-grants/actions/refresh` | Runs grant discovery again for one account. | write | after R1 |
| POST | `senders/actions/check` | The sender check (below). | read | R1.0 |
| GET, POST | `identities` | Identities of all accounts; creates one inside a grant, `pattern` is an address, `*@example.com` or `*`. | read, write | R1.0 |
| PATCH, DELETE | `identities/{identityId}` | Changes or deletes it. A `system` identity cannot be deleted and its pattern is locked. | write | R1.0 |
| GET | `remembered-senders` | Addresses used under a wildcard right (07, 6.5). | read | R1.0 |
| DELETE | `remembered-senders/{rememberedSenderId}` | Forgets one. | write | R1.0 |
| POST | `remembered-senders/{rememberedSenderId}/actions/promote` | Turns it into a fixed identity and returns that. | write | after R1 |
| GET, POST | `signatures` | The signature libraries of all accounts (D-66); creates one for `accountId`. The HTML passes the sanitiser (D-34). | read, write | R1.0 |
| GET | `signatures/{signatureId}` | One signature; the editor module may fetch it itself. | read | R1.0 |
| PUT, DELETE | `signatures/{signatureId}` | Replaces or deletes it (`If-Match`); references to a deleted one are cleared. | write | R1.0 |

**Today** `GET senders`, `PUT` and `DELETE` replace the other calls of this table except the check. `grants` lists what the mail server names, patterns included; the check adds `warning` (`domain-not-hosted`, `plus-address`). An identity is one address or one pattern, with `sentFolder` and `isHidden`: `id`, `accountId`,
`address`, `displayName`, `replyTo`, `origin` (`system`, `user`, `remembered`, `listed`), `isDefault`, `signatureForNew`, `signatureForReply`. `listed` ones
come from mailcow and have no id. A signature with `isTemplate` is a text to insert while writing. The check answers `address`, `verdict`, `reason` and
`detail`; `isAgain` asks the mail server even if the answer is known.

**Identity** (07, 3.4): `id`, `accountId`, `pattern`, `isWildcard`, `displayName`, `replyTo` (list), `signatureForNewId`, `signatureForReplyId`, `sentFolderId`, `isDefault`, `isHidden`, `sortOrder`, `origin` (`system`, `user`, `imported`), `coverage` (`covered`, `notCovered`, `pending`), `capability` (`unknown`, `confirmed`, `rewritten`, `denied`), `evidence`, `rewrittenTo`, `isOnBehalf` (R3), `checkedAt`, `etag`. Setting `isDefault` clears it on the previous default of the account.

**Signature**: `id`, `accountId`, `name`, `html`, `text`, `isDefaultForNew`, `isDefaultForReply` (used where an identity names none, 07, 6.7), `etag`.

**Sender check** (07, 6.2). The compose window calls it for a typed From address; no identity has to exist (D-21, Q5). Settings use it before saving an identity and, with `identityId` and `force: true`, as "check now". Request: `accountId`, `address`, optional `identityId`, `force`. Answer:

| Member | Content |
|---|---|
| `verdict` | `allowed`, `denied`, `unknown` |
| `address` | normalised |
| `grant` | the matching grant, when one is known |
| `capability`, `evidence`, `checkedAt`, `rewrittenTo` | what the server said, and whether a grant, an earlier check or a new probe is the source |
| `identityId`, `displayName`, `signatureForNewId`, `signatureForReplyId` | what applies when this address is used |
| `warnings` | `domain-not-hosted`, `plus-address`; after R1 `owned-by-other-mailbox` |
| `reason`, `providerDiagnostic` | for `denied` and `unknown`; `check-unavailable` when the probe could not run |

An address that no known grant covers is probed, not refused, because side-by-side the list of grants is incomplete (D-21). A plus-tagged sender is allowed only after the probe accepted it (D-83). When too many probes ran, the answer is `unknown` with the reason `check-unavailable`, never `rate-limited`. The probe predicts the real answer in all cells of G6.

**Keys** (**today**, WP-221). Every change answers with the whole list `items` of `id`, `kind` (`smime`, `openpgp`), `fingerprint`, `name`, `addresses`, `algorithm`, `issuer`, `createdAt`, `expiresAt`, `isOwn`, `isUnlocked`, `isConfirmed`, `canSign`, `canEncrypt`, `publishableAddresses`, `isPublished`.

| Method | Path | Purpose |
|---|---|---|
| GET | `keys` | Own keys and the public ones of other people |
| POST | `keys` | `file` (base64, 256 KiB at most) with `password` and `passphrase` for an own key, alone for public ones. `passphrase-wrong`, `key-unusable`, `limit-exceeded` (1,000) |
| POST | `keys/actions/create` | An OpenPGP key: `name`, `address`, `passphrase` |
| POST | `keys/query` | `from` and `recipients`: for each kind whether the sender can sign and encrypt, and whose keys are `missing` or `unconfirmed` |
| POST | `keys/actions/from-message`, `keys/actions/look-up` | Adds the key a message (`messageId`) brings along, or the one the domain of an `address` publishes. `not-found`, `key-unusable` |
| GET | `keys/{keyId}/public` | The public half as `name` and `content` |
| POST | `keys/{keyId}/actions/unlock`, `…/lock`, `…/export` | For this session; the last one answers with `name` and `content` |
| PATCH, DELETE | `keys/{keyId}` | `isConfirmed` for a key of somebody else, `isPublished` for an own one (`not-found` without an address it can stand under); removes one |

The body of a message says in `info.protection` what is known: `kind`, `encryption` (`none`, `opened`, `locked`, `noKey`, `failed`), `keyIds` that would open it, `subject` if everybody else saw another one, and `signatures` with `verdict` (`confirmed`, `unconfirmed`, `otherAddress`, `altered`, `unknownKey`, `expired`, `unreadable`), `name`, `address`, `issuer`, `fingerprint` and `signedAt`. `bringsKey` says that `from-message` would add something.

A draft has `signs` and `encrypts`. `send` refuses with `key-missing` (the detail names the addresses), `key-locked` (the detail is the id of the key), `hidden-recipients` (more than 20) or `key-unusable`, and then nothing is sent. In the outbox `isHiddenCopy` marks the copy for one hidden recipient; it appears as soon as the message itself has left.

### 5.4 Folders

| Method | Path | Purpose | Class | Delivery |
|---|---|---|---|---|
| GET | `folders` | All folders of all accounts as a flat list with `parentId`. | read | R1.0 |
| GET | `folders/{folderId}` | One folder. | read | after R1 |
| GET | `folders/{folderId}/usage` | Rules and identities that refer to it, for the warning before deletion. | read | R1.1 |
| POST | `folders` | Creates a folder (`accountId`, `parentId`, `name`). | write | R1.0 |
| PATCH | `folders/{folderId}` | Renames, moves (`parentId`), subscribes, sets `sortOrder`. | write | R1.0 |
| DELETE | `folders/{folderId}` | Moves the folder with its content below the trash folder; with `?permanent=true`, or inside trash, deletes it. `?parentId=` names the parent the user saw; if the folder is no longer there, success without effect. Refused for folders with a role. | write | R1.0 |
| GET | `folders/{folderId}/export` | All messages as one ZIP file, written while it is sent. A bare status if it cannot begin, 429 while another one of the person runs. | content | R1.0 |
| GET | `folders/{folderId}/export-check` | Whether that can begin now: `state` is `ready`, `running` or `incomplete`. A download cannot say why it is refused, so the client asks first. | read | **today** built |
| POST | `folders/{folderId}/actions/import-messages` | The body is a message, a ZIP file or an mbox file; `?start=` and the answer as with calendars and contacts. `no-messages` if there is none in it. | write | R1.0 |
| POST | `folders/{folderId}/actions/empty` | Removes all messages: permanently in trash and junk, into trash elsewhere. Answers like a batch (5.5). | write | R1.0 |
| POST | `folders/{folderId}/actions/mark-all-read` | Marks all messages read. Answers like a batch (5.5). | write | R1.0 |
| POST | `folders/{folderId}/actions/undo-mark-all-read` | `?undoId=` from the answer to `mark-all-read`. Makes exactly those messages unread again that were unread before. | write | **today** |

A folder has `id`, `accountId`, `parentId`, `name`, `role` (`inbox`, `drafts`, `sent`, `trash`, `junk`, `archive`, or none), `namespace` (`personal`, `shared`, `public`), `sharedOwner`, `isSubscribed`, `isSelectable`, `counts` (`total`, `unread`), `rights` (list of `insert`, `deleteMessages`, `setSeen`, `setFlags`, `setKeywords`, `rename`, `delete`, `createChild`), `sortOrder` and `sync` (`state`: `current`, `backfilling`, `quarantined`; `completeDownTo`). Roles are resolved by the server (D-15). A name conflict gives `already-exists`. Favourites are keys of the settings document.

**Today** a folder has `id`, `accountId`, `name`, `parentId`, `role` (also `snoozed`), `total`, `unread`, `isSelectable`, `isShared`, and what the owner of a shared one allows: `canMarkRead`, `canFlag`, `canInsert`, `canDelete`, and `canDeliver`, without which no rule can put mail into it. `folders/{folderId}/shares` works like the sharing of a calendar: `PUT` with `person`, `rights` (`FolderRightNames`) and `scope` (`folder`, `below`, `mailbox`), `DELETE ?person=&scope=`. An unknown person is `validation-failed` at `/person`. `PATCH` takes `name`, `parentId` or `toTopLevel`. `POST folders/actions/arrange` sets the order by hand instead of `sortOrder`: `folderIds` are all folders of one parent (at most 1,000) in the order they shall have, and `isByName: true` forgets their places. Folders that are gone, have a role or belong to others are passed over, `not-found` if no other is left. The list comes in display order, and `isPlaced` says that a folder has a place by hand. The two
actions answer with the number of messages (`done`), `mark-all-read` with an `undoId` as well if there was something to mark. The server keeps the numbers of these messages in its memory for an hour, bound to the person and the folder; after that, after a restart or with the id of somebody else `undo-mark-all-read` is `not-found`. It can be repeated. There is no `usage`; the client finds the rules of a folder in the rule set.

### 5.5 Messages

| Method | Path | Purpose | Class | Delivery |
|---|---|---|---|---|
| POST | `messages/query` | Window query (3.7, example 7.2). | read | R1.0 |
| POST | `messages/count` | Numbers of messages of up to 30 lists, each with `scope` and `filter`, for search folders. The mail server is not asked. A list with an unknown folder has `null`. | read | R1.0 |
| POST | `messages/get` | Messages by id (`ids`, `view`); answers `items` and `notFound`. | read | R1.0 |
| GET | `messages/{messageId}` | One message; `?view=summary` or `detail` (default). | read | R1.0 |
| GET | `messages/{messageId}/body` | The rendered body as a rendition (below); `?format=text` forces plain text. May fetch from the back end. | read | R1.0 |
| GET | `messages/{messageId}/quote` | The body for a reply or forward as a rendition; `?rendition=frame` (default) or `editor` (stricter, 10, 3.11), the latter only with `quoteEditing` (D-76). | read | R1.0 |
| GET | `messages/{messageId}/headers` | All header fields in original order, decoded and raw. May fetch from the back end. | read | R1.0 |
| POST | `messages/{messageId}/actions/allow-remote-once` | "Show once": answers `grant` and `expiresAt`. | simple | R1.0 |
| POST | `messages/batch` | One action on many messages (below). | write | R1.0 |
| GET | `messages/{messageId}/invitation` | The invitation card (below). | read | R1.2 |
| POST | `messages/{messageId}/invitation/actions/respond` | Accept, tentative or decline from the reading pane; writes the calendar (D-27, D-77). | write | R1.2 |
| POST | `messages/{messageId}/invitation/actions/apply` | `change`: `add` (to a calendar, without answer), `update`, `reply`, `cancel`, `time` (takes over the time an attendee proposes; the card then has `currentStart` and `currentEnd`). The client calls it by itself when the opened message has `applyOnOpen` (D-111). | write | R1.2 |
| GET, POST | `trusted-senders` | Sender addresses allowed to load remote content, without a condition on authentication results (D-112): `address`. Whole domains are after R1. | read, write | R1.0 |
| DELETE | `trusted-senders/{trustedSenderId}` | Removes one entry. | write | R1.0 |
| GET, POST | `categories` | Categories of all accounts; creates one for `accountId`. | read, write | after R1 |
| PATCH, DELETE | `categories/{categoryId}` | Renames, recolours, sorts; deletes. | write | after R1 |

**Today** there is no `quote` and no `allow-remote-once`. `headers` answers with the header as one text (`text`) and what the own mail server has found out about the sender (`authentication`). The body takes `?remote=true` (show pictures once) and `?text=true`; the quote
of an answer is made by `POST drafts`. A summary has `categories` (keywords in lower case) instead of `categoryIds`. The detail has `summary`,
the recipients, `replyTo`, `sender`, `internetMessageId` and `draftId`; attachments belong to the body, because they are known only after it
was opened.

A category is `keyword`, `name` and `color` and belongs to the person. `GET categories` answers the list, or the five usual labels of SOGo and Thunderbird
(`$label1` to `$label5`, without a name) if there is none; `PUT` replaces it as a whole, at most 50. The labels of messages do not change with it.
`GET messages/{messageId}/parts/{partId}/message` reads an attachment with `isMessage`: `from`, `to`, `cc`, `subject`, `sentAt`, `info`, `html`, `attachments`. The parts in it have ids such as `2~1.2` (part 1.2 of the message that is part 2), which every address with a `partId` takes, at most six messages deep.
`info.receipt` (`asker`, `isFromSender`) says that somebody wants a receipt and has none yet. `POST messages/{messageId}/actions/answer-receipt` with `send` (and `isAutomatic`, `language`) sends it or keeps the message from asking again; a repetition does nothing.
`actions/unsubscribe` sends the one request of RFC 8058 to the server of the sender (10, 7.3) and answers `unsupported-by-account` where that is not enough.

**Summary**: `id`, `accountId`, `folderId`, `threadId`, `kind` (`mail`, `invitation`, `cancellation`, `response`, `other`), `subject`, `from`, `to` (first three) with `toCount`, `receivedAt`, `sentAt`, `preview`, `size`, `isUnread`, `isFlagged`, `isPinned`, `isAnswered`, `isForwarded`, `isDraft`, `importance`, `hasAttachments`, `hasInvitation`, `categoryIds`; R3 adds `followUp` and `classification`.

**Detail** adds all recipients, `replyTo`, `sender`, `deliveredTo`, `internetMessageId`, `attachments` (each `partId`, `name`, `mediaType`, `size`, `isInline`, `isPreviewable`, `url`; on Graph absent until the message was opened), `bodyUrl`, `rawUrl` and `headersUrl`. Sender authentication is **not** part of either projection: it exists only after the message was first opened, in `meta.sender` of the body (D-45).

**Category**: `id`, `accountId`, `name`, `color` (palette key or `#rrggbb`), `isFavorite`, `sortOrder`.

**Today** the body is `message` (the detail), `info`, `html`, `text` and `attachments`. `info` has `state`, `hasOwnColours` (light card), `isTruncated`,
`remoteImages`, `areRemoteImagesShown`, `trackers`, `links` (`reason`, `host`), `isSigned`, `isEncrypted`, `isTrustedSender`, `isForged` (the own mail server found
the sender's domain to be wrong) and `unsubscribe` (`kind` `oneClick`, `mail` or `page`, `target`, `subject`), and for a message that was answered or forwarded `reply` and `forward` (`messageId`, `sentAt`), if what was sent lies in the folder for sent messages. .NET in the browser holds the document and hands it
to the frame. Where pictures are shown, their proxied addresses are in the document already; there is no ETag.

**Renditions (D-59).** Message, quote, draft and event bodies travel in one JSON form, contract `Rendition`:

```jsonc
{ "meta": { "format": "html", "source": "html", "state": "ok" /* … */ }, "html": "<!doctype html>…" }   // or "text"
```

1. A JavaScript module fetches the address, assigns `html` to the frame or the editor, and hands only `meta` to .NET.
2. The answer is never `text/html`; no address serves sender markup as a document.
3. For the frame, `html` is the complete document of 10, 3.10. One rendition serves both canvases, blocked and shown remote content; the module switches attributes.
4. The answer carries an `ETag` and `Cache-Control: private, no-cache`; `If-None-Match` gives 304.

`meta` of a message body (meaning: 10, 3.6 and 4):

| Member | Content |
|---|---|
| `state` | `ok`, `tooLarge`, `tooComplex`, `unsafe`, `empty`. In the second to fourth case `html` holds the plain-text rendering. |
| `source`, `pipelineVersion`, `isTruncated` | `html`, `plainText`, `htmlAsText`; numbers of the pipeline |
| `darkMode` | `dark`: the message has no colours of its own and is shown on the dark canvas; `lightCard`: all others, shown on a white card (D-113). After R1.0 also `mapped` and `senderDark`. |
| `remoteContent` | `isPresent`, `decision` (`blocked`, `allowed`), `reason`, `trackersRemoved`, `canTrustSender`, `references` (`index`, `kind`, `url`) |
| `linkWarnings` | `index`, `reason`, `host` |
| `sender` | `authentication` (`dmarc`, `spf`, `dkim`, `source`), `isExternal`, `replyToDiffers`, `nameMismatch`, `isFirstTime` |
| `security` | `isSigned`, `isEncrypted` (labels only in R1, D-77) |

**Remote content (D-46).** The proxy addresses are in `references` and are inactive until the module sets them. After `allow-remote-once` the module appends `?grant=<grant>` to them. When the operator switched remote content off, the action gives `feature-disabled`.

Errors of a body: `not-found`, `provider-unreachable` when it is not cached, `server-busy` when the renderer is busy.

**Batch.** `messages/batch` takes one `target` and one `action` and runs in chunks (3.9 rule 6).

- `target` is `messageIds` (at most `limits.maxBatchImmediate`) or `threadIds`, each with `sourceFolderId`; or `query` with a scope and filter and optional `exceptMessageIds` or `exceptThreadIds` ("select everything in this folder").
- `sourceFolderId` is required for `move`, `delete`, `archive`, `markJunk` and `markNotJunk`. Messages that are not in that folder are left alone and count as `done` (D-121). For a selection from search results the client sends one request per folder. With `query` the source is the folder in which the query finds the message.
- `action.type` is one of: `setRead`, `setFlagged`, `setPinned` (each with `value`), `move` (`folderId`), `copy` (`folderId`; not with a `query` target), `archive`, `delete` (`isPermanent`), `markJunk`, `markNotJunk`; after R1 `setCategories`.
- The answer has `isComplete`, `done`, `remaining`, `folders` (new counts of the affected folders) and `failed` with `id` and `problem`. For `messageIds` and `threadIds` it also has `results`: `id`, `folderId`, `previousFolderId` (for undo as the inverse action) and `newId` for copies. After an action on a `query` the client offers no undo.
- **Today** the target is `messageIds`, `threadIds` (at most 1,000) or `list`: `scope`, `filter` and `collapseThreads` as in `messages/query`, and `except` with ids of rows. The client adds the time of the choice to the filter as `before`. For a list the server works 15 seconds at most and answers with `remaining`; the client repeats the
  same request until nothing remains, and what is done already costs nothing. `copy` and `snooze` are refused for a list. The answer has `done` and `results`. An action that the
  server refuses ends the request with a problem; chunks before it stay done. Two actions are new: `categorize` (`category`, `value`) and `snooze`
  (`until`, at most a year ahead; 04, 10.7).
  A `move` or `copy` into a folder of another account reads each message here, stores it there with its date and marks, and for a move deletes it afterwards. Whatever breaks off leaves a message twice and never loses one. A move works 15 seconds at most, for ids too, and answers with `remaining`;
  the client sends the same request again. At most 100 messages can be copied at once (`limit-exceeded`). Drafts, and moves out of a shared folder without the right to delete, answer `unsupported-by-account`. The results have no `folderId`, because the message is a new one there.
- `delete` moves to the trash folder of the account; in trash and junk, or with `isPermanent`, it removes for good. `markJunk` and `markNotJunk` move the message and trigger learning as the profile of the back end defines (D-02).

**Today** the card has the members of `InvitationCard`: `method`, `state` (`new`, `current`, `updated`, `outdated`, `foreignSender`), the event as flat members with
`displayStart` and `displayEnd`, `attendees`, `isInvited`, `myResponse`, `eventId`, `calendarId`, `changes`, up to five `conflicts`, `actions` (`respond`, `add`, `update`,
`remove`, `show`), `applyOnOpen` and `informsOrganizer`. `respond` takes `response`, `zone` and `calendarId`. Both actions answer with the new card.

**Invitation card.** `method`, `event` (title, times as event times, recurrence summary, location, organiser, number of attendees), `eventId` and `calendarId` when stored, `myResponse`, `isOutdated`, `isApplied`, `applyOnOpen`, `senderIsParticipant`, `conflictCount`, `actions` (the allowed ones) and `replies` (the scheduling mode of 5.14). `respond` takes `response` (`accepted`, `tentative`, `declined`), optional `calendarId`, `message` and `sendReply`; the last two only where the table in 09, section 3.3 allows them.

### 5.6 Threads

| Method | Path | Purpose | Class | Delivery |
|---|---|---|---|---|
| GET | `threads/{threadId}` | A thread with its messages in date order; `?view=summary` (default) or `detail`; `?folderId=` limits it to one folder. | read | R1.0 |
| POST | `threads/get` | Aggregates by id (`ids`, `folderId`); answers `items` and `notFound`. | read | after R1 |

The aggregate (`thread` of a window row) has `messageCount`, `unreadCount`, `senders` (up to five names), `hasAttachments`, `hasInvitation`, `isFlagged`, `isPinned`, `importance` and `latestAt`, all for the scope of the query: a thread with two messages in the Inbox and one in Sent has the count 2 in the Inbox. `threads/{threadId}` without `folderId` returns all of them. Threads are per account and have no state type; merging two threads (04, 8.11) is a `message` change. Actions on threads go through `messages/batch`.

### 5.7 Blobs, attachments and images

| Method | Path | Purpose | Class | Delivery |
|---|---|---|---|---|
| POST | `blobs` | Uploads one file as the raw body (`application/octet-stream`); `?accountId=`, `?name=`, `?purpose=` (`attachment`, `inline`, `signature`, `import`). Answers 201 with `id`, `name`, `mediaType` (detected), `size`, `sha256`, `url`, `imageUrl` for raster images, `expiresAt`. | write | R1.0 |
| DELETE | `blobs/{blobId}` | Discards an upload that nothing references. | write | R1.0 |
| GET | `blobs/{blobId}` | Download of an upload. | content | R1.0 |
| GET | `messages/{messageId}/parts/{partId}` | Attachment; `?disposition=inline` for the preview list (10, 6). May fetch from the back end. Supports ranges. | content | R1.0 |
| GET | `messages/{messageId}/parts/{partId}/text` | **Today** built: the first MiB of a text file as text, with `isTruncated`. Anything that is no text gives `unsupported-media-type`. | read | R1.0 |
| GET | `messages/{messageId}/parts/{partId}/attached-contacts` | **Today** built: the contacts of an attached file as `items` (50 at most, like `contacts/{contactId}` without ids) and `total`. `no-contacts` for a file without any. | read | R1.0 |
| GET | `messages/{messageId}/raw` | The message source as `message/rfc822`; `?disposition=inline` shows it as plain text. | content | R1.0 |
| GET | `messages/{messageId}/attachments/archive` | All attachments as one zip download. | content | R1.0 |
| GET | `images/parts/{messageId}/{partId}` | Inline image of a message. | content | R1.0 |
| GET | `images/blobs/{blobId}` | Uploaded image of a draft or signature. | content | R1.0 |
| GET | `images/remote/{token}` | The remote-image proxy (D-46), through the hardened client (D-47); optional `?grant=`. | content | R1.0 |
| GET | `events/{eventId}/attachments/{attachmentId}` | Inline data of an event attachment. | content | after R1 |
| GET | `calendars/{calendarId}/export`, `address-books/{addressBookId}/export` | The calendar with its tasks as `.ics`, the address book as `.vcf`. A calendar with entries nobody can read comes as `.zip` with these beside the `.ics`. | content | **today** built |

**Today** there are no `blobs`: a file belongs to a draft from the start (`POST drafts/{draftId}/attachments?name=&inline=`, the raw file as body).
`?inline=true` shows a picture or the source. The token of a remote picture holds its target encrypted, for one person and two hours, so
having it is the permission.

1. All answers go through the one response helper of D-45; headers, preview list and cache rules are in 10, sections 6 and 9.1.
2. `api/v1/images/` is the only prefix the mail frame may load from; the frame's policy names it (10, 3.10). Only raster types detected from the bytes are served there.
3. The session cookie and the fetch-metadata rules of 3.2 protect content routes. Only the proxy address is signed: its token binds account, message, reference and target (10, 4.3). If G12 shows that the frame sends no cookie, the other image addresses get a token as well; the paths allow it.
4. Failures of image routes are plain status codes (403, 404, 429, 502) without a body.
5. A JavaScript module sends uploads directly from the browser's file object; the server streams them to storage (D-31, D-86) and enforces `limits.maxUploadBytes` while receiving. An upload that no draft, outbox item, signature or import references expires after 24 hours.

### 5.8 Drafts

| Method | Path | Purpose | Class | Delivery |
|---|---|---|---|---|
| POST | `drafts/actions/seed` | Computes a reply, a forward or the import of a foreign draft without storing anything (below). | read | R1.0 |
| GET | `drafts` | Open drafts of the principal, without bodies. | read | R1.0 |
| GET | `drafts/{draftId}` | One draft without body. | read | R1.0 |
| PUT | `drafts/{draftId}` | Creates the draft under a client-minted id (`If-None-Match: *`) or saves its header fields (`If-Match`). | write | R1.0 |
| GET | `drafts/{draftId}/body` | The body in editor form as a rendition. | read | R1.0 |
| PUT | `drafts/{draftId}/body` | Saves the body as JSON with `format` and `html` or `text` (`If-Match`). | write | R1.0 |
| GET | `drafts/{draftId}/quote` | The quoted original as a rendition; `?rendition=` as in 5.5. | read | R1.0 |
| POST | `drafts/{draftId}/actions/store-copy` | Writes the copy to the mailbox now. | write | R1.0 |
| DELETE | `drafts/{draftId}` | Discards the draft and its copy in the Drafts folder (`If-Match`). | write | R1.0 |
| POST | `drafts/{draftId}/actions/restore` | Undoes a discard within the undo period. | write | after R1 |

**Today** a draft is one document with one version.

| Call | Does |
|---|---|
| `POST drafts` | makes a draft and answers with it. `mode` is `new`, `reply`, `replyAll`, `forward` or `open` with `messageId`; `timeZone` and `language` are for the lines above a quote, `isPlainText` chooses the format. `proposal` (`invitationMessageId` or `eventId` with `occurrenceKey`, `start`, `end`, `zone`) makes it a message in which an attendee asks the organiser for another time (09, 10.4a); `permission-denied` if the user is not invited. `attachedMessageIds` adds messages as files. A draft nobody changes is seen by nobody and is deleted after a day |
| `GET drafts`, `GET drafts/{draftId}` | drafts with everything: `from`, `to`, `cc`, `bcc`, `subject`, `html`, `importance`, `attachments`, `etag`, `mode`, `sourceMessageId`, `savedAt`, `lockedBy`, `isPlainText`, `hasProposal`, `requestsReceipt`, and once `addressToCheck` |
| `PUT drafts/{draftId}` | saves all that can be changed, the text included; `html` is an ordinary member and is cleaned before it is stored |
| `POST drafts/{draftId}/actions/send` | 5.9 |

The quoted original stands in the text. The state of the copy in the mailbox is not told.

1. **Seed.** `mode` is `reply`, `replyAll`, `forward`, `forwardAsAttachment`, `editAsNew` or `openDraft` (a message of the Drafts folder), with `sourceMessageId`. The answer is a `draft` without id and version, plus `senderSelection` (`reason` of 07, section 7, `suggestions` for the From list, and `addressToCheck`: a delivery address without an identity that the client has checked and preselects when it is allowed, D-106), `signatureId`, `quoteUrl` and `bodyUrl` (only where the source body becomes the editor content). For `openDraft` of a message that belongs to an open draft the answer names its `existingDraftId`. The client stores the draft at the first change (`../specs/ui-03-compose-and-identities.md`, 11.2). A new message needs no seed.
2. **Draft.** `id`, `accountId`, `identityId` (optional), `from` (concrete address and name), `senderVerdict`, `replyTo`, `to`, `cc`, `bcc`, `subject`, `bodyFormat` (`html`, `text`), `source` (`mode`, `sourceMessageId`), `quote` (`state`: `none`, `attached`, `inlined`, `removed`; `url`, `header` with sender, date and subject), `attachments`, `importance`, `mailboxCopy` (`state`: `none`, `current`, `stale`, `failed`; `messageId` of the copy in the Drafts folder, found through folder, UID and UIDVALIDITY of the last append (06, 4.8); `savedAt`, `problem`), `lockedByOperationId`, `savedAt`, `etag`.
3. **From** is always a concrete address, with or without an identity. The server compares it with grants and earlier checks on every save and reports `senderVerdict`; it never rejects a save for that reason. The hard check is at send time (5.9).
4. **Attachments.** An entry has `id`, `source` (`{ "kind": "blob", "blobId" }`, `{ "kind": "part", "messageId", "partId" }` or `{ "kind": "message", "messageId" }`), `name`, `mediaType`, `size`, `isInline`, `contentId`.
5. **Body.** The editor's JavaScript saves and loads it. Header fields and body share one version: every answer has the new `etag`; the answer to a body save also has `sizeBytes`, `inlineBlobIds` and `isContentRemoved` (by the sanitiser, D-34).
6. **Editing the quote.** The module loads `rendition=editor`, inserts it, and the next header save sets `quote.state` to `inlined`.
7. **Autosave** writes the store only; the copy in the Drafts folder follows after a quiet period (12, 4.14).
8. A stale version gives 412, a draft owned by a send 409 `draft-locked`. Other tabs learn of changes through the `draft` type.

### 5.9 Send, outbox and operations

| Method | Path | Purpose | Class | Delivery |
|---|---|---|---|---|
| POST | `outbox` | Submits a draft for sending, at once or later (example 7.4). | queued | R1.0 |
| POST | `drafts/{draftId}/actions/attach-messages` | **Today**: lets messages go along as files (`messageIds`, at most 50). The answer names those that were not there yet. | simple | after R1 |
| GET | `outbox` | Items that are not final, and failed ones until their draft is changed, sent again or discarded. `?include=recent` adds everything that ended in the last seven days. | read | R1.0 |
| GET | `outbox/{operationId}` | One item. | read | R1.0 |
| PATCH | `outbox/{operationId}` | Changes `sendAt` while the item is `scheduled`. | write | after R1 |
| POST | `outbox/{operationId}/actions/cancel` | Undo send, or cancel a scheduled or waiting send. The draft becomes editable again; `too-late` once submission began. | write | R1.0 |
| POST | `outbox/{operationId}/actions/send-now` | Ends the waiting time. | write | after R1 |
| POST | `outbox/{operationId}/actions/resolve` | The user's decision for an `unknown` item: `sendAgain`, `treatAsSent` or `returnToDraft`. | write | R1.0 |
| POST | `outbox/{operationId}/actions/retry-copy` | Tries again to store the Sent copy. | write | R1.0 |
| GET | `outbox/{operationId}/message` | The kept message as `message/rfc822`, after a failed copy or an unknown outcome. | content | R1.0 |
| GET | `operations` | Durable operations, filtered by `accountId`, `type` and `state` (also `active`). | read | after R1 |
| GET | `operations/{operationId}` | State, stage, progress, result or problem of one operation. | read | after R1 |
| POST | `operations/{operationId}/actions/cancel` | Cancels an operation that is `isCancellable`; done parts stay done. | write | after R1 |

**Today** `POST drafts/{draftId}/actions/send` takes `etag`, `undoSeconds` (0 to 60) and `sendAt` (at most a year ahead) and answers 200 with the item.
`GET outbox` lists what has not ended, what ended within a day, and for seven days what needs somebody: a failed message, or one whose copy for the Sent folder was lost (`warnings`, `hasMessage`); rows go after seven days. The states are `scheduled`, `running`, `waiting`,
`done`, `failed`, `unknown` and `canceled`, without a stage. An item has `id`, `accountId`, `draftId`, `state`, `notBefore`, `subject`, `from`, `recipients`, `isCancellable`,
`problem`, `detail`, `warnings`, `createdAt` and `finishedAt`. An `unknown` message that turns up in the mailbox settles itself (07, 8.9). `actions/reschedule` takes `sendAt`, or
nothing for "now", and stands for `PATCH` and `send-now`; `actions/store-sent-copy` stands for `retry-copy`. `GET drafts?onlyHere=true` lists the drafts whose copy is not in the mailbox.

1. The client saves the draft and its body and waits for both answers. It then calls `POST outbox` with `draftId`, `draftEtag`, optional `undoSeconds` (default from the settings document, at most `limits.maxUndoSeconds`). The operation id of the request becomes the id of the item.
2. The server checks before it queues anything (07, 8.3): the draft version (412), recipients and sizes (`validation-failed`, `too-many-recipients`, `message-too-large`), and the From address against grants and sender checks (`sender-not-granted`). `sendAt` for sending later comes after R1.
3. It answers 202 with the item in state `scheduled` and `notBefore`, the end of the undo window. The draft is locked.
4. At `notBefore` the account's queue builds the message, submits it (D-19) and stores the Sent copy. Each stage change moves the `outbox` token.
5. A pending item keeps the temporary app password, also after sign-out, for at most 24 hours (D-105). Then it becomes `failed` with an explanation, and the message is an editable draft again.

| State | Stage | Meaning | The client may |
|---|---|---|---|
| `scheduled` | | waiting for `notBefore`; `waitReason` is `undoWindow` | cancel |
| `queued` | | due, waiting for the account's queue | cancel |
| `running` | `building` | composing; no external effect | cancel |
| `running` | `submitting`; Graph also `uploading`, `confirming` | the message is being transmitted | |
| `running` | `submitted`, `savingCopy`, `completing` | accepted, which is the commit point; then Sent copy, flag on the original, removal of the draft | |
| `waiting` | | `waitReason` `retry` (with `notBefore`) or `credential`: the mail server refused the login although the access is still in order at mailcow, or that cannot be checked right now; tried again within the same 24 hours. If the access was withdrawn at mailcow, the item becomes `failed` at once and the message is in Drafts (D-122) | cancel |
| `done` | | sent; `sentMessageId` once the copy is cached; `warnings` such as `sent-copy-not-saved` | retry the copy |
| `failed` | | definitive rejection; `problem`. The draft is editable again; a new send is a new item. | |
| `unknown` | | connection lost after the message data (D-18); never retried by the server, never expires | resolve |
| `canceled` | | the draft is editable | |

An outbox item has `id`, `accountId`, `type` (`send`), `purpose` (`mail`; `invitation` after R1), `state`, `stage`, `waitReason`, `notBefore`, `createdAt`, `updatedAt`, `finishedAt`, `attempts`, `isCancellable`, `problem`, `warnings`, `draftId`, `identityId`, `from`, `sentFrom` (when the server used another address), `subject`, `recipientCount` and `sentCopy` (`pending`, `saved`, `failed`, `byServer`). After R1 the same record, with `progress` and `result`, serves other durable operations.

### 5.10 Search

| Method | Path | Purpose | Class | Delivery |
|---|---|---|---|---|
| POST | `search` | Starts a search session and returns its first window. | read | R1.0 |
| GET | `search/{searchId}` | Status per account and the revision of the result; with `?revision=` and `?wait=` (at most 20 s) the answer is held until the revision changes. | read | R1.0 |
| DELETE | `search/{searchId}` | Releases the session. | simple | R1.0 |
| GET | `search/suggestions` | Recent searches and people; `?q=`. | read | after R1 |
| DELETE | `search/history` | Clears the recent searches. | write | after R1 |

**Today** there is no search resource. `messages/query` with `filter.text` answers from the store at once; the same query with `isInBody: true` lets
the mail server look into the messages as well and answers when that is done, with `wasBodySearched` (04, 11).

1. `POST search` takes `scope`, `text`, an optional `filter` (3.7), `sort`, `zone`, `limit` and `view`. `text` may use the operators of `../specs/ui-02-mail.md`, 4.4 (after R1). The answer contains the filter the server derived (`parsed`), `searchId`, `revision`, the first window in the form of 3.7 from the cached metadata of all accounts in scope, and `accounts` with `remoteState` (`pending`, `done`, `failed`, `unsupported`) and `isTruncated`.
2. Each back end whose `mail.bodySearch` is not `none` is asked for body matches. Every merge raises `revision` and changes the `queryState`.
3. The client pages through the result with `messages/query` and `scope: { "searchId": ... }`.
4. The result is capped at `limits.maxSearchResults`; `total` then reports the cap and `isTotalCapped` is true.
5. A session ends after an idle time or by `DELETE`. An expired `searchId` gives 404; the client starts again.

### 5.11 Rules

All paths are below `accounts/{accountId}/rules`. The rule model with its condition and action ids is specified in 08, section 3. cowlook reads and writes only its own format (D-109).

| Method | Path | Purpose | Class | Delivery |
|---|---|---|---|---|
| GET | (root) | The rule set; `?refresh=true` asks the back end first. | read | R1.1 |
| PUT | (root) | Replaces the rule set as a whole (`If-Match`; D-71; example 7.6). | write | R1.1 |
| POST | `actions/validate` | Checks `items` without saving. | read | after R1 |
| GET | `script` | A script as text in JSON, read-only: `?which=active` (default) or `previous`. | read | R1.1 |
| POST | `actions/take-over` | Activates the script that cowlook owns (D-72). `scriptRevision` of the script the user saw; `includePrevious` says whether that script keeps running, included by cowlook's; if it is missing, the switch stays as it is. Also used when another program has activated its own script again. | write | R1.1 |
| POST | `actions/release` | Roll-back: activates the script that was active before the take-over (`If-Match`). `not-found` when there is none any more. | write | R1.1 |
| POST | `actions/restore` | Makes the one saved previous version current (`If-Match`). | write | R1.1 |
| POST | `{ruleId}/actions/run` | "Run rule now". | queued | after R1 |
| GET | `import`, `versions` | Conversion of a foreign script into rules (**today** for SOGo's, 5.12a); a longer history. | read | after R1 |

**Rule set**: `accountId`, `etag`, `scriptRevision`, `backend` (`kind`, `state`, `scriptName`, `activeScriptName`), `isStale`, `items` (the rules in order), `previousScript` (`name`, `isIncluded`, `isMissing`, `findings`), `hasPreviousVersion`, `redirectTargets` (`address`, `source`: `forwarding` or `rule`, `itemId`) and `warnings`. `state` is `empty`, `managed`, `foreignActive`, `managedInactive`, `modifiedExternally` or `unavailable` (08, 2.2).

**Today** the answers are the rule set itself, without a wrapper. It also has `abilities`: the usable conditions and actions, limits and
the domains mail may be sent on to. Conditions and actions are flat records with `type`; a rule has `warnings` and neither `kind` nor `state`.
ETags are hashes of the content. A 412 has `currentEtag`; the client reads the fresh set with `GET`. When nothing was read since the start of the
server, `GET` answers `provider-unreachable` while the mail server is away. `*` in `If-Match` stands for any version.

1. There are no calls for single rules: order, enabling and deletion are changes of the list (D-71). New rules are sent without `id`; the server assigns ids and returns the stored set. `PUT` also takes `includePrevious`, the switch for the old script.
2. `PUT` validates the model (`validation-failed`, `unsupported-by-account`, `limit-exceeded`, `policy-violation`), reads the script again and compares versions. If it was changed elsewhere, the answer is 412 `state-mismatch` with `externalEdit` and the fresh set in `current`, and nothing is written. The server then checks the generated script (`rules-script-rejected`) and stores it (08, 9.2). On Graph the answer adds `itemResults`.
3. In the states `foreignActive` and `managedInactive` every write answers 409 `rules-foreign-script` with `state` until `take-over` was called; in `modifiedExternally` until `actions/restore` brought back what cowlook wrote. In state `empty` the first `PUT` creates and activates the script.
4. An unreachable back end gives `provider-unreachable` on writes; `GET` then answers the cached set with `isStale: true` and state `unavailable`, or `not-ready` when nothing was read yet.

### 5.12 Automatic replies, forwarding, sender lists

All paths are below `accounts/{accountId}/`.

| Method | Path | Purpose | Class | Delivery |
|---|---|---|---|---|
| GET, PUT | `auto-reply` | Automatic replies with the fields of 08, 11.1; `status` is derived by the server. `PUT` also takes `includePrevious: false`, which switches the old script off in the same step. | read, write | R1.1 |
| GET, PUT | `forwarding` | `enabled`, `addresses`, `keepCopy` (08, 11.2); audited (D-53). | read, write | R1.1 |
| GET, PUT | `sender-lists` | `blocked` and `safe`: addresses and domains (D-81). | read, write | after R1 |
| POST | `sender-lists/actions/block` | Adds one `address` to `blocked` and removes it from `safe`. | write | after R1 |
| GET, PUT | `additional-addresses` | Further addresses under which mail reaches this mailbox, at most 50 (08, 6.4); the answer also lists the `detected` ones. | read, write | after R1 |

**Today** the texts of the automatic reply are the members `text` and `externalText`, with `html` and `externalHtml` beside them for a reply with formatting (08, 11.1), and both documents say what the server can do: `isSupported`,
`canSchedule`, `canTellOutsiders`; `maxAddresses`, `allowedDomains`.

On Sieve back ends these documents are managed sections of the same script as the rules (D-22). Each has its own `etag`, so a change of the rules does not invalidate an open form. `PUT` needs `If-Match`; whether the script was changed by another program is part of the script state of 5.11 and covers the whole script. Switching on an automatic reply while the included old script contains one answers `conflict` with reason `two-replies`, unless `includePrevious: false` is sent as well (08, 11.1); the state of the rule set carries the warning `two-replies` when this arises later. Errors and script states are those of 5.11. They share the state type `mailboxSettings`.

### 5.12a Taking over from SOGo (**today**)

| Method | Path | Purpose | Class |
|---|---|---|---|
| POST | `accounts/{accountId}/sogo-import/actions/preview` | What somebody has in SOGo and what would become of it. Changes nothing | read |
| POST | `accounts/{accountId}/sogo-import` | Takes over what was chosen (08, 10.5; 07, 13) | write |

Both take `settings`, the entries of SOGo's settings the client has picked out of the page (02, 5.3a), up to 6 MiB because signatures hold pictures, and `zone`, in which the days of a reply begin. Without `settings` the server asks SOGo, and does without if that answers nothing.

The preview has `version`, `hasSettings`, `hasFilters`, `filters`, `automaticReply`, `forwarding`, `signatures` (`address`, `text`, `hasPictures`, `isKnown`) and `settingsAddress`, the page for the person's own browser. An entry of `filters` has its `rule`, or null with `obstacle` and `detail`; `notes` name what is not quite the same, and `isKnown` says that there is such a rule already.

Taking over sends `version`, `takesFilters` and the addresses of the wanted `signatures`. The answer counts what was added. `state-mismatch` (412) means that the filters are not those of the preview any more, `bad-request` that these are no settings of SOGo, and `not-found` that there is nothing to take over.

### 5.13 Settings document

Built with the API foundation (WP-103), before the shell and the message list: theme, density and the display zone come from it. The settings dialog follows later.

| Method | Path | Purpose | Class | Delivery |
|---|---|---|---|---|
| GET | `settings` | The settings document of the principal (D-36). | read | R1.0 |
| PATCH | `settings` | Changes it with JSON Merge Patch (RFC 7396); `If-Match` optional. Answers with the whole document. | write | R1.0 |

The document is `{ "schemaVersion": n, "etag": ..., "values": { ... }, "explicitKeys": [ "mail.list.density", ... ] }`. `values` is the effective document after shipped and deployment defaults; `explicitKeys` names what the user chose; `null` in a patch removes the user's value. The sections (`general`, `appearance`, `notifications`, `accessibility`, `layout`, `mail`, `calendar`, `viewState`) and all keys are owned by `../specs/ui-04-settings-rules-and-view.md`, section 5. There is no part per account: what belongs to an account is a resource. Unknown keys and wrong values give `validation-failed` with one entry per key, and nothing is changed. Without `If-Match` two tabs that change different keys do not conflict; for the same key the later write wins. Keys that hold ids (favourites, default account, default and last used calendar) refer to durable ids (3.4); ids that no longer exist are ignored.

### 5.14 Calendars

**Today** one list holds calendars and task lists: `holdsEvents` and `holdsTasks` say what a collection takes, on SOGo always both. `GET calendars` also has `accounts` with
the state of each calendar server. `POST` creates one (`id`, `accountId`, `name`, `color`, `holdsEvents`, `holdsTasks`), `PATCH` takes `name`, `color` (`#RRGGBB`), `isVisible`,
`sortOrder`, `remindersEnabled`, `isDefault`, `isDefaultTaskList` and `makesBusy` (whether others see that the owner is busy; null where nobody can choose it), `DELETE` removes it with everything in it. `refresh` compares now and waits at most 20 seconds. There is no
`watch`: the server compares once a minute while somebody is here (09, 5). `calendars/{calendarId}/actions/import?zone=&start=` takes the file itself as body and answers with `total`, `created`, `existing`, `failed` and `next`; with `next` the client sends the same file once more from there. Not built: sharing.

`GET calendars` also has `sources`: calendars from the web and from other servers (09, 12), each with `id`, `accountId`, `kind` (`web`, `server`), `name`, `host`, `userName`, `readAt` and
`problem`. `kind` is `web`, `server`, `holidays` (with a region such as `de-by` as `address`) or `birthdays`; the last two take a `language` and cannot be changed. A calendar of a source has its id in `sourceId`; its `kind` is `subscription` or `external`. `POST calendar-sources` adds one (`id`, `accountId`, `kind`, `address`, `name`, `userName`,
`password`), `PATCH calendar-sources/{id}` gives it another `address`, `userName` or `password`, `DELETE` removes it with its calendars. The first two read the source before they answer and are limited to
20 a minute for one person, because the caller chooses where the server connects to. Two codes are new: `credentials-refused` and `no-calendar`; `provider-unreachable` also stands for an address that
is not allowed, so that nobody finds out what exists around the server. Address and password are in no answer. A calendar has `canWrite`, `canManage` and `canInvite`
instead of `capabilities`, `scheduling` as below and `isLoaded`.

| Method | Path | Purpose | Class | Delivery |
|---|---|---|---|---|
| GET | `calendars` | All calendars of all accounts, including subscriptions, with the user's metadata merged in. | read | R1.2 |
| PATCH | `calendars/{calendarId}` | Per user: `color`, `isAutoColor`, `isVisible`, `sortOrder`, `groupName`, `nameOverride`, `remindersEnabled`. Changing name and description on the back end is after R1. | write | R1.2 |
| PATCH | `calendars` | The per-user fields of several calendars at once: `items` with `id`, `set`, `clear`. | write | after R1 |
| POST | `calendars/actions/refresh` | "Synchronise now" for `calendarIds`. | simple | after R1 |
| POST | `calendars/actions/watch` | A calendar view or the agenda pane is open: `calendarIds`, `seconds` (at most 300). Checks once unless the last check is younger than 15 s, and keeps the fast polling interval until the time is over (D-25); repeated while the view is visible. | simple | R1.2 |
| POST | `calendars` | Creates a calendar at the own server. | write | **today** built |
| POST, PATCH, DELETE | `calendar-sources` | Calendars from elsewhere, see above. Takes the place of `kind` and `address` here and of `check-subscription`. | write | **today** built |
| GET, PUT, DELETE | `calendars/{calendarId}/publication` | Whether others can read the calendar without signing in: `address`, `detail` (`busy`, `titles`, `everything`), `readAt`. `PUT` publishes or changes it, `isRenewed` gives it a new address. The file itself is at `/publish/{secret}.ics`, outside of the API. | write | **today** built |
| DELETE | `calendars/{calendarId}` | Deletes a calendar; for a subscription or an opened shared calendar only removes it from the list. | write | after R1 |
| POST | `calendars/{calendarId}/actions/import` | **Today** in a simpler form (head of 5.14). Imports an uploaded file: `blobId`, `existing` (`skip`, `update`), `isDryRun` for the preview. Result: `created`, `updated`, `skipped`, `failed`. | queued | after R1 |
| POST | `calendars/actions/find-shared` | Calendars that a person (`accountId`, `address`) shares with the user. | read | after R1 |
| POST | `calendars/actions/open-shared` | Adds one of them. | write | after R1 |
| GET, PUT, DELETE | `calendars/{calendarId}/sharing` | **Today** built: `PUT` gives one person (`person`, or `everybody`) exactly the rights `normal`, `private`, `confidential` (`none`, `busy`, `read`, `respond`, `write`), `canCreate` and `canDelete`; `DELETE ?person=` removes the entry. All three answer with the whole list. | read, write | built |
| POST | `busy-times/query` | **Today**: `accountId`, 1 to 50 `people`, `from` and `to` (at most 31 days apart), `zone`. For each person `isKnown` and the busy `periods` in wall-clock time of the zone, never a title (09, 10.6). Where the server tells nothing: 422 `unsupported-by-account` | simple | after R1 |
| GET | `accounts/{accountId}/rooms` | **Today**: what can be booked at the own mail server, by name: `address`, `name`, `kind` (`room`, `resource`). Empty where nothing is set up. `unsupported-by-account` for an account of another server |
| GET, POST | `shared-calendars` | **Today** in the place of `find-shared`: `?accountId=&owner=` lists what a colleague lets this person see; `POST` with `accountId`, `owner` and `key` adds one. `DELETE calendars/{calendarId}` on a calendar with `canLeave` only takes it out of the list. | read, write | built |

**Calendar**: `id`, `accountId`, `name`, `description`, `kind` (`calendar`, `subscription`, `shared`), `access` (`owner`, `write`, `read`, `freeBusy`), `owner`, `serverColor`, the per-user fields above, `isDefaultOnBackEnd`, `sync` (`state`, `lastSuccessAt`, `nextAttemptAt`, `problem`), for subscriptions `addressHint` (masked) and `refreshMinutes`, `capabilities` and `limits` (`maxReminders`, `maxAttendees`, `maxResourceBytes`).

`capabilities` holds the flags of 09, 3.3 in camelCase (`writeEvents`, `manageCalendar`, `serverColor`, `floatingTimes`, `freeFormRecurrence`, `extraDates`, `emailReminders`, `showAsExtended`, `classification`, `categories`, `attendees`, `freeBusyLookup`, `attachments`, `proposeNewTime`, `htmlDescription`, `serverReminderState`, `schedulingMessage`, `sharing`) and the scheduling mode in two directions (D-27):

```json
"scheduling": { "organizerMail": "server", "replies": "server" }
```

Each value is `server` (the back end sends), `client` (cowlook sends) or `none`. SOGo side-by-side reports `server` for both, in-stack `client` for both; with the operator switch for organiser mail side-by-side the pair is `client` and `server` (G4). The sharing endpoints and `find-shared` depend on SOGo's own interface (unverified, G4).

### 5.15 Events

**Today** creating is `POST events` (`id`, `calendarId`, `event`, `zone`). Scope and occurrence are members and not parts of the path: `scope` is `all`, `this` or `following`, with
`occurrenceKey`, in the body of `PATCH` and in the query of `DELETE` and `GET`. `PATCH` has the new values in `set` (missing = unchanged, empty = cleared), `newEventId`, `exceptions` (`fail`,
`shift`, `drop`) and `stopRepeating`; it answers with `event` and, after `following`, the new series in `following`. `move-event` (`calendarId`) puts an event into another calendar of the
account and keeps its id; into one of another account it takes `newId` and `zone` as well (09, 9.4a). A window (`items`, `isTruncated`, `loadingCalendarIds`) is at most 400 days and 5,000 rows. Every row carries `displayStart` and `displayEnd`, the
wall-clock time in the zone of the request, so the browser needs no arithmetic with zones. A meeting of somebody else can be changed in `reminders`, `showAs`, `classification` and
`categories` only. There is no occurrence resource, no `returnWindow`, no search and no free-busy.

| Method | Path | Purpose | Class | Delivery |
|---|---|---|---|---|
| POST | `events/query` | Date-window query that returns expanded occurrences of all calendars (example 7.5). | read | R1.2 |
| GET | `events/{eventId}` | The whole event: single event or series. | read | R1.2 |
| GET | `events/{eventId}/description` | The description as a rendition (5.5); R1 has the plain text in the event. Remote content of events is never loaded. | read | after R1 |
| GET | `events/{eventId}/occurrences/{occurrenceKey}` | One occurrence with its exception applied. | read | R1.2 |
| PUT | `events/{eventId}` | Creates an event with a client-minted id (`If-None-Match: *`). | write | R1.2 |
| PATCH | `events/{eventId}` | Changes fields of a single event or of the whole series. | write | R1.2 |
| DELETE | `events/{eventId}` | Deletes a single event or the whole series. | write | R1.2 |
| PATCH, DELETE | `events/{eventId}/occurrences/{occurrenceKey}` | Changes or deletes this occurrence; with `?scope=thisAndFollowing` this and all following. | write | R1.2 |
| POST | `events/{eventId}/actions/cancel` | The organiser cancels a meeting: `notify`, `message`, optional `occurrenceKey` and `scope`. `DELETE` does the same without choices and is the only way in R1. | write | after R1 |
| POST | `events/{eventId}/actions/respond` | Answers an invitation; with `occurrenceKey` for one occurrence. **Today** also `delegated` with `delegateTo` (`address`, `name`): somebody else goes. `unsupported-by-account` where the calendar server does not tell people. | write | R1.2 |
| POST | `events/{eventId}/actions/resend-invitations` | Repeats invitation or reply mail that failed (mode `client`). | write | after R1 |
| POST | `events/search` | **Today**: `text` and `zone`, over all calendars. Answers `items` (what is to come, then what is over; one occurrence for a series), `upcomingCount` and `isTruncated` (`../specs/ui-05-calendar.md`, 4.4). | read | built |
| POST | `free-busy/query` | Busy times of `addresses` in a window; "no information" for people of other servers. | read | after R1 |

The event model is specified in 09, section 6. The contract here:

1. **Window.** `events/query` takes `start` and `end` (instants, half-open), `zone` (needed to place floating and all-day events), optional `calendarIds` (default: the visible calendars) and `includeDeclined`. The window is at most `limits.maxEventWindowDays` long. The answer has `occurrences`, `calendars` (per calendar `syncState` and `isComplete`), `isTruncated` and `states`. It is not paged; rows are ordered by start, end and id.
2. **Occurrence row.** `eventId`, `occurrenceKey` (absent for single events), `calendarId`, `accountId`, `kind` (`single`, `occurrence`, `exception`), `title`, `location`, `start` and `end` as event times, `isAllDay`, `showAs` (`free`, `tentative`, `busy`, `outOfOffice`, `workingElsewhere`, `unknown`), `classification` (`normal`, `private`, `confidential`), `isDetailsWithheld`, `status`, `isRecurring`, `isOrganizer`, `organizer`, `myResponse`, `hasAttendees`, `hasReminder`, `hasAttachments`, `categories` (names), `onlineMeetingUrl`, `canEdit`, `canRespond` and `etag`.
3. **Detail** adds `descriptionText`, `attendees` (address, name, role, kind, response), `reminders`, `recurrence` (`pattern` when it fits the six patterns, else `summary` and `isEditable: false`), `exceptionKeys`, `excludedKeys`, `attachments`, `flags` and `schedulingState` (`none`, `pending`, `sent`, `invitationNotSent`, `replyNotSent`, with `operationIds`).
4. **Edit scope.** Whole series: the event path. This occurrence: the occurrence path; the server stores an exception or an excluded date. This and all following: `?scope=thisAndFollowing`; the server ends the series before the occurrence and, for a change, creates a new series, whose id the client may mint as `newEventId`; the answer contains both events.
5. **Body of a change**: the write model below, with `If-Match`.
6. **Answer.** The confirmed event as read back from the back end (D-25) and its occurrences in `returnWindow`. With `client` scheduling (after R1) the mail is an outbox item with purpose `invitation`; its failure is the warning `invitation-not-sent` and never undoes the calendar write.
7. **Errors**: 412 with `current`; `conflict` when a change on the back end touched the same fields; `permission-denied` for a read-only calendar; `recurrence-unsupported`; `organizer-not-allowed`; `not-found`, also for an occurrence key that is not in the series.
8. `respond` takes `response`, `occurrenceKey`, `message` and `sendReply`; the last two only where the table in 09, section 3.3 allows them.

#### Event write model (R1.2)

This is the complete form of every request that creates or changes an event. `PUT events/{eventId}` sends `calendarId` and `event`; a missing field means "none". `PATCH` sends `set` and `clear`; only the named fields change. Contracts: `EventDraft`, `EventPatch`, `RecurrencePattern`, `RecurrenceRange`, `ReminderDraft`, `AttendeeDraft`.

| Field | Type | Series, single event | One occurrence | `clear` | Rules |
|---|---|---|---|---|---|
| `title` | text, 255 | yes | yes | yes | may be empty |
| `start`, `end` | event time (3.5) | yes | yes | no | required in `PUT`; always sent together. Kind `zoned` or `date`; `utc` is accepted; `floating` only with the flag `floatingTimes`. Both of the same kind; the end is exclusive and after the start |
| `location` | text, 255 | yes | yes | yes | |
| `descriptionText` | text, 32,000 | yes | yes | yes | an HTML description of another program is replaced when the text is edited |
| `showAs` | `free`, `busy`; with `showAsExtended` also `tentative`, `outOfOffice`, `workingElsewhere` | yes | yes | no | missing in `PUT`: `free` for `date`, else `busy` |
| `classification` | `normal`, `private`, `confidential` | yes | yes | no | missing in `PUT`: `normal`. The form offers the first two |
| `reminders` | list of reminders, at most `limits.maxReminders` | yes | yes | yes | replaces the whole list |
| `recurrence` | `pattern` and `range` | yes | only with `scope=thisAndFollowing` | yes | `clear` turns the series into its first event |
| `attendees` | list of `address`, `name`, `role` (`required`, `optional`), `kind` (`individual`, `room`, `resource`; only for somebody new) | yes | yes | yes | needs the flag `attendees`; replaces the whole list. Answers of people who stay are kept; the user's own address is refused |

After R1: `categories`, `descriptionHtml`, `responseRequested`, `organizerAddress`, attachments.

Beside the fields a request may carry `returnWindow` (`start`, `end`, `zone`), `exceptions` (`shift`, `drop`), with `scope=thisAndFollowing` `newEventId`, and `notify` (`all`, `changed`, `none`) with `message` where the table in 09, section 3.3 allows them; on SOGo it does not. A change of start time or recurrence that would orphan changed or deleted occurrences answers `exceptions-affected`; the client sends it again with `exceptions`. `shift` is allowed only when nothing but the time of day changed.

**Reminder.** `{ "minutesBefore": 15 }` counts back from the start; for `date` events from midnight of the first day in the display zone, so 900 is "the day before at 09:00" and -540 is "on the day at 09:00". In answers a reminder also has `reminderKey`, `action` (`display`, `email`) and, for alarms at a fixed time, `at`. An entry that is sent back with its `reminderKey` stays untouched, which keeps alarms cowlook cannot create.

**Recurrence.** `interval` is 1 to 999. The start must be the first occurrence of the pattern (`validation-failed`). `range.type` is `never`, `until` with `date` (inclusive, in the zone of the event) or `count` with `count` (1 to 999). In answers a rule that fits no pattern has `summary` and `isEditable: false` instead of `pattern`; leaving `recurrence` out of `set` keeps it.

| `pattern.type` | Further members | Example of `recurrence` | Stored rule |
|---|---|---|---|
| `daily` | | `{"pattern":{"type":"daily","interval":2},"range":{"type":"count","count":10}}` | `FREQ=DAILY;INTERVAL=2;COUNT=10` |
| `weekly` | `daysOfWeek`, `firstDayOfWeek` | `{"pattern":{"type":"weekly","interval":2,"daysOfWeek":["monday","wednesday"],"firstDayOfWeek":"monday"},"range":{"type":"until","date":"2027-06-30"}}` | `FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE;WKST=MO;UNTIL=20270630T215959Z` |
| `monthlyOnDay` | `dayOfMonth` (1 to 31; months without that day are skipped) | `{"pattern":{"type":"monthlyOnDay","interval":1,"dayOfMonth":15},"range":{"type":"never"}}` | `FREQ=MONTHLY;BYMONTHDAY=15` |
| `monthlyOnWeekday` | `position` (`first` to `fourth`, `last`), `dayOfWeek` | `{"pattern":{"type":"monthlyOnWeekday","interval":1,"position":"last","dayOfWeek":"friday"},"range":{"type":"never"}}` | `FREQ=MONTHLY;BYDAY=FR;BYSETPOS=-1` |
| `yearlyOnDate` | `month`, `dayOfMonth` | `{"pattern":{"type":"yearlyOnDate","interval":1,"month":12,"dayOfMonth":26},"range":{"type":"never"}}` | `FREQ=YEARLY;BYMONTH=12;BYMONTHDAY=26` |
| `yearlyOnWeekday` | `month`, `position`, `dayOfWeek` | `{"pattern":{"type":"yearlyOnWeekday","interval":1,"month":11,"position":"fourth","dayOfWeek":"thursday"},"range":{"type":"never"}}` | `FREQ=YEARLY;BYMONTH=11;BYDAY=TH;BYSETPOS=4` |

Creating a weekly meeting, `PUT events/{eventId}` with `If-None-Match: *`:

```json
{
  "calendarId": "01a2b40c-8c3c-72e5-8378-9dc2e7fd2246",
  "event": {
    "title": "Team meeting", "location": "Room 2",
    "start": { "kind": "zoned", "local": "2026-12-28T10:00:00", "zone": "Europe/Berlin" },
    "end": { "kind": "zoned", "local": "2026-12-28T11:00:00", "zone": "Europe/Berlin" },
    "showAs": "busy", "classification": "normal",
    "reminders": [ { "minutesBefore": 15 } ],
    "attendees": [ { "address": "ben@example.org", "name": "Ben Carter", "role": "required" } ],
    "recurrence": {
      "pattern": { "type": "weekly", "interval": 2, "daysOfWeek": ["monday", "wednesday"], "firstDayOfWeek": "monday" },
      "range": { "type": "until", "date": "2027-06-30" }
    }
  },
  "returnWindow": { "start": "2026-12-27T23:00:00Z", "end": "2027-01-03T23:00:00Z", "zone": "Europe/Berlin" }
}
```

Changing the title and removing the location of the whole series, `PATCH events/{eventId}` with `If-Match`:

```json
{ "set": { "title": "Planning" }, "clear": ["location"] }
```

### 5.16 Reminders

**Today** `GET reminders?zone=&hours=` lists events and tasks together, with `kind` and `itemId`, and says in `until` how far it looked. `snooze` takes `minutes`, `dismiss` the ids.

| Method | Path | Purpose | Class | Delivery |
|---|---|---|---|---|
| GET | `reminders` | Reminders that are due or become due before `?until=` (default 24 hours ahead), of all calendars. | read | R1.2 |
| POST | `reminders/actions/snooze` | `reminderIds` with `minutes` or `until`. | write | R1.2 |
| POST | `reminders/actions/dismiss` | `reminderIds`, or `all` with `dueBefore`. | write | R1.2 |

A reminder has `reminderId`, `eventId`, `occurrenceKey`, `calendarId`, `accountId`, `title`, `location`, `start`, `onlineMeetingUrl`, `dueAt`, `snoozedUntil` and `state` (`pending`, `due`, `snoozed`). The server expands recurrences and computes due times. The client sets a timer for the next `dueAt` and reads the list again when the `reminder` token changes or the tab wakes up.

### 5.17 Contacts and recipient suggestions

| Method | Path | Purpose | Class | Delivery |
|---|---|---|---|---|
| GET | `recipients/suggestions` | Ranked suggestions from the index of sent recipients and the user's address books (D-26): `?q=`, `?limit=`, `?accountId=`. Answered from the store; `directorySearch` says whether a directory search is worth a second call. | read | R1.0 |
| GET | `recipients/directory` | Search in the directory of the back end; may contact it. | read | after R1 |
| POST | `recipients/actions/resolve` | Parses typed or pasted text into addresses, checks their syntax, matches contacts and expands lists into members. | read | after R1 |
| DELETE | `recipients/suggestions/{suggestionId}` | Forgets one harvested recipient. | write | R1.0 |
| GET | `contacts/{contactId}` | One contact, for the contact card. | read | after R1 |
| GET | `address-books` | Address books of all accounts. | read | R2 |
| POST | `contacts/query` | Window query over contacts (3.7). | read | R2 |
| PUT, DELETE | `contacts/{contactId}` | Creates (client-minted id, `If-None-Match: *`), replaces or deletes (`If-Match`). | write | R2 |

**Today** suggestions are `GET people?q=` with up to eight names and addresses: contacts first, then people somebody has written to, then senders of received mail.
`DELETE people/{address}` forgets one. Up to three distribution lists that fit stand beside them in `groups`, each with the names and addresses of its members, because a list has no address of its own.

Contacts are complete for one person: `POST contacts/query` answers a window with `letters`, the position of every initial; `addresses` limits it to contacts with one of these addresses, and `order` (`lastName`, `firstName`) says which name counts. `GET contact-duplicates` has groups of contacts that are probably the same person. `POST contacts/{contactId}/actions/merge` with `contactIds` (20 at most) adds what the others have to the one and deletes them; it can be repeated. `POST contacts`, `PATCH` and `DELETE` write to the address book; lists
of addresses, numbers, postal addresses and `webAddresses` are sent as a whole. A new web address is `http` or `https`; one another program has stored can be sent back as it came. `GET address-books` names the books with `kind` (`personal`, `shared`, `collected`, `directory`), `canWrite`, `isDefault`, the
`owner` of a shared one, and what can be done with the book itself: `canRename`, `canDelete`, `canShare`, `canLeave`. `POST` creates one, `PATCH` with `name` renames it and with `isDefault: true` makes it the place for new contacts, `DELETE` deletes it with everybody in it, or takes
a shared one out of the list. The own book, the one for new contacts and the directory cannot be deleted. `GET contacts/{contactId}/photo` is the picture; `photo` (JPEG or PNG, 64 KiB at most) sets it and `removePhoto` removes it. `GET contact-photos` lists the addresses whose owner has one, for the first 2,000 contacts with a picture. A distribution list is a contact
of the kind `list` with `displayName`, `notes` and `members` (`name`, `address`; 200 at most) and nothing else; in a change `members` is the whole list. Members the address book does not have are added to it. `POST contacts/{contactId}/actions/move-contact` (`addressBookId`, `newId`) puts a contact into another address book, also one of another account; it gets the new id (09, 9.4a).

`POST address-books/{addressBookId}/actions/import-contacts?start=` takes a `.vcf` file, or a `.csv` file of Outlook, Gmail or Thunderbird, as its body and answers like the import of a calendar (`total`, `created`, `existing`, `failed`, `next`). A file without contacts gives 422 `no-contacts`.

Sharing follows the one of calendars: `address-books/{addressBookId}/access` lists who may do what. `PUT` gives one person (`person`, or `everybody`) exactly the rights `canRead`, `canEdit`, `canCreate` and `canDelete`,
`DELETE ?person=` removes the entry, and all three answer with the whole list. `GET shared-address-books?accountId=&owner=` lists what a colleague lets this person see, `POST` with `accountId`, `owner` and `key` adds one.
The path says `access` and not `sharing`, because the names of operations come from the last part of a path and calendars have `sharing`.

A suggestion has `id`, `name`, `address`, `kinds` (`contact`, `directory`, `sentTo`, `correspondent`, `list`), `isList`, `contactId` and `isRemovable`.

### 5.18 Event stream and state vector

| Method | Path | Purpose | Class | Delivery |
|---|---|---|---|---|
| GET | `stream` | The event stream (6.2). | stream | R1.0 |
| GET | `states` | The current state vector (6.3), for polling and for a tab that wakes up. | read | R1.0 |
| POST | `sync` | Changed objects since the client's state tokens (6.5). | read | after R1, if needed |

### 5.19 Endpoints outside the API root

These paths are relative to the application base path and not versioned. Flows: 03, sections 4 to 7; 13, section 4.

| Method | Path | Purpose | Delivery |
|---|---|---|---|
| GET | `/login` | The start page: "Sign in" and "This is a shared computer" (D-104); `?returnPath=` (local paths only). The client reaches it by full-page navigation. | R1.0 |
| POST | `/auth/login` | Form post of the sign-in form. Until R2 only in the development environment (D-97). | R2 |
| GET | `/auth/oauth/{backendId}/start` | Starts the sign-in at an external login: mailcow's OAuth2 login (D-10), Microsoft in R3. Query `shared=true` for "this is a shared computer" (D-104), `returnTo` for the path to open afterwards; both are kept with the `state` value. | R1.0, R3 |
| GET | `/auth/oauth/{backendId}/callback` | Return address registered at mailcow. | R1.0 |
| GET | `/auth/graph/callback` | The one return address of all `graph` back ends, for sign-in, linking and re-authentication. | R3 |
| GET | `/signed-out` | Server-rendered page after sign-out or a refused sign-in; `?reason=` is a code of the table below, never text. | R1.0 |
| POST | `/reports/csp` | Sink for policy violation reports; no session needed, 8 KiB at most. | R1.0 |
| POST | `/hooks/graph/{backendId}` | Receiver for Microsoft Graph change notifications, present only when enabled (D-29). | R3 |
| GET | `/openapi/v1.json` | The OpenAPI document; only in the development environment. | R1.0 |
| GET | `/status` | `ok` or `degraded` without a reason, for the operator's monitoring. | R1.0 |
| GET | `/health/live`, `/health/ready` | Probes, on the management socket only (12, 7.2). | R1.0 |

The in-stack bridge has no route of its own: a page request or `GET session` with a verified assertion creates the session. Every other path that is neither API nor static file is answered with the host document (11, 4.4).

**Reason codes** (constants in `SignInReasons`). A sign-in ends either in a session or on `/signed-out` with one of the first group. The second group is the `reason` of `unauthenticated` and of the stream's `session` event.

| Refused sign-in | When |
|---|---|
| `mailbox-inactive` | the mailbox is missing or not active (D-10, gate) |
| `password-change-required` | a password change is forced at mailcow; the page links there (D-10, gate) |
| `second-factor-setup-required` | reserved: a forced enrolment cannot be recognised reliably yet (G2) |
| `access-disabled` | cowlook's app password was switched off in mailcow; it is respected, not replaced (03, 8.2) |
| `no-mailbox` | administrator session, no mailbox behind it |
| `not-allowed` | not on the operator's list `AllowedUsers` (Q27) |
| `cancelled`, `approval-required` | declined, or administrator approval missing, at Microsoft. mailcow's page sends nothing back when the user declines. |
| `state-invalid` | `state` missing, expired, reused or from another browser |
| `wrong-credentials`, `throttled` | form sign-in |
| `temporarily-unavailable`, `configuration-error` | back end or its API unreachable (sign-in fails closed); key or secret refused |

| End of a session | When |
|---|---|
| `signed-out`, `idle`, `absolute`, `operator`, `session-limit` | by the user, by time limit, by the operator, displaced by newer sessions |
| `upstream-ended`, `identity-changed` | in-stack: the mailcow session ended or belongs to another mailbox |
| `mailbox-unavailable`, `credential-rejected` | the broker ended the grant: mailbox inactive, gone or recreated; password changed, app password removed or switched off (D-103; `../plan/00-r1-core.md`, 3.5) |

### 5.20 Deliberately not in the version 1 contract

A focused inbox (search folders, quick steps and conditional formatting are settings, `ui-02` 4.4 and 8.15, `ui-04` 12.8); folder sharing; signing and encryption; importing message files; saved calendar views; notifications to a closed browser; writes to mailcow's own settings; any administration endpoint; reading the audit log; token-based access for third-party clients; a JMAP façade.

### 5.21 Tasks (WP-405, WP-412)

A task list is a calendar with `holdsTasks`; it is created, renamed, coloured and deleted through 5.14. The page is described in `../specs/ui-06-tasks-and-people.md`.

| Method | Path | Purpose |
|---|---|---|
| GET | `task-lists?today=` | The lists, and the number of open tasks in each list and view |
| POST | `tasks/query` | A window of rows: `today`, `view` (`all`, `myDay`, `important`, `planned`, `assigned`), `calendarIds`, `status` (`open`, `completed`, `any`), `text`, `sortBy` (`order`, `due`, `importance`, `title`, `created`, `myDay`), `descending`, `position`, `limit` (at most 500) |
| GET | `tasks/{taskId}` | `summary`, `notes`, `steps`, `reminders`, `recurrence`, `percentComplete` |
| POST | `tasks` | Creates one: `id` (version 7), `calendarId`, `task` |
| PATCH | `tasks/{taskId}` | The changed members, and `clear` for `start`, `due`, `recurrence`, `myDay`, `sortOrder`. `If-Match` optional |
| POST | `tasks/{taskId}/actions/complete`, `reopen` | With `occurrenceKey` for one occurrence of a repeating task; without it the whole series ends |
| POST | `tasks/actions/arrange` | The order by hand of up to 500 tasks: `tasks` with `taskId` and `sortOrder`. All of them or none; tasks that are gone are passed over, `not-found` if all are |
| POST | `tasks/{taskId}/actions/move-task` | Into another list (`calendarId`); into one of another account with `newId` and `zone` (09, 9.4a) |
| DELETE | `tasks/{taskId}` | The whole series |

- A repeating task is one row with the next open occurrence. Completed ones are rows of their own. Completing the same occurrence twice does nothing.
- `myDay` is a day; a task is in "My Day" as long as that day is today. `sortOrder` is a number between those of the neighbours. Both are known only to cowlook.
- `due` of kind `date` is the day itself and not exclusive.
- A change of start, due or pattern of a repeating task gives up its completed occurrences.

## 6. Event stream and state vector

**R1 rule (D-107).** The stream says *what* changed: type, account and, where it applies, folder or calendar. The client then asks its open queries again. After a reconnect it compares one state vector and does the same. No answer carries deltas, tombstones or resets.

The names in this section are authoritative: stream events `state` and `change`, call `GET states`.

### 6.1 State types

There is one token per type and scope (3.8). "Containers" says whether a `change` event names them.

| Scope | Type | Delivery | Containers | The client asks again |
|---|---|---|---|---|
| principal | `account` | R1.0 | | `accounts` |
| principal | `settings` | R1.0 | | `settings` |
| principal | `identity`, `signature` | R1.0 | | `identities`, `signatures` |
| principal | `trustedSender` | R1.0 | | `trusted-senders`, when its page is open |
| principal | `suggestion` | R1.0 | | nothing; it drops cached suggestions |
| account | `folder` | R1.0 | | `folders` |
| account | `message` | R1.0 | folders | the visible window of an affected folder or search, and the open conversation |
| account | `draft` | R1.0 | | the open drafts it holds |
| account | `outbox` | R1.0 | | `outbox` |
| account | `senderGrant` | R1.0 | | `sender-grants` |
| account | `rules`, `mailboxSettings` | R1.1 | | the documents of 5.11 and 5.12, when they are open |
| account | `calendar` | R1.2 | | `calendars` |
| account | `event` | R1.2 | calendars | `events/query` for the visible window; other cached windows become stale |
| account | `reminder` | R1.2 | | `reminders` |
| principal, account | `category`, `operation`, `addressBook`, `contact` | after R1 | | |

**Today** the types are `account` and `settings` of the person, and `folder`, `message`, `draft`, `outbox`, `identity` (signatures included), `category`, `rules`, `mailboxSettings`,
`calendar`, `event`, `task` (both with the calendars they concern), `reminder`, `addressBook` and `contact` (with address books) of the account. A change of allowed senders or suggestions is
not announced.

Identities and signatures carry `accountId` but count under the principal (D-58). Clients ignore types they do not know. Threads have no type.

### 6.2 `GET stream`

The answer is `text/event-stream` with `Cache-Control: no-store`, `X-Accel-Buffering: no` and no content encoding. Reading it with `HttpClient` response streaming behind a proxy is unverified (G12).

| Event | Data (one JSON object on one line) | Meaning |
|---|---|---|
| `state` | the state vector of 6.3 | Sent once, as the first event of every connection. |
| `change` | `accountId` (absent for principal types), `type`, `state` (the new token), `containerIds`, `newMailIds` | Something of this type changed. Without `containerIds` any container may be affected. |
| `ping` | `time` | Heartbeat every 20 seconds (D-79, `limits.heartbeatSeconds`), whether or not other events were sent. |
| `session` | `status: ended`, `reason` (5.19) | The session ended. The server closes the stream afterwards. |
| `reconnect` | `reason` (`cycle`, `shutdown`) | The client reconnects at once, without back-off. |

**Today** `ping` is empty and `reconnect` does not exist: when the server stops, the stream ends and the client connects again.

`newMailIds` occurs only with type `message`. It names messages stored since the last event that count as new mail: unread, in the inbox, received within the last ten minutes, at most 20. The writer marks them when it inserts the row, so moved and back-filled messages never appear. New-mail notifications use only this list; mail that arrived while the stream was down raises none.

Server rules:

1. Events are published after the commit. Changes of one scope and type within 100 to 200 milliseconds become one event with the newest token and all containers; above 20 containers `containerIds` is left out. Memory per connection is therefore bounded.
2. Back-fill moves no token and is not published. Its progress is part of the account.
3. The stream ends within seconds after the session ended or was revoked.
4. An open stream keeps the accounts of the principal active (D-16).
5. Events carry no `id`, `Last-Event-ID` is ignored, and no event contains message content.

### 6.3 `GET states`

The answer has the same form as the `state` event and as `states` in the bootstrap:

```json
{
  "principal": { "account": "1.91", "settings": "1.88", "identity": "1.118", "signature": "1.40" },
  "accounts": { "01a219af-6d3e-71c2-8f42-55687b7e91a4": { "folder": "3.18422", "message": "3.18422", "outbox": "3.18390" } }
}
```

All types of one account are read in one snapshot. The call reads the store only and contacts no back end.

### 6.4 Client rules

1. Open the stream after the bootstrap. Compare the first `state` event with the vector held; every token that differs is treated like a `change` without `containerIds`.
2. On `change`, keep the new token and ask the open queries of the last column of 6.1 again. Triggers within 150 milliseconds are combined, and at most one request per query is in flight; a trigger during a request repeats it once.
3. The client's own writes come back as `change` events too. That costs one more query and needs no special case.
4. When nothing arrived for twice the heartbeat interval, the stream is dead and is aborted. After a close or an error the client reconnects with growing delays and jitter (11, 5.6). There is no replay: the first `state` event makes a reconnect the same code path as a start.
5. **No second transport (D-80).** If the stream cannot be kept open, or no event arrives within ten seconds of the response headers, the visible tab calls `GET states` every 30 seconds, applies rule 1 and keeps trying to open the stream.
6. An object that answers `not-found` is dropped. This also covers a cache that was purged and built anew: its tokens differ, and the new windows bring the new ids.

### 6.5 Full design (after R1, if needed)

If measurements show that asking again is too expensive, `POST sync` returns changed objects instead. It is an addition; tokens and events stay as they are.

1. The request carries the vector and `maxChanges`. The answer lists, per type whose token differs, `oldState`, `newState`, `created`, `updated`, `destroyed` and `hasMore`.
2. A page ends at an intermediate token. This token also carries the token the client started from. An object is `created` when it is newer than the start; a deletion is reported when the object existed at the position of the page. Using one value for both would either report new objects as updated or lose deletions (checked on PostgreSQL 18.7).
3. The answer is `reset: true` without objects when the token is unknown, belongs to a purged cache or is older than the oldest tombstone.
4. Destroying a container destroys its content without entries of its own. Applying a change twice is harmless.

## 7. Examples

One principal with one mailcow account, attached side-by-side, base path `/`. The headers common to all calls (`Cookie`, `Cowlook-Client`, `Cowlook-Principal`) are shown once. Comments mark omissions. The examples are test fixtures (9.3).

### 7.1 Bootstrap

```http
GET /api/v1/bootstrap HTTP/1.1
Cookie: (session cookie)
Cowlook-Client: 1.0.0+5f3a9c2
```

```jsonc
{
  "session": {
    "id": "01a219ad-db1b-71b2-8d3f-51637577899b",
    "principal": { "id": "01a219ac-48f8-71a2-8b3c-4d5e6f708192", "name": "anna@example.com", "displayName": "Anna Example" },
    "authenticator": "mailcowOAuth", "createdAt": "2026-12-26T21:04:02Z", "expiresAt": "2027-01-25T21:04:02Z",
    "revalidateSeconds": 300,
    "server": { "build": "1.0.0+5f3a9c2", "time": "2026-12-26T21:04:11Z" },
    "features": { "quoteEditing": true, "remoteContent": true, "senderAllowList": true /* … */ },
    "limits": { "maxUploadBytes": 134217728, "maxWindow": 200, "maxWindowIds": 1000, "heartbeatSeconds": 20, "maxUndoSeconds": 30 /* … */ },
    "ui": { "productName": "cowlook", "cultures": ["en", "de"] }
  },
  "accounts": [ {
    "id": "01a219af-6d3e-71c2-8f42-55687b7e91a4", "backendId": "mailcow", "backendType": "mailcow",
    "address": "anna@example.com", "displayName": "Anna Example", "isPrimary": true, "origin": "signIn",
    "connection": { "state": "active", "since": "2026-12-26T21:04:03Z" },
    "sync": { "state": "backfilling", "done": 6200, "total": 48112, "completeDownTo": "2026-09-14T00:00:00Z" },
    "quota": { "usedBytes": 3865470566, "limitBytes": 10737418240 },
    "mailFlow": { "autoReply": "off", "redirectTargets": [], "rulesState": "managed" },
    "links": { "settings": "https://mail.example.com/user" /* … */ },
    "capabilities": {
      "mail": { "pin": "server", "categories": "none", "bodySearch": "indexed" /* … */ },
      "send": { "freeFormFrom": true, "wildcardIdentities": true, "undoSend": true, "sendLater": false, "maxMessageBytes": 104857600 /* … */ },
      "calendar": { "supported": true, "scheduling": { "organizerMail": "server", "replies": "server" } /* … */ }
      // rules, autoReply, forwarding, senderLists: 08, 3.5
    }
  } ],
  "folders": [ {
    "id": "01a219b0-ff61-71d3-8145-596d818599ad", "accountId": "01a219af-6d3e-71c2-8f42-55687b7e91a4",
    "name": "Inbox", "role": "inbox", "namespace": "personal", "isSubscribed": true, "isSelectable": true,
    "counts": { "total": 48112, "unread": 17 },
    "rights": ["insert", "deleteMessages", "setSeen", "setFlags", "setKeywords", "createChild"],
    "sync": { "state": "backfilling", "completeDownTo": "2026-09-14T00:00:00Z" }
  } /* … */ ],
  "identities": [ {
    "id": "01a219bd-9079-7254-815d-7995b1bdd9f5", "accountId": "01a219af-6d3e-71c2-8f42-55687b7e91a4",
    "pattern": "*@example.com", "isWildcard": true, "displayName": "Example Ltd", "isDefault": false,
    "origin": "user", "coverage": "covered", "capability": "confirmed", "evidence": "probe", "etag": "\"1.118\""
  } /* … */ ],
  // senderGrants, signatures, calendars, outbox
  "settings": {
    "schemaVersion": 1, "etag": "\"1.88\"", "explicitKeys": ["appearance.theme"],
    "values": { "appearance": { "theme": "dark" }, "mail": { "readingPane": { "position": "right" } } /* … */ }
  },
  "states": {
    "principal": { "account": "1.91", "settings": "1.88", "identity": "1.118", "signature": "1.40" /* … */ },
    "accounts": { "01a219af-6d3e-71c2-8f42-55687b7e91a4": { "folder": "3.18400", "message": "3.18400", "outbox": "3.18390" /* … */ } }
  },
  "firstWindow": { "request": { /* as in 7.2 */ }, "response": { /* as in 7.2 */ } }
}
```

### 7.2 Message window

The list scrolled; the client asks for 100 rows around the first visible row.

```http
POST /api/v1/messages/query HTTP/1.1
Content-Type: application/json
```

```json
{
  "scope": { "folderIds": ["01a219b0-ff61-71d3-8145-596d818599ad"] },
  "sort": { "by": "receivedAt", "descending": true, "pinnedFirst": true },
  "collapseThreads": true,
  "groupBy": "date", "zone": "Europe/Berlin", "firstDayOfWeek": "monday",
  "anchorId": "01a2b411-2025-72b4-8d6f-91b3d5e80a2b", "anchorOffset": -1,
  "limit": 100, "view": "summary",
  "ifQueryState": "hK2mV0yq3Zr1c8PbQe7T9g"
}
```

```jsonc
{
  "queryState": "Wm4xR8dLpS6nYt0aJf2UvA",
  "total": 1288, "position": 0, "anchorFound": true,
  "ids": [ "01a2b412-a6c8-72a4-8b6c-8daecfe10222", "01a2b411-2025-72b4-8d6f-91b3d5e80a2b" /* … */ ],
  "items": [ {
    "rowId": "01a2b412-a6c8-72a4-8b6c-8daecfe10222",
    "message": {
      "id": "01a2b417-3ab1-7274-8563-819fbdcbea07", "accountId": "01a219af-6d3e-71c2-8f42-55687b7e91a4",
      "folderId": "01a219b0-ff61-71d3-8145-596d818599ad", "threadId": "01a2b412-a6c8-72a4-8b6c-8daecfe10222",
      "kind": "mail", "subject": "Quarterly numbers",
      "from": { "name": "Ben Carter", "address": "ben@example.org" },
      "to": [ { "name": "Anna Example", "address": "anna@example.com" } ], "toCount": 1,
      "receivedAt": "2026-12-26T20:58:03Z", "size": 48211,
      "preview": "Hi Anna, attached are the figures for the fourth quarter.",
      "isUnread": true, "isFlagged": false, "isPinned": false, "isAnswered": false, "isForwarded": false, "isDraft": false,
      "importance": "normal", "hasAttachments": true, "hasInvitation": false
    },
    "thread": { "messageCount": 2, "unreadCount": 1, "senders": ["Ben Carter"], "hasAttachments": true, "latestAt": "2026-12-26T20:58:03Z" /* … */ }
  } /* … */ ],
  "groups": [
    { "key": "today", "position": 0, "count": 8 },
    { "key": "yesterday", "position": 8, "count": 12 },
    { "key": "thisWeek", "position": 20, "count": 41 },
    { "key": "month:2026-11", "position": 61, "count": 402 },
    { "key": "month:2026-10", "position": 463, "count": 825 }
  ],
  "coverage": {
    "isComplete": false, "completeDownTo": "2026-09-14T00:00:00Z",
    "accounts": [ { "accountId": "01a219af-6d3e-71c2-8f42-55687b7e91a4", "connectionState": "active", "syncState": "backfilling", "completeDownTo": "2026-09-14T00:00:00Z" } ]
  }
}
```

The `queryState` differs from the one the client sent: a message arrived. The client discards its position map and uses this answer as the new base.

### 7.3 A change arrives

```text
event: change
data: {"accountId":"01a219af-6d3e-71c2-8f42-55687b7e91a4","type":"message","state":"3.18422","containerIds":["01a219b0-ff61-71d3-8145-596d818599ad"],"newMailIds":["01a2b417-3ab1-7274-8563-819fbdcbea07"]}

event: change
data: {"accountId":"01a219af-6d3e-71c2-8f42-55687b7e91a4","type":"folder","state":"3.18422"}
```

The Inbox is open, so the client sends the query of 7.2 again around its first visible row and reads `folders` for the counts. For the new-mail notification it reads the named message with `messages/get`. A change in a folder that is not shown costs no message query.

### 7.4 Send

The draft is sent from the wildcard identity as `sales@example.com`, with an undo window of ten seconds. This is the target; what exists is in 5.9.

```http
POST /api/v1/outbox HTTP/1.1
Content-Type: application/json
Cowlook-Operation-Id: 01a2b40e-12df-72d5-8175-99bde1f61a3d
```

```json
{ "draftId": "01a2b40f-9982-72c4-8f72-95b8dbef1234", "draftEtag": "\"7\"", "undoSeconds": 10 }
```

```http
HTTP/1.1 202 Accepted
Location: /api/v1/outbox/01a2b40e-12df-72d5-8175-99bde1f61a3d
```

```json
{
  "item": {
    "id": "01a2b40e-12df-72d5-8175-99bde1f61a3d", "type": "send", "purpose": "mail",
    "accountId": "01a219af-6d3e-71c2-8f42-55687b7e91a4",
    "state": "scheduled", "waitReason": "undoWindow", "notBefore": "2026-12-26T21:10:10Z", "isCancellable": true,
    "createdAt": "2026-12-26T21:10:00Z", "attempts": 0,
    "draftId": "01a2b40f-9982-72c4-8f72-95b8dbef1234", "identityId": "01a219bd-9079-7254-815d-7995b1bdd9f5",
    "from": { "name": "Example Sales", "address": "sales@example.com" },
    "subject": "Your offer", "recipientCount": 2, "sentCopy": "pending"
  }
}
```

If the mail server refuses the sender, the client learns from the `outbox` event and reads the item with `state: failed`, `isCancellable: false` and this `problem`:

```json
{
  "type": "urn:cowlook:problem:sender-denied", "code": "sender-denied", "status": 403, "retryable": false,
  "title": "The mail server refused the sender address.",
  "address": "sales@example.com",
  "providerDiagnostic": "553 5.7.1 <sales@example.com>: Sender address rejected: not owned by user anna@example.com"
}
```

### 7.5 Event window

The week from Monday 28 December 2026 in the display zone Europe/Berlin: `POST /api/v1/events/query` with

```json
{ "start": "2026-12-27T23:00:00Z", "end": "2027-01-03T23:00:00Z", "zone": "Europe/Berlin", "includeDeclined": false }
```

```jsonc
{
  "occurrences": [
    {
      "eventId": "01a2b409-7ef6-7305-877e-a5ccf40b3258", "occurrenceKey": "20261229T090000Z",
      "calendarId": "01a2b40c-8c3c-72e5-8378-9dc2e7fd2246", "accountId": "01a219af-6d3e-71c2-8f42-55687b7e91a4",
      "kind": "occurrence", "title": "Team meeting", "location": "Room 2",
      "start": { "kind": "zoned", "local": "2026-12-29T10:00:00", "zone": "Europe/Berlin", "utc": "2026-12-29T09:00:00Z" },
      "end": { "kind": "zoned", "local": "2026-12-29T11:00:00", "zone": "Europe/Berlin", "utc": "2026-12-29T10:00:00Z" },
      "isAllDay": false, "showAs": "busy", "classification": "normal", "status": "confirmed",
      "isRecurring": true, "isOrganizer": true, "myResponse": "accepted", "hasAttendees": true, "hasReminder": true,
      "categories": [], "canEdit": true, "canRespond": false, "etag": "\"3.18011\""
    },
    {
      "eventId": "01a2b407-f853-7315-8981-a9d1fa123a61", "calendarId": "01a2b40b-0599-72f5-857b-a1c7ee042a4f",
      "accountId": "01a219af-6d3e-71c2-8f42-55687b7e91a4", "kind": "single", "title": "Company holiday",
      "start": { "kind": "date", "date": "2026-12-31" }, "end": { "kind": "date", "date": "2027-01-02" },
      "isAllDay": true, "showAs": "free", "canEdit": false, "etag": "\"3.17480\"" /* … */
    }
  ],
  "calendars": [ { "calendarId": "01a2b40c-8c3c-72e5-8378-9dc2e7fd2246", "syncState": "current", "isComplete": true } /* … */ ],
  "isTruncated": false
}
```

Moving only the meeting of 29 December by one hour:

```http
PATCH /api/v1/events/01a2b409-7ef6-7305-877e-a5ccf40b3258/occurrences/20261229T090000Z HTTP/1.1
Content-Type: application/json
If-Match: "3.18011"
```

```json
{
  "set": {
    "start": { "kind": "zoned", "local": "2026-12-29T11:00:00", "zone": "Europe/Berlin" },
    "end": { "kind": "zoned", "local": "2026-12-29T12:00:00", "zone": "Europe/Berlin" }
  }
}
```

The occurrence keeps its key `20261229T090000Z`, because the key is the original start. The calendar is in mode `server`, so the request carries no `notify`.

### 7.6 Rule save

The user disabled the second rule. The client sends the whole set. **Today** without `kind` and `op`, and the answer is the rule set without
the wrapper and without `current` (5.11).

```http
PUT /api/v1/accounts/01a219af-6d3e-71c2-8f42-55687b7e91a4/rules HTTP/1.1
Content-Type: application/json
If-Match: "3.9000"
```

```json
{
  "items": [
    {
      "kind": "rule", "id": "01a2b404-eb0d-7335-8d87-b1dc06204a73",
      "name": "Newsletters", "enabled": true, "stopProcessing": true, "match": "all",
      "conditions": [
        { "type": "from", "addresses": ["news@example.org"] },
        { "type": "subject", "op": "contains", "values": ["[list]", "digest"] }
      ],
      "exceptions": [ { "type": "hasAttachment" } ],
      "actions": [ { "type": "markAsRead" }, { "type": "moveToFolder", "folderId": "01a219ba-6c33-7233-8d57-718ba5afc9e3" } ]
    },
    {
      "kind": "rule", "id": "01a2b403-646a-7345-8f8a-b5e10c27527c",
      "name": "Invoices to accounting", "enabled": false, "stopProcessing": false, "match": "all",
      "conditions": [ { "type": "subject", "op": "contains", "values": ["invoice"] } ],
      "exceptions": [],
      "actions": [ { "type": "redirectTo", "recipients": ["accounting@example.com"] } ]
    }
  ],
  "includePrevious": true
}
```

```jsonc
{
  "ruleSet": {
    "accountId": "01a219af-6d3e-71c2-8f42-55687b7e91a4", "etag": "\"3.18440\"", "scriptRevision": "sha256:77aa02…",
    "backend": { "kind": "sieve", "state": "managed", "scriptName": "cowlook", "activeScriptName": "cowlook" },
    "isStale": false,
    "items": [ /* the two rules as stored, each rule with its "state" (08, 3.1) */ ],
    "previousScript": { "name": "sogo", "isIncluded": true, "isMissing": false }, "hasPreviousVersion": true,
    "redirectTargets": [], "warnings": []
  }
}
```

If another program changed the script meanwhile, nothing is written and the answer is 412:

```jsonc
{
  "type": "urn:cowlook:problem:state-mismatch", "code": "state-mismatch", "status": 412, "retryable": false,
  "title": "The resource was changed since it was loaded.",
  "detail": "The active Sieve script was changed outside cowlook. The rule set was read again.",
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01",
  "accountId": "01a219af-6d3e-71c2-8f42-55687b7e91a4",
  "currentEtag": "\"3.18437\"", "externalEdit": true, "current": { /* the fresh rule set */ }
}
```

The client shows the user's unsaved change against `current`.

## 8. Contracts assembly and OpenAPI document

### 8.1 Organisation of `Cowlook.Contracts`

Dependencies: D-54, D-63.

| Part | Content |
|---|---|
| `Routes` | one constant per route template of section 5 and one builder method per template with parameters |
| `ApiHeaders`, `ProblemCodes`, `SignInReasons`, `StateTypes` | header names, codes (3.10, 5.19) and state type names (6.1) as constants |
| `Common` | `Problem`, `StateVector`, `EmailAddress`, `Coverage`, `EventTime`, `PatchRequest<T>`, `Rendition` |
| `Session`, `Accounts` | session, bootstrap, features, limits, account, connection, sync, capability records |
| `Mail`, `Compose` | folders, messages, threads, batch, blobs, categories; drafts, seed, outbox, operations, identities, sender grants and checks, remembered senders, signatures |
| `Rules`, `Settings` | rule set, conditions, actions, import preview, automatic replies, forwarding, sender lists, additional addresses; the settings document |
| `Calendar`, `Contacts` | calendars, occurrences, events, invitations, reminders, free/busy; suggestions, address books, contacts |
| `Events` | the five stream event records |
| `CowlookJsonContext` | the one `JsonSerializerContext`, split into partial files per area |

Request bodies end in `Request`, response envelopes in `Response`, projections in `Summary` or `Detail`, resources with one projection in `Dto` (which keeps them apart from the domain types of `Cowlook.Core`). The types are records without behaviour; collections are `IReadOnlyList<T>`; null means absent. Request types carry the validation attributes of the built-in validation (D-38).

```csharp
namespace Cowlook.Contracts;

public static class Routes   // one constant per template in section 5
{
    public const string MessageById = "messages/{messageId:guid}";
    public static string Message(Guid messageId) => $"messages/{messageId:D}";
}

public sealed record StateVector(
    IReadOnlyDictionary<string, string> Principal,
    IReadOnlyDictionary<Guid, IReadOnlyDictionary<string, string>> Accounts);

public sealed record ChangeEvent(
    Guid? AccountId, string Type, string State,
    IReadOnlyList<Guid>? ContainerIds, IReadOnlyList<Guid>? NewMailIds);
```

The state vector is a dictionary keyed by type name, so a new type is an additive change.

### 8.2 JSON conventions

| Topic | Rule |
|---|---|
| Serialiser | `System.Text.Json` with the source-generated `CowlookJsonContext` on both sides; no reflection-based serialisation (trimming, D-31) |
| Names | camelCase properties; enumeration values as camelCase strings; codes in kebab-case (3.10). American spelling (`color`, `organizer`). |
| Null | null properties are not written; absent and null mean the same. Clearing a property is explicit (`clear` in a `PATCH`, null in a merge patch). |
| Unknown members | ignored in answers by the client; rejected in requests by the server, which catches client errors in tests |
| Vocabularies | closed sets are C# enums; sets expected to grow (codes, state types, operation types and stages, folder roles, rights, capability names, group keys, warnings) are strings with constants |
| Polymorphism | avoided; where a list holds variants (rule conditions and actions, rule-set items, batch actions, attachment sources) the first property is the discriminator `type` or `kind`, declared with `JsonPolymorphic` and `JsonDerivedType` |
| Numbers | integers only; sizes in bytes |
| Addresses | `{ "name": ..., "address": ... }`; in rules, sender lists and forwarding plain strings. The server normalises them. |
| Maps | objects keyed by id only in the state vector; everything else is a list of objects |
| Booleans | prefixed `is`, `has`, `can` or a verb. The documents of 5.11 and 5.12 keep the names of 08 (`enabled`, `stopProcessing`). |

### 8.3 Producing the OpenAPI document

1. Endpoints are controllers derived from `ApiControllerBase`, which applies the request filter and the error mapping (D-126). Rate limiting is added to the same base class. Each endpoint is named after its HTTP method and its `Routes` constant, for example `patchSettings`, because one path can have several methods (*Proposed*). It has a tag for its area, typed results and its problem codes: `[Problems(...)]` names those beyond the ones every endpoint has, and the tests refuse an answer that is not declared. Id parameters are recognised by the format `uuid`, so they need no metadata of their own.
2. The built-in OpenAPI support generates the document. Document transformers add what the generator does not infer: the cookie security scheme, the header parameters, string lengths, the id format and the list of problem codes.
3. The build writes the document as an artefact. Generating it at build time is unverified on .NET 11; the fallback is a test that starts the host in process and reads `/openapi/v1.json`. The document of the production API is kept in the repository as `src/Cowlook.Contracts/openapi.v1.json`, and a test compares the two. The comparison with the last release starts with the first release. No client is generated from it (D-37).

## 9. Compatibility, deprecation and contract testing

### 9.1 Compatibility inside version 1

Client and server ship in one image; the only older client the server meets is a tab that was open during an upgrade.

Allowed without a new major version: a new endpoint; a new optional request property whose default keeps the old behaviour; a new response property; a new problem code on an existing status class; a new event name on the stream; a new state type; a new capability flag; a new value in an open vocabulary (8.2); a changed limit, because limits are published.

Not allowed: removing or renaming anything; changing a type or a meaning; making an optional request property required; changing a default; changing the status of an existing outcome; adding a value to a closed enum that appears in answers.

### 9.2 Breaking changes and deprecation

1. A breaking change gets a new root (`/api/v2`) beside the old one. The old root stays for at least one further minor release.
2. A deprecated endpoint or property is marked `deprecated` in the OpenAPI document, sends `Deprecation` (RFC 9745) and `Sunset` (RFC 8594) headers, and is listed in the release notes with its replacement.
3. A retired root answers every request with 410 `api-version-unsupported`. A client that receives it asks the user to reload.
4. The settings document has its own `schemaVersion`. The server migrates stored documents forward and never sends a version the running client build does not know.

### 9.3 Contract tests

The acceptance criteria of section 10 are automated. Beyond them:

| Test | What it proves |
|---|---|
| OpenAPI snapshot, compatibility check | The generated document equals the committed snapshot; compared with the last release, nothing was removed and no type changed (9.1). |
| Route coverage | Every route constant is mapped by the server, used by a typed client method or a JavaScript module, and listed in section 5; the test enumerates the endpoint data source. |
| JSON round trip | Every public type of the contracts assembly survives a round trip; the examples of section 7 deserialise into the contract types. |
| Typed client against the in-process host | Each client wrapper is called against the test host with fake providers (D-42) and checks status, headers and body. |
| Isolation, repetition, request filter | They enumerate the routes: a new route without a case for foreign ids (404), for a repeated request (3.9 rule 4) or for the filter fails the build. The exempt routes are exactly those of 3.2 rule 5. |
| Window | Property tests: overlapping windows with equal `queryState` agree; group positions and counts add up; anchor requests return the anchor at the requested offset. |

## 10. Acceptance criteria

1. Every endpoint of section 5 appears in the OpenAPI document with the same method and path, and its operation name consists of the method and its route constant.
2. A request to the API root without `Cowlook-Client` is answered with 403 `csrf-rejected`; a state-changing request with `Sec-Fetch-Site: cross-site` likewise. A request whose `Cowlook-Principal` differs from the session gets 409 and changes nothing.
3. An API request without a valid session is answered with 401 and a problem document with a `reason`; no API request is ever answered with a redirect or an HTML page.
4. For every route with an id parameter, the id of another principal gives 404.
5. `POST outbox` repeated with the same operation id sends once and returns the same item; the same id for another draft gives 422. Every other write repeated after a cut connection leaves the state of a single execution; in particular, a repeated delete never removes for good what the first one moved to the trash.
6. For a fixed `queryState`, two message windows agree on every shared position; rows are ordered by sort key and id; `total` is exact; the `groups` cover the whole result without gaps.
7. A message window over folders of two accounts is ordered by the same rule, and an account in state `attentionRequired` does not make the request fail.
8. After any committed change, a connected client receives a `change` event with type, account and container, and the token in `GET states` differs from the one before. This holds for principal types and account types.
9. A client that missed any number of events holds the same data as a fresh one after comparing one state vector. After a purge of the cache no old id is shown.
10. The first event of every stream connection is `state`; a `ping` arrives at least every 20 seconds; the stream closes after the session was revoked within the times of 6.2. With the stream blocked, a change still reaches the client within 30 seconds through `GET states`.
11. When the back end is unreachable a write answers 503 `provider-unreachable` and no row changed. Moving 5,000 messages by query finishes in several requests, and an interruption leaves every message in exactly one folder.
12. `POST outbox` answers 202 with an item in state `scheduled`; `actions/cancel` before `notBefore` makes the draft editable again; an item in state `unknown` is not sent again without `actions/resolve`. A send whose undo window ends after sign-out, or that waits for the mail server, is still sent within 24 hours.
13. A failed send stays in `GET outbox` until its draft is changed, sent again or discarded.
14. A draft whose From address the server refuses can be saved (`senderVerdict: denied`), but `POST outbox` answers 403 `sender-not-granted`. A typed address that no listed grant covers, but the probe accepts, is sent.
15. No endpoint answers sender markup with the media type `text/html`; every content endpoint answers with `nosniff`, the sandbox policy and, outside the preview list, an attachment disposition; the mail frame loads images only from `images/`.
16. `events/query` returns expanded occurrences with correct keys and instants for a window that contains a daylight-saving change.
17. A change to one occurrence leaves the other occurrences of the series unchanged; with `scope=thisAndFollowing` the answer contains two events; a change that would orphan exceptions is refused with their number. Each example of the event write model is stored as the rule beside it and read back as the same pattern.
18. `PUT` of the rule set with a stale `If-Match` answers 412 with the fresh set and no script is uploaded; in state `foreignActive` no call except `take-over` changes the active script, and with `includePrevious` the old script still runs.
19. Every refused sign-in ends on `/signed-out` with one of the codes of 5.19; a mailbox that is inactive or must change its password gets no session.
20. Exceeding a rate limit gives 429 with `Retry-After`; exceeding a published size limit gives 413 or 422.
21. Every public type of `Cowlook.Contracts` is serialised by the source-generated context; the client assemblies contain no reflection-based JSON call.
22. `bootstrap` contacts no back end when the cache of the primary account is primed, and contains no message body.
23. No answer of any endpoint contains a password, an app password, an API key, an access or refresh token.

## 11. Needs that are answered differently than asked

The "Needs from the API" section of each document names the endpoint that serves each need. This table lists only what differs from the wording there.

| Asked for in | Need | Answer here |
|---|---|---|
| 03, 11 | Re-authentication in place | None: a new sign-in, then the probe `GET session` (5.1) |
| 04 | A hint which older range the user is looking at | The window request itself is the hint (3.7 rule 4) |
| 04, 08, 09, 11 | Operation id on every write, stored outcomes, new state tokens in write answers | Only for sending (3.9); the stream announces the rest (6) |
| 09 | The time span of a changed event | The `change` event names the calendar; the client asks its window again |
| 10 | A separate, immutable address for the rendered body | One JSON answer whose remote-content decision can change; the `ETag` saves the transfer (D-59) |
| ui-04 | Calls for single rules, moves and switches | The set is saved as a whole (D-71); the client compares with `current` |
| ui-05 | Zone data and zone names | They are in the client (D-41) |

## 12. Needs from storage

06 provides the counters and tokens (5), windows, date groups and conversations (8.3), container ids that survive a purge (4.4), the outbox (4.8), uploads that cannot be deleted while a draft uses them (4.8), and one ETag source per document of 5.11 and 5.12 (4.11).

## 13. Configuration needs

All keys exist in 12: `Hosting:*` (3.1, 5.7, 5.19), `Send:*` (`limits`, `capabilities.send`), `AllowedUsers` (5.19), `Identities:*` and `SenderGrants:*` (5.3), `Rules:AllowedRedirectDomains` (5.11), `Features:*`, `RemoteContent:*` and `Accounts:UserLinking:Enabled` (`features`), `Ui:*` (`ui`), `Links:*` (account `links`). Window, batch and wait limits, heartbeat and check interval are constants (12, 4.18) and reach the client through `limits` and `revalidateSeconds`.

## 14. Open issues and conflicts

**Proposed here, not in the decision log**: the custom header also on reads, the principal check (3.2 rules 3 and 6), ids as UUID strings (3.4), 504 `not-confirmed` for slow writes (3.9 rule 3), `newMailIds` (6.2), the limits of the event write model (5.15).

**Unverified**

1. Whether images in the sandboxed frame are requested with the session cookie (G12). Fallback in 5.7, item 3.
2. Status codes of a request that the in-stack bridge rejects (G2).
3. SOGo's sharing interface (G4 has answered the rest).
4. Reading the event stream with response streaming in WebAssembly behind a proxy (G12).
5. Cost of asking windows again and of deserialising 1,000 occurrences in interpreted WebAssembly (G13, G10). If too slow, 6.5 applies.
6. Memory and time of a large message body as an ordinary JSON member in interpreted WebAssembly (5.5, 5.8).
