# 03 Authentication and sessions

> cowlook | architecture | 2026-12-27 | status: draft v2, after the independent review

> **Q12 update, 2026-12-27.** Apply D-124 and R1 core §8.2 to the session and connection rules below.
> Continued server work after sign-out is required. The proposed protected grant lifecycle awaits WP-105 and WP-109.
> Withdrawal of access still takes precedence. The development preview has no provider credentials.

This document specifies how a browser becomes a signed-in principal, what the server presents to each back end for an account, and the life cycle of a session. In R1 there is one way: a mailcow server is the authentication provider, cowlook is attached side-by-side, and a separate small process, the **broker**, holds the two secrets that open mailcow (D-102, D-119). cowlook itself keeps only temporary authentication material.

**What R1.0 builds:** sections 2, 3, 4, 8.1, 8.2, 11 and 12. Everything else is marked where it stands: the sign-in form, split-key custody and linked accounts are R2, Microsoft is R3, the in-stack variant (Appendix A) is built only on demand (D-118).
**Today** linked `imap` accounts are built as well (10.2), with durable custody only (8.3).

- **Unverified** means read from source code or documentation and never executed; a spike id names the test. Everything said about mailcow was read from its source at commit 2dbcac6 (R02, R17); nothing ran against a live mailcow.
- A number in back quotes is a document (`05` is `05-unified-api.md`; `00-core` is `../plan/00-r1-core.md`, which wins where it differs). Endpoints and codes are those of `05`, tables those of `06`, configuration keys those of `12`; keys of a back end are written without `BackEnds:{id}`.

Set-up at mailcow and proxies are in `02`; connections and activation in `04`; the threat model and browser policy in `10`; the client's behaviour in `11`; Microsoft flows and tokens in `13`.

## 1. Requirements covered

| Requirement | Covered in |
|---|---|
| REQ-AUTH-01 (authentication passed through, no own password database) | 2, 4, 8 |
| REQ-AUTH-02, REQ-AUTH-03 (servers and sign-in methods from configuration files, no administration UI) | 2.3 |
| REQ-ARCH-02 (the browser never holds mail-server credentials) | 3.2, 8 |
| REQ-ARCH-03, REQ-CONN-03 (several accounts per principal behind one API) | 2.2, 11; linking in R2: 10 |
| REQ-DEP-01 (webmail for mailcow in place of SOGo's) | 4, 8.2 |
| REQ-CONN-01 (IMAP servers with their own sign-in, R2) | 6, 8.3 |
| REQ-CONN-02 (Microsoft accounts, R3) | 7, 8.6 |
| REQ-ID-02 (wildcard senders stay enforced by the mail server) | 8.2 |
| REQ-IMP-13 (operations basics: restart behaviour, audit) | 3.8, 8.2, 12 |

## 2. Model

### 2.1 Session authenticators and credential providers (D-09)

A **session authenticator** establishes who the browser is. A **credential provider** supplies, per account and purpose, what a provider connection presents to the back end. They meet only in the session service: sign-in turns an identity into a session of a principal; every connection is opened for an account of that principal.

| Session authenticator | Establishes the principal through | Release |
|---|---|---|
| `MailcowOAuth` | mailcow's own OAuth2 login (D-10) | R1.0 |
| `PassThroughForm` | a cowlook sign-in form checked against the back end's IMAP server | R2 (WP-501); in environment Development from the first build (WP-108, D-97) |
| `OpenIdConnect` | Microsoft sign-in | R3 |
| `MailcowSession` | the bridge to the mailcow UI session | in-stack, on demand |

| Credential provider | Presents to the back end | Release |
|---|---|---|
| `AppPassword` | a temporary app password that the broker created through mailcow's administration API | R1.0 |
| `UserPassword` | the password the user typed; in Development held in memory only, in R2 under split-key custody | with the form |
| `OAuthToken` | a Microsoft access token from an encrypted token cache | R3 |
| `MasterImpersonation`, `TrustedHeader` | a Dovecot master login; SOGo's trusted user header | in-stack, on demand |

```csharp
public enum CredentialPurpose { MailStore, Rules, Transport, Groupware }   // IMAP, ManageSieve, SMTP submission, CalDAV/CardDAV

/// Result of any session authenticator. Secret is transient and never persisted as it is.
public sealed record AuthenticatedIdentity(
    string BackendId, string Subject, string DisplayName, DateTimeOffset? MailboxCreatedAt,
    SessionAuthenticatorKind Authenticator, CapturedSecret? Secret);

public interface ISessionService
{
    Task<SessionTicket> SignInAsync(AuthenticatedIdentity identity, ClientInfo client, bool sharedComputer, CancellationToken ct);
    ValueTask<SessionValidation> ValidateAsync(SessionId id, ReadOnlyMemory<byte> sessionSecret, CancellationToken ct);
    Task EndAsync(SessionId id, SessionEndReason reason, CancellationToken ct);
    Task EndAllAsync(PrincipalId principal, SessionEndReason reason, CancellationToken ct);
}

public interface IBackendCredentialProvider
{
    /// Throws CredentialUnavailableException(reason) when nothing can be presented right now.
    ValueTask<BackendCredential> GetAsync(AccountId account, CredentialPurpose purpose, CancellationToken ct);
    /// Called by a protocol adapter after the back end definitively rejected the credential.
    ValueTask<CredentialVerdict> ReportRejectedAsync(AccountId account, CredentialPurpose purpose,
                                                     BackendCredential used, CancellationToken ct);
}

public abstract record BackendCredential;
public sealed record PasswordCredential(string LoginName, string Password) : BackendCredential;
public sealed record BearerCredential(string AccessToken, DateTimeOffset ExpiresAt) : BackendCredential;   // R3

public enum CredentialVerdict { RetryWithFresh, AttentionRequired, Unavailable }
```

- `GetAsync` takes an account id, never a mailbox address. The provider reads the mailbox from the account record.
- Adapters ask for a credential at every connect (`04`) and call `ReportRejectedAsync` instead of retrying (8.1).
- Placement (D-54, D-63): interfaces and the session state machine in `Cowlook.Core`; cookie handling, start page and callback in `Cowlook.Server`; the broker, its client, mailcow's OAuth2 and API clients in `Cowlook.Providers.Mailcow`; password verification in `Cowlook.Providers.Imap`; `OAuthToken` in `Cowlook.Providers.Graph`; storage in `Cowlook.Persistence`.

### 2.2 Principals and accounts (D-12)

- A principal is identified by (back-end id, subject). The subject is the canonical mailbox address for `mailcow` and `imap` back ends (trimmed, lower-cased, domain as A-label) and tenant id plus object id for `graph`. The authenticator is not part of the key, so settings follow the mailbox.
- The account that authenticated is the primary account. R1 has exactly one account per principal; mailboxes seen through the IMAP shared namespace belong to that account. Accounts are never shared between principals.
- **Incarnation (D-17, D-67).** On mailcow the mailbox's creation time decides; the broker delivers it with every sign-in. If it differs from the stored one, the principal is a new person: before the session is created, sessions, stored credentials, queued operations and user data of the old one are removed together with the cache. For `imap` (R2) see `06`, 9.3.
- A mailbox renamed at mailcow is a new address and therefore a new principal; settings do not follow (D-85).

### 2.3 Valid combinations

Start-up validation accepts only these rows.

| Back-end type | Session authenticator | Mail store, rules, transport | Calendar and contacts | Release |
|---|---|---|---|---|
| `mailcow` | `MailcowOAuth` | `AppPassword` | `AppPassword` on SOGo's public DAV endpoint (D-25) | R1 |
| `imap` | `PassThroughForm` | `UserPassword` | `UserPassword` on declared DAV endpoints | R2; Development from the first build |
| `imap`, linked account | the principal's | `UserPassword` from a credential prompt | same | R2 |
| `mailcow` | `PassThroughForm` | `UserPassword` | `UserPassword` | R2, only if the operator asks for it (Q3, 6.1) |
| `mailcow` or `imap`, administrator mapping (10.3) | the principal's | a provider that needs no user secret | same | R2 |
| `graph`, also linked | `OpenIdConnect` or the principal's | `OAuthToken` | `OAuthToken` | R3 |
| `graph`, shared mailbox as an account of its own (D-94) | the principal's | `OAuthToken` of the account it was opened from | same | R3 should |

The in-stack rows are in Appendix A.

### 2.4 One provider per purpose

`MailStore` is IMAP, `Rules` ManageSieve, `Transport` SMTP submission, `Groupware` CalDAV and CardDAV. Endpoints and ports are in `12`, 4.6. For `graph` one `OAuthToken` provider serves all purposes.

## 3. Session life cycle

### 3.1 Session record

A session belongs to one principal and was created by one authenticator. Server side it is one row (`auth.session`):

| Field | Meaning |
|---|---|
| session id | time-ordered UUID (D-24), new at every sign-in |
| principal, authenticator, back-end id | who and how |
| secret verifier | SHA-256 of the session secret (3.2) |
| shared computer | whether the user ticked the box on the start page (3.4) |
| created, last activity, absolute expiry | time limits (3.4) |
| ended at, end reason | `signed-out`, `idle`, `absolute`, `session-limit`, `operator`, or the reason reported by the broker (4.5); codes in `05`, 5.19 |
| client address | as seen at sign-in, for the audit trail |
| browser, system | **today** two codes of a short fixed list (`firefox`, `windows`), read from the header `User-Agent` at sign-in; empty in older rows. The header itself is written only to the audit log |

A session is either active or ended; there is no half-valid state.

### 3.2 Cookie

One cookie for every sign-in method (D-49). It is the ASP.NET Core authentication cookie: a ticket encrypted by data protection. The ticket's identity has exactly three claims: principal id, session id and display name. Only the display name reaches the WebAssembly client through the host document; everything else comes from the bootstrap call (D-30). The ticket also carries one non-claim property, the **session secret** `S` (32 random bytes), which exists only in the browser. In R1 `S` only proves the session; in R2 it is also half of a key (8.3).

| Attribute | Value |
|---|---|
| Name, path, domain | `__Host-cowlook`, `/`, not set |
| Secure, HttpOnly, SameSite | yes, yes, Lax |
| Lifetime | persistent until the absolute limit; a browser-session cookie when "This is a shared computer" was ticked (D-104) |

- `S` is never a claim, because claims reach the browser's script context (D-48).
- The server stores only `SHA-256(S)`. A request is accepted only if its ticket decrypts, the session row is active and the hash matches in a fixed-time comparison. A copied database yields no usable cookie, and a leaked key ring alone cannot mint a ticket for an existing session.
- The cookie value does not change during a session. There is no sliding re-issue; time limits live on the session row.
- `Security:AllowInsecureCookies` allows a cookie without prefix and without `Secure` on plain HTTP, in environment Development only.
- The host document is sent with `no-store` (D-39).

### 3.3 Request pipeline and session validation

Order in `Cowlook.Server`: forwarded headers from trusted proxies, base path, security headers, routing, cookie authentication with session validation, request filter (`10`, 9.4), rate limiter, scope resolution (section 11), endpoint. The rate limiter comes last because it counts per principal and must not count what the filter refuses.

1. Decrypt the ticket and read the session id and `S`. On failure the request is anonymous.
2. Load the session from an in-process cache whose entries are dropped the moment a session ends (cowlook is a single instance, A9.7).
3. Reject if the session is missing, ended, or past its idle or absolute limit; in the last case end it with that reason.
4. Compare `SHA-256(S)` with the stored verifier. On a mismatch reject this request, write a security audit event and leave the session untouched.
5. Record activity, written to the database at most once per minute.

Anonymous or rejected API requests get 401 with a problem document whose reason is the end reason of 3.1, never a redirect. Page requests are sent to the start page `/login`.

### 3.4 Time limits and the session sweeper (D-104)

| Limit | Default | Notes |
|---|---|---|
| `Session:IdleTimeout` | 7 days; 1 hour, constant, on a shared computer | Since the last authenticated request or since the last event stream closed. **An open application counts as activity**; the limit runs from the moment the last tab is closed. |
| `Session:AbsoluteTimeout` | 30 days | From sign-in, whatever happens in between |
| Sessions per principal | 20, constant | The oldest is ended when the limit is exceeded |

The **sweeper** runs at start and every 5 minutes, so that a session ends without a further request:

1. End every session past a limit and close its streams.
2. Find accounts whose principal has no session left, whose linger (10 minutes, D-16) has passed and that have no unsent message (8.2). Close their connections, delete the stored app password and release the grant at the broker (4.6).

An account without an open browser closes its connections after the linger (`04`, section 7), while the session and its app password continue until a limit is reached.

### 3.5 Request filter (D-49)

Every API call passes the request filter; its rules are in `10`, 9.4, the header names in `05`, 3.2. Exempt is the callback of the sign-in, protected by the single-use `state` of 4.2 (D-69); in R2 also the form post of the sign-in form, protected by the framework's form protection.

### 3.6 Sign-out

1. If a message is still waiting to be sent, the server first answers with the number of such messages, and the client asks: "One message is still being sent. It will leave after you have signed out; if that fails for 24 hours, you find it in Drafts." (D-105)
2. After the confirmation, or if nothing waits, the server ends the session, sends the `session` event on its event streams and closes them, writes the audit event and expires the cookie.
3. The answer names the next address, `/signed-out`, a server-rendered page: "You are signed out of cowlook." It contains a form that posts the field `logout` to the start address of mailcow's interface (`WebUrl`) and submits itself; without script the button "Sign out of mailcow as well" does it.
4. mailcow ends its session and shows its sign-in page. If the browser did not send mailcow's cookie, because the two host names do not share a registrable domain, mailcow shows the user's page instead, where the user signs out by hand (`02`, 4.5). Both read from source; G2 tests them, and also whether a posted form is still accepted by later mailcow releases.

Kept after sign-out: principal, account, settings, the cache (D-50). The app password goes once no session and no unsent message is left (3.4).

**Sign out everywhere (R1.0).** A command in the settings ends all sessions of the principal, this one included, with the same question about waiting messages. Messages already sent still leave (8.2).

**Single sessions (today).** The same page lists every browser the person is signed in with, this one first: browser and system in plain words, since when, last used, and whether it is a shared computer. "Sign out" at another entry ends that session as signing out there would: its event stream ends, its next request gets 401 with `signed-out`, and the audit log names it. The app password stays while somebody of this person is signed in and goes by itself afterwards (3.4). The list names no network address (10, 11.4). The id it carries is the one of the row; it is neither the secret nor its hash, and nobody can sign in with it. The header is written by whoever sends it, so browser and system help to recognise an entry and decide nothing.

**`session end <address>`**, the operator's verb (`12`, 7.2), is stricter: it ends all sessions of the mailbox, releases the grant at once and moves waiting messages to Drafts (D-122). It is the tool against somebody who should be out now.

### 3.7 Signing in again

The server signals the end of a session with a 401 that carries the reason, and with the `session` event on the session's streams. The client covers the page, opens the sign-in in a new tab and keeps the input for 10 minutes for the same principal (D-91; `11`, 12.4). No call renews a session in place: a new sign-in always gets a new session id and a new `S`. It costs one click on the start page, one on mailcow's confirmation page, and a mailcow login if that session is gone.

### 3.8 What a restart does

Sessions are rows and the key ring is persisted, so cookies stay valid. App passwords are stored and reused. Lost with the process: breaker counters, event streams (clients reconnect) and account activity (activated again by the first request or stream). The broker keeps its list in a file; while it restarts, sign-ins answer "temporarily unavailable" and running sessions continue.

## 4. `MailcowOAuth`: sign-in through mailcow (R1.0)

### 4.1 What it relies on

mailcow contains an OAuth2 authorisation server. It is not OpenID Connect: there is no discovery document, no identity token, no revocation and no logout endpoint. Its behaviour as read from source (R17 2.1; G2 confirms it live):

| Topic | mailcow's behaviour | Consequence for cowlook |
|---|---|---|
| Authorisation request | Response type `code`, client id, redirect address, scope `profile`, `state`. `state` is mandatory; the redirect address is compared as an exact string. | One callback address per back end, built from `Hosting:PublicUrl`, never from request headers; for further names of cowlook see 4.2a |
| PKCE | Silently ignored | Not sent. The single-use, browser-bound `state` is what protects the exchange (D-10). |
| Confirmation page | Shown at **every** authorisation. Consent is not remembered and the page can neither be framed nor skipped. "Deny" only goes one page back in the browser. | One click per sign-in, hence long sessions (3.4). cowlook never receives a "declined" answer. |
| Administrator session | The authorisation page shows "Please login as mailbox owner to grant access via OAuth2" and no button; nothing returns to cowlook. | cowlook explains it on its own start page (4.2, step 1). |
| Code | Valid for 30 seconds, once, for this client and redirect address | Redeemed at once and never a second time |
| Tokens | Opaque; access token 24 hours, refresh token 31 days; kept in mailcow's database | Dropped after the profile call. cowlook cannot revoke them and does not need them. |
| Profile | Status 200 in every case. `success: true` with `email`, `full_name`, `created`, `active`; `success: false` for an administrator session and for a missing or inactive mailbox. `username`, `id` and `identifier` repeat the spelling used at the login. | Only `success` and `email` count; `email` is lower-cased (2.2). |
| Password grant | Accepted from every registered client | Never used. A leaked client secret would allow password guessing, one more reason to keep it in the broker. |

The operator registers the OAuth2 application and the API key once in mailcow's administration. Steps, and the addresses mailcow and cowlook see of each other behind each kind of proxy, are in `02`, 3.3 to 3.5.

### 4.2 Flow

```mermaid
sequenceDiagram
    participant B as Browser
    participant C as cowlook server
    participant K as broker
    participant M as mailcow (HTTPS)
    participant D as Dovecot, Postfix, SOGo
    B->>C: page request without session
    C-->>B: start page
    B->>C: "Sign in"
    C-->>B: redirect to mailcow's authorisation page (state)
    B->>M: sign in at mailcow if needed, confirm
    M-->>B: redirect to cowlook's callback (code, state)
    B->>C: callback
    C->>K: code, ids of the grants the server holds
    K->>M: redeem code, read profile, drop tokens
    K->>M: administration API: gate, create and look up app password
    K-->>C: mailbox, creation time, grant id, app password if new; or a refusal
    C-->>B: session cookie, redirect to return path
    C->>D: IMAP, ManageSieve, SMTP, DAV as the mailbox with the app password
```

1. **Start page** (`/login`). A server-rendered page, usable before WebAssembly has loaded. It always appears; there is no automatic redirect, so no redirect loop can arise. It has the button "Sign in" and the box "This is a shared computer" (3.4), and after an ended session its message (section 13). **If the same browser has an unfinished authorisation of the last 10 minutes**, recognised by the correlation cookie of step 2, the page adds an explanation (message 13.8): the usual cause is an administrator's session at mailcow. It offers "Sign out of mailcow" (the form of 3.6) and "Try again".
2. **Start** (`/auth/oauth/{backendId}/start`). The server stores a pending authorisation (`auth.pending_authorization`): the hash of a random 256-bit `state`, back end, return path, the shared-computer choice, the hash of a correlation id, expiry after 10 minutes. The correlation id travels in its own cookie (`__Host-` prefix, HttpOnly, Secure, SameSite=Lax, 10 minutes). An existing correlation cookie is reused, so that two tabs can sign in side by side. Then the browser is redirected to mailcow.
3. **At mailcow** the user signs in with everything mailcow demands (password, second factor, passkey, identity provider), unless a mailcow session already exists, and confirms. cowlook never sees the password.
4. **Callback** (`/auth/oauth/{backendId}/callback`). The pending row is read and deleted in one statement, which makes `state` single-use, and must match the correlation cookie, which is then expired. This replaces the request filter for this address (D-69).
5. **Broker.** The server hands the code to the broker, with the ids of the grants it holds. It never sees the client secret, mailcow's tokens or the API key. The broker posts the code with client id, secret and redirect address to the token endpoint, reads the profile with the access token and drops both tokens from memory. `success` must be true and `email` a valid address; that is the mailbox.
6. **Gate.** The broker checks 4.3 and refuses with a reason, or continues.
7. **App password.** The broker creates the app password, or answers that the one the server already holds is still good (8.2).
8. **Session.** In one transaction `SignInAsync` runs the incarnation check (2.2), finds or creates principal and primary account, stores a new app password with its grant id, creates session and `S` and writes the audit event. If the grant id differs from the stored one, all older sessions of the mailbox end. Then the cookie is set.
9. **Return.** Redirect (303) to the return path if it is a local path, else to the application root. The account is activated (D-16); the first IMAP login proves the app password.

### 4.2a More than one address (**today**)

cowlook can be open under several names (`Hosting:AdditionalUrls`; 02, 3.5a), while mailcow sends everybody back to the one address it knows. Whoever begins at another name is led through that one:

1. The start puts a mark behind the `state`: a short hash of the address it was begun at. The cookie with the correlation id belongs to that address.
2. mailcow sends the browser to the callback of `PublicUrl`. It reads the mark, finds the address **among the configured ones**, and answers 303 to the same callback there. Nothing is redeemed, and no row is read. An unknown mark leads nowhere, and the sign-in fails as with any unknown `state`.
3. The callback of the other address goes on with step 4 of 4.2. The parameter `relayed` keeps a proxy that hides the name from making a circle of it.

The same goes for the return from Microsoft when somebody adds a mailbox. The code passes through one more address of the same cowlook over TLS, and is as useless there as before without the cookie. No address in an answer is ever made of what a request says: `PublicAddressMiddleware` is the only place that looks at the `Host`, and only chooses among the configured addresses (10, SI-11).

### 4.3 The gate

mailcow decides who may sign in. Its authorisation page, however, shows a pending password change or second-factor enrolment only as a dialog in the browser; the server does not enforce either there. The broker therefore checks before it creates anything (D-10):

| # | Check | Source | If it fails |
|---|---|---|---|
| 1 | The profile reports success and a valid mailbox address | profile | `no-mailbox`, message 13.8 |
| 2 | The mailbox is covered by `AllowedUsers`, if the operator set it (Q27) | configuration | `not-allowed`, 13.6 |
| 3 | The mailbox exists, its `active` value is 1 (0 is inactive, 2 is "sign-in disallowed"), and it is not marked as shared | mailbox details | `mailbox-inactive`, 13.9 |
| 4 | The domain of the mailbox is active; neither the profile nor the mailbox details show this | domain details | `mailbox-inactive`, 13.9 |
| 5 | No password change is forced (`force_pw_update`) | mailbox attributes | `password-change-required`, 13.7 with a link to mailcow |
| 6 | cowlook's own app password for this mailbox is not switched off | list of app passwords | `access-disabled`, 13.12 |
| 7 | The time stamp of the last password change equals the one in the broker's list | mailbox attributes | No refusal: older sessions of the mailbox end first (4.5), then the sign-in continues |

If the API cannot be reached or refuses the key, sign-in fails closed (messages 13.3 and 13.11).

**Not part of the gate:** mailcow's switch "Direct forwarding to SOGo" (`sogo_access`), which only decides where mailcow sends the user after its own login (D-06); and the mailbox's protocol switches, for example "IMAP off", which do not limit app passwords. Such a mailbox can use cowlook as it can use SOGo today (D-10, Q28).

**Documented gap.** The flag for a forced second-factor enrolment is visible, but it stays set after the enrolment, and the API does not say whether a factor exists. A user who removes mailcow's dialog with browser tools can therefore enter cowlook without having enrolled. A factor that *is* enrolled cannot be skipped, because mailcow has no signed-in user before it was given. G2 looks for a reliable sign.

### 4.4 Failure cases

| Case | Behaviour |
|---|---|
| "Deny" at mailcow, or an administrator session there | Nothing arrives at cowlook. Opening cowlook again shows the start page with the explanation of 4.2, step 1. |
| `state` missing, unknown, used, expired or without its correlation cookie; code refused or expired | Nothing is redeemed twice. Message 13.5 with a button to the start page. Audit event with reason `state` or `code`. |
| Password change forced at mailcow | mailcow's dialog appears over the confirmation page; after the change the flow continues. Check 5 catches a bypassed dialog. |
| Second-factor enrolment forced at mailcow | After the enrolment mailcow forgets the pending authorisation and goes on to SOGo's address or its user page. With the optional redirect of D-06 the user lands on cowlook's start page; without it the user opens cowlook again. |
| Broker or mailcow unreachable, or answering with an error | Message 13.3 with a retry button; nothing is created. If the app password may have been created already, it is removed (8.2). |
| mailcow does not accept the client or the key | Sign-in through this back end stops until the secret file changes; health "degraded"; message 13.11. |
| App password created, but the first IMAP login fails | The session exists; the account is `Unavailable` and is retried with back-off (section 9). |

### 4.5 Re-check: when mailcow takes the access away (D-103)

Nothing propagates from mailcow, so the broker looks. For every grant it repeats checks 2 to 4, 6 and 7 of the gate **hourly**, and at once when the server reports a refused login. The hour is a constant: each API call leaves a session record at mailcow for up to three hours (R17 2.3). The server learns the result with its next synchronisation, at most a minute later. The checks are listed in `00-core`, 3.5.

| Found | Reason | Effect |
|---|---|---|
| The time stamp of the last password change differs (`passwd_update` in the mailbox attributes; mailcow sets it when an administrator, the user or the password recovery changes the password; read from source, G2) | `password-changed` | App password deleted, all sessions of the mailbox end. An attacker who once signed in with a stolen password is out within the hour after the reset, and at once when the owner signs in again. |
| cowlook's app password is missing; is switched off | `credential-removed`; `credential-disabled` | All sessions end; nothing is created again without a new sign-in. This is the user's own off-switch (8.2). |
| Mailbox or domain inactive, shared, deleted, or no longer allowed; created anew | `mailbox-unavailable`; `mailbox-recreated` | App password deleted, all sessions end |
| mailcow unreachable | – | Running sessions continue; the check is repeated after 5 minutes |

Mailboxes whose password lives in LDAP or at an identity provider have no such stamp: mailcow does not learn of the change. For them the operator uses `session end <address>` after a reset, and the user "Sign out everywhere"; deactivating the mailbox or deleting the app password in mailcow works for every mailbox. The administrator's guide says this in the chapter "Somebody got hold of a password".

- **Own lifetime.** Signing out at mailcow does not end the cowlook session. Signing out of cowlook ends both (3.6).
- **Administrators.** After "login as", mailcow authorises the mailbox without any hint at the administrator; cowlook records an ordinary sign-in (Q31; `02`, 4.6).
- **Fragile spot.** mailcow's way back from its login to the authorisation page broke twice in past releases (R17 2.1). The rig test of section 14 covers it.

### 4.6 The broker

A second service from the same image, started with the verb `broker` (D-102, D-119). **Principles, calls, checks and failures are specified in `00-core`, section 3, which is binding.** In short:

- It holds the administration-API key, the OAuth2 client secret and a list of **grants**. A grant is its record of one app password: mailbox, entry name and id at mailcow, state, time stamps; never the app password itself. The list is a file on its own volume, because the server can write to the database.
- The server can ask it for five things: redeem a one-time code; synchronise the grant ids it holds (every minute); check one grant after a refused login; read mailbox and sender permissions of a grant (D-21, D-95); release a grant. No call names a mailbox, so a server that has been taken over reaches only mailboxes whose owners have signed in (`10`, 2.5).
- It ends grants by itself: when a check of 4.5 fails, when the server no longer holds them, and 31 days after the last sign-in, which is the absolute limit of a session plus the day of D-105.
- It parses JSON from mailcow and from the server, and nothing a mail sender can influence. Changing and failing calls to mailcow go to its own log, which the server cannot alter; the server records the matching events of section 12.

## 5. In-stack session bridge

Not part of R1; built only on demand (D-118). See Appendix A.

## 6. `PassThroughForm`: sign-in form with pass-through (R2, WP-501)

R1 contains only a reduced form for environment Development and the tests (WP-108, D-97), because daily work needs a back end that is not a mailcow: address and password, checked by one IMAP login, the password kept in memory until the process ends. Outside Development the server refuses the setting. The rest of this section is the R2 design.

### 6.1 Where it applies

- Sign-in against `imap` back ends (D-11), and the credential prompt for linked `imap` accounts (10.2).
- As an additional form for a `mailcow` back end only if the operator asks for it (Q3: not planned). **There it is weaker than `MailcowOAuth`:** mailboxes that mailcow authenticates against LDAP, or against Keycloak with the mail-password flow, are accepted with the main password although a second factor is enrolled, so the form would bypass it. Mailboxes with a second factor at mailcow itself, or with generic OpenID Connect, have to type an app password. (Read from source, R02 2.7.)

### 6.2 Flow

1. The browser requests the sign-in page: the start page of 4.2 with address, password, a hidden return path and the text of `SignIn:HintText`.
2. The browser posts the form. Framework form protection rejects cross-site posts.
3. The rate limiter checks the client address (6.4).
4. The server normalises the address and selects the back end (6.3). Without a back end, or with an address outside `AllowedUsers`, it continues at step 8 as a failure, contacting no server.
5. The per-login throttle may delay the attempt (6.4).
6. Verification: one IMAP connection to the back end, the client address announced before authentication where enabled (6.5), then one authentication attempt. There is no automatic second attempt.
7. Success: the password becomes the captured secret of the `AuthenticatedIdentity`. `SignInAsync` resolves principal and primary account, runs the incarnation check, creates session and `S`, stores the password under the split key (8.3), hands the open IMAP connection to the account as its first connection, writes the audit event and sets the cookie. Redirect (303) to the return path if it is a local path.
8. Failure: count it for throttling if it was a definitive rejection, wait until the minimum response time has passed, and render the form again with the generic message (6.6).
9. The same credentials are then offered to further back ends where configured (10.1).

### 6.3 Domain routing (D-11)

- `Domains` of the enabled back ends decide: exact name, then longest suffix pattern, then `*`, then `SignIn:PassThroughForm:DefaultBackEnd`. A `mailcow` back end takes `*` by default, because mailcow's domain list changes at run time.
- The login name follows `LoginNameFormat`: the address (default) or its local part.
- The page shows no back-end chooser and does not reveal which servers are configured.

### 6.4 Throttling (D-13)

| Scope | Rule (keys `SignIn:Throttle:*`) |
|---|---|
| Client address (IPv6 by /64) | `FailuresPerAddress` failed attempts (10) per `Window` (10 minutes); further attempts answer 429 with `Retry-After` until the window has moved. |
| Login (back end and canonical login name, whether or not it exists) | Attempts are serialised. After each failure the next one is delayed by 1, 2, 4, 8 and up to `MaxAccountDelay` (30) seconds; reset after a success or 15 minutes without failure. No hard lock, so an attacker cannot lock a victim out. |
| Whole server | At most `MaxConcurrentVerifications` (8) in flight; excess requests wait up to 10 seconds, then get 503. |

Counters live in memory and are lost at a restart. Temporary failures of the back end are not counted. The client address is the one the trusted proxy reports, never a value supplied by the client.

### 6.5 Client address forwarding (D-13)

- IMAP: after TLS and before authentication cowlook sends an IMAP ID whose originating-address field is the browser's address. Dovecot uses it only when cowlook's address is in its trusted networks. ManageSieve has an equivalent command.
- `Imap:ForwardClientAddress` switches it per back end; it is off for `imap`, where it would disclose the user's address to a third party. For a cowlook on the mailcow host it is not recommended, because its address stands for every local container (`02`, 3.3).
- Unverified with MailKit; checked before the form is built (`../plan/03-spikes.md`, section 5).

### 6.6 Messages

Every definitive failure gives the same answer: same status, same text, same minimum response time (600 ms plus jitter). That covers unknown domain, unknown mailbox, wrong password, disabled mailbox, a protocol that is switched off, and a mailbox with a second factor used with its main password. Throttling and "server unavailable" have their own texts (section 13); neither depends on whether the mailbox exists.

## 7. `OpenIdConnect`: Microsoft sign-in (R3)

The flow, scope sets, consent and re-authentication are specified in `13` (D-29: authorisation code with PKCE, confidential client). The session layer contributes:

1. All `graph` back ends share one return address, `/auth/graph/callback`. The answer arrives as a top-level GET, which SameSite=Lax cookies accompany; `state` protects it as in 4.2.
2. The subject is tenant id plus object id, never the user name, which can change.
3. Tokens go to the account's token cache (8.6), never into the cookie or claims.
4. The session is created by `SignInAsync` like any other and has its own lifetime.
5. If token renewal for the primary account needs interaction, the session ends. For a linked account only that account changes state (section 9).

## 8. Credential providers

### 8.1 Rules for all providers

1. Secrets never appear in claims, URLs, logs, traces, exception messages or API responses, and never in the database in clear (D-48). Protocol traces are off by default and redact credentials (D-53).
2. The deployment's own secrets are files (D-68). They are read again when the file changes and after the other side refused them (`12`, 3.4).
3. **No retry (D-13).** A credential that was definitively refused is not presented again, by no protocol adapter, until the broker has confirmed that it is still in order. mailcow counts every login with a deleted app password as a failure: ten within ten minutes ban a cowlook with a public address for half an hour, HTTPS included, and Dovecot delays all logins from an address with failures (R17 2.4). Private addresses are never banned.
4. **Circuit breaker per back end (D-13, D-99).** It opens when 5 accounts were refused within 10 minutes, half of mailcow's default ban limit. While it is open, an account connects only after the broker confirmed its app password through the administration API, which costs no failed login, and the accounts take turns. If even a confirmed credential is refused, all new logins to the back end pause for 15 minutes. The breaker closes after 10 minutes without a refusal. Existing connections are not touched; health is "degraded". G3 repeats the bulk case.
5. Every connection uses TLS with name verification (D-64) and follows no redirect, so a secret is never sent to another host. cowlook sends mailcow neither cookies nor `X-Forwarded-For`.

### 8.2 `AppPassword`: temporary app passwords (R1.0)

**What it is (D-10).** For each account the broker creates one app password in mailcow, limited to IMAP, submission, ManageSieve and DAV. The server keeps it encrypted (`auth.app_password`) and uses it for every back-end connection of the account. mailcow checks app passwords before every other method, so they work for mailboxes with a second factor or an identity provider, and Postfix enforces sender permissions as for any mail client. mailcow refuses the login when the mailbox or its domain is inactive or the mailbox is shared. The user sees the entry in mailcow's list of app passwords. All of this was read from source (R17 2.2) and is confirmed by G3.

**The routes and their traps.** mailcow's API keys are administrator-wide, so the broker uses a closed list:

| Route of mailcow's API | Used for | Trap |
|---|---|---|
| read mailbox, read domain | gate and re-check (4.3, 4.5) | A missing mailbox is an empty object with status 200 |
| read password policy | generating the secret; harmless test call | |
| read aliases, alias domains | sender permissions (`07`) | contain other mailboxes' addresses; filtered in the broker |
| add app password | creation | `active` must be sent as 1, the default is 0. **No id is returned. There is no expiry**: "temporary" is entirely cowlook's job. |
| list app passwords of a mailbox | finding the id by name; state of the entry | The answer contains the hashes of *all* the user's app passwords. Only name, id, flags are read; the rest is neither logged nor kept. The route for a single entry is broken upstream. |
| delete app password | removal | Not limited to a mailbox: a wrong id deletes somebody else's entry. Therefore only an entry is deleted that was just listed for this mailbox and carries the own label. |
| list mailboxes | only the operator's `app-password sweep --all` (`12`, 7.2) | |
| edit app password | **never** | Without a mailbox name it reassigns the entry to a pseudo-user |

Failures also answer with status 200, so the result type in the body decides. Status 401 means that key or address was refused; mailcow counts it as a failed login and names the address it saw. The broker then stops all API calls until the secret file changes or the process restarts; running sessions continue, new sign-ins get message 13.11.

**Creation**, one at a time per mailbox:

1. Write the entry in state `creating` with mailbox and name to the list, before the first call.
2. Name: `cowlook webmail <label> <nonce>`, with `Credentials:AppPassword:InstanceLabel` (default: cowlook's host name) and 12 random lower-case letters and digits. mailcow escapes names, hence letters, digits, space, dot and hyphen only. An entry carries the own label only if the whole name matches this pattern.
3. Secret: 32 random bytes in base64url, plus one character of every class mailcow's password policy demands.
4. Add the app password with the four protocols. List the mailbox's entries, find the exact name, store the id, set `current`, answer the server.
5. **Clean-up by label:** delete every other entry with the own label on this mailbox that the list does not name. This removes leftovers of a lost list.

**States of a grant** in the broker's list, complete, with every crash; the names are those of `00-core`, 8.2. "Sessions end" means that the server learns it from the next synchronisation or check and ends all sessions of the mailbox.

| State | Event | Next | What happens |
|---|---|---|---|
| none | sign-in passes the gate | `creating` | as above |
| `creating` | entry found in the listing | `current` | the app password goes to the server, once; the broker forgets it |
| `creating` | mailcow answers with an error or not in time | `removing` | sign-in answers message 13.3; the user can try again at once |
| `creating` | the broker starts and finds it (crash) | `removing` | nobody has the secret; looked up by name, if it exists at all |
| `creating` | second sign-in for the same mailbox | | waits for the first and gets the same app password |
| `current` | sign-in, and the server holds this id | `current` | reused; only the time of the last sign-in changes |
| `current` | sign-in, but the server does not hold it (its answer was lost, its database was restored) | `removing` | a new one is created for this sign-in |
| `current` | released by the server | `removing` | last session and last unsent message are gone |
| `current` | not held by the server for 10 minutes while it does synchronise | `removing` | the server crashed before it stored the answer, or a release was lost |
| `current` | found switched off at mailcow | `suspended` | sessions end |
| `current` | found missing at mailcow | none | sessions end |
| `current` | password stamp changed; mailbox or domain no longer usable; mailbox created anew | `removing` | sessions end (4.5) |
| `current` | 31 days after the last sign-in | `removing` | sessions end; works without the server |
| `suspended` | sign-in, entry still off | `suspended` | refused with message 13.12. **cowlook never deletes this entry**, not after the last session either: it is the user's switch |
| `suspended` | sign-in, entry switched on again | `removing` | the old secret is gone; a new one is created |
| `suspended` | sign-in, entry deleted by the user | none | a new one is created |
| `suspended` | mailbox gone (hourly check) | none | |
| `removing` | mailcow confirms, or entry or mailbox no longer exists | none | |
| `removing` | mailcow unreachable, broker restarted | `removing` | repeated after 1, 5, 15, then every 60 minutes |
| any | mailcow refuses the key | unchanged | all API calls pause until the key file changes |
| `removing` | sign-in of the same mailbox | `creating` for a second entry | independent of the old one |
| any | mailbox renamed at mailcow | none | the old address no longer exists (D-85); mailcow moved the entry, and the clean-up by label removes it when the new address signs in |

**On the server's side** there is a row in `auth.app_password`, or there is none. It is written in one transaction with the session (4.2, step 8). It is deleted, and the grant released, when the sweeper finds neither a session nor an unsent message (3.4), and at once when the broker reports the grant as ended, the app password cannot be decrypted, or the operator calls `session end`. A crash in between is harmless: a grant without a row is removed by the broker after 10 minutes, a row without a session is found by the sweeper at start, and releasing twice does no harm. A grant the broker does not know, because its volume was lost, is answered with "ended": the users sign in again, and leftovers at mailcow go by label at their next sign-in or with `app-password sweep --all` (`12`, 7.2).

**A refused login** leads to a check by the broker (4.5). If entry, mailbox and domain are in order, the account is `Unavailable` and tries again after 1, 5 and 15 minutes, each time after a new check.

**The user's off-switch.** Switching the entry off in mailcow ends all cowlook sessions within the hour, usually at the next connection, and keeps cowlook out until it is switched on or deleted. Deleting the entry ends the sessions but allows a new sign-in. Nothing re-creates an app password behind the user's back (D-103).

**A sent message keeps its credential (D-105, D-122).** What happens to the *cowlook session* (sign-out, "Sign out everywhere", a time limit) leaves a message the user has sent its app password until it has left, for at most 24 hours after sending; then the message goes to Drafts with an explanation (`07`) and the app password goes. A pending send waits up to 24 hours only while the app password still works: if mailcow has removed or disabled it, or the password was changed, the message goes to Drafts at once with an explanation. The same holds for an inactive mailbox and for the operator's `session end`.

**After deletion** the secret stops working on DAV at once and on IMAP, submission and ManageSieve within five minutes, because Dovecot caches a successful login (longer while mailcow's web server is unreachable). mailcow does not close open connections; the server closes its own when the sessions end.

**After R1:** with `Credentials:WorkWhileSignedOut` the operator may allow the app password to be kept for scheduled sending and always-on synchronisation (D-60, Q12). It needs a rule of its own for the limit of 31 days.

### 8.3 `UserPassword` and the split-key scheme (R2, WP-501)

For accounts whose secret the user typed: sign-in through the form and linked `imap` accounts. The same password serves all purposes of the account. This section is the definition of the scheme (D-84); SEC-3 tries it before it is built.

**Definition.** The key is split between the browser's cookie and the server's key ring; the database holds neither.

```
S      = 32 random bytes, created at sign-in, exists only in the cookie ticket (3.2)
Kc     = HKDF-SHA256(ikm = S, salt = session id, info = "cowlook/v1/credential", length = 32)
inner  = AES-256-GCM(key = Kc, nonce = 12 random bytes, tag = 16 bytes,
                     associated data = session id || account id,
                     plaintext = UTF-8 JSON { "v": 1, "login": ..., "password": ... })
stored = DataProtection("Cowlook.Credential.Session.v1").Protect(0x01 || nonce || tag || ciphertext)
```

Ids enter as their 16 bytes in network order (.NET's default order differs). One record per session and account (`auth.session_credential`). The database also holds `SHA-256(S)` as verifier of the session (3.2), which does not help to compute `Kc`. Decryption needs database, key ring and a live cookie; a copy of the database cannot be opened even together with the key ring.

**Unlocked copies.** The credential vault keeps decrypted credentials in memory per session and account:

- A request that passes session validation presents `S`. The vault decrypts if needed and sets the expiry to now plus the linger (`Sync:Linger`). While the session has an open event stream the entry does not expire.
- `GetAsync` returns the unlocked copy of any live session of the principal. If none exists it throws `CredentialUnavailableException(KeyShareAbsent)`: existing connections continue, new ones wait for the next request. This is not an error state and is not shown to the user.
- Entries are byte arrays that are zeroed on removal. Strings handed to protocol libraries are short-lived but cannot be wiped (R15).

**End of life.** The end of a session deletes its records and unlocked copies; the cookie alone is then worthless. A definitive rejection by the back end follows section 9. Each browser has its own session and its own record.

**Today** only the durable mode exists, for linked accounts, and without a switch: the operator allows it by offering the server at all, the person is told on the form that the password is stored, and Q12 asks for work that goes on while nobody is signed in (08, row 127). The split key above waits for the sign-in form.

**Durable mode** (`Credentials:WorkWhileSignedOut`; D-11, D-48). Sign-in additionally stores the credential per account under data protection only (`core.account_credential`, purpose in 8.8). It is used when no unlocked copy exists, and deleted when the back end rejects it, when the account is purged, or at start-up after the option was switched off. The sign-in page then states that this server keeps the password.

### 8.4 `MasterImpersonation` and 8.5 `TrustedHeader`

In-stack, on demand; see Appendix A.

### 8.6 `OAuthToken` (R3; D-29, D-48)

Storage, renewal and the triggers for re-authentication are specified in `13`. The custody contract: one token cache per linked account (an account of C10 uses the cache of the account it was opened from), protected under its own purpose and stored as durable data (`core.account_credential`); the client certificate or secret in a file; renewal single flight per account; a bearer credential returned by `GetAsync` is valid for at least five minutes. Unlinking deletes the cache at once. For a principal whose primary account is `graph` the cache is deleted when its last session ends, unless `Credentials:WorkWhileSignedOut` is set; the next sign-in brings fresh tokens anyway.

### 8.7 What is stored, where, for how long

| Secret | Stored where | Kept until | A copy of the database reveals |
|---|---|---|---|
| App password (R1) | database of the server, data protection | last session and last unsent message gone; 31 days at most | nothing without the key ring; with it, revocable app passwords |
| Address and password of an added calendar (**today**; 09, 12.1) | database, data protection, purpose `Cowlook.CalendarSource.Access.v1` | the person removes the source, or is removed | the host and the user name; with the key ring, the rest |
| Password of a mailbox somebody has added (**today**; 10.2) | database, data protection, purpose `Cowlook.Credential.Durable.v1` | the person removes the mailbox or enters another password, was away for `Retention:AccountPurgeAfter`, or their own mailbox is gone | the address and the server; with the key ring, the password |
| API key, OAuth2 client secret (R1) | files of the broker | replaced by the operator | nothing |
| `UserPassword`, session mode (R2) | database, two layers; unlocked copy in memory | the session ends | nothing usable, even with the key ring |
| `UserPassword`, durable mode (R2, opt-in) | database, data protection | rejection, purge, or option off | nothing without the key ring; with it, the passwords |
| `OAuthToken` (R3) | database, data protection; client credential in a file | unlink, revocation, purge | nothing without the key ring; with it, tokens that still need the client credential |

In every row a compromised running server can read the mail of users with a session (R15).

### 8.8 Data-protection purposes

Location, optional certificate, rotation and loss of the key ring are described in `12`, 7.9. Each use has its own purpose string. This table is the complete list (D-84); a new use means a new row.

| Purpose | Protects | Kept in | Release |
|---|---|---|---|
| `Cowlook.Session.v1` | session ticket with `S` | cookie | R1 |
| `Cowlook.Credential.AppPassword.v1` | temporary app password | `auth.app_password` | R1 |
| `Cowlook.RemoteContent.v1`, `Cowlook.RemoteGrant.v1` | address of a proxied image; permission "show once" (`10`, 4.3) | URLs | R1 |
| `Cowlook.Key.v1` | outer layer of a secret key for encrypted mail; the inner one needs the passphrase of the person | `core.key` | WP-221 |
| `Cowlook.Draft.v1` | text of a draft that will be encrypted | `core.draft`.`html` | WP-221 |
| `Cowlook.Credential.Session.v1` | outer layer of the split-key record | `auth.session_credential` | R2 |
| `Cowlook.Credential.Durable.v1` | password for work while signed out | `core.account_credential` | **today**, for linked accounts |
| `Cowlook.Authorization.v1` | PKCE verifier of a pending Microsoft authorisation | `auth.pending_authorization` | R3 |
| `Cowlook.Credential.TokenCache.v1` | Microsoft token cache | `core.account_credential` | R3 |
| `Cowlook.PushSubscription.v1` | secret of a Microsoft change subscription | `cache.push_subscription` | R3 |

## 9. Account states that concern credentials

The connection state of an account is the member `connection` of the account resource (`05`, 5.2, which owns the wire names) and is stored with reason and time in `core.account`.

- **`Unavailable`** (R1): the back end, the broker or mailcow's API fails, or the mailbox cannot be opened. The operator, or time, fixes it.
- **`AttentionRequired`** (R2, R3): the back end definitively rejected what cowlook presented for a *linked* account, or a needed credential is not stored. The user fixes it.

| Reason of `AttentionRequired` | Typical trigger | Action offered |
|---|---|---|
| `CredentialRejected` | A linked `imap` account refuses the stored password | enter password |
| `CredentialMissing` | A linked `imap` account has no credential in this session (10.2) | enter password |
| `ReauthenticationRequired` | Token renewal needs interaction | redirect |
| `ConsentRequired` | Consent is missing or was withdrawn | redirect, or "contact your administrator" |

Rules:

1. Only a definitive rejection counts: an authentication failure reported by the protocol, a 401 from DAV, an interaction-required token error. Time-outs, connection errors and temporary failures never do.
2. In `AttentionRequired` the account opens no connection and repeats nothing automatically. Cached data stays readable. Writes for the account answer with the API's problem for this state.
3. Other accounts of the principal are not affected (D-29).
   **Today** a refused password is noted with the time (`refused_at`) and never shown to a server again. The person enters another one, which is tried before it takes the place of the old one.
4. A primary account never rests in `AttentionRequired`: a principal whose own sign-in no longer works must not keep reading the cache. Its sessions end (4.5), or it is `Unavailable` (8.2).

## 10. Linking additional accounts (R2 and R3, WP-504)

R1 stores and authorises by account from the start, but has no way to add one.

### 10.1 Same credentials at another back end

Applies to `PassThroughForm` only. After the primary verification the typed credentials are offered once to each back end with `AcceptPrimaryCredentials` whose domain rule matches. Each success becomes an account with `UserPassword` in this session. A refusal is ignored and not repeated during the session, so a second server never sees repeated failures.

### 10.2 User-initiated link (R2 for `imap`, R3 for `graph`)

**Today** built for `imap` (WP-504). In detail:

- Who may link: everybody who can sign in, up to ten mailboxes each. The servers are those of the configuration; nobody can enter one, so cowlook cannot be made to speak to an address inside the network.
- The password is tried once over IMAP before anything is stored, and the address over SMTP: a mailbox whose server does not let it send from the address given is refused.
- **Five wrong passwords in a quarter of an hour** are the end for one person. A server shuts out whoever goes on trying, and for it everybody at this cowlook is the same caller.
- **A credential names the only server it may be shown to** (`BackEndCredential.BackEndId`). Mail, sending and filters find their server through it and through nothing else. The calendar module has one client for each server, and the credential source of an account refuses a credential of any other server than the one its requests go to.
- An added mailbox has folders, messages, writing and signatures, rules if the server has ManageSieve, and calendars, task lists and contacts if the operator has named their address (`Dav:BaseUrl`; 12, 4.5a). Sharing folders stays with the own server. An invitation belongs to the calendars of the mailbox it came to; if that one has none, the event can be put into the own calendar, but not answered, because SOGo answers for its own addresses only.
- Many providers have app passwords that are good for mail only. So a password the calendar server refuses changes nothing about the mail of the account: it is not tried again, and the calendar list says that the server cannot be reached.
- **One default for all accounts.** A person has one default calendar, one default task list and one address book for new contacts. They are those of the own account until the person chooses one of an added mailbox. Without that mailbox they fall back to the own account.
- At Outlook.com people agree in the browser instead of entering a password (13, section 0). The credential is an access token then: `IBackEndCredentialProvider` is asked for mail or for calendars, because a token is good for one of them.
- Removing one deletes its password, cache, drafts and waiting messages here. The mailbox stays as it is. A consent given at a provider is not taken back there; people do that in their account at the provider.

In settings the user picks a back end from those marked `Linkable`.

- `imap`: a credential prompt; verification as in 6.2 steps 4 to 6, including throttling. By default the credential is kept in session mode: after each new sign-in the account shows `CredentialMissing` until the password is entered again. With `Credentials:WorkWhileSignedOut` it is kept in durable mode (8.3) and survives the session (D-48, Q1).
- `graph`: the redirect described in `13`. The pending link is bound to the session and principal that started it; the callback attaches the account only to that principal and only while that session is valid.
- Unlinking deletes the account's credentials at once and purges its cache (D-50).
- Linking and unlinking are audited (D-53).

### 10.3 Administrator mapping (R2)

`Accounts:Mappings` gives a principal a further mailbox on a back end. This is valid only where no user secret is needed: an `imap` back end that declares a master credential, or a second mailbox on `mailcow`. The latter breaks the rule that the broker acts only for a mailbox whose owner signed in (D-102), so the mapping would have to be read and enforced by the broker itself. The mapping is evaluated at sign-in; removing it from the file removes the account at the next start.

Each source is off unless configured: user links need a `Linkable` back end, offered credentials `AcceptPrimaryCredentials`, mappings an entry in the file.

## 11. Authorisation

### 11.1 Rules

1. The request scope (principal id, session id, the principal's account ids) is built only from the validated session. No handler takes a principal, an account owner or a mailbox address from the request.
2. Every id in a path, query or body is resolved through a scoped lookup. A foreign id and an unknown id give the same 404 (`05`, 3.2).
3. Persistence enforces it a second time with mandatory scopes, query filters and composite keys (`06`, section 10). Background work runs in an explicit account scope created by the supervisor, never derived from request data.
4. A request that names several accounts or containers fails as a whole with 404 if one is foreign; message ids in a batch fail one by one (`05`, 3.2).
5. Event-stream subscriptions are derived from the session when the stream opens, and a stream ends with its session.
6. Credential providers take an account id (2.1); the broker takes grant ids, never a mailbox (4.6).
7. In-memory caches are keyed by account or principal id, never by a client-supplied string.
8. Folders of other mailboxes seen through the IMAP shared namespace are part of the account. The back end applies its access control list to the account's own login, and their cached copies stay inside the account.
9. cowlook has no administrator role and no endpoint that crosses principals.

### 11.2 Tests

| Test | Proves |
|---|---|
| Isolation suite: two principals with seeded data; for every endpoint of the OpenAPI document, one generated case per id parameter replays the request as B with A's ids (paths, queries, bodies, batch items) | 404 and no side effect |
| Completeness gate: endpoints are enumerated from the running host; one without an isolation case or an explicit "has no ids" marker fails the build | no endpoint is forgotten |
| Persistence tests of `06`, section 10 | persistence cannot be bypassed |
| Stream test: B's event stream never carries A's tokens; ending A's session closes A's streams | push isolation |
| Provider recorder: fake credential providers and a fake broker record every call; during the whole suite no call names an account or grant outside the caller's scope | credentials cannot be steered |
| Rig test: two real mailboxes on the mailcow rig; cross-access attempts through the browser | end to end |

## 12. Audit events

D-53 requires sign-ins and account linking in the append-only audit log (`audit.event`). Common fields: time, event, outcome, reason code, principal and account ids where known, a hash of the session id, back-end id, authenticator, client address, truncated user agent, correlation id. Never recorded: passwords, tokens, the API key, message content. The login name typed in a failed form sign-in (R2) is stored only as a keyed hash, because users sometimes type a password into that field.

| Event | Written when |
|---|---|
| `session.signed-in` | a session is created |
| `session.sign-in-failed` | a check of 4.3 refused, `state` or code invalid, back end or broker unavailable; R2 also invalid credentials, throttled |
| `session.ended` | with the end reason of 3.1 |
| `session.secret-mismatch` | a valid ticket arrived with a wrong session secret |
| `app-password.created`, `.released`, `.ended` | a sign-in brought a new one; the server gave it up; the broker ended it, with reason. The single calls to mailcow are in the broker's log (D-53) |
| `trace.started` | the operator has asked for the protocol of a mailbox (04, 6.6); the detail names it |
| `folder.shared`, `folder.unshared`, `calendar.shared`, `calendar.unshared`, `address-book.shared`, `address-book.unshared` | somebody else may use a mail folder, calendar or address book, with the rights, or no longer. What is changed in SOGo or another program is not in the log |
| `csrf.rejected` | the request filter refused a call (rate-limited) |
| `credential.stored-durable`, `credential.removed`, `account.linked`, `account.unlinked`, `account.attention` | R2, R3 |

Other events belong to `07`, 12.1 (sending), `08` (rules) and `10`, 11.2 (data and operator commands).

## 13. Failure modes and user-visible messages

Texts are English resource defaults (D-41). They never contain server diagnostics; a correlation id is shown for support. The codes are those of `05`, 5.19: a refused sign-in ends on `/signed-out` with a code, an ended session gives 401 with a code.

| No. | Situation | Server result | Message |
|---|---|---|---|
| 1 | Form (R2): wrong address or password, unknown or disabled mailbox, domain not served, mailbox not permitted | `wrong-credentials`, form shown again | "The e-mail address or password is not correct." |
| 2 | Form (R2): throttled | `throttled`, 429 | "Too many attempts. Try again in a few minutes." |
| 3 | Broker, back end or mailcow not reachable during sign-in | `temporarily-unavailable` | "Sign-in is temporarily unavailable. Try again in a moment." |
| 4 | Session ended by a time limit | 401, `idle` or `absolute` | "Your session has expired. Sign in again to continue." |
| 5 | `state` or code invalid or expired | `state-invalid` | "Sign-in took too long. Try again." |
| 6 | Mailbox not covered by `AllowedUsers` | `not-allowed` | "This mailbox is not enabled for this webmail. Contact your administrator." |
| 7 | Forced password change pending | `password-change-required` | "Change your password in mailcow first, then sign in again." With a link to mailcow. |
| 8 | Unfinished authorisation in this browser, or no mailbox behind the mailcow sign-in | start page, or `no-mailbox` | "Your last sign-in was not completed. If mailcow asked you to log in as mailbox owner, you are signed in there as administrator, and an administrator has no mailbox. Sign out of mailcow and sign in with a mailbox, or use 'Login as' in mailcow's mailbox list first." With "Sign out of mailcow" and "Try again". |
| 9 | Mailbox missing, inactive or shared, or its domain inactive; at sign-in or found by a re-check | `mailbox-inactive`, or 401 `mailbox-unavailable` or `mailbox-recreated` | "This mailbox is not available. Contact your administrator." |
| 10 | Access taken away while signed in: password changed, or the app password switched off or deleted | 401, `password-changed`, `credential-removed` or `credential-disabled` | "Your password was changed or access for this webmail was removed. Sign in again." |
| 11 | API key or client secret refused, or the broker misconfigured | `configuration-error` | "Sign-in is not available because of a server configuration problem. Contact your administrator." |
| 12 | cowlook's app password is switched off in mailcow | sign-in refused, `access-disabled` | "Access for this webmail was switched off in mailcow. Switch on or delete the entry 'cowlook webmail' under App passwords." With a link to mailcow. |
| 13 | Linked account needs attention (R2) | account banner | "This account needs your attention." With the action of section 9. |
| 14 | Account unreachable | account banner | "This mailbox cannot be reached right now." |
| 15 | The request filter refused a request | 403, `csrf-rejected` | "The request was blocked. Reload the page." |
| 16 | Signing out while a message is still being sent | question of the client | text of 3.6, step 1 |

## 14. Test plan (R1)

| Level | Content |
|---|---|
| Unit | Every row of the state table in 8.2 against a fake API, with a simulated crash after each write; name pattern; circuit breaker; combination validation at start-up. |
| In-process host with PostgreSQL | Cookie attributes with and without "shared computer"; session validation including secret mismatch; time limits through the sweeper without any request; sign-out; restart (new host on the same database and key ring); key ring lost. |
| Fake mailcow (OAuth2 and API stub), real broker process | The flow of 4.2 with every failure of 4.3 and 4.4; status 200 with an error body; entry deleted, switched off, renamed; password stamp changed; stop after a refused key; server killed between broker answer and commit; broker killed at every step; empty list of held grants; broker volume lost; 20 app passwords deleted at once. |
| mailcow rig (nightly) | The G2 and G3 scripts kept as contract tests, because mailcow changes monthly. |
| End to end (Playwright) | Sign-in through mailcow with a second factor; administrator session; sign-out of both; expiry overlay and return; two tabs. |
| Security | Isolation suite (11.2); the server container is searched for the API key and the client secret; the secrets scan of `10`, 14.1. |

What G2 and G3 (`../plan/03-spikes.md`) must show beyond the general description there:

**G2, sign-in**

1. The return to the authorisation after password, one-time code, passkey, LDAP and identity-provider logins; `email` in canonical form for each.
2. "Deny", an expired code, a reused `state`; an administrator session; "login as".
3. Forced password change: the flow resumes. Forced second-factor enrolment: the redirect repairs the lost flow. Any sign in API or profile that a factor is enrolled.
4. Dialogs removed with browser tools: a code is issued (expected), and check 5 of 4.3 catches the password case.
5. Mailbox inactive, "sign-in disallowed", shared; domain inactive: profile and API results.
6. Sign-out by form post, with host names of the same and of different registrable domains; the setting that ends mailcow's session after an authorisation.
7. The password stamp after a change by an administrator, by the user, by recovery and through the API; unchanged after other edits of the mailbox; its behaviour for LDAP and identity-provider mailboxes.

**G3, app password**

1. Create for a named mailbox with a key limited to the broker's address, find by name, delete; password policy; the address named in a refusal.
2. Works on 993, 465, 4190 and SOGo's DAV endpoint from outside mailcow's network, for plain, second-factor and identity-provider mailboxes. POP3 and ActiveSync are refused. The mailbox's own switches make no difference.
3. Postfix enforces sender permissions (with G6).
4. After deletion: DAV fails at once, the others within 300 seconds; open connections; a switched-off entry.
5. Twenty deleted app passwords at once from a public address: banned without the allow-list, not banned with it, and the breaker of 8.1 stays below the limit.

## 15. Acceptance criteria (R1)

1. A mailcow user reaches the mailbox by signing in at mailcow; no cowlook page asks for a password (product criterion 2).
2. A mailbox with an enrolled second factor cannot obtain a session without completing it at mailcow.
3. A sign-in for a mailbox that is inactive, shared, in an inactive domain, outside `AllowedUsers` or under a forced password change creates no session and no app password. A mailbox with "Direct forwarding to SOGo" or IMAP switched off can sign in.
4. After the callback, no mailcow access or refresh token is stored anywhere; a second use of the same `state` or code creates no session.
5. Exactly one app password with the instance's label exists at mailcow per signed-in mailbox, limited to four protocols. Within 20 minutes after the last session has ended by sign-out or by a time limit none exists, without any further request; when server or broker was killed at any moment in between, within 20 minutes after both run again. An unsent message extends this to 24 hours at most.
6. Changing the mailbox password, deleting or switching off the app password in mailcow ends every session of the mailbox within the hour, and nothing is created again without a new sign-in.
7. The server's container contains neither API key nor client secret; with a manipulated server the broker opens no mailbox nobody has signed in to.
8. No entry without the own label is ever deleted. Every call to mailcow that changes something or fails is in the broker's log. A refused API key stops all API calls after the first refusal.
9. With 20 app passwords deleted at once, fewer than ten logins fail within ten minutes.
10. Cookie name and attributes are those of 3.2; the session secret appears in no claim and no API response.
11. After closing and reopening the browser the user is still signed in; with "This is a shared computer" not.
12. After a restart a signed-in browser continues without signing in.
13. An open browser tab keeps its session beyond the idle limit; no session outlives the absolute limit.
14. A mailbox disabled in mailcow loses its sessions within the hour.
15. Signing out ends the mailcow session where both host names share a registrable domain. "Sign out everywhere" ends all sessions of the principal at once.
16. An administrator who is signed in at mailcow and opens cowlook twice sees the explanation of message 13.8.
17. A message sent immediately before signing out, while mailcow is down for an hour, is delivered.
18. The isolation suite and its completeness gate pass.
19. Start-up refuses a configuration outside 2.3 and a missing or unreadable secret file.
20. The secrets scan finds no test secret in logs, audit rows, API responses, URLs or claims.

For R2: a database dump plus the key ring, without a browser cookie, cannot decrypt a session-mode password; the form answers identically for an unknown mailbox and a wrong password; the eleventh failed attempt from one address within ten minutes gets 429.

## 16. Open issues

1. **Forced second-factor enrolment** cannot be recognised reliably (4.3). Documented gap of D-10; G2.
2. **Password changes at LDAP or an identity provider** are invisible to mailcow (4.5). Documented; `session end` and "Sign out everywhere".
3. **Sign-out by form post and the password stamp** are not documented interfaces of mailcow (3.6, 4.5); both are in the nightly test (`02`, 8.3).

Owner questions that change this document: Q1, Q12 and Q32 in `../plan/06-open-questions.md`.

## Appendix A. In-stack variant (on demand, not before R2)

cowlook inside mailcow's Compose project (`02`, Appendix A). Users who are signed in at mailcow arrive without a page of their own; no app password is needed. Session authenticator `MailcowSession`, credential providers `MasterImpersonation` and `TrustedHeader`; on a dedicated host name `MailcowOAuth` replaces the bridge, which needs mailcow's host-only session cookie. The cookie is `__Secure-cowlook` with the base path; path scoping is no isolation boundary, because the origin is shared with the mailcow UI and SOGo (D-07). Everything here is unverified (G2, G3).

**Bridge.** mailcow's SOGo auth endpoint answers 200 and names the mailbox when the session belongs to a signed-in mailbox user without a pending forced password change or enrolment; otherwise 403. It does not re-check whether the mailbox is still active, and the same answer carries the secret that mailcow accepts from SOGo for every mailbox, which cowlook must never receive. The contract with nginx:

1. Every request under the base path is checked, except the static prefixes `_framework/` and `_content/`. The check carries no body, a constant original address, and neither `Authorization` nor `X-API-Key`. It is skipped with the result "none" when the browser sent no mailcow cookie.
2. The request reaches cowlook with exactly one header: `X-Cowlook-Bridge: v1 <secret> verified <mailbox>` or `X-Cowlook-Bridge: v1 <secret> none`. One header carries secret and assertion together, so that an assertion sent by a client can never be combined with the secret added by the proxy.
3. If the check itself fails, nginx answers 5xx and forwards nothing. It must not report "none", because "none" ends the session.
4. Only cowlook's own cookie is forwarded.

cowlook reads the header first in the pipeline, accepts it only from `SignIn:MailcowSession:AllowedSources` with a secret equal to the current or previous one in a fixed-time comparison, removes it from the request and never logs it.

| Cookie session | Bridge result | Request | Outcome |
|---|---|---|---|
| none | verified A | page | Sign in A after checks 2 to 5 of 4.3; the state of the mailbox comes from the read-only database account or a read-only API key |
| none | verified A | API call | 401 |
| none | none | page | redirect to the mailcow login |
| session of A | verified A | any | accepted |
| session of A | verified B | any | end A's session (`identity-changed`); a page request signs in B |
| session of A | none | any | end the session (`upstream-ended`) |
| session of A | header missing | API call | 401; the session is kept; a configuration error is logged |

Access ends within one minute of the end of the mailcow session (D-10): API calls are checked each time; event streams are ended after `SignIn:MailcowSession:StreamCycle` (45 seconds) and reconnect through nginx. If a check per request costs too much, `SignIn:MailcowSession:CheckMode` = `Checkpoints` checks only page requests, the session resource and event-stream requests. An open tab keeps the mailcow session alive; cowlook's own limits and the re-check of the mailbox apply in addition. Administrator "login as" reaches the bridge only with `ALLOW_ADMIN_EMAIL_LOGIN` on.

**`MasterImpersonation`.** Login name `<mailbox>*<master user>` with the master password for IMAP, ManageSieve and submission; the mailbox comes from the account record and is refused if it contains the separator.

| Source of the credential | Properties |
|---|---|
| Dedicated master user (target), created through Dovecot's hook directory, accepted only from cowlook's static address | Survives restarts; useless from other addresses. Its name must lie outside `mailcow.local` (D-87), because mailcow's internal submission port exempts that domain from the sender check; the installer uses `cowlook@cowlook.invalid`. |
| Shared one that mailcow generates for its own components (fallback) | New at every Dovecot start; a leak opens every mailbox from wherever Dovecot is reachable |

After a refused login the provider reads the file again and retries once if it changed. If another mailbox logged in with the same credential during the last minute, only this account is `Unavailable`; otherwise all new connections of the back end wait until the file changes or a login succeeds. A master login passes neither mailcow's protocol switches nor the states "sign-in disallowed" and "shared", so cowlook checks the mailbox itself and serves only active accounts. Whether Postfix enforces sender permissions for it is open (G3); if not, `Credentials:SubmissionProvider` = `AppPassword` applies to submission.

**`TrustedHeader`.** For requests to SOGo's internal address cowlook adds SOGo's trusted user header with the mailbox of the account record. One authentication handler is the only code that knows the header name; no header of a browser request is ever copied. Because SOGo then has no credential for sending mail, D-27 sets the scheduling mode to `client`.

Additional audit events: `bridge.rejected`, `impersonation.reloaded`, `impersonation.rejected`. To be shown then: a browser without a mailcow session gets no data; after a mailcow logout the next API call is refused and open event streams end within 60 seconds; a forged bridge header creates no session; neither the mailcow cookie nor mailcow's secret appears in any request received by cowlook.
