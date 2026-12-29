# System overview

> cowlook | architecture | 2026-12-26 | status: draft v1, revised after verification

This is the entry document of the cowlook architecture: what the pieces are, how they are deployed, how the main flows run and where each detail lives. The decision log `00-decisions.md` wins over every other document.

How to read it:

- "03, 4.2" is section 4.2 of `03-authentication-and-sessions.md`; a semicolon separates documents. U1 to U5 are the UI specifications `../specs/ui-01-design-system.md` to `../specs/ui-05-calendar.md`. Document map: D-56.
- This document describes R1, which arrives in three deliveries: R1.0 mail, R1.1 rules, R1.2 calendar (section 8). The detailed documents describe the full design; where they go further, section K of the decision log (D-100 to D-118) wins for R1. Summary for builders: `../plan/00-r1-core.md`.
- G1 to G13 name the spike that must confirm a statement (`../plan/03-spikes.md`). mailcow's behaviour was read from its source; nothing has run against a live mailcow. "Proposed" marks a choice that is not in the decision log.
- Endpoints are defined only in 05, tables only in 06, configuration keys only in 12.

## 1. Requirements covered

| Requirement | Here | Detail |
|---|---|---|
| REQ-ARCH-01 Blazor WebAssembly client | 3.5, 4 | 11 |
| REQ-ARCH-02 server as middleman, no mail credential in the browser | 2.4, 3.3 | 03; 10 |
| REQ-ARCH-03 one unified API | 3.2, 7.1 | 05 |
| REQ-ARCH-04 synchronisation on the server | 5.2, 5.4 | 04 |
| REQ-CONN-01, REQ-CONN-02, REQ-CONN-03 other and several back ends (R2, R3) | 6.2, 8 | 04; 13; 03, 10 |
| REQ-DEP-01, REQ-IMP-11, REQ-IMP-12 mailcow baseline, SOGo parity, updates | 2 | 02 |
| REQ-AUTH-01 pass-through authentication | 5.1, 5.10 | 03 |
| REQ-AUTH-02, REQ-AUTH-03 configuration files, no administration UI | 2.2, 7.1 | 12 |
| REQ-UI-01, REQ-UI-02, REQ-UI-04, REQ-UI-05, REQ-IMP-06 mail UI, view settings, dark mode | 3.5, 5.2, 5.3 | 11; U1; U2; U4 |
| REQ-UI-03, REQ-IMP-10 rules, automatic replies, forwarding | 5.7 | 08; U4 |
| REQ-CAL-01, REQ-CAL-02, REQ-IMP-08, REQ-IMP-09 calendar, editing, invitations | 5.8 | 09; U5 |
| REQ-ID-01, REQ-ID-02, REQ-IMP-01, REQ-IMP-07 identities, wildcard senders, sending, suggestions | 5.6 | 07; 09, 13; U3 |
| REQ-IMP-02 message actions | 5.5 | 04, 10; U2 |
| REQ-IMP-03 search | 3.2 (S9) | 06, 8; 04, 11 |
| REQ-IMP-04 safe rendering of HTML mail | 5.3 | 10 |
| REQ-IMP-05 near-real-time arrival | 5.4, 5.9 | 04; 05, 6 |
| REQ-IMP-13 operations basics | 2.2, 7.1 | 12 |
| REQ-IMP-14, REQ-IMP-15, REQ-IMP-16 localisation, keyboard, narrow screens | 7.1, 8 | 11; U1 |

## 2. Context and default deployment

### 2.1 Side-by-side with mailcow

cowlook runs in its own Compose project, on the mailcow host or on any other host. It is pointed at one mailcow server and reaches it only through what mailcow publishes to everybody (D-04, D-57).

```mermaid
flowchart LR
    user["Browser: Cowlook.Client (WebAssembly)"]
    ext["Phones, desktop mail programs"]
    proxy["Reverse proxy, own host name"]
    subgraph cl["cowlook Compose project"]
        cowlook["Server: Cowlook.Server"]
        broker["Broker: holds mailcow's administration key"]
        pg[("PostgreSQL")]
        bak["Daily backup"]
    end
    subgraph mc["mailcow server"]
        mcweb["HTTPS 443: OAuth2 login, administration API"]
        sogo["HTTPS 443: SOGo's DAV endpoint"]
        dovecot["Dovecot: IMAP 993, ManageSieve 4190"]
        postfix["Postfix: submission 465"]
    end
    web["Hosts of remote images"]
    other["Generic mail and calendar servers (R2), Microsoft Graph (R3)"]

    user -- "HTTPS" --> proxy -- "HTTP" --> cowlook
    user -- "HTTPS: sign-in and sign-out only" --> mcweb
    cowlook -- "internal network" --> broker
    broker -- "HTTPS" --> mcweb
    cowlook --> pg
    bak --> pg
    cowlook -- "TLS" --> dovecot
    cowlook -- "TLS" --> postfix
    cowlook -- "HTTPS (R1.2)" --> sogo
    cowlook -- "hardened HTTP client" --> web
    cowlook -.-> other
    ext -- "IMAP, SMTP, DAV, ActiveSync" --> mc
```

Phones and desktop programs keep using mailcow directly; cowlook must expect their changes at any time.

### 2.2 What the deployment consists of

| Element | Content | Detail |
|---|---|---|
| Services | Server and broker from one image (3.1), PostgreSQL, a daily dump of the durable data | D-04, D-08, D-102; 02, 3.2 |
| Address | A host name of its own at base path `/`, hence a browser origin isolated from the mailcow UI. TLS ends at the operator's proxy, or at mailcow's nginx with one include file and one additional certificate name. | D-07; 02, 3.4 and 3.5 |
| Set-up at mailcow | An OAuth2 application; an API key with cowlook's address on its allow-list; cowlook's address on the ban allow-list if it is public. Optional: an app link, and later a redirect of SOGo's entry addresses (Q54). | D-05, D-06, D-13; 02, 3.3 and 4 |
| Configuration | One file, `/opt/cowlook/config/cowlook.json`, with about 40 documented keys; secrets only as files. A set-up script writes files, secrets and a proxy example. | D-40, D-68, D-115; 12, 3 to 5 |
| State | Database volume, data directory (blob cache, spool), key ring, backup sets. Below a minimum of free disk space cowlook stops caching (D-116). | 12, 3.2 and 7.7 |
| Outbound | Server: the mailcow host on 993, 465, 4190 and 443, DNS, optionally the Internet for remote images. Broker: the mailcow host on 443. | D-51; 10, 10.2 |
| SOGo | Keeps running for phones and desktop programs. Until R1.2 the calendar button opens SOGo; its web interface is not removed. | D-01, D-100; 02, 5 |
| Updates | mailcow's `update.sh` does not touch cowlook (G1). While mailcow is down, cowlook serves its cache. An optional daily check reports new versions of cowlook (D-117). | 02, 8; 12, 7.8 |

### 2.3 Connections

| # | From, to | Protocol | Identification | Spike |
|---|---|---|---|---|
| 1 | browser, server | HTTPS to the proxy, then plain HTTP on a host-internal address | session cookie; forwarded headers only from configured proxies | G1, G12 |
| 2 | broker, mailcow OAuth2 | HTTPS: redeem the code, read the profile | client id and secret | G2 |
| 3 | broker, mailcow administration API | HTTPS: mailbox and domain state, password policy, app passwords, sender permissions | API key bound to cowlook's address | G3 |
| 4 | server, Dovecot | IMAP and ManageSieve, always TLS | temporary app password | G3, G5 |
| 5 | server, Postfix | submission, TLS, as the mailbox | temporary app password | G3, G6 |
| 6 | server, SOGo (R1.2) | CalDAV and CardDAV on the public endpoint | temporary app password | G4 |
| 7 | server, remote image hosts | HTTP and HTTPS through the outbound client | none | |
| 8 | server, other back ends (R2, R3) | the same protocols; Microsoft Graph | the user's password; OAuth token | 13, 13 |

### 2.4 Trust boundaries

1. **Browser.** Untrusted. It holds one HttpOnly session cookie and never a mail credential, key or token (D-48, D-49).
2. **Mail content.** Hostile. It is sanitised on the server and shown only in a sandboxed frame (D-45).
3. **Server and broker.** mailcow's API key is valid for the whole administration. The process that parses hostile mail therefore never holds it: it receives a mailbox address and an app password from the broker, and cannot ask for a mailbox that nobody has just signed in to (D-102).
4. **Back ends.** Per account the server stores one temporary app password, encrypted, never the user's own password (D-10).
5. **Internet.** Only the hardened outbound client contacts hosts that a user or sender can influence (D-47).

The threat model is in 10, section 2.

## 3. Runtime view

### 3.1 Two processes from one image

- **Server** (`Cowlook.Server`), one instance per installation (requirements A9.7). It serves the API, the event stream, the client's files and the sign-in pages, and hosts synchronisation and all background work (D-30). What it keeps in memory can always be rebuilt from PostgreSQL.
- **Broker** (D-102). It holds the administration-API key and the OAuth2 client secret and is the only process that uses them. It redeems sign-in codes, applies the gate of 5.1, creates and deletes app passwords, checks mailboxes hourly and keeps its own list of signed-in mailboxes. Only the server can reach it. Proposed: it is started as a verb of the server executable, and its code is the OAuth2 and API client in `Cowlook.Providers.Mailcow`.

```mermaid
flowchart TB
    browser["Browser: Cowlook.Client"] --> pipeline
    subgraph server["Server process"]
        pipeline["S1 HTTP pipeline"] --> signin["S2 Sign-in, sessions, credentials"]
        pipeline --> api["S3 API"]
        pipeline --> hub["S4 Event stream hub"]
        api --> ops["S7 Outbox"]
        api --> render["S8 Rendering"]
        api --> actor["S5 Supervisor and account actors"]
        ops --> actor
        actor --> prov["S6 Provider adapters"]
        api --> out["S11 Outbound HTTP client"]
        jobs["S12 Background jobs"] --> actor
        actor -- "what changed" --> hub
        api --> store["S9 Store"]
        actor --> store
        actor --> blobs["S10 Blob cache"]
    end
    subgraph brokerp["Broker process"]
        broker["B1 Broker"]
    end
    signin --> broker --> admin["mailcow: OAuth2, administration API"]
    prov --> backends["mailcow: IMAP, submission, ManageSieve, DAV"]
    out --> internet["Remote image hosts"]
    store --> db[("PostgreSQL")]
    blobs --> disk[("Data directory")]
```

### 3.2 Server components

| Id | Component | Project | Responsibility | Detail |
|---|---|---|---|---|
| B1 | Broker | `Providers.Mailcow` | 3.1; every call names one mailbox | D-102; 03, 4 and 8.2 |
| S1 | HTTP pipeline | `Server` | Security headers, authentication, rate limits, request filter | 3.4; 10, 9 |
| S2 | Sign-in, sessions, credentials | `Core`, `Server` | A session authenticator says who the browser is; a credential provider supplies what the server presents to a back end (D-09). In R1: `MailcowOAuth` with `AppPassword`. | 03 |
| S3 | API | `Server`, `Contracts` | Controllers under `api/v1` (D-126); every id is authorised against the session | 05 |
| S4 | Event stream hub | `Server` | Open server-sent-event connections per principal; says what changed, never sends objects (D-107) | 05, 6.3 |
| S5 | Supervisor and actors | `Core` | One actor per active account with one prioritised work queue; synchronisation and confirmed writes | 04, 7, 8 and 10 |
| S6 | Provider adapters | `Providers.*` | One protocol each. A back-end type (`mailcow`, `imap`, `graph`) composes adapters with a profile and reports capability flags (D-14). | 04, 3 to 6; 07 to 09; 13 |
| S7 | Outbox | `Core`, `Persistence` | The only durable queue: sends, stage by stage (D-108) | 07, 8 |
| S8 | Rendering | `Rendering` | Sanitising, plain text, composing MIME | 10, 3; 07, 9 |
| S9 | Store | `Persistence` | Cache and user data in PostgreSQL, change counters, full-text search over metadata | 06 |
| S10 | Blob cache, spool | `Persistence` | Bodies and attachments fetched on demand; files of drafts and queued sends | 06, 7 |
| S11 | Outbound HTTP client | `Core` | The only way to an address that a user or sender can influence | 10, 7 |
| S12 | Background jobs | `Core`, hosted by `Server` | Retention, reconcile, occurrence window, clean-up of left-over app passwords through the broker | 06, 9; 03, 8.2 |

### 3.3 Dependency rules at run time

- **RT1.** Only the account's actor uses the account's IMAP connections (D-15), and it schedules calendar requests and sends. Rule reads and writes, under a lock per account (08, 9.2), and the sender probe (07, 5.2) use short connections of their own.
- **RT2.** Requests read the store and do not wait for a back end. Exceptions, such as message bodies and the sender check, are listed in 05, section 2.
- **RT3.** A transaction that changes tracked rows takes the next value of the change counter as its first statement, whichever component writes. The counter belongs to the account or, for settings, identities and similar data, to the principal (D-20, D-58). Untracked rows, such as sessions and audit records, take none, and backfill announces nothing (06, 5.2 and 5.3). In R1 the counters only feed the state vector of 5.9; there are no tombstones and no deltas (D-107).
- **RT4.** The store contains only state that the back end confirmed. Data and checkpoint of a synchronisation step are committed together (D-17, D-18). No network call happens inside a transaction.
- **RT5.** After the commit the writer tells the hub what changed: type, account, and folder or calendar. The hub never sees objects (D-28, D-107).
- **RT6.** Rendering opens no network connection and does not touch the store: bytes go in, HTML or MIME comes out (10, 3.2).
- **RT7.** A secret moves from the credential provider to an adapter when it connects, and nowhere else: not into contracts, claims, URLs, logs or traces (D-48). API key and client secret never leave the broker.
- **RT8.** A failure in one actor or job is caught by its supervisor and never stops the host (D-38).
- **RT9.** Clients for configured back ends are fixed to their endpoint. Everything else goes through the outbound client (10, 7.1).
- **RT10.** Nothing cached of an account is served before the incarnation check of its current activation has passed; requests wait for it for a bounded time (D-17; 04, 8.14).
- **RT11.** Each actor is stopped once. When cowlook stops, no account starts any more, and work that reaches an actor after its end is refused at once instead of waiting for ever (`ActorSet`, `AccountActor`).

### 3.4 Request pipeline and host document

```csharp
// Cowlook.Server/Program.cs, outline. AddCowlook…, UseCowlook… and MapCowlook… stand for one method per project (Proposed).
builder.AddCowlookConfiguration();                  // invalid: refuse to start (D-40)
builder.Services.AddCowlookServer();                // core, store, rendering, providers, sign-in
builder.Services.AddRazorComponents().AddInteractiveWebAssemblyComponents()
    .AddAuthenticationStateSerialization();         // name claim only, never a secret
builder.Services.AddProblemDetails();
builder.Services.AddValidation();
builder.Services.AddOpenApi();

app.UseForwardedHeaders();                          // trusted proxies from configuration
app.UsePathBase(basePath);                          // only where a proxy keeps a prefix (in-stack)
app.UseCowlookSecurityHeaders();                    // policy header with nonce, no-store
app.UseWhen(IsApi, api => { api.UseExceptionHandler(); api.UseStatusCodePages(); });
app.UseWhen(IsPage, p => p.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true));
                                                    // and the template's /Error handler outside Development
app.UseRouting();
app.UseAuthentication();                            // cookie plus session row (03, 3.3)
app.UseAuthorization();
app.UseMiddleware<ApiProtectionMiddleware>();       // request filter (10, 9.4)
app.UseRateLimiter();                               // after both, because it counts per principal (05, 3.12)
app.MapStaticAssets();
app.MapRazorComponents<App>().AddInteractiveWebAssemblyRenderMode()
    .AddAdditionalAssemblies(typeof(Cowlook.Client._Imports).Assembly);
app.MapCowlookSignIn();
app.MapControllers();                               // the API (D-126)
```

Checked with `curl` in the scratch solution of 4.3: through the two `UseWhen` branches the API answers 401, 404, 415 and 500 with problem documents, while pages answer with HTML. Proxy headers and base path were run behind a real nginx in R14's spike. Security headers, rate limiter and request filter have not been run; the browser part is G12.

For every client route the server renders one **host document** and sends it with `no-store`. It carries the base address, the nonce, language and theme from the user's settings, the display name, the build id and links to fingerprinted files (11, 4.1). The sign-in pages preload the framework files. Page requests without a session go to `/login`.

### 3.5 Client components

| Id | Component | Project | Responsibility |
|---|---|---|---|
| C1 | Shell | `Client` | Start-up, all routes, application frame, service registration |
| C2 | Feature modules | `UI.Mail`, `UI.Calendar`, `UI.Settings` | cowlook's own Razor components for mail, calendar and settings |
| C3 | UI foundation | `UI` | SCSS tokens, wrappers around Fluent UI Blazor, icons, mail frame, JavaScript modules with their C# facades |
| C4 | Stores | `Client.Core` | State without Razor, testable without a browser; optimistic changes and their reversal |
| C5 | API client, sync coordinator | `Client.Core` | Hand-written typed calls over `Contracts`; one event stream; asks open queries again when something changed |

Commands from one registry call stores, and stores call the API client; components never do. Server changes arrive on one path only: stream, queries, stores, components. Bodies, attachments and images never enter .NET memory in the browser (D-31, D-59). Detail: 11, 2 to 8.

## 4. Project structure

### 4.1 Projects

What each project holds is defined in D-54. All names start with `Cowlook.`; sources live under `src/`, tests under `tests/`.

| Project | SDK | Runs in | External packages |
|---|---|---|---|
| `Contracts`, `Text` | `Microsoft.NET.Sdk` | both sides | none |
| `Client` | `Microsoft.NET.Sdk.BlazorWebAssembly` | browser | Blazor WebAssembly |
| `Client.Core` | `Microsoft.NET.Sdk` | browser, test host | framework abstractions, view-model helper for forms |
| `UI` | `Microsoft.NET.Sdk.Razor` | browser | Fluent UI Blazor and icons, SCSS build task |
| `UI.Mail`, `UI.Calendar`, `UI.Settings` | `Microsoft.NET.Sdk.Razor` | browser | none of their own |
| `Server` | `Microsoft.NET.Sdk.Web` | server | ASP.NET Core |
| `Core` | `Microsoft.NET.Sdk` | server | hosting and logging abstractions, NodaTime (09, 2.2) |
| `Rendering` | `Microsoft.NET.Sdk` | server | HtmlSanitizer, MimeKit.Core |
| `Persistence` | `Microsoft.NET.Sdk` | server | EF Core, Npgsql provider |
| `Providers.Imap`, `Providers.Sieve` | `Microsoft.NET.Sdk` | server | MailKit; Sieve uses only its SASL and MIME classes |
| `Providers.Dav` | `Microsoft.NET.Sdk` | server | Ical.Net, NodaTime |
| `Providers.Mailcow` | `Microsoft.NET.Sdk` | server, broker | none in R1 |
| `Providers.Graph` (R3) | `Microsoft.NET.Sdk` | server | MSAL.NET |

`deploy/compose`, `deploy/mailcow-in-stack` and `scripts/` hold files only (D-54).

### 4.2 References (D-54, D-63)

```mermaid
flowchart BT
    ccore["Client.Core"] --> base["Contracts, Text"]
    ui["UI"] --> ccore
    feat["UI.Mail, UI.Calendar, UI.Settings"] --> ui
    client["Client"] --> feat
    core["Core"] --> base
    rp["Rendering, Persistence"] --> core
    prov["Providers.Imap, .Sieve, .Dav, .Graph"] --> core
    mailcow["Providers.Mailcow"] --> core
    mailcow -- "not .Graph" --> prov
    server["Server"] --> client
    server --> rp
    server --> prov
    server --> mailcow
```

1. `Contracts` and `Text` reference nothing. Browser projects reference only each other and these two (11, 3.2).
2. `Core` references `Contracts` and `Text` and no protocol, HTML or database library.
3. `Rendering`, `Persistence` and all providers reference `Core` and implement its interfaces. `Providers.Mailcow` may also reference `Providers.Imap`, `Providers.Sieve` and `Providers.Dav`; no other provider references another.
4. The three feature libraries do not reference each other; shared surfaces use slots (11, 3.3).
5. `Server` is the only composition root and references every server project and `Client`. All routes are in `Client`; the sign-in and signed-out pages in `Server` are the only server-rendered pages (D-30).
6. An architecture test enforces rules 1 to 5.

### 4.3 Creating the solution

**Run** on 2026-12-27 exactly as printed, with SDK 11.0.100 and no workload, in the scratch directory `/home/vscode/cowlook/tmp/rev-overview/`. With the changes of 4.4 marked "run", the 17 projects build without warnings and `dotnet test --solution cowlook.slnx` passes. Nothing was opened in a browser.

```bash
# in the repository root
dotnet new sln -n cowlook                       # writes cowlook.slnx
dotnet new globaljson --sdk-version 11.0.100 --roll-forward latestFeature \
       --test-runner Microsoft.Testing.Platform
dotnet new buildprops && dotnet new packagesprops
dotnet new gitignore && dotnet new editorconfig && dotnet new nugetconfig

# host and client from the Blazor Web App template, then the renames
dotnet new blazor -n Cowlook -o src --interactivity WebAssembly --all-interactive --empty --no-restore
rm src/Cowlook.sln
mv src/Cowlook src/Cowlook.Server
mv src/Cowlook.Server/Cowlook.csproj src/Cowlook.Server/Cowlook.Server.csproj

# class libraries
for p in Contracts Text Client.Core Core Rendering Persistence \
         Providers.Imap Providers.Sieve Providers.Dav Providers.Mailcow Providers.Graph; do
  dotnet new classlib -n "Cowlook.$p" -o "src/Cowlook.$p" --no-restore
  rm "src/Cowlook.$p/Class1.cs"
done

# Razor class libraries, without their sample files
for p in UI UI.Mail UI.Calendar UI.Settings; do
  dotnet new razorclasslib -n "Cowlook.$p" -o "src/Cowlook.$p" --no-restore
  rm -rf "src/Cowlook.$p"/{Component1.razor,Component1.razor.css,ExampleJsInterop.cs,wwwroot}
done

# references of 4.2; the others follow transitively
ref() { for to in "${@:2}"; do dotnet add "src/Cowlook.$1/Cowlook.$1.csproj" \
          reference "src/Cowlook.$to/Cowlook.$to.csproj"; done; }
ref Client.Core Contracts Text
ref UI Client.Core
for p in UI.Mail UI.Calendar UI.Settings; do ref $p UI; ref Client $p; done
ref Core Contracts Text
for p in Rendering Persistence Providers.Imap Providers.Sieve Providers.Dav Providers.Graph; do ref $p Core; done
ref Providers.Mailcow Core Providers.Imap Providers.Sieve Providers.Dav
ref Server Rendering Persistence Providers.Mailcow Providers.Graph

# test projects: xUnit v3 on Microsoft.Testing.Platform
dotnet new xunit --xunit-version v3 -n Cowlook.Client.Core.Tests -o tests/Cowlook.Client.Core.Tests --no-restore
dotnet add tests/Cowlook.Client.Core.Tests/Cowlook.Client.Core.Tests.csproj \
       reference src/Cowlook.Client.Core/Cowlook.Client.Core.csproj

dotnet sln cowlook.slnx add --include-references false src/*/*.csproj tests/*/*.csproj
```

Traps met while running it:

1. Without `--include-references false`, `dotnet sln add` fails and writes nothing when a referenced project is already in the solution.
2. The generated `Version` attributes give error NU1008 under central package management (4.4, row 10).

### 4.4 Changes after generation

Status: **run** = in the scratch solution of 4.3; **spike** = only in R14's spike or its repetition by the verification; **not run**.

| # | File | Change | Status |
|---|---|---|---|
| 1 | `Cowlook.Server/Program.cs`, `Components/_Imports.razor` | `Cowlook.Components` becomes `Cowlook.Server.Components`, and `@using Cowlook` becomes `@using Cowlook.Server` | run; error CS0234 otherwise |
| 2 | `Components/App.razor` | `Cowlook.styles.css` becomes `Cowlook.Server.styles.css`. The build does not report a forgotten change; the styles are just missing. | run |
| 3 | same file | Replace `InteractiveWebAssembly` on `HeadOutlet` and `Routes` by the render mode below; add the nonce to `ImportMap` | render mode run, nonce spike |
| 4 | `Program.cs` | Remove `UseHsts()` and `UseHttpsRedirection()`; the proxy does both (D-39) | run |
| 5 | same file | Split status-code handling by API and pages as in 3.4 | run |
| 6 | same file | Forwarded headers with `KnownIPNetworks` from configuration (`KnownNetworks` is obsolete); `UsePathBase` before `UseRouting` | spike |
| 7 | same file | Authentication-state serialisation, cookie authentication, API group with `RequireAuthorization().DisableCookieRedirect()` | run |
| 8 | same file | cowlook's own request filter on the API group. The framework's automatic protection does not cover JSON, raw or empty bodies (10, 9.4). | not run |
| 9 | `Cowlook.Client/Program.cs`, `Routes.razor` | Authorisation services and state deserialisation; `HttpClient` with the host's base address; `RouteView` becomes `AuthorizeRouteView`; every URL base-relative | spike |
| 10 | all project files, `Directory.Packages.props` | Remove `Version` from every `PackageReference` and declare the versions of 7.3 centrally | run |
| 11 | `Directory.Build.props` | `net11.0`, nullable, implicit usings, warnings as errors, package lock files, NuGet audit | run |
| 12 | `Contracts`, `Text`, `Client.Core`, `UI*` | `<IsTrimmable>true</IsTrimmable>` | run; effect on size not measured |
| 13 | `Cowlook.Server.csproj` | `RuntimeIdentifiers` and `ContainerRuntimeIdentifiers` = `linux-x64;linux-arm64`, `ContainerFamily` = `resolute-chiseled-extra` | publish run, image built in the spike |
| 14 | `launchSettings.json` | `http://localhost:5000` instead of the random port (6.4) | not run |
| 15 | `Cowlook.UI*` | SCSS build task, component styles as `*.razor.scss` | spike |

Do not enable invariant globalisation, invariant time zones, ahead-of-time compilation or lazy-loaded assemblies (D-31, D-41).

Row 13 belongs in the project file. The command line also works with inner quotes, `-p:RuntimeIdentifiers="linux-x64;linux-arm64"`; the `%3B`-escaped spelling fails with NETSDK1083.

```razor
@* row 3: end of App.razor *@
@code {
    private static readonly IComponentRenderMode WasmNoPrerender =
        new InteractiveWebAssemblyRenderMode(prerender: false);

    [CascadingParameter] private HttpContext HttpContext { get; set; } = default!;

    // null = static server rendering, used only by the sign-in pages
    private IComponentRenderMode? PageRenderMode =>
        HttpContext.AcceptsInteractiveRouting() ? WasmNoPrerender : null;
}
```

## 5. Main flows

### 5.1 Arrival and sign-in through mailcow

1. The user opens cowlook's address or the app link in mailcow's menu. With the optional redirect, signing in at mailcow leads to cowlook as well.
2. Without a session the server stores a single-use `state`, bound to a short-lived cookie, and redirects to mailcow's OAuth2 page.
3. There the user signs in with whatever mailcow demands (password, second factor, identity provider), unless already signed in, and confirms. mailcow shows the confirmation at every sign-in.
4. mailcow redirects back with a one-time code. The server checks `state` and hands the code to the broker, which redeems it, reads the mailbox address and drops mailcow's tokens. cowlook never sees the password.
5. **Gate.** The broker checks that mailbox and domain are active and that no password change is forced, and applies the operator's optional allow-list.
6. The broker creates an app password for this mailbox, limited to IMAP, submission, ManageSieve and DAV, and gives address and app password to the server, which stores the password encrypted. While the mailbox has another session, the stored one is reused.
7. The server creates session and cookie, writes the audit record and redirects to the wanted page. A mailbox that was deleted and recreated starts as a new person (D-67).
8. The actor signs in to Dovecot, and 5.2 begins.

**Failures.** Without broker or mailcow, sign-in fails closed. A forced but unfinished second-factor enrolment cannot be recognised yet (G2). mailcow's switch "Direct forwarding to SOGo" is no permission and is ignored (D-06).

**Detail:** D-102; 03, 4 and 8.2; 02, 4. Spikes: G1, G2, G3.

### 5.2 Start and first synchronisation

1. Server: the actor lists all folders with their counters, resolves the special folders and loads the newest 50 Inbox messages with preview (metadata only). Each step is committed and announced.
2. Browser: the host document paints a splash in the user's theme, and runtime and assemblies load. The bootstrap call starts in parallel (Proposed, G12).
3. `GET bootstrap` answers from the store: session, accounts with capability flags, folders, identities, open sends, settings, the state vector and the first message window. Only at the very first sign-in does it wait a bounded time for step 1.
4. The client fills its stores, applies theme, density and time zone, and shows the mail module.
5. It opens the event stream. If the first event names a newer state than the bootstrap answer, the client asks for that data again.
6. The actor continues with the bodies of the ten newest unread messages, all unread and flagged Inbox messages, the next 500, the newest rows of every other folder, then the rest from new to old. Only the newest pages get previews at once (D-116).
7. Backfill announces nothing. Progress is part of the account, and every list says how far back it is complete.

| Within | The user can (targets from the accepted sign-in, estimates until G8) |
|---|---|
| 1 s | see the folder tree with counts and the newest 50 Inbox rows with preview |
| 3 s | open visible messages in under 300 ms, see all unread and flagged Inbox messages, scroll on, compose |
| 10 s | scroll several thousand Inbox rows and see the newest rows of every folder |
| 1 to 3 min | list and search everything in a mailbox of 50,000 messages |

At a later sign-in the cache answers first and only changed folders are synchronised. The shell also starts when a back end is down.

**Detail:** 04, 8.6; 05, 5.1; 11, 4.2 and 4.3. Spikes: G5, G8, G12.

### 5.3 Opening a message

1. The user selects a row. The header appears at once; recipients and attachments are requested.
2. The JavaScript module of the mail frame fetches `GET messages/{messageId}/body`. The body arrives as JSON, and .NET code in the browser sees only its metadata (D-59).
3. The server authorises the id and looks for a rendered result in memory. Otherwise the actor supplies the body parts, from the blob cache or from the mail server with priority. Fetching never marks a message as read.
4. The rendering pipeline parses with scripting disabled, removes dangerous parts, sanitises against allow-lists and replaces remote addresses by numbered placeholders (D-45).
5. The module puts the result into the sandboxed frame, which runs no script and may load only inline styles and images that cowlook serves. In dark mode a message without colours of its own is shown dark, any other as a light card (D-113).
6. Remote images stay blocked until the user allows them once or for the sender's address. The server then fetches them (D-47, D-112).
7. The message is marked as read according to the settings; that is an ordinary write (5.5).

**Failures.** If the body cannot be loaded, the pane offers a retry. If it cannot be rendered safely, nothing unsanitised is shown.

**Detail:** 10, 3 to 6; 11, 8.2; U2, 9. Spike: G12.

### 5.4 New mail

1. mailcow delivers the message, and the user's Sieve script files it.
2. The account's watch connection reports a change: through NOTIFY for any folder where the server offers it, otherwise through IDLE on the Inbox and a status poll of all folders every two minutes.
3. The actor synchronises the folder from its checkpoint with QRESYNC, which mailcow offers, and fetches the metadata of new messages.
4. One transaction stores rows, removals, counters, conversation links and checkpoint under a new counter value (RT3).
5. The hub collects announcements for 100 to 200 ms and writes one event to every open tab of the user: which types changed, in which account and folder.
6. Each client asks its open queries again, for example the visible part of that folder's list and the folder counters (D-107).
7. The new row appears without moving the scroll position.

An invitation is only marked in the list. Its calendar part is read when the user opens the message (D-111).

**Failures.** A lost event is harmless (5.9). A watchdog finds dead connections, and a poll every ten minutes catches what was missed.

**Detail:** 04, 6.1 and 8.7; 05, 6. Spike: G5.

### 5.5 Flag and move

1. The user runs a command. The client shows the change at once and sends `POST messages/batch`.
2. The server authorises every id, and the actor executes the command before any background work. A move returns the mapping from old to new UIDs. Junk moves trigger mailcow's learning (G5).
3. The confirmed result is stored in one transaction. A moved message keeps its public id (D-24).
4. The answer contains one result per message; the client replaces its optimistic state by it.
5. Other tabs and devices follow through 5.4, steps 5 to 7.

Changes to many messages run inside the request in chunks (D-108).

**Failures.** A refused change is taken back in the browser; the store never held it. If the answer was lost, the client repeats the call, which is harmless for flags and moves. Undo is a second write.

**Detail:** 04, 10.2 and 10.3; 05, 5.5; 11, 5.5.

### 5.6 Composing and sending with a typed From address

1. The user starts a message. For a reply the server proposes recipients, the quoted original and the sender. If the original arrived at an address without an identity, that address is proposed when mailcow accepts it.
2. On mailcow the From row is always visible. It lists identities and remembered addresses and offers the mailbox's own domain, and the user can type **any other address**; no identity has to be prepared (D-21, D-106).
3. When the user leaves the field, `POST senders/actions/check` decides. A known permission is enough; otherwise the server asks Postfix with a dry run (sign in, sender, recipient, reset; no message). After an inconclusive check the user may still send.
4. The draft is saved to the store while typing and, less often, to the Drafts folder. JavaScript uploads attachments.
5. `POST outbox` hands over the draft with an operation id, so that a repeated call never sends twice. The server checks recipients, size and sender, locks the draft and answers with the queued send. Until the undo time is over (5 seconds) the user can take it back.
6. The server builds the message: sanitised HTML without dark-mode colours, exactly one From address.
7. It submits on port 465 as the mailbox, with the envelope sender equal to the From address. Postfix enforces the permission as for any mail program. cowlook never submits without authentication.
8. After acceptance it stores the Sent copy, marks the original as answered, removes the draft, remembers the address and feeds the suggestion index. A sender other than the mailbox's own address is written to the audit log.

**Failures.** After a refusal the draft is editable again. Temporary failures are retried for up to 24 hours; the app password is kept that long, even after sign-out. Then the message returns to Drafts with an explanation (D-105). If the connection breaks after the message data, the outcome is unknown: nothing is repeated, and the user decides (D-18). Send-later is not offered by default (D-60, Q12).

**Detail:** 07, 5, 6.2 and 8; 05, 5.8 and 5.9; U3. Spikes: G3, G6, G11.

### 5.7 Editing a rule (R1.1)

1. The user opens the Rules page. The server reads the active Sieve script. If it is cowlook's own, the page lists its rules.
2. If another script is active, for example SOGo's, the page shows it as text. With the first rule, and only after the user confirmed, cowlook activates its own script, which includes the old one. The old script keeps running unchanged and can be switched off (D-109).
3. The user edits a rule. The editor offers only what the account's capability flags allow.
4. The client sends the whole rule set with the version it started from (D-71).
5. The server validates it, reads the script again and compares hashes. If another program changed the script, the answer is 412 with the current set, and nothing is written.
6. It generates the script `cowlook`: a guard that leaves spam to mailcow, then automatic reply, forwarding and the rules in order.
7. The mail server checks the script before it is stored. Storing replaces the old version in one step; cowlook keeps one previous version.
8. New redirect targets are written to the audit log, other tabs are told, and the answer is the stored rule set.

**Failures.** If the server rejects the script, its message is shown at the rule and the old script stays in force.

**Detail:** D-109; 08, 6 and 9; U4, 8. Spike: G7.

### 5.8 Calendar view and event change (R1.2)

1. `POST events/query` asks for a date window over the visible calendars.
2. The server answers from stored occurrences, which cover 12 months back to 24 months ahead; beyond that it expands on demand.
3. A JavaScript calendar engine (EventCalendar or FullCalendar) draws the events and handles gestures. It sits behind cowlook's surface interface; an own scheduler replaces it only if G10 shows a clear win (D-110).
4. While a calendar is visible, the actor asks SOGo for changes every 90 seconds, otherwise every 10 minutes (D-25). Changes arrive through 5.4, steps 5 and 6.
5. A finished gesture or a saved form becomes one command with the object's version; for a series the client asks for the scope first. The client shows the change at once.
6. The server changes only the affected lines of the stored iCalendar object, writes it with a version check and reads it back, because SOGo rewrites what it stores (D-26).
7. Object, index and occurrences are committed together, and the answer contains the confirmed event.
8. SOGo mails invitations, updates, cancellations and replies; cowlook sends none (D-27, G4). When the user opens an invitation, a reply or a cancellation in mail, cowlook reads its calendar part, offers the answer or applies the change (D-111).

**Failures.** If the event changed elsewhere, the server applies the change again when it touches other fields; otherwise the user chooses. On SOGo the organiser is always the mailbox address, never an alias or a typed address.

**Detail:** 09, 5, 8, 9.3 and 10; U5, 7 to 10. Spikes: G4, G9, G10.

### 5.9 Reconnect

1. The client notices a broken stream, or silence for twice the ping interval of 20 seconds.
2. If API calls fail too, it shows "Connection lost", disables commands that write, and keeps lists and open messages readable. Typing in a draft continues.
3. It retries after 1 to 30 seconds, and at once when the network or the tab comes back.
4. The new stream starts with the state vector: one token per type and account. The client compares it with its own and asks its open queries again for every type that differs. Nothing is replayed (D-107).
5. A send whose answer was lost is repeated with the same operation id.
6. On the server the account stayed active for the linger of 10 minutes; after that the new stream activates it, and it continues from its checkpoints.

If only the stream fails, the visible tab asks for the state vector every 30 seconds (D-80).

**Detail:** 05, 6.3; 11, 5.6 and 12.4.

### 5.10 Sign-out and expiry

Sign-out:

1. The client warns if a message is still waiting to be sent, then calls `POST session/sign-out`. The server ends the session, closes its streams and expires the cookie; all tabs drop their state.
2. The browser is led through mailcow's sign-out as well and ends on the signed-out page (D-104; G2 tests how).
3. If it was the mailbox's last session, the actor closes its connections after the linger, and the broker deletes the app password. A waiting send keeps it until the message has left, at most 24 hours. Dovecot may accept a deleted password for up to five more minutes.

Expiry:

4. A session survives closing the browser, unless the user chose "this is a shared computer". It ends after 7 days without activity, where an open tab counts as activity, and after 30 days at the latest (D-104, Q32).
5. It also ends when the broker's hourly check finds the mailbox inactive or its password changed, or when the app password was deleted or switched off at mailcow; it is not re-created for a running session (D-103).
6. The next call gets 401 with the reason, and an opaque overlay covers the page. With unsaved input there is **no jump to sign-in**: "Sign in again" opens a new tab, and the old one keeps draft, form and upload list for 10 minutes and continues if the same person signs in (D-91).
7. Without unsaved input the client goes to the sign-in entry.

Cached data stays until retention removes it: bodies after 14 days without access, the whole cache 30 days after the last sign-in (D-50).

**Detail:** 03, 3.4 to 3.7 and 8.2; 11, 12.4; 06, 9.1. Spikes: G2, G3.

## 6. Variants and development

### 6.1 In-stack with mailcow (on demand)

In this variant cowlook's containers join mailcow's own Compose project. Users arrive signed in, because nginx verifies the mailcow session, and cowlook opens mailboxes with a Dovecot master credential instead of app passwords. The price is one credential for every mailbox, a shared origin and network, and dependence on mailcow internals. It is built only on request and not before R2 (D-57, D-118, Q53). Design: 02, 7; 03, 5 and 8.4.

### 6.2 Other back ends (R2, R3)

The same Compose project serves back ends of type `imap` (R2) and `graph` (R3). For `imap` a sign-in form checks the password against the IMAP server that the address domain selects. The password is encrypted with a key split between cookie and server (D-11, D-48). Microsoft accounts use OAuth redirects (D-29).

### 6.3 What all deployments share

- One image for amd64 and arm64. Behaviour follows from the declared back ends; there is no mode switch (D-02).
- Non-root, read-only root file system, no shell, no Docker socket (D-51; 12, 7.1).
- Plain HTTP on port 8080, never on a public address; health probes on a socket of the server's own user, not on a port (12, 7.2).
- The proxy must not buffer the event stream and should offer HTTP/2, because every open tab holds one stream (02, 3.4).

### 6.4 Development set-up

- **Container:** .NET SDK 11.0.100, Docker, no Node.js, no browser. Sources: `/workspaces/cowlook`; documentation: `/home/vscode/docs`; configuration and run-time data: `/opt/cowlook`; scratch files and corpora: the slow share `/home/vscode/cowlook`.
- **Services:** `scripts/dev-services.sh start`, which does not exist yet (WP-003), starts PostgreSQL (5432), pgAdmin (8081), Dovecot, an SMTP sink and a CalDAV server, optionally also a stub of mailcow's OAuth2 pages and API (12, 8.1).
- **Address:** `http://localhost:5000`. The launch profile must name the port, because the container presets 8080. In environment Development a switch permits the session cookie on plain HTTP (12, 8.2).
- **Back end:** daily work uses the sign-in form and a back end of type `imap`, which the server accepts before R2 in environment Development only (D-97).
- **mailcow rig:** sign-in, app passwords, sender permissions, Sieve chaining and SOGo need a real mailcow, with about 6 GiB of memory and not on the share, which has no symbolic links. G1 builds it.

Rules for coding sessions: `../coding/01-session-instructions.md` to `../coding/03-development-environment.md`.

## 7. Cross-cutting concepts

### 7.1 Rules and their owners

| Concept | Rule | Owner |
|---|---|---|
| Configuration | One commented JSON file, environment overrides, secrets as files. Everything is validated at start; the process refuses to start on an error and names the key. | 12, 3 to 6 |
| Errors | Every API error is a problem document with a code, never HTML. Three levels stay apart: a request fails; an account is in trouble while others continue; the session ends. | 05, 3.10; 04, 12.1; 11, 12 |
| Capability flags | The server computes them per account and calendar and enforces them itself; the client hides what is missing and never tests the back-end type. | 05, 3.11 and 5.2 |
| Logs, health, audit | JSON lines on standard output, never with secrets, subjects or content; liveness and readiness probes; an append-only audit log | 12, 7.3 to 7.6; 03, 12 |
| Time | The API names kind and zone of every time. Recurrences are expanded on the server; the client converts to the user's display zone. | 05, 3.5; 09, 6.2 and 8 |
| Language | English and German resources. The API returns codes, not sentences; text that both sides produce lives in `Cowlook.Text`. | D-41; 11, 11 |
| Upgrades | Every answer carries the server's build id; an old tab offers to reload. Cache tables may be dropped and rebuilt, durable tables change in compatible steps. | 11, 12.5; 12, 7.8; 06, 11 |
| mailcow releases | Interfaces cowlook relies on are listed and tested nightly. | 02, 2 and 8 |
| Restart, backup | Killing the process at any time is safe, and sessions survive. A send found in flight is examined, never blindly repeated. Durable data is dumped daily; losing the cache costs one synchronisation. | 12, 7.2 and 7.7; 07, 8.10 |

### 7.2 Budgets and numbers

| Quantity | Value | Status |
|---|---|---|
| First load | at most 4.5 MiB (Brotli), enforced in CI. An application with 34 library component types and no cowlook code needs about 3.4 MB, which leaves roughly 1.2 MiB for cowlook. | D-31; 11, 13.1; measured |
| Client start | interactive in 3 s cold, 1.5 s with cached files | Proposed; G12 |
| First synchronisation | 1 s, 3 s, 10 s as in 5.2 | estimate; G8 |
| IMAP connections | 1 watch and at most 2 work connections per active account; 400 per mailcow server, about 40 % of Dovecot's default limit | starting values; G8 |
| Calendar requests | 4 at once for all users together, because SOGo has 20 workers and each request costs mailcow a password check | starting value; G4, G8 |
| Database size | about 3.15 kB per message with indexes: 160 MB for 50,000 messages, 16 GB for 100 such mailboxes | measured with synthetic data; 06, 12.2 |
| Memory | 0.3 to 0.5 MB per active account in the server | estimate; G8 |

### 7.3 Technology and versions

Status: **spike** = code ran with it; **compiled** = restored and compiled with all others in the scratch solution of 4.3, but no code uses it yet; **looked up** = published in this version at the end of December 2026, not built or run here.

| Area | Technology | Version | Status |
|---|---|---|---|
| Platform | .NET SDK and ASP.NET Core Blazor WebAssembly client and server (MIT) | 11.0.100 and 11.0.1 | used by the preview |
| HTTP and browser tests | Microsoft.AspNetCore.Mvc.Testing (MIT), Microsoft.AspNetCore.OpenApi 11.0.1 (MIT), xunit.v3.mtp-v2 (Apache-2.0), Testcontainers.PostgreSql 4.17.0 (MIT), playwright-core and Playwright Noble image (Apache-2.0 for Playwright) | 11.0.1, 3.2.2, 1.66.1 | used in CI |
| Local protocol tests | pgAdmin, Dovecot with Pigeonhole, Postfix and Radicale | pgAdmin 9.11 and Debian bookworm-slim packages | separate development containers only |
| Runtime image | `mcr.microsoft.com/dotnet/aspnet:11.0-resolute-chiseled-extra` | 11.0 | spike |
| Database | PostgreSQL (Proposed; the version of the dev image) | 18.7 | spike: schema and statements of 06 |
| Data access | EF Core with its design package and the `dotnet-ef` tool (MIT); Npgsql provider (PostgreSQL licence) | 11.0.1; 11.0.0 | used by the preview |
| Mail protocols | MailKit, MimeKit.Core | 5.2.0 | compiled; G9 |
| Sanitising | HtmlSanitizer with AngleSharp and AngleSharp.Css | 11.0.103 with 1.11.3 and 1.6.1 | spike; no lower version allowed (D-45) |
| Recurrence, time zones | Ical.Net; NodaTime | 5.2.4 (or 6.0, prerelease 3); 3.3.7 | compiled (5.2.4); G9 decides |
| Components | Fluent UI Blazor | 5.1.0 | prior experiment. The preview uses original components and SVG icons (Q9) |
| Styles | AspNetCore.SassCompiler | 1.109.0 | spike |
| View models of forms | CommunityToolkit.Mvvm | 8.4.2 | compiled |
| Editor | RoosterJS; fallback Squire | 9.64.0; 2.4.11 | looked up; G11 |
| Calendar engine (R1.2) | EventCalendar or FullCalendar standard | 5.24.3; 7.2.0 | looked up; G10 decides |
| Microsoft tokens (R3) | MSAL.NET (`Microsoft.Identity.Client`) | 4.94.0 | compiled |
| Tests | xUnit v3 (`xunit.v3.mtp-v2`), bUnit; Testcontainers, Playwright | 3.2.2 (4.0.4 exists, not tried with bUnit), 2.16.3; 4.17.0, 1.66.1 | spike; compiled |
| mailcow, as read | mailcow-dockerized | commit 2dbcac6 of 2026-12-17 (Dovecot 2.3.21.1, SOGo 5.12.14) | read, not run |

Constraints: no Node.js in the build, JavaScript engines vendored with checksums (D-34, D-42), permissive licences only (D-52).

## 8. Releases

Decisions: D-03, D-77, D-100 to D-118. Milestones: `../plan/01-roadmap.md`.

| Release | Contains |
|---|---|
| **R1.0** Mail | Side-by-side deployment with broker, sign-in through mailcow, folders, reading, organising, search, view settings, dark mode, compose and sending from any permitted address, recipient suggestions, desktop and tablet; reading and answering on a phone as *should* (Q10). Security tests, backup and operator guide for this scope. A pilot can start here. |
| **R1.1** Rules | Rules, automatic replies, forwarding |
| **R1.2** Calendar | Day, work week, week, month and agenda; events and series; reminders; invitations and answers; *should:* agenda pane inside mail. Can be swapped with R1.1 (Q50). |
| After R1 (D-114) | Blocked and safe sender lists, categories, subscribed web calendars, opening colleagues' calendars, free/busy, "run rule now", mapped colours for dark message bodies |
| **R2** More servers | Generic IMAP, ManageSieve, CalDAV and CardDAV servers, sign-in form with split-key custody, several accounts per person (Q51). On demand: in-stack (D-118). |
| **R3** Microsoft | Microsoft 365 and Outlook.com through Graph: mail, sending, rules, calendar; *should:* shared mailboxes |
| Later | Split view, classic ribbon, encryption of the blob cache |

R1 serves one mailcow server and one account per user. Contracts and provider interfaces support several accounts and providers from the start.

## 9. Deliberately not built

- A CalDAV, CardDAV or ActiveSync server (D-01); a password database, user management or administration UI (REQ-AUTH-01, REQ-AUTH-03).
- JMAP compliance, a SignalR-centred API, API access for other programs or origins (D-28, D-49, D-89).
- A second database or search engine, a local index of message bodies (D-23), several server instances (A9.7), offline use.
- Prerendering, ahead-of-time compilation, a second component suite, a generated API client (D-30 to D-32, D-37).
- A merged view of all inboxes (D-03); rules executed by cowlook for accounts without server rules (D-22); translation of foreign Sieve scripts into rules (D-109).
- Synchronisation while nobody is signed in, unless the operator enables it (D-16, D-60).
- Changes to files that mailcow tracks (D-05), access to SOGo's database (D-25), submission without authentication (D-19).

## 10. Acceptance criteria

1. The commands of 4.3 with the changes of 4.4 produce a solution that builds without warnings on SDK 11.0.1xx without a workload.
2. A test fails when a project reference violates 4.2.
3. In an end-to-end run the browser sends requests only to cowlook's origin and, during sign-in and sign-out, to mailcow. No response contains a mail credential, app password, API key or token.
4. The server process can read neither the API key nor the client secret. The broker refuses every request for a mailbox that has not just signed in or is not on its list.
5. Every error under the API prefix is a problem document. An invalid configuration file makes the process exit with a non-zero code and a message that names the key.
6. A mailcow user reaches the mailbox without typing a password into cowlook. An inactive mailbox and one with a forced password change are refused.
7. After an account's last session, its linger and its pending sends have ended, mailcow lists no app password of this cowlook instance for that mailbox; after a killed process the clean-up reaches the same state.
8. A password changed at mailcow ends all cowlook sessions of that mailbox within about an hour; so does deleting the app password, at the next refused login.
9. A user with a domain-wide permission sends from an address that was never set up; a user without it is refused before the message is lost.
10. With all capability flags off, the client shows neither rules nor a free-form From field, and the server answers the corresponding calls with `unsupported-by-account`.
11. A provider that fails on every call for one account interrupts no other account, and readiness stays positive.
12. Killing the process during a synchronisation batch leaves no duplicate rows and a checkpoint that matches the data. A submission killed after its message data had started is shown as unknown and is not sent again.
13. With all events dropped for 30 seconds, one comparison of the state vector brings the client to the server's state. A send repeated with the same operation id is executed once.
14. A session that ends while a draft has unsaved text loses none of it, if the same person signs in again within 10 minutes.
15. mailcow's `update.sh` changes nothing in cowlook's Compose project, and cowlook works afterwards.
16. The first load stays within 4.5 MiB (Brotli). On a rig mailbox of 50,000 messages the first window is available within 1 s of the accepted sign-in (provisional until G8).
17. Each flow of section 5 has an automated end-to-end test in the delivery that contains it, failure cases included.
18. No log line of an end-to-end run contains a password, key, token, subject or message text.

## 11. Open issues

1. **Broker (D-102).** Not decided: its place in the solution (Proposed in 3.1), protocol and authentication between server and broker, where it keeps its list, and whether sender permissions are read through it (assumed in 2.3).
2. **Provisional decisions.** D-10 (G2, G3), D-25 and D-27 (G4), D-34 (G11), D-109 (G7) and D-110 (G10) may change details of the flows. Only a failure of G2 or G3 changes the default deployment (stop rule in the roadmap, M0).
3. **Numbers.** Most budgets of 7.2 are estimates, partly made for a cowlook on mailcow's own network. G8 replaces them.
4. **Versions (O-13 in 06).** The packages of 7.3 compile together. EF Core and Npgsql run with composite keys, `jsonb` maps and array parameters since WP-102; column-list `SET NULL` and `unnest` batches are not tested. Not tested: MailKit on the synchronisation paths of 04 (G9).
5. **Test projects.** D-54 does not name them. Today `Cowlook.Tests` holds everything that needs no container, architecture tests included, and `Cowlook.Integration.Tests` everything that needs PostgreSQL. Proposed for later: `<project>.Tests` for unit and component tests, plus `Cowlook.Architecture.Tests`, `Cowlook.Integration.Tests` and `Cowlook.EndToEnd.Tests`.

Document 12 cites O-12 of an earlier version; it is settled (D-97). Owner questions that touch this overview: Q12, Q32, Q50, Q51, Q53 and Q54 in `../plan/06-open-questions.md`.
