# 00 - R1 core

> cowlook | plan | 2026-12-27 | status: execution started, owner answers recorded

## 1. Purpose and use

This document says **what** is built in the first release (R1), for one mailcow server. The detailed documents say **how**.

| Question | Answer is in |
|---|---|
| Does this function, table, endpoint or setting belong to R1, and to which delivery? | here; this document wins |
| How does the broker work, and what may it do? | section 3; authoritative |
| What tells the browser about changes, which calls need an operation id? | section 6; same rules as 05 §3.9 and §6 |
| Columns, payloads, algorithms, wording, measures | the detailed document named in the row; it wins for the "how" |
| Why is it so? | `../architecture/00-decisions.md`; its section K wins over its other sections |

- **Deliveries.** R1.0 mail, R1.1 rules, R1.2 calendar (D-100). The owner chose R1.1 rules before R1.2 calendar (Q50). Each later delivery only adds tables, endpoints and settings.
- **Must and should.** Every row is a *must* unless it says *should*. A *should* starts when all musts of its delivery work, and never delays the delivery. A *should* of the UI specifications that is not named here is after R1.
- **"After R1"** in a detailed document: do not build it and do not prepare it. Only three seams for later releases are built now: every row and call is keyed by account; capability flags; the three points of D-93 in the provider interfaces.
- **Work packages** (`02-work-packages.md`) create only the tables, endpoints and settings they need.
- **What was built differs in places** from the choices below, without a decision of the owner: `08-autonomous-decisions.md`. The word **today** in a row names the difference. The choice stands until the owner confirms the other one.
- **Notation.** `03 §4.2` is section 4.2 of `../architecture/03-…`; U1 to U5 are `../specs/ui-01` to `ui-05`. *Proposed* marks a choice made here that is not in the decision log. *Gn* names the spike that still has to confirm a behaviour.

## 2. Scope of the three deliveries

### 2.1 R1.0 Mail

| Function | How far in R1.0 | Reference |
|---|---|---|
| Sign-in | Start page with "Sign in" and "This is a shared computer"; then mailcow's login and its confirmation page, with second factor and identity provider as mailcow demands | 03 §4; D-104 |
| Refused sign-in | A page with reason and next step: administrator without mailbox, mailbox inactive, password change pending, not on the allow-list, app password switched off, mailcow unreachable | 03 §4.3, §13 |
| Sessions | 7 days without use, 30 days at most; sign out (ends mailcow's session too, G2); sign out everywhere | 8.1; 03 §3 |
| Background work | The server can keep synchronising when signed out. Browser access ends with its session. | Q12, D-124, §8.2 |
| Folder pane | All folders with counts, standard folders, favourites, shared mailboxes; create, rename, move, delete, empty, mark all read | U2 §7; 04 §8.2, §8.3 |
| Message list | Conversations or single messages, date groups, pinned group; sort by date, from, subject, size; filters unread, flagged, to me, attachments; multiple selection, hover actions, context menu | U2 §8; 05 §3.7 |
| Live updates | New mail and changes by other programs appear without user action; toast, count in the window title | 6.2; U2 §8.13, §10 |
| Message actions | Read, flag, pin, move, delete, archive, junk and not junk, undo; on a selection and on a whole folder | U2 §6, §10.3; 04 §10 |
| Reading pane | Right, bottom, hidden; conversation stack; header details; attachments with image and text preview, download, download all; print; source | U2 §9; 10 §6 |
| Safe HTML | Sanitised on the server, shown in a frame without script | 10 §3 |
| Remote images | Blocked; "show once"; "always from this address"; fetched through the server | 10 §4; D-112 |
| Warnings | Sender failed the mail server's own check, link target differs from its text, reply address differs, external sender | 10 §4.6; U2 §9.5 |
| Invitation mail | Marked in the list by its structure; until R1.2 an ordinary message with an attachment | D-111; 04 §9.1 |
| Dark message bodies | Messages without colours of their own are dark, all others a light card; one switch per message | D-113; 10 §5 |
| Search | Current folder or all folders; cached metadata at once, message text from the mail server as it arrives | 06 §8; 04 §11; U2 §4 |
| Compose | New, reply, reply all, forward; rich and plain text, inline images, attachments, drag and drop, autosave, signature; the quoted original stays unchanged unless edited | U3 §3 to §13; D-34 |
| **From any permitted address** | From row always visible; an address or the part before `@` is typed; the mail server is asked before sending; the name beside the address can be edited; no identity is needed; addresses once used are offered again with their name | U3 §5; 07 §5, §6; D-106 |
| Reply address | The address that received the message is preselected if the mail server accepts it, catch-all addresses included | 07 §7; D-106 |
| Identities, signatures | Fixed and wildcard identities with name, reply address, signature, Sent folder; default identity; signature library | 07 §3.4, §6; U4 §9, §10 |
| Sending | Undo for 5 seconds (0 to 30), Outbox, retries for 24 hours, Sent copy, decision by the user after an unknown outcome | 8.4; 07 §8 |
| Recipient suggestions | From mail sent and answered; *should:* address books and the global address book (at the latest in R1.2) | 09 §13; U3 §6 |
| View settings | Reading pane, three densities, conversations, preview lines, sender or subject first, folder pane, mark as read, after move or delete, sort, filter, pane widths | U4 §5, §6; U2 §6.6 |
| Theme | Light, dark, as the system; light reading pane in the dark theme | U1 §3, §9; 11 §10 |
| Settings on the server | One settings document per user, active in the next browser | U4 §5; 05 §5.13 |
| Languages | English, German; date, time and zone settings | 11 §11; D-41 |
| Keyboard, accessibility | Every command by keyboard; a second way for every drag | U2 §11; 11 §14 |
| Widths | Responsive desktop and tablet layout, single-pane reading and answering on phones from 360 px (Q10, D-120) | U2 §3.3; U1 §8.7 |
| Calendar button | Opens SOGo's calendar in a new tab until R1.2 | 02 §4.4 |
| Links to mailcow | Password, app passwords, spam filter with sender lists, quarantine | U4 §13 |
| Operation | Compose project, set-up script, validated configuration, status, logs, operator commands, daily dump, restore, version notice, free-space guard | sections 3, 7, 11; 12 §6, §7 |

### 2.2 R1.1 Rules

| Function | How far in R1.1 | Reference |
|---|---|---|
| Rules page | List with one sentence per rule, switch, order, edit, delete with confirmation | U4 §8.2, §8.3 |
| Rule editor | Conditions and actions marked *must* in U4 §8.5 and §8.6; all or any; exceptions; stop processing more rules; create a rule from a message | U4 §8.4 to §8.7; 08 §3 |
| Taking over | Only after confirmation. The script that was active keeps running, included by cowlook's own; it is shown as text and has one switch to turn it off (G7) | D-109; 08 §6.5, §10 |
| Changes by others | Detected at sign-in and before every write; a banner says when cowlook's script is not active | 08 §2.2, §9; U2 §10.4 |
| Going back | One previous version; return to the former script | 08 §9.4, §10.3 |
| Automatic replies | On, off, period, subject, text; other text or none for outside senders | 08 §11.1; U4 §11.1 |
| Forwarding | One or more addresses, keep a copy, optional restriction to domains by the operator, audited | 08 §11.2, §13.3; U4 §11.2 |
| Following changes | Rules follow a renamed folder; replies and "sent to me" follow changed aliases | 08 §13.1 |

### 2.3 R1.2 Calendar

| Function | How far in R1.2 | Reference |
|---|---|---|
| Views | Day (1 to 7 days), work week, week, month, agenda; today, previous, next; month navigator; time scale 60, 30, 15 | U5 §3 to §6; D-110 |
| Calendars | Every calendar SOGo lists for the user, shared and group calendars already subscribed included; overlay; show, hide, colour, order, default | U5 §3.5; 09 §5; 05 §5.14 |
| Events | Create, change, move, resize, delete; title, time, all day, zone, place, description, one reminder, free or busy, private | U5 §7, §8; 09 §9.3 |
| Series | Six patterns, three ends; "this event" and "all events"; *should:* "this and following"; other patterns are kept and shown as text | 09 §8.6, §8.7; U5 §9 |
| Meetings | Invite, update, cancel; SOGo sends the mail and enters the event for people on the same server | 09 §10.1, §10.5; D-27 |
| Invitation in mail | Card when the message is opened: accept, tentative, decline. A reply or a cancellation takes effect when it is opened | 09 §10.2 to §10.4; U2 §9.6; D-111 |
| Reminders | Window with snooze and dismiss while cowlook is open | 09 §11; U5 §12 |
| Subscribed web calendars | Shown as SOGo stored them, with a notice that SOGo no longer refreshes them | D-114; 02 §5.3 |
| Agenda beside mail | *should* | D-77 |

### 2.4 Beside the plan: to-do list, people, comfort

Built on the calendar provider and the mail store, although the plan had them for later or not at all. Whether they belong to R1 is for the owner to say (`08-autonomous-decisions.md`).

| Function | How far | Reference |
|---|---|---|
| To-do list | Lists, My Day, important, planned, assigned, flagged messages; steps, notes, repetition, reminders | U6 §2; WP-412 |
| People | Address books and the directory; create, change, delete contacts; write to them | U6 §3; WP-403, WP-412 |
| Categories, snooze, sweep, block sender, templates | Menus in mail and in the form | U2 §8.15; U3 §8.7; WP-220 |
| Send later | Up to a year ahead, with the app password kept for work in the background | 07 §8.4 |
| Accent colour, 12 or 24 hours | Two settings | U4 §5.2 |
| Storage | Used space, limit, folders by size | U4 §12.5 |
| Message in a window of its own, task or event from a message | Menu of a message | U2 §9.4 |
| Leaving a mailing list | One request, a mail or the sender's page | U2 §9.5; 10 §7.3 |

### 2.5 Not in R1

| Not built | Instead | Comes |
|---|---|---|
| Further mail servers, several accounts per person, combined view | – | R2 |
| Outlook.com provider | – | R3 |
| Sign-in form with a password (exists for development only, D-97) | mailcow's login | R2 |
| Containers inside mailcow's Compose project, session bridge, impersonation, import of SOGo preferences | side-by-side | on demand (D-118) |
| Safe senders, a list of blocked ones | mailcow's own page; blocking is one rule (2.4) | after R1 |
| "Run rule now", conversion of foreign scripts, editing Sieve text, longer history | – | after R1 |
| Colour mapping of coloured mail in dark mode; tracker lists | light card; only 1-pixel and hidden images are dropped | after R1.0 |
| New subscriptions of web calendars (**today** built, and other CalDAV servers too), opening colleagues' calendars, managing shares, free/busy, import and export of `.ics` | SOGo | after R1 |
| S/MIME, read receipts, pictures of contacts, editing distribution lists | SOGo, desktop programs | later |
| Separate windows for compose | – | after R1 |
| List of sessions | "Sign out everywhere"; operator command | R2 |
| Calendar made for a phone; **today** the ordinary one fits its width | SOGo, the phone's own calendar | after R1 (D-120) |

## 3. Processes, containers and the broker

### 3.1 Containers

Compose file, users and directories: 02 §3.2.

| Container | Image, process | May reach | Secrets and stores | Never has |
|---|---|---|---|---|
| `cowlook` (server) | cowlook image, verb `serve` | mailcow host 993, 465, 4190 (R1.1), 443 for SOGo's DAV (R1.2; R1.0 with address books); broker; database; DNS; Internet 80 and 443 for remote images and the version check | database password, broker token, optional key-ring certificate; key ring; data directory (cache, spool) | mailcow's API key, client secret, the list of grants, the Docker socket |
| `cowlook-broker` | same image, verb `broker` | mailcow host 443; DNS | API key, client secret, broker token; own volume with the list of grants | database, data directory, key ring, access to the Internet, a published port |
| `cowlook-db` | `postgres:18` | nothing | database password; volume | a route out |
| `cowlook-backup` | `postgres:18` with the dump script | database | database password; reads the spool; writes `backup/` | key ring, broker volume |

| Network | Members | Route out |
|---|---|---|
| `front` | server; the operator's proxy if it is a container | yes |
| `db` | server, database, backup | no |
| `broker` | server, broker | no |
| `broker-out` | broker | yes; its address is the one on mailcow's API allow-list. The host firewall limits it to mailcow's port 443 (02 §10.2) |

- All containers: not root, read-only root file system, no capabilities, no new privileges (D-51).
- Server and broker read the same `cowlook.json`, which holds no secret. Each mounts only its own secrets directory. The server refuses to start when it finds the API key or the client secret in its own.
- The broker's code is in `Cowlook.Providers.Mailcow` (D-119). An architecture test forbids any other caller of the OAuth2 and administration-API clients.

### 3.2 Principles

| # | Rule |
|---|---|
| B1 | An app password is created only as the direct result of a one-time code that the broker itself redeemed at mailcow. |
| B2 | No call takes a mailbox address. Calls name a grant, and the broker looks the mailbox up in its own list. |
| B3 | The list of grants is one file on the broker's volume, not in the database, because the server can write there (D-119). |
| B4 | The broker ends a grant by itself: at a changed password, an inactive mailbox, and 31 days after the last sign-in, whatever the server says. The server can only keep or give up what it has. |
| B5 | It parses only JSON from mailcow and from the server, with size limits. It never receives mail content. **Today** with one exception, if the operator allows it: it hands on held back messages without reading them (02, 5.5). |
| B6 | It has no generic "call a route" function; 3.6 is the complete list. |

### 3.3 Interface

HTTP/1.1 with JSON at `http://cowlook-broker:8081/v1/`, on the network `broker` only, with the header `Authorization: Bearer <broker token>`; request at most 256 KiB, time limit 25 s. `held` is the list of all grant ids whose password the server holds. The form is *Proposed*; the substance is D-102, D-103 and D-119.

| Call | Input | What the broker does | Answer |
|---|---|---|---|
| `POST sign-ins` | `code`, `held` | Redeems the code with client id, secret and the redirect address built from `PublicUrl`; reads the profile; drops mailcow's tokens; applies the gate (3.4); reuses or creates the grant (8.2), one at a time per mailbox | `mailbox`, `displayName`, `mailboxCreatedAt`, `grantId`; `password` only when the grant is new |
| `POST grants/sync` | `held` | Notes which grants the server holds; removes those missing for 10 minutes (8.2) | `ended`: held grants that are over, with `reason`; `mailcow` (`ok`, `unreachable`, `keyRefused`, `clientRefused`); `auditEvents` since the last call (**today** left out: the server records what it learns about grants itself, and single calls to mailcow are in the log of the broker, 03 §12) |
| `POST grants/{grantId}/check` | – | Runs the check of 3.5 now; at most once a minute per grant, in between it repeats the last result | `inOrder`, `ended` with `reason`, or `unreachable` |
| `GET grants/{grantId}/mailbox` | – | Reads mailbox, aliases, alias domains and permissions in the user's own domains (07 §4.2); at most every 15 minutes per grant | `displayName`, `mailboxCreatedAt`, `domains` (own domain and its alias domains), `senders` (`pattern`, `source`, `isListed`, `isHosted`): only what concerns this mailbox |
| `POST grants/{grantId}/release` | – | Deletes the app password at mailcow; repeats until confirmed | 202, also for an unknown grant |
| `GET grants/{grantId}/quarantine`, `.../quarantine/{id}`; `POST .../quarantine/{id}/release`; `DELETE .../quarantine/{id}` | – | **Today**, with `Quarantine:Enabled` only: lists, reads, releases or deletes what mailcow has held back for this mailbox (02, 5.5) | the messages, the message, 204; 404 for a foreign or unknown number, and for everything if it is not enabled |
| `GET`, `POST grants/{grantId}/temporary-addresses`; `PUT`, `DELETE .../{address}` | `days`, `description` | **Today**, with `TemporaryAddresses:Enabled` only (02, 5.6) | the addresses of this mailbox; 404 for one of somebody else |
| `GET`, `POST grants/{grantId}/protection` | what to change | **Today**, with `SpamFilter:Enabled` only (02, 5.7) | the spam filter of this mailbox; 204; 404 for a sender that cannot be listed |
| `GET grants/{grantId}/rooms` | – | **Today**: rooms and things of the domain of this mailbox, for five minutes from memory (02, 5.8) | `address`, `name`, `kind` |
| `GET`, `POST grants/{grantId}/mail-fetches`; `POST`, `DELETE .../{id}` | source, user name, password; or what to change | **Today**: mail fetched from the sources released for this mailbox (02, 5.9) | sources and jobs without passwords; 204; 404 for a job of somebody else or a source that is not released |
| `GET health` | – | – | `ok` or `degraded` |

Refusals of `POST sign-ins` are a problem document with one of the codes `code-rejected` (page: `state-invalid`), `no-mailbox`, `mailbox-inactive`, `password-change-required`, `not-allowed`, `access-disabled`, `temporarily-unavailable`, `configuration-error`; the pages are in 03 §13. A refusal leaves nothing new at mailcow.

The server calls `grants/sync` at start, before it accepts the first sign-in, and then every 60 seconds. A `release` that is lost does no harm: the grant is then missing in `held`.

### 3.4 Sign-in

1. The server sends the browser to mailcow with a single-use `state` bound to the browser (03 §4.2). It knows the client id, not the secret.
2. mailcow returns the code to the server's callback. The server checks and consumes `state`, then passes the code to the broker.
3. **Gate**, in the broker, in this order: profile successful with a mailbox address; covered by `AllowedUsers`; mailbox exists, active, not shared; domain active; no password change forced; own entry not switched off. An unreachable API refuses as well (03 §4.3).
4. The broker reuses the grant or creates one (8.2) and answers.
5. The server compares the creation time (04 §8.14) and, in one transaction, finds or creates principal and account, stores the encrypted password with the grant id and creates the session. **An answer with another grant id than the stored one ends all older sessions of the mailbox.**
6. Redirect to the return path; the account is activated.

### 3.5 List of grants and checks

A record has: grant id, mailbox, name and id of the entry at mailcow, state, creation time of the mailbox, password stamp, last sign-in, next attempt. It never has a password. The file is written beside, flushed and renamed at every change.

| Check: hourly with jitter, on `check`, at every sign-in | Reason of the end | Sessions end as (05 §5.19) |
|---|---|---|
| Mailbox missing, inactive or shared; domain inactive; not in `AllowedUsers`; creation time differs | `mailbox-unavailable` | `mailbox-unavailable` |
| Password stamp differs (D-103; absent for LDAP and identity providers; G2, G3) | `password-changed` | `credential-rejected` |
| Own entry missing at mailcow | `credential-removed` | `credential-rejected` |
| Own entry switched off; it is left alone | `credential-disabled` | `credential-rejected` |
| mailcow unreachable | none; next attempt after 5 minutes | – |

### 3.6 What the broker calls at mailcow

OAuth2: token, profile. API, reading: mailbox, domain, password policy, app passwords of a mailbox, aliases of a domain, alias domains, groups of a mailbox; the list of mailboxes only for `sweep --all` (7.3). API, writing: add app password, delete app password. **Today** with `Quarantine:Enabled` also: list and message of the quarantine, `edit/qitem` with `release`, `delete/qitem`; with `TemporaryAddresses:Enabled` the temporary aliases of a mailbox, and `add`, `edit`, `delete/time_limited_alias`; with `SpamFilter:Enabled` the calls in 02, 5.7; the list of rooms (02, 5.8); the servers and jobs of fetched mail (02, 5.9). The route that edits app passwords is never called. Traps of each route: 03 §8.2. A refusal of key or address (401) stops all API calls until the secret file changes or the broker restarts, because mailcow counts each one as a failed login. Changing and failing calls go to the broker's own log, which the server cannot alter, and with the next `sync` into the audit table.

### 3.7 A compromised server

| Can | Cannot |
|---|---|
| Read mail, calendars and contacts of mailboxes with a current grant, and send as they may | Obtain access to a mailbox whose owner does not sign in |
| Read what is cached for mailboxes seen in the last 30 days | Read the API key or the client secret, create administrators, change mailcow's settings |
| Do the same for everybody who signs in meanwhile | Keep access after a password change, or beyond 31 days without a new sign-in |
| Use the app passwords from elsewhere until they are removed, plus up to five minutes (Dovecot caches logins) | Hide its app passwords: user and administrator see them in mailcow |
| On the mailcow host: hand mail to Postfix without signing in, because the address counts as local (02 §3.3) | – ; only a host of its own prevents this |

A compromised **broker** can do what an administrator of mailcow can. That is why it has no port, no Internet, no database and no hostile input.

### 3.8 Failures

| Failure | Effect |
|---|---|
| Broker down | New sign-ins answer "temporarily unavailable"; sessions continue; status `degraded`; deletions wait |
| mailcow's web server down | As above; mail protocols continue with Dovecot's cached logins for some minutes, then reconnect with back-off |
| Key refused | Sign-in closed with an operator message; hourly checks pause; the log names the address mailcow saw |
| Broker token wrong | Both processes log it; sign-in closed |

## 4. Providers and libraries

| Subject | Choice for R1 | Delivery | Reference |
|---|---|---|---|
| Platform | .NET 11; ASP.NET Core controllers (D-126); Blazor WebAssembly, interpreted, no prerendering | R1.0 | 01 §4, §7.3; D-30, D-31 |
| Mail store | IMAP with MailKit 5.2; one owner per connection. **QRESYNC only**: a mismatch leads to a full comparison of that folder. NOTIFY, else status poll (**today** IDLE on the inbox and a look every minute) | R1.0 | 04 §6 to §8; D-114 |
| Transport | SMTP submission, port 465 with TLS, through MailKit (**today** a dialogue of cowlook's own); dry-run check | R1.0 | 04 §6.7; 07 §5 |
| Sender permissions | Broker for the list, the dry-run check for the decision | R1.0 | 07 §4.2, §4.4 |
| Sanitiser | HtmlSanitizer 11.0.103 or later with AngleSharp | R1.0 | 10 §3 |
| Editor | RoosterJS, vendored; Squire as fallback (G11). **Today** an editor of cowlook's own | R1.0 | 11 §9.1; U3 §8 |
| Components | Fluent UI Blazor 5.1.x, exact version; own list, folder tree, splitter, command bar. **Today** all components are cowlook's own | R1.0 | 11 §7; D-32, D-73 |
| Styles | SCSS by MSBuild task. **Today** plain CSS | R1.0 | 11 §10.4 |
| Store | PostgreSQL 18, one database role, EF Core with Npgsql | R1.0 | 06 §3, §11; D-115 |
| Filter scripts | Own ManageSieve client and generator; reader for the own format only | R1.1 | 08 §6 to §9; D-109 |
| Calendars, address books | Own DAV client with the `sogo` profile; own line model; Ical.Net for recurrence (G9; **today** an evaluator of cowlook's own), NodaTime for zones | R1.2 (address books R1.0 *should*) | 09 §4 to §8 |
| Calendar surface | EventCalendar or FullCalendar standard (G10) in `EngineSurface`, behind the surface interface. **Today** a grid of cowlook's own | R1.2 | 11 §9.2; D-110 |
| Tests | xUnit v3, bUnit, Testcontainers, Playwright | R1.0 | `04-test-strategy.md` |

Each provider interface (04 §3, 08 §2.1, 09 §3) gets exactly one implementation in R1. Not referenced: a MariaDB driver, OpenTelemetry exporters, SignalR, the Graph SDK. No Node.js in the build.

## 5. Tables

39 tables, named and specified in 06 §4 (**today** 34, partly others: head of 06). **Columns left out** apply to R1.

For all tables: `created_change` and the indexes for change tracking are left out; `updated_change` stays only where it is the version of a resource (ETag, 05 §3.8), not on messages. Every write transaction first increments the counter of its scope in `core.change_scope` (D-20) and stores the new value for the types it touched.

| # | Table | Delivery | Columns left out; notes |
|---|---|---|---|
| 1 | `core.instance` | R1.0 | |
| 2 | `core.principal` | R1.0 | `delete_after`: a retired principal goes with the next sweep |
| 3 | `core.account` | R1.0 | `origin` is always `signIn`; no state `attentionRequired` |
| 4 | `core.container` | R1.0 | Durable ids of folders, calendars, address books (D-61) |
| 5 | `core.change_scope` | R1.0 | Holds the last value per type as well (`changed`), instead of `core.change_type` |
| 6 | `core.user_settings` | R1.0 | |
| 7 | `core.identity` | R1.0 | `rewritten_to`; no origin `imported` |
| 8 | `core.remembered_sender` | R1.0 | Typed addresses that were used, with their name (07 §6.5) |
| 9 | `core.signature` | R1.0 | Ids of its pictures as an array (pictures are *should*) |
| 10 | `core.trusted_sender` | R1.0 | `kind`, `account_id`: addresses only (D-112) |
| 11 | `core.draft` | R1.0 | |
| 12 | `core.draft_attachment` | R1.0 | |
| 13 | `core.stored_file` | R1.0 | no purpose `import` |
| 14 | `core.send_operation` | R1.0 | The outbox. Takes over from `core.operation`: id, request hash, state, stage, attempts, times, problem, warnings. Without `event_ref`, `sent_from`, `provider_data`, leases, progress |
| 15 | `auth.session` | R1.0 | `bound_subject`, `last_confirmed_at`; new: shared computer yes or no |
| 16 | `auth.app_password` | R1.0 | Only grant id (key), `account_id`, `secret_protected`, times. No state: there is a row or there is none (8.2) |
| 17 | `auth.pending_authorization` | R1.0 | `session_id`, `account_id`, `verifier_protected`, `requested_scopes` |
| 18 | `cache.account_state` | R1.0 | |
| 19 | `cache.folder` | R1.0 | |
| 20 | `cache.sync_checkpoint` | R1.0 | `round_generation`; no `strategy` in the cursor |
| 21 | `cache.message` | R1.0 | `remote_key` |
| 22 | `cache.message_detail` | R1.0 | `change_key`, `follow_up`, `provider_flags`; attachments are part of `structure` |
| 23 | `cache.message_search` | R1.0 | |
| 24 | `cache.thread` | R1.0 | `server_key` |
| 25 | `cache.thread_ref` | R1.0 | |
| 26 | `cache.blob` | R1.0 | |
| 27 | `cache.render_marker` | R1.0 | |
| 28 | `cache.suggestion` | R1.0 | Search tokens as an array with an index; an entry the user removed stays as hidden |
| 29 | `audit.event` | R1.0 | One database role; the code has no update or delete outside the retention job |
| 30 | `cache.address_book` | R1.2 (R1.0 *should*) | |
| 31 | `cache.contact` | R1.2 (R1.0 *should*) | |
| 32 | `cache.rule_state` | R1.1 | `sender_lists`, `pending_import`, `provider_raw` |
| 33 | `core.rule_version` | R1.1 | One row per account |
| 34 | `cache.calendar` | R1.2 | |
| 35 | `cache.calendar_object` | R1.2 | `format` is always `ics` |
| 36 | `cache.calendar_event` | R1.2 | `provider_data` |
| 37 | `cache.calendar_occurrence` | R1.2 | `remote_key` |
| 38 | `core.calendar_preference` | R1.2 | `group_name`, `name_override` |
| 39 | `core.reminder_state` | R1.2 | |

Conversation rows are grouped from `cache.message` when queried. If a folder of 50,000 messages then misses the budget of section 10, `cache.thread_folder` (06 §4.5) is added.

| Not built in R1 | Reason |
|---|---|
| `core.change_type`, `cache.tombstone`, `cache.write_receipt` | D-107 |
| `core.operation`, `core.operation_item` | D-108 |
| `core.category` (**today** built), `core.message_mark`, `core.additional_address`, `core.recent_search`, `core.calendar_subscription` (**today** built as `core.calendar_source`), `cache.tracker_pattern`, `cache.remote_fetch` | D-114; proxied images stay in the browser's cache |
| `cache.message_invitation`, `cache.processed_invitation` | D-111 |
| `cache.sender_grant`, `cache.sender_check`, `cache.back_end_state` | memory of the server, refilled in seconds |
| `cache.attachment`, `cache.thread_folder`, `core.signature_file`, `cache.suggestion_token`, `core.suggestion_suppression` | folded into other tables |
| `cache.operator_request` | 7.3 |
| `core.oauth_link`, `core.account_credential`, `auth.session_credential`, `cache.push_subscription`, `cache.sync_round_item`, `core.preference_import` | R2, R3, in-stack |

## 6. Endpoints and browser updates

### 6.1 List

Paths are relative to `api/v1`; payloads in 05 §5. A path of 05 that is missing here is not built in R1. **Today** the paths differ in names and number, and there are more of them; the list of what exists is at the head of 05.

| Area | Endpoints | Delivery | In R1 |
|---|---|---|---|
| Start, updates | `GET session`, `GET bootstrap`, `GET states`, `GET stream` | R1.0 | 6.2 |
| Session end | `POST session/sign-out`, `POST sessions/actions/end-all` | R1.0 | Both answer `pendingSends` first when a send is waiting, and need `confirm` |
| Reports | `POST diagnostics/client-errors` | R1.0 | |
| Accounts | `GET accounts`, `POST accounts/{accountId}/actions/sync` | R1.0 | |
| Settings | `GET settings`, `PATCH settings` | R1.0 | |
| Senders | `GET sender-grants`, `POST senders/actions/check`, `GET remembered-senders`, `DELETE remembered-senders/{rememberedSenderId}` | R1.0 | "Save as identity" is `POST identities` |
| Identities | `GET identities`, `POST identities`, `PATCH identities/{identityId}`, `DELETE identities/{identityId}` | R1.0 | |
| Signatures | `GET signatures`, `POST signatures`, `GET signatures/{signatureId}`, `PUT signatures/{signatureId}`, `DELETE signatures/{signatureId}` | R1.0 | |
| Folders | `GET folders`, `POST folders`, `PATCH folders/{folderId}`, `DELETE folders/{folderId}`, `POST folders/{folderId}/actions/empty`, `POST folders/{folderId}/actions/mark-all-read` | R1.0 | The last two answer like a batch (6.4) |
| | `GET folders/{folderId}/usage` | R1.1 | Rules that use the folder |
| Message reads | `POST messages/query`, `POST messages/get`, `GET messages/{messageId}`, `GET messages/{messageId}/body`, `GET messages/{messageId}/quote`, `GET messages/{messageId}/headers`, `GET threads/{threadId}` | R1.0 | Filters and sorts of U2 §8.2 only |
| Message changes | `POST messages/batch`, `POST messages/{messageId}/actions/allow-remote-once` | R1.0 | Names the source folder (D-121); without `setCategories`; `copy` is *should* |
| Allowed senders | `GET trusted-senders`, `POST trusted-senders`, `DELETE trusted-senders/{trustedSenderId}` | R1.0 | Addresses only |
| Files | `POST blobs`, `DELETE blobs/{blobId}`, `GET blobs/{blobId}`, `GET messages/{messageId}/parts/{partId}`, `GET messages/{messageId}/raw`, `GET messages/{messageId}/attachments/archive` | R1.0 | |
| Images | `GET images/parts/{messageId}/{partId}`, `GET images/blobs/{blobId}`, `GET images/remote/{token}` | R1.0 | |
| Drafts | `POST drafts/actions/seed`, `GET drafts`, `GET drafts/{draftId}`, `PUT drafts/{draftId}`, `DELETE drafts/{draftId}`, `GET drafts/{draftId}/body`, `PUT drafts/{draftId}/body`, `GET drafts/{draftId}/quote`, `POST drafts/{draftId}/actions/store-copy` | R1.0 | |
| Outbox | `POST outbox`, `GET outbox`, `GET outbox/{operationId}`, `POST outbox/{operationId}/actions/cancel`, `POST outbox/{operationId}/actions/resolve`, `POST outbox/{operationId}/actions/retry-copy`, `GET outbox/{operationId}/message` | R1.0 | No send time |
| Search | `POST search`, `GET search/{searchId}`, `DELETE search/{searchId}` | R1.0 | |
| Recipients | `GET recipients/suggestions`, `DELETE recipients/suggestions/{suggestionId}` | R1.0 | Pasted text is split in the client (U3 §6.4) |
| Rules | `GET accounts/{accountId}/rules`, `PUT accounts/{accountId}/rules`, `GET accounts/{accountId}/rules/script`, `POST accounts/{accountId}/rules/actions/take-over`, `POST accounts/{accountId}/rules/actions/release`, `POST accounts/{accountId}/rules/actions/restore` | R1.1 | `take-over` says whether the former script keeps running, and also activates cowlook's script again; the switch for the former script is part of the rule set; `restore` has one version to offer |
| Replies, forwarding | `GET accounts/{accountId}/auto-reply`, `PUT accounts/{accountId}/auto-reply`, `GET accounts/{accountId}/forwarding`, `PUT accounts/{accountId}/forwarding` | R1.1 | |
| Calendars | `GET calendars`, `PATCH calendars/{calendarId}`, `POST calendars/actions/watch` | R1.2 | "Synchronise now" is the account's `sync` |
| Events | `POST events/query`, `GET events/{eventId}`, `PUT events/{eventId}`, `PATCH events/{eventId}`, `DELETE events/{eventId}`, `GET events/{eventId}/occurrences/{occurrenceKey}`, `PATCH events/{eventId}/occurrences/{occurrenceKey}`, `DELETE events/{eventId}/occurrences/{occurrenceKey}`, `POST events/{eventId}/actions/respond` | R1.2 | Deleting a meeting cancels it; no `notify`, no `message`; description as plain text in the event |
| Reminders | `GET reminders`, `POST reminders/actions/snooze`, `POST reminders/actions/dismiss` | R1.2 | |
| Invitations in mail | `GET messages/{messageId}/invitation`, `POST messages/{messageId}/invitation/actions/respond`, `POST messages/{messageId}/invitation/actions/apply` | R1.2 | `GET` answers `applyOnOpen`; the client then calls `apply`, because reading never changes anything |

Outside the API root (05 §5.19): `GET /login` (always shows the start page), `GET /auth/oauth/{backendId}/start`, `GET /auth/oauth/{backendId}/callback`, `GET /signed-out`, `POST /reports/csp`, `GET /status` ("ok" or "degraded", nothing else; *Proposed*). In development also `POST /auth/login` and `GET /openapi/v1.json`. Health probes: management port only.

### 6.2 What the browser is told

One token per type and scope, only compared for equality (05 §6.1). Types: `account`, `settings`, `identity`, `signature`, `trustedSender`, `suggestion` of the person; `folder`, `message`, `draft`, `outbox`, `senderGrant` of the account; R1.1 `rules`, `mailboxSettings`; R1.2 `calendar`, `event`, `reminder`.

| Event of `GET stream` | Content | When |
|---|---|---|
| `state` | all tokens (state vector; same answer as `GET states`) | first event of every connection |
| `change` | `type`, `accountId`, the new token, `containerIds` (folders or calendars), `newMailIds` | after a commit; merged over 100 to 200 ms |
| `ping` | – | every 20 s |
| `session` | `ended` with reason | the session ended; the stream closes |
| `reconnect` | – | the server stops |

No event carries content. There are no deltas, tombstones, resets or stored positions. Back-filling old mail moves no token; its progress is part of `account`.

### 6.3 What the client does

| # | Rule |
|---|---|
| 1 | It keeps the last token of every type. A `change`, or a differing token in `state`, marks the type stale; for `message` and `event` only the containers named, or all if none is named. |
| 2 | Stale data that something visible uses is read again, merged over 150 ms, one request per query at a time. Everything else is read at its next use. |
| 3 | `message`: the open list runs its window again with the first visible row as anchor (05 §3.7); an open conversation is read again; summaries that are not visible are discarded. `event`: the visible date window. Other types: their resource (05 §6.1, last column). |
| 4 | **After a reconnect** only the `state` event is compared. That is the whole recovery; missed events do not matter. |
| 5 | Own writes show at once, are replaced by the confirmed answer and taken back on a problem (11 §5.5). The `change` that follows costs one more read; there is no special case. |
| 6 | Reconnect after 1, 2, 4, 8, 15, 30 s with jitter; at once when the tab becomes visible or the network returns. Silence for 40 s means the stream is dead. |
| 7 | If no stream stays open, the visible tab calls `GET states` every 30 s (D-80). |
| 8 | New-mail toasts come only from `newMailIds`; mail that arrived while the stream was down raises none. |

### 6.4 Writes

**Only `POST outbox` carries an operation id** (`Cowlook-Operation-Id`, minted by the client). It becomes the id of the item; the row is the stored outcome and lives until 7 days after its end. The same request again returns the item; the same id for another draft or version gives 422.

| Other write | Why a repeat does no harm |
|---|---|
| Delete, move, archive, junk | the request names the folder it applies to; a message that is no longer there counts as done and nothing happens to it (D-121) |
| Flags, pin, settings, reminders, answers to invitations, `cancel`, `resolve` | the target state is set |
| `PUT` of a draft or event with a new id | id minted by the client and `If-None-Match: *`: `already-exists` |
| Drafts, signatures, events, rule set, automatic reply, forwarding | `If-Match`: 412 with the current object |
| New folder, identity, signature, allowed sender | unique name, pattern or address |
| Upload, `copy` | not repeated automatically; an unused upload expires |

**Many messages** (D-108; 05 §3.9 rule 6): the request works in chunks of 200 messages (20 for moves to and from Junk) and answers after at most about 20 s with `isComplete`, `done` and `remaining`; the client sends it again and shows the progress. Closing the browser stops after the current request; what is done stays done.

A write that the mail server does not confirm within 15 s answers 504 `not-confirmed`; the command is not cancelled, and a late success arrives as `change`. Unchanged from 05 §3: ids, problem documents, the headers `Cowlook-Client` and `Cowlook-Principal`, renditions, windows with `queryState`, rate limits.

## 7. Configuration

### 7.1 Keys

Below `Cowlook:` except the last row; keys with `…` are below `BackEnds:{id}`. Everything else in 12 §4 is a constant of the build. Unknown keys stop the start.

| # | Key | Default | Meaning |
|---|---|---|---|
| 1 | `Hosting:PublicUrl` | required | Address users open; `https` |
| 2 | `Hosting:TrustedProxies` | empty | Addresses whose forwarded headers count |
| 3 | `Hosting:MaxUploadSize` | `128MiB` | One attachment; the proxy's limit must not be smaller |
| 4 | `Session:IdleTimeout` | `7.00:00:00` | D-104 |
| 5 | `Session:AbsoluteTimeout` | `30.00:00:00` | At most 30 days, because the broker ends grants after 31 |
| 6 | `Broker:TokenFile` | `/opt/cowlook/secrets/broker.token` | Shared by server and broker |
| 7 | `…:Type` | required | `mailcow` |
| 8 | `…:DisplayName` | the id | Shown to users |
| 9 | `…:Hostname` | required | mailcow's host name, as in its certificate |
| 10 | `…:WebUrl` | `https://{Hostname}/` | Only for another HTTPS port |
| 11 | `…:AllowedUsers` | every mailbox | Addresses or domains that may use cowlook |
| 12 | `…:OAuth2:ClientId` | required | |
| 13 | `…:OAuth2:ClientSecretFile` | `/opt/cowlook/secrets/mailcow-oauth.secret` | Broker only |
| 14 | `…:MailcowApi:KeyFile` | `/opt/cowlook/secrets/mailcow-api.key` | Broker only |
| 15 | `…:Credentials:AppPassword:InstanceLabel` | host of `PublicUrl` | Part of the entry's name in mailcow |
| 16 | `…:Imap:Host`, `…:Imap:Port` | `Hostname`, 993 | |
| 17 | `…:Imap:MaxConnections` | 400 (G8) | All users together |
| 18 | `…:Smtp:Host`, `…:Smtp:Port` | `Hostname`, 465 | |
| 19 | `…:Sieve:Host`, `…:Sieve:Port` | `Hostname`, 4190 | R1.1 |
| 20 | `…:Tls:TrustAnchorFile` | none | Private certificate authority |
| 21 | `…:Dav:BaseUrl` | `{WebUrl}SOGo/dav/` | R1.2 |
| 22 | `…:Dav:MaxConcurrentRequests` | 4 (G8) | R1.2 |
| 23 | `…:Identities:AllowFreeFormFrom` | `true` | Typing a From address |
| 24 | `…:Identities:WhenServerDoesNotEnforce` | `Refuse` | `Allow`: every address, on a server that checks none; audited. Listed addresses work in both cases (D-106) |
| 24a | `…:Quarantine:Enabled` | `false` | Not in the first plan (02, 5.5) |
| 25 | `…:Identities:SenderHeader` | `false` | Names the real mailbox in mail from other addresses (Q16) |
| 26 | `…:Rules:AllowedRedirectDomains` | unrestricted | R1.1 (Q19) |
| 27 | `Storage:Database:ConnectionString` | `Host=cowlook-db;Database=cowlook;Username=cowlook` | Without password |
| 28 | `Storage:Database:PasswordFile` | `/opt/cowlook/secrets/db.password` | |
| 29 | `Storage:Blobs:QuotaTotal` | `20GiB` | Cached bodies and attachments |
| 30 | `Storage:MinFreeSpace` | `10GiB` | D-116; section 10 |
| 31 | `DataProtection:CertificateFile`, `DataProtection:CertificatePasswordFile` | none | Optional protection of the key ring |
| 32 | `Retention:BodyIdleExpiry` | `14.00:00:00` | |
| 33 | `Retention:AccountPurgeAfter` | `30.00:00:00` | After the last sign-in |
| 34 | `Retention:AuditLogAge` | `180.00:00:00` | |
| 35 | `Rendering:TextOnly` | `false` | Kill switch: all mail as text |
| 36 | `RemoteContent:Enabled` | `true` | |
| 37a | `Outbound:AllowedCalendarNetworks` (**today**) | empty | Networks that are not public but may hold calendars people add |
| 37 | `Outbound:AdditionalDeniedNetworks` | empty | Own public address ranges the image proxy must not reach |
| 38 | `Features:Rules`, `Features:Calendar` | `true` | R1.1; R1.2. What has an effect already: head of 12 |
| 39 | `Ui:ProductName`, `Ui:HelpUrl`, `Ui:DefaultCulture` | `cowlook`, none, `en` | |
| 40 | `Updates:Check` | `true` | Daily look for a new version among the tags of the image; the set-up script asks (D-117) |
| 40a | `Updates:Image` | the image of the build | Where to look; only for a registry of one's own |
| 41 | `Diagnostics:ProtocolTrace:Accounts` | empty | At most 5 mailboxes, commands only, credentials removed; ends by itself 24 h after start |
| 42 | `Logging:LogLevel:{category}` | `Information` | |

### 7.2 Example, side-by-side

```jsonc
// /opt/cowlook/config/cowlook.json, written by setup.sh
{
  "Cowlook": {
    "Hosting": {
      "PublicUrl": "https://webmail.example.org/",
      "TrustedProxies": [ "172.30.0.1" ]          // gateway of cowlook's network "front"
    },
    "BackEnds": {
      "mailcow": {                                // permanent: part of the redirect address
        "Type": "mailcow",
        "DisplayName": "Example Mail",
        "Hostname": "mail.example.org",
        "OAuth2": { "ClientId": "3f9a1c0b7d2e" }
      }
    }
  }
}
```

Redirect address to register: `https://webmail.example.org/auth/oauth/mailcow/callback`.

### 7.3 Operator commands

`docker compose exec <service> /app/Cowlook.Server <verb>` talks to the running process over a socket that only its own user can open (12 §7.2). There is no table and no administration page for it (*Proposed*).

| Verb | Process | Does |
|---|---|---|
| `check-config [--probe]` | server; broker with `--broker` | Validates the file; with `--probe` also connections and certificate names, or API key and OAuth2 client (12 §6; 02 §3.6) |
| `status` | server | What `/status` hides: broker, mailcow, disk, connections, waiting sends, age of the last dump |
| `diagnose <address>` | server | Grant, account state, last error per protocol, outbox, capabilities; no mail content |
| `session end <address>`, `--all` | server | Ends all sessions of the mailbox and releases the grant at once, also with a send pending (*Proposed*); for mailboxes without a password stamp (3.5) |
| `account purge <address> [--with-user-data]` | server | 06 §9 |
| `audit export --since <time>` | server | JSON lines |
| `migrate`, `restore-finalize`, `healthcheck`, `version` | server | 12 §7.2, §7.7 |
| `app-password sweep [--all]` | broker | Deletes entries with the own label that no grant names, in the mailboxes it knows; `--all` in every mailbox of the server and also those in use, before cowlook is removed or after the broker's volume was lost |

## 8. State machines

Bold: on disk before the next external step.

### 8.1 Session

| From | Event | To | Action |
|---|---|---|---|
| – | broker accepted the sign-in | active | **row**; cookie for the absolute limit, or until the browser closes on a shared computer |
| active | request, open stream | active | noted at most once a minute; an open application counts as use |
| active | 7 days idle (shared computer: 1 hour, *Proposed*); 30 days; more than 20 sessions | ended: `idle`, `absolute`, `session-limit` | found by the next request and by the sweeper |
| active | sign out | ended: `signed-out` | `Clear-Site-Data`; the browser goes on through mailcow's sign-out (03 §3.6, G2) |
| active | sign out everywhere; `session end` | ended: `signed-out`, `operator` | all sessions of the person |
| active | grant ended (3.5) | ended: `credential-rejected`, `mailbox-unavailable` | all sessions of the person |
| ended | – | – | stream closed with the reason; row kept for the audit time |

The **sweeper** runs in the server at start and every 5 minutes, so that sessions end without a further request (03 §3.4).

### 8.2 Grant and app password

| Broker: from | Event | To | Action |
|---|---|---|---|
| – | code redeemed, gate passed, no usable grant | `creating` | **record with entry name**; add the app password for IMAP, submission, ManageSieve, DAV; list, find it by name; delete other entries with the own label that no record names |
| `creating` | entry found | `current` | **entry id, stamps**; the password goes into the answer and is forgotten |
| `creating` | API error, time-out, restart of the broker | `removing` | answer `temporarily-unavailable`; nobody has the password |
| `current` | sign-in; grant in `held`, stamps equal, entry on | `current` | answer without password |
| `current` | sign-in; grant not in `held` | `removing` | the server lost the password; new grant by the first row |
| `current` | `release` | `removing` | no active session, authorised background work or pending send remains |
| `current` | missing in `held` for 10 minutes | `removing` | the server crashed before storing, a `release` was lost, or the database was restored. No `sync` at all is not "missing" |
| `current` | check: mailbox, domain, creation time or password stamp | `removing` | reported as ended until the server no longer holds it; found at a sign-in, a new grant follows by the first row |
| `current` | check: entry missing | – | as above; nothing is created again without a new sign-in (D-103) |
| `current` | check: entry switched off | `suspended` | as above; cowlook never deletes this entry, it is the user's switch |
| `current` | 31 days after the last sign-in | `removing` | works without the server |
| `suspended` | sign-in, entry still off | `suspended` | refused, `access-disabled` |
| `suspended` | sign-in, entry on again; entry or mailbox gone | `removing`; – | new grant by the first row |
| `removing` | mailcow confirms; entry or mailbox is gone | – | record dropped |
| `removing` | API error, restart | `removing` | again after 1, 5, 15, then every 60 minutes |
| any | key refused (401) | unchanged | all API calls pause (3.6) |
| – | file of the broker lost | – | held grants are answered as ended: everybody signs in again; leftovers go by the first row or `sweep --all` |

| Server: from | Event | To | Action |
|---|---|---|---|
| no row | answer with password | row | **row with encrypted password** and session in one transaction |
| row | mail server refuses the login | row | this password is not tried again; `check`. Ended: next line. In order: account `Unavailable` (8.3) |
| row | `sync` or `check` reports the end; the password cannot be decrypted; the operator's `session end` | no row | at once: end all sessions, close connections, **delete the row**, `release`; pending sends go to Drafts at once (8.4) |
| row | sweeper: no session left, linger of 10 minutes over, **no send pending and no authorised background work** | no row | close connections, **delete the row**, `release` |
| row | no session left, a send is pending | row | until it has left or its 24 hours are over (D-105) |
| row or no row | crash, restart | same | the sweeper finds rows without a session; the broker finds grants without a row |

Signing out, also everywhere, and time limits never remove the credential of a pending send. A changed password, a removed or disabled entry, an inactive mailbox and the operator's `session end` do, at once. Circuit breaker for mass refusals: 03 §8.1. After deletion Dovecot may accept the password for up to five more minutes.

**Background work under Q12.** The owner requires work while signed out. *Proposed* for WP-105 and WP-109,
track this authorisation separately from the session against the existing protected broker grant. On an ordinary
sign-out, end browser access and allow bounded sync. The worker cannot renew the grant or extend an idle session.
Stop on withdrawal, loss of the credential, or the broker's existing 31-day ceiling. A password change or other
D-122 event overrides all work. Treat sign-out everywhere as withdrawal of background sync. Pending sends retain
their separate D-105 deadline. Confirm revocation, restart, frequency and cache retention tests before enabling this.
The preview stores no such credential.

### 8.3 Account

"Nobody there" means no event stream and no request for 120 seconds. Details, and what the API reports for each state: 04 §8.1.

| From | Event | To | Action |
|---|---|---|---|
| Stopped | sign-in; request or stream of a session | Starting | |
| Stopped | background sync due with current access | Starting | bounded sync then close idle connections (D-124, proposed) |
| Stopped | nobody there, a send is due | SendOnly | connections for sending only |
| SendOnly | no send due; somebody comes | Stopped; Starting | |
| Starting | connected, same inbox | Live; Priming if its first page is not cached | the cache answers first, changed folders follow |
| Starting, Reconnecting | connected, UIDVALIDITY of the inbox changed | Priming | purge the cache; drafts, settings and sends stay (04 §8.14) |
| Priming | folder list and first inbox page committed | Live | back-filling goes on as a property of Live |
| Live | nobody there | Lingering | |
| Lingering | somebody comes; 10 minutes over | Live; Stopped | connections closed; the session goes on |
| Starting, Priming, Live, Lingering | watching connection fails or is lost | Reconnecting | at once, then 1 s doubling to 5 minutes, with jitter |
| Reconnecting | connected, same inbox | Live, or Priming | folder list, then every folder that changed |
| any with connections | login refused, but the grant is in order; certificate wrong; QRESYNC missing | Unavailable | the password is not used again before a new `check` |
| Unavailable | after 1, 5, 15 minutes, then every 15; "Synchronise now"; sign-in | Starting, or SendOnly | |
| any | five unexpected failures in ten minutes | Faulted | logged; other accounts unaffected |
| Faulted | "Synchronise now"; sign-in | Starting | |
| Starting, Priming, Reconnecting, Unavailable, Faulted | nobody there for 12 minutes | Stopped | |
| any | grant ended (8.2) | Stopped | connections closed at once; only a submission whose message data has begun may finish |
| any | restart of the server | Stopped | uncommitted batches repeat from the stored checkpoint; accounts with a due send start as SendOnly, the others with their first request |

Sending does not depend on synchronisation: Reconnecting or Faulted does not hold a message back. Creation time of the mailbox changed (seen at sign-in or in the hourly check): the old principal with cache, drafts, settings and sends is deleted; the sign-in continues with a new, empty one (D-67).

### 8.4 Send

Stages as in 07 §8.2; the states of the API are in brackets (05 §5.9).

| From | Event | To | Action |
|---|---|---|---|
| – | `POST outbox` passes the checks of 07 §8.3 | Queued (`scheduled`) | **one transaction**: item, frozen sender, Message-ID, `notBefore` = now + undo interval, deadline = `notBefore` + 24 h; draft locked |
| Queued, Building | user cancels; mailbox recreated | Cancelled | draft unlocked, spool file deleted |
| Queued | due, credential there | Building; Submitting if the spool file is intact | |
| Queued, Building | grant ended (8.2) | Failed | at once; draft unlocked, the reason is shown at the next sign-in. The message never leaves later by itself |
| Queued | deadline passed | Failed | draft unlocked, marked "Not sent" with the reason; copy to Drafts when the account is next active |
| Building | message complete in the spool | Submitting | **size, hash, date; data-started mark cleared** |
| Building | sender refused, too large, file missing | Failed | |
| Building, Submitting | temporary failure before message data; any 4xx reply | Queued (`waiting`, `retry`) | after 30 s, 2, 10, 30 minutes, then hourly |
| Submitting | login refused | Queued (`waiting`, `credential`); Failed if the grant has ended | `check` (8.2) decides |
| Submitting | server ready for message data | Submitting | **data-started mark**; if it cannot be written, drop the connection: temporary failure |
| Submitting | any 5xx reply | Failed | nobody received anything; refused addresses are named |
| Submitting | accepted | Submitted | **reply, queue id, audit record** |
| Submitting | no reply after the mark | Unknown | audit record; never repeated by itself |
| Unknown | message with this Message-ID appears in the account; user: treat as sent | Submitted | |
| Unknown | user: send again | Queued, due at once | same bytes, same Message-ID, new deadline |
| Unknown | user: back to draft | Cancelled | |
| Submitted | – | SavingCopy | |
| SavingCopy | Message-ID found in the Sent folder, or appended | Completing | |
| SavingCopy | temporary failure | SavingCopy | same delays |
| SavingCopy | lasting failure, grant ended, or 24 h | Completing | warning `sent-copy-not-saved`; spool file kept 7 days |
| Completing | original marked, draft and its copy deleted, address and recipients remembered, spool file deleted | Done | every step may run twice; none can fail the send |
| Done with that warning | user: store the copy again | Done | only the copy step |
| Done, Failed, Cancelled | 7 days | – | row deleted |

| Found after a restart | Continue as |
|---|---|
| Queued | same, timer set again |
| Building; Submitting without the mark | Queued |
| Submitting with the mark | Unknown |
| Submitted, SavingCopy, Completing | same step again |

Every stage before Done except Unknown counts as pending for D-105. Unknown keeps draft lock and spool file, not the credential.

## 9. Security rules from the first pilot on

A pilot user is anybody but the builder. Each rule has an automated test unless marked (M) for manual.

| # | Rule | Reference |
|---|---|---|
| 1 | The server cannot read API key or client secret; no call of the broker accepts a mailbox address | section 3 |
| 2 | No mail credential, key or token reaches the browser, a URL, a log, an error or, in clear, the database | 10 §2.6, §8.6 |
| 3 | Secrets come from files only; one in an environment variable stops the start | D-68 |
| 4 | Mail markup reaches the browser only through the rendering pipeline and only inside the frame without script; the build checks the version of the sanitiser | 10 §3; D-45 |
| 5 | The browser loads nothing from third parties; remote images only through the proxy, after permission | 10 §4 |
| 6 | Message content is parsed only when a user opens the message | D-45, D-111 |
| 7 | Every parser of foreign input has limits and is fuzzed | 10 §3.5, §9.8 |
| 8 | Every id is looked up inside the session's account; a foreign id answers like an unknown one; an endpoint without isolation test fails the build | 03 §11 |
| 9 | Every scripted call needs the custom header and same-origin metadata; no CORS; reading never changes anything | 10 §9.4 |
| 10 | The content security policies are active, not in report-only form | 10 §9.2 |
| 11 | Files leave through one helper: detected type, download by default, sandbox policy; attachments with `no-store`, only inline images cached privately (*Proposed*) | 10 §6 |
| 12 | Addresses chosen by a sender are fetched only through the hardened client; private, loopback, mail server and own addresses are refused | 10 §7 |
| 13 | Submission is always signed in; envelope sender equals the From shown; headers are built by the server | 07 §8.6, §9.1 |
| 14 | A send with unknown outcome is never repeated automatically | 8.4 |
| 15 | Audited: sign-ins, refusals, ended grants, sends from other addresses, operator commands; from R1.1 every new redirect | 07 §12.1; 10 §11.2 |
| 16 | A password change at mailcow ends all sessions within the hour, and at the next sign-in at once | 3.5; D-103 |
| 17 | TLS with name check towards mailcow, no exception outside development | D-64 |
| 18 | Sign-out ends the session on the server; "sign out everywhere" works | 8.1 |
| 19 | Backup and restore rehearsed; one look at sign-in, broker and rendering by an outsider (M) | WP-216, WP-217 |
| 20 | The operator knows: disk encryption is his task, the cache holds mail in clear, the key is an administrator's key (M) | 10 §11.3; 02 §10 |

## 10. Budgets and limits

Values without a measurement in 06 §12 or 11 §13 are starting points until G8, G10 or G13. CI checks those marked (C).

| Subject | Value |
|---|---|
| Users at the same time | 200 (Q25) |
| First load, compressed (C) | 4.5 MiB; apart from it, on first use: editor 0.25 MiB, calendar engine 0.25 MiB (*Proposed*) |
| Cold start; with cached files | 3 s; 1.5 s |
| Message list | window within 300 ms; scrolling through 50,000 messages without gaps above 100 ms |
| Window query in the database (C) | 50 ms for a folder of 50,000 messages, conversations included |
| First sign-in, 50,000 messages | first page 1 s, usable 3 s, complete 3 minutes; previews only for the newest page of a folder, others when scrolled into view (D-116) |
| New mail visible | 2 s after delivery (*Proposed*) |
| Memory of the server | 1 GiB for 200 active accounts |
| Database | about 160 MB per 50,000 messages |
| IMAP connections | 1 per active account, at most 2 more; 400 in total; 10 new ones per second |
| Submission | 1 per account, 8 in total |
| Calendar requests (R1.2) | 4 at once; poll every 90 s while a calendar is visible, else every 10 minutes |
| Broker | hourly check; 30 sign-ins per minute; per grant 1 `check` per minute, 1 `mailbox` per 15 minutes |
| Event streams | 10 per person |
| Message; upload; attachments | what the mail server announces (mailcow 100 MiB, about 73 MB of files); 128 MiB; 100 |
| Recipients; sends | 500 per message; 30 messages per minute, 500 recipients per hour |
| Sender checks | 30 in 10 minutes per account, 2 at once in total, 20 s each; above that `unknown`, and the send decides |
| Draft | autosave U3 §11.2; copy in the mailbox after 2 minutes of quiet, at most every 10 minutes |
| HTML body; MIME | 2 MiB, 50,000 elements, depth 256, 10 s, then shown as text; depth 32, 1,000 parts |
| Remote images | 200 per message, 10 MiB and 10 s each, 8 at once, 3 redirects |
| Search | 1,000 hits; first hits 1 s; message text 20 s per account |
| Identities; signatures; allowed senders | 50; 20 of 32 KiB; 1,000 |
| Rules (R1.1) | 08 §13.2; 10 forwarding addresses |
| Calendar data (R1.2) | 12 months back, 24 ahead; 2,000 occurrences per series; object 2 MiB; calendar part of a mail 256 KiB |
| Free disk space | below `Storage:MinFreeSpace` no back-fill and no cached bodies (they are passed through), status `degraded`; below half of it no uploads either. Mail without attachments can still be sent (*Proposed*) |
| Kept | uploads without use 24 h; finished sends 7 days; cached bodies 14 days; cache of an account 30 days after the last sign-in; audit 180 days; 14 dumps |

## 11. Installation in under an hour

Needed: a running mailcow, Docker with Compose, administrator access to both. Details: 02 §3.

| # | Who | Step | Minutes |
|---|---|---|---|
| 1 | administrator | DNS name for cowlook, best under the same domain as mailcow | 5 |
| 2 | administrator | Fetch the release archive into `/opt/cowlook`, run `setup.sh` | 2 |
| 3 | script | Asks for both host names and whether to look for new versions daily; finds out whether mailcow is on this host, who owns port 443, which subnets and ports are free, whether there is enough disk; proposes recipe a (own proxy) or b (mailcow's nginx) | 3 |
| 4 | script | Writes `.env`, `cowlook.json`, directories with their owners, database password and broker token | – |
| 5 | script | Shows the redirect address, the address for the API allow-list, and whether the ban allow-list is needed | – |
| 6 | administrator, in mailcow | OAuth2 application with exactly this redirect address | 3 |
| 7 | administrator, in mailcow | Read-write API key for cowlook alone, with the address shown; never "Skip IP check" | 3 |
| 8 | administrator, in mailcow | Only if cowlook has a public address: ban allow-list, before the first use | 2 |
| 9 | administrator | Pastes client id, client secret and key into the script; the last two are not echoed and go only into the broker's directory | 2 |
| 10 | script | Runs `check-config --probe` for broker and server; names each fault with the value to correct; repeats until clean | 5 |
| 11 | script, administrator | The script writes the finished proxy block and prints the commands; the administrator installs it (recipe b also: certificate name in `mailcow.conf`, `nginx -t`) | 15 |
| 12 | script | Starts everything, waits until it is healthy, checks the public address: certificate, unbuffered event stream, upload limit | 3 |
| 13 | administrator | Signs in with a mailbox in a private window (not as administrator of mailcow), sends himself a mail; `diagnose <address>` shows every protocol | 5 |
| 14 | administrator | Optional, after the pilot: app link in mailcow, redirect of SOGo's addresses (Q54), host firewall, disk encryption | – |

- The script can be repeated, never overwrites a secret, never writes into mailcow's directory and never reloads a proxy. `setup.sh --check` repeats step 10, for example after an update of mailcow.
- Update of cowlook: dump, `docker compose pull`, `docker compose up -d`; the Compose file follows a minor version (D-117). Removal: 02 §3.7.
- Accepted when an administrator who has never seen cowlook finishes steps 1 to 13 within 60 minutes, once with each recipe (WP-119).

## 12. Traceability

### 12.1 Must

| Requirement | Delivery | How fulfilled | Reference |
|---|---|---|---|
| REQ-ARCH-01 Blazor WebAssembly client | R1.0 | `Cowlook.Client`; only the start and signed-out pages are made by the server | 11; section 4 |
| REQ-ARCH-02 server in between, no credentials in the browser | R1.0 | Server and broker; the browser has a session cookie only | section 3; 9 rules 1, 2 |
| REQ-ARCH-03 one unified API | R1.0 | `api/v1`, keyed by account, capability flags | section 6; 05 |
| REQ-ARCH-04 synchronisation on the server | R1.0 | One actor per account, cache in PostgreSQL | 8.3; 04 |
| REQ-CONN-01 IMAP servers | R1.0 for mailcow; others **R2** | IMAP, SMTP; ManageSieve in R1.1, DAV in R1.2 | 04; 08; 09 |
| REQ-CONN-02 Outlook servers | **R3** | Personal Outlook.com only through Microsoft Graph | 13 |
| REQ-CONN-03 several servers, aggregated | **R2** | Keys and API are prepared; one account per person in R1 (Q51) | D-12, D-100 |
| REQ-DEP-01 replaces SOGo in mailcow | mail R1.0, rules R1.1, calendar R1.2 | Own Compose project beside mailcow; SOGo stays as calendar store and for phones | section 11; 02 |
| REQ-AUTH-01 authentication passed through | R1.0 | mailcow's login; app password through the broker; no password database | section 3 |
| REQ-AUTH-02 servers in configuration files | R1.0 | `BackEnds` in `cowlook.json` | 7.1 |
| REQ-AUTH-03 no user interface for that | R1.0 | File, set-up script, commands | 7.3; section 11 |
| REQ-UI-01 look and feel of outlook.com | R1.0; calendar R1.2 | U1 to U5, after the capture session and approved mock-ups | WP-010, WP-112 |
| REQ-UI-02 mail and folder view | R1.0 | Folder pane, windowed list, reading pane | U2 |
| REQ-UI-03 rules | R1.1 | Rules page and editor; the rules run as a Sieve script on the mail server | 2.2; 08 |
| REQ-UI-04 viewing settings | R1.0 | Settings document, View tab, settings dialog | U4 §5, §6 |
| REQ-UI-05 dark mode | R1.0; calendar R1.2 | Theme tokens; dark or light card for message bodies | U1 §9; D-113 |
| REQ-CAL-01 calendar in Outlook's style | R1.2 | Wrapped engine under the appearance rules of U5 | 2.3; D-110 |
| REQ-CAL-02 one or many calendars of the server | R1.2 | All calendars of SOGo, overlaid | 09 §5 |
| REQ-ID-01 several identities | R1.0 | Identities, signatures, default, reply address | 07 §6, §7 |
| REQ-ID-02 wildcard, send as any | R1.0; first form in M1 | Typed From address, checked by the mail server before sending | U3 §5; 07 §5 |
| REQ-IMP-01 compose, reply, forward, drafts, attachments, sending | R1.0 | Compose, drafts, outbox | 8.4; U3 |
| REQ-IMP-02 message and folder actions | R1.0 | `messages/batch`, folder endpoints, undo | 6.4; U2 |
| REQ-IMP-03 search | R1.0 | Metadata in PostgreSQL, message text at the mail server | 06 §8; 04 §11 |
| REQ-IMP-04 safe HTML | R1.0 | Sanitiser, frame, policy, image proxy | 10 §3, §4 |
| REQ-IMP-05 new mail without reload | R1.0 | Watching connection, event stream, state vector | 6.2, 6.3 |
| REQ-IMP-06 settings on the server | R1.0 | Settings document, identities, signatures | U4 §5 |
| REQ-IMP-08 calendar editing | R1.2 | Events, series, reminders | 2.3; 09 §8.7 |
| REQ-IMP-11 parity statement | R1.0; checked again with each delivery | Table keep, replace, drop | 02 §6 |
| REQ-IMP-12 survives mailcow's updates; way back | R1.0 | No file of mailcow with recipe a; one new file and one line with b. Way back: remove the redirect | 02 §8, §9 |
| REQ-IMP-13 basics of operation | R1.0 | Image, health, logs, dump and restore, validation at start | sections 7, 11; 12 §7 |
| REQ-IMP-16 narrow screens | R1.0 | Responsive mail from 360 px (U1 §8.7, D-120) |

### 12.2 Should

| Requirement | Delivery | How fulfilled |
|---|---|---|
| REQ-IMP-07 recipient suggestions | R1.0 from mail; address books at the latest R1.2 | 09 §13 |
| REQ-IMP-09 invitations | R1.2, *must* by D-77 | 09 §10 |
| REQ-IMP-10 automatic reply, forwarding | R1.1, *must* by D-77 | 08 §11 |
| REQ-IMP-14 languages | R1.0 | English, German |
| REQ-IMP-15 keyboard, accessibility | R1.0, R1.2 | U2 §11; U5 |

### 12.3 What the walking line (M1) contains

Sections 3, 7 and 11 completely; sign-in, folder list, message list, safe reading without remote images, live updates, plain compose with a typed From address, outbox and Sent copy, both themes. Everything else of R1.0 follows in M2 (`01-roadmap.md`, `02-work-packages.md`).
