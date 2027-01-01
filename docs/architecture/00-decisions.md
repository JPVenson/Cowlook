# Architecture decision log

> cowlook · 2026-12-27 · status: **draft v2, after verification and independent review**
>
> **Owner decisions of 2026-12-26 are folded in:** SOGo stays (Q2), mailcow is the authentication
> provider (Q11), wildcard sending is a compose-window experience (Q5), and cowlook attaches to mailcow
> **side-by-side by default** (Q15).
>
> **Section K wins for R1.** It was added after an independent review and cuts the first release.
>
> **Read this first.** Every other architecture, specification and plan document must agree with this
> log. Where a document needs to deviate, the deviation is recorded here, not there.
>
> **Research basis.** The decisions rest on the 17 reports in `../research/`.
> The key claims of reports 01 to 16 were checked against their sources by independent reviewers:
> none was refuted, and the corrections in `../research/VERIFICATION.md` are folded in here and win over
> the reports. Almost nothing was run against a live mailcow or in a browser.
> Decisions that depend on unexecuted behaviour are marked **Provisional** and name the spike that
> settles them.

## How to read a decision

- **Status** — *Decided*: follow it. *Provisional (Gn)*: follow it, but spike Gn may overturn it; the
  fallback is stated. *Owner (Qn)*: the plan uses the stated default until the product owner answers
  question Qn in `../plan/06-open-questions.md`.
- **Refs** — `R05` means research report 05; `REQ-…` are requirement IDs from `../00-requirements.md`.

## Gating spikes

These must run before the decisions that cite them are built on; G1–G8 need a real mailcow test instance.
The full spike catalogue lives in `../plan/03-spikes.md`; these thirteen are the ones that can change the architecture.

| ID | Question it answers |
|---|---|
| G1 | Can a real mailcow instance be installed in the dev environment (symlink-capable file system, ports), and do the side-by-side recipes work against it: own Compose project, reverse proxy for a dedicated host name on the same host, the mailcow set-up checklist (OAuth2 application, API key and allow-list, ban allow-list, app link, optional redirect include), and `update.sh` on mailcow leaving cowlook untouched? Later the same for the in-stack variant. |
| G2 | Sign-in through mailcow's OAuth2 login: registering the application, behaviour of the authorisation and confirmation pages on first and repeated sign-ins, contents of token and profile, behaviour with a second factor, identity-provider mailboxes, pending password or 2FA set-up, admin "login as", sign-out. (In-stack variant: the session bridge.) |
| G3 | Temporary app passwords: can a key for the administration API create, list and delete an app password for a named mailbox; do the protocol limits work; does it authenticate IMAP, submission (with Postfix enforcing sender permissions), ManageSieve and SOGo's DAV endpoint; how long after deletion does it keep working; what happens for mailboxes with a second factor or an identity provider. (In-stack variant: master impersonation, the SASL name Postfix sees, a dedicated address-bound master user.) |
| G4 | SOGo as back end: CalDAV/CardDAV through the public endpoint with an app password (latency, concurrency, quirks) and what SOGo does about invitation mail in that mode (matrix: SCHEDULE-AGENT × internal/external attendee × create/update/cancel/reply). (In-stack variant: the same through the trusted user header.) |
| G5 | Live capability capture: IMAP CAPABILITY before/after login, NOTIFY behaviour, ManageSieve extension list, junk/ham learning on MOVE. |
| G6 | Send matrix: for each grant type (own address, alias, `@domain`, `*`, catch-all ownership, plus-address, external) what does Postfix answer, and does an SMTP dry-run probe (no DATA) predict it? |
| G7 | Generated Sieve script layout against mailcow's chained scripts: spam-to-Junk, tagging, duplicate handling, admin pre/postfilters, a coexisting `sogo` script. |
| G8 | Scale: IMAP process and SOGo worker consumption with N simulated active users; memory per active account in the cowlook process. |
| G9 | Library reality on .NET 11: MailKit 5.2 build and behaviour, Ical.Net 5.2.4 vs 6.0 prerelease against a recurrence/time-zone corpus. |
| G10 | Calendar rendering prototype: can a Blazor scheduler render and re-layout a week with 1,000 synthetic events and JavaScript-driven gestures within its performance targets in interpreted WebAssembly? |
| G11 | Editor round trip: do RoosterJS and Squire preserve quoted third-party HTML, inline images and signatures on a real mail corpus, and what do they emit in dark mode? |
| G12 | Browser reality check: WebAssembly start under a sub-path behind nginx, the content security policy with the component library, the script-less mail frame in Chromium, Firefox and Safari (auto-height, links, printing). |
| G13 | Message list: windowed list with groups, live changes, selection and keyboard on 50,000 messages. |

---

## A. Product scope

### D-01 "SOGo replacement" means replacing SOGo's web interface in the first release
- **Status:** Decided — confirmed by the owner on 2026-12-26 (Q2): SOGo stays; cowlook runs beside
  it as a completely separate container and connects to it through its API.
- **Decision:** cowlook replaces the SOGo web UI. The `sogo-mailcow` container keeps running, without
  being linked anywhere, as mailcow's CalDAV/CardDAV/ActiveSync server and calendar/contact store.
  `SKIP_SOGO` stays `n`. cowlook is a DAV *client* of SOGo. Removing SOGo completely is a separate,
  later project and is only kept possible (D-14), not planned.
- **Why:** SOGo is mailcow's only CalDAV, CardDAV and ActiveSync server, and the store behind
  resources, group calendar grants, the global address book and e-mail reminders. `SKIP_SOGO=y` is
  labelled experimental and unsupported upstream and leaves dead links. Removing SOGo adds a DAV
  server, a data migration and the loss of ActiveSync (unless a gateway such as Z-Push is added)
  without improving the web UI. (R01, R05, R08, R16)
- **Rejected:** full removal in the first release; writing a CalDAV/CardDAV server in .NET.
- **Consequences:** SOGo's UI remains reachable by deep link (D-06). cowlook inherits SOGo's DAV
  quirks (D-25). The parity table in R05 §7 is the checklist for what cowlook must cover.

### D-02 One image for every kind of back end
- **Status:** Decided.
- **Decision:** The same container image serves a **mailcow back end** (sign-in through mailcow,
  SOGo as groupware back end; attached side-by-side by default or in-stack, D-57) and **other back
  ends** (own login form, any IMAP server; R2). There is no mode switch: behaviour follows from the
  back-end types and the sign-in method the configuration file declares.
- **Why:** REQ-DEP-01 makes mailcow the baseline; REQ-CONN-01/02 require other servers. One code path
  with back-end *profiles* keeps the mailcow specifics (folder names, junk learning, grants, SOGo
  dialect) out of the core. (R01, R04)

### D-03 Release train
> **Changed for R1 by D-100** (section K).

- **Status:** Confirmed by the owner on 2026-12-27 (Q1, Q4, Q51).
- **Decision:** Three releases, one architecture.
  **R1 "mailcow baseline"** — everything the request lists for *one* mailcow server, in three
  deliveries (D-100). Several servers per person are not part of it.
  **R2 "more servers"** — generic IMAP back ends with their own sign-in, a user holding several
  accounts, calendars from generic CalDAV servers.
  **R3 "Outlook"** — Personal Outlook.com only through Microsoft Graph.
  The account model, provider interfaces and API are multi-account and multi-provider from R1 on;
  R2 and R3 add providers and sign-in methods, not redesign.
- **Why:** The request names mailcow as baseline and the other servers as capability. Microsoft
  accounts need a separate OAuth registration, which should not block the
  baseline. (R09, R10)
- **Consequences:** In mail, several accounts appear stacked in the folder pane as in Outlook; a
  merged "all inboxes" view is not a requirement. In calendar, calendars of all accounts overlay in
  one view (REQ-CAL-02).

---

## B. Deployment inside mailcow

### D-04 Topology
- **Status:** Decided — the owner chose side-by-side as the default on 2026-12-26 (Q15); G1
  confirms the recipes.
- **Decision:** **Default (side-by-side):** cowlook is its own Compose project with two services,
  `cowlook` (the ASP.NET Core server, which also serves the WebAssembly client) and `cowlook-db`
  (PostgreSQL), plus a small scheduled job for the dump of D-08, on the mailcow host or on any other
  host. It is **not** attached to mailcow's
  Docker network. It reaches mailcow only through what mailcow publishes: HTTPS (OAuth2 login,
  administration API, SOGo's DAV endpoint) and IMAP, submission and ManageSieve over TLS. It has
  its own host name. TLS is terminated by whatever reverse proxy the operator runs; for the common
  case "same host as mailcow" the documentation gives a recipe in which mailcow's nginx serves the
  extra host name (one http-level include and one additional certificate name, both supported
  extension points).
  **Variant (in-stack):** services `cowlook-mailcow` and `cowlook-db-mailcow` added through
  mailcow's `docker-compose.override.yml` on `mailcow-network`, with a static address so that
  other services can trust exactly that address, reached through an nginx location include.
  **Both:** plain HTTP on an internal port that is never published directly; non-root; read-only
  root file system; no Docker socket; images for amd64 and arm64 with pinned tags and a repository
  path that does not contain `mailcow/` (mailcow's updater garbage-collects images matching that).
- **Why:** The owner wants "a separate docker container completely" that is "pointed towards a
  mailcow server". Side-by-side uses only documented interfaces, is untouched by mailcow's updater
  and keeps cowlook off mailcow's internal network, where unauthenticated internal services live.
  mailcow's maintainers point add-ons to their own containers and decline to bundle webmails.
  (R01 F7, F10; R16 F2)
- **Consequences:** Every protocol connection uses TLS against the mailcow host's public
  certificate, which costs Dovecot more processes per connection than plaintext inside the network
  (D-16). cowlook's address must be on the allow-list of mailcow's API. On the same host mailcow sees
  every local container under one gateway address, so that list does not isolate the key there. In
  the same-host recipe mailcow's nginx cannot reach a loopback port, so cowlook's HTTP port is
  published on a host-internal bridge address only; and cowlook maps the mailcow host name to the
  host gateway so that traffic stays local and the certificate still matches.

### D-05 Documented interfaces only; no tracked mailcow file is edited
- **Status:** Decided.
- **Decision:** Side-by-side needs no file inside mailcow's directory, unless the operator chooses the
  same-host recipe (one nginx include file, not tracked by mailcow) instead of a proxy of their own. What it needs is set up
  through mailcow's own administration: an OAuth2 application (client id, secret, redirect
  address), an API key with cowlook's address on its allow-list, optionally an app link and the
  entry-point redirect of D-06. The in-stack variant integrates exclusively through files mailcow
  leaves alone on update: `docker-compose.override.yml`, cowlook's own include files under `data/conf/nginx/`,
  `data/conf/dovecot/extra.conf`, `data/web/inc/vars.local.inc.php`, `data/hooks/*`, and ofelia
  labels on its own services. In both, nothing under version control in the mailcow repository is
  patched.
- **Why:** `update.sh` merges upstream with "theirs" and silently drops conflicting local edits;
  integrations that edit mailcow's own files are known to break on update. (R01 F9, R02 F11, R16)
- **Consequences:** Wording inside the mailcow UI (button labels that say "SOGo") stays as it is.

### D-06 Entry points and nginx
- **Status:** Decided (the redirect mechanism was verified in an nginx experiment by R01); G1
  confirms on a real mailcow.
- **Decision:** Side-by-side: users open cowlook under its own address, and an app link in the
  mailcow UI points there. Optionally, on the mailcow host, one include file with exact-match
  redirects for `/SOGo`, `/SOGo/`, `/SOGo/so` and `/SOGo/so/` sends mailcow's hard-coded
  post-login redirect to cowlook, so that signing in at mailcow still ends in the new webmail.
  The in-stack variant additionally proxies `location ^~ <base-path>/` to cowlook with a
  *variable* upstream and Docker's resolver, its own body-size limit, and buffering off for the
  event stream. Any include is validated with `nginx -t` and `docker compose config -q` before it
  is applied; removing it is "delete the file, reload". DAV and ActiveSync paths are never touched.
- **Why:** A literal unresolvable upstream or a duplicate location prevents nginx from starting,
  which also stops every IMAP/SMTP login in mailcow that is not in Dovecot's five-minute cache. Exact-match locations are the only way to win
  over mailcow's `/SOGo` block without patching. (R01 F4, F5, F8)
- **Consequences:** SOGo's UI is unlinked, not removed; deeper `/SOGo/so/...` URLs still open it.
  mailcow's per-mailbox switch `sogo_access` ("Direct forwarding to SOGo") only decides whether the
  user is redirected after signing in at mailcow. It is **not** a webmail permission, and cowlook does
  not refuse a sign-in because of it. Whoever may use cowlook is limited in cowlook's configuration
  (allow-list of domains or mailboxes), if at all. *(Corrected by the verification pass; earlier text
  read it as an access permission.)*

### D-07 URL layout
- **Status:** Decided.
- **Decision:** Side-by-side: a dedicated host name, hence a browser origin of its own. In-stack:
  a sub-path on the mailcow host name (configurable base path, default `/cowlook/`) or a dedicated
  host name.
- **Why:** An origin of its own isolates cowlook from the mailcow admin UI and SOGo: a
  script-injection bug on one side cannot act with the user's session on the other, and the session
  cookie can be bound to the host. The sub-path exists only because the in-stack session bridge
  needs mailcow's host-only session cookie. (R15, R02 F10)
- **Consequences:** A DNS name and a certificate are needed (the same-host recipe adds the name to
  mailcow's certificate). Under the in-stack sub-path variant the mail rendering isolation in
  section H is a hard requirement, because the origin is shared with the mailcow admin UI.

### D-08 State, backup and roll-back
- **Status:** Decided.
- **Decision:** PostgreSQL holds two classes of data. *Durable*: user settings, identities,
  signatures, view settings, linked-account tokens, the send queue, rule history, audit log.
  *Rebuildable*: the mail/calendar/contact cache. cowlook ships its own scheduled dump of the
  durable class and a documented restore; losing the cache only costs a re-sync. Side-by-side keeps
  both classes in its own Compose project and runs the dump as a small scheduled service there;
  in-stack schedules it with an ofelia label.
- **Why:** mailcow's backup script covers a fixed list of volumes and its own MariaDB only. (R01 F12)

---

## C. Authentication and credentials

### D-09 Two independent abstractions
- **Status:** Decided.
- **Decision:** *Who is this browser?* is answered by a **session authenticator**:
  `MailcowOAuth` (mailcow's own OAuth2 login — the default for mailcow), `MailcowSession` (in-stack
  bridge to the mailcow UI session), `PassThroughForm` (cowlook login form checked against a
  configured mail server), `OpenIdConnect` (Microsoft, R3). *With what does the server talk to a back end for this user?* is answered per
  account by a **back-end credential provider**: `UserPassword`, `AppPassword`,
  `MasterImpersonation`, `TrustedHeader` (SOGo), `OAuthToken`.
- **Why:** mailcow, generic IMAP and Microsoft differ in both dimensions; separating them lets each
  mode combine what it needs and lets token-based IMAP login be added later without redesign. (R02)
- **Consequences:** REQ-AUTH-01 ("passed through") is met in every combination in the sense that
  cowlook never has a password database of its own and never decides alone who may log in.

### D-10 mailcow: sign in through mailcow, work with a temporary app password
> **Changed for R1 by D-102, D-103, D-104, D-119, D-124** (section K).

- **Status:** Provisional (G2, G3); the sequence below was confirmed from mailcow's source by
  research report 17, not yet on a live system. Owner decisions of 2026-12-26: mailcow is the authentication
  provider and cowlook stores only temporary authentication material (Q11); side-by-side is the
  default (Q15). Start at the cowlook domain and use mailcow OAuth. Mailcow login hand-off is deferred (Q54).
- **Principle (owner):** cowlook is pointed at a mailcow server by configuration, uses that server
  as the authentication provider, and stores only temporary authentication material.
- **Decision (default, side-by-side):** `MailcowOAuth` + `AppPassword`.
  1. *Who is it?* The browser is sent to mailcow's OAuth2 authorisation page. The user signs in
     there, if not already signed in, with whatever mailcow demands — password, second factor,
     identity provider — and confirms. cowlook exchanges the code, reads the profile and learns the
     mailbox address (the profile's `email` field; a session without a mailbox, such as an
     administrator's, is refused). mailcow's server ignores PKCE, so the browser-bound, single-use
     `state` value is what protects the exchange. cowlook never sees the user's password and keeps
     neither the code nor mailcow's OAuth2 tokens after this step.
  2. *With what does cowlook work?* Through mailcow's administration API (a dedicated key that
     mailcow restricts to cowlook's address) cowlook creates a **temporary app password** for that
     mailbox, limited to IMAP, submission, ManageSieve and DAV. It is stored encrypted, used for
     every back-end connection of the account, and deleted through the API when the account's last
     session has ended (after the linger of D-16) or expired. There is one per account and cowlook
     instance, under a recognisable name; a janitor removes leftovers; if it disappears because the
     user or an administrator deleted it, cowlook creates a new one as long as a valid session
     exists, and otherwise ends the account's activity. An app password that the user or an
     administrator *disabled* is respected, not replaced. mailcow returns no id on creation and
     sets no expiry, so cowlook finds the new entry by its unique name, never uses the edit route, and
     deletes only entries it has just listed for that mailbox and that carry its own label.
  3. cowlook's session has its own lifetime. Signing out of cowlook ends it.
  4. *Gate.* mailcow's authorisation page does not itself enforce a pending password change or a
     pending second-factor enrolment (read from source). Before creating a session cowlook therefore
     reads the mailbox through the API and refuses, with a link to mailcow, if the mailbox is not
     active or a password change is forced. A forced second-factor enrolment is visible as a flag,
     but the API does not say whether a factor is already enrolled: G2 looks for a reliable sign, and
     until then this case is a documented gap.
- **Variant (in-stack):** `MailcowSession` + `MasterImpersonation`. nginx verifies the browser's
  mailcow session (`auth_request` to mailcow's own SOGo auth endpoint) and passes only the verified
  mailbox address to cowlook, from the nginx address and with a shared secret; cowlook never sees
  the mailcow cookie, and losing the mailcow session ends cowlook access within one minute. Towards
  Dovecot and Postfix cowlook logs in as the mailbox with a Dovecot master credential (target: a
  dedicated one that Dovecot accepts only from cowlook's static address; fallback: the rotating one
  mailcow generates for SOGo's cron); towards SOGo it uses the trusted user header (D-25). If
  Postfix does not enforce sender permissions for master-authenticated sessions, an app password is
  used for submission instead.
- **Also available by configuration:** `PassThroughForm` + `UserPassword` — a cowlook login page;
  two-factor and identity-provider users must type an app password there.
- **Why:** A login form that checks the password against IMAP cannot replace SOGo's sign-on:
  mailboxes that authenticate against mailcow and have a second factor are refused with their main
  password on mail protocols, OpenID Connect mailboxes have no mail password at all, and mailcow
  itself no longer allows a direct SOGo login. Worse, mailboxes authenticating against LDAP (and
  Keycloak with the mail-password flow) are *accepted* with the main password although they have a
  second factor, so for them such a form would bypass it. App passwords are mailcow's own mechanism for exactly this situation: per
  mailbox, per protocol, visible to and revocable by the user, and checked by the same code as
  every other mail login, so Postfix enforces sender permissions as usual. App passwords carry
  their own protocol switches; the mailbox's switches (for example "IMAP off") do **not** limit
  them, which matches SOGo's behaviour today (Q28). (R02 F01, F03, F07, F08; R01 F6; R16 F5)
- **Consequences:** cowlook holds a key for mailcow's administration API, and mailcow has no
  narrower kind of key: it is administrator-wide. cowlook therefore calls a fixed short list of
  API routes, pins every call to the signed-in mailbox, keeps the key in a secret file and audits
  each use (D-53). The part that holds the key has a closed interface, so that it can move into a
  separate small service later (Q29). mailcow's OAuth2 login shows its confirmation page at **every**
  sign-in; cowlook softens this with a long session of its own. Administrators using "login as" can
  enter as that user, and cowlook cannot tell the difference. The in-stack variant instead holds a credential valid for every mailbox and
  bypasses mailcow's per-protocol switches, exactly as SOGo does.
- **Unverified (G2, G3; research addendum R17):** whether the API lets a key create an app password
  for a named mailbox and with which protocol limits; what the profile contains; how the OAuth2
  pages behave for forced set-up states and admin "login as"; how quickly a deleted app password
  stops working (Dovecot caches a successful authentication for five minutes, and longer while
  mailcow's web server is unreachable).
- **In-stack limits (verification pass):** admin "login as" reaches the session bridge only when
  mailcow's `ALLOW_ADMIN_EMAIL_LOGIN` is on (off by default); a master credential also opens mailboxes
  that are switched off for sign-in, and deactivating a mailbox does not end the mailcow session. The
  in-stack variant therefore checks the mailbox state itself.

### D-11 Generic IMAP back ends: login form with pass-through
- **Status:** Decided; custody details in section H.
- **Decision:** A minimal login form. The address domain selects the configured back end; the
  credentials are verified by logging in to that back end's IMAP server. cowlook keeps the secret
  server-side only, encrypted, for as long as the session lives (longer only if the administrator
  enables background work in the configuration file).
- **Why:** Pass-through is the only universal mechanism for plain IMAP servers and needs no user
  database. Reconnects, SMTP and ManageSieve need the secret again, so it cannot be discarded after
  login. (R02, R06)

### D-12 Principals and accounts
- **Status:** Prefer OAuth when supported (Q1). Show accounts vertically in R2 (Q51).
- **Decision:** A **principal** is whoever the session authenticator identified. A principal owns
  one or more **accounts**; the one that authenticated is the primary account. The store and API
  are keyed by account from the first release. Additional accounts use delegated OAuth where possible.
  Evaluate alternatives for providers without OAuth during WP-501.
- **Why:** REQ-CONN-03 with REQ-AUTH-02/03. Microsoft accounts can never be opened with a passed-
  through password, so some linking step is unavoidable there. (R09 F2)
- **Consequences:** R1 ships with exactly one account per principal (plus shared mailboxes visible
  through the IMAP shared namespace). The linking UI arrives with R2.

### D-13 Client address attribution and login throttling
- **Status:** Decided.
- **Decision:** With the default (app passwords created by cowlook) no user-typed password ever
  passes through cowlook, so there is nothing to guess through it. If cowlook connects from a public
  address, that address **must** be on mailcow's ban allow-list, or a burst of failures — for
  example after app passwords were revoked in bulk — locks the webmail out for everyone; private
  addresses are never banned. A refused authentication is never repeated with the same secret, and
  many refusals at once open a circuit breaker for the whole back end. In any configuration
  where cowlook does forward a user-typed password (`PassThroughForm`), it sends the browser's
  address to Dovecot (IMAP ID before authentication; the equivalent for ManageSieve), which
  requires cowlook's address in Dovecot's trusted networks, and cowlook itself throttles logins per
  client address and per account.
- **Why:** mailcow bans the address a failed login comes from and never bans private addresses, so
  a webmail in between either hides attackers or gets banned itself. (R01 F11, R02 F06)

---

## D. Back ends, synchronisation and sending

### D-14 Provider model with capability flags
- **Status:** Decided.
- **Decision:** The core talks to back ends only through provider interfaces: mail store, mail
  transport, rules, automatic replies/forwarding, sender grants, calendar, contacts/directory. A
  **back-end type** composes providers and a profile: `mailcow` (IMAP + SMTP + ManageSieve + SOGo
  DAV + mailcow grants), `imap` (IMAP + SMTP, optional ManageSieve, optional CalDAV/CardDAV
  endpoints), `graph` (Microsoft Graph for everything). Every account exposes **capability flags**
  (for example: wildcard sender, server rules, rule conditions supported, shared folders, calendar
  sharing, number of reminders per event) and the UI hides what an account cannot do.
- **Why:** The three families differ too much for a lowest common denominator; flags let the UI stay
  Outlook-like without pretending. (R09 §9, R07, R08)

### D-15 MailKit 5.2 behind cowlook's own interfaces; one owner per connection
- **Status:** Decided; G9 confirms on .NET 11.
- **Decision:** IMAP and SMTP use MailKit 5.2.x / MimeKit.Core, written against the 5.x API only.
  Every IMAP connection is owned by a single-reader queue; nothing else touches the client object;
  results leave as snapshots. Running commands are never cancelled — their results are discarded
  instead. Special-folder roles are resolved by cowlook from folder attributes with a fixed
  preference order, not by MailKit's helper.
- **Why:** A MailKit IMAP client is one connection running one command at a time, is not thread-safe
  and disconnects when a running command is cancelled. mailcow flags many folders with the same
  role and MailKit keeps the last one. (R06 F01, F11)

### D-16 Connection budget and activation
- **Status:** Decided (shape); G8 sets the numbers.
- **Decision:** Per active account: one long-lived connection that watches the whole account
  (NOTIFY where advertised, otherwise IDLE on the inbox plus a periodic status poll of all folders)
  and at most two short-lived work connections. A global cap and jittered reconnects. An account is
  *active* while the user has a live session or event stream, plus a linger of 10–15 minutes.
  Bounded background synchronisation while signed out is required under D-124. Its schedule remains proposed.
- **Why:** mailcow's Dovecot serves about 1,024 IMAP connections server-wide by default, shared with
  every phone and desktop client. Rules run on the mail server, so always-on is only needed for
  notifications while logged out. (R04 F1, R06)
- **Consequences:** The installation guide documents raising Dovecot's limit for large sites.
  Side-by-side connections are TLS connections from outside mailcow's network; each also keeps a
  login process alive, so the budget matters more there.
- **Details from the verification pass:** the watching connection lists the folders first and keeps
  one selected; a periodic catch-up poll backs it up; a watchdog detects a dead connection, because
  neither the library nor the protocol reports one reliably.

### D-17 Synchronisation algorithm
> **Changed for R1 by D-114, D-116** (section K).

- **Status:** Decided.
- **Decision:** Per folder a checkpoint (UIDVALIDITY, UIDNEXT, HIGHESTMODSEQ, count). Incremental
  sync uses QRESYNC, then CONDSTORE, then a plain UID comparison, with per-folder downgrade when a
  server misbehaves. First sync is progressive and newest-first: folder list, then the newest page
  of the inbox, then the rest in batches; metadata only, bodies on demand. Data and checkpoint are
  committed in one transaction. A periodic full reconcile catches drift. A changed UIDVALIDITY
  discards that folder's cache. At every login an incarnation check purges the cache if the mailbox
  was deleted and recreated under the same address.
- **Why:** MailKit's documented pattern and field practice in the studied clients; transactional
  checkpoints make every step repeatable. (R06, R10)

### D-18 Writes: confirmed on the server, optimistic in the browser, queued only when they must be
> **Changed for R1 by D-107, D-108, D-121** (section K).

- **Status:** Decided. (Resolves a difference between R06 and R10.)
- **Decision:** Flag changes, moves, deletes and calendar edits are executed against the back end
  immediately and the cache is updated with the **confirmed** result; the browser shows the change
  optimistically and reconciles with the response. Sending, send-later, undo-send and bulk
  operations go through a **durable per-account queue** with stage tracking. Every write carries a
  client-generated operation id that makes retries idempotent. A send whose outcome is unknown
  (connection lost after the message data) is never retried automatically; the user decides.
- **Why:** The server cache never contains guessed state, and the complexity of a durable queue is
  confined to operations that cannot be repeated safely. (R10 F7, F8; R06 F09)

### D-19 Sending
- **Status:** Decided; G3/G6 confirm the mailcow details.
- **Decision:** Mail is always submitted **authenticated as the mailbox** (side-by-side and
  other servers: 587 or 465 with TLS; in-stack: mailcow's internal submission port), with the envelope sender equal to the From address the user
  chose and exactly one From mailbox built by the server. After acceptance the message is appended
  to the Sent folder of the identity. Unauthenticated relay from the Docker network and the
  milter-free ports are never used.
- **Why:** mailcow enforces sender rights only on the envelope sender of authenticated sessions,
  signs DKIM for the envelope domain and stores no Sent copy. The unauthenticated path bypasses the
  sender ACL, rate limits and attribution. (R03 F1, F3, F8; R04 F10)

### D-20 Change tracking inside cowlook
> **Changed for R1 by D-107** (section K).

- **Status:** Decided.
- **Decision:** Each account has one monotonically increasing change counter, allocated under a row
  lock as the first statement of every write transaction. Rows record the counter value at creation
  and last change; deletions leave tombstones. Per data type the API exposes a state token; a single
  "what changed since these tokens" call brings a client up to date.
- **Why:** Commit order equals sequence order with any number of writers, reconnect equals cold
  start, and it is the proven design of the JMAP proxy. (R10 F2)

### D-21 Identities and wildcard senders
> **Changed for R1 by D-106** (section K).

- **Status:** Decided (model); G6 confirms mailcow semantics. Owner clarification of 2026-12-26
  (Q5), confirmed from SOGo's source by the verification pass: SOGo's compose window offers a fixed
  list and disables Send for any other address; mailcow's domain-wide, any-address and catch-all
  permissions never reach that list, and the only way round is to create one identity per exact
  address in SOGo's preferences first. cowlook must do better: typing
  another address in the From field of the compose window has to work without preparing an identity
  first. That wildcard sending exists on mailcow only is accepted.
- **Decision:** Two layers. **Sender grants** are derived from the back end and never created by
  cowlook: *exact address*, *whole domain*, *any address*, each with its source. **Identities**
  belong to the user: display name, address, reply-to, signature, Sent folder, default flag. An
  identity is valid only inside a grant. A wildcard identity is stored as a pattern
  (`*@example.com`) and the concrete address is chosen at compose time; a free-form From field is
  offered wherever the back end can check an address before sending — on mailcow always — and can be
  switched off per back end. The From row shows itself when a domain or any-address grant is known;
  otherwise "Show From" opens it.
  Each identity records whether the server confirmed, rewrote or denied it.
  Grant discovery — mailcow: an **SMTP dry-run probe** (authenticate, MAIL FROM, RCPT TO, reset;
  no message) is the authority in every variant, because it asks the component that enforces the
  permission. It must be authenticated: Postfix trusts mailcow's own network, and a cowlook on the
  same host appears with an address of that network. To *list* grants up front, side-by-side joins the read routes of mailcow's
  administration API (which do not expose external sender addresses); where cowlook can reach
  mailcow's database (in-stack, or the same host by choice) a dedicated **read-only database
  account** on the tables Postfix itself evaluates gives the complete list. Generic IMAP: patterns declared in the configuration file,
  verified by the same probe; Microsoft: the account's enabled aliases plus declared shared
  mailboxes (no wildcard exists there); no Microsoft page confirms that Graph honours an alias as
  sender, so an alias counts as unconfirmed until a sent copy has shown it.
  Replies select the identity from, in order: the From of an own sent message, the delivery
  headers mailcow adds, To/Cc, a matching domain grant, the default.
  Every send that does not use the mailbox's own address is written to an audit log.
- **Why:** mailcow's sender ACL natively supports address, `@domain` and `*` grants; no mailcow API
  route returns the complete list and API keys are administrator-wide; cowlook must not grant rights
  itself. mailcow strips the authenticated login from outgoing headers, so cowlook is the only place
  that can make wildcard sending traceable. (R03; R10 F13; R09 F8)
- **Consequences:** Because the API cannot list every grant, the From field must never depend on a
  complete list: a typed address is always accepted for checking and the probe decides — which is
  the experience the owner asked for. The optional database path needs a second database driver
  (MariaDB). Wildcard identities cannot organise meetings on SOGo calendars (D-26).

### D-22 Rules
> **Changed for R1 by D-109** (section K).

- **Status:** Decided (design); G7 confirms the script layout.
- **Decision:** One provider-neutral rule model: an ordered list of rules, each with typed
  conditions (all/any), actions, exceptions, "stop processing" and enabled — a superset of
  Microsoft Graph's message rule vocabulary — plus opaque raw blocks. Per account, capability flags
  say which conditions and actions exist.
  On Sieve servers cowlook owns **one script named `cowlook`**, activates it and never rewrites
  scripts it does not own. **The script on the server is the source of truth**: each rule carries a
  name line and a compact metadata comment with id and content hash; PostgreSQL keeps a cache and
  version history. An existing active script is imported by a lossless parser — recognised rules
  become structured rules, everything else is preserved verbatim as raw blocks. External edits are
  detected by hash before every write. On mailcow the script starts with a guard that leaves spam
  handling to mailcow's global scripts. Automatic replies, forwarding and blocked/safe senders are
  managed sections of the same script.
  cowlook writes its own small ManageSieve client (reusing MailKit's SASL classes) and its own Sieve
  parser/generator.
  "Run rule now" is executed by cowlook against the synchronised cache as a resumable job.
  Accounts with neither ManageSieve nor Graph get no rules page in R1.
- **Why:** No mature .NET ManageSieve or Sieve library exists. Roundcube loses unknown constructs on
  save, Nextcloud never parses, SOGo regenerates its script wholesale; a separately named active
  script with embedded metadata survives all three and SOGo does not activate its own script while
  another is active. mailcow chains scripts only while "keep" is in effect. The server-side filter
  extension is not enabled in mailcow. (R07; R04 F5–F8. R07's source-of-truth choice is adopted over
  R04's draft.)
- **Limit (verification):** SOGo can still activate its own script, when a user saves filters there
  and confirms, or when its check for other scripts fails. cowlook compares the active script at
  sign-in and before every write, tells the user, and offers to take over again (D-72).

### D-23 Mail store, search and cache depth
- **Status:** Decided; Owner input wanted on retention (see R10 open questions).
- **Decision:** PostgreSQL only (no second engine). Envelope, flags, structure, preview and the
  delivery headers needed for identity selection are cached eagerly and progressively. Bodies and
  attachments are fetched on demand into a per-account disk cache with size-bounded eviction.
  Search is two-stage: instant full-text search over cached metadata across all accounts, plus body
  search delegated to each back end and merged in as it arrives.
- **Why:** Metadata is what lists, threading and search need and is modest in size; bodies are large
  and sensitive, and mailcow already maintains a full-text index. (R10)
- **Consequences:** The cache holds mail data in clear while mailcow encrypts mail at rest —
  addressed in section H.
- **Limit (verification):** the full-text index is optional in mailcow; upgraded installations may run
  without it. Body search then still works but slowly, and the UI shows it as running.

### D-24 Public ids and message identity
> **Changed for R1 by D-114** (section K).

- **Status:** Decided.
- **Decision:** All public ids are server-assigned time-ordered UUIDs; drafts, events, contacts and
  operations may be minted by the client. A message is one copy in one folder; folder and UID are
  attributes that are re-keyed in place when cowlook moves it. Moves made by other clients are
  matched by a header fingerprint.
- **Why:** Ids derived from folder and UID break on every move; ids derived from content hide
  duplicates. Dovecot 2.3 has no stable object id. (R10 F3, F4)
- **Detail (verification):** the mapping of old to new UIDs is taken per batch as the server confirms
  it, not from the return value of the whole move, which is lost if a later batch fails.

---

## E. Calendar and contacts

### D-25 SOGo is driven as a CalDAV/CardDAV back end
- **Status:** Provisional (G4).
- **Decision:** Default (side-by-side): cowlook talks CalDAV and CardDAV to SOGo's public DAV
  endpoint on the mailcow host, authenticating as the mailbox with the account's temporary app
  password — the same documented path every phone and desktop client uses. Variant (in-stack):
  SOGo is reached on the internal network and the user is identified with SOGo's trusted user
  header, set only server-side from the authenticated session.
  In both, cowlook applies a **SOGo dialect**: change detection by collection tag and ETag
  comparison, read-back after every write, recurrence expansion and search done by cowlook, one
  fixed User-Agent, a strict cap on concurrent requests.
  cowlook does not read SOGo's database. In the in-stack variant only, a one-off read-only import
  of user preferences at first sign-in (identities, signatures, filter rules, vacation, forward) is
  possible; it never writes there and never imports stored private keys or third-party passwords.
  Side-by-side imports what the protocols expose: the active Sieve script (D-22).
  **Changed on 2027-01-01 by the owner:** side-by-side also takes over identities, signatures,
  filter rules, vacation and forward, from the settings the person's own browser can open, or through
  one address the operator opens in mailcow's nginx (02, 5.3a). The database stays unread.
- **Why:** The public endpoint needs nothing from mailcow but an app password with DAV access.
  SOGo's sync tokens are second-resolution timestamps, it ignores some preconditions, rewrites
  stored objects and shares 20 workers with ActiveSync; each public DAV request additionally costs
  a password-hash check in mailcow's PHP, which argues for few, batched requests. (R05 KF2–KF5, R08 F03, F05, F11)
- **Polling and load:** because each request costs a hash check, calendars are polled every 90 seconds
  only while a calendar view or the agenda pane is open, and every 10 minutes otherwise; mail with an
  invitation triggers an immediate check. A rough calculation with 300 active users polling every 90
  seconds came to about one processor core on the mailcow host. G4 and G8 measure it.

### D-26 Own DAV client; iCalendar kept raw; a provider-neutral event model
- **Status:** Decided; G9 picks the Ical.Net line.
- **Decision:** cowlook writes one DAV client on `HttpClient` with capability detection and quirk
  profiles. Server resources are stored **raw** and edited by a line-preserving patcher; Ical.Net is
  used only as recurrence and time-zone engine behind an interface. The store keeps raw resource,
  a parsed index and a materialised occurrence window, so a day/week/month view across many
  calendars is one range query. The neutral model distinguishes UTC, zoned, floating and all-day
  times and carries per-calendar capabilities. Contacts: cached address books, directory search for
  the global address book, and harvested recipients feed **one suggestion index** for recipient
  auto-complete. cowlook implements read-only ICS subscription calendars itself.
- **Why:** No dependable .NET CalDAV/CardDAV client exists; neither Ical.Net line rewrites foreign
  data losslessly; SOGo cannot expand recurrences server-side and refreshes web calendars only from
  its own UI. (R08)
- **Consequences:** Meeting organiser and reply identities are limited to the addresses the DAV
  server knows for the user. SOGo goes further and rewrites a known organiser address to the user's
  default identity, so on SOGo calendars even an alias cannot organise a meeting; an unknown address
  gets no scheduling at all. SOGo's search in the global address book probably fails with mailcow's
  data (read from source), so cowlook lists and caches that book instead (G4). SOGo also ignores a stale
  version on delete and stores floating times as UTC; the dialect checks the version itself.

### D-27 Invitations
- **Status:** Provisional (G4). R05 and R08 disagreed; the verification pass settled the facts from
  SOGo's source.
- **Decision:** Each calendar back end has a scheduling mode for two directions, *organiser mail*
  (invitation, update, cancellation) and *replies*: `server` (the back end mails; cowlook only
  writes calendar objects), `client` (cowlook sends the mail and marks the object accordingly) or
  `none`. Microsoft Graph is `server` for both.
  SOGo, side-by-side with the app password: **`server` for both** by default. In-stack with the
  trusted header alone: `client` for both, because SOGo then has no credential for sending and its
  mail is lost without an error.
  `client` for organiser mail is also possible side-by-side (an operator switch, after the core of
  R1): a marker on the
  organiser property stops SOGo's mail. It allows a personal message and a chosen identity, but the
  marker stays in the event, so that a later change from a phone no longer notifies anybody.
  In every mode SOGo writes the event into the calendars of attendees on the same server.
  Independently of the mode, cowlook detects invitations in incoming mail, offers
  accept/tentative/decline in the reading pane and writes the result to the calendar, and it
  processes incoming replies and cancellations (D-65), because SOGo does so only in its own mail UI.
- **Why:** SOGo stays in use by phones and desktop clients, so the mode that works for all of them is
  the safer default. Getting this wrong means duplicate or missing invitations. Replies cannot be
  suppressed by an event property. (R05 KF6; R08 F02, F03, F07; verification)

---

## F. API

### D-28 One REST API with change tokens; server-sent events for push
> **Changed for R1 by D-107** (section K).

- **Status:** Decided.
- **Decision:** A resource-oriented HTTP API under `/api/v1`, described by OpenAPI, that borrows
  JMAP's semantics (immutable ids, per-type state tokens, "changes since", windowed queries, blobs,
  wildcard identities) but not its wire format. Requests may span accounts. Push is a
  server-sent-event stream that carries only state tokens; on any event, and on every reconnect,
  the client calls one sync endpoint. Errors use problem details. The contracts live in an assembly
  shared by server and client.
- **Why:** JMAP scopes almost every call to one account and its calendar part is not yet a standard;
  a typed C# client is simpler with plain resources; state-only events make lost events harmless and
  need no WebSocket handling in the proxy. (R10)
- **Rejected:** real JMAP compliance (kept possible as a later façade); a SignalR-hub-centric API.

### D-29 Microsoft Graph provider (R3)
- **Status:** R3 scope confirmed for personal Outlook.com only (Q4).
- **Decision:** Delegated OAuth authorisation-code flow with PKCE and a confidential server-side
  client. Each installation declares a consumer application registration in its configuration. Tokens are stored encrypted per account; an account
  can enter an "attention required" state with a re-authentication redirect without stalling the
  engine. Sync is per-folder delta polling with a gate of four concurrent requests per mailbox;
  webhooks are an optional trigger only. A thin hand-written Graph client instead of the Graph SDK.
  Only v1.0 endpoints. Company and on-premises Exchange providers are out of scope.
- **Why:** Basic authentication is gone for Microsoft accounts; the SDK assembly is ~48 MB and needs workarounds; the concurrency limit,
  not the request count, is the real constraint. (R09)

---

## G. Client, user interface and platform

### D-30 One deployable: an ASP.NET Core host with a WebAssembly client
- **Status:** Decided (builds verified in R14's spike; behaviour in a real browser is the first
  implementation task).
- **Decision:** The solution starts from the .NET 11 Blazor Web App template with global
  WebAssembly interactivity (`dotnet new blazor --interactivity WebAssembly --all-interactive
  --empty`). The host project is renamed `Cowlook.Server`; prerendering is switched off; the sign-in
  page is the only server-rendered page; every route lives in the client project. One process
  serves the API, the event stream, the client's static files and the sign-in page.
- **Why:** One deployable gives a per-request base path, a CSP nonce, the framework's hand-over of
  the signed-in identity to the client and a sign-in page that works before WebAssembly has loaded.
  A stand-alone WebAssembly app loses all four. Prerendering would force a server twin of every
  client service for no benefit behind a login. (R14 F01, F02; REQ-ARCH-01/02)
- **Detail (verification):** only name and role claims reach the client by default; whatever else the
  client needs comes from the bootstrap call, not from identity claims.

### D-31 WebAssembly runtime budget
- **Status:** Decided.
- **Decision:** R1 ships interpreted: no ahead-of-time compilation, no relinking, no threads, no
  reliance on lazily loaded assemblies. A first-load budget of 4.5 MiB (Brotli) is enforced in CI.
  Message bodies, attachments and images never pass through WebAssembly memory; the browser loads
  them from server URLs. Every list is windowed.
- **Why:** Ahead-of-time compilation needs a workload and roughly doubles the download, threads are
  experimental, lazy loading in this project shape is unproven; the measured baseline (about
  2.6 MiB with authentication and an API client) leaves room for the UI. (R14 F07, F09, F10)
- **Measured (verification):** the spike with 34 library component types needs about 3.4 MB (Brotli)
  at first load, which leaves roughly 1 MiB of the budget for cowlook's own code.

### D-32 Component foundation and layering
- **Status:** Decided.
- **Decision:** Fluent UI Blazor 5.1.x and its icon package, pinned to exact versions, supply the
  primitives (layout, module rail, splitter, dialogs, menus, tabs, tree, pickers, toasts, theme
  service). Everything that makes the application look like Outlook — command bar, folder pane,
  message list, reading-pane frame, recipient picker, compose host, scheduler, settings dialog — is
  a cowlook-owned Razor component, styled only with Fluent design tokens and rendered as plain HTML
  on hot paths. No second component suite. Icons are referenced statically through one icon
  catalogue class so that trimming removes the rest.
- **Why:** It is the only MIT Blazor library with the Fluent 2 look and a .NET 11 build. It has no
  ribbon, scheduler, rich-text editor, tag picker or virtualised list, is three months past its
  first stable release and changes API between minor versions, so volatile parts are wrapped.
  (R13)

### D-33 Message list
- **Status:** Decided; performance prototype early.
- **Decision:** Built directly on the framework's `Virtualize` component over one flattened sequence
  of group-header rows and message rows. The API serves windowed queries with a total count and
  stable ids.
- **Why:** The .NET 11 component measures variable row heights and can anchor and scroll to an
  item; the library's data grid needs constant row height and has no group headers. (R13 F03)

### D-34 Compose editor
> **Changed for R1 by D-101** (section K).

- **Status:** Provisional (G11).
- **Decision:** The editing engine is RoosterJS (MIT, the engine Outlook on the web uses), wrapped
  behind a cowlook editor interface with a toolbar built from Fluent components. Squire (MIT) is
  the fallback; it needs an additional sanitising function. The quoted original of a reply or forward is kept as an opaque block unless the
  user edits it. JavaScript engines are vendored as prebuilt bundles with pinned versions and
  checksums, because the toolchain has no Node.js. What the editor produces passes the same
  sanitiser as incoming mail, and dark-mode colours are never sent.
- **Rejected:** TinyMCE and CKEditor 5 (GPL or commercial).
- **Why:** Paste from Office, tables, inline images and dark-mode colour handling come with the
  engine; engines that normalise HTML can damage foreign quoted content, which the opaque block
  prevents. (R13 F10–F12, R15)

### D-35 Calendar surface
> **Changed for R1 by D-110** (section K).

- **Status:** Provisional (G10). R12 and R13 disagree; this follows R12 and keeps R13's option as
  the safety net.
- **Decision:** cowlook builds its own scheduler in Blazor: time grid for one to seven days, work
  week, week, month, and an agenda list; side-by-side split view follows later. Pointer gestures
  run in small plain-JavaScript modules that call .NET once per finished gesture; there is no
  element per time slot (a precaution of ours; G10 measures it) and one component per day column. Overlap layout and all date, zone and
  daylight-saving arithmetic live in pure C# libraries whose fixture suite is written before any
  UI. The server delivers expanded occurrences for a date window (D-26). The scheduler sits behind
  a surface interface: if the rendering prototype (1,000 events, gestures) misses its performance
  targets, an MIT JavaScript engine (EventCalendar or FullCalendar standard) is wrapped behind the
  same interface.
- **Why:** The request asks for Outlook's calendar UI and the calendar is half the product. A themed
  third-party engine leaves Outlook fidelity, split view and Fluent theming unsolved and duplicates
  state in JavaScript. R13 prefers wrapping an engine because it is a medium instead of a large to
  very large effort; that stays available. (R12 F1, F8, F9; R13 F13)
- **Rejected:** Heron.MudCalendar (MIT, .NET 11, drag and resize), a ready Blazor scheduler, because
  it requires a second component suite (D-32); Radzen's scheduler for the same reason.

### D-36 Theme, dark mode and density
> **Changed for R1 by D-113** (section K).

- **Status:** Decided.
- **Decision:** Light, dark and "follow the system" through the library's theme service with one
  brand colour. The choice is a server-side user setting applied at start-up, so it follows the
  user between browsers. cowlook adds what the library lacks: density variables for lists, forced-
  colours rules, and calendar and category colour tokens derived from the 15 Fluent global colours
  with light and dark values. In dark mode, message bodies are colour-mapped on the server (D-45)
  and each message has a "show original colours" toggle, as in Outlook. Styles are authored in SCSS
  and compiled by an MSBuild task.
  All view settings (reading-pane position, density, message-list options, conversation mode,
  mark-as-read behaviour, default From, undo-send interval, pane widths, theme) form one per-user
  **settings document** stored on the server, modelled on the option list Outlook on the web itself
  roams between clients (REQ-UI-04, REQ-IMP-06). Microsoft's page gives no values for the undo-send
  interval, density, dark mode and pane widths; those defaults are cowlook's own.
- **Why:** The library's theme service persists only in the browser and has neither a high-contrast
  theme nor a density setting. (R13 F06, R12 F6, R15 F9; REQ-UI-05)

### D-37 Client state and API access
- **Status:** Decided.
- **Decision:** Feature stores in a client library without Razor, testable without a browser. A
  form-oriented view-model helper is allowed for form-like screens only. Typed HTTP wrappers are
  written by hand over the shared contracts with source-generated JSON. One event-stream connection
  behind an interface. No Flux library and no generated API client.
  Every user command is defined once in a **command registry** (id, label resource, icon, group,
  enabled predicate, handler, shortcut per scheme); the command bar, its overflow, context menus,
  hover actions and the shortcut handler are all rendered from it.
- **Why:** Both ends are C#, so a generated client would only duplicate the shared contracts; plain
  stores stay trim-safe and offset weak in-browser debugging in the dev container. Outlook shows
  the same commands on six surfaces with contextual enabling; one registry keeps them consistent.
  (R14, R11)

### D-38 Server API tooling
> **Changed by D-126** (section K): controllers instead of minimal APIs.

- **Status:** Decided.
- **Decision:** Minimal APIs, built-in validation, problem details, the built-in OpenAPI document,
  rate limiting, and supervised background services: a failure in one account's loop must never
  stop the host.

### D-39 Hosting behind a reverse proxy
- **Status:** Decided.
- **Decision:** Both proxy styles are supported (path prefix kept, or stripped and announced in a
  header). Trusted proxy networks come from configuration. The content security policy is sent as
  a header with a per-request nonce. TLS redirection and strict transport security are the proxy's
  job: off in the image, configurable. Status-code page re-execution is limited to page requests so
  API errors stay machine-readable. The HTML shell is sent with `no-store`.
- **Why:** Verified through a real nginx in R14's spike, including cookies, static files and the
  event stream; the template's defaults turned API errors into HTML. (R14 F05, F06)
- **Detail (verification):** limiting re-execution to pages leaves API errors with empty bodies; the
  API branch needs its own status-code handling that produces problem details.

### D-40 Configuration files
> **Changed for R1 by D-115** (section K).

- **Status:** Decided; the owner may prefer YAML.
- **Decision:** Commented JSON. Defaults ship in the image; one mounted file
  (`/opt/cowlook/config/cowlook.json`) describes the installation; environment variables override
  single values (`Cowlook__Section__Key`), except secrets, which are given by file reference only
  (D-68). A typical installation sets a dozen keys; everything else has a default.
  Back ends are a dictionary keyed by a stable id. The whole configuration is validated at start
  and the process refuses to start on an invalid one. Changing back ends needs a restart.
- **Why:** Keyed back ends merge predictably across files and variables; failing fast is the only
  feedback channel when there is no administration UI. (R14 §3.7; REQ-AUTH-02/03)

### D-41 Localisation and time
- **Status:** Decided; Owner (Q7) for the language list.
- **Decision:** UI strings in RESX resources, English and German first, culture data limited to the
  shipped languages. Time-zone data stays available in the client. The display zone is a user
  setting. Every time in the API carries its kind and zone.

### D-42 Toolchain and tests
- **Status:** Decided.
- **Decision:** No Node.js anywhere in the build. xUnit v3; bUnit for components; in-process host
  tests with containers for PostgreSQL, Dovecot and a full mailcow rig; Playwright for end-to-end
  and visual checks, with the browser supplied as a container or installed in the dev image.
  Container images are produced by the SDK's container publishing on a shell-less non-root base for
  amd64 and arm64. `scripts/dev-services.sh`, which the dev container already calls, starts
  PostgreSQL, pgAdmin and the test mail stack.
- **Why:** Each tool was exercised in R14's spike in this dev container, including builds on the
  network share. (R14 F13, F14)

### D-43 Fidelity target and UI scope
- **Status** confirmed by the owner on 2026-12-27 (Q9, Q52).
- Match the layout, interaction and feel of outlook.com with original cowlook assets, icons, logo,
  wording, system fonts and responsive styling. Trademarked resources are excluded. The simplified
  command bar comes first. Reference measurements and approval of the final mock-ups follow later.

### D-44 Accessibility and devices
> **Changed for R1 by D-120** (section K).

- **Status:** Confirmed by the owner (Q10).
- **Decision:** Everything is operable by keyboard, and every drag gesture has a non-drag
  alternative that also works with a pointer, not only by keyboard. WCAG 2.2 AA is the target for cowlook-owned components. Responsive mail covers desktop, tablet and phone from R1.0.
- **Why:** Retrofitting keyboard alternatives means rewriting the gesture layer; three library
  components have documented accessibility gaps and are replaced by cowlook's own. (R12 F13, R13 F14)

---

## H. Security

### D-45 HTML mail passes three independent layers
- **Status:** Decided; browser behaviour confirmed by spike before the reading pane is built.
- **Decision:** (1) A server pipeline: parse with scripting disabled; delete dangerous subtrees
  (script, SVG, MathML, forms, noscript, template); strict allow-list sanitising of elements,
  attributes, URLs and CSS under size budgets; one serialisation; a cache keyed by pipeline
  version. (2) The result is shown only inside a sandboxed frame that cannot run script. (3) The
  frame carries its own content security policy that permits nothing except inline styles and
  images served by cowlook. Raw markup is never placed in the application's own DOM anywhere else.
  Attachments leave the server only through one response helper (download disposition, no content
  sniffing, sandboxing policy, a short list of previewable types).
  Synchronisation touches envelopes and structure only; bodies are parsed and sanitised when
  opened; MIME nesting depth is capped.
- **Why:** Any Internet sender can deliver hostile markup; the sanitiser library had seven
  advisories in 2026 and cannot be the only layer; under sub-path hosting an injection would reach
  the mailcow admin UI. (R15 F3–F5)
- **Details (verification):** the sanitiser library is pinned to at least 11.0.103, which fixes an
  advisory of 2026-12-22. The frame's sandbox alone does not stop a `javascript:` link that opens a
  new window; URL filtering and the policy must, and G12 tests it.

### D-46 Remote content
> **Changed for R1 by D-112** (section K).

- **Status:** Decided; the owner should confirm the policy.
- **Decision:** Blocked by default. A user can allow a sender or domain; the allowance only takes
  effect for messages that passed DMARC according to the mail server's own result header. Allowed
  content is fetched by the server through an authenticated proxy whose URLs are bound to the
  message; the frame's policy makes direct loading impossible. Tracking-pixel heuristics apply even
  when content is allowed.
- **Why:** The policy is enforced by the browser even if URL filtering is bypassed; the proxy hides
  the reader's address and browser. (R15 F7, F10)
- **Detail (verification):** mailcow's mail filter removes only the first authentication-results header
  it finds and skips authenticated senders, so a forged one can survive. cowlook trusts only the
  header added at reception, identified by its position, never by its server name alone.

### D-47 One hardened outbound HTTP client
- **Status:** Decided.
- **Decision:** Every server-side fetch of a URL that a user or sender can influence (image proxy,
  calendar subscriptions, discovery) uses one client: address deny-lists after normalisation, the
  connection pinned to the address that was checked, no automatic redirects, size and time caps,
  content-type checks.
- **Why:** On the mailcow network a forged request reaches Redis, the database and a container
  holding the Docker socket. (R15 F8)

### D-48 Credential custody
> **Changed for R1 by D-114, D-123, D-124** (section K).

- **Status:** Decided.
- **Decision:** mailcow: the user's own password is never held. Side-by-side keeps one temporary
  app password per account, created by cowlook, encrypted, and deleted when the final authorised use ends
  (D-10, D-105, D-122, D-124); the deployment's own secrets (API key, OAuth2 client secret) come from secret files. The
  in-stack variant keeps no per-user secret but holds the impersonation credential. Generic IMAP:
  the password is
  encrypted with a key split between the server and the session cookie, so a copied database is
  useless without the browser's cookie; decrypted material stays in memory only briefly. Storage
  that lets the server work while the user is signed out must respect the current protected grant
  and its revocation deadline (D-124). Microsoft: an encrypted token cache per account. The data-protection key ring is
  persisted on its own volume and protected by a certificate. Secrets never appear in identity
  claims, URLs, logs, traces or the database in clear.
- **Why:** A middleman that stores reusable passwords becomes a vault for every mailbox; identity
  claims are serialised to the browser; in a container the key ring is otherwise lost at every
  restart. (R15, R14 F02; R15 F11)

### D-49 Session, CSRF and browser policy
> **Changed for R1 by D-104** (section K).

- **Status:** Decided.
- **Decision:** One cookie session for every sign-in method — HttpOnly, Secure, SameSite=Lax,
  host-bound prefix on a dedicated host name, path-scoped under a sub-path — backed by a server-
  side session table so sessions can be revoked. Every state-changing API call passes a filter that
  checks the browser's fetch metadata and a custom header. No CORS. Content security policy by
  header: scripts only from the application itself plus WebAssembly evaluation; inline styles
  allowed because the component library needs them; images only from the application, data and
  blob URLs. Every id in a request is authorised against the session's principal and account, with
  automated isolation tests. cowlook throttles sign-in itself (D-13).
- **Why:** The framework's automatic cross-site protection does not cover JSON endpoints — a
  cross-site JSON POST with a valid cookie succeeded in R14's spike. (R14 F03, R15 F1, F13)
- **Detail (verification):** requests without a body and with a raw body pass the framework's check as
  well, so the filter covers every unsafe method regardless of content. The import map needs a nonce
  or hash in the script policy.

### D-50 Privacy of the cache
- **Status:** Decided default; the owner should confirm retention.
- **Decision:** The cache keeps metadata and lazily fetched bodies in clear; encrypting the database
  and blob volume is the operator's responsibility and the installation guide says so. Retention is
  bounded: cached bodies expire after a configurable time without access; everything cached for an
  account is purged a configurable time after its last sign-in, at once when the mailbox disappears
  or its incarnation changes (D-17), and on request. Application-level encryption of the blob cache
  is a planned hardening item after R1.
- **Why:** mailcow encrypts mail at rest; an unbounded clear copy would weaken the installation.
  (R10, R15)

### D-51 Container and network position
- **Status:** Decided.
- **Decision:** Non-root, read-only root file system, no shell, no Docker socket, in-process health
  probe. Side-by-side: cowlook is not on mailcow's network; it needs outbound access only to the
  mailcow host's published ports (HTTPS, IMAP, submission, ManageSieve), to its own database and
  DNS, and optionally to the Internet for the image proxy. In-stack: the documented egress
  allow-list is Dovecot, Postfix submission, SOGo, cowlook's own database, DNS; optionally
  mailcow's database for grant discovery with a least-privilege account, and the Internet for the
  image proxy. On a shared host, mailcow's Docker API container exposes the environment of *every*
  container on that host to mailcow's network, whichever Compose project it belongs to: cowlook's
  secrets are files in both variants (D-68).
- **Why:** Containers on mailcow's network can reach unauthenticated internal services; cowlook
  parses hostile input. (R01 F10, R15)

### D-52 Licence and clean-room rule
- **Status:** The owner plans to open source cowlook later. The licence remains undecided (Q8).
- **Decision:** All chosen runtime dependencies are permissively licensed. Every webmail project
  studied (mailcow, SOGo, Roundcube, Nextcloud Mail, Wino-Mail) is copyleft. Until the owner
  chooses cowlook's licence they are read-only references: behaviour and ideas may be learned, code
  is not ported. mailcow integration files are written from scratch; a file that has to derive from
  mailcow code would live in a separate GPL-3.0 integration package.
- **Why:** The only licence constraint on cowlook would come from ported code. (R15 F14, R01 F14)

### D-53 Audit trail
- **Status:** Decided.
- **Decision:** Sign-ins, sends from an address other than the mailbox's own, rule changes that
  redirect mail to other addresses and account linking are written to an append-only audit log.
  Logs never contain secrets or message content; protocol traces are off by default and redact
  credentials.
  Uses of mailcow's administration API are audited when they change something or fail; unchanged
  periodic re-checks of a mailbox are only counted.

---

## I. Settlements between the documents

The architecture and specification documents were written in parallel and reported gaps and conflicts.
These entries settle them. They bind like every other decision; all are *Decided* unless marked.

| ID | Subject | Settlement |
|---|---|---|
| D-58 | State that belongs to the principal | Settings, account list, identities, suggestion index and trusted senders have a change counter per principal with the same rules as the account counter of D-20. Signatures and categories carry an account id but count under the principal as well. |
| D-59 | Body transport to the frame | The sanitised body is returned as JSON by the API, fetched and assigned to the frame by a JavaScript module. .NET code in the browser sees metadata only, and no address serves sender markup as a document. The same pattern serves the editor and file transfers. |
| D-60 | Work after the last session has ended | Undo-send always completes: it runs inside the linger of D-16. Send-later needs a credential at the due time; it is offered only where the operator has enabled work while signed out for the back end, which keeps the temporary app password (or other credential) while an operation is pending. Otherwise the capability is off and the UI hides it. A queued operation that finds no credential waits for the next sign-in and says so. The owner answered Q12 yes on 2026-12-27. Background synchronization is therefore supported when the operator enables protected work while signed out. Send-later remains a separate later capability. **Changed for R1 by D-105, D-122.** |
| D-61 | Durable container ids | Ids of folders, calendars and address books survive a cache purge, because settings, identities and rules refer to them. The mapping is durable data; message, event and contact ids are not. |
| D-62 | Durable class of D-08, extended | Also durable: drafts not yet stored on the server and their uploaded files, composed messages waiting in the send queue, per-user calendar metadata and reminder state, subscribed calendars, categories, trusted senders, remembered addresses, hidden suggestions, additional addresses used by rules, pins where the server cannot store them. |
| D-63 | Project references | `Core` may reference `Contracts`. `Rendering`, `Cryptography`, `Persistence` and all providers reference `Core`. `Providers.Mailcow` may reference `Providers.Imap`, `.Sieve` and `.Dav`; no other provider references another. The outbound HTTP client and background jobs live in `Core` and are hosted by `Server`; mailcow's OAuth2 and administration-API clients and the app-password life cycle live in `Providers.Mailcow`. Feature UI libraries do not reference each other; shared surfaces go through slot contracts in `Cowlook.UI`. A small library `Cowlook.Text` (trimmable, no dependencies) holds text both sides need, such as the plain-language description of a recurrence or a rule. An architecture test enforces all of this. |
| D-64 | TLS towards mail servers | Always TLS with name verification. In-stack, plaintext inside mailcow's network is an explicit operator opt-in. |
| D-65 | Invitations at sync time | One exception to "envelopes and structure only" (D-45): the calendar part of new invitation mail is fetched, size-capped and parsed by the line model under limits. Replies, updates and cancellations are applied automatically only when the sender matches the organiser or attendee and passed the mail server's authentication checks; otherwise the user decides. **Changed for R1 by D-111.** |
| D-66 | Signatures and categories | A signature library per account; each identity references one signature for new messages and one for replies and forwards. The identity's default flag picks the default identity of an account; the settings document names the default account. Categories belong to an account as well. |
| D-67 | Incarnation change | On mailcow the mailbox's creation time decides. When a mailbox turns out to be recreated under the same address (D-17), queued operations are cancelled and the durable data of the previous mailbox is removed. Where a changed UIDVALIDITY is the only evidence (generic IMAP, R2), the cache is purged and queued operations are cancelled, but durable data is only withheld, and deleted after 30 days unless the operator restores it (Q36), because a rebuilt mail index looks the same. |
| D-68 | Secrets | Deployment secrets are given by file reference only. A secret in an environment variable is refused, because on a mailcow host the environment of every container is readable from mailcow's network. (Narrows D-40.) |
| D-69 | Exceptions to the request filter of D-49 | OAuth callbacks and the optional Graph notification receiver cannot carry the custom header. They are exempt and protected by a single-use state value bound to a correlation cookie, and by a per-subscription secret. |
| D-70 | Exceptions to D-19 on Microsoft Graph | Exchange sets the envelope sender and files the sent copy itself; cowlook neither sets the one nor appends the other. |
| D-71 | Rules API and storage | The rule set of an account is read and replaced as a whole with a version check, because the script is the unit (D-22). On Graph the provider applies differences rule by rule. **Changed for R1 by D-109.** |
| D-72 | Taking over an active Sieve script | Never silent: cowlook activates its own script only after the user confirmed the import, or when no script was active. |
| D-73 | Splitter, folder tree, month navigator | cowlook-owned, not the library's components, because of D-44 and missing drop targets. (Narrows D-32.) |
| D-74 | Grouped lists | The windowed query returns the group table of the whole result, so that headers have stable positions. |
| D-75 | Pins and categories | Stored as IMAP keywords where the server accepts them; otherwise in cowlook, keyed by message fingerprint, and flagged as local to cowlook. Pins are must, categories are should in R1. **Changed for R1 by D-114.** |
| D-76 | Quoted original in the editor | Opaque by default. Choosing to edit it loads a stricter rendition of the sanitised markup into the editor; the shell's content security policy is the second layer. It is a constant of the build, not a setting. With the function off, drafts written by other mail programs open as plain text. |
| D-77 | Tier corrections | Responding to invitations is R1 *must* (without SOGo's mail UI nobody could answer one). Automatic replies and forwarding are R1 *must*, because cowlook takes over the script that holds them. The agenda pane inside mail is R1 *should*. Opening colleagues' shared calendars is R1 *should*, managing shares *later*. S/MIME verification, read receipts and printing the calendar are *later*. **Changed for R1 by D-114.** |
| D-78 | Dark canvas of the mail body | The value in `specs/ui-01-design-system.md` is binding for the colour mapping in `Cowlook.Rendering`. **Changed for R1 by D-113.** |
| D-79 | Heartbeat of the event stream | A named ping event every 20 seconds. |
| D-81 | Safe senders | An entry in the safe list overrides spam filing only when the message passed DMARC according to the mail server's own result, as in D-46; otherwise a forged sender would bypass the filter. **Changed for R1 by D-114.** |
| D-82 | Rule runs | "Run rule now" never deletes permanently; that action becomes a move to Trash. The queue of an account serves due sends first, then bulk changes, then rule runs. **Changed for R1 by D-108, D-109.** |
| D-83 | Plus-addresses | On mailcow, a domain, any-address or catch-all permission held by *any* mailbox can make Postfix refuse plus-tagged senders of everyone else (read from source, G6). cowlook offers a plus-tagged sender only after the probe accepted it. |
| D-84 | Split-key scheme | `architecture/03-authentication-and-sessions.md` owns the scheme and its purpose strings; document 10 summarises it. |
| D-85 | Renamed mailboxes | mailcow treats a renamed mailbox as a new address, and so does cowlook in R1: settings do not follow. An operator command that reassigns them is *later*. |
| D-86 | Attachment staging | Uploaded files are staged on the same file system as the send spool, so that finishing an upload is a rename. |
| D-87 | Name of the in-stack master user | It must lie outside the domain `mailcow.local`. mailcow's internal submission port exempts every login of that domain from the sender check, so such a name would let cowlook send as anybody. |
| D-88 | API conventions beyond D-28 and D-49 | The custom header is required on every scripted call, reads included. A second header names the principal the client believes it works for; a mismatch is refused, so that a tab left open after a change of user does no harm. A write that the back end answers slowly turns into an operation and returns 202. New-mail notifications are derived from ids in the sync answer. **Changed for R1 by D-107.** |
| D-89 | API access for other programs | Not a goal of R1 to R3. The API is documented for cowlook's own client. |
| D-90 | Several tabs | Each tab is an independent client with its own event stream; nothing is coordinated between tabs except sign-out, renewed sign-in and the theme. |
| D-91 | Session end with unsaved input | The page is covered and asks for a new sign-in, which opens in another tab. The input is kept for 10 minutes and continues only for the same principal. |
| D-92 | Names in the client | C# types carry no prefix; CSS variables, classes and data attributes carry `cl`. |
| D-93 | Provider interfaces that must fit Microsoft from R1 on | Three points are fixed in the R1 interfaces although only R3 needs them: the mail transport receives the structured message and a way to render it as MIME, not finished MIME; the store follows a message that moved by a stable key of the back end where one exists, and by fingerprint otherwise; a message may be stored before its body structure is known. |
| D-94 | Shared mailboxes | On IMAP they appear as folders of the shared namespace inside the user's account. Microsoft shared company mailboxes are outside the personal Outlook.com scope (Q4). |
| D-95 | Listing sender permissions through mailcow's API | cowlook reads only the user's own domain, its alias domains and the domains named in the user's permissions. Such lists also contain other mailboxes' addresses; they stay in memory and are never logged. Addresses not listed can still be typed and are probed. **Changed for R1 by D-119.** |
| D-96 | Limits of meetings on SOGo | No inviting from a colleague's calendar, because SOGo would mail under the colleague's address, which mailcow refuses without an error. Importing an `.ics` file drops organiser and attendees where the user is one of them, because SOGo would otherwise mail them. The sender chosen in mode `client` concerns the mail only and is *later*. |
| D-97 | Sign-in form in development | The light test server is not a mailcow, so the plain sign-in form exists in the code from the first build. Until R2 the server accepts it only in the development environment. |
| D-98 | Forms in mail | Form controls are deleted with their content; the `form` element itself is unwrapped, because some senders wrap the whole message in one. (Specifies D-45.) |
| D-99 | App password switched off by the user | Ends all cowlook sessions of that mailbox and refuses new ones until it is switched on or deleted. After 5 refused authentications within 10 minutes the circuit breaker of a back end opens, because mailcow bans an address at 10. |
| D-80 | Fallback for the event stream | No second transport. If the stream cannot be kept open, the client polls the sync call. |

## K. What R1 contains, after the independent review

Three reviewers who had not written the plan read it from the owner's, a developer's and an operator's side
(2026-12-27). These entries adopt their main points. **Where an entry conflicts with an earlier decision or with a
detailed document, the entry wins for R1.** The binding summary for builders is `../plan/00-r1-core.md`; the detailed
documents describe the full design, of which R1 builds a part.

| ID | Subject | Decision |
|---|---|---|
| D-100 | R1 arrives in three deliveries | **R1.0 Mail:** sign-in, reading, organising, sending from any permitted address, search, view settings, dark mode; security tests, backup and guide for that scope; the calendar button opens SOGo. **R1.1 Rules:** rules, automatic replies, forwarding. **R1.2 Calendar:** the calendar module. R1.1 Rules is delivered before R1.2 Calendar (Q50). A pilot group may start with R1.0. *Corrects D-03: R1 fulfils the request for one mailcow server; several servers per person (REQ-CONN-01 to 03) follow in R2 and R3 (Q51).* |
| D-101 | Sending comes early | The walking line (M1) already contains a plain compose window with a typed From address, submission and the Sent copy. |
| D-102 | A separate process for mailcow's administration key | From R1.0 on, a second small process from the same image, the **broker**, holds the administration-API key and the OAuth2 client secret. It redeems the one-time sign-in code itself, applies the gate, creates and deletes the app password and keeps its own list of current grants. The server that parses hostile mail receives a mailbox address and an app password, never the key, and cannot ask for a mailbox nobody has just signed in to. (Replaces the "later" of D-10; closes Q29.) |
| D-103 | Password changes and deleted app passwords end sessions | mailcow stamps every password change in the mailbox's attributes. The broker compares that stamp hourly and at each sign-in; a change ends all sessions of the mailbox. An app password deleted in mailcow counts like a disabled one: sessions end, nothing is re-created. Mailboxes whose password lives in LDAP or an identity provider have no such stamp; the operator's `session end` and the user's "sign out everywhere" (R1.0) cover them. (Replaces the re-creation rule of D-10.) |
| D-104 | Session length and sign-out | The session cookie survives closing the browser: 7 days without activity, 30 days at most, with "this is a shared computer" on the start page for a session that ends with the browser. Signing out ends cowlook's session and leads through mailcow's sign-out as well (G2 tests how). (Replaces the defaults of D-49 and D-10; Q30, Q32.) |
| D-105 | A pending send keeps its credential | A message the user has sent keeps the temporary app password until it has left or 24 hours have passed, whatever else happened to the session; signing out warns about it. After that it goes to Drafts with an explanation. (Amends D-60.) |
| D-106 | From field | On mailcow the From row is always visible; a setting hides it. The mailbox's own domain is always offered for typing. Enter takes what was typed, unless a suggestion matches it exactly. The display name can be edited beside a typed address (*must*). A reply to a message that arrived at an address without an identity preselects that address if the probe accepts it, which covers catch-alls and closes Q17. If a server does not enforce sender permissions at all, listed addresses stay usable and one audited setting allows the rest. (Amends D-21.) |
| D-107 | Browser updates without deltas | In R1 the event stream says *what* changed (type, account, folder or calendar) and the client asks its open queries again; after a reconnect it compares one state vector and does the same. No per-record deltas, tombstones or reset logic. Only sending needs an operation id with a stored outcome; other writes are safe to repeat or use a version check. The delta design in 05, 06 and 11 is kept as an option if measurements demand it. (Simplifies D-18, D-20, D-28, D-88.) |
| D-108 | One queue, for sending | R1 has an outbox. Actions on many messages run inside the request in chunks. (Simplifies D-18, D-82.) |
| D-109 | Rules without a decompiler | cowlook reads and writes only its own format. A script that was active before keeps running unchanged, included by name after cowlook's own rules, and is shown as text with a switch to turn it off. No parsing of foreign scripts, no version history beyond one previous version, no "run now" in R1. (Simplifies D-22; G7 tests the inclusion.) **Changed on 2027-01-01 by the owner:** the filters of SOGo can be turned into rules (08, 10.5). Scripts of other programs are still not parsed. |
| D-110 | Calendar surface: wrap first | An MIT JavaScript engine (EventCalendar or FullCalendar standard) behind the surface interface is the default. G10 compares both with a prototype of an own scheduler, using the appearance rules of `../specs/ui-05-calendar.md`; the own scheduler has to win clearly. (Reverses the default of D-35, now in line with R13.) |
| D-111 | Invitations are read when the message is opened | No calendar data of a mail is parsed before the user opens it; the list marks invitations by their structure. Replies and cancellations take effect when opened, as with SOGo today. (Replaces D-65.) |
| D-112 | Remote images | Allowed per sender address, without a condition on authentication results: the proxy already hides the reader, so a forged sender could learn no more than the time of opening. (Simplifies D-46; closes Q48.) |
| D-113 | Dark message bodies | Messages without colours of their own are shown dark; all others appear as a light card inside the dark interface, with a switch per message. The colour mapping of D-36 follows after R1.0 as an improvement. |
| D-114 | Left out of R1 | Blocked and safe sender lists, categories, tracker lists, subscribed web calendars (with a notice, because SOGo stops refreshing them), opening shared calendars, free/busy, the MariaDB discovery path, synchronisation for servers without QRESYNC, recognising messages moved by other programs (they count as new), the split-key scheme, exported traces. mailcow's own pages cover the sender lists. |
| D-115 | Settings for the operator | R1 documents about 40 keys. Everything else is a constant until somebody needs it. The key-ring certificate is optional. One database role. A set-up script writes files, secrets and the proxy example and prints the redirect address. |
| D-116 | Protecting the mail host | A minimum of free disk space stops caching and back-filling; message previews are fetched for the newest pages only; the load of one large mailbox is measured in M0. |
| D-117 | Updates of cowlook itself | An optional daily check for a new version writes a notice to log and status. The versions are the tags of the Docker image, read from the registry (owner, 2026-12-28; before, a signed file at a public address was planned). The documented Compose file follows a minor version, not a fixed build. |
| D-118 | In-stack only on demand | The variant is built when the pilot or the owner asks for it, not before R2 (Q53). |
| D-119 | The broker in detail | It is a verb of the same executable and image, its code in `Cowlook.Providers.Mailcow`, running as its own service with its own secret files and its own small volume. It keeps its list of current grants in one file on that volume, replaced atomically, not in the database, because the server can write there. The server reaches it over a network only these two share, with a shared secret; nothing is published. Only the broker talks to mailcow's administration API, so sender permissions and mailbox details also come through it, and only for mailboxes with a current grant. The address on mailcow's allow-list is the broker's. |
| D-120 | Phones | Responsive mail including reading and answering on phones is required in R1.0. Final calendar phone scope remains separate. (Amends D-44; Q10.) |
| D-121 | Deleting is not simply repeatable | A delete, move or archive request names the folder it applies to. If the message is no longer there, the request succeeds without doing anything. Otherwise a repeated delete after a lost answer would remove a message for good that had just reached Trash. (Limits D-107.) |
| D-122 | Withdrawn access outranks a pending send | If mailcow's side ends the access (changed password, removed or disabled app password, inactive mailbox, the operator's `session end`), the credential goes at once and a waiting message moves to Drafts with an explanation. Only the end of the cowlook session leaves a pending send its credential for up to 24 hours. (Specifies D-105.) |
| D-123 | Key ring and backup | In R1 the data-protection key ring is not backed up: nothing in the backup needs it, and losing it only signs people out. (Specifies D-08 and D-48.) |
| D-124 | Background work (Q12) | The owner requires server work while signed out. Browser sessions may expire or end independently. *Proposed* for WP-105 and WP-109, record background access separately against a current broker grant and keep the protected credential only while authorised. The broker still enforces D-103, D-122 and the 31-day ceiling from the last sign-in. See R1 core §8.2. Scheduled sending is outside R1. |
| D-125 | Owner scope confirmed on 2026-12-27 | Build with the owner and multiple agents. Use original visual resources (D-43), own-domain login through mailcow OAuth first, later stack accounts vertically and prefer OAuth wherever supported. Graph targets personal Outlook.com only. Earlier alternatives in provider and UI research are historical. Publication and licensing come later. |
| D-126 | Layers on both sides | Owner, 2026-12-27. The unified API uses **controllers** with automatic model validation. Server and client each have three layers, presentation, services and repositories. The database context holds only tables; repositories own every query and hand out DTOs; each table has its own `IEntityTypeConfiguration`. Every component has a `.razor.cs` file. Details and the tests that enforce it are in `14-layered-architecture.md`. (Replaces "minimal APIs" in D-38. Problem details, OpenAPI, rate limits and supervised services stay.) |

---

## J. Names and structure

### D-54 Solution layout
- **Status:** Decided. (R14 §3.1, extended; references between projects: D-63.)

| Project | Kind | Holds |
|---|---|---|
| `Cowlook.Contracts` | class library, trimmable | API data types, event contracts, route constants, capability flags, JSON source-generation context |
| `Cowlook.Text` | class library, trimmable | text that client and server both produce, such as the description of a recurrence or a rule (D-63) |
| `Cowlook.Client` | WebAssembly | composition root, routes, application shell |
| `Cowlook.Client.Core` | class library, no Razor | API client, stores, view models, event-stream client |
| `Cowlook.UI` | Razor class library | design tokens (SCSS), generic components, wrappers around Fluent components |
| `Cowlook.UI.Mail`, `Cowlook.UI.Calendar`, `Cowlook.UI.Settings` | Razor class libraries | feature components |
| `Cowlook.Server` | web host | endpoints, sign-in, event stream, static files, composition |
| `Cowlook.Core` | class library | domain model, provider interfaces, sync engine, operation queue, rule and identity models |
| `Cowlook.Rendering` | class library | sanitiser pipeline, dark-mode colour mapping, plain-text rendering, MIME composition |
| `Cowlook.Cryptography` | class library | keys and messages of S/MIME and OpenPGP; the only project that knows MimeKit.Cryptography |
| `Cowlook.Persistence` | class library | EF Core + PostgreSQL, migrations, blob cache |
| `Cowlook.Providers.Imap` | class library | IMAP and SMTP through MailKit |
| `Cowlook.Providers.Sieve` | class library | ManageSieve client, Sieve parser and generator |
| `Cowlook.Providers.Dav` | class library | DAV client, CalDAV, CardDAV, iCalendar line model, vCard |
| `Cowlook.Providers.Mailcow` | class library | session bridge, impersonation, grant discovery, SOGo dialect, mailcow folder and junk profile |
| `Cowlook.Providers.Graph` | class library | Microsoft Graph (R3) |
| `tests/*` | test projects | unit, component, integration, end-to-end |
| `deploy/compose` | files | the Compose project (default) with server, broker, database and dump job, the set-up script, reverse-proxy recipes, the mailcow set-up checklist, the optional entry-point redirect |
| `deploy/mailcow-in-stack` | files | Compose override, nginx include, installer and uninstaller for the in-stack variant |
| `scripts/` | files | `dev-services.sh` and helpers |

Dependency rule: `Contracts` and `Text` depend on nothing; client projects depend on these two only (never on
`Core`); `Core` knows no protocol library; providers depend on `Core`; `Server` composes everything. Details: D-63.

### D-57 Two ways to attach to a mailcow server
> **Changed for R1 by D-118** (section K).

- **Status:** Decided — on 2026-12-26 the owner chose **side-by-side as the default** (Q15).
  In-stack is a supported variant on the same abstractions, built after the core of R1.
- **Decision:** Both variants use the same image, the same `mailcow` back-end type and the
  abstractions of D-09; they differ only in which session authenticator and credential provider the
  configuration selects and in where the containers run.
  **Side-by-side (default)** — cowlook runs in its own Compose project on the same or another host
  and knows only the mailcow server's address (D-04). Sign-in through mailcow's OAuth2 login; a
  temporary app password per account for IMAP, submission, ManageSieve and SOGo's public DAV
  endpoint (D-10, D-25). Nothing is written into mailcow's directories; an app link and an
  entry-point redirect are optional (D-06). Own host name, hence an origin isolated from the
  mailcow admin UI (D-07).
  **In-stack (variant)** — services in mailcow's Compose project, one nginx include, sign-on
  through the session bridge, impersonation towards Dovecot, trusted header towards SOGo. Users
  arrive signed in without a confirmation step. To check the state of a mailbox (D-10) it needs
  either the read-only database account or a read-only key for the administration API.
- **Why:** Side-by-side uses only documented interfaces, survives mailcow updates untouched, stays
  off mailcow's internal network and gives per-user, revocable credentials — at the price of a
  confirmation step at sign-in, an administrator-wide API key inside cowlook, TLS to Dovecot and
  slower DAV. In-stack gives the SOGo-like experience but leans on mailcow internals that can
  change with any monthly release and shares mailcow's origin and network. (R01; R02 F07, F08,
  F12; R04 F13; R15)
- **Open:** see D-10, "Unverified".

### D-55 Vocabulary
- **Status:** Decided. Documents and code use these words with these meanings.

| Term | Meaning |
|---|---|
| principal | The person a session authenticator identified. |
| account | One mailbox (with its calendars and contacts) on one back end, owned by a principal. |
| back end | One configured server installation, identified by an id in the configuration file. |
| back-end type | `mailcow`, `imap` or `graph`: which providers and which profile a back end uses. |
| profile | The fixed behavioural differences of a back-end type (folder names, junk handling, DAV dialect). |
| provider | The implementation of one interface (mail store, transport, rules, calendar, …) for a protocol. |
| capability flag | A per-account or per-calendar statement of what the back end can do; the UI obeys it. |
| session authenticator | The component that establishes who the browser is (D-09). |
| credential provider | The component that supplies what the server presents to a back end for an account (D-09). |
| in-stack, side-by-side | The two ways cowlook attaches to a mailcow server (D-57). |
| temporary app password | The per-account credential cowlook creates through mailcow's API and deletes when the final authorised use ends or access is withdrawn (D-122, D-124). |
| bridge | In the in-stack variant: verification of the mailcow UI session through nginx (D-10). |
| impersonation | In the in-stack variant: the server logging in to a back end as a mailbox with a server-held credential (D-10). |
| sender grant | A server-derived permission to send as an address, a domain or any address (D-21). |
| identity | A user-owned sender profile valid inside a grant; a *wildcard identity* stores a pattern. |
| operation | A queued, staged, durable write such as a send (D-18); identified by an *operation id*. |
| change counter | The per-account sequence that orders every change in the store (D-20). |
| state token | The opaque value a client holds per data type to ask "what changed since". |
| event stream | The server-sent-event connection that announces new state tokens (D-28). |
| checkpoint | The per-folder synchronisation position (D-17). |
| incarnation | The identity of a mailbox across delete-and-recreate (D-17). |
| scheduling mode | Who sends invitation mail for a calendar back end: server, client or none (D-27). |
| raw block | A piece of foreign Sieve kept verbatim between structured rules (D-22). |
| R1, R2, R3 | The releases of D-03. |
| G1 … G13 | Gating spikes (table at the top of this log). |

### D-56 Document map
- **Status:** Decided.

| Path | Content |
|---|---|
| `architecture/01-system-overview.md` | context, processes, projects, main flows, deployment views |
| `architecture/02-mailcow-integration.md` | installation into mailcow, nginx, entry points, SOGo coexistence, update and roll-back |
| `architecture/03-authentication-and-sessions.md` | session authenticators, credential providers, session life cycle |
| `architecture/04-providers-and-mail-sync.md` | provider interfaces, IMAP/SMTP adapter, sync engine, connection management |
| `architecture/05-unified-api.md` | resources, change tokens, event stream, conventions, errors |
| `architecture/06-data-model-and-storage.md` | PostgreSQL schema, blob cache, retention, search |
| `architecture/07-identities-and-sending.md` | sender grants, identities, wildcard sending, send pipeline |
| `architecture/08-rules-and-mailbox-settings.md` | rule model, Sieve, ManageSieve, automatic replies, forwarding |
| `architecture/09-calendar-and-contacts.md` | DAV client, SOGo dialect, event model, recurrence, invitations, contacts |
| `architecture/10-security.md` | threat model, rendering pipeline, remote content, hardening |
| `architecture/11-client-architecture.md` | WebAssembly application structure, stores, component layering |
| `architecture/12-configuration-and-operations.md` | configuration reference with examples, logging, health, backup, upgrades |
| `architecture/13-microsoft-graph-provider.md` | the R3 provider |
| `specs/ui-01-design-system.md` | tokens, themes, typography, icons, density, shell regions |
| `specs/ui-02-mail.md` | folder pane, message list, reading pane, command bar |
| `specs/ui-03-compose-and-identities.md` | compose, From selection, recipients, attachments |
| `specs/ui-04-settings-rules-and-view.md` | settings dialog, rules, view settings, identities, appearance |
| `specs/ui-05-calendar.md` | calendar module |
| `plan/00-r1-core.md` | what the first release contains; binding for builders |
| `plan/01-roadmap.md` … `plan/07-traceability.md` | milestones, work packages, spikes, tests, risks, open questions, traceability |
| `coding/*.md` | coding guidelines, instructions for coding sessions, development environment |

---

## Disagreements between research reports and how this log settled them

| Topic | Reports | Settled as |
|---|---|---|
| Where the structured rule model lives | R04 (cowlook's store) vs R07 (script on the server with embedded metadata) | R07 — D-22 |
| Write model | R06 (optimistic with durable queue for everything) vs R10 (confirmed writes, queue only for sends and bulk) | R10 on the server, optimism in the browser — D-18 |
| Who sends invitation mail on SOGo | R05 (cowlook) vs R08 (SOGo) | SOGo by default, because phones and desktop clients share the calendars; cowlook can as an option — D-27 |
| Calendar surface | R12 (own scheduler) vs R13 (wrap a JavaScript engine) | R12, with R13's option as fallback behind an interface — D-35 |
| Default URL | R01 and R14 (sub-path) vs R15 (dedicated host name) | Dedicated host name: it comes with the side-by-side default the owner chose; the sub-path exists only in the in-stack variant — D-07 |
| Cookie SameSite | R14 (Lax) vs R15 (Strict) | Lax — D-49 |
| Master credential | R02 (shared rotating credential, dedicated one as option) vs R15 (prefer an address-bound secret) | Only the in-stack variant uses one: a dedicated address-bound credential is the target, the shared one the fallback — D-10 |
