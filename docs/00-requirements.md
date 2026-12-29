# 00 — Requirements analysis

> cowlook · 2026-12-27 · status: **draft v2; your questions are in `plan/06-open-questions.md`**

This document turns the original request into numbered, testable requirements. Everything else in
`/home/vscode/docs` (research, architecture, plan) refers back to the IDs defined here.

## 1. The request, verbatim

> Analyse and plan, a replacement webUI build upon a blazor webassembly UI and an aspcore server as
> the middleman. Multiple Imap or outlook mail servers should be able to be connected, baseline is
> however to be installed as a sogo replacement for the mailcow mailserver suite. The auth should be
> passed though to the configuration files configured mailservers, no UI needed. Replicate the look
> and feel of outlook.com including mail and folderview for mail, with the rules options and viewing
> settings. Next to it should be outlooks calender UI using one or many calenders from the connection
> mail servers. The server should aggregate and provide a single unified api with the backend
> handling sync. Important also the webUi should allow a dark mode and settings for sending from
> multiple different identities including wildcard identities (send as any).

## 2. The product in one paragraph

**cowlook** is a self-hosted web client for mail and calendar. A Blazor WebAssembly application in
the browser talks to exactly one thing: the cowlook server (ASP.NET Core). That server is the
middleman. It connects to one or more mail back ends (IMAP servers, Microsoft "Outlook" servers),
keeps a synchronised copy of what the UI needs, and exposes a single unified API in which several
accounts and calendars appear side by side. The first-class deployment target is mailcow, where
cowlook takes over the role SOGo plays today. The user interface follows the layout and behaviour of
outlook.com: folder pane, message list, reading pane, rules, view settings, a calendar module, dark
mode, and sending from several identities including wildcard ones.

## 3. Stated requirements

Priority uses MoSCoW. Everything the request states explicitly is a **Must**; "baseline" and
"important" in the request are read as emphasis, not as a ranking between Musts.

### 3.1 Architecture

| ID | Requirement | Source phrase |
|---|---|---|
| REQ-ARCH-01 | The user interface is a Blazor WebAssembly application. | "build upon a blazor webassembly UI" |
| REQ-ARCH-02 | An ASP.NET Core server sits between browser and mail servers. The browser never speaks a mail protocol and never holds mail-server credentials. | "an aspcore server as the middleman" |
| REQ-ARCH-03 | The server exposes **one** unified API covering all connected back ends; the client does not need to know which protocol a given account uses. | "aggregate and provide a single unified api" |
| REQ-ARCH-04 | Synchronisation with the mail servers is done by the server, not by the browser. | "with the backend handling sync" |

### 3.2 Connectivity

| ID | Requirement | Source phrase |
|---|---|---|
| REQ-CONN-01 | IMAP servers can be connected (with the companion protocols needed to be useful: SMTP submission, and where available ManageSieve and CalDAV/CardDAV). | "Multiple Imap ... mail servers" |
| REQ-CONN-02 | "Outlook" mail servers can be connected. | "or outlook mail servers" |
| REQ-CONN-03 | More than one server can be connected at the same time, and their content is aggregated. | "Multiple ... should be able to be connected"; "aggregate" |

### 3.3 Deployment

| ID | Requirement | Source phrase |
|---|---|---|
| REQ-DEP-01 | cowlook installs into a mailcow-dockerized system as the replacement for SOGo. This is the baseline deployment; it must work without any other mail server being configured. | "baseline is however to be installed as a sogo replacement for the mailcow mailserver suite" |

### 3.4 Authentication and configuration

| ID | Requirement | Source phrase |
|---|---|---|
| REQ-AUTH-01 | Authentication is passed through to the mail servers. cowlook does not keep its own password database. | "The auth should be passed though to the ... mailservers" |
| REQ-AUTH-02 | The mail servers are defined in configuration files. | "the configuration files configured mailservers" |
| REQ-AUTH-03 | No user interface is needed for that configuration. | "no UI needed" |

### 3.5 Mail user interface

| ID | Requirement | Source phrase |
|---|---|---|
| REQ-UI-01 | Look and feel replicate outlook.com. | "Replicate the look and feel of outlook.com" |
| REQ-UI-02 | Mail view (message list and reading) and folder view. | "including mail and folderview for mail" |
| REQ-UI-03 | Rules options: the user can view, create, edit, order, enable/disable and delete mail rules in the style of Outlook's rules settings. | "with the rules options" |
| REQ-UI-04 | Viewing settings: Outlook's view options (layout, reading pane, density, conversation view, sorting/filtering and related). | "and viewing settings" |
| REQ-UI-05 | Dark mode. | "the webUi should allow a dark mode" |

### 3.6 Calendar

| ID | Requirement | Source phrase |
|---|---|---|
| REQ-CAL-01 | A calendar module in the style of Outlook's calendar sits next to mail in the same application. | "Next to it should be outlooks calender UI" |
| REQ-CAL-02 | It shows one or many calendars, taken from the connected mail servers. | "using one or many calenders from the connection mail servers" |

### 3.7 Identities

| ID | Requirement | Source phrase |
|---|---|---|
| REQ-ID-01 | Settings let a user send from several different identities. | "settings for sending from multiple different identities" |
| REQ-ID-02 | Wildcard identities are supported: a user who is permitted to "send as any" address can pick an arbitrary sender address covered by that permission. | "including wildcard identities (send as any)" |

## 4. Implied requirements

None of these are in the request, but the stated requirements cannot be met without them, or a
product "like outlook.com" that "replaces SOGo" would be visibly broken without them. Each needs a
conscious scope decision in the plan rather than silent omission.

| ID | Requirement | Why it is implied | Proposed priority |
|---|---|---|---|
| REQ-IMP-01 | Compose, reply, reply-all, forward, drafts, attachments, sending. | Identities (REQ-ID-*) only matter when sending. | Must |
| REQ-IMP-02 | Message actions: read/unread, flag, move, delete, archive, junk; folder create/rename/delete. | REQ-UI-02 "mail and folder view" in the Outlook sense. | Must |
| REQ-IMP-03 | Search. | Core of the Outlook mail experience. | Must |
| REQ-IMP-04 | Safe rendering of HTML mail (sanitising, isolation, remote-content blocking). | A webmail that renders hostile HTML is an account-takeover vector. | Must |
| REQ-IMP-05 | Near-real-time arrival of new mail in the UI. | "backend handling sync" has no value if the UI must be refreshed manually. | Must |
| REQ-IMP-06 | Per-user settings stored on the server (view settings, identities, signatures, theme). | REQ-UI-04, REQ-UI-05, REQ-ID-01 need persistence that follows the user between browsers. | Must |
| REQ-IMP-07 | Recipient auto-complete, hence some notion of contacts. | Compose without suggestions is far from the Outlook feel; SOGo also provides address books. | Should |
| REQ-IMP-08 | Calendar editing (create/change/delete events, recurrence, reminders), not only display. | "outlooks calender UI" — Outlook's calendar is an editor. | Must |
| REQ-IMP-09 | Meeting invitations: show them in mail, respond, keep the calendar consistent. | The seam between the two modules; SOGo does it today. | Should |
| REQ-IMP-10 | Auto-reply (out of office) and forwarding settings. | Live beside Rules in Outlook's settings and in SOGo's preferences; same server mechanism. | Should |
| REQ-IMP-11 | Feature parity statement against SOGo: for every SOGo capability mailcow users have today, an explicit keep / replace / drop decision. | REQ-DEP-01 "replacement". | Must (the statement), individual features vary |
| REQ-IMP-12 | Installation that survives mailcow updates and can be rolled back to SOGo. | REQ-DEP-01; mailcow is updated by a script that rewrites tracked files. | Must |
| REQ-IMP-13 | Operations basics: container image, health check, structured logs, backup/restore story, configuration validation at start. | Self-hosted server product. | Must |
| REQ-IMP-14 | Localisation-ready UI (English first; German as second language is an assumption, see §5). | Outlook.com is localised; mailcow's audience is international. | Should |
| REQ-IMP-15 | Keyboard operation and baseline accessibility. | Part of "look and feel"; cheap early, expensive late. | Should |
| REQ-IMP-16 | Usable on narrow screens (responsive layout). | Responsive mail from the first release (Q10). | Must |

## 5. Interpretations and assumptions

The request is short and several phrases admit more than one reading. Each entry states the
readings, the one this plan adopts, and what changes if the other one was meant.

### A1 — "The auth should be passed through to the configuration-files-configured mail servers, no UI needed"

- **Reading (i):** servers are declared in configuration files; there is no admin UI and no
  "add account" wizard. Users sign in with their mail credentials, which cowlook checks by
  logging in to the configured server. A sign-in form still exists.
- **Reading (ii):** no sign-in UI either — cowlook trusts a session established elsewhere
  (in mailcow: the mailcow UI login, exactly as SOGo is entered today).
- **Adopted (owner decisions of 2026-12-26):** *server and account configuration is file-only for
  every back end* (REQ-AUTH-02/03). For mailcow, cowlook is pointed at the mailcow server and that
  server is the authentication provider: the user signs in on mailcow's own login (reached through
  mailcow's OAuth2 flow), never on a cowlook password form, and cowlook keeps only temporary
  authentication material. For additional servers in R2, prefer OAuth where supported (Q1).
  Decide the fallback per provider before implementing credential storage.

### A2 — Accounts on multiple servers

The account model and API support multiple accounts. R1 starts with one mailcow server.
R2 adds other servers, with one account below the next in the folder pane (Q51).

### A3 — Microsoft provider

R3 targets personal Outlook.com accounts only (Q4), using delegated OAuth and Microsoft Graph.
Corporate or on-premises Exchange is outside the requested provider scope.

### A4 — "SOGo replacement"

- **Reading (i):** replace SOGo's **web interface**. The SOGo container may keep running without a
  visible UI as the calendar/contacts store and as the CalDAV/CardDAV/ActiveSync server that phones
  and desktop clients use.
- **Reading (ii):** remove SOGo **entirely**. cowlook then has to own calendar and contact data and
  serve it to external clients, and ActiveSync disappears.
- **Adopted:** reading (i) for the first release. Research reports 01, 05 and 08 agree that SOGo is
  mailcow's only CalDAV/CardDAV/ActiveSync server and that switching it off is unsupported upstream;
  full removal stays possible later behind the provider interface (decision D-01). **See Q2.**

### A5 — "rules options"

- **Adopted:** Outlook's *Settings → Mail → Rules* experience: named rules, conditions, actions,
  exceptions, ordering, "stop processing more rules", enable/disable. Rules execute on the mail
  server (Sieve on mailcow; message rules on Microsoft). Auto-reply and forwarding are neighbouring
  features (REQ-IMP-10), not part of the Must.

### A6 — "viewing settings"

- **Adopted:** Outlook's *View* tab and *Settings → Mail → Layout*: reading-pane position, density,
  conversation versus individual messages, message-list preview/sender-image options, sort and
  filter, folder-pane visibility, plus the theme (REQ-UI-05).

### A7 — "wildcard identities (send as any)"

- **Owner clarification (2026-12-26):** the requirement comes from a concrete gap — SOGo does not let
  a user send from an arbitrary address even when mailcow's sender permission allows it. Making that
  work, easily, is the requirement.
- **Adopted:** two layers. (1) The *server* decides what a mailbox may send as; mailcow expresses
  this as a sender ACL that can contain whole-domain wildcards. cowlook discovers these grants.
  (2) The *user* manages identities: fixed ones (name, address, signature, reply-to) and wildcard
  ones where the address — or its local part — is typed freely at compose time and validated
  against the grant. "Send as any" without any server-side grant is not offered, because the mail
  server would reject it.

### A8 — "calendars from the connected mail servers"

- **Adopted:** each back end may contribute calendars through its native calendar protocol:
  CalDAV for mailcow and for generic servers that declare a CalDAV endpoint in the configuration,
  Microsoft Graph for Microsoft accounts. An IMAP-only server contributes no calendar.

### A9 — Other assumptions

| # | Assumption | Basis |
|---|---|---|
| A9.1 | .NET 11 for client and server. | Dev container image `dotnet:11.0`, SDK 11.0.100. |
| A9.2 | PostgreSQL is the server's database. | Dev container forwards 5432 and a pgAdmin port. |
| A9.3 | Styles are authored in SCSS; UI strings live in RESX files. | Dev container ships a Sass and a RESX editor extension. |
| A9.4 | Runtime data and configuration live under `/opt/cowlook` in development. | Dev container start-up command prepares it. |
| A9.5 | A `scripts/dev-services.sh` script starts development services; it does not exist yet and is part of the plan. | Dev container start-up command calls it. |
| A9.6 | First UI languages: English and German. | mailcow's own documentation set is English + German; not stated by the owner. |
| A9.7 | One cowlook instance serves one mailcow installation; horizontal scale-out is not a v1 goal. | Typical mailcow deployments are single-host. |
| A9.8 | The product uses its own name and visuals; Microsoft names, logos and proprietary fonts are not copied. The open Fluent 2 design system supplies the look. | "look and feel" is about layout and behaviour. |

## 6. Proposed non-goals for v1

Listed so that their absence is a decision, not an accident. Each can be promoted later.

- Tasks / To Do, notes, journal.
- Microsoft-service features of outlook.com: Copilot, Teams/Skype meetings, Groups, OneDrive pickers, ads, Microsoft 365 app launcher.
- Mobile apps and ActiveSync server functionality inside cowlook.
- End-to-end encryption authoring (S/MIME, OpenPGP) beyond showing signature status.
- Administration UI for servers, users or domains (mailcow's own UI remains the admin surface).
- Offline use.

## 7. Open questions for the product owner

The questions, with defaults and your answers so far, are in `plan/06-open-questions.md`. Q-numbers used anywhere in the
documents refer to that file.

### 7.1 Owner statements recorded on 2026-12-26

1. **SOGo.** Keeping SOGo running is fine: "we run alongside it as a separate docker container completely
   and use the api to connect to it." cowlook is its own container; it reaches SOGo's calendar and
   contact data through SOGo's API (CalDAV/CardDAV). (Answers Q2; decision D-01.)
2. **Authentication.** Arriving signed in from the mailcow login with a server-side trust credential is
   fine. "The idea is to point towards a mailcow server and then use that as an auth provider and store
   the temporary auth tokens." In requirement terms: a back end is declared by pointing the
   configuration file at a mailcow server; that server decides who may sign in; cowlook stores nothing
   about users but temporary authentication material. One permanent secret is unavoidable: to create temporary app
   passwords cowlook needs a key for mailcow's administration, and mailcow has no key with fewer rights. It is kept
   in a separate process (decision D-102). (Answers Q11; sharpens REQ-AUTH-01/02; decisions D-10, D-57.)
3. **Wildcard identities.** REQ-ID-02 is first of all a statement about user experience: "sogo today
   does not allow sending from any mailbox even when those settings are activated." cowlook must make
   sending from any address covered by a mailcow sender permission work, directly from the compose
   window. That this capability exists on mailcow only is acceptable. (Clarifies Q5; decision D-21.)
   Confirmed from SOGo's source by the verification pass: the compose window accepts only addresses
   from a fixed list, and mailcow's domain-wide permissions never reach that list. The only way
   round is to create one identity per exact address in SOGo's preferences beforehand.
4. **Attachment to mailcow.** "side-by-side as the default": cowlook runs in its own Compose project,
   is pointed at the mailcow server's address, signs users in through mailcow's OAuth2 login and works
   with temporary app passwords it creates through mailcow's API. The in-stack variant (containers in
   mailcow's Compose project, users arrive signed in) remains supported. (Answers Q15; decisions D-04,
   D-10, D-57.)

## 8. Product-level acceptance criteria (draft)

These are refined into per-milestone criteria in the plan.

1. An administrator sets cowlook up beside a stock mailcow installation in under an hour with documented steps. With
   a proxy of their own no file in mailcow's directory is touched; the recipe for one host adds one include file there
   and one name to mailcow's certificate settings. Running the mailcow update script does not affect cowlook.
2. A mailcow user reaches their mailbox in cowlook by signing in at mailcow, never by typing a
   password into cowlook, and a user whose mailcow login requires a second factor cannot bypass it
   through cowlook.
3. Mail, folders, rules, view settings, dark mode and identities work against mailcow with no other
   server configured.
4. With a second server in the configuration file (generic IMAP, or Microsoft), its folders and
   calendars appear beside the first one's through the same API and UI.
5. A user holding a domain-wide sender permission can send from an address they type at compose
   time; a user without it cannot.
6. A reviewer placing the mail and calendar screens next to outlook.com recognises the same
   regions, proportions and interaction patterns in light and dark mode.
7. No mail-server credential or token is ever delivered to the browser.

## 9. Traceability

Research reports, architecture decisions and work packages cite these IDs. A requirement without a
work package, or a work package without a requirement, is a planning defect.
