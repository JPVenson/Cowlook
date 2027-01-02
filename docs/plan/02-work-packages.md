# 02 - Work packages

> cowlook | plan | 2026-12-28 | status: M1 to M4 built except for measurements, approvals and named gaps

One package is one reviewable piece of work that leaves the main branch usable. Sizes are relative: S, M, L. "Needs"
lists what must be finished before, directly or through other packages. Documents: `00` is `00-r1-core.md` and applies to
every package; 01 to 14 are in `../architecture/`, U1 to U6 in `../specs/`. The criteria here come on top of the
definition of done in `../coding/01-session-instructions.md`. **Each package creates only the tables, endpoints and
settings it needs.**

Status values: *open*, *in progress*, *done (date, hours)*, *done except (gaps)*, *dropped (reason)*. "Done except" means that the
function works and is tested, and that the named part of the acceptance criteria or of the documents is missing.

## Execution status

### Ground and foundation

The owner and three agents worked on the development foundation. A measured iteration ran from
16:37 to about 17:21 UTC (0.73 h elapsed with parallel work). The shared build, CI and application work
overlap. No separate hours were captured for the earlier scaffolding.

| Package | Status | Evidence and remaining work |
|---|---|---|
| WP-001 | done (2026-12-27, about 0.17 h of this iteration) | SDK 11 solution, shared analyzers, version pins, lock files, executable Blazor app and D-63 build guard. An isolated test project built with legal references and failed with a reference from Client.Core to Persistence. The browser assembly dependency check runs in CI. |
| WP-002 | in progress | Locked Release build, fast and integration tests, CLI checks, browser and service jobs, transitive NuGet audit and digest-pinned SDK image publication. The startup set measured 2,956,524 compressed bytes on both platforms against 4,718,592, and 4,246,335 for x64 on 2026-12-30, of which cowlook itself is 1.2 MB. Both images migrate an empty database and become healthy, Arm64 under user-mode emulation. `scripts/release.sh` and the workflow `release` publish a version after it was installed and restored once; tried without publishing. Verify the hosted workflows, wire bytes, licence, secret, image and SBOM checks. |
| WP-003 | in progress | All five local services passed readiness, stop, repeat start and protocol tests. Three seeded accounts, read-only sharing, wildcard delivery and sender refusal work. `start` writes the missing password file of the database. Confirm on a new devcontainer. The role `cowlook` of the development database is still a superuser; the integration tests already use one that is not. |
| WP-004 | done (2026-12-27, about 0.4 h of agent time) | `scripts/mailcow-rig.sh` creates, starts, stops, updates and removes a complete mailcow in a disk image on the share, with nine test people and a mailbox of 50,000 messages. G1 is confirmed for both recipes, the update and the removal; the result is in 03. Open: a mailbox from an identity provider, which G2 needs. |
| WP-005 | done (2026-12-27) | G2, G3 and G6 are confirmed; the results are in 03. Open: a mailbox from an identity provider, the recovery page, and SOGo's compose window by hand. |
| WP-006 | in progress | G12 observations recorded in 03. Real Safari, nginx, the mail frame and G13 remain open. |
| WP-007 | in progress | G4 and G7 have results for the cells that decide the design (03). G5: only the Sieve extensions are recorded; watching, learning from Junk and delivery headers are open. |
| WP-008 | in progress | G9 has a result (03). G10 and G11 are open; the editor was built without G11 (08, row 17). |
| WP-101 | done (2026-12-27, about 0.6 h of agent time) | All keys of R1.0 with types, ranges, defaults and relations; `check-config` for server and broker with `--print` and `--strict`; every finding in one run with file and line; hints for misspelt keys; keys of later releases named with their release; secrets by file only and never printed; forwarded headers of trusted proxies; key ring on disk, optionally encrypted. 57 faulty examples, each refused with code, key and place. Deviations: the head of 12 lists what later packages bring (probes, `imap` in Development, log format). |
| WP-102 | done (2026-12-27, about 0.9 h of agent time, layering pass included) | PostgreSQL with migrations, seven tables, change counters, unit of work, owner filters, composite keys, `SystemScope` for jobs and the single-instance lock. The suite fails for an unscoped query in three ways: the filters return nothing, the statement check refuses it, and every repository method is attacked by another principal. Deviations: partial indexes and CHECKs are in the model (06, 11); columns that belong to later packages are left to them (06, head). |
| WP-103 | done (2026-12-27, about 0.4 h of agent time on top of the layering pass) | Request filter, sessions with end reasons, one problem format with trace id and retry hints, rate limits, settings document, start call with the state vector, OpenAPI document with a committed snapshot. The tests walk through the document: a new endpoint fails until filter, rate limit, foreign ids, repetition and problem codes are right. Deviations: see the head of 05 for the members that later packages reshape; the comparison with the last release starts with the first release. |
| WP-104 | done (2026-12-27) | `Cowlook.Providers.Mailcow/Api`: OAuth2 client and a closed list of API calls. After a refused key nothing is sent until the key file changes. Tested against a stand-in and the test server. |
| WP-105 | done except | `Cowlook.Server broker` runs the broker with its own directory `broker/`. All states of 00 §8.2 have a test, with a crash after the entry was added, a lost answer and a lost list. `app-password sweep` was tried on the real mailcow. Open: domain-permission groups in the sender list. |
| WP-106 | done except | Sign-in, both time limits, sweeper, sign-out, "sign out everywhere", `/signed-out` in English and German, audit log. Checked on the real mailcow for four mailboxes, one with a second factor. Open: the client address behind recipe a. Since 2027-01-01 people see where they are signed in, with browser and system in plain words, and can sign out single browsers. |

### Mail, rules and calendar, state of 2026-12-28

Checked against the light Dovecot, Radicale, a submission server that misbehaves on request, and the mailcow test server. Nobody has used it
with real mail, and nothing was measured on the reference devices.

| Package | Status | What exists, and what is missing |
|---|---|---|
| WP-107 | done except | `Cowlook.Providers.Imap`: two connections for each account in use, one queue by priority, reconnect with growing pauses. `Imap:MaxConnections` holds for all mailboxes together (04, 7), and a protocol trace without private content (04, 6.6). Missing: a test that restarts the mail server. |
| WP-108 | done (2026-12-27) | A back end of the type `imap` without TLS signs in with address and password. It exists in Development only; the fictional mailbox is gone. |
| WP-109 | done except | First run, changes, comparison, renumbered folders, a store that lost something, messages the server cannot read, folders that cannot be opened. Missing: recorded server histories, the first run measured with 50,000 messages. |
| WP-110 | done except | Windows, conversations, actions, event stream with the state vector first. Missing: `firstWindow` in the start call, the `reconnect` event, progress of the back-filling. |
| WP-111 | done except | One frame around all modules, services tested without a browser, live updates with reconnect and polling, one menu component that lies above everything and is used with keys. Failed reads are repeated twice and again when the connection is back. Missing: a command registry (D-37; commands are marks in the markup). |
| WP-112 | in progress | Shell, tokens, both themes, seven accent colours, two languages, phone width. Since 2027-01-01 an operator can give cowlook the colour, the logo and the help address of the organisation (`Ui:BrandColor`, `Ui:BrandingDirectory`, `Ui:SupportUrl`), without icons of their own for the browser tab. Missing: measured values and approved mock-ups (WP-010, Q52). |
| WP-113 | done except | `Cowlook.Rendering`, body endpoint, render pool with a share for each person, frame without scripts, proxied pictures after a permission; the hostile collection in three real browsers, each layer alone. Missing: budgets calibrated on real mail (SEC-1), markers for messages that failed before. |
| WP-114 | done except | Folder tree, virtual list, reading pane, arrow keys from message to message. Missing: G13 with 50,000 messages on the reference devices. |
| WP-115 | done except | Dry-run check and submission over a dialogue of cowlook's own. On mailcow one allowed and one refused address were tried through cowlook. Missing: every cell of the G6 matrix. |
| WP-116 | done except | Outbox that survives a restart, never sends twice by itself, keeps the draft after a refusal; one lock that is part of the version of the draft; recovery in every round; what is due within a day leaves after "Sign out everywhere". A message of unknown fate that turns up in the mailbox settles itself, a lost Sent copy can be stored again, and a waiting message sent now or at another time. Before signing out it asks when messages are still waiting. |
| WP-117 | done (2026-12-28) | A typed address inside a permission is sent, one outside is refused before sending; tested on mailcow. |
| WP-201 | done except | All actions on one or many rows, copying, undo of the last one, messages dragged to folders, a question before something is deleted for good, all messages of a list as a target with progress. Since 2027-01-01 on a phone or tablet a message in the list can be swiped to both sides, with a command of one's choice for each. Missing: a check that Junk reaches mailcow's learning (G5). |
| WP-202 | done except | New, rename, move by dialog or dragging, delete, empty, mark all as read, favourites with an order of their own; an order of the folders by hand (U2 7.2); folders renamed elsewhere keep their id; shared folders are read from the moment somebody opens them, and what is not allowed there is not offered (WP-506, tried on mailcow). Since 2027-01-01 categories stand among the favourites with colour and unread count, and folders, categories and people are put in order there by dragging or with "Move up" and "Move down". |
| WP-203 | done except | Conversations, date groups, five orders, one line for each message in compact, a pane that is there only while a message is open, filters, selection by range, context menu; the rows stay where they are while mail arrives above them, groups that close, conversations that open in the list, a button that leads to mail that arrived above. |
| WP-204 | done except | Words, conditions such as `from:` and `before:` in two languages, all folders or this one, whole messages through the mail server; earlier searches of the tab, people and conditions as suggestions, a form for the conditions, a notice when the server could not search; searches that stand among the folders under a name, with their number of unread messages; subfolders; marked words (U2, 4.4). Since 2026-12-30 messages are found by the names of their files, too. Measured on 2026-12-30 with the 50,000 messages of the test mailcow on the development machine, each the first time: a page of the list 10 ms, a search for words 85 to 130 ms, for the name of a file 40 to 70 ms, in whole messages at the mail server 1.3 s; the list is there 1.6 s after the page is loaded, a message 0.9 s after a click. Missing: the same on a small server. |
| WP-205 | done except | Three positions with sizes that can be dragged, attachments with one archive for all, a viewer for pictures, source, plain text, print, a window of its own, light card for coloured mail in dark mode with a switch, a warning for forged senders, leaving a mailing list, a card for every person named in a message, details with the header, a viewer for text files, all indicators of 10, 4.6, a question before programs and scripts are downloaded, messages on white in the dark theme by a setting. Since 2026-12-30 PDFs open in the browser, a link that pretends asks first, folders keep their order and a colour, and a message can be read aloud by a voice of the device. Since 2027-01-01 "Mark all as read" can be undone, and a line above a message says when it was answered or forwarded and opens what was sent. Missing: SEC-6 as a test with hostile files. |
| WP-206 | done | Permission once or for a sender, a list to take it back, proxy, outbound client that reaches public addresses only (SEC-4), eight pictures at once for one person and 32 for all. |
| WP-207 | done except | Dialog with search, theme, accent, language, time format, density, list, reading pane, when a message counts as read, what opens after a deletion, conversations, compose, categories, calendar, storage, keyboard, notifications; quick switches in a menu of the command bar, links to mailcow's own pages. Missing: final design. |
| WP-208 | done except | Editor of cowlook's own with toolbar, paste, pictures and tables whose rows and columns can be added and deleted, plain text; messages, signatures and templates can be written as HTML; pictures have sizes, words and a corner to drag. Missing: G11. The quoted text is cleaned and can be edited, so "leaves unchanged" does not hold (08, row 16). |
| WP-209 | done except | Saved 3 to 30 seconds after a change, conflict between two browsers, copy in Drafts for other devices with the hidden recipients, drafts of other programs continued with their files, a notice in Drafts for those that are in cowlook only. Since 2027-01-01 an account can have signatures for all its addresses, one for new messages and one for answers. |
| WP-210 | done | Chips, files, reply, reply all, forward, undo, several open drafts, send later, templates, reminder for a forgotten file. A refused recipient can be left out with one click, and a distribution list adds its members; recipients have a menu that moves them between the fields. A message can go on in a window of its own, and a file that does not fit is refused before it is uploaded. |
| WP-211 | done | Senders, signatures, default, reply address, the list of remembered addresses; the answer leaves from the address the message came to; patterns of addresses with a name, signatures and a Sent folder; pictures in signatures and templates; a warning for domains whose mail is not signed; senders the mail server no longer takes are marked and not offered. |
| WP-212 | done except | Contacts and directory, then people somebody wrote to, then senders of received mail; distribution lists with their members. Since 2026-12-30 temporary addresses of mailcow (02, 5.6) and people named with an @. Suggestions took 52 to 104 ms on 2026-12-30, with the senders of 50,000 messages and a directory of nine people. Missing: a large directory. |
| WP-213 | done except | The keys of Outlook for the common actions with an overview on `?` for every module, notifications of the browser, unread count in title and icon, notices of new mail inside of cowlook, F6 from region to region, a switch for single keys, renaming a folder with F2. The keys of Gmail can be chosen for mail (Q43). |
| WP-214 | done except | The browser journey runs through mail, writing, calendar, tasks and people in Chromium, Firefox and WebKit, takes the main views at 360 px and checks every state it photographs with the rules of WCAG 2.2 AA a program can check: clean in three engines, light and dark. Missing: a walk through everything by keyboard and with screen readers by people, real phones and touch. |
| WP-215 | done except | Caches by age, size and use, folders that are gone, files without a row, audit entries by age; a person can be removed with everything; a recreated mailbox starts empty; the disk guard. Missing: the durable data 30 days after a mailbox is gone, because the broker does not tell deleted from switched off. |
| WP-216 | done except | `status`, `healthcheck`, `version`, `account list`, `diagnose`, `account purge`, `session end`, `audit export`, `migrate`, `restore-finalize`; JSON log with a status line; `deploy/backup` with a rehearsed restore; `app-password sweep` and `check-config --probe`, both tried on the real mailcow with wrong secrets and a foreign certificate; log levels without a restart. A daily look at the tags of the image says when there is a newer version. `deploy/compose` with a daily backup and a restore on demand. The set-up asks, looks at the host, checks the connection and starts (02, 3.8 and 3.9), tried against mailcow. Since 2026-12-31 every service can have its own name and port, and cowlook can join a Docker network and finds mailcow's containers there by itself, or that of a reverse proxy. Since 2027-01-01 one cowlook can have several names (02, 3.5a), tried against mailcow. |
| WP-217 | in progress | Headers of every kind of answer, secrets searched in log, answers and database, the image proxy against inner addresses, random input for most parsers, two reviews by a second reader whose findings are repaired. Reports about the content policy arrive from three engines, and none of them runs or asks anything for the hostile collection. Dangerous interfaces are used only in files a test names. Missing: the criteria of 10, section 15 one by one. |
| WP-218 | done except | English and German everywhere, 12 or 24 hours, form of dates, time zone; accessibility as in WP-214. Missing: the walk-through by keyboard and with screen readers by people. |
| WP-219 | in progress | Guides for operators and for users in `../guides/`; the comparison with SOGo (02, 6) brought up to date. The guide for users is there in German too and is what "Help" shows. Open: load with many accounts (G8), a pilot, the guides read by somebody who has not built cowlook. |
| WP-301 | done (2026-12-27) | Model, generator and reader. Everything written is read back unchanged; fuzzing finds no crash. |
| WP-302 | done (2026-12-27) | ManageSieve client, tested with the light server and with mailcow. |
| WP-303 | done except | Conflict check, take-over with the former script, one previous version, audit of every new target. Since 2027-01-01 filters, reply, forwarding and signatures from SOGo become cowlook's own on request (02, 5.3a; 08, 10.5), tried with scripts and settings a real SOGo wrote. Missing: SOGo saving at the same time (G7), `Features:Rules`. |
| WP-304 | done except | Every condition and action can be made, saved and read back; a rule can start from a message, and blocking a sender grows one rule. Address fields suggest the same people as a message. Since 2027-01-01 a rule can give a message categories, and labels of SOGo's filters become categories at the take-over. Missing: component tests. |
| WP-305 | done except | Date range, another text for people outside, forwarding with a question before mail leaves. Spam still reaches Junk (G7). Since 2027-01-01 automatic replies can be written with formatting, without pictures. Missing: replies to mail for aliases tried on mailcow. |
| WP-306 | done except | The script follows folders renamed in cowlook within seconds; folders another program has renamed and changed addresses within 15 minutes while somebody is here. Missing: automated tests for the 15-minute look, for changed aliases and for a folder renamed elsewhere. |
| WP-401 | done (2026-12-28) | Rules, zones and four kinds of time in a library of cowlook's own (08, row 21), with its collection and random comparisons. |
| WP-402 | done (2026-12-28) | Untouched lines stay byte for byte; one occurrence, this and following, all. |
| WP-403 | done except | Client for calendars, tasks and address books with the SOGo dialect, checked with mailcow and Radicale; one engine compares calendars every minute and address books every five; address books are moved here from WP-212 and can be created. Missing: calendars of colleagues, directories over 5,000 entries and a change made on a real phone were not tried. |
| WP-404 | done except | Raw objects, items and occurrences for three years around today, window queries, changes in the event stream. Missing: the budget for a month across ten calendars was not measured. |
| WP-405 | done except | One occurrence, this and following, all; moves between calendars; conflicts merged by field; repeating a request is safe. A division of a series that was interrupted is finished by the next synchronisation. Missing: a check with a second real client. |
| WP-406 | done except | A search over the events of all calendars (U5 4.4); day with one to seven days, work week, week, month and agenda on a grid of cowlook's own (08, row 25), each calendar with hours of its own if somebody wants that (U5 4.1), light and dark, on phones. Since 2027-01-01 printing has a dialog with a preview: day, work week and week with their hours, month, or a list; the split view has no form on paper. Missing: G10, screen readers, the targets of U5, section 19: a week with 150 events takes 0.2 s instead of 0.15 on the development machine. |
| WP-407 | done except | Creating, moving and resizing by pointer, by keys and by "Change time"; panel beside the event; quick form. Tried against SOGo in the browser. Since 2027-01-01 events are moved, changed and drawn by touch after a long press; tried in Chromium with touch only, not on a real phone. |
| WP-408 | done except | Form, repetition with six patterns and three ends, attendees, scopes, questions about occurrences that differ, typed times with notes for the nights in which the clocks change. Since 2026-12-30 online meetings, categories, links, forwarding, and rooms booked at SOGo (02, 5.8). Missing: a series opened on a real phone. |
| WP-409 | done except | Colours, order, visibility, default, reminders for each calendar; calendars created, renamed, deleted; settings. The notice about web calendars leads to SOGo. Any colour can be chosen, with an example of an event in it. Since 2026-12-30 hours for each day, a second time zone, finer lines, the length of new events and breaks between them, a filter for categories. |
| WP-410 | done except | Card in mail with conflicts, three answers, replies and cancellations taken over when opened, protection against foreign organisers. Tried with SOGo in the browser between two people of the test server; a series that moves with its changed occurrences reaches its attendees through a second write (09, 10.1). An attendee can suggest another time in a message to the organiser, who takes it over with one click (09, 10.4a). Since 2026-12-30 somebody else can be sent (U5, 8.5a), and an answered invitation can go to the trash. Since 2027-01-01 an invitation can also be answered from the menu of the message list, if its card has nothing more to say. Missing: the complete G4 matrix through the interface. |
| WP-411 | done | Reminders of events and tasks in every module, snooze and dismiss for all browsers, a switch for the window, the agenda pane beside mail. Since 2026-12-30 also while no tab is open, cowlook as an application of the device, birthdays and holidays as calendars, and a calendar published at a secret address. |
| WP-412 | done except | To-do list and people, not in the first plan (U6). Since 2026-12-30 favourite people, duplicates that become one, and contacts out of the tables of other programs. Missing: what U6, section 5, lists. Tried with Radicale, and with mailcow for lists that two people share (U6, 2.8). |
| WP-220 | done except | Categories, snooze, sweep, blocking, ignored conversations, senders whose mail always moves, templates, quick steps, conditional formatting, a choice of the commands at hand, not in the first plan (U2, 8.15; U4, 12.7 to 12.10). Since 2026-12-30 clean-up every day, a page of the newsletters, following up a message with a task, and the spam filter of mailcow (02, 5.7), which was tried there. Missing: tried with the light servers only, not with mailcow or with SOGo beside it. |
| WP-502 | done except | For added mailboxes: servers without QRESYNC, CONDSTORE, IDLE, MOVE and UIDPLUS, STARTTLS for sending (04, 5.3); servers that keep every folder below the inbox, and usual folders with names in about 25 languages (04, 8.3); tried with Dovecot whose abilities were hidden. Missing: a provider in the Internet. |
| WP-504 | done except | Mailboxes of servers the operator has named: added, given another password, removed; accounts below each other, senders of all accounts, drafts that change the account, pages of the settings for each account (03, 10.2; 12, 4.5a). Tried with a second mailbox of the test mailcow over TLS and STARTTLS. Messages move and are copied between accounts (05, 5.6). Calendars, task lists and contacts of the other server come along if the operator has named their address (12, 4.5a); tried with Radicale and with the SOGo of the test mailcow. Events without attendees, tasks and contacts move between accounts too (09, 9.4a). Since 2026-12-30 mailcow can fetch the mail of an old mailbox (02, 5.9). Missing: OAuth for others than Outlook.com, servers with calendars and address books at different hosts, accounts the operator maps (03, 10.3). |
| WP-602, WP-603, WP-604 | done except | Mailboxes of Outlook.com beside the own one: consent, tokens, mail through IMAP and SMTP, calendars, contacts and Microsoft To Do through Microsoft Graph (13, section 0). Tried against stand-ins only. Missing: a try with a real account (WP-601), rules, automatic replies, signing in to cowlook with it. |
| WP-221 | done except | Library for S/MIME and OpenPGP, tried in both directions with `gpg` and `openssl`; own keys under a passphrase; keys of other people by file, from a message and from the directory of a domain; checking, decrypting (U2, 9.11), signing and encrypting (U3, 10.5), also for attached messages. Since 2026-12-30 also a hidden subject, separate copies for Bcc and a key directory of the server. Missing: a certificate of a real authority, a key directory in the Internet, a message to and from Outlook and Thunderbird. |
| WP-222 | done (2026-12-29) | mailcow's quarantine in the settings, not in the first plan (02, 5.5; U4, 12.6): list, preview as text, release and deletion, for the own mailbox and only if the operator allows it. Tried on mailcow. |
| WP-223 | done (2026-12-29) | `docker run … setup`: keys, questions, files and connection check out of the image alone (owner, 2026-12-29; 02, 3.9). Tried in a terminal against mailcow. |
| WP-224 | done except | DMARC reports (owner, 2027-01-02; 08, 12a; U4, 12.6d): an address, reading both forms of a report, numbers, a chart, senders, warnings with advice, a check of the DNS entry. Tried with made reports and the light servers. Missing: real reports in a mailcow, TLS-RPT, one page for all domains of a server. |

### Layering pass, 2026-12-27

The store, the server and the client core were rebuilt along `../architecture/14-layered-architecture.md` (D-126). The
in-memory database, the compatibility helpers of the context and the separate smoke program are gone; the checks of the
smoke program are ordinary tests now. Routes and successful answers keep their shape. What differs follows `05`: null members are
no longer written, an `accountId` that is no id gives 400 instead of 404, an unexpected failure has the code
`internal-error` of the catalogue instead of `server-error`, and the `title` of a problem is text instead of the code. 105 tests
and the browser journeys in Chromium, Firefox and WebKit pass, the latter against one server process.

### Store foundation and view settings, 2026-12-27

WP-102 is finished. The settings `leadingElement`, `previewLines`, `senderFirst` and the position of the reading pane were stored
without any effect; the mail page now follows them, and their defaults are those of `ui-04` 5.3 instead of `-1` and `hidden`.
`rowLayout` has no effect on purpose until the single-row template exists (after R1). 123 tests and the browser journeys in
three engines pass.

### Configuration, 2026-12-27

WP-101 and WP-103 are finished. 259 tests and the browser journeys in three engines pass. The tests of the configuration found a
real leak before anybody else could: `check-config --print` showed a password that somebody had written into the connection
string. Values that contain a secret are now concealed everywhere.

## M0 Ground and spikes

| ID | Package | Size | Needs | Documents | Requirements | Accepted when |
|---|---|---|---|---|---|---|
| WP-001 | Repository, solution, project-reference test, central versions, code style | M | - | 01, D-54, D-63 | REQ-ARCH-01, 02 | An empty application page loads; a forbidden reference fails the build |
| WP-002 | Continuous integration: build, fast tests, size budget, dependency check, image | M | 001 | 12, 10 | REQ-IMP-13 | Every change yields a tested image for amd64 and arm64 |
| WP-003 | `scripts/dev-services.sh`: PostgreSQL, pgAdmin, light mail stack with seeded mailboxes | M | - | 12 | REQ-IMP-13 | A fresh dev container starts everything without manual steps |
| WP-004 | Disposable mailcow test server (G1) | M | 003 | plan/03 | REQ-DEP-01 | G1 has a written result for setup, upgrade and removal |
| WP-005 | Spikes G2, G3, G6: sign-in, app password, send matrix | M | 004 | plan/03 | REQ-AUTH-01, REQ-ID-02 | Results written, decisions updated |
| WP-006 | Spikes G12, G13: browser reality, message-list prototype | M | 001 | plan/03 | REQ-UI-02, REQ-IMP-04 | Results written |
| WP-007 | Spikes G4, G5, G7: SOGo, server capabilities, filter scripts | M | 004 | plan/03 | REQ-CAL-02, REQ-UI-03 | Results written |
| WP-008 | Spikes G9, G10, G11: libraries, calendar surface, editor | M | 001, 003 | plan/03 | REQ-CAL-01, REQ-IMP-01 | Results written |
| WP-009 | Generators for mailboxes and calendars; hostile-mail collection; load of one large mailbox | M | 001, 003 | plan/04 | REQ-IMP-04 | 50,000-message mailbox on demand; load on the mail server written down |
| WP-010 | Capture session on a real Outlook account; mock-ups of mail, compose, calendar in light and dark | M | Q52 | U1, plan/03 | REQ-UI-01, 05 | Unmeasured values in U1 replaced; owner approved the mock-ups |

## M1 Walking line

| ID | Package | Size | Needs | Documents | Requirements | Accepted when |
|---|---|---|---|---|---|---|
| WP-101 | Configuration of R1.0, validation at start, check-only mode | M | 001 | 12 | REQ-AUTH-02, 03 | Every faulty example is refused with key and reason |
| WP-102 | Database foundation: context, migrations, account scope, change counters, tables of principals, accounts and sessions | M | 003, 101 | 06 | REQ-ARCH-04 | Isolation test fails for an unscoped query |
| WP-103 | API foundation: request filter, error model, settings document, start call | M | 102 | 05, 11 | REQ-ARCH-03, REQ-IMP-06 | Cross-site calls refused; settings readable and changeable |
| WP-104 | mailcow OAuth2 and administration-API clients with a stand-in server for tests | M | 001, 005 | 03 | REQ-AUTH-01 | Works against the stand-in and the test server |
| WP-105 | Broker process: redeems the sign-in, gate, app-password life cycle, clean-up, hourly check | L | 102, 104 | 00 §3, 03, D-102, D-103 | REQ-AUTH-01 | The server process never holds the key; every state survives a crash; a password change ends sessions |
| WP-106 | Sign-in, session, sign-out, "sign out everywhere", pages for refusals | M | 103, 105 | 03, D-104 | REQ-AUTH-01, REQ-DEP-01 | Second factor honoured; an administrator without mailbox gets an explanation, not a loop |
| WP-107 | IMAP adapter: connection owner, capabilities, supervision, reconnect | L | 007, 008, 102 | 04 | REQ-CONN-01, REQ-ARCH-04 | Survives a mail-server restart; never exceeds its connections |
| WP-108 | Plain sign-in form and in-memory password for development and tests only | S | 103, 107 | D-97 | REQ-AUTH-01 | Refused outside the development environment |
| WP-109 | Synchronisation: folders, first run, changes, reconcile, incarnation check | L | 009, 107 | 04 | REQ-ARCH-04, REQ-IMP-05 | Recorded server histories replay correctly; first-run budget met |
| WP-110 | Message window and event stream | M | 103, 109 | 05, D-74, D-107 | REQ-ARCH-03, REQ-IMP-05 | After any number of missed events the client shows the true state |
| WP-111 | Client foundation: start-up, stores, event handling, command registry, messages to the user | L | 110 | 11 | REQ-ARCH-01 | Stores tested without a browser; reconnect works |
| WP-112 | Shell, design tokens, light and dark theme | M | 006, 010, 111 | U1 | REQ-UI-01, 05 | Matches the approved mock-ups; no literal colour in styles |
| WP-113 | Rendering pipeline, body endpoint, mail frame, blocked remote content | L | 006, 009, 110, 111 | 10 | REQ-IMP-04 | Hostile-mail collection runs no script and causes no foreign request in three browsers |
| WP-114 | First folder pane, message list, reading pane (read only) | L | 112, 113 | U2 | REQ-UI-02 | Smooth scrolling through 50,000 messages; keyboard works |
| WP-115 | SMTP adapter and sender check | M | 005, 107 | 07 | REQ-ID-02 | The check agrees with the recorded G6 matrix in every cell |
| WP-116 | Outbox: stages, Sent copy, unknown outcome, pending message keeps its credential | L | 105, 115 | 07, D-105, D-108 | REQ-IMP-01 | Cutting the connection at every stage never sends twice silently and never loses the message |
| WP-117 | **Plain compose window with typed From address** | M | 114, 116 | U3, D-101, D-106 | REQ-ID-02, REQ-IMP-01 | A never-configured address inside a permission is sent; outside it the refusal comes before sending |
| WP-118 | Isolation tests generated from the API description; secret-leak test | M | 110 | 10, plan/04 | REQ-IMP-04 | A new endpoint without isolation test fails the build |
| WP-119 | Compose project, set-up script, proxy recipes, connection check | M | 002, 106 | 02, 12 | REQ-DEP-01, REQ-IMP-12 | A mailcow administrator who has not seen it before finishes within 60 minutes |

## M2 Mail: delivery R1.0

| ID | Package | Size | Needs | Documents | Requirements | Accepted when |
|---|---|---|---|---|---|---|
| WP-201 | Flags, move, delete, archive, junk, pins; undo; actions on many messages | L | 114 | 04, U2 | REQ-IMP-02 | The list never keeps a state the server refused; junk reaches mailcow's learning |
| WP-202 | Folder actions, favourites, shared mailboxes in the pane | M | 201 | U2 | REQ-IMP-02 | Everything possible by dragging is possible without |
| WP-203 | Conversations, date groups, sorting, filters, selection | L | 201 | U2, 04 | REQ-UI-02, 04 | Group headers stay in place while mail arrives |
| WP-204 | Search | M | 203 | 06, 04, U2 | REQ-IMP-03 | First hits within a second; later hits never move visible rows |
| WP-205 | Reading pane: positions, all actions, attachments, dark bodies with switch, details, print | L | 201, SEC-6 | U2, 10, D-113 | REQ-UI-02, 04, 05 | Dark reading of the message collection; one click shows the original |
| WP-206 | Remote images: allow-list, proxy, protected outbound client | M | 113, SEC-4 | 10, D-112 | REQ-IMP-04 | Outbound tests pass |
| WP-207 | Settings dialog and all view settings, density, quick switches | M | 203 | U4 | REQ-UI-04, 05, REQ-IMP-06 | A setting made in one browser is active in the next |
| WP-208 | Editor engine, toolbar, paste, inline images | L | 008, 111 | 11, U3 | REQ-IMP-01 | Untouched quoted text leaves unchanged; no dark colours are sent |
| WP-209 | Drafts: storage, autosave, copy in the mailbox, conflicts | M | 110, 116 | 05, 07, U3 | REQ-IMP-01 | Closing the browser loses at most one autosave interval |
| WP-210 | Full compose: recipients, attachments, reply and forward, undo send | L | 208, 209 | U3 | REQ-IMP-01 | Reply, reply all and forward reach the right people with the right attachments |
| WP-211 | Identities, signatures, default and reply address | M | 117, 207, 210 | 07, U3, U4 | REQ-ID-01, 02 | A reply to a message received at an alias or catch-all address leaves from that address |
| WP-212 | Recipient suggestions from sent mail and address books | M | 210 | 09, U3 | REQ-IMP-07 | Suggestions within 100 ms |
| WP-213 | Keyboard, notifications, unread count in the title | S | 203 | U2 | REQ-IMP-15 | Every command reachable by keyboard |
| WP-214 | Phone layout for reading and answering (*should*) | M | 210 | U2, U3 | REQ-IMP-16 | Usable at 360 px width |
| WP-215 | Retention, purge, removal of a principal, disk-space guard | M | 109 | 06, D-116 | REQ-IMP-13 | A recreated mailbox never shows old data; a full disk stops caching, not mail |
| WP-216 | Operations: status, logs, operator commands, backup and restore, version notice | M | 106, 215 | 12 | REQ-IMP-13 | A restore rehearsal recovers all durable data |
| WP-217 | Security test plan for mail, fuzzing, header check, outside look | M | 210 | 10 | REQ-IMP-04 | No open finding above low. **Must be done before the first pilot user** |
| WP-218 | German, language and time settings; accessibility review | M | 213 | U1, D-41 | REQ-IMP-14, 15 | No untranslated text; journeys done with keyboard and screen reader |
| WP-219 | Load with many accounts (rest of G8), guide for operators and users, SOGo parity statement, pilot | M | 216, 217 | 02, plan/04 | REQ-IMP-11, 12, REQ-UI-01 | Exit criteria of M2; every SOGo function marked keep, replace or drop |
| WP-220 | Comfort beyond the plan: categories, snooze, sweep, blocking, templates, quick steps, conditional formatting | M | 203, 304 | U2, 8.15 | - | Labels and snoozed messages look right in another program |
| WP-221 | Signed and encrypted mail with S/MIME and OpenPGP: read, then write (owner, 2026-12-28) | L | 205, 210 | U2, 9.11 | - | A message of `gpg` and one of `openssl` open; one of cowlook opens in both |
| WP-222 | mailcow's quarantine in the settings (**today** built, 02, 5.5) | S | 207 | 02, U4 | REQ-UI-04 | Nobody can see, release or delete a message of somebody else |
| WP-223 | Set-up inside the image: `docker run … setup` (owner, 2026-12-29; **today** built, 02, 3.9) | M | 002, 216 | 02, 12 | REQ-DEP-01 | It ends only when every connection works, and what it wrote starts |
| WP-224 | DMARC reports: read, counted, explained (owner, 2027-01-02; **today** built, 08, 12a) | M | 116, 207 | 08, U4 | REQ-UI-04 | A hostile report does no harm, a forged one counts for nothing, and nobody sees the numbers of somebody else |

## M3 Rules: delivery R1.1

| ID | Package | Size | Needs | Documents | Requirements | Accepted when |
|---|---|---|---|---|---|---|
| WP-301 | Rule model, generator and reader of cowlook's own format | M | 001 | 08 | REQ-UI-03 | Everything written is read back unchanged; fuzzing finds no crash |
| WP-302 | ManageSieve client | M | 105 | 08 | REQ-UI-03 | Works against the light stack and mailcow |
| WP-303 | Reading and writing with conflict check; take-over that keeps the old script running | M | 007, 211, 301, 302 | 08, D-109 | REQ-UI-03 | A change made by another program before the save is detected; the old script still works |
| WP-304 | Rules page and editor | L | 207, 303 | U4 | REQ-UI-03 | Every offered condition and action can be created, saved and read back |
| WP-305 | Automatic replies and forwarding | M | 303 | 08, U4 | REQ-IMP-10 | Date range works; mailcow's spam filing still works |
| WP-306 | Script follows renamed folders and changed aliases | S | 202, 303 | 08 | REQ-UI-03 | A rule survives the renaming of its folder |

## M4 Calendar: delivery R1.2

| ID | Package | Size | Needs | Documents | Requirements | Accepted when |
|---|---|---|---|---|---|---|
| WP-401 | Date, recurrence and zone library with its test collection | L | 008 | 09 | REQ-CAL-01 | Test collection passes |
| WP-402 | iCalendar line model and patcher | M | 001 | 09 | REQ-IMP-08 | Untouched lines stay identical byte for byte |
| WP-403 | DAV client, SOGo dialect, calendar synchronisation; address books moved here from WP-212 if not yet built | L | 007, 105, 109 | 09 | REQ-CAL-02 | A change on a phone appears within one interval |
| WP-404 | Event store and window queries | M | 401, 402, 403 | 09, 05, 06 | REQ-CAL-02 | A month across ten calendars answers within budget |
| WP-405 | Changing events: series, single occurrences, conflicts, recovery | L | 404 | 09, 05 | REQ-IMP-08 | This, following and all occurrences checked with a second client |
| WP-406 | Calendar surface: day, work week, week, month, agenda; dark mode | L | 111, 404 | U5, D-110 | REQ-CAL-01 | Appearance rules of U5; targets on the reference device |
| WP-407 | Creating, moving, resizing; alternatives without dragging; peek card | M | 405, 406 | U5 | REQ-IMP-08, 15 | Everything possible with the mouse is possible without |
| WP-408 | Event form and recurrence editor | L | 405, 406 | U5 | REQ-IMP-08 | Series created here open correctly on a phone |
| WP-409 | Calendar list, colours, visibility, calendar settings | M | 207, 406 | U5, U4 | REQ-CAL-02 | Colours follow the user between browsers |
| WP-410 | Invitations: card in mail, answering, replies and cancellations when opened | L | 205, 405 | 09, U5, D-27, D-111 | REQ-IMP-09 | No duplicate and no missing mail in the G4 matrix |
| WP-411 | Reminders; agenda pane in mail (*should*) | M | 406 | 09, U5 | REQ-IMP-08 | Snooze and dismiss apply to all open browsers |
| WP-412 | To-do list and people, beyond the plan | L | 403, 405 | U6 | REQ-IMP-07, 11 | Criteria of U6, section 6 |

## M5 and M6 (outline)

WP-601 to WP-604 apply to personal Outlook.com accounts only (Q4).

| ID | Package | Size | Needs | Documents | Requirements |
|---|---|---|---|---|---|
| WP-501 | Prefer OAuth (Q1), evaluate protected fallback only where required, throttling and client address | L | R1 | 03 | REQ-AUTH-01, REQ-CONN-01 |
| WP-502 | Other IMAP servers: capabilities, slower synchronisation paths | M | 501 | 04 | REQ-CONN-01 |
| WP-503 | Other calendar and address servers (**today**: calendars of other servers beside those of the account, 09, 12.1; missing: address books, and another server in place of the account's own); invitation mail sent by cowlook | L | 501 | 09, D-27 | REQ-CAL-02, REQ-IMP-09 |
| WP-504 | Several accounts per person with linking, stacked account sections, From field and calendars side by side | L | 502 | 03, U2, U5 | REQ-CONN-03 |
| WP-505 | Improvements left out of R1 (D-114): sender lists, categories, colour mapping, run rule now (**today** built, 08, 12), subscribed (**today** built, 09, 12.1) and shared calendars (**today** built, WP-506), import of a file (**today** built, 09, 12.2), own calendar surface | L | R1 | 08, 09, 10, U2, U4, U5 | REQ-UI-03, 05 |
| WP-506 | Sharing of mail folders, calendars, to-do lists and address books (owner, 2026-12-28; **today** built, U2 7.8, U5 11.8, U6 2.8 and 3.6, tried on mailcow with two people; busy times of attendees in the event form, 09, 10.6) | M | 303, 409 | 04, 05, 09, U2, U5 | REQ-IMP-11 | Two people of one mailcow work in one calendar, one list and one folder |
| WP-590 | Variant inside mailcow's Compose project, only on demand | L | 503 | 02, 03, D-118 | REQ-DEP-01 |
| WP-601 | Spikes SG-1 to SG-10 | M | R2 | 13 | REQ-CONN-02 |
| WP-602 | Microsoft sign-in, consent, tokens | L | 601 | 13 | REQ-CONN-02 |
| WP-603 | Microsoft mail, sending, rules, automatic replies | L | 602 | 13 | REQ-CONN-02 |
| WP-604 | Microsoft calendar and contacts | L | 602 | 13 | REQ-CONN-02, REQ-CAL-02 |
