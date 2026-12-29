# 05 - Risk register

> cowlook | plan | 2026-12-27 | status: draft v2, after the independent review

Likelihood and impact: H, M, L. "Retired by" names the point after which the risk is known or gone.

## 1. Risks that can change the plan

| # | Risk | L | I | Countermeasure | Retired by |
|---|---|---|---|---|---|
| R-01 | mailcow's sign-in or its API behaves differently from its source, or a pending second-factor set-up can be skipped | M | H | Sequence read from source, tried first in M0; stop rule in the roadmap | G2, G3 |
| R-02 | SOGo sends invitation mail that cowlook cannot control: duplicates or missing mail | M | H | Scheduling mode per back end; full matrix before the calendar is built | G4 |
| R-03 | Something comparable exists or appears: `jr551/mailcow-rest-api` (Outlook skin for mailcow, small), Bulwark (large, with a gateway for ordinary mail servers), Roundcube with typed sender addresses, SOGo 6 (alpha) | M | H | Owner chose to build (Q56). Review at milestones under roadmap section 4 | every milestone |
| R-04 | WebAssembly is too slow for long lists or the calendar | M | H | Windowed data, plain HTML on hot paths, prototypes before building; fallback engine for the calendar | G10, G12, M1 |
| R-05 | The scope is too large for one builder | H | H | Reduced first release in three deliveries; time per package written down; decision point with the owner after M1 | M1 |

## 2. Security

| # | Risk | L | I | Countermeasure | Retired by |
|---|---|---|---|---|---|
| R-06 | Hostile mail runs script in the application | M | H | Three independent layers (D-45), corpus in continuous integration, fast update lane for the parsing libraries | continuous |
| R-07 | cowlook's server is compromised by hostile mail | L | H | The key for mailcow's administration lives in another process that only acts on a fresh sign-in (D-102); hardened container; what remains: mailboxes with a current session, and unauthenticated mail submission if cowlook runs on the mailcow host | stays |
| R-08 | A mistake in account scoping shows someone else's mail | L | H | Scoped data access, generated isolation test per endpoint | continuous |
| R-09 | Requests forged through the image proxy or calendar subscriptions reach internal services | M | M | One hardened client (D-47); side-by-side is not on mailcow's network | M1 |
| R-10 | A mailbox is deleted and recreated; the new owner sees old data | L | H | Check at every sign-in before anything is served (D-17, D-67) | M1 test |
| R-11 | Wildcard sending is used to impersonate colleagues | M | M | Only within mailcow's permissions, audit entry, optional header that names the real sender | stays |

## 3. Technology

| # | Risk | L | I | Countermeasure | Retired by |
|---|---|---|---|---|---|
| R-12 | mailcow's monthly updates break an interface cowlook uses | M | M | Documented interfaces in the default variant; nightly test against mailcow's current state; tested versions listed | continuous |
| R-23 | One person maintains cowlook: monthly mailcow releases, security updates of the parsing libraries, breaking changes in a young component library | H | M | Automatic dependency checks, version notice for installations, honest statement of support in the guide | stays |
| R-24 | cowlook fills the disk or loads the mail server of the mailcow host | M | H | Free-space guard, previews for the newest pages only, load of a large mailbox measured in M0 (D-116) | G8 |
| R-25 | SOGo 6 replaces the calendar interface the calendar half rests on | M | M | Calendar provider behind an interface; checked at every milestone | open |
| R-13 | cowlook uses up mail-server connections, SOGo's workers or, through password checks on every calendar request, mailcow's processor | M | H | Caps per account and in total, activity-based connections, calendar polling slowed while no calendar is visible, tuning notes | G4, G8 |
| R-14 | Young libraries: .NET 11, the Fluent component library, the mail library's new major version | M | M | Exact versions, wrappers around volatile parts, planned upgrades | continuous |
| R-15 | Rules written by cowlook interfere with mailcow's spam filing, or replace a user's SOGo filters unnoticed | M | M | Guard section, confirmation before take-over, old script keeps running | G7 |
| R-16 | Recurring events or time zones are wrong | M | H | Fixture suite first, original data kept untouched, server-side expansion only | G9, M4 |
| R-17 | The editor damages quoted mail | M | M | Quoted original stays an opaque block | G11 |
| R-18 | A send with unknown outcome is lost or doubled | L | M | Staged queue, no automatic repeat, clear message to the user | M2 tests |

## 4. Project

| # | Risk | L | I | Countermeasure | Retired by |
|---|---|---|---|---|---|
| R-19 | The plan rests on source reading; live behaviour differs | H | M | Independent verification pass, thirteen spikes before building | M0 |
| R-20 | Outlook's interface keeps changing | H | L | Reference frozen at December 2026 | decided |
| R-21 | Trademark or trade-dress objections; contamination by copyleft code | L | H | Own name and artwork, clean-room rule, legal advice before publication | before publication |
| R-22 | Side-by-side sign-in feels worse than SOGo today, because of the confirmation page | M | M | Measured in G2; optional redirect after the mailcow login; in-stack variant without it | G2 |
