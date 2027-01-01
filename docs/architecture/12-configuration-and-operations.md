# 12 - Configuration and operations

> cowlook | architecture | 2026-12-28 | status: draft v2, after the independent review; the keys of R1.0 and the two of R1.1 rules are built

### State of the implementation, 2026-12-28

`serve` and `check-config` load, check and report the whole configuration as sections 3, 4 and 6 describe it: phases 1 to 4, every
finding in one run, with file and line or the name of the environment variable.

| Keys | Today |
|---|---|
| `Hosting:*`, `Session:*`, `Broker:*`, `Storage:Database:*`, `DataProtection:*`, `Ui:*`, `Security:*` (Development), `Logging:LogLevel:*` | have an effect |
| `BackEnds:*`: `Type`, `Hostname`, `WebUrl`, `AllowedUsers`, `Tls:TrustAnchorFile`, `OAuth2:*`, `MailcowApi:*`, `Credentials:*`, `Imap:Host`, `Imap:Port`, `Imap:ServerName`, `Smtp:*`, `Sieve:*`, `Web:*`, `Dav:BaseUrl`, `Dav:Host`, `Dav:Port`, `Dav:ServerName`, `Dav:MaxConcurrentRequests`, `Identities:*`, `Rules:AllowedRedirectDomains`, `Quarantine:Enabled`, `TemporaryAddresses:Enabled`, `SpamFilter:Enabled` | have an effect |
| `Storage:Blobs:QuotaTotal`, `Storage:MinFreeSpace`, `Retention:BodyIdleExpiry`, `Retention:AccountPurgeAfter`, `Retention:AuditLogAge`, `Rendering:TextOnly`, `RemoteContent:Enabled`, `Outbound:AdditionalDeniedNetworks` | have an effect |
| `Updates:*` | have an effect, as soon as an image is published (4.15) |
| `Notifications:Push`, `Publishing:Calendars`, `Publishing:Keys` | have an effect (4.15) |
| `BackEnds:*:Imap:MaxConnections`, `Diagnostics:ProtocolTrace:Accounts` | have an effect (04, 7 and 6.6) |
| `Features:Rules`, `Features:Calendar` | are refused as keys of a later release, **although rules and the calendar are built** |
| the other keys of `BackEnds:*:Dav` | are refused as keys of R2 |

The back-end type `imap` exists in Development only: a mail server without TLS, by default the one of `scripts/dev-services.sh` (8.1). All verbs of 7.2 exist.

The probes of phase 5 run with `check-config --probe` and with the verb `status`; nothing runs them by itself after the start. Two of them say more than 6.2 asks: a refused certificate is reported with its names, its issuer and its end, and the API key is tried with a change of nothing, so that a key with read access only is found (`PRB520`). `PRB502` is only found at the start, because a check beside the running server would always report it. For ManageSieve the check goes as far as STARTTLS and looks at the certificate as well.

`CFG305` is reported at every start and by `check-config --probe`, with the number of accounts. They are deleted 7 days after nobody used them, so an id that was changed by mistake has to be put back before.

This document is the configuration reference and the operations handbook of cowlook. It owns every configuration key. It fulfils "mail servers are configured in files, no UI" (REQ-AUTH-02, REQ-AUTH-03): an installation is described by one file, the file is validated at start, and there is no administration interface.

**R1 has about 40 keys** (D-115). They are described in section 4 and listed at a glance in `../plan/00-r1-core.md`, 7.1. Every other name in this document is a **constant** of the build in R1, or belongs to a later release. cowlook runs side-by-side with one mailcow server (D-57); keys of the in-stack variant are in Appendix A (on demand, D-118).

Out of scope, with the owning document: Compose file, set-up script, proxy recipes and the mailcow checklist (`02-mailcow-integration.md`); sign-in flows, broker and custody (`03-authentication-and-sessions.md`, `../plan/00-r1-core.md` section 3); endpoint paths (`05-unified-api.md`); tables (`06-data-model-and-storage.md`); threat model (`10-security.md`).

**Gn** marks a value or behaviour that spike Gn must confirm. "Unverified" means taken from source reading or documentation, never executed. A number in brackets, for example (07), names the document that gives the reason for a value.

## 1. Requirements covered

| Requirement | Where |
|---|---|
| REQ-AUTH-02 mail servers defined in configuration files | 3, 4, 5 |
| REQ-AUTH-03 no user interface for that configuration | 2, 6 (validation and `check-config` are the feedback channel) |
| REQ-AUTH-01 no password database | 3.4, 4.7, 7.9 |
| REQ-DEP-01 mailcow baseline without any other server | 5.1 |
| REQ-CONN-01, REQ-CONN-02, REQ-CONN-03 (R2, R3) | later keys in 4.3 to 4.10; 5.3, 5.5 |
| REQ-ID-02 wildcard identities | 4.9 |
| REQ-CAL-02 calendars from the connected servers | 4.8 |
| REQ-IMP-04 safe rendering, remote content | 4.13 |
| REQ-IMP-12 survives updates, can be rolled back | 7.7, 7.8 (the mailcow side is in document 02) |
| REQ-IMP-13 image, health check, structured logs, backup and restore, validation at start | 6, 7 |
| REQ-ARCH-02 no credential in the browser | 3.4 |

## 2. Principles

1. **One file describes the installation** (D-40). Defaults ship in the image, environment variables override single values.
2. **There is no mode switch** (D-02). Behaviour follows from the back ends that are declared. Pointing cowlook at a mailcow server takes two host names, an OAuth2 client and an API key; the rest are defaults.
3. **Every key is a promise to support all its values.** A constant becomes a key only when an installation needs another value.
4. **Fail fast and report everything.** Validation collects all findings in one run, prints them with key path and source, and the process refuses to start on any error. An unknown key is an error, not a silently ignored typo.
5. **Read once.** Everything under `Cowlook` is bound at start into immutable options. Changing it needs a restart (6.5).
6. **Secrets are referenced, not embedded,** and options objects never hold secret values, so printing the effective configuration is safe by construction.
7. **Safe defaults.** Every setting that weakens a protection is reported at each start.

## 3. Configuration sources and precedence

### 3.1 Sources

Later sources override earlier ones key by key. Keys are case-insensitive.

| # | Source | Content |
|---|---|---|
| 1 | The build | The default of every key that has one, beside its rule in `CowlookOptionsBinder` (*Proposed*: a second copy in a file could differ). `check-config --print` shows them. `appsettings.json` in the image holds only log levels. |
| 2 | `appsettings.Development.json` | Only in environment `Development` (section 8). Not contained in the published image. |
| 3 | Installation file `/opt/cowlook/config/cowlook.json` | The installation (D-40). JSON with `//` and `/* */` comments and trailing commas. The environment variable `COWLOOK_CONFIG_FILE` or the option `--config` changes the path. Server and broker read the same file. |
| 4 | Environment variables `Cowlook__…` and `Logging__…` | Single values (3.3). |

Only `Cowlook:*` and `Logging:LogLevel:*` are part of the contract; other framework sections in the installation file give warning `CFG140`. A missing installation file is error `CFG100`. Setting `COWLOOK_CONFIG_FILE` to the empty string declares that there is none (tests). `COWLOOK_ROOT_DIRECTORY` moves everything of 3.2 from `/opt/cowlook` to another directory (*Proposed*); development, CI and tests use it, an installation has no need to.

### 3.2 File locations

Paths inside the containers; the host side is in 02, section 3.2.

| Path | Content | Process | Written by cowlook |
|---|---|---|---|
| `/opt/cowlook/config/cowlook.json` | installation file, no secret | server, broker | never |
| `/opt/cowlook/secrets/` | secret files; **each process has its own directory at this path** | server; broker | never |
| `/opt/cowlook/keys/` | data-protection key ring (7.9) | server | yes |
| `/opt/cowlook/data/cache/` | body and attachment cache per account (D-23), rebuildable | server | yes |
| `/opt/cowlook/data/files/` | files of unsent drafts, one directory for each account (D-62; 06, 7) | server | yes |
| `/opt/cowlook/data/spool/` | composed messages of waiting sends, staging of downloads and copies (D-62; 06, 7) | server | yes |
| `/opt/cowlook/data/traces/` | protocol traces (4.16) | server | yes |
| `/opt/cowlook/broker/` | list of grants, one file (D-119) | broker | yes |
| `/opt/cowlook/backup/` | backup sets (7.7), read-only view | server | never |
| `/tmp` | runtime scratch, tmpfs | both | yes |

Mount the configuration **directory**, not single files: a single-file mount keeps showing the old content after the file was replaced.

### 3.3 Environment overrides

`Cowlook__Section__Key` overrides `Cowlook:Section:Key`; `__` stands for the level separator; a back-end id is one level (`Cowlook__BackEnds__mailcow__Hostname`); a list element is addressed by index. A normal installation needs none. Define a list in exactly one source; a list assembled from several sources gives warning `CFG130`.

### 3.4 Secrets

1. Secrets are given by file reference only (D-68). A key `XFile` holds an absolute path; the file content is the secret after one trailing line break is removed. The file must exist, be readable by the process user, be non-empty and at most 64 KiB (`CFG400`).
2. The bare key `X` is recognised only to be refused: `CFG410` for a literal in a JSON file, `CFG411` for one in an environment variable. On a mailcow host the environment of every container can be read from mailcow's network, whichever Compose project it belongs to (D-51). The message never echoes the value.
3. Each process checks only the secrets it needs. **The server refuses to start if it can read the API key or the client secret** (`CFG412`, D-102).
4. Secret values never enter logs, traces, problem details, identity claims or the database (D-48, D-53).
5. The broker's secrets are read again when their file changes and after mailcow refused them (03, 8.2), so rotating them needs no restart. The others are read at start only.

| Secret of R1 | Key | Process |
|---|---|---|
| API key; OAuth2 client secret | `MailcowApi:KeyFile`; `OAuth2:ClientSecretFile` | broker |
| shared token | `Broker:TokenFile` | both |
| database password | `Storage:Database:PasswordFile` | server |
| certificate of the key ring and its password, optional | `DataProtection:CertificateFile`, `DataProtection:CertificatePasswordFile` | server |

### 3.5 Value syntax

| Type | Syntax | Example |
|---|---|---|
| duration | `[d.]hh:mm:ss[.fff]` | `00:10:00`, `30.00:00:00` |
| size | integer number of bytes, or a number followed by `KiB`, `MiB` or `GiB` | `256MiB` |
| network | IPv4 or IPv6 address, or CIDR block | `172.30.0.0/24` |
| list | JSON array (see 3.3) | `[ "en", "de" ]` |
| back-end id | `^[a-z][a-z0-9_]{0,31}$` without `__` | `mailcow` |

A back-end id is permanent: accounts refer to it, and it is part of the OAuth2 redirect address. `DisplayName` is what users see and may change freely.

## 4. Configuration reference

### 4.1 Conventions

Every key is relative to the section named in the heading; all sections are children of `Cowlook`. In each subsection

- the **table** holds the keys of R1. "R1.1" or "R1.2" in the last column means that the key arrives with that delivery;
- **Constants** are values of the build. The names exist so that documents and code can refer to them; writing one into the file is an unknown key (`CFG201`);
- **Later** names the keys of later releases with their planned default. In R1 they give error `CFG302` ("needs release R2").

**One exception for development.** In environment `Development` the back-end type `imap` is accepted from the first build, together with every key marked "`imap`" below and the sign-in form, because daily work and the integration tests need a back end that is not a mailcow (D-97; 01, 6.4).

A value outside the stated range is error `CFG204`.

### 4.2 `Hosting`

| Key | Type | Default | Rule and meaning |
|---|---|---|---|
| `PublicUrl` | URL | required | Address under which users open cowlook: absolute, `https` outside Development (`CFG321`), path `/`. Source of the redirect address, cookie scope and the origin comparison of the request filter (D-49); never derived from request headers. |
| `AdditionalUrls` | list of URL | empty | **Today.** Further addresses for the same cowlook, 20 at most, under the same rules as `PublicUrl` (02, 3.5a). `PublicUrl` stays the one mailcow and Microsoft send people back to, and the one in published calendars. |
| `TrustedProxies` | list of network | empty | Peers whose forwarded headers (client address, scheme, host) are honoured (D-39). In the documented set-up the gateway of cowlook's own network. Empty: warning `CFG433`. |
| `MaxUploadSize` | size | `128MiB` | Largest body of one attachment upload. The proxy's body limit must not be smaller. 1 MiB to 1 GiB (*Proposed*). |

- Constants: `Port` 8080; `ForwardLimit` 1; `AllowedHosts` the hosts of `PublicUrl` and `AdditionalUrls`; `BasePath` `/`; `ShutdownTimeout` 20 s (shorter than the container's stop grace period); `ExposeOpenApi` only in Development. HTTPS redirect and strict transport security are the proxy's job (D-39).
- Later: none planned; `BasePath`, `PrefixHandling` in Appendix A.

### 4.3 `SignIn`, `Session`, `Broker`

| Key | Type | Default | Rule and meaning |
|---|---|---|---|
| `Session:IdleTimeout` | duration | `7.00:00:00` | 5 min to 30 d; not above `AbsoluteTimeout` (`CFG340`). An open application counts as activity (D-104; 03, 3.4). |
| `Session:AbsoluteTimeout` | duration | `30.00:00:00` | At most 30 d, because the broker ends every grant after 31. |
| `Broker:TokenFile` | secret | `/opt/cowlook/secrets/broker.token` | Shared by server and broker; at least 32 characters (`CFG401`). |

- Constants: `Broker:Address` `http://cowlook-broker:8081` (can be set in Development); `Session:MaxPerPrincipal` 20; idle limit of a session on a shared computer 1 h; hourly re-check of every grant. Cookie name and attributes are fixed (D-49). Sign-in through mailcow is the only method, so there is nothing to choose.
- Later (R2, form for `imap`): `SignIn:PassThroughForm:Enabled` (`false`), `SignIn:PassThroughForm:DefaultBackEnd`, `SignIn:HintText:{culture}`, `SignIn:Default`, `SignIn:Throttle:FailuresPerAddress` (10), `SignIn:Throttle:Window` (10 min), `SignIn:Throttle:MaxAccountDelay` (30 s), `SignIn:Throttle:MaxConcurrentVerifications` (8). R3: `SignIn:OpenIdConnect:Enabled`, `SignIn:OpenIdConnect:BackEnds`.

### 4.4 `Accounts` (R2, D-12)

No key in R1. Later: `UserLinking:Enabled` (`true`), `Mappings:{principal}:{name}:BackEnd`, `Mappings:{principal}:{name}:Mailbox` (03, 10.3), `MaxPerPrincipal` (10).

### 4.5 `BackEnds:{id}`: common keys

Exactly one back end to sign in with (`CFG300`). Servers of which people may add mailboxes stand beside it (4.5a).

| Key | Type | Default | Rule and meaning |
|---|---|---|---|
| `Type` | `mailcow` | required | Back-end type (D-14). `imap` R2, `graph` R3. **Today** `imap` with `Linkable` (4.5a) and `outlook` (4.5b) for added mailboxes. |
| `DisplayName` | text | the id | 1 to 64 characters. |
| `Hostname` | host | required | Public host name of the mailcow server (`MAILCOW_HOSTNAME`): base of all endpoints, and the name its certificate must carry. |
| `WebUrl` | URL | `https://{Hostname}/` | Root of the mailcow web interface as browsers and cowlook reach it; set it when mailcow publishes HTTPS on another port. The OAuth2 pages, the administration API, the sign-out form and the links to mailcow's pages are derived from it. `https` only. |
| `Web:Host`, `Web:Port` | host, integer | those of `WebUrl` | **Today.** Where cowlook reaches the web server, if browsers find it elsewhere, for example `nginx-mailcow` in a Docker network (02, 3.1). The request keeps the name of `WebUrl`. |
| `Web:ServerName` | host | that of `WebUrl` | **Today.** Another name the certificate there may carry. |
| `AllowedUsers` | list of address, domain, or `*.` and a domain for everything below it | absent: every mailbox | Who may use cowlook (Q27); everybody else is refused after signing in at mailcow. An empty list is error `CFG204`. mailcow itself has no such permission: its switch "Direct forwarding to SOGo" only controls a redirect (D-06). Enforced by the broker. |
| `Tls:TrustAnchorFile` | file | none | PEM file with additional root certificates, for a private certificate authority. Applies to every connection to this back end. |
| `Rules:AllowedRedirectDomains` | list of domain, or absent | absent: unrestricted | R1.1: external domains that forwarding and redirect rules may target (Q19). Internal domains are always allowed; an empty list allows only them. |

- Constants: `RecipientDelimiter` `+`; links to mailcow's pages on (`Links:MailcowSettings`); identifier for authentication results is `Hostname` (`TrustedAuthServIds`, 10, 4.5); `Sync:AlwaysOn` off.
- Later: `Enabled` (`true`), `Domains`, `LoginNameFormat` (`{address}`), `CaseSensitiveLocalPart` (`false`), `RecipientDelimiter`, `Linkable` (`false`), `AcceptPrimaryCredentials` (`false`), `Rules:SpamHeader:Name`, `Rules:SpamHeader:Value` (all `imap`, some `graph`); after R1 `Sync:AlwaysOn`, `TrustedAuthServIds`, `MailHostNames`, `InternalDomains`, `Links:LegacyWebmail`.

### 4.5a Servers of added mailboxes (**today**, WP-504)

A back end with `"Type": "imap"` and `"Linkable": true`. Nobody signs in to cowlook with it. Every person can add mailboxes of it in the settings (03, 10.2), and nobody can add one of a server that is not here.

| Key (under `BackEnds:{id}`) | Default | Rule and meaning |
|---|---|---|
| `DisplayName` | the id | What people see when they choose. |
| `Hostname` | none | Name of all three services. Not needed if `Imap:Host` and `Smtp:Host` are there (`CFG203`). |
| `Imap:Host`, `Imap:Port`, `Imap:Security` | `Hostname`, 993, `Tls` | `Tls` only. |
| `Smtp:Host`, `Smtp:Port`, `Smtp:Security` | `Hostname`, 587, `StartTls` | `Tls` or `StartTls`. With `Tls` the port is 465 by default. |
| `Sieve:Host`, `Sieve:Port`, `Sieve:Security` | none, 4190, `StartTls` | Without `Sieve:Host` there are no rules, automatic replies and forwarding for these mailboxes. |
| `Dav:BaseUrl` | none | Calendars, task lists and address books of these mailboxes, for example `https://dav.partner.example/`, or `https://mail.partner.example/SOGo/dav/` for another mailcow, which is known by this path. Must be an https address that ends with `/`. Without it these mailboxes bring mail only. Servers whose calendars and address books are at different hosts are not supported. |
| `Dav:MaxConcurrentRequests` | 4 | For all people together. |
| `Tls:TrustAnchorFile` | none | As for the own server. Each certificate must carry the host name of its service, or its `ServerName`. |
| `Imap:ServerName`, `Smtp:ServerName`, `Sieve:ServerName`, `Dav:ServerName`; `Dav:Host`, `Dav:Port` | none | As for the own server (4.6, 4.8). |
| `Identities:*`, `Rules:AllowedRedirectDomains` | as for the own server | 4.8, 4.5 |

- `None` for a `Security` exists in Development only and is listed under "Insecure settings".
- The id is permanent, as for the own server. If the server leaves the file, its mailboxes stay in the list as "not offered any more"; their cache goes after 7 days without a visit.
- `check-config --probe` tries these servers too, with the id behind the name of the service.
- Choose servers with care: every person can try passwords there in the name of this installation (five in a quarter of an hour), and the passwords of the mailboxes that were added are stored here, encrypted.

### 4.5b Outlook.com (**today**, WP-601 to WP-604)

A back end with `"Type": "outlook"`. People can add mailboxes of Outlook.com, Hotmail and Live with a consent in the browser (13, section 0). The operator registers cowlook at Microsoft first (`../guides/operator.md`).

| Key (under `BackEnds:{id}`) | Default | Rule and meaning |
|---|---|---|
| `OAuth2:ClientId` | none, required | "Application (client) ID" of the registration. |
| `OAuth2:ClientSecretFile` | `secrets/{id}-oauth.secret` | The value of the client secret. The server reads it, not the broker. |
| `Graph:Calendars`, `Graph:Contacts`, `Graph:Tasks` | `true` | What people are asked for beside mail. With `false` for all three it is mail only. Whoever has agreed before one of them was switched on has to sign in again. |
| `DisplayName` | `Outlook.com` | What people see when they choose. |
| `OAuth2:Authority`, `Graph:BaseUrl`, `Imap:*`, `Smtp:*` | the addresses Microsoft names | Only if Microsoft changes them. https addresses that end with `/`. |
| `Tls:TrustAnchorFile`, `Rules:AllowedRedirectDomains` | as in 4.5a | |

`check-config` prints the redirect address to register: `{PublicUrl}auth/link/{id}/callback`. Changing the id or `PublicUrl` changes it. A client secret ends after two years at the latest; then no added mailbox gets new tokens, and the log says `OAuthRefused` with `invalid_client`.

### 4.6 Endpoints: `Imap`, `Smtp`, `Sieve`

| Key (under `BackEnds:{id}`) | Type | Default | Rule and meaning |
|---|---|---|---|
| `Imap:Host`, `Imap:Port` | host, integer | `Hostname`, 993 | TLS from the start |
| `Imap:MaxConnections` | integer | 400 (G8) | Cap on simultaneous IMAP connections of cowlook, all users together (D-16; 7.10). |
| `Smtp:Host`, `Smtp:Port` | host, integer | `Hostname`, 465 | TLS from the start (D-19) |
| `Sieve:Host`, `Sieve:Port` | host, integer | `Hostname`, 4190 | R1.1; STARTTLS, required |
| `Imap:ServerName`, `Smtp:ServerName`, `Sieve:ServerName` | host | `Hostname` | **Today.** The name the certificate must carry, for a service that has one of its own. |

The certificate must match `Hostname` or the `ServerName` of the service, also if `Host` is the name of a container (D-64); there is no switch for that. A self-signed or private certificate needs `Tls:TrustAnchorFile`.

- Constants: `Imap:WorkConnectionsPerAccount` 2; `Imap:MaxNewConnectionsPerSecond` 10; `Imap:StatusPollInterval` 2 min; `Imap:SharedFolders` all; `Imap:BodySearch` from the profile, corrected when searches turn out slow (04, 11); `Imap:Timeout` 2 min, connecting 10 s; `Smtp:Timeout` 5 min; `Smtp:MaxConcurrent` 8; `Smtp:MaxRecipients` 500; `Smtp:MaxMessageSize` what the server announces; `Smtp:EhloName` host of `PublicUrl`.
- Later (`imap`): `Imap:Security`, `Smtp:Security`, `Sieve:Security` (`Tls`, `StartTls`; `None` only in Development, warning `CFG430`), `Tls:Verification`, `Tls:PinnedSha256`, `Imap:FolderPaths:{role}`, `Imap:ForwardClientAddress`, `Smtp:ServerSavesSentCopy`; the port defaults are 993, 587 and 4190.

### 4.7 Credentials and mailcow services

| Key (under `BackEnds:{id}`) | Type | Default | Rule and meaning |
|---|---|---|---|
| `OAuth2:ClientId` | text | required | The OAuth2 application created in mailcow's administration. Its redirect address is `{PublicUrl}auth/oauth/{id}/callback`; `check-config` prints it. |
| `OAuth2:ClientSecretFile` | secret | `/opt/cowlook/secrets/mailcow-oauth.secret` | Broker only |
| `MailcowApi:KeyFile` | secret | `/opt/cowlook/secrets/mailcow-api.key` | Broker only. A dedicated **read-write** key; mailcow has no narrower kind (D-10). Its allow-list must contain the broker's address as mailcow sees it (02, 3.3). Never use mailcow's option to skip the address check. |
| `Credentials:AppPassword:InstanceLabel` | text | host of `PublicUrl` | Letters, digits, dot, hyphen. Part of the name of every app password cowlook creates, visible to the user in mailcow; cowlook deletes only entries with its own label. Two installations on one mailcow need different labels. Before changing it run `app-password sweep --all`. |
| `Quarantine:Enabled` | boolean | `false` | **Today.** People see in cowlook what the spam filter has held back for them, and can have it delivered or delete it (02, 5.5). cowlook cannot see whom you have forbidden the quarantine in mailcow, so this is for everybody. Server and broker both read it, and the broker decides. |
| `TemporaryAddresses:Enabled` | boolean | `false` | **Today.** People can have mailcow make up addresses that end after some time (02, 5.6). Like the quarantine it is for everybody, whatever you have forbidden single people in mailcow, and server and broker both read it. |
| `SpamFilter:Enabled` | boolean | `false` | **Today.** People can change mailcow's spam filter for their mailbox: how strict it is, whom it lets through and refuses, its messages about the quarantine, and whether mail has to travel encrypted (02, 5.7). For everybody as well, and read by both processes. |

- Later: `Credentials:WorkWhileSignedOut` (`false`; the operator's permission for scheduled sending and stored passwords, D-48, D-60); `MailcowDatabase:*` (reading sender permissions from mailcow's database) is not planned any more outside Appendix A.

### 4.8 `Dav` (R1.2; D-25, D-26, D-27)

| Key (under `BackEnds:{id}`) | Type | Default | Rule and meaning |
|---|---|---|---|
| `Dav:BaseUrl` | URL | `{WebUrl}SOGo/dav/` | R1.2. Root of SOGo's DAV service, `https`, ends with `/`. `http` only for the own machine. |
| `Dav:Host`, `Dav:Port`, `Dav:ServerName` | host, integer, host | those of `Web:*` if the address has the same host and port as `WebUrl`, otherwise those of the address | **Today.** Where cowlook reaches it, as in 4.5. |
| `Dav:MaxConcurrentRequests` | integer | 4 (G8) | R1.2. 1 to 16 (**today** 20) simultaneous requests for all accounts together. SOGo's workers are shared with ActiveSync (7.10). |

- Constants: `Dav:Profile` `sogo`; `Dav:Scheduling:Invitations` and `Dav:Scheduling:Replies` `server` (D-27, G4); `Dav:Timeout` 30 s; `Dav:MultigetBatchSize` 50; `Dav:ActivePollInterval` 90 s, `Dav:IdlePollInterval` 10 min (D-25), `Dav:AddressBookPollInterval` 15 min; `Dav:SlowThreshold` 2 s (above it the poll interval doubles); `Dav:Directory:FullCopyMaxEntries` 5000, `Dav:Directory:MinQueryLength` 2, `Dav:Directory:MaxResults` 20. **Today** calendars are asked every 60 s, address books every 5 min, the directory once a day, and the interval does not follow the latency (09, 9.1).
- Later: `Dav:Access` (`Basic`, `Digest`, `Bearer`, `None`), `Dav:CalDavUrl`, `Dav:CardDavUrl` (URL, `auto`, or a path template with `{user}`), `Dav:UserNameFormat`, `Dav:AllowedRedirectHosts` (all `imap`); after R1 `Dav:FreeBusy`, `Dav:Sharing`, `Dav:Scheduling:*` as keys.

### 4.9 `SenderGrants` and `Identities` (D-21, D-106)

| Key (under `BackEnds:{id}`) | Type | Default | Rule and meaning |
|---|---|---|---|
| `Identities:AllowFreeFormFrom` | boolean | `true` | Typed From address and wildcard identities. `false`: only listed addresses. |
| `Identities:WhenServerDoesNotEnforce` | `Refuse` or `Allow` | `Refuse` | For a mail server that is found not to check senders at all (07, 5.7). Listed addresses, such as the user's aliases, work in both cases. `Allow` permits every other address too; each such send is audited, and the start reports the setting as insecure. |
| `Identities:SenderHeader` | boolean | `false` | Adds a `Sender` header naming the mailbox to mail from other addresses (Q16). |

- Constants: permissions are listed through the broker, at most every 15 min per account (`SenderGrants:RefreshInterval`), and decided by the probe; probe budget 30 checks in 10 min per account, 2 at a time, 20 s each, beyond it the check answers "unknown" and the user may send (07, 5.6); a confirmed verdict is kept 24 h, a refusal 5 min; `SenderGrants:DeliveryHeaders` `X-Original-To`, `Delivered-To`; `Identities:MaxPerAccount` 50; remembered addresses 100.
- Later: `SenderGrants:Patterns:{name}:Pattern`, `SenderGrants:Patterns:{name}:Principals` (`imap`, `graph`: an address, `*@domain` or `*`, with the placeholders `{address}`, `{localPart}`, `{domain}`; on `mailcow` always an error, because cowlook never grants there, D-21), `SenderGrants:Probe:Enabled` (`imap`).

### 4.10 `Graph` (R3, D-29)

No key in R1.

| Key (under `BackEnds:{id}:Graph`) | Type | Default | Rule and meaning |
|---|---|---|---|
| `Tenant` | GUID, `organizations`, `common` or `consumers` | required | Authority segment (R09 2.2). |
| `ClientId` | GUID | required | The deployment's own app registration. |
| `ClientCertificateFile` (with `ClientCertificatePasswordFile`), or `ClientSecretFile` | secret | exactly one | Certificate preferred. |
| `ClientSecretExpires` | date | none | Warning `CFG422` from 30 days before; a certificate carries its own date. |
| `Authority`, `Endpoint` | URL | `https://login.microsoftonline.com`, `https://graph.microsoft.com/v1.0` | `Endpoint` must end in `/v1.0` (D-29). |
| `Features` | list of `MailboxSettings`, `Calendar`, `Contacts`, `Directory`, `Shared` | the first three | Determines the requested scopes (document 13). Mail with sending is always on. |
| `AllowedTenants` | list of GUID | empty: any | Only with `organizations` or `common`. |
| `SharedMailboxes` | list of address | empty | Declared shared mailboxes (D-21); each user sees those the service lets them open. |
| `MaxConcurrentRequestsPerMailbox` | integer | 4 | 1 to 4 (D-29). |
| `ActivePollInterval` | duration | `00:00:30` (13) | Inbox; the other containers keep the ratios of 13, 7.2. |
| `Webhooks:Enabled` | boolean | `false` | Optional trigger; `Hosting:PublicUrl` must be reachable from the Internet. |
| `ProxyUrl` | URL | none | Outbound proxy for the authority and Graph hosts only. |

### 4.11 `Sync` and `Search`

No key in R1. Constants:

| Name | Value | Meaning |
|---|---|---|
| `Sync:Linger` | 10 min | An account stays connected after its last session or event stream closed (D-16) |
| `Sync:MaxActiveAccounts` | 1000 (G8) | Further activations wait and the account reports "busy" |
| `Sync:Backfill:BatchSize`, `Sync:Backfill:MaxConcurrent` | 500, 4 (G8) | Messages per transaction (D-17); accounts back-filling at the same time |
| `Sync:Backfill:Preview` | newest page of a folder only | Preview texts of older messages are fetched when they are scrolled into view (D-116) |
| `Sync:FullReconcileInterval`, `Sync:Reconnect:MaxDelay` | 1 d, 5 min | 04 |
| `Sync:MetadataHorizon` | none | All messages are indexed |
| `Sync:BodyPrefetchCount` | 10 | Bodies fetched ahead for the newest unread rows |
| `Sync:Events:HeartbeatInterval`, `Sync:Events:MaxStreamsPerPrincipal` | 20 s, 10 | D-79; the oldest stream is closed beyond it |
| `Search:RemoteTimeout` | 20 s | Wait for the mail server's body search (D-23) |

### 4.12 `Storage`, `DataProtection`, `Retention`

| Key | Type | Default | Rule and meaning |
|---|---|---|---|
| `Storage:Database:ConnectionString` | text | `Host=cowlook-db;Database=cowlook;Username=cowlook` | PostgreSQL connection string without password (`CFG410`). |
| `Storage:Database:PasswordFile` | secret | `/opt/cowlook/secrets/db.password` | |
| `Storage:Blobs:QuotaTotal` | size | `20GiB` | Cached bodies and attachments of all accounts; least recently used go first (D-23). |
| `Storage:MinFreeSpace` | size | `10GiB` | Free-space guard (D-116; 7.10). 1 GiB to 1 TiB. |
| `DataProtection:CertificateFile`, `DataProtection:CertificatePasswordFile` | secret file, secret | none | Optional: PKCS#12 with private key that encrypts the key ring (7.9). Named but not loadable: `CFG421`. |
| `Retention:BodyIdleExpiry` | duration | `14.00:00:00` | Cached bodies and attachments not read for this long are removed (D-50). At least 1 h, not above `AccountPurgeAfter`. |
| `Retention:AccountPurgeAfter` | duration | `30.00:00:00` | Everything cached for an account is purged this long after its last sign-in (D-50, Q12). |
| `Retention:AuditLogAge` | duration | `180.00:00:00` | At least 30 d (D-53, Q23). Also the age at which ended session records go. |

- Constants: `Storage:Database:MaxPoolSize` 50; `Storage:Database:StartupTimeout` 1 min; migrations run at start; directories as in 3.2; `Storage:Blobs:QuotaPerAccount` 256 MiB; `Storage:Blobs:MaxItemSize` 25 MiB, larger parts are streamed through and not cached; `Retention:DeletedMailboxGrace` 30 d; `Retention:RemovedBackEndGrace` 7 d; finished sends 7 d; spooled message whose Sent copy could not be saved 7 d; `Retention:SweepInterval` 1 h; uploads without use 24 h.
- Later: `DataProtection:PreviousCertificateFiles` with the first need for a rotation; `Retention:AttentionRequiredGrace` (7 d, R2).

### 4.13 `Security`, `Rendering`, `RemoteContent`, `Outbound`

| Key | Type | Default | Rule and meaning |
|---|---|---|---|
| `Rendering:TextOnly` | boolean | `false` | Kill switch: every message is shown as text. |
| `RemoteContent:Enabled` | boolean | `true` | D-46, Q13. `false`: remote content is never loaded and the proxy is off. |
| `Outbound:AllowedCalendarNetworks` | list of network | empty | **Today.** Networks that are not public but may hold calendars people add (09, 12.1), for example `10.1.2.0/24` of a company's Nextcloud. It also opens cowlook's own servers to that, if they are in such a network. In Development it is the machine itself. |
| `Outbound:AdditionalDeniedNetworks` | list of network | empty | Added to the built-in list of non-public ranges and to the hosts of the configured back end (10, 7.3), for example the operator's own public address range. |

- Constants: the budgets of 10, 3.5, among them `Rendering:MaxHtmlSize` 2 MiB, `Rendering:Timeout` 10 s and `Rendering:MaxMimeDepth` 32; 200 remote references per message; the limits of 10, 7.3.
- Development only (`CFG330` elsewhere): `Security:AllowInsecureCookies`; `Security:Csp:ReportOnly`.

### 4.14 `RateLimits`, `Send`, `Calendar`, `Contacts`

No key in R1. Rate limits are in 05, 3.12. Constants:

| Name | Value |
|---|---|
| `Send:MaxUndoInterval` | 30 s, the largest choice of the user (07) |
| retries of a send; give up | after 30 s, 2, 10, 30 min, then hourly; 24 h (D-105) |
| `Send:QueueLimitPerAccount`, attachments per draft, size of a body | 100; 100; 2 MiB (**today** no limit; 200; 2 MiB) |
| copy of a draft in the mailbox | after 2 min of quiet, at most every 10 min (**today** after 30 s of quiet, and when the form is closed) |
| `Calendar:OccurrenceWindow:MonthsBack`, `Calendar:OccurrenceWindow:MonthsAhead` | 12, 24 (09) |
| `Calendar:Expansion:*` | 2,000 occurrences per series, 1,000 steps without a match, 250 ms |
| largest stored calendar object; calendar part of a mail | 2 MiB; 256 KiB |
| `Contacts:MaxVCardSize`; sent messages scanned for suggestions | 1 MiB; 2,000 |

Later: `Calendar:Subscriptions:*` (enabled, 20 per person, refresh 3 h, 10 MiB), `Calendar:MaxImportSize` (10 MiB), `Send:SendLater:MaxDelay` (365 d; **today** a constant with this value, because sending later is built, 07, 8.4).

### 4.15 `Ui`, `Features`, `Updates`

| Key | Type | Default | Rule and meaning |
|---|---|---|---|
| `Ui:ProductName` | text | `cowlook` | Header, window title, start page. The About dialog always names cowlook. |
| `Ui:HelpUrl` | URL | none | The operator's own help. A link inside the guide of cowlook, missing without this. |
| `Ui:SupportUrl` | `https` or `mailto` address | none | Where the organisation helps its people. **Today** a link "Help from your organisation" on the sign-in and signed-out pages and inside the guide. |
| `Ui:BrandColor` | `#rrggbb` | none | **Today** the colour of the organisation: the header has it unchanged, and all other shades are made of it (`../specs/ui-01-design-system.md`, 3.4). It is the accent "Organisation", which is the default for everybody who has not chosen another one, and the colour of the sign-in page. |
| `Ui:BrandingDirectory` | directory | `config/branding` below the root directory if it exists | **Today** it holds `logo.svg` or `logo.png`, and if wanted `logo-dark.svg` or `logo-dark.png` for a dark ground, each at most 256 KiB (`CFG423`). The logo stands in the header and on the pages without a session in place of cowlook's own. The icon of the browser tab and of the installed application stays. |
| `Ui:DefaultCulture` | `en` or `de` | `en` | Used when the browser asks for no shipped language (D-41, Q7). |
| `Ui:MeetingUrl` | URL with `{id}` | none | Where people meet online, for example `https://meet.example.org/{id}`. cowlook puts a name nobody can guess in place of `{id}` and asks that server nothing. People can choose another one for themselves. |
| `Features:Rules`, `Features:Calendar` | boolean | `true` | R1.1, R1.2. `false` removes the module for every account; the client learns it through capability flags, the API refuses its calls. |
| `Updates:Check` | boolean | `true` | Once a day the server asks the registry of its image for the tags and writes a notice to log and status if one of them is a newer version (D-117, 7.8). Nothing about the installation is sent. The set-up script asks. |
| `Updates:Image` | image without a tag | the image this build was published as | As after `image:` in the Compose file, for example `ghcr.io/owner/cowlook`; without a host it is Docker Hub. For an installation that takes its images from a registry of its own. A build that was published nowhere has no default, and then nobody is asked. The registry has to show its tags to everybody; an account cannot be configured. |
| `Notifications:Push` | boolean | `true` | Whether people may let a browser be told about new mail and reminders while no tab is open (10, 7.4). The server needs a way to `fcm.googleapis.com`, `*.push.services.mozilla.com`, `*.push.apple.com` and `*.notify.windows.com` on port 443 for that. Nobody is told without having asked. |
| `Publishing:Calendars` | boolean | `false` | Whether people may publish their own calendars at a secret address that works without signing in (09, 12.3). Off until the operator wants it, because strangers can read what is there. mailcow's SOGo allows the same as delivered. |
| `Publishing:Keys` | boolean | `false` | Whether people may let everybody find their OpenPGP key by their address, in a Web Key Directory (10, 7.5). It needs a name `openpgpkey.<domain>` for each mail domain, or a rule on the web server of the domain, that leads to cowlook. |

- Constants: all other features on, among them `Features:DesktopNotifications` and `Features:ClientErrorReports`.
- **Today** colour and logo are files of the server at `/branding/colours.css`, `/branding/logo` and `/branding/logo-dark`, so the content policy of the pages is the same with and without them. They are read at the start, need no session, and carry a version in their address. A logo is only ever shown as a picture; its answer has `nosniff` and a policy under which an SVG runs no script.
- Later: `Ui:Cultures`, icons in `Ui:BrandingDirectory` (`../specs/ui-01-design-system.md`, 13.1), `Ui:UserDefaults` (partial settings document of `../specs/ui-04-settings-rules-and-view.md`, section 5), `Features:UserCachePurge`, `Features:RawRuleEditor`, `Features:RunRuleNow`.

### 4.16 `Logging`, `Audit`, `Diagnostics`

| Key | Type | Default | Rule and meaning |
|---|---|---|---|
| `Logging:LogLevel:{category}` (top level, not under `Cowlook`) | level | `Default`: `Information`; `Microsoft.AspNetCore`: `Warning` | The only setting applied without a restart (6.5). |
| `Diagnostics:ProtocolTrace:Accounts` | list of address | empty | 1 to 5 mailboxes whose protocol commands are written to `data/traces`, credentials removed, no message content (D-53). Ends by itself 24 h after the start. |

- Constants: JSON logs, `Text` in Development; status line every 5 min; every audit record is also written to the log (`Audit:MirrorToLog`).
- Later: `Telemetry:Otlp:*`, `Telemetry:Metrics:*`, `Telemetry:Traces:*` (7.5), `Logging:MaskAddresses`, `Audit:AllSends`.

### 4.17 Options in code

Options are immutable records in `Cowlook.Core` (namespace `Cowlook.Core.Configuration`); the type-specific part of a back end is bound and validated by its provider project; loading, validation and `check-config` live in `Cowlook.Server` (D-54). An option for a secret holds key path and file path, never the value; the values live in one secret store. Constants are fields of the same records, so that turning one into a key later changes only the binding.

### 4.18 Never configurable

| Not configurable | Reason |
|---|---|
| Sieve script name; cookie name and attributes; request filter; absence of CORS; User-Agent strings; Graph API version | Fixed by D-22, D-29, D-47, D-49; a second value would break recognition or a protection. |
| Content of the content security policy; sanitiser allow-lists; previewable types; rendering budgets | Part of the tested pipeline version (D-45). The kill switches of 4.13 are the operator's lever. |
| Certificate verification towards mailcow | D-64. A private authority has `Tls:TrustAnchorFile`. |
| Automatic retry of a send with unknown outcome; automatic take-over of a foreign Sieve script | Excluded by D-18 and D-72. |
| Checks and limits of the broker; breaker thresholds | Safety mechanisms (03, 8). An operator cannot judge a better value from outside. |

## 5. Example files

With the secret files in place each file passes `check-config` on a build of the stated release. Host names, ids and addresses are examples.

### 5.1 mailcow, side-by-side (R1)

This is the complete file that `setup.sh` writes; everything else is a default.

```jsonc
// /opt/cowlook/config/cowlook.json : read by server and broker, contains no secret
{
  "Cowlook": {
    "Hosting": {
      "PublicUrl": "https://webmail.example.org/",
      // The peer cowlook sees: the gateway of its own network "front" (02, 3.4 and 3.5).
      "TrustedProxies": [ "172.30.0.1" ]
    },
    "BackEnds": {
      "mailcow": {                               // permanent: part of the redirect address
        "Type": "mailcow",
        "DisplayName": "Example Mail",
        "Hostname": "mail.example.org",
        "OAuth2": { "ClientId": "3f9a1c0b7d2e" }
      }
    }
  }
}
```

It expects these secret files, each at `/opt/cowlook/secrets/` inside its container: for the server `db.password` and `broker.token`; for the broker `mailcow-oauth.secret`, `mailcow-api.key` and `broker.token`. How each is created: 02, 3.2. The other half of the installation is done once in mailcow's administration: 02, 3.3.

### 5.2 mailcow, in-stack

Appendix A.

### 5.3 One generic IMAP and CalDAV server (R2)

```jsonc
{
  "Cowlook": {
    "Hosting": { "PublicUrl": "https://webmail.partner.example/", "TrustedProxies": [ "172.30.0.1" ] },
    "SignIn": { "PassThroughForm": { "Enabled": true, "DefaultBackEnd": "partner" } },
    "BackEnds": {
      "partner": {
        "Type": "imap",
        "DisplayName": "Partner Mail",
        "Domains": [ "partner.example" ],
        "Imap":  { "Host": "imap.partner.example" },                  // 993, implicit TLS
        "Smtp":  { "Host": "smtp.partner.example", "Port": 465, "Security": "Tls" },
        "Sieve": { "Host": "imap.partner.example" },                  // without it: no rules
        "Dav": {                                                      // without it: no calendar
          "Access": "Basic",
          "CalDavUrl": "https://dav.partner.example/",
          "CardDavUrl": "https://dav.partner.example/"
        },
        "SenderGrants": {
          "Patterns": {
            // office@ may send as any address of the domain; the probe verifies it.
            "team": { "Pattern": "*@partner.example", "Principals": [ "office@partner.example" ] }
          }
        }
      }
    }
  }
}
```

### 5.4 A Microsoft 365 tenant (R3)

The block `contoso` of 5.5 alone, with `"SignIn": { "OpenIdConnect": { "Enabled": true, "BackEnds": [ "contoso" ] } }`. `check-config` prints the redirect address to register in the tenant. Tenant administrator consent is the normal case (D-29).

### 5.5 Combined: mailcow, a partner IMAP server and a Microsoft tenant (R3)

Users sign in through mailcow and link further accounts themselves (D-12). `Hosting` and the block `mailcow` are those of 5.1; added under `BackEnds`. **Today** only the block `partner` works, without `Domains`, `Dav` and `Credentials` (4.5a):

```jsonc
"partner": {
  "Type": "imap",
  "DisplayName": "Partner Mail",
  "Domains": [ "partner.example" ],
  "Linkable": true,
  "Imap": { "Host": "imap.partner.example" },
  "Smtp": { "Host": "smtp.partner.example" },                   // 587, STARTTLS
  "Dav": { "Access": "Basic", "CalDavUrl": "auto", "CardDavUrl": "auto" },
  // Linked passwords are stored encrypted, so that the link survives the session.
  "Credentials": { "WorkWhileSignedOut": true }
},
"contoso": {
  "Type": "graph",
  "DisplayName": "Contoso 365",
  "Domains": [ "contoso.example" ],
  "Linkable": true,
  "Graph": {
    "Tenant": "8d0f6c1e-1111-4222-8333-444455556666",
    "ClientId": "3f2504e0-4f89-41d3-9a0c-0305e82c3301",
    "ClientSecretFile": "/opt/cowlook/secrets/graph-client.secret"
  }
}
```

## 6. Start-up validation

### 6.1 What is checked

Validation runs in five phases. Phases 1 to 4 need nothing but the files; a single error in them stops the start. If the installation file itself cannot be used, that is the only finding, because all others would follow from it. All findings are collected before anything is printed. Server and broker both validate the whole file and check the files they need themselves.

| Phase | Checks | Codes |
|---|---|---|
| 1 Load | Installation file present and readable; JSON syntax with line and column; duplicate keys; lists merged from several sources; deprecated keys. | `CFG1xx` |
| 2 Bind | Unknown keys under `Cowlook`, in files and in environment variables, with the nearest known key as a hint; constants of 4 written as keys; types and formats (3.5); required keys; ranges. | `CFG2xx` |
| 3 Semantics | One enabled back end; ids; types and keys of a later release; public URL `https`; development-only switches; relations between limits. | `CFG3xx` |
| 4 Secrets and files | Secret files of this process; literal secrets; **a secret of the broker visible to the server**; directories writable by the process user; key-ring certificate, if named, with private key and expiry date; free space below the floor; missing trusted proxy. | `CFG4xx` |
| 5 Probes | Server: database reachable, version and schema; broker answers with the shared token; name resolution, connection, TLS handshake and name check for 993, 465, 4190 and the DAV address; advertised capabilities. Broker: the probes below. | `PRB5xx` |

Probes of the broker (all unverified; G2, G3):

| Probe | How | Tells |
|---|---|---|
| API key | reads mailcow's password policy | whether key and address are accepted. mailcow's refusal names the address it saw (R17 2.3); the finding repeats it, ready to be copied into the allow-list. |
| OAuth2 client | redeems a deliberately invalid code | whether id and secret are accepted ("invalid client") or only the code is refused. The redirect address cannot be probed; it is printed. |

The whole chain with an app password is tested by the first sign-in: `diagnose <address>` then shows every protocol. The broker creates an app password only for a mailbox whose owner has just signed in (D-102), so there is no self-test mailbox.

At a normal start the probes run in the background after the listeners are up, and their failures are warnings, with two exceptions that are fatal: the database (7.2) and a schema newer than the build. A mailcow that is down or being updated must not keep cowlook from starting.

### 6.2 Diagnostics

One line per finding: severity (`E` error, `W` warning), code, key path, message, and the source that supplied the value (file and, where the loader can determine it, line; or the environment variable). Secret values are never printed.

```
cowlook 1.0.0 (build 2f9c1a7, release R1.0), environment Production, process server
Sources: /app/appsettings.json < /opt/cowlook/config/cowlook.json < 0 environment variables
E CFG201 Cowlook:Hosting:PublicUri           unknown key; did you mean "PublicUrl"?           [cowlook.json:4]
E CFG302 Cowlook:BackEnds:partner:Type       back-end type "imap" needs release R2            [cowlook.json:41]
E CFG412 Cowlook:BackEnds:mailcow:MailcowApi:KeyFile  belongs into the broker's directory only
W CFG433 Cowlook:Hosting:TrustedProxies      empty; client addresses will be the proxy's     [appsettings.json]
Result: 3 errors, 1 warning. cowlook does not start (exit code 78).
```

A valid configuration ends with the installation summary, the first thing to read when something behaves unexpectedly:

```
Public URL https://webmail.example.org/. Trusted proxies: 172.30.0.1
Session: idle 7.00:00:00, absolute 30.00:00:00. Broker http://cowlook-broker:8081 (token ok)
Back end mailcow [mailcow] https://mail.example.org/
  imap mail.example.org:993, at most 400 connections | smtp mail.example.org:465 | sieve not used in R1.0
Free space: 74 GiB, floor 10 GiB. Version check: daily at ghcr.io/owner/cowlook
Egress: mail.example.org:443,465,993,4190 cowlook-db:5432 cowlook-broker:8081; Internet 80,443
Insecure settings: none
Configuration fingerprint: sha256:5d1c…  (non-secret effective values)
```

The broker prints its own: redirect address to register, label of the app passwords, number of current grants, egress `mail.example.org:443`.

| Code | Sev. | Meaning |
|---|---|---|
| `CFG100` to `CFG103` | E | Installation file missing; unreadable; JSON syntax error; duplicate key. |
| `CFG130`, `CFG131`, `CFG140` | W | List merged from several sources; deprecated key with its replacement; framework section outside the contract. |
| `CFG201` to `CFG204` | E | Unknown key; wrong type or format; required key missing; value out of range. |
| `CFG300` to `CFG302` | E | No enabled back end, or more than the release supports; invalid id; type, key or value of a later release. |
| `CFG305` | W | The database holds accounts of a back end that the file no longer declares. |
| `CFG321`, `CFG330`, `CFG340` | E | Public URL is not `https`; development-only switch outside Development; inconsistent limits. |
| `CFG400`, `CFG401`, `CFG410`, `CFG411`, `CFG412` | E | Secret file missing, unreadable, empty or too large; secret too short; literal secret in a JSON file; literal secret in the environment; secret of the broker readable by the server. |
| `CFG420`, `CFG421` | E | Directory not writable by the process user (the message names the user id); named certificate cannot be loaded or has no private key. |
| `CFG423` | E | The directory `Ui:BrandingDirectory` is not there or has no logo; a logo is too large, unreadable or no picture of its type. |
| `CFG424` | W | There is a directory `config/branding` without a logo, and the configuration does not name it. |
| `CFG422`, `CFG433`, `CFG435` | W | Certificate expires within 30 days; no trusted proxy; free space below the floor. |
| `PRB500` to `PRB502` | E | Database unreachable; version unsupported or schema newer than the build; another server uses the database. |
| `PRB510` to `PRB513` | W | Name does not resolve; connection refused or timed out; TLS handshake or name check failed (the message lists the names the certificate carries); expected capability missing. |
| `PRB519` | W | Broker unreachable or token refused. |
| `PRB520`, `PRB521` | W | API key or address refused by mailcow; OAuth2 client refused. |

Codes are never reused; those of later releases are assigned when they are built.

### 6.3 Check-only mode

`check-config` runs the validation without starting anything. It leaves nothing behind and runs no migration. To see whether the key ring can be written it creates a file there that vanishes at once, so it needs the volumes of the process it checks.

| Option | Effect |
|---|---|
| none | Phases 1 to 4 for the server. |
| `--broker` | The same for the broker; to be run in the broker's service. |
| `--probe` | Adds phase 5 in the foreground, with failures reported as findings. |
| `--print` | Prints the effective configuration: every key with its value and source; secrets as `***` with file path, readability and length. |
| `--strict` | Warnings count as errors. |

`setup.sh --check` runs both with `--probe` (02, 3.6). It ends the set-up and precedes every upgrade (7.8).

### 6.4 Exit codes

| Code | Meaning |
|---|---|
| 0 | Success; for `serve`, a clean stop. |
| 1 | `healthcheck`: not ready; `status`: degraded. |
| 64 | Unknown verb or option. |
| 67 | A verb names somebody cowlook does not know. |
| 69 | A dependency was unavailable: database at start, the running server for a verb that needs it, or a failed probe under `check-config --probe`. |
| 70 | Internal error. |
| 78 | Configuration invalid. |

Docker restarts a container when its process exits, not when it is unhealthy (R01 3.3). With an invalid configuration the container restarts with increasing delay and prints the same findings each time; the proxy answers 502 meanwhile. mailcow is not affected.

### 6.5 What needs a restart

| Change | Takes effect |
|---|---|
| Any key under `Cowlook`, including back ends (D-40); environment variables | at the next start of the container |
| `Logging:LogLevel:*` in the installation file | within about ten seconds, in server and broker; `LogLevelWatcher` looks at the time of the file, because change notifications are unreliable on mounted directories (R14 2.8). A file that cannot be read changes nothing and is reported in the log |
| API key, OAuth2 client secret | when the file changes (3.4, item 5) |
| Database password, broker token, key-ring certificate | at the next start; the token of both processes |
| Image tag | when the container is recreated; migrations run at start (7.8) |

## 7. Operations (R1.0)

### 7.1 Container image facts

| Fact | Value |
|---|---|
| Build | SDK container publishing (D-42) on `mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled-extra`: no shell, no package manager; ICU and time-zone data included (R14 F14). |
| Architectures | `linux/amd64` and `linux/arm64` in one image index. |
| Name and tags | Repository path without `mailcow/` (D-04). One immutable tag per version (`1.0.3`) and a moving tag per minor version (`1.0`), which the documented Compose file uses (D-117); never `latest`. A pre-release (`1.0.3-rc.1`) has only its own tag: an installation of it follows that one, and its version check names the release as soon as there is one. **The tag has to be the version of the build**, because the version check compares the two: `dotnet publish src/Cowlook.Server -c Release -t:PublishContainer -p:Version=1.0.3 -p:ContainerRegistry=ghcr.io -p:ContainerRepository=owner/cowlook` with `ContainerImageTags` set to `1.0.3;1.0`. Registry and repository become part of the program (`Updates:Image`). **Today** `scripts/release.sh 1.0.3 ghcr.io/owner/cowlook --push` does all of it: it builds both platforms, tries them, installs the result as an operator does, rehearses a restore (`scripts/install-test.sh`), refuses a version that is published, and pushes exactly what was tried. Without `--push` nothing leaves the machine. On GitHub a tag `v1.0.3` runs it and publishes `ghcr.io/<owner>/<repository>`, with the files for operators on the page of the release. |
| User | UID and GID 1654, not root (R14 F14). |
| Entry point | The server executable; the first argument is a verb (7.2). Server and broker are the same image. |
| Ports | Server: 8080 application, plain HTTP, published at most on a host-internal address for the reverse proxy (D-04). Broker: 8081, on the network both share. No port for management (7.2). |
| Environment | `COWLOOK_CONFIG_FILE`; `Cowlook__…` and `Logging__…` (3.3); `ASPNETCORE_ENVIRONMENT` (`Production` when unset). Logs and stored times are UTC. |
| Not in the image | Development settings, the debugging proxy that a default publish contains (R14 2.10), Node.js, any credential. |

What the image expects from the Compose file is printed and explained in 02, section 3.2: read-only root file system with a tmpfs, own directories with the right owner, two separate secret directories, a stop grace period longer than 20 seconds, log rotation, limits for memory and processes, and PostgreSQL 18 with one login role that owns its database and is no superuser (D-115). The migration creates the extension `btree_gin` itself; that needs no superuser right.

### 7.2 Verbs and life cycle

Processes: `serve` (default) runs the server, `broker` the broker. The other verbs are called in the running container, `docker compose exec <service> /app/Cowlook.Server <verb>`, and talk to the process over a socket in the file system. It lies in the directory for temporary files as `cowlook-<hash of the root directory>.sock` and opens only for the user of the server, so nothing outside of the machine and no page in a browser can reach it. The broker has a socket of its own for `app-password sweep`, which the server cannot reach; only its health check is asked at the port (`healthcheck --broker`).

| Verb | Service | Purpose |
|---|---|---|
| `setup` | a container of its own | **Today.** Makes keys and files of an installation, asks, and ends when every connection works (02, 3.9). Exit code 0, 69 if somebody stopped before that, 64 if it was started without a directory |
| `check-config` | both | 6.3 |
| `status` | server | What the public status hides: broker, mailcow, free space, connections, waiting sends, back-fill, age of the last dump, newer version |
| `diagnose <address>` | server | One mailbox: grant, sessions, account state, last error per protocol, outbox, capabilities; no mail content. The first thing to ask for when somebody reports a problem. |
| `session end <address>` or `--all` | server | Ends sessions, releases the grants at once and moves waiting messages to Drafts (D-122) |
| `account list` | server | Everybody cowlook knows, with sessions, access and size |
| `account purge <address>` or `--all` | server | Removes everything cached for a mailbox (D-50); `--with-user-data` also the person with all durable data. The two options together do not exist: whoever wants that makes a new database |
| `audit export --since <time>` | server | Audit records as JSON lines (7.6) |
| `migrate` | server | Applies pending database migrations and exits. `--status` prints both schema versions |
| `restore-finalize` | server | Makes a restored database safe to run (7.7). Refuses while a server holds the single-instance lock |
| `app-password sweep` | broker | Deletes app passwords with cowlook's own label that no grant names, for the mailboxes the broker knows; `--all` goes through every mailbox of the mail server and removes the ones in use as well, for example before cowlook is removed or after the broker's volume was lost. What people have switched off stays in both cases, and its number is printed. If mailcow does not answer three times in a row the command ends with 69 and can be repeated |
| `healthcheck` | both | Asks the own readiness probe; exit code 0 or 1 |
| `version` | both | Version, build id and release |

`check-config`, `migrate` and `restore-finalize` run in a container of their own (`docker compose run --rm`), because they need no running process or forbid one.

Start sequence of `serve`:

1. Load the sources and run validation phases 1 to 4. On any error print all findings and exit with 78.
2. Print the summary; log `ConfigurationLoaded` with the fingerprint and one `InsecureSwitchActive` per active switch.
3. Open the key ring; an empty directory gets its first key. Failure: exit 78.
4. Connect to the database, retrying for one minute. Failure: exit 69.
5. Take the single-instance lock (A9.7). A second server on the same database exits with 69.
6. Compare schema versions. Database newer than the build: exit 69, nothing is changed. Older: migrate.
7. Open the management listener: liveness answers, readiness is negative.
8. Reconcile sends that were in flight at the last stop (07). Nothing is sent again.
9. Synchronise the grants with the broker (03, 4.6). If the broker does not answer, continue without: only sign-in is closed.
10. Open the application listener; readiness turns positive.
11. Start the background services (D-38): account supervisor, session sweeper, retention, free-space guard, phase-5 probes, status line, version check.

The broker validates, reads its list, finishes what was interrupted (03, 8.2) and opens its listener. A first start on empty volumes needs no manual step.

Stop on SIGTERM: readiness turns negative and state-changing requests are answered with 503 and a retry time; event streams are closed; commands in flight finish (they are never cancelled, D-15), IMAP sessions log out; the process exits with 0, at the latest after 20 seconds. A hard kill is safe: all state is in the database and the next start reconciles it (R10 2.6).

The process ends by itself in two more cases: a host-level supervisor that cannot be restarted five times within five minutes, and stuck render threads (10, 3.5); exit 70. A database outage, an unreachable back end or a full disk degrade the service and never end the process.

### 7.3 Health, readiness and public status

| Probe | Positive when | Used for |
|---|---|---|
| Liveness | The process answers. No dependency is consulted. | An orchestrator's restart decision. |
| Readiness | Configuration loaded, key ring open, database reachable with the schema of the build, not shutting down. | The `healthcheck` verb. |

Readiness answers "ready", "degraded" or "not ready"; degraded still counts as positive, because the cache keeps serving. Degraded means: mailcow or the broker unreachable, the circuit breaker open (D-13), the API key or OAuth2 client refused, sender enforcement absent (07, 5.7), free space below the floor, or no dump for 36 hours. Both probes exist on the management socket only, at `/health/live` and `/health/ready`. **Today** degraded also means: a message has been due for ten minutes, the clean-up has not succeeded for three hours, or all mailboxes in use cannot connect. The server looks every minute, so the answer costs nothing. The broker answers `/health` at its port.

For monitoring from outside, the public address answers `/status` with `ok` or `degraded` and nothing else. The reason is in the log and in the verb `status`.

### 7.4 Logs

1. **Destination.** Standard output only, one JSON object per line. The container runtime stores and rotates.
2. **Fields.** `Timestamp` (UTC, ISO 8601 with milliseconds), `Level`, `Category`, `EventId`, `EventName`, `Message`, `Properties`, `TraceId`, `SpanId`, `Exception`. cowlook registers its own console formatter for this layout; `Text` format is for development.
3. **Standard properties**, where they apply: `BackEnd` (id), `Account` and `Principal` (public ids), `Mailbox` (address), `Protocol`, `Connection`, `Operation`, `Session` (the first eight hexadecimal digits of a hash of the session id), `ClientAddress`.
4. **Never logged** (D-53): passwords, tokens, cookies, authorisation headers, the API key, bodies of API calls (mailcow's list of app passwords contains hashes), subjects, message bodies, attachment names, recipient lists, remote-content addresses with their query strings.
5. **Levels.** `Error`: an operator must act. `Warning`: degraded or healed by itself. `Information`: life cycle and the status line. Request logging of the framework is off at the default levels.
6. **Status line.** Every 5 minutes the event `StatusSummary` reports active accounts, IMAP connections against the cap, DAV requests in flight and their 95th-percentile latency (R1.2), grants, waiting sends, event streams, sizes of cache and database, free space and backup age. A newer version has a line of its own once a day (7.8).
   **Today** the line has people, sessions, grants, streams, mailboxes in use and failing, connections to the mail server and their limit, waiting and undecided messages, sizes, free space and the age of the backup. Of the names in point 8 exist `ConfigurationLoaded`,
   `InsecureSwitchActive`, `SignInGateRefused`, `MailcowApiRejected`, `MailcowApiUnavailable`, `BrokerUnavailable`, `GrantEnded`, `DiskSpaceLow` and `StatusSummary`. New are `BackEndUnavailable`, `CheckFailed` and `CheckRecovered` (one for
   every check of `status`, an old backup included), `DiskSpaceCritical`, `DiskSpaceRecovered`, `CachePurged`, `OrphanedFilesRemoved`, `PrincipalRemoved`, `ClientError`, `RenderTimeout`, `SubmissionResult`, `FilterAddressesUnknown`,
   `FilterRenewed`, `FilterNotRenewed` and `FilterNotRead`. At the levels as shipped no address of a page is logged; at `Information` for the framework it is, with names of uploads.
7. **Client errors** reported by browsers appear under the category `Cowlook.Client`, rate-limited (05, 3.12).
8. **Stable event names** used in 7.11: `ConfigurationLoaded`, `ConfigurationFinding`, `InsecureSwitchActive`, `BackEndProbeFailed`, `OAuthSignInFailed`, `OAuthClientRejected`, `SignInGateRefused`, `SignInThrottled`, `MailcowApiRejected`, `MailcowApiUnavailable`, `BrokerUnavailable`, `GrantEnded`, `AppPasswordFailed`, `AppPasswordDeleteFailed`, `BackEndUnreachable`, `ImapCapReached`, `ImapLoginFailureBurst`, `DavSlow`, `DavGateSaturated`, `SenderEnforcementAbsent`, `SendOutcomeUnknown`, `DatabaseUnavailable`, `BlobCacheWriteFailed`, `BackupStale`, `DiskSpaceLow`, `NewVersionAvailable`, `StatusSummary`.

### 7.5 Metrics and traces (after R1)

R1 exports neither metrics nor traces (D-114); the status line, `/status` and the verb `status` carry the same numbers. When an installation needs a dashboard, OTLP export follows under `Telemetry:Otlp:*`, with instruments of the meter `Cowlook` named after the values of the status line. No label will carry an account, a principal or an address.

### 7.6 Audit log

| Aspect | Definition |
|---|---|
| Events (D-10, D-53) | Sign-ins and session ends; app passwords created, released or ended; sends from an address other than the mailbox's own, and blocked sends; rule or forwarding changes that redirect mail (R1.1). Names and fields: 03, 12; 07, 12.1; 10, 11.2. |
| Operator events | Server start with fingerprint and active insecure switches; `restore-finalize`; the `session` and `account` verbs; protocol trace switched on. |
| Broker | Every call to mailcow that changes something or fails goes to the broker's own log, which the server cannot alter. |
| Storage | Append-only, durable (06). Rows are removed only by the retention job after `Retention:AuditLogAge`. |
| Reading | There is no administration interface. `audit export` writes JSON lines; every record is also a log event of category `Cowlook.Audit`. The table is authoritative. |

### 7.7 Backup and restore

**Today** the two scripts are `deploy/backup/cowlook-backup` and `cowlook-restore`; they run where the PostgreSQL tools are and take their settings from `COWLOOK_ROOT_DIRECTORY`, `COWLOOK_BACKUP_DIRECTORY` (`backup/` below the root),
`COWLOOK_BACKUP_KEEP` (14) and the usual `PG*` variables. `--daily` repeats the backup once a day, `--with-installation` also saves configuration, secrets and keys; such a set is as sensitive as the server. The order of a restore is in the head of
`cowlook-restore`: installation if needed, `migrate`, the set, `restore-finalize`. A test saves a running installation, restores it and signs in again (`BackupTests`). In the Compose project the service `cowlook-backup` runs `--daily`, which goes on after a restart where it was, and `--check` is its health check; `docker compose exec cowlook-backup bash bin/cowlook-backup` makes a set at once, and
`docker compose run --rm cowlook-restore backup/<set>` puts one back. An old set shows as `CheckFailed`,
not as `BackupStale`. A calendar's colours, reminders, "My Day", categories and snoozed messages are in the set too.

| Item | Lives in | Saved by | Lost without it |
|---|---|---|---|
| Durable class (D-08, D-62; complete list in 06, 2.2): settings, identities, signatures, drafts, waiting sends, previous rule script, audit log | PostgreSQL, schemas `core` and `audit` | the backup set | user settings and waiting sends |
| Uploads and spool | `data/files`, `data/spool` | the backup set | messages that were waiting to be sent |
| `config`, `secrets`, `.env`, `compose.yaml` | host | the operator's host backup, kept apart from the backup sets | the installation description; key and client can be issued again at mailcow |
| Sessions, app passwords, key ring, list of grants, cache | PostgreSQL, `keys`, `broker`, `data/cache` | **not saved** | nothing; users sign in again and mail is synchronised again |

The key ring is left out on purpose: in R1 nothing in a backup set is encrypted with it. From R2 on, with stored passwords of linked accounts, it belongs into the set, and the certificate of 7.9 becomes worthwhile.

**Mechanism.** The image has no shell and no PostgreSQL tools, so the dump runs in the service `cowlook-backup` with the PostgreSQL image. It runs `bin/cowlook-backup --daily`. It

1. stops with an error if less than 5 GiB would remain free, half the default of `Storage:MinFreeSpace`;
2. reads the schema version and dumps the schemas `core` and `audit` with `pg_dump` in custom format, data only, in one snapshot, while the server keeps running;
3. archives the spool directory, which is mounted read-only;
4. writes `manifest.json`: time, schema version, PostgreSQL version, sizes and SHA-256 of the files;
5. moves the set to `backup/<UTC timestamp>/` in one step and deletes sets beyond the newest 14.

The server sees the sets read-only and logs `BackupStale` when the newest is older than 36 hours. mailcow's own backup does not cover cowlook (R01 F12). A backup set deserves the same protection as the mail store.

**Restore:**

1. Stop server and broker. Put back `config` and `secrets` if they were lost.
2. Remove the database volume and start the database; the init script creates role and empty database (02, 3.2).
3. Run `migrate` with the image version that matches the schema version in `manifest.json`.
4. Run `docker compose run --rm cowlook-restore backup/<set>`. It verifies the checksums and that the schema versions agree, and loads the dump in one transaction. The files of the set go into `data/files` and `data/spool`, owner 1654.
5. Run `restore-finalize`. It puts every send that was waiting or in flight on hold until the user decides (nothing is sent on a guess, D-18; a send whose spool file is missing becomes "unknown", because it probably left) and writes an audit record.
6. Start both. The server holds no grant any more, so the broker removes the old app passwords within ten minutes. If the broker's volume was lost as well: `app-password sweep --all`. Caches fill at the next sign-in. Upgrade afterwards if a newer version is wanted.

A restore loses what changed after the dump. Mail, calendars, contacts and Sieve scripts live on the mail server and are not affected. The rehearsal is part of WP-216, before the first pilot user. **Moving cowlook to another host** is a restore; afterwards the new address goes on the API key's allow-list and, if it is public, on mailcow's ban allow-list.

### 7.8 Upgrades and database migration

**Learning of a new version (D-117).** Five minutes after the start and then once a day the server asks the registry for the tags of its image (`Updates:*`, 4.15). Tags of three numbers are versions (`1.0.3`); everything else, such as `1.0`, `latest`, `1.1.0-rc.1` or the name of a commit, is ignored. The notice tells two cases apart: a correction of the running minor version, which `docker compose pull` and `docker compose up -d` bring because the documented Compose file names the minor version (`1.0`), and a later version, for which somebody changes the tag deliberately. It is written to the log once a day (`NewVersionAvailable`, a warning) and shown by the verb `status` in the state `notice`, which is not "degraded". Users see nothing, and cowlook never updates itself. If the registry does not answer, the server tries again every hour; the log says it once, and `status` shows why. An image that is not public counts as unknown.

Compatibility rules:

1. **Configuration.** A key that is renamed or removed stays accepted with warning `CFG131` for at least one minor release before it becomes unknown. Release notes list every change of a key, a default or a validation rule.
2. **Database.** Migrations only go forward and run in the start sequence under the single-instance lock. A migration may drop and rebuild rebuildable tables; durable tables change in compatible steps. A build never starts on a schema newer than itself.
3. **Client.** Every API response carries the server's build id, so a browser tab loaded before the upgrade offers to reload (05, 3.3).
4. **Server and broker** always run the same version; the Compose file names one tag for both.

Procedure:

1. Read the release notes when the minor version changes.
2. Run a backup now (7.7).
3. `docker compose pull`, then `setup.sh --check`, or the verb `setup` of the new image (02, 3.9); resolve its findings.
4. `docker compose up -d`. Migration progress is logged and readiness turns positive at the end; the proxy answers 502 meanwhile.
5. Verify: the summary, `status`, one sign-in.

Roll-back within a minor version: name the previous full version in the Compose file. If the schema changed: stop, restore the set of step 2 with the previous image (7.7). What users did since then is lost.

**mailcow updates.** mailcow's `update.sh` does not touch cowlook (G1). While mailcow restarts, cowlook serves the cache, reports "degraded" and reconnects with back-off; new sign-ins fail with "temporarily unavailable"; messages the user has sent wait up to 24 hours. What cowlook relies on (02, section 2) can still change with a monthly release, so run `setup.sh --check` after each mailcow update.

### 7.9 The data-protection key ring

| Topic | Rule |
|---|---|
| What it protects in R1 | Session cookies, app passwords in the database, addresses of proxied images. One purpose string per use (03, 8.8). |
| Where | `keys/`, its own directory; application name fixed to `cowlook` (D-48). Not in the backup set (7.7). |
| Key rotation | The framework creates a new key every 90 days and keeps the old ones for decryption (R15 F11). Key files are never deleted. |
| Loss | Everybody signs in again and gets a new app password; the broker removes the old ones (03, 8.2). Nothing else is lost in R1. |
| Certificate (optional, D-115) | Encrypts the key files, so that a copy of `keys/` and the database is useless without `secrets/`. Worthwhile where these end up on different media, and from R2 on. Whether an expired certificate still opens existing keys is unverified; the one below is valid for ten years. |

Creating the certificate [tested with OpenSSL]:

```sh
cd /opt/cowlook/secrets/server
( umask 077
  openssl rand -hex 32 > keyring.password
  openssl req -x509 -newkey rsa:3072 -nodes -days 3650 -subj "/CN=cowlook key ring" -keyout k.pem -out c.pem
  openssl pkcs12 -export -inkey k.pem -in c.pem -out keyring.pfx -passout file:keyring.password
  rm k.pem c.pem )
chown root:1654 keyring.pfx keyring.password; chmod 0640 keyring.pfx keyring.password
```

Then add `"DataProtection": { "CertificateFile": "/opt/cowlook/secrets/keyring.pfx", "CertificatePasswordFile": "/opt/cowlook/secrets/keyring.password" }` to `cowlook.json` and restart. Existing key files stay readable; new ones are encrypted.

### 7.10 Sizing and the free-space guard

**Free-space guard (D-116).** cowlook often shares its disk with mailcow, and a full disk stops Postfix, Dovecot and the databases. Every minute, and before every large write, the server reads the free space of `data/` and of the container's root file system, which shows Docker's data directory and with it the disk of the database volume (02, 3.2).

| Free space | Effect |
|---|---|
| below `Storage:MinFreeSpace` (10 GiB) | No back-filling and no caching of bodies; they are passed through from the mail server. Least recently used cache entries are deleted. `DiskSpaceLow`, status `degraded`. |
| below half of it | Uploads are refused with a message; the daily dump is skipped. Mail without attachments can still be sent. |
| above the floor plus 10 % | Everything resumes by itself. |

A database server on another host is not watched.

All numbers below are estimates from the research; WP-009 measures one mailbox of 50,000 messages before R1.0, G8 many accounts. Let A be the number of accounts active at the same time: accounts with an open browser tab and those within the linger of ten minutes.

| Resource | Estimate | Limit and lever |
|---|---|---|
| Disk, database | About 3.15 kB per cached message with indexes, measured with synthetic messages on PostgreSQL (06, section 12): 160 MB per mailbox of 50,000 messages, 16 GB for 100 such mailboxes. mailcow's mailbox list shows the message counts to multiply. | `Retention:AccountPurgeAfter`; the guard |
| Disk, other | Cache up to `Storage:Blobs:QuotaTotal` (20 GiB); spool; 14 small backup sets; container logs up to 100 MB each | `Storage:Blobs:QuotaTotal` |
| IMAP connections at mailcow | A watch connections plus short-lived work connections; plan 1.3 × A. Each connection holds two Dovecot processes, the session and the TLS login process (R04 2.2). | Dovecot serves about 1,024 IMAP sessions for the whole server by default, shared with every phone and desktop client (R04 F1). 400 fits about 300 active users. Beyond that the mailcow administrator raises the process limit in `extra.conf` first (02, 10.4), then `Imap:MaxConnections`. |
| First sign-in of a large mailbox | Envelopes of all messages, previews of the newest page only (D-116) | 4 accounts at a time |
| Calendar requests (R1.2; **today** A ÷ 60 s, 09, 9.1) | A ÷ 90 s probes for accounts that show a calendar and A ÷ 10 min for the rest, plus one address-book probe per account every 15 minutes. Upper bound for A = 300, all showing a calendar: 3.3 per second. | SOGo has 20 workers, shared with ActiveSync (R08 F11). Each request also costs a password-hash check in PHP, 0.16 to 0.33 s by published figures (R17 2.2) and 0.17 s **for every app password of the mailbox** as measured on the test server (09, 5.5), so A = 300 keeps up to one processor core busy. Lever: `Dav:MaxConcurrentRequests`. |
| Administration API | A handful of calls per first sign-in and last sign-out, two per grant and hour | mailcow's 50 PHP workers for interface, API and DAV checks (R17 2.5) |
| Proxy | One long-lived event stream per open tab | In the same-host recipe these occupy connections of the nginx that also verifies mail logins (R17 2.5): own proxy from about 200 tabs |
| Memory | cowlook: a few hundred MiB plus 0.3 to 0.5 MiB per active account (R06 2.7, unverified); broker below 100 MiB; PostgreSQL 0.5 to 1 GiB at A = 300 | Limits of 02, 3.2: 1 GiB and 256 MiB |

### 7.11 Troubleshooting

Start with `status`, for one person `diagnose <address>`, and `setup.sh --check`. mailcow's behaviour is taken from its source (R17) and unverified until G1 to G3.

| # | Symptom | Shown by | Likely cause and action |
|---|---|---|---|
| 1 | 502 on cowlook's address. | Container restarting, exit code 78 or 69 with findings in its log; or running and healthy. | Invalid configuration or database unreachable: fix the findings. If cowlook is healthy, the proxy cannot reach it: a port published on `127.0.0.1` is not reachable from mailcow's nginx container; use the recipe of document 02. |
| 2 | mailcow shows an error instead of its confirmation page. | Nothing in cowlook, or `OAuthSignInFailed`. | The redirect address in mailcow's OAuth2 application differs from the one in the broker's summary; the comparison is exact. |
| 2a | mailcow shows "Please login as mailbox owner" and no button. | Nothing in cowlook. | The browser is signed in to mailcow as administrator. Sign out there, or use a private window (02, 4.6). |
| 3 | The user confirms at mailcow, then sees "Sign-in is not available because of a server configuration problem". | `OAuthClientRejected`, `PRB521`. | Client id or secret wrong, or the application was deleted at mailcow. Put the current secret into the broker's file; no restart needed. |
| 4 | "Sign-in took too long" or an unknown sign-in attempt, repeatedly. | `OAuthSignInFailed` with reason `state` or `code`. | mailcow's code lives 30 seconds: check the connection from cowlook to mailcow. Otherwise cookies are blocked, or cowlook was opened under a name that is neither in `PublicUrl` nor in `AdditionalUrls`. |
| 5 | Nobody can sign in; users who are signed in keep working. | `MailcowApiRejected`, `PRB520`; the message contains the address mailcow saw. | The API key was deleted, or its allow-list does not contain that address. Typical after a move, with IPv6 beside IPv4, or after a change of Docker subnets. Correct the list at mailcow, then touch the key file or restart the broker: it stops calling after a refusal, because mailcow counts each one as a failed login. |
| 6 | One user is refused although the mailcow login works. | `SignInGateRefused` with reason. | Mailbox inactive; forced password change pending (the user completes it at mailcow); not covered by `AllowedUsers`; signed in at mailcow as administrator instead of a mailbox. After enrolling a second factor mailcow loses the sign-in request: start again. |
| 7 | Somebody was signed out unexpectedly. | `GrantEnded` with reason. | The mailbox password was changed, or cowlook's app password was deleted or switched off at mailcow, or mailbox or domain were deactivated (03, 4.5). Switched off: no new sign-in until the entry is switched on or deleted. |
| 7a | An account shows "reconnecting" or "unavailable" while others work. | `diagnose` shows the last error per protocol. | mailcow accepts the app password, but the login fails: a mailbox problem at the mail server. |
| 7b | Nobody can sign in, everything else works. | `BrokerUnavailable`, `PRB519`. | The broker is down, or `broker.token` differs between the two secret directories. |
| 8 | All accounts of the back end fail at once with refused logins, then a pause. | Circuit breaker in the log; `ImapLoginFailureBurst`. | App passwords were removed in bulk at mailcow. The affected users sign in again; the breaker keeps cowlook below mailcow's ban limit (D-13). |
| 9 | Connections to every port of mailcow time out, for all users; the server is fine from elsewhere. | `BackEndUnreachable`, `PRB511` on all protocols together. | mailcow banned cowlook's public address, typically after row 5 or 8. Remove the ban, put the address on the ban allow-list (D-13). A cowlook with a private address is never banned; look at the firewall and at mailcow itself. |
| 10 | Mail works, but the rules page is unavailable. | `PRB511` for port 4190. | A firewall between the hosts blocks ManageSieve. |
| 11 | `PRB512`: certificate name or trust. | The finding lists the certificate's names. | `Hostname` is not the name in mailcow's certificate; use mailcow's host name for every protocol. Private authority or self-signed: `Tls:TrustAnchorFile`. |
| 12 | Entries named after cowlook pile up in users' app-password lists. | `AppPasswordDeleteFailed`. | API unreachable while sessions ended, or the broker's volume was lost. Run `app-password sweep --all`; also before changing `InstanceLabel`, because cowlook touches only entries with its current label. |
| 13 | After adding the optional redirect or the same-host recipe, mailcow's interface is down and new IMAP and SMTP logins fail. | mailcow's nginx is not running; cowlook logs nothing but refused connections. | Syntax error, a location mailcow already defines, or an upstream name that does not resolve. A stopped nginx also stops mailcow's password checks, except for logins still in Dovecot's five-minute cache (R01 F5, F8). Move cowlook's include away, restart nginx, validate with `nginx -t` before the next attempt (D-06). With a proxy outside mailcow this cannot happen. |
| 14 | Page loads but resources return 404, or everything returns 400. | Summary; "host" or "prefix" in the log. | `PublicUrl` and `AdditionalUrls` do not match the proxy: `Host` must be passed on unchanged and the path must be `/`. |
| 15 | Every client address in the log is the proxy's. | `CFG433`. | Set `Hosting:TrustedProxies`. |
| 16 | Attachment upload fails with 413. | Problem detail names the limit. | Proxy body limit below `Hosting:MaxUploadSize`, or the message exceeds what the mail server accepts. |
| 17 | New mail appears only after a reload. | Event streams in the status line drop to zero repeatedly. | The proxy buffers or cuts the event stream: buffering off, read time-out well above the heartbeat. |
| 18 | Connection errors for many users, phones and desktop clients too. | `ImapLoginFailureBurst`; IMAP connections near the cap in the status line. | Dovecot's server-wide process limit is exhausted. Lower `Imap:MaxConnections` or raise Dovecot's limit (7.10). If only `ImapCapReached` appears and mailcow is healthy, raise cowlook's cap. |
| 19 | Calendars load slowly; phones on ActiveSync stop synchronising. | `DavSlow`, `DavGateSaturated`. | SOGo's or mailcow's PHP workers are exhausted (7.10). Lower `Dav:MaxConcurrentRequests`. |
| 20 | Invitations arrive twice or not at all. | No error. | SOGo behaves differently from the assumption of D-27 (G4). Please report it with the output of `diagnose`; see document 09. |
| 21 | A typed From address is refused although mailcow should allow it, or everything is allowed. | Send problem with the server's text; `SenderEnforcementAbsent`. | The permission is missing at mailcow (the probe reports what Postfix answers), or the mail server checks no senders at all (07, 5.7; `Identities:WhenServerDoesNotEnforce`). |
| 22 | Users are signed out by every restart; `CFG420`, `CFG421`. | Start findings. | Key ring not persisted, wrong owner, or the named certificate cannot be loaded (02, 3.2; 7.9). |
| 23 | Readiness negative, API answers 503. | `DatabaseUnavailable`. | Database container down, wrong password file, full disk. cowlook recovers without restart. |
| 24 | Bodies load slowly, uploads are refused, status `degraded`. | `DiskSpaceLow`, `CFG435`. | Less free space than the floor (7.10). Free some, or lower `Storage:Blobs:QuotaTotal`. |
| 25 | A mailbox was taken over by somebody else. | – | Change the password at mailcow; cowlook's sessions end within the hour, `session end <address>` at once. Password in LDAP or at an identity provider: `session end` is necessary (03, 4.5). Then look at forwarding, rules and other app passwords of the mailbox. |

## 8. Development set-up

### 8.1 How the services start

The development container declares two `postStartCommand` entries; one of them runs `bash scripts/dev-services.sh start || true` in the repository at every start (A9.5, D-42). Target behaviour for the script follows. What exists and how to run it is in `../coding/03-development-environment.md`; the script writes only the password of the database.

1. Entries of that object run in parallel. The script therefore waits until `/opt/cowlook` is writable (another entry sets its owner) and up to 60 seconds for the Docker daemon.
2. `|| true` hides a failure from the editor. The script ends with a table of services, addresses and states, and `status` prints it again.
3. It runs at every start: it must be idempotent and exit with 0 when everything already runs.

| Command | Effect |
|---|---|
| `start [profile …]` | Creates missing secret files under `/opt/cowlook/secrets` and, if absent, the development installation file; runs `docker compose -p cowlook-dev up` with `deploy/dev/compose.yaml`; waits until the services are healthy. Role and database come from the same init script as in production (02, 3.2), plus a second database `cowlook_test` with the same owner. Never overwrites a file. |
| `stop`, `status`, `logs` | As named. |
| `reset` | After confirmation deletes the volumes of `cowlook-dev` and the generated files under `/opt/cowlook`. |
| `mailcow up`, `mailcow down` | The disposable mailcow instance, once G1 has shown where it can run. |

| Profile | Service | Port | Purpose |
|---|---|---|---|
| default | PostgreSQL 18 | 5432 | cowlook's database |
| default | pgAdmin, with the server entry prepared | 8081 | Database inspection; the port the development container forwards |
| default | Dovecot 2.3.21.1, the version mailcow ships, with ManageSieve, a shared namespace and seeded mailboxes | 1143, 14190 | IMAP and Sieve |
| default | Postfix from the Debian package: signs users in through Dovecot, checks senders against a text map as mailcow does against its database, delivers into the seeded mailboxes | 3025 | Sending, the sender probe, refusals |
| default | Radicale | 5232 | CalDAV and CardDAV, `generic` profile |
| `stub` | Stand-in for mailcow's OAuth2 pages and API routes, built in WP-104 | 8480 | Broker and `AppPassword` without a mailcow |
| `proxy`, `e2e` | nginx with a host name; Playwright server | 8088; 3000 | Proxy behaviour; browser tests (D-42) |

The broker is a second launch profile of the same project on port 8082, because pgAdmin has 8081. With the light stack (type `imap`) it is not needed.

Data lives in Docker volumes on the container disk, never on the network share, whose file semantics are limited. Large corpora and scratch files belong on the share under `/home/vscode/cowlook` and are imported from there. Integration tests start their own containers and do not need these services.

The light stack uses the back-end type `imap` and proves protocols only. Sign-in, app passwords, real sender permissions, Sieve chaining and SOGo need the mailcow rig (G1 to G7).

### 8.2 Target development configuration after provider integration

**Today** no file is needed. In Development without a back end the server uses `localhost` with the ports 1143, 3025, 14190 and 5232 (Radicale), without TLS. A back end of the
type `imap` in a file or in variables can name `Hostname`, the hosts and ports and `Dav:BaseUrl`; the keys `Security`, `SignIn` and `SenderGrants` of the example do not exist. Who may
send as whom is fixed in `DevelopmentBroker`, as in `deploy/dev/postfix`.

`appsettings.Development.json` holds what is true for every developer: `Security:AllowInsecureCookies` = `true`, `Hosting:PublicUrl` = `http://localhost:5000/`, `Broker:Address` = `http://localhost:8082`, the database on `localhost`, text logs with level `Debug` for `Cowlook`. The script writes the rest once. The file uses the type `imap` and its later keys, which only the environment Development accepts in R1 (4.1):

```jsonc
// /opt/cowlook/config/cowlook.json, generated by scripts/dev-services.sh, yours to edit
{
  "Cowlook": {
    "SignIn": { "PassThroughForm": { "Enabled": true, "DefaultBackEnd": "dev" } },
    "BackEnds": {
      "dev": {
        "Type": "imap",
        "Domains": [ "*" ],
        "Imap":  { "Host": "localhost", "Port": 1143,  "Security": "None" },
        "Smtp":  { "Host": "localhost", "Port": 3025,  "Security": "None" },
        "Sieve": { "Host": "localhost", "Port": 14190, "Security": "None" },
        "Dav":   { "Access": "Basic", "CalDavUrl": "http://localhost:5232/", "CardDavUrl": "http://localhost:5232/" },
        "SenderGrants": { "Patterns": { "any": { "Pattern": "*", "Principals": [ "wildcard@dev.test" ] } } }
      }
    }
  }
}
```

| Aspect | Development | Image |
|---|---|---|
| Environment | `Development`, set by the launch profile | `Production` |
| Address | `http://localhost:5000/`. The launch profile must name the port, because the container presets 8080, and it generates no development certificate (01, 6.4). | Behind a proxy |
| Paths | `/opt/cowlook/config`, `secrets`, `keys`, `data`, `broker` (A9.4) | 3.2 |
| Relaxed rules | `Security:AllowInsecureCookies`; `http` in `PublicUrl` and in DAV addresses; `Security` = `None`; type `imap`, its keys and the sign-in form; one secrets directory for both processes, without `CFG412` | Refused |
| Pointing at a real mailcow | Replace the back end by the block of 5.1 and add the redirect address `http://localhost:5000/auth/oauth/mailcow/callback` to the OAuth2 application; mailcow accepts several, separated by spaces (R17 2.1) | 5.1 |
| Tests | Build their configuration in memory and set `COWLOOK_CONFIG_FILE` to the empty string | Not applicable |

## 9. Acceptance criteria

1. Every R1 key of section 4 exists in the options types and is accepted from file and environment; every constant and every key of a later release is refused with `CFG201` or `CFG302` outside Development; a test compares the R1 keys, including defaults, with the tables of section 4.
2. The file of 5.1 passes `check-config` in CI with stand-in secrets, and so does the generated development file of 8.2 in environment Development; removing any required line yields exactly the documented code and key path.
3. A file with one error of each `CFG` code reports all of them in one run, with file and line, and exits with 78. Nothing listens and nothing is written.
4. The file of 5.1 starts and signs a user in on the mailcow rig (G1 to G3).
5. A literal secret in the file or in an environment variable stops the start; no finding, no `--print` output and no log line contains it. The server does not start with the API key in its own secrets directory.
6. With mailcow stopped, cowlook starts, reports "degraded", shows cached mail and recovers without a restart when mailcow returns. The same with the broker stopped, except that nobody can sign in.
7. `check-config --probe` on the rig: a wrong allow-list yields `PRB520` with the address mailcow saw; a wrong client secret yields `PRB521`; a wrong broker token yields `PRB519`.
8. Replacing the API key file or the OAuth2 secret file takes effect without a restart.
9. With the disk filled up to the floor nothing more is cached, mail stays readable, small messages can be sent and received; below half the floor uploads and dumps stop; after space was freed everything resumes.
10. A main journey with full logging leaves no planted canary (password, token, API key, subject, body, recipient) in logs, traces or audit records.
11. A restore rehearsal on empty volumes brings back all durable data, sends nothing by itself and removes orphaned app passwords.
12. An upgrade from the previous minor release keeps its configuration file valid, apart from `CFG131` warnings. An older build learns of a newer version within a day and says so in `status` (tests stand in for the registry; tried with five public registries).
13. Everything a troubleshooting row of 7.11 names as "shown by" exists.
14. In a fresh development container `scripts/dev-services.sh start` ends with all default services healthy; a second run changes nothing.

## 10. Coverage of the configuration needs

Every setting another document asks for is in section 4 as a key of R1, a constant or a later key, under the same name. A document that needs another key asks for it here; it is not invented there.

## 11. Open issues

| # | Issue | Handling |
|---|---|---|
| 1 | Address seen by mailcow, probes, circuit breaker behaviour, all numbers marked Gn | G1 to G4, G8 |
| 2 | Under which name the image is published (D-117, Q8) | The check needs nothing else. Until an image is published it is off, and `status` says so |
| 3 | The guard cannot see the disk of a database server on another host (7.10) | Documented |

Owner questions: Q12, Q27 and Q32 to Q34 in `../plan/06-open-questions.md`.

## Appendix A. In-stack variant (on demand, D-118)

Keys that would come with the variant (`02`, Appendix A; `03`, Appendix A). None of them exists in R1.

| Key | Default | Meaning |
|---|---|---|
| `Hosting:BasePath`, `Hosting:PrefixHandling` | `/cowlook/`, `Kept` | Sub-path on mailcow's host name; must equal the path of `PublicUrl` |
| `SignIn:MailcowSession:Enabled`, `SignIn:MailcowSession:SharedSecretFile` | `false`, required | The bridge and its secret (one line, two during a rotation) |
| `SignIn:MailcowSession:AllowedSources` | `nginx` | Peers that may deliver the bridge result |
| `SignIn:MailcowSession:StreamCycle`, `SignIn:MailcowSession:CheckMode` | 45 s, `EveryRequest` | How soon the end of the mailcow session is noticed |
| `Attach` (back end) | `SideBySide` | `InStack` switches the endpoints to `dovecot:143` and `dovecot:4190` with STARTTLS, `postfix:588`, `http://sogo:20000/SOGo/dav/` |
| `Credentials:Provider`, `Credentials:SubmissionProvider` | `MasterImpersonation` | `AppPassword` for submission if Postfix does not check impersonated senders (G3) |
| `Credentials:MasterImpersonation:CredentialFile`, `Credentials:MasterImpersonation:Separator` | required, `*` | One line `<master user>:<password>` |
| `Dav:Access` | `TrustedHeader` | SOGo's user header; scheduling mode `client` |
| `MailcowDatabase:Host`, `MailcowDatabase:Port`, `MailcowDatabase:Name`, `MailcowDatabase:Username`, `MailcowDatabase:PasswordFile` | `mysql`, 3306, `mailcow` | Read-only account for the state of mailboxes and sender permissions; or a read-only API key |
| `SogoImport:Mode` and one switch per part | `FirstSignIn` | One-off import of SOGo preferences (D-25) |

Public address, trusted proxies and host name would come from `mailcow.conf` through environment variables of the Compose override. Typical faults: everybody is sent to the mailcow login (`BridgeRejected`: source not allowed, or include and secret file differ); all accounts fail after a Dovecot restart (the shared master credential is generated anew each time; prefer the dedicated one); reading works and sending does not (Postfix treats impersonated logins differently).
