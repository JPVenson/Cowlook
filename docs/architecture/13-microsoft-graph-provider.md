# Microsoft Graph provider (R3)

> cowlook | architecture | 2026-12-26 | status: draft v1, revised after verification

> **Owner scope update 2026-12-27:** the initial Microsoft provider targets personal Outlook.com accounts only. Corporate registration, shared-company mailboxes and tenant consent scenarios below are historical research only.

## 0. What is built (**today**, 2026-12-29)

Mailboxes of Outlook.com, Hotmail and Live can be added to the own one (03, 10.2). They cannot be used to sign in to cowlook. The build differs from the design below, which stays as the plan for more:

| Topic | Built | Design below |
|---|---|---|
| Type in the configuration | `outlook`, always `Linkable` (12, 4.5b) | `graph` |
| Mail | IMAP and SMTP with OAuth (`XOAUTH2`; `outlook.office365.com:993`, `smtp-mail.outlook.com:587`), the same code as for every other added mailbox (04, 5.3) | Microsoft Graph with delta per folder |
| Calendars, contacts, tasks | Microsoft Graph v1.0; each of the three can be left out (`Graph:Calendars`, `Graph:Contacts`, `Graph:Tasks`) | the same for calendars; the others are not planned |
| Tokens | an own small client; the refresh token in `core.account_credential` under its own encryption; access tokens in memory | MSAL.NET, whole token cache |
| Return address | `auth/link/{id}/callback` | `auth/graph/callback` |
| Client credential | client secret in a file | certificate preferred |

**Why mail through IMAP.** Microsoft offers it for personal accounts with the same consent, and everything cowlook does with an added mailbox works at once: drafts, moving between mailboxes, search, signatures, signing. Rules and automatic replies are not possible that way.

**Sign-in.** `POST accounts/actions/authorize` stores state, proof (PKCE) and the hash of a cookie for ten minutes and names the address at Microsoft. The person comes back to `auth/link/{id}/callback`, which wants the session, the cookie and a state that was never used. Then cowlook tries the mailbox over IMAP and SMTP before anything is stored. One consent covers mail, calendars, contacts and tasks. There are two tokens, one for mail and one for the rest.

**Tokens.** One account renews one token at a time, and the refresh token that comes back replaces the old one before the new access token is used. A refused access token is replaced: once at once, once more after five minutes. After the third refusal in a row, or when Microsoft wants the person again (`invalid_grant`, `interaction_required`, `consent_required`), the account asks for "Sign in again".

**Mail.** Outlook.com files what it sends in "Sent" by itself and gives it another Message-ID, so cowlook stores no second copy. Only the address of the mailbox can send.

**Calendars.** `me/calendars` and `me/calendars/{id}/events`, every minute while somebody is here: ids and change keys of all events, then only those that differ. A series is read with `cancelledOccurrences` and `exceptionOccurrences`, which v1.0 has by now. Each event becomes a calendar text like those of CalDAV, so 09 applies from there on. A change goes back as the members that differ. Invitations are entered by Exchange; cowlook answers with `accept`, `tentativelyAccept` and `decline` and never makes a meeting of somebody else. Without: moving events between calendars, more than one reminder, attachments, busy times of others.

**Tasks.** The lists of Microsoft To Do (`me/todo/lists`) stand beside the own ones, without "Flagged emails", because cowlook shows the flagged messages of every mailbox itself. Their steps (`checklistItems`) are the steps of cowlook; the service has no order for them, so after a change the existing ones take over the texts in the order wanted. Days have no time there. Programs write midnight in UTC or in their own zone, so a day is read as the one whose midnight is nearest. A task that repeats is one task at a time: completing it makes the service create the next one, which appears with the next look, at most a minute later. That is why only the next one can be completed, and why its reminder is a time and not a distance (`isRolling` in `task-lists`). States cowlook does not know, "waiting on others" and "deferred", look like "not started" and stay as they are unless somebody changes the state. The time of day of a due date, "My Day" of Microsoft, attachments and links to other programs are not taken over.

**Contacts.** The main folder and the folders beside it are address books (`me/contacts`, `me/contactFolders`). Folders below folders are not shown. Outlook has room for three mail addresses, two private and two business numbers, one mobile number, three postal addresses and one web page. What does not fit, such as a fax number, goes to the end of the notes as a line of its own, for example "Fax: 22". A birthday without a year has the year 1604 there, as phones write it. Pictures are not read, because each would be a request of its own; whoever brings one along by moving a contact or by adding one keeps it at Microsoft. Distribution lists cannot be reached through this service, so lists cannot be made there.

**Comparing.** For all three cowlook reads the versions of all entries every minute while somebody is here (`changeKey`, for tasks the ETag), and address books every five minutes, and then only what differs. Only members that somebody has changed are sent. Tasks and contacts have no protection against a repeated request, so a new one gets a hidden name (`singleValueExtendedProperties`), and a repeated request finds it.

**Not tried with Microsoft.** There was no registered application. All tests run against stand-ins that follow the documentation as of December 2026. To look at first with a real account:

1. Whether the address in the identity token (`email`, otherwise `preferred_username`) is the one IMAP wants.
2. What IMAP calls the folders in other languages, and whether it names their use (`SPECIAL-USE`).
3. Whether the change key of a series changes with one of its occurrences.
4. How all-day events and `originalStart` are written for somebody in another zone. Both forms known from reports are read.
5. Whether marks other than read and flagged are kept.
6. Whether the ETag of a task changes when somebody ticks one of its steps on a phone. If not, cowlook sees that only with the next other change.
7. Whether tasks can be found by the hidden name, as the documentation says.
8. How the service takes an address that is removed (`null`), and which year a birthday without a year has.

`Diagnostics:ProtocolTrace` writes down the dialogue with IMAP, SMTP and Graph without contents, with the request ids Microsoft's support asks for.

Sources, read on 2026-12-29: [IMAP and SMTP with OAuth](https://learn.microsoft.com/en-us/exchange/client-developer/legacy-protocols/how-to-authenticate-an-imap-pop-smtp-application-by-using-oauth), [settings for Outlook.com](https://support.microsoft.com/en-us/office/pop-imap-and-smtp-settings-for-outlook-com-d088b986-291d-42b8-9564-9c414e2aa040), [authorisation code flow](https://learn.microsoft.com/en-us/entra/identity-platform/v2-oauth2-auth-code-flow), [events](https://learn.microsoft.com/en-us/graph/api/resources/event?view=graph-rest-1.0), [contacts](https://learn.microsoft.com/en-us/graph/api/resources/contact?view=graph-rest-1.0), [lists](https://learn.microsoft.com/en-us/graph/api/resources/todotasklist?view=graph-rest-1.0), [tasks](https://learn.microsoft.com/en-us/graph/api/resources/todotask?view=graph-rest-1.0) and [their steps](https://learn.microsoft.com/en-us/graph/api/resources/checklistitem?view=graph-rest-1.0). That Outlook.com files sent mail by itself rests on reports of other programs only ([one with tests](https://github.com/Foundry376/Mailspring-Sync/pull/161)).

---

This document specifies `Cowlook.Providers.Graph`, the implementation of the back-end type `graph` (D-14) that serves personal Outlook.com accounts in the initial Microsoft release. Microsoft 365 remains a later scope decision. The binding design decision is D-29; the main source is research report 09 (R09), whose section 6 lists the Microsoft pages.

Nothing in this document has been run against a Microsoft tenant. The word **unverified** marks a statement that rests on a secondary source, on memory or on an inference. **SG-n** names a spike of section 13 that must confirm a statement before code is built on it. Limits, consent policies and the list of v1.0 functions change every few months, so the first task of R3 is to read the linked Microsoft pages again.

The client studied in R09 (Wino-Mail) is licensed under GPL-3.0: it is a source of observed service behaviour only; no code, type layout or naming is taken from it (D-52).

## 1. Requirements covered

| Requirement | Section |
|---|---|
| REQ-CONN-02 "Outlook" servers; REQ-CONN-03 several servers at once | 2 to 4, 6; 2.3, 4.2, 9 |
| REQ-ARCH-02 no mail-server credential in the browser | 4.1, 5.1 |
| REQ-ARCH-03 one unified API; REQ-ARCH-04 synchronisation by the server | 6, 8, 9; 7 |
| REQ-AUTH-01 authentication passed through | 4, 5 |
| REQ-AUTH-02, REQ-AUTH-03 servers declared in configuration files, no configuration UI | 3.3, 17 |
| REQ-UI-03 rules; REQ-IMP-10 automatic replies and forwarding | 6.5; 6.6 |
| REQ-ID-01 several identities; REQ-ID-02 wildcard identities (not available here, stated as a capability flag) | 6.4 |
| REQ-IMP-01 to REQ-IMP-03 sending, message and folder actions, search | 6.2, 6.3 |
| REQ-IMP-05 near-real-time arrival; REQ-IMP-07 recipient auto-complete | 7.2, 7.8; 6.8 |
| REQ-CAL-02, REQ-IMP-08, REQ-IMP-09 calendars, editing, invitations | 6.7, 8.6 to 8.9 |
| REQ-IMP-13 operations basics | 5.4, 10.1, 17 |
| Product acceptance criteria 4 and 7 (requirements §8) | 14 |

## 2. Scope

### 2.1 Account families and who serves them

| Family | Served by | Release | Notes |
|---|---|---|---|
| Microsoft 365 work or school mailbox in Exchange Online | not in the initial scope | later decision | Full feature set remains documented for possible future use. |
| Outlook.com, Hotmail, Live (personal Microsoft account) | back-end type `graph` | R3 | Delegated access only; reduced capabilities (section 9). |
| Exchange Server on-premises, and hybrid mailboxes hosted on-premises | back-end type `imap` (D-29) | R2 | Mail only, and only where the administrator enabled IMAP and SMTP. Graph does not reach these mailboxes. The link flow detects this case (4.2 step 6). |
| Microsoft 365 through IMAP with OAuth; Exchange Web Services, ActiveSync, MAPI | not built | - | IMAP needs the same registration and consent and yields mail only. Exchange Web Services end in Exchange Online on 2027-04-01 (R09 F1). |
| National clouds (US Government, China) | back-end type `graph` with other `Authority` and `Endpoint` values | later | Some endpoints are missing there. |

Not served: Microsoft 365 group mailboxes, public folders, in-place archive mailboxes, tasks, and the creation of Teams meetings (requirements §6).

### 2.2 Feature inventory

Everything below is release **R3**. The tier orders work inside R3.

| Tier | Features (section) |
|---|---|
| must | Registration, sign-in and linking (3, 4); token cache, refresh, "attention required" (5); folders, delta sync, opening messages, message actions, body search (6.2, 7); drafts and sending with attachments (6.3); own address and discovered aliases with their check result (6.4); rules (6.5); automatic replies (6.6); calendars, events, recurrence, responding to invitations (6.7); concurrency gate, batching, throttling (7.5 to 7.7) |
| should | Contacts, read-only, for suggestions; directory search (6.8); declared send-as and send-on-behalf addresses; declared shared mailboxes, mail only (6.4); editing the master category list (8.3); free/busy, reminder snooze and dismiss, reading event attachments (6.7); change notifications (7.8); "mark all as read" and "empty folder" (6.2.4) |
| later | App-only access (4.5); national clouds; contact editing; calendar sharing; propose new time; message import into a Graph mailbox; focused/other classification in the UI; notification delivery through Azure Event Hubs or Event Grid |
| omit | Beta endpoints, the Graph SDK in product code, the People API, Teams meeting creation, Exchange Web Services |

### 2.3 What the provider relies on in the shared design

The account model, provider interfaces and API are multi-provider from R1 on (D-03). R1 and R2 must not lose these properties, which the other documents already provide: opaque checkpoints and case-sensitive message keys unique per account (04, 3.1; 06, 4.4 and 4.5); the traits `ServerStoresSentCopy` and `ServerThreadKeys` (04, 4); a connection state apart from sync progress (03, 9); named categories with a colour (D-66); rule changes applied one by one, with opaque provider data (D-71; 08, 5.3).

Three properties must be part of the interfaces of R1, although only this provider needs them (D-93):

| # | Property | Where |
|---|---|---|
| C3 | Where remote keys are stable (trait `StableRemoteKeys`), the applier treats an upsert whose key exists in another folder as a move, and applies upserts before removals across the folders of a pass. | Covered: 04, 8.10 (D-93). |
| C4 | The store can deliver an already decoded body with attachment descriptors; the structure of a message may be unknown until it is opened. | Covered: 04, 9.1 (D-93). |
| C5 | The transport receives the structured outgoing message (sender, recipients, body, attachment references, reply or forward relation), not only finished MIME. | Covered: 04, 3.3 and 07, 8.12 (D-93). |

## 3. App registration, consent and operator duties

### 3.1 Registration variants

Every deployment registers its own application in Microsoft Entra ID and declares it in the configuration file (D-29, Q26). A shared client id is not possible: the client is confidential and every redirect address must be registered exactly.

| Audience chosen at registration | `Graph:Tenant` | Use when |
|---|---|---|
| Personal accounts only | `consumers` | Required for the personal Outlook.com provider (Q4). |

Use only the consumer audience in WP-601 through WP-604. Review the delegated permissions for personal
accounts during SG-1. Omit features that depend on company or school accounts.

### 3.2 Delegated permissions per feature

cowlook requests only the scopes of the features enabled in `Graph:Features`. By definition a user can consent to all of them except the last. What stands in the way is the tenant's **consent policy**: the Microsoft-managed policy, the default for new tenants, excludes the scopes marked "blocked" from user consent for third-party applications (six named mail clients are exempt, cowlook is not). An administrator's consent for the whole organisation is therefore the documented normal case for work accounts (D-29). Personal accounts consent themselves at the first link.

| Feature | Scopes | User consent under the Microsoft-managed policy | Personal accounts |
|---|---|---|---|
| Sign-in, link, refresh, own profile and aliases | `openid`, `profile`, `offline_access`, `User.Read` | possible | yes |
| Mail: folders, messages, drafts, attachments, categories on items, report junk, search (always on) | `Mail.ReadWrite` | blocked | yes |
| Sending (always on) | `Mail.Send` | not excluded | yes |
| `MailboxSettings`: rules, automatic replies, master category list, time zone, working hours | `MailboxSettings.ReadWrite` | blocked | yes |
| `Calendar`, including free/busy | `Calendars.ReadWrite` | blocked | yes (free/busy is not supported) |
| `Contacts` | `Contacts.Read` | not excluded; `Contacts.ReadWrite` is blocked | yes |
| `Directory` search | `User.ReadBasic.All` | not excluded | not meaningful |
| `Shared`: declared shared mailboxes | `Mail.ReadWrite.Shared` | blocked | never requested |
| `Shared`: send as or on behalf of declared addresses | `Mail.Send.Shared` | not excluded | never requested |
| Editing the content of received messages | `Mail-Advanced.ReadWrite` (administrator consent by definition) | - | **never requested** |

Source: [consent policies](https://learn.microsoft.com/en-us/entra/identity/enterprise-apps/manage-app-consent-policies), read on 2026-12-27.

Rules that follow from the table:

1. The scope set of a back end is computed from its enabled features and is fixed at start-up (D-40).
2. `.Shared` scopes are never requested for personal accounts. They are never granted there, and requesting them breaks silent token renewal (R09 §2.2).
3. cowlook never changes the subject, body, recipients, reply-to addresses, Internet message id or extended properties of a message that is not a draft. From 2026-12-31 such changes need `Mail-Advanced.ReadWrite` (R09 F4). Read state, follow-up flag, categories, importance and classification stay under `Mail.ReadWrite`. Pins are therefore kept in cowlook's own store (D-75).
4. `People.Read` is not requested; the People API is in maintenance mode (R09 F13).

### 3.3 What an operator must do

None of these steps involves a cowlook user interface (REQ-AUTH-03).

1. Decide the audience (3.1) and register an application in the Entra admin centre with one redirect address, platform type "Web": `Hosting:PublicUrl` followed by `auth/graph/callback`. All `graph` back ends share it; `check-config` prints it, and it must match exactly.
2. Create the client credential. A certificate is preferred: the public part goes to the registration, the private key into a secret file (`Graph:ClientCertificateFile`). A client secret (`Graph:ClientSecretFile`) is accepted. Neither is ever stored in the database (D-48, D-68).
3. Add the delegated permissions of the enabled features (3.2) and grant tenant-wide administrator consent. In a multi-tenant registration each customer tenant's administrator consents through Microsoft's admin-consent address, and Microsoft expects a verified publisher.
4. Optionally restrict in Entra ID who may use the application, and review Conditional Access policies. The cowlook server renews the tokens, so policies bound to a location evaluate its address (unverified, SG-1).
5. Declare the back end in the configuration file (section 17) and restart.
6. Allow outbound HTTPS to the authority, the Graph endpoint and the host that receives attachment uploads (`outlook.office.com` in the global cloud).
7. Only for change notifications: make the receiver reachable from the Internet (7.8).
8. Renew the client credential before it expires; otherwise every account of the back end stops (5.4). cowlook warns from 30 days before the end date of the certificate or the date in `Graph:ClientSecretExpires`.

## 4. Sign-in and linking flows

### 4.1 Common mechanics

The three flows (link, sign-in, re-authentication) share one implementation. `Cowlook.Server` hosts the routes; the flow logic lives in `Cowlook.Providers.Graph` behind an interface that document 03 owns (D-63).

Every flow starts at `/auth/oauth/{backendId}/start` (sign-in) or through the API (linking, re-authentication; 05, 5.2) and returns to `/auth/graph/callback`, the one return address of all `graph` back ends (05, 5.19).

- **Flow.** OAuth 2.0 authorisation code with PKCE (S256) and a confidential client (D-29). Token acquisition and token cache use MSAL.NET, not `Microsoft.Identity.Web` or the ASP.NET Core OpenID Connect handler, because the flow must also serve linking under an existing session. *Proposed;* MSAL.NET on .NET 11 is unverified (SG-1).
- **Pending authorisation.** Before redirecting, the server stores a single-use record that expires after ten minutes (`auth.pending_authorization`; 06, 4.2), found through the hash of a random 256-bit `state`.
- **Binding to the browser.** Every flow is bound to a short-lived correlation cookie (HttpOnly, Secure, SameSite=Lax; D-69). Linking and re-authentication are bound to the existing cowlook session as well. This prevents login cross-site request forgery.
- **Response mode.** The request uses `response_mode=query`. The callback is then a top-level GET navigation, which carries SameSite=Lax cookies; a form post would not.
- **Callback.** `state` selects the pending record and through it the back end. The route is exempt from the request filter and protected by `state` and correlation cookie instead (D-69). The response is sent with `no-store` and a strict referrer policy and redirects at once to the stored return path, which is always relative.
- **Identity-token checks.** After redemption the server checks audience, issuer and expiry of the identity token and compares its tenant id with `Graph:Tenant` or `Graph:AllowedTenants`. Its signature is not validated a second time, because it comes directly from the token endpoint over TLS; PKCE and the single-use `state` make a nonce unnecessary. The identity of a user is the pair tenant id and object id, never the address or user principal name, which can change.
- **Nothing reaches the browser.** Tokens, the PKCE verifier and the client credential never leave the server (REQ-ARCH-02, D-48).
- **Labels.** The button that starts a flow shows the `DisplayName` of the back end, without a Microsoft logo (D-43).

### 4.2 Linking a Microsoft account to an existing principal

This is the user-initiated link of D-12, open to every signed-in principal. It needs `Linkable` on the back end and `Accounts:UserLinking:Enabled`; the entry point is a button in the account settings.

1. The browser calls `POST accounts` with the `backendId` and without credentials.
2. The server creates the pending authorisation and returns the `redirectUrl`: authority, the scope set of 3.2, `state`, the PKCE challenge, `prompt=select_account`, and a `login_hint` when the user typed an address.
3. The user signs in at Microsoft and consents if an administrator has not done so.
4. Microsoft redirects to the callback with `code` and `state`, or with `error`. The server consumes the pending record, checks the bindings and expiry, and redeems the code with the PKCE verifier.
5. The server checks the identity token (4.1) and records which scopes were granted.
6. The server probes the mailbox: it reads the profile and the Inbox folder id. "Not enabled for the REST interface" means an on-premises or unlicensed mailbox; the link is refused with a message that points to a back end of type `imap`.
7. In one transaction the server creates the account under the principal, or re-attaches an existing account with the same tenant id and object id; stores the encrypted token cache (5.1) and the incarnation marker (7.4); and writes the audit entry (D-53).
8. The account is activated (7.3), and the browser returns to the application.

Reason codes are those of 05, 5.19. A refused sign-in ends on `/signed-out`, a refused link on the settings page.

| Situation | Behaviour |
|---|---|
| The user cancels at Microsoft (`cancelled`); token endpoint unreachable (`temporarily-unavailable`) | Neutral or retryable notice; nothing is stored, the user starts again. |
| Administrator approval is missing (`approval-required`) | The notice says that an administrator of the organisation must approve the application; logged for the operator; no account. |
| Tenant not allowed for this back end (`not-allowed`) | Refused; audit entry; no account. |
| `state` unknown, expired, reused, or bound to another browser or session (`state-invalid`) | Generic notice; nothing is stored or revealed. |
| Fewer scopes granted than requested | The account is created; features whose scopes are missing are switched off (5.3). |
| The same mailbox is already linked to this principal | Treated as re-authentication of that account. |
| The same mailbox is linked by another principal | Allowed. Each link has its own token cache and cache data; the concurrency gate is keyed by mailbox, not by account (7.5). |

Unlinking (`DELETE accounts/{accountId}`) deletes the token cache, cancels change-notification subscriptions, purges the account's cache (D-50) and writes an audit entry. It does not revoke the grant at Microsoft; the settings text says where to do that.

### 4.3 Microsoft sign-in as session authenticator

Where `SignIn:OpenIdConnect` lists a `graph` back end, the Microsoft identity establishes the principal (`OpenIdConnect` with `OAuthToken`, D-09), and one redirect yields both the cowlook session and the mailbox grant. Session mechanics: 03, sections 3 and 7.

1. The sign-in page offers the back end by its display name. A typed address whose domain is listed in `Domains` redirects directly and is passed as `login_hint`. If it is the only sign-in method, the page redirects at once.
2. Steps 2 to 6 of 4.2 run with a direct redirect and without a session binding.
3. The server finds or creates the principal for (back-end id, tenant id and object id), creates the primary account on first sign-in, stores the token cache, creates the session and writes the audit entry.

Rules:

- The operator narrows who may sign in with `AllowedUsers`, `Graph:AllowedTenants` and the assignment in Entra ID.
- The cowlook session has its own lifetime and does not follow Microsoft's browser session. Signing out ends the cowlook session only; signing out at Microsoft as well is not offered in R3 (12, 4.18).
- If silent renewal for the *primary* account needs interaction, the principal's sessions end and the user signs in again (03, 7 and 9). For a merely linked account the session continues and only that account changes state.

### 4.4 Re-authentication

Re-authentication is the link flow with a target account (`POST accounts/{accountId}/actions/reauthenticate`). The server passes the stored address as `login_hint` and, when the service supplied a claims challenge, the `claims` parameter. After redemption the tenant id and object id must equal those of the target account; otherwise nothing is changed and the user is told that a different account was used. On success the token cache is replaced, the state is cleared, and the engine resumes where the checkpoints stand.

### 4.5 App-only access (later)

With application permissions the server needs no user redirect, could receive notifications for any mailbox and open team mailboxes without a personal grant. This is not part of R3 and has no configuration key (12, 4.18): cowlook would hold one credential for every mailbox in the application's scope, with its own authorisation check as the only barrier; another authenticator and an explicit principal-to-mailbox mapping would be needed; a permission granted in Entra ID beside the scoped one in Exchange is unscoped; personal accounts cannot be served; and Microsoft advises against it when a user context is available (R09 §2.2). R3 only keeps the mailbox route a value (`me` or `users/{id}`) instead of a constant.

## 5. Token handling

### 5.1 Storage

- One token cache per account, stored as a single opaque blob in MSAL's serialised form, encrypted with data protection under its own purpose string, in the durable data class (06, 4.3; D-08, D-48). It contains the refresh token and short-lived access tokens. *Proposed:* the blob is stored whole, because removing access tokens from MSAL's format is not a supported operation and the refresh token beside them is the more powerful secret.
- Beside the blob: home account id, tenant id, object id, account kind (work or personal), granted scopes, time of the last renewal (`core.oauth_link`).
- A copied database plus key ring cannot redeem refresh tokens without the client credential, which lives in a file.
- When MSAL reports a change, the blob is written in its own transaction, with a version check, before the new token is used: a lost write would lose a rotated refresh token.
- For a *linked* account the cache is kept until the account is unlinked or purged, because it is the link. For a *primary* `graph` account it is deleted when the last session has ended, unless `Credentials:WorkWhileSignedOut` is on (03, 8.6).

### 5.2 Acquisition and refresh

`GraphTokenSource` implements `IBackendCredentialProvider` of 03, 2.1 for the kind `OAuthToken` and serves every purpose.

1. The HTTP pipeline (10.1) asks for a token before every request. A token in memory is returned while it has more than five minutes left.
2. Otherwise a **single-flight** renewal runs per account; all waiting requests receive its result. Parallel renewals with the same refresh token are never sent; they can trip the service's loop detection (R09 §2.2).
3. The silent acquisition asks for the scopes that were granted, not for the configured set, so a newly enabled feature never breaks mail. At most once per activation one additional silent attempt asks for the full configured set, so that consent an administrator granted in the meantime is picked up without a redirect (unverified, SG-1). Personal accounts need a re-authentication with consent.
4. A request answered with status 401 triggers one forced renewal and one repetition. A second 401, or a claims challenge that silent renewal cannot satisfy, sets the account to `attentionRequired`.
5. Lifetimes: access tokens 60 to 90 minutes; refresh tokens of a confidential client 90 days, replaced at every use. cowlook does not declare itself capable of continuous access evaluation, which would lead to tokens that live 20 to 28 hours. *Proposed.*
6. No renewal runs for an account that is not active (D-16). A user who stays away longer than the refresh-token lifetime signs in at Microsoft again.

### 5.3 Connection states of a Graph account

States and reasons are those of 03, section 9, in the spelling of the account's `connection` object (05, 5.2). They are separate from sync progress (`sync`) and announced on the event stream.

| Situation | `connection` | Effect on the engine | What the user sees |
|---|---|---|---|
| Tokens can be renewed silently | `active` | Normal | Nothing |
| A configured feature needs a scope that was not granted | `active`, the feature is listed in `missingFeatures` | Mail and all granted features continue; the feature's capability flag is off, calls for it answer `permission-missing` | A notice on the feature's settings page with a "grant access" action (work accounts: a hint that an administrator must approve) |
| Interaction is required: refresh token expired or revoked, multi-factor or Conditional Access demand, claims challenge | `attentionRequired`, `reauthentication-required`, action `redirect` | The sync loop parks, checkpoints stay, queued operations wait; other accounts are unaffected | A banner with "sign in again" (4.4). Cached data stays readable; every write is refused with `account-needs-auth` |
| Consent was withdrawn, or `Mail.ReadWrite` is missing | `attentionRequired`, `consent-required`, action `redirect` or `contactAdministrator` | as above | The same, or "contact your administrator" |
| The token endpoint rejects the client itself: expired or wrong credential, deleted registration, disabled application | `unavailable`, `back-end-fault`, action `contactAdministrator` | All accounts of the back end park; calls answer `account-unavailable` | A notice that the administrator must act; no re-authentication button |
| A *linked* account needed attention longer than `Retention:AttentionRequiredGrace` (default 7 days) | unchanged | The cache is purged (D-50); link record and settings stay | The account is shown as disconnected with "sign in again" |

Independently of this, `Retention:AccountPurgeAfter` applies to every account.

Classification uses the exception type and OAuth error fields reported by MSAL, never the wording of messages. Transient failures of the token endpoint (time-out, 5xx) are retried with backoff and do not change the state.

### 5.4 Back-end faults and health

A rejected client credential is logged once per occurrence with back-end id and error code and reported as "degraded" (12, 7.3). Metrics give the number of accounts that need attention and the days left on the credential. A fault of one back end never stops the host or other back ends (D-38).

## 6. How the provider implements the provider interfaces

### 6.1 Composition

The interfaces are defined in the documents named below; this section describes only how Graph fulfils them.

| Interface (owner) | Class in `Cowlook.Providers.Graph` | Section |
|---|---|---|
| `IMailStoreProvider` (04, 3.2) | `GraphMailStore` | 6.2, 7 |
| `IMailTransportProvider` (04, 3.3) | `GraphMailTransport` | 6.3 |
| `ISenderGrantProvider` (07, 4.1); `ProbeSenderAsync` is not supported | `GraphSenderGrantSource` | 6.4 |
| `IRuleProvider` (08, 2.1) | `GraphRuleProvider` | 6.5 |
| `IMailboxSettingsProvider` (08, 2.1) | `GraphMailboxSettingsProvider` | 6.6 |
| `ICalendarProvider`, `ICalendarObjectParser` for `GraphJson` (09, 3.2 and 3.5) | `GraphCalendarProvider`, `GraphEventParser` | 6.7 |
| `IContactsProvider`, `IDirectoryProvider` (09, 3.4) | `GraphContactsProvider`, `GraphDirectoryProvider` | 6.8 |
| `IBackendCredentialProvider` (03, 2.1) | `GraphTokenSource` | 5.2 |
| change signals (`WatchAsync`, calendar probe) | poll scheduler, `GraphChangeNotificationReceiver` | 7.2, 7.8 |

Every Graph call carries an immutable account context, including the account kind, the granted scopes and the mailbox route (`me`, or `users/{address}` for a shared mailbox). The provider references `Cowlook.Core` only (D-63) and holds no state between calls except the token cache copy, gate and throttle state, and upload sessions in flight.

### 6.2 Mail store

#### 6.2.1 Folders

- **Listing.** The folder delta function returns the whole tree flat with parent ids and item counts. Hidden folders are not requested.
- **Roles.** v1.0 has no role property on a folder. At activation the provider resolves the well-known names of 8.1 to ids in one batch; status 404 leaves a role unassigned. The result is refreshed when a well-known id is no longer in the tree.
- **Counts.** The folder delta is not relied on to report count-only changes (unverified); after a pass that changed a folder the provider re-reads that folder's total and unread counts, which also feed the drift check (7.4).
- **Writes** map one-to-one to Graph calls and return the confirmed folder (D-18). Deleting or moving a folder that carries a role is refused before any call.
- **Full mailbox.** The folder delta can be refused because the mailbox is over quota while ordinary folder reads still succeed (R09 F5). The account then works from its cached tree or a plain paged listing, an "over quota" notice is shown, and the delta is retried with backoff.

#### 6.2.2 Message metadata

Each tracked folder is synchronised with the message delta function (D-29). Every request carries the immutable-id preference (8.5). The property selection is fixed for the lifetime of a cursor:

```
id, parentFolderId, conversationId, internetMessageId, changeKey,
subject, bodyPreview, from, sender, toRecipients, ccRecipients, bccRecipients, replyTo,
receivedDateTime, sentDateTime, lastModifiedDateTime,
isRead, isDraft, flag, importance, hasAttachments, categories,
inferenceClassification, isReadReceiptRequested
```

plus an expansion of two read-only extended properties, message size and the "last action" marker (8.2). Its cost and its availability on personal accounts are unverified (SG-2); if it fails, size and markers are unknown for that account.

- Before a message is opened only the has-attachments flag is known, which does not count inline images; the attachment list exists after the first open (C4).
- Delivery headers are not fetched during sync, so reply-identity selection uses the steps of D-21 that do not need them.
- Changes are merged into the cached row: a property that is present in a delta item, including an explicit null, replaces the cached value; an absent property keeps it. Whether an update always carries every selected property is unverified (SG-2). Appliers are idempotent, because the service may replay changes.
- Items of other kinds that Exchange keeps in mail folders (for example deleted calendar items in Deleted Items) arrive as messages without sender or received time. They get the message kind "other" and the creation time, and lists hide them by default. *Proposed.*

#### 6.2.3 Opening a message

Bodies are fetched when a message is opened (D-23, D-45).

1. One request reads the body, the Internet message headers and the attachment metadata. Whether it can carry the attachment expansion is unverified; the fallback is a second request. Attachments are always requested with a metadata selection, because otherwise every attachment's content is returned.
2. The body is requested in its original form (`outlook.allow-unsafe-html`), not in the pre-cleaned form the service returns by default. *Proposed:* the layers of D-45 then treat all back-end types alike; the pre-cleaned form could never replace them (10, 3.11). The service delivers one body, HTML or text, not alternatives.
3. Inline attachments are fetched individually (batched) into the blob cache, because their content id is only present on the full attachment object.
4. Decoded body, headers and attachment descriptors go to the rendering pipeline of document 10; its result travels as D-59 describes. The provider never returns raw markup to the API layer.
5. Other attachments are streamed on demand. An attached Outlook item arrives as MIME, vCard or iCalendar text; a reference attachment (cloud link) is shown as a link.
6. The complete message as MIME is generated by the service and is not byte-identical to what was received.

Status 404 means the message is gone; the row is removed. An account that needs attention answers from the blob cache if it can.

#### 6.2.4 Writes

| Unified action | Graph call | Notes |
|---|---|---|
| Read state, follow-up flag, categories, importance | Update of the message with only those properties | Idempotent "set to" updates; safe to repeat. |
| Move, archive | Move action (archive: to the folder with the archive role) | The immutable id is kept; only the folder of the row changes (D-24). |
| Copy | Copy action | Creates a new remote id and a new row. |
| Delete | Move action to the deleted-items folder | The explicit move returns the confirmed item. |
| Delete inside the trash folder | Delete call | Believed to move the item to the recoverable-items area, as Outlook does (unverified, SG-4). |
| Permanent delete | Permanent-delete action | Only where the UI asks for it explicitly. |
| Report junk, not junk | Report action with the move option | Not in every national cloud; fallback: a plain move to or from the junk folder. |

Several items are sent as JSON batches with per-item results (7.6). "Mark all as read" and "empty folder" have no single call; they iterate the folder in chunks inside the request (04, 10).

On a write, 404 removes the row and the item is reported as `not-found`; a conflict leads to one re-read and one repetition.

#### 6.2.5 Search

For body search (04, 11) the provider translates the free-text terms into the service's keyword query language and runs the query against the mailbox or one folder. Results are immutable ids; ids that are not yet cached are read in batches with the selection of 6.2.2 and inserted. The service returns at most 1,000 hits, ordered by sent time; at the limit the account reports `isTruncated` (05, 5.10). The search term is sent without filter or order clauses, because their combination is unverified; the engine applies the remaining conditions.

### 6.3 Mail transport

Sending is the queued operation of 07, section 8. The Graph transport builds a server-side draft from the structured outgoing message (C5) and sends it. The one-call send action and MIME upload are not used: large attachments need upload sessions on a draft, and whether a From header in uploaded MIME is honoured is unverified (SG-3).

| Stage (07, 8.2) | Public stage (05, 5.9) | What happens on Graph |
|---|---|---|
| `Building` | `building` | **Draft.** The remote draft of the compose session is updated or created. A reply or forward uses the corresponding "create draft" action on the original, with cowlook's own body; this links the conversation and lets Exchange mark the original. The server builds the single From mailbox and sets the operation's Message-ID (writable only on a draft; whether Exchange keeps it on sending is SG-3). The remote draft id is stored before the next step. Until SG-3 has shown that a forward draft can be created without recipients, such a draft stays in cowlook's own store. |
| `Building` | `uploading` | **Attachments** are reconciled with the compose model. Files under 3 MB are added in one call; files from 3 MB to 150 MB go through an upload session: sequential ranges of at most 3 MiB are PUT to the pre-authorised address, without a bearer token, after its host was checked. The next expected byte is stored, so a restart resumes. Attachments inherited by a forward draft are matched by name, size and content id (unverified); on a mismatch all are replaced. |
| `Submitting` | `submitting` | The data-started marker is written, then the send action is called once. Status 202 means accepted for transport (`Submitted`); later failures arrive as non-delivery reports. |
| instead of `SavingCopy` | `confirming` | cowlook appends nothing (D-70; `sentCopy` is `byServer`). The provider reads the item by its immutable id with backoff for up to 60 seconds until it is no longer a draft and sits in the sent-items folder, where Exchange files it asynchronously. |
| `Completing` | `completing` | For a sender other than the primary address, the From of the sent copy is compared with the requested address, `sentFrom` is set when they differ, and the identity is updated (6.4). Marking the original and removing the draft are done by Exchange. |

Answers to the send action:

| Answer | Meaning | Action |
|---|---|---|
| 202 | accepted | continue |
| 429 | rejected before processing | wait as instructed (7.7) and repeat; this is safe |
| 403 `ErrorSendAsDenied` | the mailbox may not send as that address | fails with `sender-denied`; identity `Denied`; grants refreshed |
| other 4xx | definite failure | fails with `recipient-refused`, `message-too-large` or `message-refused`; the draft is editable again |
| time-out, connection loss, 5xx | **outcome unknown** (`send-outcome-unknown`) | never repeated automatically (D-18). The provider looks for the sent copy for two minutes. If it appears, the operation completes; otherwise the user decides (07, 8.9). |

Exchange sets the envelope sender itself and files the sent copy in the mailbox the request was addressed to (D-70); an identity's own Sent folder setting does not apply. Send-later is offered only where `Credentials:WorkWhileSignedOut` is on for the back end (D-60), although a stored refresh token would allow it technically.

### 6.4 Sender grants and From policy

#### 6.4.1 Grants

Exchange has no wildcard grant. The provider derives grants of kind *exact address* only (D-21; sources of 07, 3.3):

| Source | How it is obtained | Initial capability |
|---|---|---|
| `GraphPrimary` | Primary address from the profile | `Confirmed` |
| `GraphAlias` | Proxy addresses of the profile with the lower-case prefix `smtp:`; the upper-case prefix `SMTP:` marks the primary address. Personal accounts do not expose aliases this way (unverified, SG-9). | `Unknown` |
| `Configuration` | Send-as and send-on-behalf addresses declared in `SenderGrants:Patterns`; needs the feature `Shared` | `Unknown` |
| `GraphSharedMailbox` | The primary address of a mailbox in `Graph:SharedMailboxes`. No aliases: Exchange does not honour aliases of shared mailboxes outside one special case in its own web client (R09 F8). | `Unknown` |

**Aliases are unconfirmed until proven.** Microsoft offers sending from aliases as a tenant setting and describes it for its own Outlook clients only; no Microsoft page says that Graph honours an alias in the From property, and another client's code expects a silent replacement by the primary address (R09 F8). Graph also has no call that lists the mailboxes a user may send as, and no dry-run probe. So every real send from another address is checked (SG-3):

| Observation | Capability (07, 11) |
|---|---|
| The sent copy shows the requested address | `Confirmed`. If the Sender differs from the From, recipients see "on behalf of" (`isOnBehalf` of the identity). |
| The sent copy shows the primary address | `Rewritten`. The user is told, and the identity shows a warning. |
| The send action answered `ErrorSendAsDenied` | `Denied`. The identity cannot be used. |

#### 6.4.2 From policy

No wildcard identity and no typed From address are offered (D-21); an address outside the list is refused with `sender-not-granted` (07, 4.1). Every send from an address other than the mailbox's own is audited (D-53). Signatures are stored by cowlook; the service exposes none.

#### 6.4.3 Shared mailboxes as delegated accounts

Tier: should. *Proposed.* A mailbox declared in `Graph:SharedMailboxes` that the user may open is its own account under the same principal, with the token source of the owner account and the route `users/{address}`. It has its own gate and checkpoints. Its capabilities are reduced to mail: no rules, no mailbox settings, no master category list, no change notifications, no attachments above 3 MB on drafts (upload sessions are refused there). Losing access (status 403 or 404 on its route) disables that account with the reason "access lost"; it never changes the state of the owner account. Users cannot declare shared mailboxes themselves (12, 4.18).

### 6.5 Rules

Rules of a Microsoft mailbox are individual objects on the Inbox. The mapping of conditions and actions to the 30 Graph predicates and 11 actions, the list of what Graph cannot express, and the read-modify-write procedure are in 08, sections 5.1 to 5.3. In addition:

1. **Read.** There is no delta for rules. The list is read at activation, when the rules page opens, and before and after every write.
2. **Write.** The API replaces the rule set as a whole with a version check; the provider applies the differences rule by rule (D-71). If a step fails, the earlier steps stay applied; the provider re-reads the list and reports an outcome per rule.
3. **Nested objects.** Microsoft's example shows that an update replaces `conditions`, `exceptions` and `actions` as a whole. Complete objects with an explicit `null` for every removed member (08, 5.3) are correct either way (SG-6).
4. **Order.** Reordering updates the `sequence` of the affected rules in one dependent batch and re-reads the list, because Exchange may renumber.
5. **Protected rules.** Rules created in Outlook with conditions or actions the API does not expose may appear without them, and an update might destroy the hidden parts (unverified, SG-6). Rules that are read-only or contain nothing the mapping recognises are listed but not editable; only deletion is offered.
6. **Forwarding.** Forward and redirect actions are audited (D-53). Tenants often block external automatic forwarding (unverified), which shows as a rule in error.

### 6.6 Automatic replies, forwarding, junk lists

The mapping is in 08, 11.4. Forwarding (possible as a rule) and blocked or safe senders are not exposed by the service; their pages are hidden. For automatic replies the service accepts a schedule only for a future period, which the provider validates before the call. The answer to an update contains only what was sent, so the setting is read again and that state is stored (D-18). Both messages are HTML and pass the sanitiser before display.

Working hours and mailbox time zone are read once at link time to seed the settings document when the user has chosen none. Tier: should.

### 6.7 Calendars

#### 6.7.1 Calendar list

The provider maps name, colour, edit right, default flag, removable flag and owner to `RemoteCalendar` with its flags (09, 3.3). Calendars shared by others that appear in the list are included with their rights (reading their events may need the shared-calendar scope; unverified, SG-5); calendar groups are ignored. The service's colour is one of nine named values and its hexadecimal colour is read-only, so a colour the user picks is stored by cowlook and written through only when it equals one of them (09, 11.3).

#### 6.7.2 Events

- **Source of occurrences.** `ExpansionMode.Server`: for every visible calendar the provider runs the calendar-view delta over a fixed window (7.1), and the service expands recurring series. The occurrences enter the occurrence rows without cowlook's expander (09, 8.4).
- **What a delta item contains is unverified** (SG-5); plain occurrences may carry only identity and times. The provider therefore treats items by type. A single instance, a series master and an exception must be complete; if subject or body is missing, the item is read again in a batch. A plain occurrence stores its times and inherits the rest from its master, which is read before its occurrences are committed.
- **Outside the window** a request is answered by a direct calendar-view call (`QueryRangeAsync`); the result is not tracked.
- **Raw data.** The JSON of masters, single instances and exceptions is the raw resource of D-26 (format `graphJson`).
- **Declined meetings.** Exchange removes a declined event unless the mailbox is set to keep it; the UI must expect the event to disappear.

#### 6.7.3 Writes

| Command (09, 8.7) | Graph call | Notes |
|---|---|---|
| `CreateEvent` | Create in the chosen calendar with `transactionId` set to the operation id | The service recognises a repeated create, which makes the retry idempotent (D-18). |
| `UpdateSeries` (also single events) | Update of the event or master | For meetings Exchange decides which changes notify attendees; neither a message nor an audience choice can be honoured (section 18). Removing a recurrence needs an explicit JSON `null`. |
| `UpdateOccurrence`, `DeleteOccurrence` | Update or delete of the occurrence id | An update turns the occurrence into an exception. |
| `SplitSeries` | Shorten the master's range to end before the chosen occurrence, then create a new series | Two calls; if the second fails, the first is reverted. |
| `TruncateSeries` | Shorten the master's range | |
| `DeleteEvent` | Delete, or the cancel action with a message for an own meeting | Deleting an own meeting sends cancellations. For a meeting the user attends the UI offers to decline instead; a plain delete sends no response (unverified). |
| `Respond` | Accept, tentative or decline action with `message` and `sendReply` | |
| `StoreInvitation`, `ApplyAttendeeReply` | not used | Exchange does both. |

Rules that the six Graph patterns cannot express are rejected with `recurrence-unsupported` before any call (8.7).

#### 6.7.4 Invitations and responses

The scheduling mode is `server` and `InboundScheduling` is `BackEnd` (D-27; 09, 10): Exchange sends and applies invitations, updates, cancellations and responses; cowlook does neither for a Graph account.

- **Detection.** A delta item that is an event message is stored with the message kind invitation, cancellation or response. No calendar part has to be fetched (compare D-111).
- **Reading pane.** Opening such a message reads the associated event through the event expansion and shows its stored state. A response triggers a calendar pass at once.
- **Organiser.** The organiser is always the mailbox itself; aliases and declared addresses cannot organise (D-26).

#### 6.7.5 Further calendar functions

- **Reminders** (must): one per event, raised by cowlook from its occurrence rows. Snooze and dismiss (should) are written through to the event, so other clients agree.
- **Free/busy** (should): schedule query for a list of addresses and a period; work accounts only.
- **Event attachments** (reading: should; adding: later): the same content calls as for messages.
- **Join link** of an online meeting (should): read and shown; online meetings are not created.

### 6.8 Contacts and directory

- **Contacts.** Tier: should; suggestions only (Q6). Child folders directly below the default contacts folder are synchronised with the contact delta, which the reference documents per folder; for the default folder the provider pages through the plain list and reconciles by id and change key (SG-9). Contacts feed the suggestion index (09, 13).
- **Directory search.** Tier: should, work accounts, only with the feature `Directory`: an online query against the organisation's user list, merged into the suggestions (09, 13.2).

## 7. Synchronisation design

### 7.1 Checkpoints and cursors

A Graph checkpoint holds the complete next link or delta link the service returned. It is never parsed or rebuilt; before every use its scheme and host are compared with `Graph:Endpoint`, so a bearer token is never sent anywhere else. Data and checkpoint are committed in one transaction per page (D-17).

| Checkpoint kind (06, 4.4) | Cursor | Extra fields |
|---|---|---|
| `mailFolder` | next link while a round runs, delta link between rounds | phase (`initial`, `incremental`, `reconcile`), round generation, time of the last full round |
| `calendar` | the same, of the calendar-view delta | window start and end |
| `folderList`, `addressBook` (child folder) | delta link | - |
| `addressBook` (default folder), `rules`, `categories`, `calendarList`, `mailboxSettings` | none | time of last read, content hash |

**Calendar window.** The delta token of a calendar view encodes its start and end and never moves. The window is anchored at month boundaries: it starts `Calendar:OccurrenceWindow:MonthsBack` before the current month and ends `MonthsAhead` plus three months after it. It is re-anchored with a fresh full round when less than `MonthsAhead` remains, which is about every three months, and when the setting changes. *Proposed.* A re-anchoring round replaces the calendar's occurrence rows.

**Cursor expiry.** A delta call answered with status 410 or the "sync state not found" code resets only that container: the phase becomes `reconcile`, a new round starts, and cached rows are kept and matched (7.4). The service gives delta tokens no fixed lifetime and evicts older ones, so a fresh round is never started without need.

### 7.2 Sync passes and polling

A Graph account has no connection to hold open. While the account is active (D-16) a scheduler behind `WatchAsync` signals containers as due. A pass calls the stored delta link of each due container, follows next links to the end and commits page by page.

| Container | Interval while active (*proposed*) |
|---|---|
| Inbox | 30 s (`Graph:ActivePollInterval`; the other rows scale with it) |
| Folders the client queried in the last few minutes; Drafts and sent items after an own send; default calendar | 2 min |
| Folder hierarchy; other calendars | 5 min |
| All other folders | 15 min, spread evenly |
| Rules, categories, mailbox settings, calendar list | 15 min, and when the related settings page opens |
| Contacts | 30 min |

Thirty folders and three calendars cost roughly 70 requests per ten minutes, far below the limit. After every own write the affected containers are polled at once; at activation one catch-up pass runs over all containers, hot ones first. When the service throttles, all background intervals of the mailbox double for ten minutes. After the linger time the scheduler stops, unless `Sync:AlwaysOn` is set; the next activation continues from the checkpoints.

### 7.3 Initial sync of a large mailbox

1. **Basics** (one batch plus one delta round): profile, mailbox settings, categories, folder hierarchy, folder roles.
2. **Inbox head.** A plain list call returns the newest 50 Inbox messages. The user sees mail after this step.
3. **Inbox round.** The message delta of the Inbox starts, ordered by received time descending and without a date filter, because a filtered delta returns at most 5,000 messages.
4. **Head polling.** Until the Inbox round has produced its first delta link, step 2 is repeated every 30 seconds so that new mail appears. Whether a long round reports mail that arrives while it runs is unverified (SG-2). Upserts by immutable id make the overlap harmless.
5. **Calendars.** Calendar list, the default calendar, then the others.
6. **Other folders.** Drafts and sent items, then the rest ordered by recent activity, each with a full round. Rules and contacts follow. A folder switches to `incremental` when its round returns a delta link.

Properties:

- At most two rounds run at the same time (7.5). A round is resumable: after a pause or restart the stored next link continues it. The lifetime of a next link across hours is unverified (SG-2); if the service rejects it, the round restarts and cached rows are upserted again.
- The coverage of a folder in phase `initial` is the received time of the oldest committed row, provided the service honours the requested order (SG-2); otherwise the folder reports no coverage until its round is complete.
- The estimate until SG-2 is 10 to 20 minutes for 100,000 messages.
- `Sync:MetadataHorizon` is applied when changes are committed; a delta link can only be obtained by enumerating the complete folder.

### 7.4 Removals, moves and reconciliation

A message keeps its immutable id when it moves. A move made by another client therefore appears twice: as a removal in the delta of the source folder and as an upsert with the same id in the delta of the destination. Deleting in Outlook is such a move. The public id must survive this in either order (D-24); the header fingerprint of D-24 is not used.

1. Within a pass, upserts are applied before removals. An upsert whose remote id exists in another folder of the account is a **move**: the row's folder is changed in place.
2. A removal is applied only if the row still belongs to the folder that reported it.
3. When a folder reports removals, the same pass also polls the usual destinations (deleted items, archive, junk, Inbox) before removals are finalised.
4. Removals that are still unexplained are verified, up to 200 per pass, by a batched read of id and parent folder. Status 404 or an untracked folder (for example the recoverable-items area) confirms the deletion; a tracked folder means a move. Above the cap removals are applied without verification; a later upsert then creates a new row.
5. Removals of ids that are not cached are ignored.

**Reconciliation after a full round** (phase `reconcile`, and every re-anchored calendar round): the ids a round delivers are recorded under its generation number. Rows of the container that it did not deliver are candidates, verified as in rule 4 before they are removed, so an expired cursor never empties a folder.

**Drift check** (the periodic reconcile of D-17). A difference between the service's counts and the cache that persists over two passes schedules a full round for that folder, at background priority and at most once per day. There is no unconditional periodic round. *Proposed.*

**Incarnation** (D-17, D-67). At every activation tenant id, object id and Inbox folder id are compared with the stored marker before anything is served; 06, 9.3 defines the consequences.

### 7.5 The per-mailbox concurrency gate

The service allows four concurrent requests per application and mailbox (D-29). Every request passes one gate per app registration and mailbox: two principals who linked the same mailbox share it, and different mailboxes do not slow each other.

```csharp
internal interface IGraphMailboxGate
{
    // weight: 1 for a single request or a dependent batch, min(4, steps) for an unordered batch.
    ValueTask<IAsyncDisposable> EnterAsync(WorkClass work, int weight, CancellationToken ct);  // WorkClass: 04, 3.1
    void PauseUntil(DateTimeOffset notBefore);          // set by throttling answers (7.7)
}
```

| Group | Work classes | Share of the four permits (*proposed*) |
|---|---|---|
| Interactive | `Interactive`, `UserOperation`, `InteractiveFill`: opening a message, a user's write, search, a send | may use all four |
| Live | `LiveSync`: Inbox and calendar polls, polls after own writes, send confirmation | together with Background at most three |
| Background | `Backfill`, `Prefetch`, `Maintenance`: initial and reconcile rounds, cold folders | at most two |

Waiters are served by class, then in arrival order. A permit is held until the response body has been read completely. `Graph:MaxConcurrentRequestsPerMailbox` can lower the number of permits; a constant caps concurrent requests across all mailboxes of a back end.

### 7.6 Batching

A JSON batch combines up to 20 requests: hydration and verification reads, multi-item writes, role resolution, inline attachments.

- Every step repeats the headers it needs, in particular the immutable-id preference and the content type; headers of the outer request do not apply to steps.
- An unordered batch lets the service run up to four steps of one mailbox at once, so it takes up to four permits. Background work therefore sends **dependent** batches (each step depends on the previous one), which run one at a time and cost one permit. Interactive multi-item writes may use unordered batches.
- Each step has its own status; results are matched by id, never by order. Steps answered with 429 are repeated alone after their wait time, steps that failed because of an earlier one (424) once after the cause is handled.
- A batch never mixes mailboxes and never contains a send action.

### 7.7 Throttling and retry

1. A 429 or 503 answer with a wait time pauses **the whole mailbox** for Live and Background work (`PauseUntil`), not just the request.
2. Background and Live requests are repeated up to three times; the wait is the service's value, capped at 300 seconds, or exponential backoff with jitter starting at two seconds.
3. An Interactive request waits only if the remaining pause is at most two seconds. Otherwise it fails at once with `provider-busy` and the wait time; the client shows a short notice and repeats.
4. Only idempotent requests are repeated automatically: reads, "set to" updates, deletes, creates with a transaction id, and a send action that was answered with 429. Draft creation and copy are repeated only when the answer proves that the request was not processed.
5. Uploads pass a byte budget per mailbox below the upload limit; an upload that would exceed it waits and the operation shows its progress.
6. Time-outs: 30 seconds for ordinary requests, 100 seconds for a batch, an idle time-out instead of a total one for streamed transfers.

### 7.8 Change notifications (optional trigger)

Tier: should. Notifications only shorten the delay; delta polling stays mandatory (D-29).

- **Enablement.** `Graph:Webhooks:Enabled`, off by default; `Hosting:PublicUrl` must be reachable from the Internet.
- **Subscriptions.** For an active account's own mailbox: one for messages and one for events, without resource data, with a random client state each and a lifecycle address. They are requested for 48 hours, renewed daily and deleted when the account becomes inactive or is unlinked. Shared mailboxes cannot be subscribed with delegated permissions.
- **Receiver** (`/hooks/graph/{backendId}`; 05, 5.19). It echoes the token of the validation request as plain text. For notifications it checks the size limit, looks up the subscription, compares the client state in constant time, queues a trigger and answers 202 within three seconds; unknown subscriptions are dropped with the same answer. Nothing else in the payload is trusted. The route is exempt from the session and the request filter (D-69) and has its own rate limit.
- **Effect.** Triggers are coalesced for two seconds. A message trigger starts a pass over the Inbox and recently used folders and marks all others as due; an event trigger starts one over the calendars. The lifecycle notices renew the subscription, recreate it or start a catch-up pass.
- **Fallback.** If creation or validation fails, the health output says "notifications degraded", polling continues unchanged and creation is retried hourly. While notifications work, the Inbox interval is relaxed to five minutes.

## 8. Mapping tables

### 8.1 Folders

| Graph well-known name | cowlook role | Treatment |
|---|---|---|
| `inbox`, `drafts`, `sentitems`, `deleteditems`, `junkemail`, `archive` | Inbox, Drafts, Sent, Trash, Junk, Archive | synchronised |
| `conversationhistory`, `clutter` | none | synchronised as ordinary folders when present |
| `outbox`, `syncissues`, `conflicts`, `localfailures`, `serverfailures`, `scheduled`, `searchfolders`, `recoverableitemsdeletions` | none | not synchronised |
| `msgfolderroot` | root | not shown; parent of the top-level folders |

Folder identity is the Graph folder id, never the name or path. The UI shows cowlook's localised role names for role folders.

### 8.2 Message fields and flags

| Field (05, 5.5) | Graph source | Remarks |
|---|---|---|
| `isUnread`, `isDraft`, `importance`, `from`, `sender` | `isRead`, `isDraft`, `importance`, `from`, `sender` | Sender and From differ for "on behalf of". |
| `isFlagged`, `followUp` | `flag` | None, flagged, complete, with dates; richer than the IMAP flag. |
| `isAnswered`, `isForwarded` | "last action" extended property (`Integer 0x1081`; 102 and 103 for replies, 104 for a forward; from memory), read-only | Best effort (unverified, SG-2). Set by Exchange when a linked draft is sent. |
| `hasAttachments` | `hasAttachments` | Excludes inline images. |
| `size` | extended property `Integer 0x0E08`, read-only | Nullable. |
| `preview` | `bodyPreview` | At most 255 characters. |
| `categoryIds` | `categories` | Names; see 8.3. |
| `isPinned` | none | Kept by cowlook, keyed by the immutable id (D-75; 06, 4.6). |
| `classification` | `inferenceClassification` | Focused or other. UI later, without Microsoft's product name (D-43). |
| `kind` | OData type of the item and meeting message type | `mail`, `invitation`, `cancellation`, `response`, `other`. |
| none | `isReadReceiptRequested` | Stored for a later feature. |
| free keywords, IMAP's deleted marker | none | Capability off; a delete is a move. |

### 8.3 Categories

A category is a name that refers to the mailbox's master list; the list gives each name one of 25 colour presets or none. Messages and events carry names only. Microsoft publishes no colour values, so each preset is drawn with a palette key of `../specs/ui-01-design-system.md` (4.4 there; *proposed*):

| Presets, in the order from `preset0` | Palette key |
|---|---|
| 0 Red, 1 Orange, 2 Brown, 3 Yellow, 4 Green, 5 Teal | `red`, `orange`, `brown`, `yellow`, `green`, `teal` |
| 6 Olive, 7 Blue, 8 Purple, 9 Cranberry | `seafoam`, `blue`, `purple`, `burgundy` |
| 10 Steel, 11 DarkSteel, 12 Gray, 13 DarkGray, 14 Black | `platinum` |
| 15 to 24 DarkRed, DarkOrange, DarkBrown, DarkYellow, DarkGreen, DarkTeal, DarkOlive, DarkBlue, DarkPurple, DarkCranberry | the key of the base colour |

- The stored value is the preset, so a round trip never changes a colour in Outlook. A name that is missing from the master list is shown without colour.
- Creating a category and changing its colour are direct calls. A name cannot be changed: renaming is a queued operation that creates the new category, re-tags the items and deletes the old one.
- Without the mailbox-settings scope the master list cannot be read; names still work and cowlook assigns colours.

### 8.4 Conversations

The thread key of a message is the service's `conversationId`, as in Outlook. Header-based threading is not applied.

### 8.5 Ids

Graph ids are remote keys and never leave the server (D-24).

| Object | Remote key | Properties |
|---|---|---|
| Mailbox | tenant id and object id | Stable when address or sign-in name changes. |
| Folder, calendar, contact folder | `id` | Stable; containers have no immutable variant and need none. |
| Message, attachment, event, contact | immutable id, requested with the preference header on **every** request, batch step and subscription | Stable across folders; changes when an item moves to an archive mailbox or is imported again. |
| Occurrence of a series | occurrence id, with series master id and original start | Stability is unverified (SG-5); the neutral key is series plus original start (09, 6.4). |
| Rule, category | `id` | |

Two ids can differ only in letter case. A request without the preference header would silently return the changing id form, so the client pipeline adds it centrally and a test asserts it.

### 8.6 Events

Attendees, categories, description and join link are mapped in 09, 6.5. In addition:

| Neutral concept | Graph |
|---|---|
| Series key | immutable `id` of the master, `iCalUId`, `changeKey` |
| Kind | `type`: single instance, series master, occurrence, exception |
| Override | exception with `seriesMasterId` and `originalStart` |
| Cancelled occurrence | absent from the view; no exception-date list is needed |
| Location; organiser, my role; cancelled | `location`, `locations`; `organizer`, `isOrganizer`; `isCancelled` |

### 8.7 Recurrence

The rule texts belonging to the patterns are in 09, 8.6. The provider converts in both directions; the flag `FreeFormRecurrence` is off.

| Graph `type` with properties | Rule parts |
|---|---|
| `daily`: `interval` | `FREQ=DAILY` |
| `weekly`: `interval`, `daysOfWeek`, `firstDayOfWeek` | `FREQ=WEEKLY`, `BYDAY`, `WKST` |
| `absoluteMonthly`: `interval`, `dayOfMonth` | `FREQ=MONTHLY`, `BYMONTHDAY` |
| `relativeMonthly`: `interval`, `daysOfWeek`, `index` | `FREQ=MONTHLY`, `BYDAY`, `BYSETPOS` 1 to 4 or -1 |
| `absoluteYearly`: `interval`, `month`, `dayOfMonth` | `FREQ=YEARLY`, `BYMONTH`, `BYMONTHDAY` |
| `relativeYearly`: `interval`, `month`, `daysOfWeek`, `index` | `FREQ=YEARLY`, `BYMONTH`, `BYDAY`, `BYSETPOS` |
| range `endDate`; `numbered` with `numberOfOccurrences`; `noEnd` | `UNTIL` at the end of that date in the range's zone; `COUNT`; neither |

On write the provider also accepts an ordinal day (`BYDAY=2TH`) and converts it to a relative pattern. It never drops a part of a rule silently; `COUNT` and `BYSETPOS` survive in both directions. Not expressible, and rejected: sub-daily frequencies, `BYYEARDAY`, `BYWEEKNO`, several month days, several months, other set positions, additional dates, and more than one rule.

### 8.8 Time zones

Zone names are resolved by `ITimeZoneCatalog` (09, 3.5 and 14.2).

| Direction | Rule |
|---|---|
| Read | Requests carry no time-zone preference; the service then answers in UTC. A timed event becomes `Zoned`: the UTC instant plus the IANA zone that corresponds to `originalStartTimeZone`, usually a Windows name. The original string is kept as `SourceZoneId`. |
| Unknown or custom zone (`tzone://Microsoft/Custom`) | Fixed offset with the flag `ZoneFallback`. |
| All-day | `isAllDay` maps to `Date` with an exclusive end. *Provisional:* the date is the date part of the returned start. How the service represents all-day events of other zones is unverified (SG-5). |
| Floating | Not representable; capability off. |
| Write | Local wall time plus the Windows zone name of the IANA zone; the service accepts every Windows name but only some IANA names. An event can therefore be read back with the primary IANA zone of the same Windows zone (another city with identical rules). |

### 8.9 Reminders, show-as, sensitivity, responses

| Neutral (09, 6.5) | Graph | Remarks |
|---|---|---|
| Reminder | `isReminderOn`, `reminderMinutesBeforeStart` | Exactly one or none. |
| `ShowAs` | `showAs`: `free`, `tentative`, `busy`, `oof`, `workingElsewhere`, `unknown` | `unknown` is displayed as busy; the raw value is kept. |
| `Classification` | `sensitivity`: `normal`, `personal`, `private`, `confidential` | `personal` reads as normal. The raw value is written back unchanged unless the user changes it. |
| My response | `responseStatus`: `none`, `organizer`, `tentativelyAccepted`, `accepted`, `declined`, `notResponded` | |
| Attendee role | `type`: `required`, `optional`, `resource` | |

## 9. Capabilities and limits

The flags are spelled as in 05, 5.2 and tabulated by their owners: `mail` in 04, 4; `send` in 07, 11; `rules`, `autoReply`, `forwarding` and `senderLists` in 08, 3.5, 5 and 11.4; calendars in 09, 3.3. A capability that fails at first use is switched off for the account with a recorded reason. The account's `accountKind` is recognised by the fixed [tenant id](https://learn.microsoft.com/en-us/entra/identity-platform/id-token-claims-reference) `9188040d-6c67-4c5b-b112-36a304b66dad` of personal accounts.

| Capability | `work` | `personal` |
|---|---|---|
| `mail.categories`, `mail.pin`, `mail.keywords` | `server`, `local`, `none` | the same |
| `mail.reportJunk` | global and China clouds | yes |
| `mail.sharedFolders`; declared send-as addresses | with the feature `Shared` | no |
| `mail.quota`; message import from another account | no | no |
| `mail.maxCategories` | no limit set by cowlook | the same |
| `send.freeFormFrom`, `wildcardIdentities`, `senderProbe` | no | no |
| `send.sentCopyByServer` | yes | yes |
| `send.maxAttachmentBytes` | 150 MB, 3 MB on shared mailboxes; the tenant's message size limit applies as well | 150 MB |
| Aliases discovered from the server | yes, unconfirmed (6.4) | no (unverified) |
| `calendar.scheduling` | `server` for both directions | the same |
| `calendar.freeBusy`; `contacts.directorySearch` | yes; with the feature `Directory` | no; no |
| Message field `classification` | yes | unverified |
| Push signals (7.8) | optional; not for shared mailboxes | optional |

| Limit | Value |
|---|---|
| Requests per application and mailbox | 10,000 per 10 minutes; 4 concurrent |
| Upload volume per application and mailbox | 150 MB per 5 minutes |
| Steps per JSON batch | 20 |
| Attachment in one call; through an upload session | under 3 MB; 3 MB to 150 MB, ranges under 4 MB, in order |
| Hits of a search; messages of a delta filtered by received time | 1,000; 5,000 |
| Subscription for messages, events, contacts | 10,080 minutes (1,440 with resource data); 1,000 per mailbox; answer within 3 seconds |
| Access token; refresh token (confidential client) | 60 to 90 minutes; 90 days, replaced at each use |
| Rules of a mailbox; recipients of a redirect | 256 KB in total; 10 |
| Colour presets for categories; named calendar colours | 25; 9 |

Sources: [throttling limits](https://learn.microsoft.com/en-us/graph/throttling-limits), R09 §2.3 and §6, R07 §2.1; checked in December 2026.

## 10. The thin HTTP client

D-29 rules out the Graph SDK in product code. The client is a small set of classes on `HttpClient`, one of the configured-endpoint clients of 10, 7.1.

### 10.1 Structure and resilience

```
caller -> gate (7.5) -> pause and retry (7.7) -> token (5.2) -> standard headers -> diagnostics -> socket handler
```

- **Pipeline.** One named client per back end with the base address of `Graph:Endpoint`, HTTP/2, pooled connections recycled every few minutes, decompression, no automatic redirects, optionally `Graph:ProxyUrl`.
- **Retry handler.** Hand-written, because a throttling answer must pause the whole mailbox. *Proposed.*
- **Token handler.** Attaches the bearer token only when the host equals the Graph host of the back end, never to an upload address.
- **Diagnostics.** Method, path template, status, service request id, error code, duration and attempt; never query strings, bodies, tokens or addresses (D-53).
- **Pager.** A sequence of pages, each with its items and the next or delta link, so that the caller commits page and cursor together.
- **Batch builder** (7.6), **upload session** (6.3), **error classifier** (10.4). Streamed content is never buffered whole in memory.

| Header | Sent with |
|---|---|
| `Prefer: IdType="ImmutableId"` | every request, every batch step, subscription creation |
| `Prefer: odata.maxpagesize=n` | delta and list calls |
| `Prefer: outlook.allow-unsafe-html` | reading a message body |
| `ConsistencyLevel: eventual` | directory search |
| `client-request-id` | every attempt |

### 10.2 Endpoint list

All paths are v1.0 and relative to the mailbox route (`me`, or `users/{id}`), except where they start with a slash.

| Area | Method and path | Purpose |
|---|---|---|
| Profile | GET `/me` (selected properties) | Addresses, aliases, object id |
| Settings | GET, PATCH `mailboxSettings` | Automatic replies; time zone and working hours (read) |
| Categories | GET, POST `outlook/masterCategories`; PATCH, DELETE `outlook/masterCategories/{id}` | Master list |
| Folders | GET `mailFolders/delta` | Hierarchy sync |
| | GET `mailFolders/{wellKnownName}`; GET `mailFolders/{id}` | Role resolution; counts after a pass |
| | POST `mailFolders`, `mailFolders/{id}/childFolders`; PATCH, DELETE `mailFolders/{id}`; POST `mailFolders/{id}/move` | Create, rename, delete, move |
| Messages | GET `mailFolders/{id}/messages/delta` | Sync |
| | GET `mailFolders/{id}/messages` (ordered, top n) | Head polling |
| | GET `messages/{id}` (selected, expanded); GET `messages/{id}/$value` | Open, hydrate, verify parent, invitation event; MIME |
| | GET `messages/{id}/attachments`, `.../{aid}`, `.../{aid}/$value` | Attachment list, inline object, content stream |
| | PATCH, DELETE `messages/{id}`; POST `messages/{id}/move`, `/copy`, `/permanentDelete`, `/reportMessage` | Writes of 6.2.4; draft fields |
| | GET `messages` or `mailFolders/{id}/messages` with a search term | Body search |
| Compose | POST `messages`; POST `messages/{id}/createReply`, `/createReplyAll`, `/createForward` | Create draft, linked drafts |
| | POST `messages/{id}/attachments`, `/attachments/createUploadSession`; PUT upload address; DELETE `messages/{id}/attachments/{aid}` | Attachments |
| | POST `messages/{id}/send` | Send |
| Rules | GET, POST `mailFolders/inbox/messageRules`; PATCH, DELETE `mailFolders/inbox/messageRules/{id}` | Rules |
| Calendars | GET, POST `calendars`; PATCH, DELETE `calendars/{id}` | Calendar list |
| | GET `calendars/{id}/calendarView/delta` | Event sync. The v1.0 reference page lists only the default calendar's path; the concept page says that each calendar is tracked individually. Unverified (SG-5); fallback: full calendar-view listing with reconciliation by change key. |
| | GET `calendars/{id}/calendarView` | Ranges outside the window |
| | GET `events/{id}`; POST `calendars/{id}/events`; PATCH, DELETE `events/{id}` | Hydrate, create, update, delete |
| | POST `events/{id}/accept`, `/tentativelyAccept`, `/decline`, `/cancel` | Responses, cancellation |
| | POST `events/{id}/snoozeReminder`, `/dismissReminder` | Reminders |
| | GET `events/{id}/attachments`, `.../{aid}/$value`; POST `calendar/getSchedule` | Event attachments; free/busy |
| Contacts | GET `contacts`; GET `contactFolders`; GET `contactFolders/{id}/contacts/delta` | Contact sync |
| Directory | GET `/users` with a search term | Recipient search |
| Infrastructure | POST `/$batch`; POST `/subscriptions`; PATCH, DELETE `/subscriptions/{id}` | Batching; notifications |

The authority's endpoints are called through MSAL.NET. Not used: the one-call send action, the beta version, the People API, the calendar-list delta (global cloud only), id translation.

### 10.3 JSON handling

- System.Text.Json with a source-generated context of the provider's own, internal data types. Unknown properties are ignored; an unknown enumeration value maps to an "unknown" member and the raw string is kept.
- A small patch writer writes update bodies with exactly the properties that were set. It can write an explicit `null`, which removing a recurrence or a rule predicate needs.
- Raw payloads that must survive a round trip (rules, events, contacts) are stored as received. Ids are never normalised, trimmed or case-folded.

### 10.4 Error mapping

The classifier uses the HTTP status and the most specific code it knows, never the message text. Codes marked * are from memory; where a code is unknown the status alone decides. Failures leave the provider as `ProviderException` with a kind of 04, 3.4.

| Status | Typical codes | Kind (04) | Public code (05, 3.10) and handling |
|---|---|---|---|
| 400 | malformed id*, bad request | `Rejected` | `provider-error`. No repetition; logged as a defect. |
| 401; 403 with insufficient claims | invalid token, claims challenge | `AuthenticationFailed` | `account-needs-auth` after 5.2 rule 4 |
| 403 | access denied | `PermissionDenied` | Own mailbox: `permission-missing` (5.3). Shared mailbox: access lost (6.4.3). |
| 403 | `ErrorSendAsDenied` | refused at stage `Sender` | `sender-denied` (6.3) |
| 403, 507 | quota exceeded | `QuotaExceeded` | `over-quota` |
| 404 | item not found | `NotFound` | `not-found`; in a sync pass a deletion (7.4) |
| 404 | mailbox not enabled for the REST interface* | `NotSupported` | Link refused (4.2); an existing account becomes `unavailable`. |
| 409, 412 | change-key conflict*, name exists* | `AlreadyExists` or `Rejected`; calendar: result `Conflict` | `already-exists` or `conflict` after one re-read and repetition |
| 410, "sync state not found" | | none | Phase `reconcile` (7.1) |
| 413 | | `LimitExceeded` | `message-too-large` or `limit-exceeded` |
| 429 | too many requests | `Throttled` | `provider-busy` (7.7) |
| 500, 502, 503, 504, time-out | | `Transient`, `Timeout` | `provider-unreachable` after 7.7; for a send action the outcome is unknown (6.3). |

## 11. Test strategy without a production tenant

1. **Mapper and contract tests.** Golden files for JSON to the neutral models and back, written from Microsoft's public examples and later extended with recorded answers; none comes from a copyleft project (D-52). For every row of 10.2 method, path, query, headers and body are compared with a stored expectation.
2. **A deterministic Graph simulator** in the test projects: an in-process HTTP handler with mailbox state that implements delta rounds with paging, replays, removals and expiring tokens; id changes when the preference is missing; the four-request limit and throttling; dependent batches; upload sessions; a delayed sent copy with selectable alias behaviour (kept, rewritten, denied); expired tokens and claims challenges.
3. **Property and fault tests** against simulator and PostgreSQL container: random interleavings of remote changes and passes end with a cache equal to the simulator's state; crashes between page and commit, cursor resets, foreign moves in every arrival order, a folder of 100,000 messages.
4. **Flow, token and receiver tests** against a fake authority: every failure row of 4.2, every row of 5.3, single-flight renewal; validation echo, client-state mismatch, oversized bodies, response time.
5. **Live tests,** opt-in, against a trial tenant and a personal account. A recording handler replaces ids, addresses and tokens before answers become fixtures. Whether a free developer tenant can be obtained is unverified; a paid trial is a cost the plan must carry.

## 12. Risks

| # | Risk | Severity | Mitigation |
|---|---|---|---|
| 1 | Tenants refuse or delay consent; Conditional Access interrupts renewal from the server's address | high | 3.3, 5.3; SG-1 |
| 2 | Alias and send-as behaviour differs by tenant and account kind; Graph may ignore aliases altogether | high for identities | Check result per identity (6.4); SG-3 |
| 3 | Delta on very large folders: page size, link lifetime, throughput; token eviction with hundreds of folders (hypothesis) | high | Resumable rounds, head polling, reconcile path (7.3, 7.4); SG-2 |
| 4 | Content of calendar-view delta items, all-day and zone representation, declined meetings | medium | Type-driven handling (6.7.2); SG-5 |
| 5 | Rules created in Outlook are damaged by an update | medium | 6.5; SG-6 |
| 6 | The permission change of 2026-12-31 affects operations near drafts | medium | 3.2 rule 3; SG-4 |
| 7 | Concurrent renewal trips loop detection; a lost write loses a rotated refresh token | medium | 5.1, 5.2; SG-10 |
| 8 | Polling plus interactive use exceeds four concurrent requests | medium | 7.5, 7.7 |
| 9 | Personal accounts differ in undocumented ways | low | Capabilities proven at first use (9); SG-9 |
| 10 | v1.0 behaviour, limits or consent policies change before R3 starts | medium | Sources read again first; lenient parsing; live nightly run |
| 11 | No test tenant can be obtained cheaply | medium | Simulator first; budget for a trial tenant |
| 12 | The notification receiver is not publicly reachable or too slow | low | Fallback to polling (7.8); SG-8 |
| 13 | A compromised server holds refresh tokens for every linked mailbox | high impact, inherent | 5.1; D-51; revocation at Microsoft |

## 13. Spikes needed before R3 starts

They need a personal Outlook.com account and run as WP-601.

| Id | Question | Decides |
|---|---|---|
| SG-1 | Registration, administrator consent and the three flows end to end with MSAL.NET on .NET 11: query response mode with the Lax cookies, granted scopes, personal-account consent, a tenant with Conditional Access (sign-in frequency, location). | 3.3, 4, 5 |
| SG-2 | Delta on a 100,000-message folder: maximum page size, ordering without filter, lifetime of a next link across hours and a restart, throughput and 429 rate under the gate, cost of the extended-property expansion, visibility of mail arriving during the round, more than 200 folders. Form of the authentication-results header of received mail (10, 4.5). | 6.2, 7.2 to 7.4 |
| SG-3 | Send matrix: draft-and-send for the primary address, an alias with the tenant setting on and off, send as, send on behalf, a shared mailbox, a personal alias; the same with MIME upload; From in sent copy and received message; whether the Message-ID survives; latency and findability of the sent copy; linked reply and forward drafts with an own body; a forward draft without recipients; inherited attachments and inline images. | 6.3, 6.4 |
| SG-4 | Move, delete, soft delete and permanent delete: id stability, removal reports, destination of a delete from Deleted Items, folder deletion, the report action; effect of the 2026-12-31 enforcement on cowlook's updates. | 6.2.4, 7.4 |
| SG-5 | Calendar fixture with series, exceptions, cancelled occurrences, all-day events in several zones, declined meetings, a shared calendar: per-calendar delta path on v1.0, content of delta items, occurrence id stability, re-anchoring cost, idempotent create. | 6.7, 7.1, 8.6 to 8.8 |
| SG-6 | Rules: how rules with Outlook-only conditions and actions appear; replace or merge on update; whether a partial update of enabled state or sequence preserves hidden parts; read-only and error states; meaning of `notSentToMe`; work versus personal. | 6.5; 08, 5.3 |
| SG-7 | One-day benchmark of the thin client against the SDK (allocation and CPU per 1,000 messages). Confirms D-29; does not gate it. | 10 |
| SG-8 | Notification receiver behind a reverse proxy: validation, response time, lifecycle notifications, behaviour when the endpoint is down. | 7.8 |
| SG-9 | Personal accounts: refresh-token lifetime, aliases, rules, categories, extended properties, contact delta on the default folder. | 6.4, 6.8, 9 |
| SG-10 | Token cache per account with data protection under parallel load: single-flight, key-ring rotation, loop detection. | 5 |

SG-1, SG-2, SG-3 and SG-5 must be finished before R3 implementation is planned in detail; the others can run alongside the first work packages.

## 14. Acceptance criteria

1. With a `graph` back end declared in the configuration file and no further setup inside cowlook, a signed-in principal links a personal Outlook.com mailbox through one redirect; its folders and calendars then appear beside the first account through the same API and UI (requirements §8, criterion 4).
2. An inspection of every API response, the event stream, cookies and browser storage during link, sign-in, sync and send finds no access token, refresh token, authorisation code or client credential (requirements §8, criterion 7).
3. A callback with an unknown, expired or reused `state`, or one bound to another browser or session, creates nothing and returns a generic error.
4. Where Microsoft sign-in is enabled, a user of an allowed tenant obtains a session and a primary account with one redirect; a user of another tenant is refused.
5. After the refresh token of a linked account is revoked, the account shows `attentionRequired` within one poll interval, other accounts of the same principal keep synchronising, and after re-authentication sync continues from the stored checkpoints without a new initial sync.
6. With an expired client credential, all accounts of that back end are `unavailable`, the health output reports it, and the host and other back ends keep running.
7. Against the simulator with a folder of 100,000 messages: the newest 50 Inbox messages are listed after the head request; the round survives a process restart without starting over; the cache equals the simulator state at the end.
8. A message moved by another client between two folders keeps its public id. A message deleted by another client is removed from the cache within one pass of the affected folders.
9. No test run against the simulator ever exceeds four concurrent requests for one mailbox, and an interactive open during back-fill is dispatched before queued background requests.
10. A throttling answer pauses background requests of that mailbox for the stated time and produces no immediate repetition.
11. An alias is offered as "not verified" until a sent copy has shown it. Sending from an alias on a tenant that rewrites aliases marks the identity `rewritten` and tells the user; a refused send-as marks it `denied`; no wildcard identity and no typed From address is offered on a Graph account.
12. A send whose answer is lost is not repeated automatically; the operation completes if the sent copy appears and otherwise asks the user.
13. A file of 20 MB is attached through an upload session, and a restart during the upload resumes at the next expected byte.
14. Editing one condition of a rule leaves every other predicate and action of that rule unchanged on the service; a rule marked read-only cannot be edited in cowlook.
15. A weekly series with one moved and one deleted occurrence, created in Outlook, shows the same occurrences in cowlook; responding to an invitation from the reading pane changes the calendar and sends exactly one response, which Exchange sends.
16. Every request and every batch step in the contract tests carries the immutable-id preference, and no request leaves for a host other than the configured authority, Graph endpoint and upload host.
17. For a personal account, free/busy, shared-mailbox and directory features are absent from the capability flags and from the UI.
18. With `Credentials:WorkWhileSignedOut` off, `send.sendLater` is false on a Graph account and no request is sent for an account that is not active.

## 15. Needs from the API

All needs are met by document 05 (coverage in its section 11): linking, re-authentication, unlinking, `connection`, `missingFeatures` and capability flags (5.2); sign-in start, `/auth/graph/callback` and `/hooks/graph/{backendId}` (5.19); problem codes (3.10); stages, `sentFrom` and `sentCopy` of a send (5.9); check result of an identity (5.3); `itemResults` of a rule save (5.11); calendars, responses, free/busy and reminders (5.14 to 5.16).

## 16. Needs from storage

All needs are met by document 06 (coverage in its section 14): `core.oauth_link`, `core.account_credential` and `auth.pending_authorization`; `cache.sync_checkpoint` and `cache.sync_round_item`; Graph ids as `remote_key`; `core.message_mark` for pins; `core.category`; `cache.rule_state`; `core.send_operation.provider_data`; `cache.push_subscription`; the incarnation marker on `core.account`; `audit.event`.

## 17. Configuration

The keys are defined in document 12. All are under `BackEnds:{id}` unless they start with another section.

| Need | Keys |
|---|---|
| Type, label, use | `Type`, `DisplayName`, `Domains`, `AllowedUsers`, `Linkable`; `Accounts:UserLinking:Enabled`; `SignIn:OpenIdConnect:*` |
| Registration and cloud | `Graph:Tenant`, `Graph:ClientId`, `Graph:ClientCertificateFile` or `Graph:ClientSecretFile`, `Graph:ClientSecretExpires`, `Graph:AllowedTenants`, `Graph:Authority`, `Graph:Endpoint`, `Graph:ProxyUrl`; `Hosting:PublicUrl` |
| Features and scopes | `Graph:Features` |
| Senders and shared mailboxes | `SenderGrants:Patterns`, `Graph:SharedMailboxes` |
| Synchronisation | `Graph:ActivePollInterval`, `Graph:MaxConcurrentRequestsPerMailbox`, `Graph:Webhooks:Enabled`, `Sync:AlwaysOn`; `Sync:Linger`, `Sync:MetadataHorizon`, `Calendar:OccurrenceWindow:*` |
| Work while signed out, send-later | `Credentials:WorkWhileSignedOut` |
| Retention | `Retention:AttentionRequiredGrace`, `Retention:AccountPurgeAfter` |

Deliberately without a key (12, 4.18): token keep-alive, unconditional reconcile rounds, page and batch sizes, app-only mode, sign-out at Microsoft, shared mailboxes declared by users. The egress list of D-51 gains the authority, the Graph endpoint and the upload host.

## 18. Open issues

| # | Issue | Who acts |
|---|---|---|
| 1 | Whether the trusted authentication result of D-46 can be recognised on Exchange Online mail is unknown. Until SG-2 has looked at the header, the result is `NoData` and remote content never loads automatically on Graph accounts. | SG-2, then 10, 4.5 |
| 2 | Shared mailboxes as separate accounts under the owner's token (6.4.3) are not in the decision log; 03, 2.3 has no combination for them. | 03, before R3 |
| 3 | 09, 3.3 sets `SchedulingMessage` and `ProposeNewTime` for Graph calendars. Graph takes a message for cancellations and responses only, not for invitations and updates, and has no audience choice (6.7.3); proposing a time is not part of R3 (2.2). The flags must be off or split. | 09, before R3 |
| 4 | All items marked *Proposed*: MSAL.NET (4.1), whole token blob (5.1), no continuous access evaluation (5.2), original HTML bodies (6.2.3), monthly window anchoring (7.1), poll intervals (7.2), drift check (7.4), split of the permits (7.5), own retry handler (10.1), palette mapping (8.3). | confirmed or replaced by the spikes of section 13 |

Questions for the product owner: Q1, Q4, Q12 and Q26 in `../plan/06-open-questions.md`.
