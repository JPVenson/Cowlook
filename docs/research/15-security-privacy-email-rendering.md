# 15 - Security and privacy architecture: HTML e-mail rendering, remote content, dark mode, credential custody, web hardening, licences

> cowlook research report | 2026-12-26 | status: draft, not yet cross-verified

Conventions: `repo/path:line` points into `/home/vscode/cowlook/research/` (commits in section 6). "UNVERIFIED" marks claims not checked against a source today. Nothing here is legal advice.

## 1. Executive summary

- **E-mail HTML is the main attack path.** Any Internet sender can deliver markup that cowlook parses and displays. The defence must be layered: strict server-side allow-list sanitising, a script-less sandboxed `srcdoc` iframe, and a `default-src 'none'` CSP inside the frame. No single layer is trusted; HtmlSanitizer alone had seven advisories in 2026.
- **Sanitiser choice is settled, configuration is not.** HtmlSanitizer 11.0.103 (MIT, on AngleSharp) fits, but its defaults allow forms, `position`, animations and filters and must be cut down. MimeKit 5 removed its own HTML filter and points to HtmlSanitizer.
- **Parse like the renderer.** A sandboxed frame without `allow-scripts` parses `<noscript>` as markup; HtmlSanitizer's default parser assumes scripting is on. cowlook must set the parser's scripting flag to off and strip SVG, MathML, `template` and `noscript`.
- **Remote content: block by default and never let the browser fetch it directly.** The frame CSP allows `img-src 'self' data:` only, so every remote image goes through an authenticated, HMAC-bound, SSRF-hardened proxy. CSP is the enforcing layer, the sanitiser rewrite is the functional layer.
- **SSRF is critical in a mailcow network.** The compose network contains Redis, MariaDB, Rspamd and a `dockerapi` container holding the Docker socket. One shared outbound HTTP client with IP pinning, deny-lists and no redirects must serve the image proxy, ICS subscriptions and any discovery call.
- **Outlook-style dark mode is reproducible from public code.** Microsoft's MIT-licensed roosterjs inverts CIE-LAB lightness and stores the result as `var(--darkColor_x, original)`. Recommended: do this server-side during sanitising, toggle per message with one attribute, and honour sender dark styles through the iframe's `color-scheme`.
- **Password pass-through does not cover all mailcow users.** mailcow refuses the mailbox password on mail protocols for users with 2FA, and identity-provider users are directed to app passwords. SOGo gets in through a server-to-server secret bound to its container address. cowlook needs the same kind of trust for mailcow, and a session-bound split-key model for plain IMAP servers.
- **Default custody rule: no durable user secret.** Durable encryption at rest (needed for sync while the user is away) should be an explicit operator opt-in. Microsoft accounts use OAuth with an encrypted MSAL token cache.
- **.NET 11 changes the CSRF picture.** A Fetch-Metadata CSRF middleware is on by default but does not reject JSON requests. cowlook must enforce `Sec-Fetch-Site` plus a custom header on every API call itself.
- **Do not share an origin with the mailcow admin UI.** SOGo does, and mailcow patches around it in nginx. A dedicated hostname limits the damage of any cowlook XSS.
- **mailcow never bans private addresses.** Failed logins arriving from the cowlook container are not throttled by mailcow's netfilter, so cowlook needs its own login throttling.
- **Licences: all candidate runtime dependencies are permissive, all studied webmail projects are copyleft** (Wino-Mail is GPL-3.0 too). Decide cowlook's licence before porting anything. Avoid TinyMCE, CKEditor 5, iframe-resizer 5 and ImageSharp unless their terms fit. Microsoft logos, Office icons and Segoe font files are off limits; the name "cowlook" itself deserves a trademark check.

## 2. Findings

### 2.1 Threat model

**Assets**

| # | Asset |
|---|---|
| A1 | Mail, calendar and contact data of every user, upstream and in cowlook's cache and search index |
| A2 | User credentials and tokens; server-to-server secrets (SSO secret, master user, API keys, Data Protection key ring, HMAC keys, database password) |
| A3 | The session: read, send as any permitted identity (including wildcard), create forwarding rules |
| A4 | Availability of webmail and of the upstream servers |
| A5 | User privacy towards senders: address, read time, client fingerprint |
| A6 | Neighbours: the mailcow admin UI origin and the internal Docker network |

**Actors**: T1 remote mail sender (unauthenticated, can act without any click when the server parses mail at sync time); T2 web attacker on another site; T3 authenticated malicious user; T4 network attacker; T5 hostile or compromised upstream server or remote content host; T6 operator, backup or host compromise; T7 supply chain; T8 person with access to a shared device.

**Trust boundaries**: TB1 browser to cowlook (TLS ends at the mailcow nginx, plain HTTP behind it, so forwarded headers are trusted only from that proxy); TB2 inside the browser: app origin, mail frame, third-party origins; TB3 cowlook to mail servers, where credentials flow; TB4 cowlook to arbitrary Internet hosts; TB5 cowlook to its database, key ring and blob store; TB6 configuration files, which are administrator-trusted.

**Top risks, ranked**

| Rank | Risk | Actor | Why it ranks here |
|---|---|---|---|
| 1 | Script or markup injection from mail content into the app origin (sanitiser bypass, mutation XSS, inline attachment preview, raw HTML in Blazor) | T1 | Full account takeover, self-forwarding worm, and the mailcow admin session if the origin is shared |
| 2 | Theft of stored credentials or of a secret that opens every mailbox | T6, T1 via rank 1 | The middleman concentrates credentials |
| 3 | Cross-user data exposure in the unified API, cache, push channel or background jobs | T3 | Aggregation multiplies object-level authorisation mistakes |
| 4 | SSRF into the mailcow network or cloud metadata through the image proxy, ICS subscriptions, redirects or DNS rebinding | T1, T3 | `dockerapi-mailcow` mounts the Docker socket (`mailcow-dockerized/docker-compose.yml:617-631`) |
| 5 | Tracking and CSS-based exfiltration through remote content | T1 | Default behaviour of every HTML newsletter; also the exfiltration channel after a sanitiser failure |
| 6 | CSRF, cross-site WebSocket hijacking, clickjacking | T2 | Cookie-authenticated API that can send mail and create rules |
| 7 | Denial of service: quadratic parsers, MIME and image bombs, proxy abuse | T1, T3 | HtmlSanitizer and MimeKit both fixed such bugs in December 2026 |
| 8 | Spoofing: forged senders, homograph domains, misleading links, fake status shown inside the body | T1 | No code flaw needed |
| 9 | Session theft or reuse on shared devices; secrets in logs | T8, T6 | |
| 10 | Supply chain and stale sanitiser | T7 | |
| 11 | Malicious forwarding rule as persistence | T1 via 1, T2 via 6 | |
| 12 | Copyleft contamination, trade-dress and trademark exposure | project risk | |

### 2.2 HTML e-mail rendering pipeline

#### What the reference projects do

| Project | Sanitising | Isolation | Remote content | Pointers |
|---|---|---|---|---|
| Roundcube 1.8-git | Allow-list DOM walk; HTML5 parser; SVG and MathML allowed and washed; new CSS grammar sanitiser with size, depth and cost budgets; `position:fixed` becomes `absolute`; no `@import`, `@keyframes` | None: rendered inline, isolation by CSS id and class prefixing | Blocked unless the message is "safe"; modes never, contacts, trusted senders, always; no image proxy; CSS proxy with pinned IP, no redirects, 1 MB, 10 s | `roundcubemail/program/lib/Roundcube/rcube_washtml.php:66-103,413-479,788-836`; `rcube_css_sanitizer.php:61-85,162-168`; `css_sanitizer/property_sanitizer.php:93-98`; `program/actions/mail/index.php:893-925,936-1036,1290-1359`; `program/actions/mail/show.php:676-690`; `program/actions/utils/modcss.php:27,62-101,149-160` |
| Nextcloud Mail 6.1 | HTMLPurifier with `CSS.AllowTricky`, `CSS.Proprietary`, ids enabled, style blocks extracted; style URLs replaced by a placeholder | Same-origin iframe loaded by URL with `allow-scripts allow-same-origin` (which cancels the sandbox) plus a response CSP and a nonce-bound resizer script | Images rewritten to a proxy URL with a per-message HMAC; proxy checks the session, 50 requests per minute, returns `application/octet-stream`; images under 5 px hidden; trusted sender or domain | `nextcloud-mail/lib/Service/Html.php:150-229,237-269`; `lib/Service/HtmlPurify/TransformURLScheme.php`; `TransformImageSrc.php:48-66`; `lib/Controller/ProxyController.php:70-116`; `lib/Html/ProxyHmacGenerator.php`; `lib/Controller/MessagesController.php:699-720`; `src/components/MessageHTMLBody.vue:21-31,193-226` |
| SOGo 5.12 | Deny-list SAX filter (ten banned tags), `on*` attributes dropped | None: inline `ng-bind-html` | `src`, `background` and URL-bearing styles renamed to `unsafe-*` and restored by the client on request | `sogo/UI/MailPartViewers/UIxMailPartHTMLViewer.m:155-166,567-644`; `sogo/UI/Templates/MailerUI/UIxMailViewTemplate.wox:438`; `sogo/UI/WebServerResources/js/Mailer/Message.service.js:424-441` |
| Proton Mail (2023 write-up) | DOMPurify | Sandboxed iframe: `allow-same-origin allow-popups allow-popups-to-escape-sandbox`, `allow-scripts` only in Safari; CSP | Not described; the CSP had `img-src https:` | https://www.sonarsource.com/blog/code-vulnerabilities-leak-emails-in-proton-mail/ |

Lessons from the Proton incident (same source): the bug was a change made **after** sanitising (renaming `<svg>`), which altered how the browser re-parsed `<style>`; the exploit then used a `blob:` script source that the CSP allowed, inline attachments with arbitrary content types, CSS attribute selectors to leak a URL, and a new tab that escaped the sandbox. The authors' rule: "Never modify data after sanitizing it"; they also recommend blocking SVG and MathML.

mailcow itself shows the cost of inline rendering on a shared origin: nginx forces `Content-Type: text/plain` on every `/SOGo/so/...` URL ending in `.xml`, `.js`, `.html` or `.xhtml` (`mailcow-dockerized/data/conf/nginx/templates/sites-default.conf.j2:222-245`).

#### Library facts

- HtmlSanitizer 11.0.103: MIT, targets net8.0, depends on AngleSharp 1.11.3 and AngleSharp.Css 1.6.1 (`HtmlSanitizer/src/HtmlSanitizer/HtmlSanitizer.csproj`). It offers allow-lists for tags, attributes, CSS properties, at-rules, schemes and classes, URI-list attributes (`srcset`), DOM-clobbering protection, events `FilterUrl`, `FilterCssRule`, `PostProcessNode`, `PostProcessDom`, a replaceable parser (`HtmlParserFactory`) and `SanitizeDom`, which returns the document instead of a string (`HtmlSanitizer/src/HtmlSanitizer/HtmlSanitizer.cs:163-168,292-328,476-513`).
- Its defaults are written for general web content: `form`, `input`, `button`, `textarea`, `select` are allowed; `position`, `content`, `filter`, `mask*`, `animation*`, `transition*`, `pointer-events`, `all`, `z-index` are allowed; `class`, `id` and the `style` element are not (`HtmlSanitizer/src/HtmlSanitizer/HtmlSanitizerDefaults.cs:16-57,62-100,154-397`).
- Its default parser has `IsScripting = true` (same file as above, line 86). MimeKit documents why that matters: "this value should match whether scripting will be enabled in that application. Otherwise, the renderer may interpret the content of `<noscript>` elements differently" (`MimeKit/MimeKit/Text/HtmlTokenizer.cs:445-449`). Scripting is disabled in a document whose sandbox flags forbid scripts (https://html.spec.whatwg.org/multipage/webappapis.html, section 8.1.3.4).
- Advisory history: nine advisories, seven in 2026, including quadratic CPU in style sheet and class handling (17 and 22 December 2026) and two bypasses of `AllowedSchemes` and `FilterUrl` through CSS `image-set()` strings (https://github.com/mganss/HtmlSanitizer/security/advisories).
- MimeKit 5.0 removed `HtmlToHtml.FilterHtml`: "Use a dedicated library such as HtmlSanitizer instead" (`MimeKit/ReleaseNotes.md:268`).

#### Recommended server-side pipeline

1. Decode the MIME part with MimeKit; refuse to render HTML above a size cap (proposal: 2 MB) and offer text or source instead.
2. Parse once with AngleSharp, scripting flag off.
3. Pre-pass on the DOM: record `<base href>`, `<meta name="color-scheme">`, dark media queries; delete whole subtrees of the "drop with content" elements below.
4. `SanitizeDom` with the allow-lists below and a `FilterUrl` handler.
5. Post-pass on the same DOM, attribute-level only: link attributes, image rewriting, dark-mode variables, cowlook's own `<head>`. Never rename, move or unwrap elements here.
6. Serialise once. Optionally re-run the pipeline on the output and fall back to plain text if the result differs (a cheap mutation tripwire).
7. Cache under a key that includes a pipeline version number, so a sanitiser update invalidates every cached body.

| Area | Rule |
|---|---|
| Elements kept | `html head body div span p br hr pre blockquote h1`-`h6 a img table thead tbody tfoot tr td th caption col colgroup ul ol li dl dt dd b i u s em strong small big sub sup strike tt font center code kbd samp var cite q abbr acronym address dfn del ins mark time bdi bdo wbr figure figcaption section article header footer nav aside main details summary map area label`, and `style` |
| Dropped with content | `script noscript template iframe frame frameset object embed applet svg math title textarea select option canvas audio video source track picture xmp plaintext listing noembed noframes link meta base` |
| Unwrapped (children kept) | Every other element, for example `form`, `button`, unknown and Office tags; elements without children, such as `input`, simply disappear. `KeepChildNodes` is one global switch (`HtmlSanitizer/src/HtmlSanitizer/HtmlSanitizer.cs:153-158`), which is why step 3 deletes the dangerous subtrees first |
| Attributes kept | `href src alt title width height align valign bgcolor color border cellpadding cellspacing colspan rowspan nowrap face size dir lang start type span scope headers hspace vspace shape coords usemap name` (on `a` and `map` only), `id class style role`, `aria-*` |
| Attributes dropped | All `on*`, `srcset`, `ping`, `action`, `formaction`, `background` (converted to CSS), `poster`, `target` and `rel` (cowlook sets them), `tabindex`, `accesskey`, `contenteditable`, `data-*` from the sender |
| Schemes | `a[href]`, `area[href]`: `http`, `https`, `mailto`, `tel`. `img[src]`: `cid` (mapped to an attachment URL), `data` (only base64 PNG, JPEG, GIF, WebP, with a size cap), `http`/`https` (rewritten, see 2.3). Everything else removed, including `javascript`, `vbscript`, `file`, `blob`, `ftp` |
| CSS at-rules | Style rules and `@media` only. No `@import`, `@font-face`, `@keyframes`, `@namespace`, `@page`, `@supports` |
| CSS properties | Box model, borders, backgrounds, fonts, text, colours, lists, tables, flex and grid, `display`, `float`, `overflow`, `vertical-align`, `white-space`, `opacity`, `color-scheme`. Remove `position` values `fixed` and `sticky`, and remove `all`, `content`, `counter-*`, `cursor`, `filter`, `mask*`, `mix-blend-mode`, `transform*`, `perspective*`, `animation*`, `transition*`, `pointer-events`, `user-select`, `resize`, custom properties and `var()` |
| CSS URLs | Only in `background` and `background-image`, same policy as images; never `image-set()`, `cross-fade()`, `element()` |
| Budgets | Input size, nesting depth, number of style rules, total CSS bytes; Roundcube's numbers are a starting point (128 KiB per style input, 512 KiB per message, depth 5, 5,000 items) |
| Inline images (`cid:`) | Served by the API with a content type derived from the bytes, never from the MIME header; non-raster types are not displayed inline |

`FilterUrlEventArgs` exposes the element but not the attribute (`HtmlSanitizer/src/HtmlSanitizer/EventArgs.cs:249-273`), so per-attribute policy needs the post-pass; this is one more reason to make the frame CSP the enforcing layer.

#### Browser isolation

| Option | Scripts in frame | Parent can read frame DOM | Effect of a sanitiser bypass | Cost |
|---|---|---|---|---|
| A. `srcdoc`, `sandbox="allow-same-origin allow-popups allow-popups-to-escape-sandbox"` | No | Yes | Markup and CSS only, no script | No extra infrastructure. Recommended baseline |
| B. As A without `allow-same-origin` (opaque origin) | No | No | Same, and requests from the frame should carry no SameSite cookies (to be confirmed in spike S1) | No auto-height, no conversation stack, images need capability URLs |
| C. Same-origin URL with `allow-scripts allow-same-origin` (Nextcloud) | Yes | Yes | XSS in the app origin, CSP is the last line | Rejected |
| D. Document on a separate site (user-content host) | Optional | No (postMessage) | Confined to the other site | Extra DNS name and certificate; later hardening |
| E. `blob:` URL frame | No | Yes | As A, but the blob URL can be opened top-level without sandbox | Rejected |

Facts behind the table: combining `allow-scripts` and `allow-same-origin` "lets the embedded document remove the sandbox attribute"; without `allow-same-origin` the content gets "a special origin that always fails the same-origin policy"; with it, "a same-origin parent document can still access and interact with the iframe's DOM even if allow-scripts is not set"; "Sandboxing is useless if the attacker can display content outside a sandboxed iframe" (https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/iframe). "Documents loaded from local schemes will inherit a copy of the policies in the source document", and additional policies "can only further restrict" (https://www.w3.org/TR/CSP3/, sections 7.8 and 8.1). `sandbox` and `frame-ancestors` cannot be delivered by `<meta>` (same, section 3.3).

Details for option A:

- First element of the `srcdoc` head: `<meta http-equiv="Content-Security-Policy" content="default-src 'none'; img-src 'self' data:; style-src 'unsafe-inline'; font-src 'none'; media-src 'none'; frame-src 'none'; form-action 'none'; base-uri 'none'">`. The effective policy is the intersection with the app's own CSP.
- Then `<meta name="referrer" content="no-referrer">`, `<base target="_blank">` and cowlook's reset style sheet.
- Every link gets `target="_blank" rel="noopener noreferrer"`. No `allow-top-navigation*`, no `allow-forms`, no `allow-modals`, no `allow-downloads`.
- Auto-height: the parent measures `contentDocument.documentElement.scrollHeight` and observes it with a `ResizeObserver` created in the parent. No script runs in the frame.
- Remote images, dark mode and the light/dark toggle are switched by the parent setting attributes on the frame's root element (see 2.3 and 2.4).
- The sanitised HTML travels as a JSON string and is assigned to `srcdoc`. There is no URL at which the app origin serves attacker HTML as a document.

#### Residual risks

- With `allow-same-origin`, a link in a mail that points at cowlook's own origin is a same-origin navigation with cookies. Consequence: no state change on GET anywhere, and attachment URLs must be safe when opened directly (2.6).
- CSS-only attacks stay possible inside the frame: fake interface elements, overlays, hidden text. Status information (sender, authentication, signature) must be drawn by the app, outside the frame.
- Safari is the open question: Proton added `allow-scripts` for Safari only. Whether parent-side observers and listeners work on a script-less sandboxed frame in current WebKit is UNVERIFIED and needs a spike.
- Mutation XSS through serialise-and-reparse remains conceivable; the sandbox is what makes it non-fatal.
- Blazor escapes text by default; the risk is `MarkupString` and `innerHTML` interop. Ban both by analyser outside the mail frame component. SOGo's `ng-bind-html` on highlighted sender names (`UIxMailViewTemplate.wox:215`) is the pattern to avoid.

#### Plain text

Convert with MimeKit (`TextToHtml`, `FlowedToHtml` for RFC 3676, URL detection via `TextUtils.TryFindUrl`, `MimeKit/MimeKit/Text/TextUtils.cs:62`), then send the result through the same sanitiser and the same frame. Show the full URL as the link text, as Nextcloud does on purpose: "Otherwise, potentially malicious query params might be hidden" (`nextcloud-mail/lib/Service/Html.php:79-83`). Offer a user setting "always show plain text" (Roundcube's `prefer_html`, `roundcubemail/program/actions/mail/index.php:1066-1073`; MimeKit 5 has `HtmlToText`).

### 2.3 Remote content policy

- **Default: blocked.** Roundcube's default is `show_images = 0` (`roundcubemail/config/defaults.inc.php:1376`).
- **Allow-list per sender address and per sender domain**, stored server-side per user, with "show once" in the banner (Nextcloud: `nextcloud-mail/src/components/MessageHTMLBody.vue:217-226`). Improvement over both projects: apply the allow-list only when the trusted `Authentication-Results` shows DMARC pass, and never in the junk folder; otherwise a forged From unlocks loading.
- **Mechanism.** The sanitiser replaces each remote URL by a CSS variable or a `data-cl-src` attribute holding a cowlook proxy URL. "Show images" is then one attribute change on the frame root. No second sanitising run, and no remote URL the browser could fetch by itself.
- **Proxy URL.** `GET /api/v1/messages/{id}/remote/{n}?sig=...`, where the signature is an HMAC over user, message and target URL (Nextcloud binds message id and URL, `nextcloud-mail/lib/Html/ProxyHmacGenerator.php`). Require the session, `Sec-Fetch-Dest: image` and `Sec-Fetch-Site: same-origin`.

**SSRF and DoS controls for every outbound fetch** (image proxy, ICS subscription, discovery), following OWASP (https://cheatsheetseries.owasp.org/cheatsheets/Server_Side_Request_Forgery_Prevention_Cheat_Sheet.html), go-camo (https://github.com/cactus/go-camo) and Roundcube's CSS proxy:

| Control | Rule |
|---|---|
| Scheme and port | `http` and `https`, ports 80 and 443, no credentials in the URL |
| Address check | Resolve, then check every address after normalising IPv4-mapped and NAT64 forms: reject loopback, RFC 1918, link-local (covers 169.254.169.254), CGNAT, unique-local, multicast, test and benchmark ranges, `0.0.0.0/8`, and the mailcow Docker networks explicitly |
| Pinning | Connect to the checked address inside `SocketsHttpHandler.ConnectCallback`; keep the host name for TLS and `Host`. OWASP: "Bind the connection to a validated address" |
| Redirects | Automatic redirects off; follow at most three by hand and re-check each |
| Limits | 5 to 10 s total, 10 MB body counted after decompression, per-user concurrency and rate limits, per-message cap on distinct URLs, negative caching |
| Request hygiene | No cookies, no Referer, no forwarded client address, fixed generic User-Agent |
| Response | Raster image types only, confirmed by magic bytes; no SVG. Reply with the detected type, `nosniff`, `Content-Security-Policy: default-src 'none'; sandbox`, `Cross-Origin-Resource-Policy: same-origin`; drop upstream headers |
| Network | Egress firewall for the cowlook container as a second layer; go-camo recommends an isolated instance for the same reason. The topic 01 draft describes a separate-network topology in which cowlook cannot reach dockerapi, php-fpm, MariaDB or Redis |

A proxy hides address, cookies and User-Agent but not the time of opening. Fetching everything at delivery time (Apple's Mail Privacy Protection as described in press coverage, not checked against Apple's own text; Nextcloud lists it as a TODO in `nextcloud-mail/lib/Controller/ProxyController.php:64-67`) hides the opening but confirms every address to spammers and widens the attack surface that needs no click. Recommendation: fetch on open, only for allowed senders.

**Tracking-pixel heuristics**, applied even when remote content is allowed:

- declared size of 2 px or less in either dimension (Nextcloud uses under 5 px in both, `nextcloud-mail/lib/Service/HtmlPurify/TransformImageSrc.php:48-55`);
- hidden by style (`display:none`, zero opacity, zero size);
- host or path on a tracker list;
- after fetching: decoded size of 1x1.

Wino-Mail's categories are a good vocabulary: hidden image, tiny image, known tracker, tracking path (`Wino-Mail/src/Wino.Core.Domain/Enums/BlockedResourceReason.cs:3-10`). Show "n trackers blocked". Optional: strip `utm_*` style parameters from links (`Wino-Mail/src/Wino.Services/LinkSanitizer.cs`).

**Link safety**

- The browser status bar shows the real target of links inside the frame. Add a server-computed attribute on suspicious links: visible text looks like a URL with a different host (`nextcloud-mail/lib/Service/PhishingDetection/LinkCheck.php`), mixed-script or confusable internationalised host (Roundcube uses ICU's spoof checker, `roundcubemail/program/lib/Roundcube/rcube_spoofchecker.php:36-66`), raw IP host.
- Display such hosts in punycode and route the click through an app-rendered confirmation page.
- Only `http`, `https`, `mailto`, `tel` survive sanitising.

**Sender indicators**: always show the address beside the display name; "external" tag when the domain is not one of the account's domains; Reply-To differs from From; display name contains another address; first-time sender (Nextcloud implements these as separate checks, `nextcloud-mail/lib/Service/PhishingDetection/PhishingDetectionService.php`). Strip bidirectional control characters from names, subjects and file names.

**SPF, DKIM, DMARC**: mailcow's Rspamd writes `Authentication-Results`, removes any existing one (`remove = 1`) and skips authenticated senders (`mailcow-dockerized/data/conf/rspamd/local.d/milter_headers.conf:1-16`). Parse it with MimeKit (`MimeKit/MimeKit/Cryptography/AuthenticationResults.cs:902-981`), accept only the configured authserv-id per server, and show pass, fail or "no data". Do not re-verify DKIM in v1: Nextcloud does, at the price of fetching the raw message and DNS lookups (`nextcloud-mail/lib/Service/DkimService.php`). For other IMAP servers the trusted authserv-id is a configuration value; without it show nothing.

### 2.4 Dark mode for message bodies

**What clients do**

| Client | Behaviour | Source |
|---|---|---|
| Outlook.com, new Outlook | Partial inversion: changes colours below 4.5:1 contrast against its dark background, keeps the original in `data-ogsc`, `data-ogsb`, `data-ogac`, `data-ogab`; honours `prefers-color-scheme`; per-message "Turn on the lights" control | https://www.courier.com/blog/dark-mode-email-design ; https://support.microsoft.com/en-us/outlook/mail/dark-mode-in-outlook |
| Gmail web, Proton web, Nextcloud Mail | No change to message colours; Nextcloud Mail forces a white canvas | same article; `nextcloud-mail/src/components/MessageHTMLBody.vue:245-253` |
| Thunderbird | Removes colours instead of mapping them: drops backgrounds with luminance above 200 or contrast below 3.5, dark text, background images, gradients, blend modes, `bgcolor` and `color` attributes; header toggle | https://raw.githubusercontent.com/mozilla/releases-comm-central/master/mail/base/content/modules/DarkReader.mjs (MPL-2.0) |
| roosterjs (Microsoft, MIT; the Outlook web editor) | `newL = (100 - L) * (100 - base) / 100 + base` in CIE-LAB with base L 21.247 (#333333), a and b unchanged; written as `var(--darkColor_key, lightColor)`, variables set on the container only in dark mode | https://raw.githubusercontent.com/microsoft/roosterjs/master/packages/roosterjs-color-utils/lib/utils/getDarkColor.ts ; `.../roosterjs-content-model-dom/lib/formatHandlers/utils/color.ts` |

Whether Outlook's reading pane uses exactly the roosterjs formula is UNVERIFIED; the attribute names and the variable mechanism match.

**Candidate algorithms**

| Option | How | Fidelity | Effort | Verdict |
|---|---|---|---|---|
| D1 CSS `filter: invert(1) hue-rotate(180deg)` on the frame, re-inverted on images | Pure CSS | Poor: brand colours shift, background images and already-dark mails break | Minimal | Emergency fallback only |
| D2 Strip colours (Thunderbird) | Remove failing declarations, let the dark default show | Always readable, loses design | Low | Good fallback, simple to reason about |
| D3 Map colours (Outlook, roosterjs) | LAB lightness mapping, originals kept through CSS variables | Closest to Outlook | Medium | Recommended |
| D4 No transform, white canvas | Nothing | Exact but glaring | None | The "light" state of the toggle |

**Honouring the sender.** Inside an iframe, "the embedding element's element color scheme is used as the embedded document's preferred color scheme" (https://drafts.csswg.org/css-color-adjust/, section 2.1). So `prefers-color-scheme` rules in a mail follow the `color-scheme` that cowlook sets on the `<iframe>` element, not the operating system. Mails that declare dark support (a `color-scheme` meta or property, or a dark media query) are rendered with their own dark styles and no transform. Roundcube already admits `color-scheme` in mail CSS (`roundcubemail/program/lib/Roundcube/css_sanitizer/property_sanitizer.php:53-58`). Browser support for this iframe rule needs a spike.

**Where to run.** Recommended: on the server in the sanitiser post-pass. Each colour found in inline styles, `bgcolor`, `color`, `text` and `link` attributes and style rules becomes `var(--cl-N, original)`, and one generated rule `html[data-cl-theme="dark"] { --cl-N: mapped; ... }` carries the dark values. Advantages: one implementation in C#, cached with the body, unit-testable against a corpus, no flash, works in a script-less frame, and the toggle is a single attribute. The variable names are generated by cowlook from parsed colour values, so sender-supplied `var()` stays forbidden. A client-side pass over computed styles (Thunderbird's approach) sees the cascade but costs JavaScript, time per open and a flash; keep it as a later repair step.

**Per-message toggle (Outlook style).** Dark state: frame `color-scheme: dark`, root attribute set. Light state: `color-scheme: light`, attribute removed, white canvas. Not persisted by default.

**Mapping rule (partial inversion).** Map a background only when it is light. Map text only when its contrast against the effective background (nearest ancestor with an explicit one, else the dark canvas) is below 4.5:1. Leave saturated mid-tones.

**Known failure cases**: dark logos with transparency; text over background images; gradients; colours defined only in `<style>` classes with complex selectors; `!important`; shorthand `background` and `border`; blend-mode tricks aimed at Gmail; already-dark mails without a dark declaration; images containing text; system colour keywords. Compose must never send mapped colours: the editor works in light values and dark is display only.

### 2.5 Credential and token custody

**What others do.** Roundcube keeps the IMAP password in the server session, encrypted with a configuration key (`roundcubemail/program/include/rcmail.php:851`; `program/lib/Roundcube/rcube.php:897-914`). Nextcloud Mail stores passwords and OAuth tokens durably, encrypted with the instance secret (`nextcloud-mail/lib/Service/SetupService.php:102-105`; `lib/IMAP/IMAPClientFactory.php:84,112`). SOGo in mailcow holds no user password at all:

- Dovecot gets a random static password valid for any user, but only from SOGo's address: `args = allow_nets=${IPV4_NETWORK}.248/32 password={plain}${RAND_PASS}`, regenerated at every Dovecot start (`mailcow-dockerized/data/Dockerfiles/dovecot/docker-entrypoint.sh:217-226`; checked again in `data/conf/dovecot/auth/mailcowauth.php:70-84`).
- nginx asks `sogo-auth.php`, which reads the mailcow UI session and returns the user plus that secret; it refuses while a forced 2FA setup or password change is pending (`data/web/sogo-auth.php:101-131`; `sites-default.conf.j2:178-187,246-252`).
- A Dovecot master user exists as well (`data/conf/dovecot/dovecot.conf:51-59`; `generate_config.sh:436-442`).
- App passwords with per-protocol scope can be created through the admin API (`data/web/inc/functions.app_passwd.inc.php:40-45`; `data/web/json_api.php:360-361`).

Two mailcow rules limit plain pass-through: "Mailbox users who have enabled two-factor authentication must create app passwords for external applications such as mail clients. Their mailbox password is refused there" (`mailcow-dockerized-docs/docs/manual-guides/mailcow-UI/u_e-mailcow_ui-tfa.en.md:1-3`), and identity-provider users are told to create app passwords for mail protocols (`u_e-mailcow_ui-generic-oidc.en.md:67-72`).

**Options**

| Option | User secret held by cowlook | Sync while user is away | After restart | If database and key ring leak | Fits |
|---|---|---|---|---|---|
| C1 Memory only | Password in RAM for the session | Only during the session | Everyone signs in again | Nothing | Smallest deployments |
| C2 Encrypted at rest, server key | Ciphertext in PostgreSQL, key in the Data Protection key ring | Yes | Transparent | All passwords | Operators who demand always-on sync |
| C3 Split key | Ciphertext on the server, key only in the browser's HttpOnly cookie; decrypted copy in RAM with an idle time limit | During activity plus the time limit | Resumes at the next request | Nothing without the cookies | Default for plain IMAP servers |
| C4 Derived app password | A revocable app password instead of the main password | Yes | Transparent | App passwords only | Needs a mailcow read-write API key, itself a high-value secret |
| C5a Server-to-server trust (SOGo model) | None; one secret opens every mailbox, bound to a container address | Yes | Transparent | That one secret, usable only from inside the Docker network | mailcow baseline; covers 2FA and identity-provider users without app passwords |
| C5b Dovecot master user | None; one master credential, not bound to an address (the master passdb has no `allow_nets`, `dovecot.conf:54-59`) | Yes | Transparent | Every mailbox, from anywhere Dovecot is reachable | mailcow (the topic 02 draft favours it) and other Dovecot installations; keep the credential in a mounted secret, never in the database |
| C6 OAuth | Refresh token | Yes | Transparent | Revocable, scoped tokens | Microsoft 365, Outlook.com |

In every option a fully compromised running server can read the mail of active users. The options differ in what a stolen database, backup or disk reveals, and in whether a secret is reusable outside cowlook.

**ASP.NET Core Data Protection** (https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/default-settings?view=aspnetcore-11.0 and `.../configuration/overview?view=aspnetcore-11.0`):

- In a container without configuration "keys aren't persisted outside of the current process"; sessions and ciphertexts die with each restart. Persist to a volume or with `PersistKeysToDbContext`.
- "If you change the key persistence location, the system no longer automatically encrypts keys at rest": add `ProtectKeysWithCertificate`, with the certificate supplied as a Docker secret.
- Keys live 90 days and old keys must be kept. Call `SetApplicationName`. Use a distinct purpose string per use (session ticket, credential blob, proxy HMAC).
- If the key ring sits in the same database as the ciphertexts, a single dump contains both; keep the certificate elsewhere.

**Keeping secrets out of sight**

- MailKit's protocol logger redacts credentials by default (`MailKit/MailKit/ProtocolLogger.cs:73,90,257`); keep it off in production anyway.
- Never log request bodies, `Cookie` or `Authorization`; redact in HTTP logging and OpenTelemetry.
- No secrets in exception messages or URLs. Disable core dumps and swap for the container.
- Strings cannot be wiped in .NET; keep decrypted secrets in one cache object with a short time limit.
- TLS to upstream servers: MailKit validates certificates and checks revocation by default (`MailKit/MailKit/MailService.cs:79,234`). SOGo in mailcow connects with `tlsVerifyMode=none` (`mailcow-dockerized/data/Dockerfiles/sogo/bootstrap-sogo.sh:43-48`). cowlook should verify against the public host name or a pinned fingerprint even inside the Docker network, selectable per server.

**Microsoft accounts.** Server-side authorisation code flow as a confidential client. Refresh tokens last 90 days for confidential clients and 24 hours for single-page-app redirect URIs, are replaced on each use and "need to be stored safely like access tokens or application credentials" (https://learn.microsoft.com/en-us/entra/identity-platform/refresh-tokens). Microsoft.Identity.Web recommends a distributed token cache; "Encryption at rest can be optionally configured using ASP.NET Core Data Protection" through `MsalDistributedTokenCacheAdapterOptions.Encrypt` (https://learn.microsoft.com/en-us/entra/msal/dotnet/how-to/token-cache-serialization). Tokens never reach the browser.

### 2.6 Web hardening checklist

**Cookies and session**

- One cookie: `__Host-` prefix, `Secure`, `HttpOnly`, `SameSite=Strict`, `Path=/`, no `Domain`, no lifetime attribute by default. `__Host-` binds it to the host (https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Set-Cookie). The newer `__Host-Http-` prefix is documented there too; browser support is UNVERIFIED.
- `__Host-` requires `Path=/`, so it presupposes a dedicated host name. Under a sub-path on the mailcow host (the default in the topic 01 draft) only a path-scoped `__Secure-` cookie is possible, on an origin shared with the mailcow UI.
- Strict means a navigation that starts on another site (external deep link, return from Microsoft sign-in) arrives without the cookie and needs a same-origin reload to pick it up. The topic 14 draft prefers Lax for that reason. Lax is acceptable because the API filter below does not depend on the cookie attribute; Strict is the stricter default if the reload step is implemented.
- Server-side session store so sessions can be listed and revoked; new session id at sign-in; idle and absolute time limits enforced on the server. mailcow's SOGo default is 480 minutes (`mailcow-dockerized/generate_config.sh:429-430`); OWASP names 15 to 30 minutes idle and 4 to 8 hours absolute as examples (https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html). Make both configurable.
- No tokens in `localStorage` or `sessionStorage` (same cheat sheet). `Cache-Control: no-store` on API responses. No mail data in a service worker cache.

**CSRF**

- .NET 11 adds an automatic middleware that reads `Sec-Fetch-Site` and `Origin`, but "a JSON API endpoint that binds its body from JSON ... isn't rejected automatically on a cross-origin request" (https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery?view=aspnetcore-11.0, "Deferred validation").
- cowlook therefore adds one filter on the whole API: for every method except GET and HEAD require `Sec-Fetch-Site: same-origin`, or, if the header is absent, an `Origin` equal to the configured public origin; otherwise reject. The framework's `ICsrfProtection` service can supply the verdict.
- Also require a custom header on every API call (forces a CORS preflight for foreign origins, OWASP CSRF cheat sheet) and accept only `application/json` or an explicit upload type.
- No CORS policy at all. Check `Origin` on the WebSocket or SignalR handshake.
- Apply the same `Sec-Fetch-Site` check to API GETs to block cross-site inclusion. No state change on GET, including sign-out.

**Content Security Policy**, sent as a response header (so `frame-ancestors` works):

```
default-src 'none'; base-uri 'self'; script-src 'self' 'wasm-unsafe-eval';
style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; font-src 'self';
connect-src 'self'; frame-src 'self'; worker-src 'self'; manifest-src 'self';
object-src 'none'; form-action 'none'; frame-ancestors 'none'; upgrade-insecure-requests
```

- Microsoft's baseline for client-side Blazor in .NET 11 is `script-src 'self' 'wasm-unsafe-eval'` with `style-src 'self'` (https://learn.microsoft.com/en-us/aspnet/core/blazor/security/content-security-policy?view=aspnetcore-11.0). If the host page carries an inline import map (the `ImportMap` component of a Blazor Web App), that script needs a hash or nonce (same page).
- `'unsafe-inline'` for styles is needed because Fluent UI Blazor v5 renders `style="@StyleValue"` in about a hundred components and creates `<style>` elements in shadow roots (`fluentui-blazor/src/Core/Components/Card/FluentCard.razor:9`; `src/Core.Scripts/src/Utilities/Attributes.ts:76-79`). The mail frame needs it anyway. `Virtualize` no longer does in .NET 11 (same Microsoft page).
- Deliberate differences from Microsoft's sample: no `https:` in `img-src` (privacy), never `blob:` or `data:` in `script-src` (the Proton bypass).
- Roll out with `Content-Security-Policy-Report-Only` first. Whether `frame-src 'self'` admits `about:srcdoc` is UNVERIFIED.

**Other headers**: `Strict-Transport-Security` (mailcow's nginx already sends one year, plus `X-Content-Type-Options`, `X-Frame-Options SAMEORIGIN`, `Referrer-Policy strict-origin`, `sites-default.conf.j2:15-21`); `Referrer-Policy: no-referrer`; `Permissions-Policy` denying camera, microphone, geolocation, payment, USB; `Cross-Origin-Opener-Policy: same-origin`; `Cross-Origin-Resource-Policy: same-origin` on API and attachments; `X-Content-Type-Options: nosniff` everywhere.

**Attachments**

- Every part response: `Content-Disposition: attachment` unless the type is on the preview list, `nosniff`, `Content-Security-Policy: default-src 'none'; sandbox`, content type from a server-side map with `application/octet-stream` as default. Roundcube sends `default-src 'none'; img-src 'self'` plus `nosniff` on all downloads and turns script, XML, HTML and text types into `text/plain` when shown inline (`roundcubemail/program/lib/Roundcube/rcube_output.php:228-233,266-270`).
- Inline preview allow-list: PNG, JPEG, GIF, WebP (type confirmed from the bytes), plain text rendered by the app, `message/rfc822`, `text/calendar` and vCard rendered by cowlook's own components. PDF: new tab or download; a sandboxed frame can break the built-in viewer (MDN iframe page), so PDF preview needs a spike.
- Never inline: HTML, XHTML, SVG, XML, scripts, Office files.
- No server-side image decoding in v1 (no thumbnails): it would expose native decoders to unauthenticated senders.
- File names: strip control and bidirectional characters, encode per RFC 6266.

**Uploads and limits**: mailcow accepts messages up to 104,857,600 bytes (`mailcow-dockerized/data/conf/postfix/main.cf:30`) and nginx limits bodies to 64 MB by default (`sites-default.conf.j2:26`). Kestrel's default request body limit is lower (about 28.6 MB; from memory, UNVERIFIED for .NET 11) and must be raised per upload endpoint only. Stream uploads to quota-limited temporary storage. Base64 adds one third.

**Authorisation on every id**: resolve every id through the signed-in user (EF Core global query filter plus explicit checks); return 404 for foreign ids; non-guessable ids; push groups and cache keys derived on the server. Ship a test suite that replays every endpoint with another user's ids. Cache shared folders per user; Dovecot enforces the ACL on each user's own connection.

**Rate limiting and sign-in throttling**

- Built-in ASP.NET Core rate limiter, partitioned per user for API, proxy, search and send; per address and per account for sign-in, slowing down rather than locking out.
- mailcow counts failed mail-protocol logins and bans after 10 attempts in 600 s for 1,800 s (`mailcow-dockerized/data/Dockerfiles/netfilter/modules/Options.py:10-14`), but "Private addresses (e.g. 192.168.0.0/16 or the mailcow network) and loopback are never banned" (`mailcow-dockerized-docs/docs/manual-guides/mailcow-UI/u_e-mailcow_ui-netfilter.en.md:7`). Guessing through a cowlook sign-in form is therefore invisible to mailcow unless cowlook throttles and reports it.

**Parser and resource limits**

- MimeKit: `MaxMimeDepth` defaults to 1024 and `MaxHeaderLength` to 32 KiB (`MimeKit/MimeKit/ParserOptions.cs:52,228`); set the depth far lower. DKIM verification is capped at 10 signatures (`MimeKit/MimeKit.Cryptography/DkimVerifier.cs:45`); compressed S/MIME content at 64 MiB (`MimeKit/ReleaseNotes.md:218-220`).
- MimeKit 5.2.0 of 21 December 2026 fixed CPU exhaustion in TNEF and quadratic copying in the parser (`MimeKit/ReleaseNotes.md:14-24`): pin current versions.
- Cap HTML size before sanitising, run sanitising on a bounded worker pool, cap ICS size and recurrence expansion.
- Keep sync-time work to envelopes and structure; parse bodies when a user opens them.

**SSRF surfaces**: image proxy; ICS subscriptions (user-supplied URLs, the worst case); CalDAV and CardDAV discovery redirects; OpenID metadata; DKIM or key lookups; revocation checks. All use the client from 2.3. Servers come from configuration files only, which removes "add account" as an SSRF and phishing vector.

**Supply chain**: central package management, lock files with locked restore in CI, NuGet audit as build errors, package source mapping, SBOM, automated update PRs with a fast lane for HtmlSanitizer, AngleSharp, MimeKit and MailKit, base images pinned by digest, non-root read-only container. Vendor the few JavaScript files with recorded hash and licence; there is no Node toolchain to defend.

**Audit log**: sign-in success and failure, session creation and revocation, identity and send-as changes, rule changes (forwarding above all), allow-list changes, configuration reload. No message content, no secrets, hashed session ids, limited retention of addresses.

**Privacy and GDPR of the cache**: the cache is a second copy of personal data. Cache envelopes always and bodies on demand; purge after a configurable period without sign-in and when the mailbox disappears upstream; provide a delete-user command; propagate deletions promptly; rely on volume encryption as baseline and consider per-user body encryption under the split key later (it conflicts with server-side search while the user is away). Document that backups, the search index and the proxy cache contain mail data. No telemetry, no third-party hosts for fonts or scripts. A session cookie that is strictly necessary needs no consent banner (UNVERIFIED for each jurisdiction).

### 2.7 S/MIME and OpenPGP

Library status: MimeKit 5 moved cryptography into `MimeKit.Cryptography` (BouncyCastle 2.7.0); `CryptographyModule.Initialize()` must be called or signed and encrypted parts parse as plain multiparts; self-signed certificates are no longer trusted on import; OpenPGP decryption rejects packets without integrity protection; 5.2.0 fixed a trust-chain check and added inline OpenPGP discovery (`MimeKit/ReleaseNotes.md:14-40,211-236`; `MimeKit/MimeKit.Cryptography/MimeKit.Cryptography.csproj:76`).

Peers: SOGo signs, encrypts and verifies S/MIME on the server with an uploaded PKCS#12 file (`sogo/UI/MailerUI/UIxMailAccountActions.m:328-333`; `sogo/UI/MailPartViewers/UIxMailPartSignedViewer.m`, `UIxMailPartEncryptedViewer.m`). Nextcloud Mail has server-side S/MIME and uses the Mailvelope extension for PGP (`nextcloud-mail/README.md:23`). Roundcube hands PGP/MIME parts to Mailvelope (`roundcubemail/program/actions/mail/show.php:630-640`).

| Scope | Content |
|---|---|
| v1 | Detect signed and encrypted structures. Verify S/MIME signatures on the server against system roots plus configured anchors; show valid and trusted, valid but untrusted, invalid, or not checked, and whether the signer address matches From. Unwrap opaque-signed content. For encrypted mail show a notice and offer the raw download. PGP: "signed, not verified" |
| Later | PGP verification with Autocrypt headers or key directory lookups (an SSRF surface); decryption and signing in the browser (OpenPGP.js, LGPL-3.0; or Mailvelope) so private keys never reach the server; S/MIME with keys under the split-key scheme |
| Never by default | Private keys stored durably on the server |

Rules: draw the status in the app, never inside the body; state which part was signed; no remote content in decrypted messages; revocation checks off or through the hardened client.

### 2.8 Licences

| Component | Licence (checked today) | Consequence |
|---|---|---|
| MailKit, MimeKit | MIT (`MailKit/LICENSE`, `MimeKit/LICENSE`) | Free to use |
| BouncyCastle.Cryptography | MIT (bc-csharp `LICENSE.md`) | Free to use |
| Ical.Net | MIT (`ical.net/license.md`) | Free to use |
| Fluent UI Blazor | MIT (`fluentui-blazor/LICENSE.TXT`) | Free to use |
| Fluent System Icons | MIT (repository `LICENSE`) | Free to use; product logos are not part of it |
| Segoe fonts, Office icons, Fabric icons | Microsoft Fabric Assets License: use is limited to applications that use a Microsoft API and are "designed to provide access or interact with a Microsoft service or application", or to illustrating such an integration (https://aka.ms/fluentui-assets-license) | Do not ship; use the system font stack |
| HtmlSanitizer, AngleSharp, AngleSharp.Css | MIT | Free to use |
| EF Core, ASP.NET Core | MIT | Free to use |
| Npgsql, EF Core provider | PostgreSQL License | Free to use, keep notice |
| Microsoft.Graph, MSAL.NET, Microsoft.Identity.Web | MIT | Free to use |
| NodaTime | Apache-2.0 | Free to use, keep notice |
| Fluxor, MudBlazor, Radzen.Blazor, bunit, Playwright for .NET, Testcontainers | MIT | Free to use |
| Editors: Quill | BSD-3-Clause | Free to use |
| Editors: ProseMirror, Tiptap, Lexical, Squire, Trix, Jodit, SunEditor, roosterjs, Blazored.TextEditor | MIT | Free to use |
| Editors: TinyMCE | GPL-2.0-or-later | Copyleft; avoid unless cowlook is GPL |
| Editors: CKEditor 5 | GPL-2.0-or-later or commercial | Same |
| iframe-resizer 5 (used by Nextcloud Mail) | GPL-3.0 or commercial | Not needed with option A |
| DOMPurify | Apache-2.0 | Optional |
| OpenPGP.js | LGPL-3.0 | Later; LGPL duties |
| ImageSharp | Six Labors Split License | Avoid; SkiaSharp (MIT) or Magick.NET (Apache-2.0) if imaging is ever needed |
| Thunderbird `DarkReader.mjs` | MPL-2.0 | Ideas free; copied files stay MPL |
| Dark Reader, go-camo | MIT | Reference or reuse |
| mailcow-dockerized | GPL-3.0; "mailcow is a registered word mark" (`mailcow-dockerized/README.md:115-117`) | Integrate over network protocols; see below |
| SOGo | GPL-2.0-or-later in file headers, LGPL parts (`sogo/UI/MailPartViewers/UIxMailPartHTMLViewer.m:5-8`) | Study only unless cowlook is GPL |
| Roundcube | GPL-3.0-or-later with plugin and skin exception (`roundcubemail/README.md:57-84`) | Same |
| Nextcloud Mail | AGPL-3.0, per-file only or or-later (`nextcloud-mail/lib/Service/Html.php:8`; `src/components/MessageHTMLBody.vue:3`) | Study only unless cowlook is AGPL |
| Wino-Mail | GPL-3.0 (`Wino-Mail/LICENSE.md:1-2`) | Study only unless cowlook is GPL |

**Meaning for code reuse**

- No dependency forces a licence on cowlook.
- Reading copyleft projects for ideas is fine; porting or translating their code makes a derivative work. Allow-lists should be derived from specifications and HtmlSanitizer's MIT defaults, with provenance noted.
- A separate container that talks IMAP, SMTP and HTTP to mailcow is a separate work. Files derived from mailcow's own files (nginx snippets, a variant of `sogo-auth.php`, compose overrides) should live in their own directory under GPL-3.0.
- MIT and Apache-2.0 code can flow into GPL-3.0 projects, so a permissive cowlook stays adoptable by the mailcow community; Apache-2.0 is not compatible with GPL-2.0-only.

**Choice of cowlook's licence**

| Choice | Effect |
|---|---|
| MIT or Apache-2.0 | Widest adoption, proprietary forks allowed, strict clean-room rule towards the studied projects |
| GPL-3.0-or-later | Same family as mailcow; code from Roundcube, SOGo, Wino-Mail and mailcow may be adapted; hosted modifications need not be published |
| AGPL-3.0-or-later | Additionally covers hosted use; allows adapting Nextcloud Mail code; deters some adopters |

**Trade dress and branding**

- Microsoft's guidelines: "logos, app and product icons, illustrations, photographs, videos, and designs can never be used without an express license"; "Don't use Microsoft's Brand Assets in the name of your business, product, service, app, domain name, social media account"; truthful statements of compatibility are allowed (https://www.microsoft.com/en-us/legal/intellectualproperty/trademarks).
- A three-pane layout with a ribbon is largely functional, but a deliberate overall imitation of Outlook's appearance can still draw trade-dress or unfair-competition claims.
- Practical cautions: own name, logo, colour accent and wording; no Outlook or Office logos; no copied help texts or screenshots; a "not affiliated with Microsoft" notice.
- The working name "cowlook" combines a registered mailcow mark with an echo of "Outlook". Have counsel check it before any public release.

## 3. Implications and recommendations for cowlook

1. **Rendering pipeline as one server component and one client component.** Server: `MailHtmlRenderer` (AngleSharp parse with scripting off, pre-pass, HtmlSanitizer `SanitizeDom` with the allow-lists of 2.2, post-pass, single serialisation, versioned cache). Client: one custom element wrapping the sandboxed `srcdoc` iframe of option A. Trade-off accepted: `allow-same-origin` gives auto-height, conversation stacking and attribute toggles at the price of same-origin navigation from mail links; compensated by "no state change on GET" and hardened attachment responses. Keep option D as a configuration switch for later.
2. **Remote content.** Blocked by default; allow-list per sender and domain, effective only with DMARC pass; all fetches through the proxy; frame CSP `img-src 'self' data:`. Build the outbound client first and make it the only way to reach the Internet.
3. **Dark mode.** D3 on the server with CSS variables, sender dark styles honoured through iframe `color-scheme`, D4 as the light state of the per-message toggle, D2 as fallback when a mail cannot be analysed. Decide after a corpus spike.
4. **Credential custody per provider type.** mailcow: server-to-server trust, C5a or C5b, as topic 02 decides (cowlook holds no user secret and inherits mailcow 2FA and identity providers); from the custody view the address-bound secret of C5a leaks less than an unbound master credential. Plain IMAP: C3 by default, C2 only with an explicit `PersistCredentials=true`. Microsoft: C6. Data Protection keys on their own volume, protected by a certificate from a Docker secret.
5. **Web hardening as defaults in code, not documentation**: host-bound HttpOnly session cookie with a server-side session store, API-wide Fetch-Metadata and custom-header filter, header CSP from 2.6, attachment response helper that cannot be bypassed, rate limiter policies, tenant filter plus cross-tenant test suite.
6. **Deployment.** Dedicated host name for cowlook as the security default (the topic 01 draft defaults to a sub-path, which shares the origin with the mailcow UI); a network layout or egress rules that keep the container away from dockerapi, Redis and MariaDB; forwarded headers trusted only from the mailcow nginx.
7. **Cryptographic mail.** v1 verifies and displays S/MIME and labels PGP; nothing that needs private keys on the server.
8. **Licence hygiene.** Choose the licence now; until then treat all studied projects as read-only references. Exclude TinyMCE, CKEditor 5 and iframe-resizer 5 unless the choice is GPL, and avoid ImageSharp because of its split licence.

Cross-topic leads:

- Topic 02: the SOGo trust chain (static Dovecot secret bound to `.248`, `sogo-auth.php`, nginx `auth_request`) and mailcow's refusal of mailbox passwords for 2FA users decide the whole sign-in design.
- Topics 02, 04: mailcow never bans private addresses, so cowlook must throttle sign-in and ideally report failures with the real client address.
- Topic 01: same origin as the mailcow UI means shared XSS damage; `dockerapi-mailcow` on the same network makes egress filtering mandatory.
- Topics 13, 14: Fluent UI Blazor forces `style-src 'unsafe-inline'`; the .NET 11 CSRF middleware does not protect JSON endpoints; import-map hash for the CSP.
- Topics 11, 13: roosterjs (MIT) is the Outlook web editor and has dark-mode colour handling built in; editor output must pass the same sanitiser.
- Topics 06, 10: MimeKit 5 package split and parser limits; cache keys need the sanitiser version; keep sync-time parsing minimal.
- Topic 07: forwarding rules are a persistence vector: audit and show them; escape strings when generating Sieve.
- Topics 08, 12: ICS subscriptions and invitation processing are SSRF and no-click surfaces.

## 4. Risks, unknowns, and what needs an empirical spike

| # | Unknown | Spike |
|---|---|---|
| S1 | Script-less sandboxed `srcdoc` frame in Chrome, Firefox and Safari: auto-height from the parent, click interception for `mailto:` and flagged links, printing, focus and keyboard navigation | One static test page with three frames, run in each browser |
| S2 | CSP in practice: exact policy for the .NET 11 host page with Fluent UI v5 (inline styles, dynamic style elements, import map), `about:srcdoc` under `frame-src`, meta CSP in `srcdoc` | Run the real shell under Report-Only |
| S3 | Sanitiser configuration: scripting flag off, `noscript`, `template`, foreign content, style blocks, `KeepChildNodes` with pre-deleted subtrees; idempotence check; time and memory on hostile inputs | Corpus of known XSS and mutation payloads plus large newsletters; measure worst-case CPU |
| S4 | Dark-mode quality and cost of the server-side mapping; share of mails declaring dark support; iframe `color-scheme` behaviour per browser | 200 real mails, automated contrast measurement before and after |
| S5 | PDF and media preview under a restrictive CSP in each browser | Small matrix test |
| S6 | Split-key custody: cookie size, behaviour across tabs and restart, sync continuation time limit, interaction with IMAP IDLE connections | Prototype against a test Dovecot |
| S7 | Outbound client: IP pinning with `ConnectCallback`, IPv6 forms, redirect chains, decompression limits | Unit tests against a hostile test server |

Risks that remain after the recommendations: a sanitiser flaw combined with a browser sandbox flaw; compromise of the running server (all active mailboxes); an operator enabling durable credentials without protecting the key ring; trade-dress exposure of a faithful Outlook look-alike.

## 5. Open questions for the product owner

1. Which licence should cowlook carry (permissive, GPL-3.0, AGPL-3.0)? It decides whether any code from Roundcube, SOGo, Nextcloud Mail or Wino-Mail may be adapted.
2. Must the server keep synchronising while a user is signed out or away for days? If yes, a durable secret (encrypted password, or the mailcow trust secret) is unavoidable.
3. In mailcow, may cowlook rely on the mailcow UI session and a server-to-server secret as SOGo does (this covers 2FA and identity-provider users; the mechanics are in the topic 02 draft), or must it offer its own sign-in form with password pass-through?
4. Is a dedicated host name for the webmail acceptable as the default, so that it does not share an origin with the mailcow admin UI? (A sub-path is simpler to install and is what the deployment research proposes as default.)
5. Remote content: is "blocked by default, per-sender allow-list, server-side image proxy" the intended policy, and may the server make outbound requests to arbitrary hosts at all?
6. Three scope decisions: (a) how long may cached mail stay after the last sign-in, and is volume encryption sufficient; (b) is S/MIME signing and encryption, which SOGo offers, required for replacement parity; (c) is the name "cowlook" final, given the trademark concerns in 2.8?

## 6. Source index

Cloned sources (read-only):

- mailcow-dockerized @ 2dbcac6 (2026-12-17); mailcow-dockerized-docs @ 9798373 (2026-12-22)
- sogo @ 9e2adee (2026-12-16)
- roundcubemail @ 59c64c8 (1.8-git, 2026-12-26)
- nextcloud-mail @ 5d0a91f (6.1.0-alpha.2, 2026-12-26)
- MailKit @ ef48b9f (2026-12-23); MimeKit @ 5911665 (5.2.0+, 2026-12-24)
- Wino-Mail @ da19d39 (2026-12-26); fluentui-blazor @ feb48a6 (2026-12-26); ical.net @ f1c8c1b
- HtmlSanitizer @ 1267dcb (2026-12-22), cloned today to `/home/vscode/cowlook/research/HtmlSanitizer`

Web sources, all accessed 2026-12-26:

- https://learn.microsoft.com/en-us/aspnet/core/blazor/security/content-security-policy?view=aspnetcore-11.0
- https://learn.microsoft.com/en-us/aspnet/core/security/anti-request-forgery?view=aspnetcore-11.0
- https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/default-settings?view=aspnetcore-11.0
- https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview?view=aspnetcore-11.0
- https://learn.microsoft.com/en-us/entra/msal/dotnet/how-to/token-cache-serialization
- https://learn.microsoft.com/en-us/entra/identity-platform/refresh-tokens
- https://cheatsheetseries.owasp.org/cheatsheets/Server_Side_Request_Forgery_Prevention_Cheat_Sheet.html
- https://cheatsheetseries.owasp.org/cheatsheets/Cross-Site_Request_Forgery_Prevention_Cheat_Sheet.html
- https://cheatsheetseries.owasp.org/cheatsheets/Session_Management_Cheat_Sheet.html
- https://cheatsheetseries.owasp.org/cheatsheets/Content_Security_Policy_Cheat_Sheet.html
- https://developer.mozilla.org/en-US/docs/Web/HTML/Reference/Elements/iframe
- https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Set-Cookie
- https://developer.mozilla.org/en-US/docs/Web/HTTP/Reference/Headers/Content-Security-Policy/sandbox
- https://www.w3.org/TR/CSP3/ (sections 3.3, 7.8, 8.1, 8.6)
- https://html.spec.whatwg.org/multipage/webappapis.html (section 8.1.3.4)
- https://drafts.csswg.org/css-color-adjust/ (sections 2.1, 2.4, 2.5); https://drafts.csswg.org/mediaqueries-5/ (section 12.5)
- https://www.sonarsource.com/blog/code-vulnerabilities-leak-emails-in-proton-mail/
- https://github.com/mganss/HtmlSanitizer/security/advisories ; https://www.nuget.org/packages/HtmlSanitizer
- https://github.com/cactus/go-camo
- https://www.courier.com/blog/dark-mode-email-design ; https://support.microsoft.com/en-us/outlook/mail/dark-mode-in-outlook (via search result)
- https://raw.githubusercontent.com/microsoft/roosterjs/master/packages/roosterjs-color-utils/lib/utils/getDarkColor.ts and `.../roosterjs-content-model-dom/lib/formatHandlers/utils/color.ts`, `.../roosterjs-content-model-core/lib/editor/core/DarkColorHandlerImpl.ts`
- https://raw.githubusercontent.com/mozilla/releases-comm-central/master/mail/base/content/modules/DarkReader.mjs
- https://www.microsoft.com/en-us/legal/intellectualproperty/trademarks
- https://aka.ms/fluentui-assets-license (Microsoft Fabric Assets License Agreement, PDF, text extracted locally)
- Licence files fetched from the public repositories of AngleSharp, AngleSharp.Css, bc-csharp, npgsql, efcore.pg, efcore, msgraph-sdk-dotnet, MSAL.NET, microsoft-identity-web, fluentui-system-icons, fluentui, nodatime, Fluxor, MudBlazor, radzen-blazor, bUnit, playwright-dotnet, testcontainers-dotnet, DOMPurify, iframe-resizer, darkreader, tinymce, ckeditor5, quill, tiptap, prosemirror, lexical, Squire, jodit, trix, suneditor, Blazored TextEditor, openpgpjs, ImageSharp, SkiaSharp, Magick.NET

Scratch material: `/home/vscode/cowlook/tmp/security/` (downloaded reference files in `dl/`, PDF text in `fabric_license.txt`, extraction script in `scripts/`).
