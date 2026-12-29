# 14 - Platform architecture on .NET 11: Blazor WebAssembly + ASP.NET Core host

> cowlook research report | 2026-12-26 | status: draft, not yet cross-verified

Scope: project shape, authentication plumbing, hosting behind nginx, WASM runtime concerns, client state and API client, server API tooling, real-time transport, configuration, styling, testing, dev environment, container build. Evidence pointers: `[U..]` = URL in section 6 (all accessed 2026-12-26), `[S..]` = build spike under `/home/vscode/cowlook/tmp/platform/spike/`, `repo/path:line` = cloned reference source. "Verified" means measured in the spike today; UNVERIFIED means not checked empirically.

## 1. Executive summary

- **Shape:** use the **Blazor Web App** template (ASP.NET Core host + `.Client`), global `InteractiveWebAssembly`, **prerendering off**, plus one static-SSR sign-in page. A standalone WASM app loses the dynamic `<base href>`, the CSP nonce, server-side auth-state hand-over and the server-rendered sign-in page. Template builds and publishes cleanly on SDK 11.0.100 with no workload [S1].
- **.NET 11 is STS but ends support on 2028-11-14, the same day as .NET 10 LTS** [U37]; packages are at 11.0.1 (2026-12-08) [U36]. No lifetime penalty for choosing 11.
- **Auth = cookie BFF.** A custom sign-in endpoint validates against the configured mail server and issues an HttpOnly cookie; credentials stay server-side; `AddAuthenticationStateSerialization` hands identity to the WASM client (verified to work without prerendering) [S3]. Cookie auth answers JSON endpoints with 401 instead of a redirect since .NET 10 [U8].
- **CSRF needs one explicit step.** .NET 11 injects a Fetch-Metadata CSRF middleware automatically, but it only protects form endpoints; a cross-site JSON POST with a valid cookie returned 200 in the spike. An endpoint filter calling `ICsrfProtection.ValidateAsync` closed the gap (403) [S3][U7].
- **Sub-path hosting works** with the new `<BasePath />` component and either `UsePathBase` (prefix kept) or `X-Forwarded-Prefix` (prefix stripped): base href, redirects, cookie path, static assets, SSE and WebSocket upgrade all verified through a real nginx [S3][S5].
- **Template trap:** the default `UseStatusCodePagesWithReExecute("/not-found")` turns API 401s into HTML bodies and a SignalR negotiate 401 into HTTP 500. Scope it to page requests [S3].
- **Download size:** untouched template 2.42 MiB Brotli; with auth + JSON client 2.57 MiB; SSE client +11 kB; SignalR client +190 kB; Fluent UI v5 with one component +151 kB wasm plus 103 kB JS/CSS [S1][S3]. Proposed budget: 4.5 MiB Brotli first load.
- **WASM runtime limits:** Mono interpreter + Jiterpreter by default; AOT and runtime relinking need the `wasm-tools` workload (not installed); multithreading is still an experiment [U18]; assembly lazy loading in a Blazor Web App is an open feature request [U17]. Plan v1 without all four.
- **Real-time: Server-Sent Events** (built into the framework on both ends, resumable with `Last-Event-ID`, described in OpenAPI 3.2) rather than SignalR; keep SignalR as an option behind a client abstraction.
- **Server API:** minimal APIs with route groups, `AddValidation`, ProblemDetails, built-in OpenAPI (3.2 by default in .NET 11), rate limiter. Output caching is unsuitable for authenticated blobs; use HTTP validators and immutable private URLs.
- **Configuration:** JSON-with-comments files plus environment overrides (`Cowlook__...`), back ends as a dictionary keyed by id (not an array), validated at startup; topology changes need a restart.
- **Tooling verified without Node.js:** SCSS through `AspNetCore.SassCompiler` (bundled Dart Sass), xUnit v3 + bUnit + `WebApplicationFactory`, SDK container publishing onto `aspnet:11.0-resolute-chiseled-extra` (non-root UID 1654, runs with a read-only root filesystem) [S3][S4]. Playwright supports Ubuntu 26.04 but the dev container has no browser and none of the required system libraries.

## 2. Findings

### 2.1 Project shape and solution layout

Installed templates (`dotnet new list`): `blazor` (Blazor Web App), `blazorwasm` (standalone), and two that are new in .NET 11, `blazorwebworker` and `blazorwasm-servicedefaults` [U1]. `dotnet new blazor` defaults (from `dotnet new blazor --help`): `--interactivity Server`, `--auth None`, per-page interactivity, HTTPS on; auth choices are only `None|Individual`.

What `dotnet new blazor -int WebAssembly -ai` generates on .NET 11 [S1]:

- Server project (`Microsoft.NET.Sdk.Web`) referencing `Microsoft.AspNetCore.Components.WebAssembly.Server` 11.0.0, and `X.Client` (`Microsoft.NET.Sdk.BlazorWebAssembly`); a classic `.sln` (although `dotnet new sln` now defaults to `.slnx`).
- `App.razor` uses `<BasePath />`, `<ResourcePreloader />`, `<ImportMap />`, `@Assets[...]` and `<Routes @rendermode="InteractiveWebAssembly" />`; prerendering is on.
- `Program.cs`: `MapStaticAssets()`, `MapRazorComponents<App>().AddInteractiveWebAssemblyRenderMode()`, `UseStatusCodePagesWithReExecute("/not-found", ...)`. There is no `UseAntiforgery()` and no `UseWebAssemblyDebugging()` call any more.

| Criterion | Blazor Web App (host + `.Client`) | Standalone WASM + separate API host |
|---|---|---|
| `<base href>` under a sub-path | computed per request by `<BasePath />` [U10], verified [S3] | static `index.html`; must be rewritten per deployment |
| CSP nonce for the inline import map | per request (`<ImportMap nonce>`), verified [S3] | not possible in a static file; hash only |
| Auth state to the client | built-in serialisation [U5] | hand-written provider + extra request |
| Sign-in page before WASM loads | static SSR page in the same app | separate static page or wait for WASM |
| Server culture to client | built in for .NET 11 [U15] | manual |
| PWA template | none (manual manifest + worker) | `--pwa` |
| Deployables | one | one or two, CORS if split |

Prerendering: keep it **off** (`new InteractiveWebAssemblyRenderMode(prerender: false)` on `HeadOutlet` and `Routes`). Microsoft documents this exact mode including a loading indicator [U23]. With prerendering on, every client service needs a server implementation, components render twice, and state must be persisted across the hand-over; a signed-in mail client gains nothing from server-rendered first paint.

### 2.2 Authentication plumbing

Building blocks that exist in the framework:

- Server: `.AddAuthenticationStateSerialization()`; client: `AddAuthorizationCore()`, `AddCascadingAuthenticationState()`, `AddAuthenticationStateDeserialization()` [S2][U5]. Only name and role claims are serialised unless `SerializeAllClaims = true`; "The authentication state is fixed for the lifetime of the WebAssembly application" [U6].
- Static-SSR pages inside a globally interactive app: `[ExcludeFromInteractiveRouting]` plus `HttpContext.AcceptsInteractiveRouting()` in `App.razor` [U22][S2].
- Cookie auth returns 401/403 on endpoints carrying API metadata; `MapGroup("/api").DisableCookieRedirect()` covers non-JSON endpoints such as blobs [U8].
- `ValidatePrincipal`, sliding and absolute expiry [U9]; `CookieAuthenticationOptions.SessionStore` (`ITicketStore`) for server-side tickets (confirmed in the installed 11.0.0 reference pack).
- SignalR: `CloseOnAuthenticationExpiration`, and new in .NET 11 `EnableAuthenticationRefresh` with a `/refresh` endpoint next to `/negotiate` [U21].
- Automatic CSRF middleware: evaluates `Sec-Fetch-Site`/`Origin` on unsafe methods for endpoints with antiforgery metadata; "an endpoint that doesn't read form data—such as a JSON API that binds its body from JSON—isn't rejected automatically, even on a cross-origin request" [U7].

Spike results [S3] (curl against the published app):

| Check | Result |
|---|---|
| Anonymous `[Authorize]` page | 302 to `login?ReturnUrl=...` |
| Anonymous JSON endpoint | 401 with a `Location` header, no redirect |
| Cross-site form POST to sign-in, no token, no `UseAntiforgery()` | 400 |
| Cookie (as configured in the spike) | `path=<PathBase>; samesite=strict; httponly`, about 500 bytes |
| Auth state with `prerender: false` | `__internal__AuthenticationState` present in `<!--Blazor-WebAssembly-Component-State-->`; all claims exposed when `SerializeAllClaims` is set |
| Cross-site JSON POST with cookie, defaults | 200 |
| Same with `ICsrfProtection` filter | cross-site 403, same-site sibling origin 403, same-origin 200, no browser headers 200 |
| `Results.LocalRedirect("https://evil.example/")` | exception, HTTP 500 (use `RedirectHttpResult.IsLocalUrl` first) |
| Fixed-window limiter on sign-in | 429 |
| SignalR negotiate | 200 with cookie, 401 without |

Where credentials live: two models exist in prior art. Roundcube keeps the password encrypted in the server session (`roundcubemail/program/include/rcmail.php:851`: `$_SESSION['password'] = $this->encrypt($password);`). Nextcloud Mail persists it encrypted in the database (`nextcloud-mail/lib/Service/SetupService.php:102`). Only the second allows background sync while the user is signed out.

### 2.3 Sub-path hosting, compression, caching, CSP

Verified behaviour [S3][S5]:

| Scenario | `<base href>` | Redirect `Location` | Cookie path |
|---|---|---|---|
| `UsePathBase("/mail")`, proxy keeps the prefix | `/mail/` | `https://host/mail/login?...` | `/mail` |
| Proxy strips the prefix and sends `X-Forwarded-Prefix: /webmail` | `/webmail/` | `https://host/webmail/login?...` | `/webmail` |
| No prefix | `/` | root | `/` |

- Forwarded headers are off until configured; trusted proxies default to loopback only [U11]. Inside mailcow the proxy is another container on `172.22.1.0/24` and `fd4d:6169:6c63:6f77::/64` (`mailcow-dockerized/docker-compose.yml:97-98`), so the trusted networks must be set. Use `ForwardedHeadersOptions.KnownIPNetworks`: the 11.0.0 reference pack marks `KnownNetworks` "Obsolete, please use KnownIPNetworks instead", although the docs page still shows the old name. `ASPNETCORE_FORWARDEDHEADERS_ENABLED` skips the trust list [U11] and should not be used.
- `UseRouting()` must come after `UsePathBase()` [U10]; links and API URLs must be base-relative (no leading slash) [U10].
- mailcow nginx: `http2 on` (`data/conf/nginx/templates/nginx.conf.j2:103`), gzip for JSON/CSS/JS (`sites-default.conf.j2:28-37`), location-level include `site.*.custom` (`sites-default.conf.j2:304`), http-level include `conf.d/*.conf` (`nginx.conf.j2:208`), SOGo proxied with `proxy_read_timeout 3600` and no Upgrade headers (`sites-default.conf.j2:219-273`).
- `MapStaticAssets` serves build-time Brotli/gzip variants with content negotiation; fingerprinted URLs get `Cache-Control: max-age=31536000, immutable`, others `no-cache` with an ETag [S1]. This passed through nginx unchanged [S5].
- The HTML shell carries serialised auth state and is sent without any `Cache-Control` header [S3].
- CSP: Microsoft's .NET 11 baseline is `script-src 'self' 'wasm-unsafe-eval'` plus a nonce or hash for the inline import map; `frame-ancestors` cannot be set by meta tag [U12]. .NET 11 made `Virtualize` and the template nav menu CSP-clean [U1]. No CSP guidance was found in the Fluent UI Blazor v5 repository (search for "Content-Security-Policy" and "CSP"); 99 `.razor` files under `src/Core/Components` bind a `style`/`Style` attribute and one script creates a `<style>` element (`fluentui-blazor/src/Core.Scripts/src/Utilities/Attributes.ts:76`); the other scripts use constructable stylesheets (`FluentUIStyles.ts:89-91`).
- SSE through nginx 1.30 arrived event by event (1 s spacing) with default proxy buffering and with `X-Accel-Buffering: no`; ASP.NET Core sends `Content-Encoding: identity` on the stream [S5].

### 2.4 WASM runtime concerns

| Topic | Finding |
|---|---|
| Runtime | The spike restored `microsoft.netcore.app.runtime.mono.browser-wasm` 11.0.0: Mono, IL interpreter plus Jiterpreter [U13][S1]. .NET 11 also advances CoreCLR-on-WASM [U4], but that is not what the Blazor SDK used here. |
| Client options from the server | `WithBrowserOptions` is new in .NET 11 and "has known issues" (dotnet/aspnetcore #70510) [U23]; avoid it for now. |
| Trimming | Blazor default is `partial`: framework and `IsTrimmable` libraries only; "Full trimming isn't supported" [U25]. |
| AOT | publish only, needs `wasm-tools`; "most AOT-compiled apps are about twice the size" [U13]. Relinking also needs the workload [U14]. |
| Threads | "Multi-threading experiment ... currently disabled by default. It requires a unique build of the runtime"; JS interop main-thread only; needs COOP/COEP headers [U18]. |
| Web worker | `blazorwebworker` boots a second runtime in a Worker and calls `[JSExport]` methods with primitive or string arguments only [S6]. |
| Memory | "Recommended size ... between 256MB and 512MB ... Using more than 2GB is experimental" [U18]; iOS Safari may need `EmccMaximumHeapSize`, which requires relinking [U40]. |
| Lazy loading | documented for "Blazor WebAssembly apps" [U16]; Blazor Web App support is an open backlog item [U17]. At publish level the item is honoured: the assembly appears under `lazyAssembly` in the boot config [S3]. Browser behaviour UNVERIFIED. |
| ICU | shards: `icudt_EFIGS` (en-*, fr-FR, es-ES, it-IT, de-DE) 154 kB Brotli, `icudt_no_CJK` 239 kB, `icudt_CJK` 260 kB; chosen by app culture or pinned with `BlazorIcuDataFileName` [U15][S1]. |
| Time zones | included unless `InvariantTimezone` is set [U15]. |
| Culture | server culture flows to the client when the server calls `AddLocalization` (.NET 11) [U15]; switching language needs a reload. `IStringLocalizer` is supported, `IHtmlLocalizer` is not [U15]. |
| Lists | `Virtualize` measures real item heights, has `ItemsProvider`, `InitialItemIndex`, `ScrollToItemAsync`, `AnchorMode` [U24][U1]. |
| Hot reload | `WasmEnableHotReload` is on for Debug [U19]; the dev container sets `DOTNET_USE_POLLING_FILE_WATCHER=true`. |
| Debugging | client-side C# debugging: "Debug in non-local scenarios (for example, WSL or Codespaces)" is listed as unsupported [U19]. The dev container runs on WSL2 and ships the `blazorwasm-companion` extension; whether that combination works is UNVERIFIED. |
| HTTP streaming | response streaming is the default since .NET 10 [U2]; `SseParser` over `HttpClient` compiled and published for WASM [S3]. |

Size measurements (Release publish, startup set = all `.wasm` + `dotnet*.js` + `blazor.web.js` + EFIGS ICU, Brotli) [S1][S3]:

| Variant | Brotli | Delta |
|---|---|---|
| Untouched template | 2,540,625 B (2.42 MiB) | - |
| Spike: auth state + `HttpClient` JSON + contracts | 2,692,084 B (2.57 MiB) | +151 kB |
| + SSE client (`SseParser`) | 2,703,751 B | +11.7 kB |
| + `Microsoft.AspNetCore.SignalR.Client` 11.0.1 | 2,894,193 B | +190 kB, 14 assemblies |
| + Fluent UI v5, one button | 3,045,094 B | +151 kB, plus 89 kB JS and 14 kB CSS outside `_framework` |

### 2.5 Client state and typed API client

| Option | Status [U36] | Fit |
|---|---|---|
| Plain stores (immutable state record + change event per feature) | no dependency | trim-safe, fine-grained notifications for virtualised lists, testable without a renderer; needs team discipline |
| Fluxor 6.11.0 | 2026-08-03 | predictable and has DevTools, but reflection-based discovery at startup and an action class per event; store-wide notifications need selectors (characterisation from memory, not re-read) |
| CommunityToolkit.Mvvm 8.4.2 | 2026-03-25 | source-generated, good for form-like screens (compose, rule editor, settings); needs a small base component to bridge `PropertyChanged` |

| API client option | Status | Fit |
|---|---|---|
| Shared contracts + hand-written typed `HttpClient` | in box | full control over streaming, cancellation, SSE; source-generated JSON; drift risk covered by tests |
| Refit 18.2.1 | 2026-12-11 | less code; runtime reflection over interfaces (from memory) |
| Kiota 2.2.0 / NSwag 14.8.0 | 2026-11 | duplicates DTOs that both ends already share; useful later for third-party clients |

A shared `JsonSerializerContext` in the contracts assembly worked on both sides, and `AddValidation()` validated a DTO declared in another assembly (400 `application/problem+json`) [S3]. Error keys use the CLR property name (`Text`), not the JSON name.

### 2.6 Server API tooling

- "Minimal APIs are the recommended approach for building HTTP APIs" [U26].
- Built-in OpenAPI emitted `openapi: 3.2.0`, an `itemSchema` for the SSE endpoint and a `servers` entry containing the path base [S3]. `[StringLength]` on a record parameter did not appear as `maxLength`.
- Validation: `AddValidation()` endpoint filter, async validators and localisation in .NET 11 [U1][U2].
- Rate limiting: built-in middleware; `Retry-After` metadata corrected in .NET 11 [U1].
- Output caching default policy: "Responses to authenticated requests aren't cached" [U27].
- File results handle `ETag`, `If-None-Match` and range requests when `entityTag`/`enableRangeProcessing` are set [U20].
- Versioning: `Asp.Versioning.Http` 10.2.3 (2026-08-22) [U36].
- Response compression gained zstd in .NET 11 [U1]; behind mailcow nginx JSON is already gzipped by the proxy.
- Options: `IAsyncStartupValidator` is new in .NET 11 [U3].
- Background work: hosted services (`BackgroundService`) run inside the web host. An unhandled exception in one stops the host by default (`HostOptions.BackgroundServiceExceptionBehavior`: "Defaults to StopHost", 11.0.0 reference pack docs) and shutdown is bounded by `HostOptions.ShutdownTimeout`, so each per-account sync loop needs its own supervision and back-off.

### 2.7 Real-time transport, PWA and Web Push

| | SSE | SignalR |
|---|---|---|
| Server | `TypedResults.ServerSentEvents`, `SseItem<T>` in box [U20] | `MapHub` in box |
| WASM client | `HttpClient` + `System.Net.ServerSentEvents` in the base framework, +11.7 kB [S3] | extra package, +190 kB [S3] |
| Direction | server to client | both |
| Resume | `Last-Event-ID` maps onto a sync cursor | stateful reconnect for short gaps; cursor logic still needed |
| Proxy | plain HTTP GET; no Upgrade headers | WebSocket needs Upgrade/Connection headers (verified 101 through nginx [S5]); falls back to SSE/long polling |
| Auth | cookie on a GET | cookie on negotiate; expiry/refresh options [U21] |
| API documentation | described in OpenAPI 3.2 [S3] | outside OpenAPI |
| Limits | six connections per origin on HTTP/1.1 only; mailcow nginx serves HTTP/2 | none comparable |

PWA: the template option exists only for standalone apps; a Blazor Web App needs a hand-written manifest and service worker. Push is "independent of Blazor WebAssembly" [U33]. Libraries: `WebPush` 1.0.13 (2026-04-28), `Lib.Net.Http.WebPush` 3.3.1 (2025-03-09) [U36]. Web Push needs outbound HTTPS from the server to the browser vendors' push services and, on iOS, an installed PWA (from memory, UNVERIFIED).

### 2.8 Configuration

- Default provider order: `appsettings.json`, `appsettings.{Environment}.json`, user secrets, environment variables, command line; `__` replaces `:` in variable names; JSON files allow comments and reload on change [U28].
- "Some file systems, such as Docker containers and network shares, may not reliably send change notifications" [U29].
- Arrays from several sources are merged by index and "values can be unexpectedly overwritten" [U28].
- `NetEscapades.Configuration.Yaml` 3.1.0 was last published 2023-04-27; `YamlDotNet` 18.1.2 is current [U36].
- Data Protection keys are not persisted in a container by default (startup warning observed [S1]); `PersistKeysToFileSystem` or `PersistKeysToDbContext` fix that, and keys are then not encrypted at rest unless `ProtectKeysWith*` is used [U30].

### 2.9 Styling without Node.js

`AspNetCore.SassCompiler` 1.109.0 (2026-12-09) is "without node": an MSBuild task with bundled Dart Sass for linux-x64, linux-arm64, macOS and win-x64 [U34]. Verified [S4]: `Styles/app.scss` compiled to `wwwroot/css/app.css` and `MessageItem.razor.scss` to `MessageItem.razor.css`, which Blazor CSS isolation then scoped (`.item[b-jfmlg7h26a]`); build 7 s. Its watcher is "not supported for Blazor WebAssembly projects" nor inside Docker [U34]. Alternatives: `DartSassBuilder` 1.1.0 (2024-02), `LibSassBuilder` 3.0.0 (2022, LibSass is dead) [U36]. The dev container also ships the Live Sass Compiler editor extension (`/workspaces/cowlook/.devcontainer/devcontainer.json`).

### 2.10 Testing and dev environment

- `dotnet new xunit` still defaults to v2; `--xunit-version v3` generates an MTP project referencing `xunit.v3.mtp-v2` 3.2.2, while `xunit.v3` 4.0.4 is current [S3][U36].
- Verified in one project [S3]: bUnit 2.16.3 component test, `WebApplicationFactory<Program>` (11.0.1) tests without `public partial class Program`, cookie sign-in through the test client; 3 tests in 1 s. Trap: `Bunit.TestContext` and `Xunit.TestContext` collide.
- `WebApplicationFactory.UseKestrel()`/`StartServer()` exist in 11.0.1, so browser tests can drive the in-process host on a real port.
- Playwright .NET 1.66.1 supports "Ubuntu 22.04 / 24.04 / 26.04" [U35]. The dev container (Ubuntu 26.04.1) has `pwsh` and passwordless sudo, but no browser and none of the Chromium libraries (`libnss3`, `libgbm`, ... absent). A Playwright server container can be used instead (`ConnectAsync("ws://...")`) [U35].
- Docker 29.10.2 with buildx and compose v2 works inside the dev container. Images available: `postgres:18.7`, `dpage/pgadmin4:9.20`, `dovecot/dovecot:2.3.21.1` (same version as mailcow), `stalwartlabs/stalwart`, `tomsquest/docker-radicale:3.9`, `greenmail/standalone:2.1.19`.
- `scripts/dev-services.sh` is referenced by the dev container's `postStartCommand` but does not exist yet. The dev container sets `UseSharedCompilation=false`.
- Containers: `dotnet publish /t:PublishContainer -p:ContainerFamily=resolute-chiseled-extra` built in 29 s; image runs as UID 1654 on port 8080 and started with `--read-only --tmpfs /tmp` [S3]. Multi-arch verified: with `RuntimeIdentifiers` and `ContainerRuntimeIdentifiers` set to `linux-x64;linux-arm64` in the server project file, the SDK built both images and an image index in 35 s on x64 without emulation [S3]. Passing those properties on the command line fails with NETSDK1083 because global properties leak into the WASM client project. No `RUN` steps are possible [U31]. The chiseled image has no shell (`docker exec id` fails). The Release publish contains a 7.1 MB `BlazorDebugProxy` folder.
- Aspire is at 17.0.2 [U36]; its templates are not installed.

### 2.11 Build spike

Environment: SDK 11.0.100, no workloads, 16 cores, CIFS share, `UseSharedCompilation=false`.

| Step | Time |
|---|---|
| `dotnet new blazor -int WebAssembly -ai` + restore | 4 s + 5 s |
| Cold Debug build / no-change rebuild | 22 s / 3.9 s |
| Release publish (trimming, Brotli) | 43 s cold, 8-29 s incremental |
| Four-project spike solution build | 23 s |
| Test project build / run | 17 s / 1.6 s |
| Container image | 29 s single-arch, 35 s x64 + arm64 |

No file-locking, symlink or permission errors occurred on the share. Problems found were all in my own usage or in template defaults (listed in 2.2, 2.3, 2.10). One operational note: a background `cd dir && dotnet app &` records the subshell PID, not the `dotnet` PID.

## 3. Implications and recommendations for cowlook

### 3.1 Project shape

```
dotnet new sln -n cowlook                      # .slnx
dotnet new blazor -n Cowlook -o src --interactivity WebAssembly --all-interactive --empty
# then: delete src/Cowlook.sln, rename src/Cowlook -> src/Cowlook.Server, set prerender: false in App.razor
```

The rename also changes the scoped-CSS bundle name referenced in `App.razor` (`@Assets["Cowlook.styles.css"]` follows the server assembly name).

| Project | Kind | Content |
|---|---|---|
| `Cowlook.Contracts` | class library, `IsTrimmable` | DTOs, event contracts, route constants, `JsonSerializerContext` |
| `Cowlook.Client` | BlazorWebAssembly | WASM composition root, routes, shell |
| `Cowlook.Client.Core` | class library | API client, stores, view models, event-stream client (no Razor, testable on CoreCLR) |
| `Cowlook.UI` | Razor class library | design tokens (SCSS), generic components, Fluent wrappers |
| `Cowlook.UI.Mail`, `.Calendar`, `.Settings` | Razor class libraries | feature modules; Calendar and Settings are lazy-load candidates |
| `Cowlook.Server` | web host | endpoints, auth, SSE, static sign-in page |
| `Cowlook.Core` | class library | domain, provider abstractions, sync engine |
| `Cowlook.Persistence` | class library | EF Core + PostgreSQL |
| `Cowlook.Providers.Imap`, `.Sieve`, `.Dav`, `.Graph`, `.Mailcow` | class libraries | protocol adapters |
| `tests/*` | xUnit v3 | Core, Client (bUnit), Server (`WebApplicationFactory`), Integration (Testcontainers), E2E (Playwright) |

Add `Directory.Build.props`, central package management, `global.json` pinning SDK 11.0.1xx, and pin ASP.NET Core packages to 11.0.1 (the template writes 11.0.0).

Keep every `@page` route in `Cowlook.Client` as a thin shell that renders feature components. A Blazor Web App needs routable assemblies registered twice (server `AddAdditionalAssemblies`, client `Router`), and dotnet/aspnetcore #58811 lists this as a known rough edge [U17]; one routing assembly avoids it. A shell can later load its feature assembly with `LazyAssemblyLoader` and render it through `DynamicComponent`, which does not depend on router-level lazy loading (UNVERIFIED in a browser).

### 3.2 Authentication design

1. `/login` is a static-SSR page posting a form to `POST auth/login`. The endpoint resolves the back end (single back end, domain map, or selector), authenticates against it (IMAP), creates a session row and calls `SignInAsync`.
2. Cookie: HttpOnly, Secure, path = path base, **SameSite=Lax** (Strict breaks arriving from external links and complicates OIDC return; reasoning from memory), sliding idle timeout plus absolute lifetime. Claims: subject, session id, display name. Never a secret, because serialised claims reach the browser.
3. Credentials: an `ICredentialVault` with a persisted mode (Data Protection, key ring on a volume separate from the database) and a session-only mode. Persisted mode is required for sync while signed out.
4. Session validity: check the session id in `ValidatePrincipal` against the session table (short cache); this gives revocation and "sign out everywhere" without a custom ticket store.
5. Every sign-in method ends in the same cookie: password pass-through endpoint; one `OpenIdConnect` scheme per configured Microsoft back end with its own callback path; a trusted-proxy (session bridge) endpoint for the mailcow UI, accepted only from the configured proxy networks. The topic 02 draft finds that a plain login form cannot serve mailcow mailboxes with 2FA or an external identity provider, so for the mailcow baseline the session bridge is a first-class scheme, not an extra; the cookie model is the same either way.
6. API group: `RequireAuthorization().DisableCookieRedirect()` plus the `ICsrfProtection` filter on unsafe methods; no CORS policy.
7. Expiry while the app is open: the API returns 401 with a problem type; a client `DelegatingHandler` opens an in-place re-authentication dialog that posts to `auth/reauthenticate`, so compose state survives. Cold starts redirect to `/login`. A back end whose stored credential stops working is flagged per account without ending the cowlook session.
8. Add `Cache-Control: no-store` to HTML responses.

### 3.3 Hosting

Pipeline order that worked in the spike: `UseForwardedHeaders` (trusted networks from configuration) -> `UsePathBase` -> security headers and CSP nonce -> `UseWhen(not /api, not event stream) { UseStatusCodePagesWithReExecute }` -> `UseRouting` -> `UseRateLimiter` -> `UseAuthentication` -> `UseAuthorization` -> endpoints.

Support both proxy styles with one setting (`PathBase`, or trust `X-Forwarded-Prefix`). Proxy block as tested [S5]:

```nginx
location ^~ /cowlook/ {
    proxy_pass http://cowlook:8080;          # prefix kept
    proxy_http_version 1.1;
    proxy_set_header Host $http_host;
    proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
    proxy_set_header X-Forwarded-Proto https;
    proxy_read_timeout 3600;
}
```

Starting CSP (browser validation pending): `default-src 'self'; base-uri 'self'; object-src 'none'; frame-ancestors 'none'; form-action 'self'; script-src 'self' 'wasm-unsafe-eval' 'nonce-{n}'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; connect-src 'self'`. The `style-src` relaxation is forced by Fluent UI inline styles; try `style-src-elem`/`style-src-attr` to narrow it.

Two template lines do not fit a container behind a TLS-terminating proxy: `UseHttpsRedirection()` logged "Failed to determine the https port for redirect" in the spike, and `UseHsts()` duplicates the header mailcow nginx already sends (`sites-default.conf.j2:15`). Make both configuration-controlled and off by default in the image. Align Kestrel's request body limit and the proxy's `client_max_body_size` with the mail size limit for attachment uploads.

### 3.4 WASM runtime

- No AOT, no relinking, no threads in v1; this keeps CI free of the `wasm-tools` workload. Revisit with profiles.
- Budget: 4.5 MiB Brotli first load, enforced by a publish-size check in CI. For scale: the topic 13 draft measured 3.92 MB Brotli for a spike using 34 Fluent component types. Proposed time targets, not yet measurable here (no browser): interactive within 3 s on a cold desktop load over broadband and within 1.5 s from cache.
- Keep bulk data out of WASM memory: attachments and inline images load through browser-native URLs; lists use `Virtualize` with `ItemsProvider`; message bodies in a bounded cache.
- Split Calendar and Settings into their own assemblies now; switch on lazy loading only after a browser test.
- Pin `BlazorIcuDataFileName=icudt_no_CJK.dat` (+85 kB) if regional formats beyond en/de-DE are wanted; keep time zone data.
- RESX with `IStringLocalizer` in the UI libraries; culture chosen on the server from the user's setting and handed to the client; add a test that every key exists in `en` and `de`.
- JS interop: `IJSRuntime` with collocated ES modules by default; `[JSImport]` only for hot synchronous paths. Plain JavaScript with JSDoc, since there is no Node/TypeScript toolchain.
- `ErrorBoundary` around each pane; client errors posted to a rate-limited log endpoint.

### 3.5 State, API client, server API

- **State:** feature stores in `Cowlook.Client.Core` as the default; CommunityToolkit.Mvvm allowed for form-like screens; no Fluxor.
- **API client:** shared contracts and hand-written typed clients with source-generated JSON; publish the OpenAPI document as a build artifact and test the clients against the in-process host.
- **Server:** minimal APIs under `/api/v1` grouped per area; `AddValidation`, ProblemDetails, rate limits on sign-in and send; blobs via `TypedResults.File/Stream` with ETag, `Cache-Control: private, max-age=31536000, immutable` and range support; no output caching. The URL prefix is enough versioning while the only client ships in the same image; add `Asp.Versioning` when a second version exists. Add a build id header so stale browser tabs can prompt a reload after an upgrade. Sync workers as supervised hosted services in the same process.

### 3.6 Real-time

One multiplexed SSE stream per client (`GET api/v1/events`) with typed events, ids taken from the sync change log, heartbeat comments every 15-25 s, `X-Accel-Buffering: no`, and server-side termination when the session ends. Client: reconnect loop with back-off and `Last-Event-ID` behind an `IEventStream` abstraction. Web Push later, opt-in.

### 3.7 Configuration (proposal; field names to be aligned with topics 01-09)

```jsonc
{
  "Cowlook": {
    "PathBase": "/cowlook",
    "ReverseProxy": { "KnownNetworks": [ "172.22.1.0/24", "fd4d:6169:6c63:6f77::/64" ] },
    "DataDirectory": "/opt/cowlook",
    "Database": { "ConnectionString": "Host=cowlook-db;Database=cowlook;Username=cowlook" },
    "Session": { "IdleTimeout": "12:00:00", "AbsoluteTimeout": "30.00:00:00" },
    "CredentialStorage": "Persisted",          // or "SessionOnly"
    "Ui": { "SupportedCultures": [ "en", "de" ], "DefaultTheme": "system" },
    "Login": { "DefaultBackend": "mailcow", "DomainMap": { "partner.example": "partner" } },
    "Backends": {
      "mailcow": {
        "Type": "Mailcow",
        "DisplayName": "Example Mail",
        "Api":   { "BaseUrl": "https://mail.example.org" },   // key via env Cowlook__Backends__mailcow__Api__Key
        "Imap":  { "Host": "dovecot", "Port": 143, "Security": "StartTls" },
        "Smtp":  { "Host": "postfix", "Port": 587, "Security": "StartTls" },
        "Sieve": { "Host": "dovecot", "Port": 4190, "Security": "StartTls" },
        "Sso":   { "Mode": "None" },
        "Identities": { "AllowWildcardSendAs": true }
      },
      "partner": {
        "Type": "ImapDav",
        "DisplayName": "Partner Mail",
        "Imap":    { "Host": "imap.partner.example", "Port": 993, "Security": "Tls" },
        "Smtp":    { "Host": "smtp.partner.example", "Port": 465, "Security": "Tls" },
        "Sieve":   { "Host": "imap.partner.example", "Port": 4190, "Security": "StartTls" },
        "CalDav":  { "Url": "https://dav.partner.example/" },
        "CardDav": { "Url": "https://dav.partner.example/" }
      },
      "contoso": {
        "Type": "MicrosoftGraph",
        "DisplayName": "Contoso 365",
        "TenantId": "organizations",
        "ClientId": "00000000-0000-0000-0000-000000000000",
        "Scopes": [ "offline_access", "Mail.ReadWrite", "Mail.Send", "Calendars.ReadWrite", "MailboxSettings.ReadWrite" ]
      }
    }
  }
}
```

Hosts and ports above are illustrative. Rules: files `appsettings.json` (defaults in the image) and `/opt/cowlook/config/cowlook.json` (mounted); environment variables in the standard `Cowlook__Section__Key` form override both, and because back ends are keyed by id a single value can be overridden without index arithmetic; secrets through environment or a key-per-file directory, never in the JSON; `ValidateDataAnnotations().ValidateOnStart()` plus a cross-field validator (unique ids, resolvable default back end); fail fast with a readable message. Live reload only for log levels and UI defaults; back-end changes need a restart. JSON over YAML because comments are supported and the YAML provider is stale; a YAML file can be added later with a small provider on YamlDotNet if admins ask.

### 3.8 Styling, tests, dev services, CI, image

- SCSS compiled by `AspNetCore.SassCompiler` at build and publish; generated CSS git-ignored; design tokens as CSS custom properties switched by `data-theme` for dark mode; component styles as `*.razor.scss`. Disable or align the editor's Live Sass extension so two compilers do not write the same files.
- Tests: xUnit v3 on Microsoft.Testing.Platform; bUnit; `WebApplicationFactory` with fake providers; Testcontainers for PostgreSQL, `dovecot/dovecot:2.3.21.1` and Radicale (or Stalwart as one all-protocol container); recorded HTTP for Graph; a full mailcow stack only in a nightly job.
- `scripts/dev-services.sh start|stop|status|reset|logs`: wait for the Docker daemon, then `docker compose -p cowlook-dev up -d --wait` with PostgreSQL on 5432, pgAdmin on 8081, and a `mail` profile (Dovecot + Radicale); data under `/opt/cowlook/dev`. Must be idempotent because it runs on every container start.
- E2E: Playwright against `UseKestrel()`; browser either installed in the dev container image or run as a Playwright server container. Decide after a trial.
- CI outline: restore (locked) -> build with warnings as errors -> unit and component tests -> integration tests -> publish + size budget -> E2E -> multi-arch image (`linux-x64;linux-arm64`) -> vulnerability scan; nightly mailcow smoke test.
- Image: SDK container publishing on `aspnet:11.0-resolute-chiseled-extra` (ICU and tzdata included), non-root, read-only root filesystem, one writable volume `/opt/cowlook` for keys and data; health probe implemented in the app binary because the image has no shell; drop `BlazorDebugProxy` from the image.
- Aspire: not as orchestrator (one .NET service, compose-based mail stack); the stand-alone dashboard container is a cheap OTLP viewer for dev.

## 4. Risks, unknowns, and what needs an empirical spike

| # | Item | Why it matters | Spike |
|---|---|---|---|
| 1 | Browser-level validation of everything verified only with curl | WASM boot under a sub-path, CSP with Fluent UI, auth-state deserialisation | Playwright smoke test behind nginx |
| 2 | Client-side C# debugging in the dev container | listed as unsupported for WSL [U19] | try the companion extension; else rely on CoreCLR-testable client logic |
| 3 | Lazy loading in a Blazor Web App | open issue [U17] | navigate to a lazy route in a browser with prerendering off |
| 4 | Startup time and memory with real data volumes | interpreter speed; 50k-message folders | measure list scroll, thread render, memory after 1 h |
| 5 | Total payload once Fluent UI and real app code are combined | topic 13 draft: 3.92 MB Brotli with 34 Fluent component types, before any cowlook code | size check in CI from the first vertical slice |
| 6 | SignalR/SSE behaviour at cookie expiry | stream outliving the session | test forced expiry and `/refresh` |
| 7 | Stale WASM clients after upgrade | cached immutable assets vs new API | build-id handshake test |
| 8 | Persisted credentials | server compromise exposes mailbox passwords | threat model with topic 15; per-back-end opt-out |
| 9 | Single instance assumption | IMAP connections and event fan-out are in-process | document; no scale-out in v1 |
| 10 | Mobile browsers | memory ceiling without relinking | test on iOS Safari and Android Chrome |
| 11 | Cookie-authenticated images inside a sandboxed mail frame | an opaque-origin frame is probably treated as cross-site, so SameSite cookies would be withheld (from memory, UNVERIFIED) | browser test with topic 15; if confirmed, blob endpoints need short-lived signed URLs |
| 12 | Reliance on features that shipped six weeks ago (.NET 11 GA 2026-11-10) | automatic CSRF verdicts, `<BasePath />`, SignalR auth refresh; `WithBrowserOptions` already has a known-issue note | keep the spike's HTTP checks as permanent integration tests; stay on 11.0.x servicing |

## 5. Open questions for the product owner

1. May cowlook store mailbox passwords encrypted on the server so sync continues while users are signed out, or must credentials live only for the session?
2. Does "multiple servers" mean each user belongs to one configured back end, or can one user attach several accounts at runtime (which needs a small "add account" dialog despite "no UI")?
3. Deployment URL: sub-path on the mailcow host (shares the origin with mailcow UI and SOGo) or its own host name?
4. Is offline use or installability (PWA) and Web Push in scope for the first release?
5. Which browsers and devices must work at launch (desktop only, or phones too)?
6. Is YAML configuration required, or is commented JSON acceptable?

## 6. Source index

Spike (all under `/home/vscode/cowlook/tmp/platform/spike/`):
- [S1] `bwa-wasm-global/`, `out/bwa-wasm-global/` - untouched template, publish sizes, headers
- [S2] `bwa-auth-individual/` - template with Individual auth (read only)
- [S3] `platform-spike/` (server, client, contracts, lazy RCL, tests), `out/platform-spike/`, `out/variant-b-sse/`, `out/variant-c-signalr/`, `out/variant-d-fluent/`, `out/openapi.json`, `out/state.json`
- [S4] `scss-spike/`
- [S5] `nginx-test/nginx.conf` (nginx 1.30.9-alpine, host network)
- [S6] `wasm-standalone/`, `webworker/`, `wasm-servicedefaults/`, `webapi/`
- Saved documentation copies: `/home/vscode/cowlook/tmp/platform/web/`

Cloned sources: mailcow-dockerized@2dbcac6 (`data/conf/nginx/templates/sites-default.conf.j2`, `nginx.conf.j2`, `docker-compose.yml`), roundcubemail@59c64c8 (`program/include/rcmail.php`), nextcloud-mail@5d0a91f (`lib/Service/SetupService.php`), fluentui-blazor@feb48a6 (`src/Core.Scripts/src/`), dev container definition `/workspaces/cowlook/.devcontainer/devcontainer.json`.

URLs (accessed 2026-12-26; `learn` = `https://learn.microsoft.com/en-us`):
- [U1] learn/aspnet/core/release-notes/aspnetcore-11
- [U2] learn/aspnet/core/release-notes/aspnetcore-10.0
- [U3] learn/dotnet/core/whats-new/dotnet-11/overview
- [U4] learn/dotnet/core/whats-new/dotnet-11/runtime
- [U5] learn/aspnet/core/blazor/security/?view=aspnetcore-11.0
- [U6] learn/aspnet/core/blazor/security/blazor-web-app-with-oidc?view=aspnetcore-11.0
- [U7] learn/aspnet/core/security/anti-request-forgery?view=aspnetcore-11.0
- [U8] learn/aspnet/core/security/authentication/api-endpoint-auth?view=aspnetcore-11.0
- [U9] learn/aspnet/core/security/authentication/cookie?view=aspnetcore-11.0
- [U10] learn/aspnet/core/blazor/host-and-deploy/app-base-path?view=aspnetcore-11.0
- [U11] learn/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-11.0
- [U12] learn/aspnet/core/blazor/security/content-security-policy?view=aspnetcore-11.0
- [U13] learn/aspnet/core/blazor/webassembly-build-tools-and-aot?view=aspnetcore-11.0
- [U14] learn/aspnet/core/blazor/performance/webassembly-runtime-performance?view=aspnetcore-11.0
- [U15] learn/aspnet/core/blazor/globalization-localization?view=aspnetcore-11.0
- [U16] learn/aspnet/core/blazor/webassembly-lazy-load-assemblies?view=aspnetcore-11.0
- [U17] https://github.com/dotnet/aspnetcore/issues/57117 and /issues/58811
- [U18] https://github.com/dotnet/runtime/blob/release/11.0/src/mono/wasm/features.md
- [U19] learn/aspnet/core/blazor/debug?view=aspnetcore-11.0
- [U20] learn/aspnet/core/fundamentals/minimal-apis/responses?view=aspnetcore-11.0
- [U21] learn/aspnet/core/signalr/authn-and-authz?view=aspnetcore-11.0
- [U22] learn/aspnet/core/blazor/components/render-modes?view=aspnetcore-11.0
- [U23] learn/aspnet/core/blazor/fundamentals/startup?view=aspnetcore-11.0
- [U24] learn/aspnet/core/blazor/components/virtualization?view=aspnetcore-11.0
- [U25] learn/aspnet/core/blazor/host-and-deploy/configure-trimmer?view=aspnetcore-11.0
- [U26] learn/aspnet/core/fundamentals/apis?view=aspnetcore-11.0
- [U27] learn/aspnet/core/performance/caching/output?view=aspnetcore-11.0
- [U28] learn/aspnet/core/fundamentals/configuration/?view=aspnetcore-11.0
- [U29] learn/dotnet/core/extensions/options
- [U30] learn/aspnet/core/security/data-protection/configuration/overview?view=aspnetcore-11.0
- [U31] learn/dotnet/core/containers/publish-configuration
- [U32] https://mcr.microsoft.com/v2/dotnet/aspnet/tags/list
- [U33] learn/aspnet/core/blazor/progressive-web-app/?view=aspnetcore-11.0
- [U34] https://github.com/koenvzeijl/AspNetCore.SassCompiler (README)
- [U35] https://github.com/microsoft/playwright/blob/main/docs/src/intro-csharp.md and `docker.md`
- [U36] https://api.nuget.org/v3-flatcontainer/ and /v3/registration5-gz-semver2/ (versions and publish dates)
- [U37] https://dotnetcli.blob.core.windows.net/dotnet/release-metadata/releases-index.json
- [U38] learn/aspnet/core/blazor/javascript-interoperability/import-export-interop?view=aspnetcore-11.0
- [U39] learn/aspnet/core/blazor/fundamentals/handle-errors?view=aspnetcore-11.0
- [U40] learn/aspnet/core/blazor/host-and-deploy/webassembly/?view=aspnetcore-11.0
