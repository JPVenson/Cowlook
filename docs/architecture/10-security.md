# 10 - Security architecture

> cowlook | architecture | 2026-12-28 | status: draft v2, after the independent review; the pipeline, the frame and the proxy are built

### State of the implementation, 2026-12-28 (WP-113, WP-206, WP-217)

Mail is shown through all three layers of section 3. `Cowlook.Rendering` passes a collection of hostile markup and a run of 320,000 changed samples, both
read by the parser the pipeline itself uses. Since 2026-12-31 every build also opens the 171 letters of the collection in Chromium, Firefox and WebKit
(`tests/browser/hostile.cjs`). They go through the server like other mail, and each layer is tried without the others, as 14.1 asks. All of them held; without
protection 49 letters ran a script. Safari itself was not tried. A line that
begins with **Today** says how the build differs from the section around it.

A review by a second reader on 2026-12-28 tried rendering, isolation, requests without a session and exhaustion on a running server. What it found is repaired: calendar data with impossible times, copies of whole
messages in memory, events that made the reader the organiser of strangers (09, 10.3), link warnings that were easy to avoid. No way to the data of another person was found.

Not built: most indicators (4.6), markers for messages that failed before (3.8), analysers for banned interfaces (14.2; tests watch over the most important ones).

This document is the security architecture of cowlook and the rule book for implementers. cowlook runs side-by-side with mailcow (D-57); a separate small process, the broker, holds the secrets that open mailcow (D-102). What concerns only the in-stack variant is in Appendix A (on demand, D-118).

**R1.0** contains everything here that is not marked otherwise. Marked "after R1" are the colour mapping of message bodies (5.2), decisions based on authentication results (4.5), subscribed calendars, categories of trackers beyond the simple rule (4.4) and the split-key scheme (R2). The rules that must hold before the first pilot user are listed in `../plan/00-r1-core.md`, section 9.

"Unverified" means read from source or documentation and never executed; a spike id (G1 to G13, or SEC-1 to SEC-7 of section 14.5) names the test that settles it. A number in back quotes is a document (`05` is `05-unified-api.md`; `00-core` is `../plan/00-r1-core.md`).

Owned elsewhere: sessions, sign-in, broker, credentials (`03`, `00-core` section 3), endpoints (`05`), tables (`06`), configuration keys and operations (`12`), Compose files and proxies (`02`), sending (`07`), calendar parsing (`09`), the frame component and its script module (`11`), and what the reading pane shows (`../specs/ui-02-mail.md`).

## 1. Requirements covered

| Requirement | Where in this document |
|---|---|
| REQ-IMP-04 safe rendering of HTML mail | 3, 4, 5, 6 |
| REQ-ARCH-02 the browser never holds mail-server credentials; product criterion 7 | 2.6 (SI-8), 8, 9.3 |
| REQ-AUTH-01 pass-through, no password database | 8, and `03` |
| REQ-AUTH-02, REQ-AUTH-03 configuration by file, no UI | 14.4 (kill switches) |
| REQ-DEP-01, REQ-IMP-12 mailcow add-on that survives updates | 2.3, 10 |
| REQ-UI-05 dark mode (message bodies) | 5 |
| REQ-ID-02 wildcard identities (abuse and audit) | 2.5, 11.2 |
| REQ-UI-03, REQ-IMP-10 rules and forwarding (persistence after takeover) | 2.4, 11.2, 14.4 |
| REQ-CAL-02, REQ-IMP-09 calendar data and invitations (hostile input) | 7, 9.8 |
| REQ-CONN-01, REQ-CONN-02 further back ends (custody of their secrets) | 8.1 |
| REQ-IMP-13 operations basics (logs, hardening, purge) | 10, 11 |
| Product criterion 2 (second factor cannot be bypassed) | 8.2, 15 |

## 2. Threat model

### 2.1 Assets

| # | Asset |
|---|---|
| A1 | Mail, calendar and contact data of every user, on the back ends and in cowlook's cache and search index |
| A2 | Secrets. In the broker: the key for mailcow's administration API (administrator-wide) and the OAuth2 client secret. In the server: temporary app passwords, the data-protection key ring, the database password; later typed passwords (R2) and Microsoft tokens (R3) |
| A3 | The session: reading, sending as any granted address, changing rules and forwarding |
| A4 | Availability of cowlook and of the back ends it loads |
| A5 | Privacy towards senders: address, time of reading, browser fingerprint |
| A6 | Neighbours: the mailcow server and, on a shared host, the other containers |
| A7 | The sending reputation of the mail domains |

### 2.2 Actors

T1 remote mail sender (unauthenticated; reaches the parsers whenever a user opens a message). T2 web attacker on another site, including a sibling host name of the same registrable domain. T3 authenticated malicious user. T4 network attacker. T5 hostile or compromised remote content host or back end. T6 someone with a backup, a database dump or the host. T7 supply chain. T8 a person at a shared device.

### 2.3 Trust boundaries

```mermaid
flowchart LR
  subgraph Browser
    S[Shell: cowlook origin]
    F[Mail frame: sandboxed, no script]
    O[Other origins, including mailcow UI and SOGo]
  end
  P[Reverse proxy, TLS]
  subgraph Project[cowlook Compose project]
    A[cowlook server]
    R[broker: API key, client secret, list of grants]
    D[(cowlook-db)]
    K[(key ring, server's secret files)]
  end
  M[mailcow host: SOGo DAV over HTTPS; IMAP, submission, ManageSieve over TLS]
  N[mailcow host: OAuth2, administration API]
  I[Internet hosts]
  S -->|TB1| P -->|TB2| A
  S -. TB3 .- F
  A -->|TB4| M
  A -->|TB5| I
  A -->|TB6| D
  A -->|TB6| K
  A -->|TB8| R -->|TB4| N
```

| # | Boundary | Rule |
|---|---|---|
| TB1 | Browser to reverse proxy | TLS ends at the proxy. Strict transport security is the proxy's job (D-39). |
| TB2 | Proxy to cowlook | Plain HTTP on a host-internal port (10.2). Forwarded headers are honoured only from the configured proxy networks. |
| TB3 | Inside the browser | The shell origin, the mail frame and every other origin. A sibling host name is same-site: cookies with `SameSite` are sent from it, so the request filter of 9.4 requires same-origin. |
| TB4 | cowlook to back ends | Credentials flow out. Destinations come from configuration only; TLS with name verification (D-64); no redirects off the configured endpoint. |
| TB5 | cowlook to arbitrary hosts | Only through the hardened client of section 7. No credential ever crosses. |
| TB6 | cowlook to its database, key ring and blob cache | Private network of the Compose project. The key ring is never in the database. |
| TB7 | Configuration and secret files | Operator-trusted input, validated at start (D-40). |
| TB8 | Server to broker | The server is the less trusted side: it parses hostile mail. It can hand over one-time codes and grant ids, never a mailbox address; the broker decides from its own list (`00-core`, 3.2). |

### 2.4 Ranked risks

| # | Risk | Actors | Controls | Residual |
|---|---|---|---|---|
| 1 | Sender markup acts in the shell origin (sanitiser bypass, mutation, raw markup in a component, attachment rendered in the origin) | T1 | 3 (three layers), 6, 9.2, SI-1 to SI-3 | Editing a quoted original puts sanitised markup into the shell (3.11). A sanitiser fault combined with a browser sandbox fault. |
| 2 | Takeover of the server process, for example through a parser | T1, T7 | 8.3 (broker), 10 | The attacker reads and sends for mailboxes with a grant and for those who sign in meanwhile; not other mailboxes, not mailcow's administration (AC-20). |
| 2a | Loss of the broker's secrets or of the host | T6 | 8.3, 10.2 | Everything an administrator of mailcow can do. mailcow has no narrower key. |
| 2b | cowlook on the mailcow host: Postfix accepts mail from every local container without authentication | T1 via 2, T6 | 10.2; a host of its own | Remains on a shared host, with and without cowlook (AC-21). |
| 3 | One principal reads another's data through the API, the cache, the event stream or a background job | T3 | 9.6 | |
| 4 | Server-side request forgery through the image proxy or redirects | T1, T3 | 7, 10 | Targets would be the host's published ports, the operator's network, cloud metadata and cowlook's own database. |
| 5 | Tracking and exfiltration through remote content | T1 | 4, frame policy | An allowed sender, or somebody who forges that address, learns the time of opening. |
| 6 | Cross-site request forgery, cross-site inclusion, framing | T2 | 9.2 to 9.4 | |
| 7 | Resource exhaustion by hostile content | T1, T3 | 3.5, 9.5, 9.8 | In-process rendering cannot be aborted (O-1). |
| 8 | Deception: forged senders, look-alike domains, fake interface drawn in the body | T1 | 4.5, 4.6, SI-10 | Display-name spoofing and hidden text cannot be excluded. |
| 9 | Session theft, shared devices, secrets in logs | T8, T6 | 9.3, 11 | |
| 10 | Stale or malicious dependency | T7 | 12 | |
| 11 | Persistence after a takeover: forwarding rule, identity, linked account | T1 via 1, T2 via 6 | 11.2, 14.4 | |
| 12 | A mailbox disabled in mailcow, or one whose stolen password was reset, keeps its cowlook session | T3 | 8.2, item 5 | Up to one hour. Password changes at LDAP or an identity provider are invisible to mailcow; `session end` is the answer. |
| 13 | SOGo's web interface stays reachable beside cowlook as a second webmail with its own faults | T1, T2 | Own origin (D-07); optional closing (`02`, 4.7) | Five SOGo security releases in 2026 (R16). |
| 14 | Licence contamination and brand exposure | project | 13 | |

### 2.5 Abuse cases

Each case is a test of section 14.1.

| Id | Attack | Required outcome |
|---|---|---|
| AC-1 | Mail with script, event handlers, SVG, MathML, mutation payloads, `javascript:` links | No script runs: not in the sanitiser output alone, not in the frame alone, not under the frame policy alone; and not in a window that a link opens (3.1). |
| AC-2 | Mail with remote images, CSS backgrounds, tracking pixels | The browser issues no request to a third party. The server fetches nothing until allowed, and never a tracker. |
| AC-3 | Forged From of an allowed sender | Images load through the proxy; the forger learns the time of opening, not the reader's address or browser (D-112). |
| AC-4 | Image URL that points to loopback, a private address, cloud metadata, or redirects or re-resolves there | The proxy refuses before connecting. |
| AC-5 | A user sends ids of another principal (message, attachment, event, operation, proxy token) | Same answer as for a missing id; the event stream carries nothing foreign. |
| AC-6 | Another site, or a sibling host name, posts JSON to send mail or create a rule | Refused (9.4). |
| AC-7 | Another site frames cowlook | Refused by policy. |
| AC-8 | Deep nesting, style bombs, MIME bombs, rules with a frequency of seconds | Budgets apply, the host survives, the message becomes "cannot be displayed safely". |
| AC-9 | Attacker holds a database dump | Dumps contain no session and no app password at all; a copy of the live database holds them only encrypted; everything else needs the key ring, which is in no dump. |
| AC-10 | Request parameter names another mailbox | No effect: no call to the broker takes a mailbox (8.3). |
| AC-11 | R2: password guessing through cowlook's sign-in form | Throttled per address and account (`03`, 6.4). |
| AC-12 | Attachment `invoice.html` or `logo.svg` opened directly | Downloaded, or inert under the sandbox policy; never rendered in the origin. |
| AC-13 | Holder of a domain grant writes as a colleague | Server decides; audit record (`07`). |
| AC-14 | R1.1: hijacked session adds an external redirect rule | Audit record; optional domain policy (14.4). |
| AC-15 | Mailbox deleted and recreated, or disabled | Cache purged and nothing inherited (D-67); sessions end within the hour. |
| AC-16 | Next person at a shared device | Sign-out ends the sessions at cowlook and mailcow (`03`, 3.6), nothing readable through Back, cache cleared. With "This is a shared computer" closing the browser is enough. Attachments were never stored in the browser's cache (9.1). |
| AC-17 | File name with a right-to-left override or path separators | Neutralised (6). |
| AC-19 | **Password reset after phishing.** An attacker signed in to cowlook once with a stolen password. The administrator resets the password, perhaps deletes unknown app passwords. | Within the hour, and at once when the owner signs in again, every cowlook session of the mailbox is over and cowlook's app password is gone; neither returns without a new sign-in at mailcow (D-103). A message still waiting is not sent (D-122). Rules and forwarding addresses the attacker created remain: the operator's guide tells how to look for them (R1.1). For mailboxes whose password lives in LDAP or at an identity provider: `session end`. |
| AC-20 | **Compromised server without the broker's secrets.** Code runs in the server process and speaks to the broker as it likes. | It obtains no mailbox that nobody signed in to, no administration right at mailcow, no app password without a fresh one-time code, and no grant beyond 31 days or a password change. The list of grants cannot be edited from there. What it does get is in `00-core`, 3.7. |
| AC-21 | **Mail submission from the mailcow host.** A compromised container on that host hands mail to Postfix without a password and with any sender. | cowlook cannot prevent it: Postfix counts local containers to its own network on every port. cowlook itself never does it (SI-15). The guide recommends a host of its own (`02`, 10.2); mail logged by Postfix without a login name is the trace. |
| AC-21a | **cowlook in mailcow's own Docker network**, if the operator lets it join. Whoever has taken over the server reaches `dockerapi`, which needs no password and holds Docker's socket. | Joining is optional and never proposed while mailcow's ports answer. The set-up warns about a network with `dockerapi`, and the guide shows a small one without it (`02`, 3.1). |
| AC-21b | **The settings of SOGo**, which somebody gives to cowlook to take over filters and signatures, or which the operator opens for it (02, 5.3a). They hold passwords of other mailboxes and private keys. | The browser picks out seven entries and sends nothing else; the server reads only these, stores nothing of the rest and logs none of it. The address in mailcow's nginx is not there by default. With it, whoever has a password of a mailbox for calendars can read its settings in SOGo; the guide says so and advises to delete it after the move. |
| AC-22 | A one-time code stolen from the browser's address bar or a log | Useless: single use, 30 seconds, and only together with `state` and correlation cookie (`03`, 4.2). |

### 2.6 Security invariants

These rules hold everywhere. A change that breaks one needs a decision-log entry.

- **SI-1** Third-party markup (mail bodies, event descriptions, imported signatures, contact notes) reaches a browser only as output of `Cowlook.Rendering` and only inside the sandboxed frame component. `MarkupString`, `innerHTML`-style interop and raw-HTML helpers are banned by analyser everywhere else. The single exception is the compose editor under the conditions of 3.11 (D-76).
- **SI-2** Nothing edits pipeline output as text after serialisation, on the server or in the browser. Clients change frame state only through DOM attribute and property calls.
- **SI-3** The mail frame never gets `allow-scripts`, `allow-forms`, `allow-top-navigation`, `allow-downloads` or `allow-pointer-lock`.
- **SI-4** The browser never fetches a third-party URL on behalf of mail content. The server fetches such URLs only through `IOutboundHttp`.
- **SI-5** Credentials and trusted headers are attached only by clients bound to a configured endpoint, and never follow a redirect to another scheme, host or port.
- **SI-6** Every id in a request is resolved through the session's principal and its accounts. A foreign id gets the same answer as a missing one.
- **SI-7** GET and HEAD never change state. Sign-out is not a GET.
- **SI-8** Secrets never appear in identity claims, URLs, logs, traces, exception messages, problem details or the database in clear, and never come from environment variables (D-68).
- **SI-9** File bytes leave the server only through the file response helper of section 6. No response carries sender-derived markup with an HTML content type.
- **SI-10** Statements about a message (sender, authentication result, external tag, link warnings, signature state) are drawn by the shell from server-computed fields, never inside the frame.
- **SI-11** Absolute URLs are built from a configured public base URL, never from the `Host` header. If several are configured, the header only chooses among them (`03`, 4.2a). Redirects after sign-in are local, or lead to another configured address.
- **SI-12** Every parser of hostile input runs under explicit budgets and fails closed. No recursion depends on input depth.
- **SI-13** Synchronisation never parses bodies (D-45); no parser of message content runs without a user's action. The calendar part of an invitation is parsed when the user opens the message (D-111).
- **SI-14** IMAP, ManageSieve, SMTP, Sieve text, SQL and header values are produced by encoders, never by concatenating user data. CR, LF and NUL are rejected in addresses, header values and folder names.
- **SI-15** cowlook never grants sender rights and never submits without authentication, not even where the server would accept it (D-19, D-21).
- **SI-16** No personal data leaves to third parties: no telemetry, no external fonts, scripts, avatars or link previews. The optional daily look for a new version (D-117) asks the container registry for the tags of the image, without an account, and sends nothing about the installation, not even its version. The registry sees the address of the server, as it does at every `docker compose pull`.
- **SI-17** The server process never holds mailcow's API key or the OAuth2 client secret; it refuses to start when it can read them (D-102).

## 3. HTML mail rendering pipeline (D-45, R1.0)

### 3.1 Layers and ownership

| Layer | What | Where |
|---|---|---|
| 1 | Server pipeline: parse with scripting off, delete, allow-list, post-process, serialise once, verify | `Cowlook.Rendering` |
| 2 | Sandboxed frame without script | `SandboxedFrame` and its `frame` module in `Cowlook.UI` |
| 3 | Content security policy inside the frame: inline styles and cowlook-served images only | meta element written by layer 1; intersected with the shell policy (9.2) |

Each layer is tested alone (14.1). The sanitiser library had seven advisories in 2026, so layer 1 is assumed to fail at some point. HtmlSanitizer is pinned to at least 11.0.103, which fixes the advisory of 2026-12-22 (quadratic processor time in style sheets, D-45).

**Links are the weak spot of layer 2.** Links open in a new window, and `allow-popups-to-escape-sandbox` frees that window from the sandbox. The sandbox therefore does not stop a `javascript:` link that opens a new window. Two other layers do: the URL allow-list of 3.4, and the inherited script policy without `'unsafe-inline'` (9.2). G12 tests such a link in every engine.

### 3.2 Renderer contract

**Today** the interface is `IMessageRenderer` in `Cowlook.Core/Rendering`: `Render` takes the raw message and finds text, pictures and attachments itself, `RenderBody` takes parts.
`RenderOptions` has functions that give the address of an inline picture and of a remote one (null: blocked). They run inside the pipeline, so the host may not
do any input or output in them. `IMessageReader`, `IQuoteRenderer`, `IOutgoingHtmlSanitizer` and `IMessageComposer` stand beside it for the other uses (3.11, 07).

```csharp
public interface IMailHtmlRenderer            // Cowlook.Rendering
{
    // Pure function: no I/O, no clock, no secret, no callback into the host.
    RenderedBody Render(RenderInput input, RenderOptions options);
}

public sealed record RenderInput(
    ReadOnlyMemory<byte> Content,             // decoded body part
    BodyKind Kind,                            // Html, PlainText, FlowedText
    string? Charset, bool DelSp,
    IReadOnlyDictionary<string, InlineImage> InlineImagesByContentId);  // part id and sniffed type

public sealed record RenderOptions(
    RenderProfile Profile,                    // Read, EditorQuote, OutgoingBody, OutgoingQuote
    string InlineImageUrlTemplate,            // images/parts/{messageId}/{part}, supplied by the host
    bool LinksDisabled);                      // after R1: Junk folder (4.6)
```

The renderer is free of secrets and I/O so that it can later run in a separate process without redesign (O-1). Proxy URLs are therefore not written into the HTML; the HTML carries reference numbers and the host supplies the URLs beside it (4.3).

### 3.3 Processing steps

**Today** `MessageContentService` does steps 1 and 4 and renders in `RenderPool`: at most four at once (fewer on a machine with fewer processors), at most half of them for one person, 10 seconds for each, then once more as plain
text. The renderer reads the message from its file; nobody holds a whole message in memory. There is no cache of renditions and no marker (steps 2, 3, 5, 6).

Host steps in `Cowlook.Server`:

1. Authorise the message id (SI-6).
2. Look up the rendered-body cache (3.7). On a hit, return it.
3. Check the poison marker (3.8). If set, return state `Unsafe`.
4. Load the decoded body part chosen by the body-selection rule of `04-providers-and-mail-sync.md`. If it exceeds the input budget, return `TooLarge` without parsing.
5. Write an in-progress marker (`cache.render_marker`), take a slot of the render pool, call the renderer under a watchdog.
6. Store the result or the failure state in the cache and clear the marker.

Pipeline steps in `Cowlook.Rendering` (profile `Read`):

- **P1 Decode.** Charset from the part, then byte-order mark, then meta prescan, then UTF-8, then Windows-1252. Remove NUL.
- **P2 Parse once** with AngleSharp, `IsScripting = false`, CSS object model enabled with unknown declarations and rules kept and invalid selectors tolerated. A frame without `allow-scripts` parses `noscript` content as markup; a parser with scripting on would not see it (R15 F4).
- **P3 Tree budgets.** One iterative walk counts elements, depth and attribute bytes (3.5). Over budget: stop, state `TooComplex`. Nothing recursive runs before this check.
- **P4 Pre-pass.** Record an absolute `http` or `https` `base[href]`. Delete the "deleted with content" subtrees of 3.4. Nothing else is changed.
- **P5 Sanitise** the same document with HtmlSanitizer `SanitizeDom`, configured as in 3.4. Comments are removed, which also removes conditional comments.
- **P6 Post-pass**, attribute and declaration level only. No element is renamed, moved, unwrapped or removed here; the only nodes added are cowlook's own head children.

  | Target | Action |
  |---|---|
  | `img[src]` with `cid:` | Set `src` from the inline-image template when the content id is known and the part sniffed as an allowed raster type; otherwise remove `src`. |
  | `img[src]` with `data:` | Keep only base64 PNG, JPEG, GIF or WebP whose first bytes match the type; otherwise remove. |
  | `img[src]` with `http`, `https` | Apply 4.4. Tracker: remove `src` and count it. Otherwise remove `src`, add `data-cl-r="n"` and register remote reference n. |
  | `background` attribute; `url()` in `background`, `background-image` | Register a reference of kind background. Replace the value by `var(--cl-u-n, none)`; for the attribute, remove it, add `data-cl-b="n"` and emit a rule in cowlook's style block. Honoured only in inline styles and in top-level rules without dynamic pseudo-classes; inside `@media` or with `:hover`, `:active`, `:focus`, `:target`, `:checked` the value becomes `none`, because conditional loading would report the reader's device and actions |
  | `a[href]`, `area[href]` | Resolve against the recorded base; keep `http`, `https`, `mailto`, `tel`; a fragment-only link keeps `target="_self"`. Set `target="_blank"` and `rel="noopener noreferrer"`. Run link inspection (4.6); a warned link gets `data-cl-w="n"`. |
  | Declarations | Remove `position` with `fixed` or `sticky`. Remove any declaration with `url(` outside the two background properties. Apply the colour rule of section 5. |
  | `style` elements | Remove `type`. Delete the element if it carries a `media` attribute other than `all` or `screen`. |
  | `id`, `name`, `class`, `role` | Drop values longer than 128 characters; keep `role` only for `presentation`, `none`, `img`, `heading`, `list`, `listitem`, `separator`. |
  | Root element | Keep only `lang` and `dir`. |
  | Head | Insert, in this order: policy meta, referrer meta, `base`, reset style (3.10). |

  **Today** `position`, offsets and `z-index` are removed altogether in the quote for the editor and in outgoing mail. The `title` of a link is always its real target.

- **P7 Serialise** with the sanitiser's formatter, which also encodes `<` and `>` in attribute values.
  **Today** writing and reading are repeated until the tree no longer changes, at most four times, because taking elements apart can leave a tree that a browser would
  read differently. A tree that still changes is refused.
- **P8 Verify.** Parse the output again with the P2 parser and compare it node by node with the tree that was serialised; then run a structural verifier that is independent of the sanitiser and checks every element, attribute, URL and declaration against the tables of 3.4 plus cowlook's own additions. Any difference: state `Unsafe`, log `render.verify-failed`. This catches serialise-and-reparse mutations within the parser model and errors in the post-pass. Differences between AngleSharp and real browsers are found only by the browser tests of 14.1 and contained by layers 2 and 3.
- **P9 Return** `RenderedBody` (3.6).

### 3.4 Allow-lists

Provenance: the lists are derived from the HTML and CSS specifications and narrowed from HtmlSanitizer's MIT defaults; nothing is taken from the copyleft projects (D-52). They are constants of `RenderPolicy`; a change bumps the pipeline version.

Sanitiser configuration (API names read in the source at commit 1267dcb, not executed; SEC-1):

| Setting | Value |
|---|---|
| Options | Start from `HtmlSanitizerOptions.Empty()`; never the library defaults, which allow forms, `position`, animations and filters |
| `HtmlParserFactory` | The parser of P2 |
| `KeepChildNodes` | `true` (elements not kept are unwrapped) |
| `AllowedSchemes` | `http https mailto tel cid data`, set explicitly: by default the library strips `cid:`, `data:` and `mailto:` addresses (executed). The per-attribute rule is enforced in P6 and checked in P8, because the library's URL hook does not name the attribute |
| `UriAttributes` | `href src background` |
| `UriListAttributes` | empty |
| `AllowedAtRules` | style rules and `@media` |
| `AllowDataAttributes`, `AllowCssCustomProperties` | `false` |
| `DisallowCssPropertyValue` | A non-backtracking pattern that rejects `<`, `>`, `var(`, `env(`, `expression(`, `image-set(`, `image(`, `cross-fade(`, `element(`, `paint(` |
| `FilterCssRule` | Rejects rules whose selector text contains `data-cl-` or `--cl-`; counts rules for the budget |
| Removal events | Count only, for `RenderStats` |

Elements kept:

```
html head body style
div span p br hr pre blockquote center h1 h2 h3 h4 h5 h6
a img map area
table thead tbody tfoot tr td th caption col colgroup
ul ol li dl dt dd
b i u s em strong small big sub sup strike tt font code kbd samp var cite q abbr acronym
address dfn del ins mark time bdi bdo wbr
figure figcaption section article header footer nav aside main details summary label
```

Deleted with content (P4):

```
script noscript template iframe frame frameset object embed applet svg math
title link meta base
input select option optgroup textarea datalist output keygen meter progress
canvas audio video source track xmp plaintext listing noembed noframes dialog slot
```

Unwrapped, children kept: `form`, `button`, `fieldset`, `legend`, `picture` and every element not named above, including unknown and office-suite elements. The `form` element itself is unwrapped, because some senders wrap the whole body in one (D-98). `picture` is unwrapped so that its fallback `img` survives.

Attributes kept (everything else is removed, including every `on*` attribute, `srcset`, `ping`, `action`, `formaction`, `poster`, `target`, `rel`, `tabindex`, `accesskey`, `contenteditable`, sender `data-*`, `srcdoc`, `nonce`, `referrerpolicy`, `loading`):

| Scope | Attributes |
|---|---|
| Any element | `id class style title lang dir role hidden aria-label aria-labelledby aria-describedby aria-hidden aria-level` |
| Presentation | `width height align valign bgcolor color border cellpadding cellspacing colspan rowspan nowrap face size hspace vspace span scope headers abbr summary start reversed value type clear noshade open datetime` |
| `a`, `area` | `href shape coords`, `name` on `a` |
| `img` | `src alt usemap ismap` |
| `map` | `name` |
| `body`, `table`, `td`, `th` | `background`; on `body` also `text link vlink alink` |

URL schemes:

| Place | Kept | Then |
|---|---|---|
| `a[href]`, `area[href]` | `http https mailto tel` | P6 |
| `img[src]` | `cid`, `data` (four raster types, base64), `http https` | mapped, checked, or turned into a reference |
| CSS `url()` | as `img[src]`, in `background` and `background-image` only | reference or `none` |
| Everything else | removed: `javascript vbscript file blob ftp about` and unknown schemes; relative URLs without a recorded base | |

URLs longer than 8,192 characters, with control characters, or with user information in an image URL are removed. Hosts are normalised to A-labels before inspection.

CSS properties kept:

```
color opacity color-scheme
background background-color background-image background-position background-repeat
  background-size background-clip background-origin
border and all border-* longhands except border-image*; border-radius; outline*; box-shadow
margin* padding* width height min-* max-* box-sizing
display visibility float clear overflow overflow-x overflow-y vertical-align
position top right bottom left z-index
flex* order align-content align-items align-self justify-content gap row-gap column-gap grid*
border-collapse border-spacing caption-side empty-cells table-layout
font font-family font-size font-style font-variant font-weight font-stretch line-height
letter-spacing word-spacing text-align text-align-last text-decoration* text-indent
text-transform text-overflow text-shadow white-space word-break word-wrap overflow-wrap
hyphens direction unicode-bidi writing-mode tab-size quotes
list-style list-style-position list-style-type
columns column-* object-fit object-position image-rendering
break-* page-break-* orphans widows
```

Not kept: `all`, `content`, `counter-*`, `cursor`, `filter`, `mask*`, `mix-blend-mode`, `background-blend-mode`, `transform*`, `perspective*`, `animation*`, `transition*`, `pointer-events`, `user-select`, `resize`, `list-style-image`, `border-image*`, custom properties, vendor-prefixed and office-suite properties. At-rules other than `@media` are removed: `@import`, `@font-face`, `@keyframes`, `@namespace`, `@page`, `@supports`, `@layer`, `@container`, `@property`.

### 3.5 Budgets

The values are calibrated by SEC-1. They are constants and belong to the tested pipeline version. **Today** they are the ones below and two more: 200,000 nodes for each
message and 256 attributes for each element. They were not calibrated on real mail; 10,000 elements with a style each took 1 to 2 seconds on a busy
machine, so very large styled letters can become plain text. The last two rows are built as in 3.3.

| Budget | Default | On excess |
|---|---|---|
| Decoded HTML part | 2 MiB | `TooLarge`; nothing is parsed |
| Decoded text part | 1 MiB | truncated, flag set |
| Elements | 50,000 | `TooComplex` |
| Tree depth | 256 | `TooComplex` |
| Total attribute bytes; one attribute value | 4 MiB; 64 KiB | `TooComplex`; attribute dropped |
| `style` elements; bytes per element; total CSS | 32; 128 KiB; 512 KiB | excess elements deleted |
| Style rules; `@media` nesting | 5,000; 3 | excess rules dropped |
| Remote references; links | 200; 5,000 | excess dropped and counted |
| Serialised output | 4 MiB | `TooComplex` |
| Cooperative time check between steps | 2 s | `TooComplex` |
| Watchdog, wall clock | 10 s | request answers `Unsafe`; the marker stays and becomes a poison marker |
| Render pool | max(2, cores / 2) dedicated threads; queue 100; 2 concurrent per principal | queue full: `server-busy`, the client retries |

HtmlSanitizer and AngleSharp offer no cancellation, so a running render cannot be stopped in-process. If a pool thread is still busy 60 s after its watchdog fired and a second one joins it, the process reports itself unhealthy and exits; the poison markers prevent a loop after the restart. Moving the renderer into a worker process is the hardening step after R1 (O-1).

### 3.6 Rendering result

```csharp
public sealed record RenderedBody(
    RenderState State,                 // Ok, TooLarge, TooComplex, Unsafe, Empty, Failed
    RenderSource Source,               // Html, PlainText, HtmlAsText
    string Html,                       // complete document; empty unless State == Ok
    int PipelineVersion,
    bool HasOwnColours,                // 5.1: light card in the dark theme
    bool Truncated,
    IReadOnlyList<RemoteReference> RemoteReferences,   // Index, Kind (Image, Background), Target
    int TrackersRemoved,
    IReadOnlyList<LinkWarning> LinkWarnings,           // Index, Reason, DisplayHost
    RenderStats Stats);                // counts only, no content
```

**Today** the server also gets the text form, the attachments, the invitation marker and whether the message is signed or encrypted, all from one reading. The body travels as an
ordinary member of the answer and through .NET in the browser (05, 5.5); its memory for large letters was not measured.

`Target` URLs stay on the server. The API delivers the result as one JSON answer, `Rendition` (`05`, 5.5; D-59): `html` is the document of 3.10, `meta` carries state, source, dark mode, remote content with the proxy addresses, link warnings and the facts about the sender. The `frame` module fetches it, assigns `html` to the frame and hands only `meta` to .NET, so the body never enters WebAssembly memory (D-31). No address serves sender-derived markup as a document (SI-9). For a state other than `Ok`, `html` holds the text rendition of 3.8.

### 3.7 Cache and versioning

- `PipelineVersion` is an integer constant in `Cowlook.Rendering`. It is incremented with every change to the tables of 3.4, the budgets, the reset style sheet, the colour rule of section 5, and with every version change of HtmlSanitizer, AngleSharp, AngleSharp.Css or MimeKit. A unit test pins those package versions next to the constant and fails when one changes without the other.
- Cache key: pipeline version, the effective rendering switches of 14.4, account id, hash of the decoded part, profile. One entry serves light and dark, and blocked and shown remote content, because both are switched in the browser (3.10).
- Rendered bodies live in a bounded memory cache only (`06`, 7.4), so a restart empties it. The browser revalidates its copy with an ETag made from the same key and the remote-content decision; there is no separate immutable address.

### 3.8 States and failures

| State | Meaning | What the user gets |
|---|---|---|
| `Ok` | Rendered | The frame |
| `TooLarge`, `TooComplex` | A budget of 3.5 was exceeded | The text alternative, or MimeKit's `HtmlToText` of the first 2 MiB, rendered by 3.9, with an information bar and "Download original" |
| `Unsafe` | Verification failed, the watchdog fired, or a poison marker exists | As above, with the wording "cannot be displayed safely" |
| `Failed` | Decoding or the back end failed | A problem from the API instead of a rendition; retry action |
| `Empty` | No renderable part | No frame; the pane states that the message has no content |
| Loading | | A skeleton; the frame element is created only when the rendition has arrived |
| Frame did not load within 2 s | A policy or the browser blocked it | The pane offers the text rendition (`?format=text`); the client logs the event |

Poison marker: the hash of the decoded part and the pipeline version, without account, so that one hostile mailing trips once and not once per recipient. A marker older than the pipeline version is ignored.

### 3.9 Plain text and linkification

1. `text/plain` is converted by a converter of cowlook's own, also format=flowed with the `delsp` parameter. It escapes all markup. MimeKit's converter makes an element of every line and would use up the budget of a long text.
2. The result passes steps P2 to P9 unchanged. There is no second path into the frame.
3. Links are created only for `http`, `https` and `mailto`. The link text is always the complete URL. Bare mail addresses and hosts that begin with `www.` stay text.
4. Quote levels become nested `blockquote` elements; the text keeps its line breaks through `white-space: pre-wrap` in the reset style.
5. The user setting `mail.readingPane.preferPlainText` and the operator switch `Rendering:TextOnly` force this path. For a message without a text part the text is derived with `HtmlToText`.

### 3.10 Frame embedding contract

The document that the pipeline emits:

```html
<!doctype html>
<html lang="..." dir="...">
<head>
<meta http-equiv="Content-Security-Policy"
      content="default-src 'none'; img-src {image-prefix} data:; style-src 'unsafe-inline'; form-action 'none'; base-uri 'none'">
<meta name="referrer" content="no-referrer">
<base target="_blank">
<style data-cl="reset">/* zero-specificity defaults for light and dark, no url() */</style>
<!-- sanitised sender style elements follow -->
</head>
<body>...</body>
</html>
```

`{image-prefix}` is the absolute address of `api/v1/images/`, the only prefix under which cowlook serves images for the frame (`05`, 5.7). It is used instead of `'self'`, so that no other address of the origin can be loaded as an image, and so that the meaning of `'self'` inside a `srcdoc` document does not matter (unverified, G12).

| Aspect | Rule |
|---|---|
| Element | `<iframe sandbox="allow-same-origin allow-popups allow-popups-to-escape-sandbox" srcdoc title referrerpolicy="no-referrer">`, declared in one place in `SandboxedFrame`. A component test fails on any other sandbox value (SI-3). |
| Loading | `MessageFrame` hands the document to its script module, which assigns it to `srcdoc` unchanged (SI-2). |
| Policy | The meta policy above, intersected by the browser with the inherited shell policy (9.2). Scripts are blocked twice: sandbox and `default-src 'none'`. |
| Why `allow-same-origin` | Without script it grants the content nothing, and it lets the parent size the frame, switch attributes and load cookie-authenticated inline images. Its cost: a link to cowlook's own origin is a same-origin navigation, hence SI-7 and section 6. |
| Sizing | The parent reads the document's scroll height after load and from a `ResizeObserver` created in the parent. Maximum height 100,000 px, then the frame scrolls inside. Width is the pane width; wide content scrolls horizontally inside the frame. Unverified per engine (G12); fallback: fixed height with inner scrolling (`11`, 8.2). |
| **Today** | The component is `MessageFrame` in `Cowlook.Client`; no test guards its sandbox value yet. Pictures that may be shown have their address in the document already; the bar asks for a new rendition. There is no listener for links and no limit of live frames. The print frame has the sandbox `allow-same-origin allow-modals`, without scripts |
| Theme | The parent sets `data-cl-theme="dark"` on the root and `color-scheme` on the frame element (5.1). |
| Remote content | The parent sets `src` on every `img[data-cl-r]` from the reference table, sets each `--cl-u-n` custom property on the root to `url("...")`, and sets `data-cl-images="on"`. Inline images load without this step. |
| Links | New tab, no opener, no referrer, only the schemes of 3.4. No top navigation. `mailto:` opens compose when the parent's click listener works in the engine (unverified, G12); otherwise the browser's handler. Warned links are listed in an information bar in every case and additionally ask for confirmation where the listener works. |
| Printing | A second, hidden frame with `sandbox="allow-same-origin allow-modals"` receives the same document; the parent adds the header block (subject, sender, recipients, date) through DOM text nodes and calls `print()` on it. Always light. Unverified (G12); fallback: print the shell with a print style sheet. |
| Limits | At most 20 live frames per conversation (`11`). |

Fallbacks if G12 fails for an engine: (F1) a URL-loaded frame document whose response carries the policy as a header including `sandbox`, served only when `Sec-Fetch-Dest` is `iframe`; (F2) an opaque-origin frame, which needs capability addresses for images and loses automatic height. Both need a decision-log entry.

### 3.11 Profiles for other consumers

| Profile | Consumer | Differences from `Read` |
|---|---|---|
| `Read` | Reading pane, print, quote preview, event descriptions (`09`), signature preview | Baseline |
| `EditorQuote` | "Edit quoted text" (D-76; `../specs/ui-03-compose-and-identities.md`): the editor rendition of the quote | Fragment, not a document. No `style` elements, no `id`, `name`, `class`; inline styles only; remote images replaced by their alternative text; no cowlook head |
| `OutgoingBody` | Every draft save and send (D-34; `07`) | Input is editor output, or HTML somebody has written themselves. Inline styles only: rules of style blocks are written into the elements first, except those of a quote (since 2026-12-31); `class` kept only for `cowlook-signature` and `cowlook-quote`; no display steps (P6 image, link-target and colour rows are skipped); colours of the editor's dark mode are flattened to the light value; any address under cowlook's public origin that is not a recognised inline-image reference is removed. The result reports whether anything beyond normalisation was removed |
| `OutgoingQuote` | The original appended at send while the quote block is "attached" | `Read` allow-lists including `style` elements; no display steps; remote URLs stay as the sender wrote them |

**Editing the quoted original (D-76).** **Today** the quote always stands in the text (07, `../plan/08-autonomous-decisions.md` row 16), so there is no opaque block and no constant to switch it off. The editor is a frame with a document of its own, so third-party markup never enters the shell's DOM. It is protected by layer 1 with the stricter profile and by the inherited shell policy, which forbids inline script, event handlers and remote loads; the frame has no `sandbox` attribute, because the editing functions need its document. Outgoing mail never contains a cowlook address (test in 14.1).

For `graph` back ends (R3) the service's pre-cleaned body may be used as input but never instead of this pipeline.

## 4. Remote content (D-46, D-112, R1.0)

### 4.1 Policy

| Situation | Behaviour |
|---|---|
| Default | Blocked. The pane shows an information bar with "Show once" and "Always show from this address". |
| Automatic loading | The From address is on the principal's list, the message is not in the Junk folder, and neither the user nor the operator has switched remote content off. No condition on authentication results: the proxy hides the reader, so a forged sender learns no more than the time of opening (D-112). |
| Show once | The client asks for the body again with `?remote=true` (05, 5.5). In the Junk folder it should ask for confirmation; **today** it does not. |
| Trackers (4.4) | Never loaded, also when content is shown. |
| User setting `mail.readingPane.neverLoadRemoteContent` | No bar actions; nothing loads, list or not. |
| `RemoteContent:Enabled` off | The proxy is disabled; the bar says that remote content is unavailable on this server. |
| Loading everything for every sender | Not offered (D-46). |

Fetching happens when the user opens the message, never at delivery: early fetching would confirm every address to senders.

### 4.2 List of allowed senders

An entry is one address (lower case, host as A-label) with its creation time (`core.trusted_sender`), at most 1,000 per principal, edited in settings (`../specs/ui-04-settings-rules-and-view.md`, 12.2; **today** without a limit). Entries for whole domains follow after R1. The list has nothing to do with the junk filter; mailcow's own pages hold the sender lists of the spam filter (D-114).

### 4.3 References, proxy and binding

**Today** the token holds the person and the target, encrypted with the purpose of rule 2, and ends after two hours. It is only made where pictures may be shown, so having it is
the permission: there are no grants (rule 6), and the proxy looks neither at the message nor at the policy again. It is bound to the person and not to the message,
so criterion 6 of section 15 holds in its first part only.

1. The pipeline numbers remote references; the HTML holds only numbers (3.3).
2. For each loadable reference the host mints a token with data protection, purpose `Cowlook.RemoteContent.v1`, over account id, message id, reference number, kind and target URL. The proxy address `images/remote/{token}` carries only the token. The target is therefore neither visible in proxy logs nor usable for another message.
3. The proxy checks, in this order: session; fetch metadata (`Sec-Fetch-Site: same-origin`, `Sec-Fetch-Dest: image`); the token; that the session's principal may read that account and message now (SI-6); the policy of 4.1 at this moment, or a valid grant; rate limits (9.5). Then it fetches through `IOutboundHttp` with the image profile (7.3). The server keeps no copy in R1; the browser caches the answer (9.1).
4. The answer goes through the file response helper with the detected type. Upstream headers are dropped.
5. Failures answer 403, 404, 429 or 502 with an empty body, never a redirect and never upstream text.
6. A "show once" grant is a time-limited data-protection token, purpose `Cowlook.RemoteGrant.v1`, bound to session id and message id. The client appends it to the proxy addresses as `?grant=`.

The policy inside the frame makes a direct request impossible even if step 1 missed a URL (D-46). Such an attempt raises a policy violation report (9.2), which means a pipeline defect and is logged as `render.csp-violation`.

### 4.4 Tracking images

R1 has one static rule, applied in P6: an image is never loaded if its declared width or height is 2 px or less, or if the image or its parent is hidden (`hidden`, `display:none`, `visibility:hidden`, zero opacity, zero maximum size). The bar reports "n trackers blocked". An image that turns out to be 1 by 1 pixel only after fetching is answered with cowlook's own transparent pixel (**today** it is passed on).

After R1 (D-114): a list of known tracker hosts, learned patterns per account, a server-side cache of fetched images, and stripping of tracking parameters from links.

### 4.5 Authentication results

The question is whether the mail server confirmed the sender by DMARC. The answer is in the `Authentication-Results` field, and senders can write such fields too: mailcow's filter removes only the **first** one it finds and does not evaluate authenticated submissions (read from source). A forged field with the right server name can therefore survive.

**R1 rule: warn, never trust.** **Today** the first field must begin with the host name of the back end and contain `dmarc=fail`; it is compared as text and not parsed, and `reject` and `quarantine` do not count. Then the message says that the sender is forged. Take the first `Authentication-Results` field whose identifier is the mailcow host name, parse it with MimeKit's `AuthenticationResults.TryParse`, and never search its text. If its `dmarc` result is `fail`, `reject` or `quarantine`, the shell shows a warning bar. Any other result, or none, shows nothing; there is no "verified" mark. A forged pass can thus only hide a warning, and no function depends on the result (D-111, D-112). For `graph` there is no verdict until `13` proves the format.

**Full design (after R1, with the sender lists of D-114; SEC-5).** Decisions that rest on the result, such as a safe-sender list, need the field added at reception, identified by its **position**, never by its server name alone. Inputs are the server's identifier (T) and its own host names (M).

1. From the top, find the first `Received` field whose `by` host is in M and whose `with` protocol is not an LMTP variant. Call it R. None within the first 20 fields: result `NoData`.
2. If R's protocol keyword marks an authenticated session (`ESMTPA`, `ESMTPSA`): result `LocalSubmission`. The server did not evaluate this message.
3. Otherwise take the first `Authentication-Results` field between R and the next `Received` field; mailcow's filter inserts its field directly after its own `Received` field. None, or an identifier outside T, or a parse failure: `NoData`.
4. DMARC counts as passed only if the `dmarc` result is exactly `pass` and its `header.from` property, when present, equals the domain of the single From address.

Whoever can inject mail past the server's filter, for example from inside mailcow's network, can forge even this result.

### 4.6 Sender and link indicators

All are computed on the server and drawn by the shell. **Today** all rows for R1 exist. External, Reply-To and the name are worked out in the client (`SenderNotices`) from the header and the domains the person can send from, because the header is there before the body. The visible text of a link counts as an address also inside a sentence, if it begins with `http` or `www`, and characters without a shape are ignored. Text that is hidden by style still gets around it (risk 8).

| Indicator | Rule | Tier |
|---|---|---|
| Address beside the name | Always | R1 |
| External | From domain is none of the domains of the account's address and of its exact grants | R1 |
| Failed check | The mail server's DMARC result is a failure (4.5) | R1 |
| Reply-To differs | Reply-To domain differs from From domain | R1 |
| Name contains another address | Display name contains an address other than the actual one | R1 |
| First-time sender | Address unknown to the suggestion index (D-26) | after R1 |
| Bidirectional controls | Removed from names, subjects and file names | R1 |
| Link warning `text-host-mismatch` | The visible text looks like a URL with another host | R1 |
| Link warning `confusable-host` | Mixed-script or confusable internationalised host; shown as A-label | R1 |
| Link warning `ip-host`, `userinfo` | Literal address as host; user information in the URL | R1 |
| Links off in Junk | Rendition without links, with "Enable links"; needs a parameter of the body call (`05`) | after R1 |

## 5. Dark mode for message bodies (D-113)

### 5.1 R1.0: dark without own colours, otherwise a light card

One rule, decided on the server in P6 and delivered as `darkMode` (`05`, 5.5: `dark` or `lightCard`):

1. Collect every colour the message sets: the attributes `bgcolor`, `color`, `text`, `link`, `vlink`, `alink`, `background`; the declarations `color`, `background`, `background-color`, border and outline colours, inline and in style rules.
2. A colour counts as **own** unless it repeats the default: black, `windowtext`, `inherit` or `initial` for text; white, `transparent` or `initial` for a background; anything for a link in a style rule. Office programs write such defaults into almost every person-to-person message.
   Grey borders do not count either; otherwise nearly every answer from Gmail or Outlook would be a light card.
3. No own colour: default backgrounds are removed from the output, default black text becomes `canvastext`, and `color-scheme` and rules for `prefers-color-scheme` are dropped. The reset style gives canvas, text and link colours for light and dark; the look in the light theme does not change. The message is shown dark in the dark theme.
4. At least one own colour: nothing is changed. In the dark theme the message appears as a light card inside the dark interface.

The reset style is the only place with dark values: canvas `#292929`, text `#FFFFFF`, link `#479EF5` (`../specs/ui-01-design-system.md`, D-78). The parent switches by setting `data-cl-theme="dark"` on the frame root and `color-scheme: dark` on the frame element, without fetching anything. The user can flip a single message (not saved; **today** missing, like the setting that follows); the setting `appearance.lightReadingPane` shows all bodies light. Printing is always light. Compose never sends dark colours (3.11, D-34).

Known limit: a dark logo on a transparent background in a message without own colours is hard to see; the switch per message is the remedy.

### 5.2 Full design (after R1.0, WP-505)

Coloured messages are mapped instead of shown on a card. Constants belong to the pipeline version; SEC-2 measures quality and cost on 200 real mails before they are frozen. If SEC-2 fails, the light card stays.

It runs on the server in P6, needs no script in the frame, and the toggle is one attribute (R15). Constants: the dark values of 5.1, base lightness B = 16.59 (CIE L* of the canvas), contrast threshold 4.5.

1. **Collect** colours from: `bgcolor`, `color`, `text`, `link`, `vlink`, `alink`; inline declarations; declarations of style rules outside dark media blocks. Properties: `color`, `background-color`, the colour part of `background`, border and outline colours, `text-decoration-color`. Gradients, shadows and images are not touched.
2. **Parse** each value to sRGB and alpha: hexadecimal, `rgb()`, `rgba()`, `hsl()`, the named colours. `currentColor`, system colours and anything unparsed are left alone.
3. **Transform** (the published formula of the MIT-licensed roosterjs, R15): convert to CIE L\*a\*b\* (D65); `L' = (100 - L) * (100 - B) / 100 + B`; a, b and alpha unchanged; convert back and clip. The formula has a fixed point near L = 54.5.
4. **Backgrounds** are mapped only when L is above the fixed point. White becomes the canvas; `#F4F4F4` becomes `#303030`; a dark or saturated mid-tone background such as `#0057B8` stays.
5. **Text and line colours** are mapped only when their contrast against the effective background is below 4.5. The effective background is, for inline declarations, the nearest ancestor with an explicit background after its own mapping, else the canvas; for a style rule it is the background declared in the same rule, else the canvas. If the transformed colour still fails, L is raised until 4.5 is reached. Examples against the canvas: `#333333` becomes `#CDCDCD`, `#666666` becomes `#9B9B9B`.
6. **Emit.** Each distinct pair of colour and role gets a number. A declaration value becomes `var(--cl-n, <original as rgb()>)`; the original is written from the parsed numbers, never copied from the sender's text. Presentation attributes are left in place and get a zero-specificity rule, `:where(html[data-cl-theme="dark"] [data-cl-c="n"]) { ... }`, placed before sender styles so that the cascade order of the original is preserved. One generated rule `html[data-cl-theme="dark"] { --cl-1: ...; }` carries the dark values. In light state the variables are undefined and every `var()` falls back to the original.
7. A message that declares dark support itself (`color-scheme` with `dark`) is not mapped; its own dark rules apply. More than 2,000 variables: light card.

## 6. Attachments (D-45, R1)

One helper, `SafeFileResult` in `Cowlook.Server`, produces every response that carries file bytes (the content class of `05`, 5.7): attachments, inline images, proxied images, the raw message, exports. An analyser bans the framework's file and stream results elsewhere (SI-9).

| Rule | Detail |
|---|---|
| Content type | From a server-side map keyed by the type detected from the first bytes; `application/octet-stream` otherwise. The type declared in the MIME part is never echoed for inline display. |
| Disposition | `attachment` with an RFC 6266 file name, except `inline` for the preview list when the request asks for a preview. |
| Browser cache | `no-store`: an attachment never stays on the disk of the computer after the session. Only inline images are cached, privately (9.1). |
| Headers | The file row of 9.1: `nosniff`, `Content-Security-Policy: default-src 'none'; sandbox`, `Cross-Origin-Resource-Policy: same-origin`. |
| File names | Control characters, bidirectional controls, path separators and leading dots removed; 255 bytes at most (**today** 200, and 100 characters for the messages of an exported folder); `attachment` when nothing is left. |
| Preview list | R1: PNG, JPEG, GIF, WebP through an `img` element of the shell; plain text up to 1 MiB, fetched and shown as text. After R1: `message/rfc822` through this pipeline, three levels deep; `text/calendar` and vCard through cowlook's own components. |
| Never inline | HTML, XHTML, SVG, XML, scripts, office documents. |
| PDF | **Today** shown in a new tab on request (`?pdf=true`), if the file begins with `%PDF-`; everything else is a download as before. The answer has the policy of every other file, sandbox included. The viewers of Chromium and Firefox work with it; Safari was not tried (SEC-6). |
| Images | No server-side decoding and no thumbnails in R1; only header bytes are read (type, size in pixels). |
| Direct opening | Every file address is a GET without side effects that needs the session; opened in a tab it downloads. |
| Dangerous types | The pane warns before downloading executable and script types (should). cowlook does not scan; mailcow scanned at delivery and scans submissions. |
| "Download all" | A zip built by the server with sanitised names, at most 1 GiB. |
| **Today** | Pictures are shown in the shell, and text files as text: the server decodes the first MiB (`PlainText`) and refuses what holds zero bytes; the shell shows it as text and never as markup. Before a dangerous type is downloaded, also in an archive, a question names the file and the address of the sender. The list is `RiskyFiles` in `Cowlook.Client.Core`: programs, installers, scripts, shortcuts, disk images, and office files with macros; the ending decides, because it is what the system of the reader goes by. There is no analyser |

## 7. Hardened outbound HTTP client (D-47, R1)

**What a forged request could reach:** ports published on the host, the operator's network, cloud metadata addresses and cowlook's own database. cowlook is not on mailcow's network.

### 7.1 Two classes of outbound HTTP

| Class | Destination chosen by | Used for | Rules |
|---|---|---|---|
| Hardened client, `IOutboundHttp` | A sender or a user | Image proxy; calendar files (`09`, 12.1) | This section. Never a credential. |
| Calendar servers a person adds (**today**; `09`, 12.1) | A user | CalDAV | The addresses of this section, checked by the same `OutboundGuard`; the credential of this source and no other; `https` only, except on the machine itself; no redirect to another host; a neighbouring host of the same domain only if the server names it as the home of the calendars |
| Configured-endpoint clients | The configuration file or the build | In the broker: mailcow's administration API and OAuth2 endpoints. In the server: the broker, DAV, the container registry of D-117 (`ImageRegistry`; for a token it follows the address the registry names, `https` only, and the token goes back to the registry alone); R3 Graph | Scheme, host and port fixed by configuration; TLS validated; automatic redirects off; a redirect is followed by hand only to the same scheme, host and port (`09`, 4.6); credentials attached by a handler bound to that endpoint (SI-5); no proxy from the environment; response size caps; XML with DTD processing prohibited |

No other code creates an `HttpClient` or a socket for HTTP; an analyser enforces it. Interface and implementation live in `Cowlook.Core` (D-63). **Today** the client is `RemoteImageClient` in `Cowlook.Server`, for pictures and for leaving a mailing list with one request (RFC 8058). That request goes only to an `https` address the message itself names, on the click of the person, carries nothing but the fixed text of the standard, and follows no redirect.

**Today** `OutboundGuard` in `Cowlook.Server` opens every connection of this class: it resolves the name, checks every address and connects to exactly these. `RemoteImageClient`, `CalendarFeedClient` and the CalDAV client for added servers use it. For calendars two rules of 7.3 differ: `https` may use any port, because providers do, and `Outbound:AllowedCalendarNetworks` opens networks that are not public, for a server in the same company. An address that is not allowed gives the same answer as one that does not respond.

### 7.2 Contract

```csharp
public interface IOutboundHttp
{
    Task<OutboundResult> FetchAsync(OutboundRequest request, CancellationToken ct);
}
public sealed record OutboundRequest(Uri Url, OutboundProfile Profile, string? IfNoneMatch = null);
public enum OutboundProfile { Image }     // after R1: CalendarFeed
public sealed record OutboundResult(
    OutboundStatus Status,            // Ok, NotModified, DeniedScheme, DeniedPort, DeniedAddress,
                                      // TooManyRedirects, TooLarge, Timeout, WrongType, UpstreamError
    string? DetectedMediaType, Stream? Body, long Length, string? ETag, TimeSpan? MaxAge);
```

### 7.3 Rules

| Control | Rule |
|---|---|
| Scheme, port, form | `http` and `https`; ports 80 and 443; no user information |
| Resolution | Resolve the host. Normalise every address: IPv4-mapped and NAT64 forms are checked as their IPv4 address. If any address is denied, the request is denied. |
| Denied IPv4 | `0.0.0.0/8 10.0.0.0/8 100.64.0.0/10 127.0.0.0/8 169.254.0.0/16 172.16.0.0/12 192.0.0.0/24 192.0.2.0/24 192.88.99.0/24 192.168.0.0/16 198.18.0.0/15 198.51.100.0/24 203.0.113.0/24 224.0.0.0/4 240.0.0.0/4` |
| Denied IPv6 | `::/128 ::1/128 fc00::/7 fe80::/10 ff00::/8 2001:db8::/32 2001::/32 2002::/16`, and mapped or translated forms of denied IPv4 |
| Denied by configuration | The hosts of every configured back end (they have their own clients), cowlook's own public host, a calendar server on another host (`Dav:BaseUrl`), its database (**today** missing; it has a private address in every supported setup, which is refused anyway), the broker, `Outbound:AdditionalDeniedNetworks`. A dot at the end of a name changes nothing. Another name that points to the public address of the mail server still gets through; name that network in the setting |
| Pinning | The connection is opened inside `SocketsHttpHandler.ConnectCallback` to the address that was checked. The host name is kept for TLS and the `Host` header. |
| Redirects | Automatic redirects off. At most three are followed by hand; each target passes every check again; `https` to `http` is refused. |
| Request hygiene | No cookies, no `Referer`, no `Authorization`, no forwarded client address, a fixed generic `User-Agent`, no proxy from environment variables |
| Limits | Connect 5 s; total 10 s, redirects included; response headers 64 KiB; body 10 MiB counted after decompression; per principal 8 concurrent (**today** missing); 32 at once for everybody; failures cached for 5 minutes (**today** missing) |
| Profile `Image` | Body must start with the signature of PNG, JPEG, GIF or WebP; never SVG. |
| Profile `CalendarFeed` (**today** `CalendarFeedClient`) | The body has to contain a `VCALENDAR`, whatever the content type says; 20 s in all, five redirects, eight at once for everybody; limits of `09`, 12.1 |

The limits are constants. Network-level egress control is the second layer (10.2). Tests cover denied addresses, forms and redirects (SEC-4); a resolver that changes its answer was not tried.

### 7.4 Notices through push services (today)

A browser that wants to be told about news while no tab is open names an address at the push service of its maker (Web Push, RFC 8030). A person could name any other address, so:

1. Only the services of Chrome, Firefox, Safari and Edge are spoken to, over `https` on port 443, through `OutboundGuard`, without following redirects (`PushClient.IsKnown`).
2. Every notice is encrypted for the one browser (RFC 8291). The service sees when something was sent, how long it is and to which browser, but not what. Whoever does not even want that does not switch it on, and the operator can switch it off for everybody with `Notifications:Push`.
3. cowlook proves who it is with a key of its own (RFC 8292). It is made at the first use and lies in `keys/push.key`, encrypted with the key ring. When it is lost, browsers agree anew the next time somebody opens cowlook.
4. A notice has a sender and a subject at most, never text of a message. "Show sender and subject" takes them out too.
5. The entry belongs to the session: signing out, "sign out everywhere", the operator's `session end` and both time limits end it. It is not offered on a shared computer. The browser keeps whose wish it was, so that nobody else who signs in there gets notices.
6. The script in the browser (`notices.js`) stores nothing and answers no requests, so no page and no message comes from it.

### 7.5 The key directory (today)

With `Publishing:Keys` cowlook answers where mail programs look for the OpenPGP key of an address (Web Key Directory, draft-koch-openpgp-webkey-service): `/.well-known/openpgpkey/{domain}/hu/{hash}` and `…/policy`. Setting it up at the web server: `02`, 3.10.

1. Whoever finds a key there takes it for genuine. So a key stands only under an address that is a mailbox of its owner on the own mail server: not under an alias, which others may have as well, not under a mailbox somewhere else, and not under whatever name the key itself claims. Whether the mailbox is still theirs is looked up at every question.
2. Nothing is published without a tick by the owner, and taking it back works at once (other servers keep an answer for ten minutes).
3. The answer holds the key with this one address. Other names in the key stay private.
4. An address without a key looks like one that does not exist, and 60 questions a minute from one place are the limit. Whoever knows an address can still find out that it has published a key; that is the purpose.
5. The audit log notes `key.published` and `key.withdrawn`.

### 7.6 DMARC reports and questions to the DNS (today)

Reports come from strangers, and everybody can send one (08, 12a). So:

1. They are read with the limits of 9.8. Everything in them is data: it is stored and shown as text, and no address in them is connected to.
2. What a forged report says counts for nothing. Somebody who sends true reports about a domain of their own only adds a domain to the choice; the page shows the one with most mail first, and a memory limit (5,000 reports, 50,000 rows for one page) holds however many they send.
3. cowlook asks the DNS for TXT entries below the domain of a report and for the names of the servers in it. It asks the name servers of its own machine only. A question can tell whoever runs the DNS of a domain that somebody reads a report about it. An answer is taken only from the server that was asked, with the number and the name of the question.
4. A report has addresses of servers, not of people. It is kept for 400 days and deleted when the person switches the reports off, or with their account.
5. Everybody sees only what has arrived in their own mailbox, so nobody needs the rights of an administrator.

## 8. Credential custody (D-48)

`03` defines sign-in, sessions, the life cycle of app passwords, the split-key scheme and every data-protection purpose; `00-core`, section 3 defines the broker. This section states what an attacker gains and the rules that protect the secrets.

### 8.1 What cowlook holds

The table in `03`, 8.7 lists every secret, its place, its life time and what a stolen database reveals.

| Attacker has | Gains (R1) |
|---|---|
| A backup set | Neither sessions nor app passwords. **Today** the addresses and passwords of added calendars, but encrypted: the key ring is in the set only with `--with-installation`. Settings, drafts, waiting messages, audit log |
| The live database | Cached mail in clear; app passwords only encrypted |
| Database and key ring | App passwords of mailboxes with a grant: four protocols, usable from anywhere, visible and revocable in mailcow. **Today** also the passwords of calendar servers people have added; whoever enters the password of an account there instead of an app password risks that account |
| The running server | The above, for everybody with a session; not the broker's secrets (AC-20) |
| The broker or its secret files | mailcow's administration, that is everything |

### 8.2 Sign-in through mailcow and temporary app passwords (D-10)

The security-relevant properties of `03`, sections 4 and 8.2:

1. mailcow ignores PKCE. The protection of the code exchange is the `state` value: random, single-use, 10 minutes, bound to the browser by a correlation cookie. The redirect address is built from the public base URL (SI-11).
2. mailcow's tokens are dropped in the broker after the profile call. Its password grant is never used.
3. A session is created only after the gate: mailbox and domain active, not shared, no password change forced, covered by `AllowedUsers`. Administrator identities have no mailbox and are refused.
4. **Known gap:** a second-factor enrolment that mailcow *demands* but that has not happened cannot be recognised. An enrolled factor cannot be bypassed (G2).
5. **Late news:** mailcow announces nothing. The broker looks every hour, at every sign-in and after every refused login. A disabled user, or an attacker whose stolen password was reset, keeps access for at most that hour (AC-19).
6. A deleted app password still works on IMAP, submission and ManageSieve for up to five minutes, because Dovecot caches logins. cowlook erases its own copy at once. Nothing re-creates a deleted app password without a new sign-in (D-103).
7. A refused credential is not tried again before the broker has confirmed it, and a circuit breaker stops the back end before mailcow's ban limit is reached (D-13; `03`, 8.1).
8. An app password works from every address, not only from cowlook's. Its life is therefore bounded: last session, password change, 31 days (`03`, 8.2).

### 8.3 The administration API key and the broker (D-102)

mailcow has only administrator-wide keys: a read-write key can create administrators. It is the most powerful secret of the installation and lives, with the OAuth2 client secret, only in the broker.

1. **Separation.** The broker is a process and container of its own without a published port, without database, without Internet access and without any input a mail sender can influence. **Today** `Quarantine:Enabled` makes an exception: subjects, senders and held back messages pass through as values of JSON, which the broker hands on without reading them (`02`, 5.5). The server reaches it over a network only the two share, with a shared token.
2. **Narrow interface.** Five calls for signing in and the grants, and **today** four for the quarantine, four for temporary addresses, two for the spam filter, one for rooms and four for fetched mail (`00-core`, 3.3), none of which names a mailbox. With them a server somebody has taken over can also loosen the spam filter of the mailboxes with a grant, list senders there, make addresses for them, and have mail brought *into* them from servers the administrator has released. It cannot send mail anywhere with them, name a server for mailcow to connect to, or touch a mailbox without a grant. What is switched off (`Quarantine`, `TemporaryAddresses`, `SpamFilter`) the broker refuses by its own configuration. mailcow checks no owner for the key, so the broker does, before every step. An app password is created only as the result of a one-time code the broker itself redeemed.
3. **Closed list of routes** at mailcow, no generic "call a route" function; entries are deleted only if they were just listed for this mailbox and carry cowlook's own label (`03`, 8.2).
4. The key is a secret file, sent only to the configured address over validated TLS. Neither it nor the bodies of these calls are ever logged; one of the answers contains password hashes.
5. mailcow's allow-list restricts the key to the broker's address. With cowlook on another host this is a real barrier. On the same host every local container appears under the same gateway address, and mailcow believes a forwarded address from any of them (`02`, 3.3); there the secrecy of the key is the only protection.
6. After the first refusal the broker stops calling until the secret file changes or it restarts, because each refusal counts as a failed login at mailcow.

### 8.4 Split-key scheme for user-typed passwords (R2, D-84)

Defined in `03`, 8.3. The security statement: the key that opens a stored password is derived from a secret in the session cookie, which the server keeps only as a hash, and the record is wrapped a second time with the server's key ring. Opening it takes the database, the key ring *and* a live cookie. Sign-out deletes the record. SEC-3 checks it before it is built.

### 8.5 Data-protection key ring

Purposes: `03`, 8.8. Location, rotation and loss: `12`, 7.9. Its own directory, never the database or the cache. The process refuses to start when the directory is not writable. In R1 the ring protects session cookies, app passwords and image addresses, none of which is in a backup set; losing it only signs everybody out. A certificate that encrypts the ring is therefore **optional** (D-115): it helps only against somebody who copies `keys/` and the database volume but not `secrets/`. From R2 on, with stored passwords, it is recommended.

### 8.6 Handling rules for all secrets

- Secrets are given by file reference only. A secret in an environment variable stops the start (D-68): on a mailcow host the environment of every container, whichever Compose project it belongs to, can be read from mailcow's network.
- Clear secrets live in one in-memory cache type with an idle limit. Byte arrays are zeroed on eviction; strings cannot be, so they are created only at the call that needs them.
- Protocol traces are off by default, are enabled per account for a limited time, and redact credentials (D-53). Request bodies, `Cookie` and `Authorization` are never logged.
- TLS with name verification on every connection that carries a credential (D-64); the only exception is the private network between server and broker.
- Core dumps are disabled for the containers.

## 9. Web hardening

### 9.1 Response headers

Set by one middleware in `Cowlook.Server`, by response class. A table-driven test enumerates all routes (14.1).

| Header | Shell and server-rendered pages | API, event stream, errors | Files (section 6) | Static assets |
|---|---|---|---|---|
| `Content-Security-Policy` | 9.2 | `default-src 'none'; frame-ancestors 'none'; sandbox` | `default-src 'none'; frame-ancestors 'none'; sandbox` | none |
| `X-Content-Type-Options` | `nosniff` | `nosniff` | `nosniff` | `nosniff` |
| `Referrer-Policy` | `no-referrer` | `no-referrer` | `no-referrer` | `no-referrer` |
| `X-Frame-Options` | `DENY` | `DENY` | `DENY` | |
| `Cross-Origin-Opener-Policy` | `same-origin` | | | |
| `Cross-Origin-Resource-Policy` | `same-origin` | `same-origin` | `same-origin` | `same-origin` |
| `Permissions-Policy` | `camera=(), microphone=(), geolocation=(), payment=(), usb=()` | | | |
| `X-Robots-Tag` | `noindex, nofollow` | `noindex, nofollow` | `noindex, nofollow` | |
| `Cache-Control` | `no-store` (D-39) | `no-store`; renditions `private, no-cache` with an ETag | **`no-store`** for attachments, previews, the raw message, archives and uploads. Only images that a message or draft shows inline: `private, max-age=86400`; proxied images `private, max-age=3600` | framework default for fingerprinted files |
| `Clear-Site-Data` | | `"cache"` on the sign-out response (browser support unverified) | | |

`Strict-Transport-Security` and the redirect to HTTPS belong to the proxy and are off in the image (D-39). The `Server` header is removed. Attachments are kept out of the browser's cache because `Clear-Site-Data` runs only on sign-out, not when a session merely expires; the cost is a second download when an attachment is opened again.

### 9.2 Content security policies

Shell (sent as a header with a per-request nonce, D-39, D-49):

```
default-src 'none';
script-src {app} 'wasm-unsafe-eval' 'nonce-{nonce}';
style-src {app} 'unsafe-inline';
img-src {app} data: blob:;
font-src {app}; connect-src {app}; frame-src {app}; worker-src {app}; manifest-src {app};
base-uri {app}; form-action 'none'; frame-ancestors 'none'; object-src 'none';
upgrade-insecure-requests;
report-uri {report-address}
```

- `{app}` is `'self'` (D-07).
- The nonce is required: the platform's inline import map is blocked without a nonce or hash; `'self'` with `'wasm-unsafe-eval'` does not suffice (D-49, verification). It is used for the import map only. `data:` and `blob:` never appear in `script-src`.
- Without `'unsafe-inline'` in `script-src` this policy is also what stops a `javascript:` link in a window opened from the mail frame (3.1). It must not be relaxed for a library.
- `'unsafe-inline'` in `style-src` is required by the component library, which renders style attributes in about a hundred components, and by the mail frame, which inherits this policy. Any later narrowing must keep the frame working.
- `upgrade-insecure-requests` is omitted when the public base URL is not `https` (development).
- Server-rendered pages (start page, signed-out) get `default-src 'none'; style-src {app}; img-src {app}; form-action {app} {mailcow}; base-uri 'none'; frame-ancestors 'none'`. `{mailcow}` is the origin of `WebUrl`: both pages contain the form that signs out there (`03`, 3.6). `/signed-out` additionally gets `script-src 'nonce-{nonce}'` for the one line that submits it.
- The policy is first deployed as report-only in the browser spike. Unverified until G12: the policy with the component library; whether `frame-src` applies to `srcdoc` frames; how inherited policies resolve `'self'` inside the frame.
- Reports go to `/reports/csp`. A violation that originates in a mail frame indicates a pipeline defect (4.3).
- **Today** the shell has the `report-uri`. The log gets the directive, the origin of what was stopped, the page and the line; for a mail frame (`render.csp-violation`, an error) only the directive and the scheme, because the sender has chosen the host. Reports about browser extensions are dropped. Checked in Chromium, Firefox and WebKit, also from inside the frame in the first two.

Mail frame: the meta policy of 3.10.

### 9.3 Cookies and sessions (D-49)

Defined in `03`, 3.1 to 3.6. What matters here:

- One cookie: `HttpOnly`, `Secure`, `SameSite=Lax`, no `Domain`. It survives closing the browser unless the user ticked "This is a shared computer" (D-104). The `__Host-` prefix stops a sibling host from overwriting it. Its content is a random secret of 32 bytes that the store holds only as a hash.
- A session row per sign-in, checked on every request, revocable, with a new id at every sign-in.
- Limits are enforced on the server, also without a further request: 7 days without activity (1 hour on a shared computer), 30 days in total (Q32). An open application counts as activity.
- Browser storage holds no token, no mail content and no setting; there is no service worker in R1 (`11`, 8.1).
- Sign-out is an unsafe-method call. It ends the session, clears the cookie and the browser cache, and leads through mailcow's sign-out. "Sign out everywhere" ends all sessions of the person.

### 9.4 Request filter

One filter, applied to the whole API group and the event stream, decides by route class (`05`, 3.3). It covers **every** unsafe method whatever the body: JSON, raw uploads and requests without a body. The framework's automatic protection does none of this. It gives no verdict for endpoints without form metadata, so a cross-site JSON POST with a valid cookie succeeded in R14's spike, and it accepts requests that carry neither `Sec-Fetch-Site` nor `Origin`. There is no CORS policy.

| Route class | `Cowlook-Client` | `Sec-Fetch-Site` | `Sec-Fetch-Dest` | Body type on unsafe methods |
|---|---|---|---|---|
| read, write, queued, simple, stream; reads included (D-88) | required | `same-origin`. If the header is absent, `Origin` must equal the public origin under which the request came, and not another one of the same cowlook; on unsafe methods a request with neither is refused | `empty`, when present | `application/json`, or no body |
| Upload (`blobs`) | required | as above | `empty`, when present | `application/octet-stream` |
| Images (`images/…`) | impossible for `img` | `same-origin`, required | `image`, required | |
| Other content (downloads) | impossible | `same-origin` or `none` | any | |
| `/auth/login` | – | framework form protection | `document` | form |
| Callbacks of external logins, `/hooks/graph/…` (D-69) | – | single-use `state` with correlation cookie; per-subscription secret | – | – |
| `/reports/csp` | – | `same-origin` when present | `report`; WebKit says `empty` | `application/csp-report`, 8 KiB at most |

- A cross-site page cannot send `Cowlook-Client` without a preflight, and no preflight is answered.
- `same-site` is refused like `cross-site`: a sibling host name is not trusted (TB3).
- Content types that a cross-site form can send (`text/plain`, `multipart/form-data`, `application/x-www-form-urlencoded`) are never accepted on an unsafe method of the API.
- `Cowlook-Principal` names the principal the client believes it works for; a mismatch is refused, so that a tab left open after a change of user does no harm (D-88). It is no authentication.
- Failure answers 403 `csrf-rejected` without detail.

### 9.5 Rate limits

Policies, partitions and numbers are in `05`, 3.12; they are constants. **Today** calendar data in a message has limits of its own (09, 10.2). Security needs a limit on: starting sign-ins per client address; everything that makes cowlook contact another server for a user (remote images, body search, sender probes, sending); concurrent rendering (3.5); concurrent uploads and streams; and the sinks that accept requests without a session. A new endpoint that does one of these gets a policy.

### 9.6 Authorisation of ids and isolation

The rules and the generated isolation suite are in `03`, section 11; the storage layers behind them in `06`, section 10. Three points are easily missed: authorisation never relies on an id being hard to guess; event-stream subscriptions, cache keys, file paths and jobs derive the account on the server; cached files are never shared between accounts, which also closes a timing side channel (R10).

### 9.7 Uploads

- One file per request, sent by the browser directly (D-31) and streamed to the directory of the drafts (06, 7.1). A quota per principal is missing. The server's body limit is raised to `Hosting:MaxUploadSize` on the upload endpoint only; the proxy's limit must not be smaller.
- mailcow accepts 104,857,600 bytes per message (R15). Base64 adds one third; client and server both check the estimate (`../specs/ui-03-compose-and-identities.md`).
- An upload belongs to a draft and goes with it. File names are neutralised as in section 6. An inline image must sniff as one of the four raster types.

### 9.8 Parser limits for hostile input

| Input | Limit | On excess |
|---|---|---|
| MIME nesting, in the structure from the server and in MimeKit | 32 | deeper parts are offered as one attachment |
| Parts per message | 1,000 | the rest is ignored, with a notice |
| MIME header length | 256 KiB; with the library's 32 KiB a letter to 500 people could not be read back | |
| Body parts for display | 3.5 | 3.8 |
| Nested `message/rfc822` preview | 3 levels | download |
| Outlook container (`winmail.dat`) | **today** its files are listed in its place, at most 200 and 40 MB; a broken one is offered as a file | their names are cleaned like those of every sender, and their types come from their bytes |
| Calendar part of a mail (R1.2), read when the user opens the message (D-111) | 256 KiB; line model with limits (`09`, 8.3) | treated as an ordinary attachment |
| Recurrence expansion (R1.2) | `09`, section 8.3 | truncated expansion |
| DAV XML | DTD prohibited, no resolver, size cap, streamed (`09`) | synchronisation error |
| DMARC report (**today**, 08, 12a) | 10 MiB packed, 40 MiB unpacked, 5,000 rows, depth 24, 20 files looked at in a ZIP archive, DTD prohibited, streamed | further rows are left out; with everything else the message counts as one without a report |
| Sieve script (R1.1) | only cowlook's own format is read (D-109); server's script limit | shown as text |
| JSON request bodies | 1 MiB, depth 32 | 413 or 400 |
| Regular expressions on hostile input | non-backtracking engine, or a 100 ms timeout | treated as no match |

A reply or cancellation takes effect only when the user opens the message and the sender matches the attendee or organiser (D-111; `09`, 10.3). Signed and encrypted mail is only labelled in R1 ("signed, not verified"; "encrypted, cannot be displayed, download"); verification is *later* (D-77), which keeps the cryptography package and its parsers out of the first release.

## 10. Container and network (D-51)

### 10.1 Container rules

The Compose file in `02`, 3.2 and the image facts in `12`, 7.1 implement these rules for server and broker alike:

1. Non-root user, read-only root file system, a size-limited `tmpfs` for temporary files, all capabilities dropped, no new privileges, limits for processes and memory.
2. No shell and no package manager in the image. Health is an in-process probe of the application binary. Operator commands are verbs of the same binary (`12`, 7.2).
3. No Docker socket. The HTTP port is published at most on a host-internal address for the reverse proxy (D-04), never on a public interface. There is no port for management, only a socket of the server's own user (`12`, 7.2).
4. Writable mounts are, for the server, the key ring and the data directory (cache, spool, traces), and for the broker its own small directory. Configuration and secrets are mounted read-only, each process with its own secrets directory.
5. The process exits on unrecoverable errors; Docker restarts on exit, not on "unhealthy".
6. PostgreSQL runs in its own container on an internal network without a route out, with its password from a file and cowlook signs in with a role that is no superuser; the superuser cannot sign in over the network (`02`, 3.2).

### 10.2 Network position

- cowlook is not attached to mailcow's network. mailcow's unauthenticated internal services are therefore out of reach.
- Required egress of the server: the mailcow host on 443, 993, 465 and 4190, DNS, and, for remote images and the version notice, the Internet on ports 80 and 443. Of the broker: the mailcow host on 443, and DNS. The start-up summaries print the lists (`12`, 6.2).
- Docker has no per-container egress filter; a host firewall is recommended (`02`, 10.2). Without it, section 7 is the only control.
- With the same-host recipe every local container can reach cowlook's plain HTTP port and appears as the trusted proxy (`02`, 3.5). It could invent client addresses, but still needs a session. The broker's network is internal and has no port on the host.
- Postfix accepts mail from a cowlook on the same host without authentication, on the submission ports as well. cowlook treats missing or refused authentication at submission as an error and never continues without it (SI-15); a compromised container need not (AC-21).

## 11. Logging, audit and privacy (D-50, D-53)

### 11.1 Operational log

Format, levels, fields and the list of what is never logged are in `12`, 7.4. Additions from this document:

| Area | Logged | Never logged |
|---|---|---|
| Rendering | state, budget that was exceeded, counts of removed constructs, duration | markup; addresses of remote references (host only for violations) |
| Outbound client | status, host, bytes, duration | full addresses |
| Security events | failed request checks, rate limits, verification failures, policy reports | report bodies beyond directive and blocked host |

### 11.2 Audit log

Append-only in the code: no statement updates or deletes audit rows except the retention job (one database role, D-115; an attacker with SQL access is not stopped, hence the copy in the log stream, `12`, 7.6). Session, credential and sign-in events are defined in `03`, section 12; sending and identities in `07`, 12.1; redirecting rules and forwarding in `08`. This document adds `data.purged`, `data.exported` and `sessions.revoked` (operator commands). The broker writes every changing or failing call at mailcow to its own log, which the server cannot alter.

No event holds message content, a subject, recipient addresses or a secret. An administrator's "login as" in mailcow cannot be told from the owner's sign-in (Q31).

### 11.3 Retention and purge (D-50)

Values are in `12`, 4.12, the jobs in `06`, section 9: cached bodies and attachments go after 14 days without access, everything cached for an account 30 days after its last sign-in (Q12) and at once when the mailbox is gone or recreated, audit records after 180 days (Q23).

The cache holds mail in clear while mailcow encrypts mail at rest. Encrypting the database and data volumes is the operator's responsibility and the installation guide says so; application-level encryption of the blob cache is planned after R1. Backups contain the durable class: settings, identities, signatures, drafts, queued messages, allow-lists, rule history and the audit log.

### 11.4 Requests of data subjects

There is no administration interface (REQ-AUTH-03); the operator uses the verbs of `12`, 7.2.

| Request | Procedure |
|---|---|
| Access, portability | Settings, identities and signatures are visible to the user; audit entries by `audit export`; the mail itself is on the mail server. A single command `account export` follows after R1. |
| Erasure | `account purge --with-user-data`: sessions, credentials, every cached row and file of its accounts, suggestion index, durable data. Audit entries stay until their retention ends and are named in the answer. Backups age out with their rotation. |
| Restriction | Take the mailbox off `AllowedUsers`, or deactivate it in mailcow, then `account purge`. |
| Rectification | The user edits settings; identities follow the server's grants. |

Where somebody is signed in (03, 3.6) is shown to that person only, **today** with browser and system as short codes and without an address: behind a proxy that is not named in `TrustedProxies` it would be that of the proxy and mislead, a shortened one says little to most people, and whoever gets hold of an open browser would learn where its owner has been. The operator finds full address and header in the audit log, for as long as that is kept.

Privacy defaults: no telemetry; no request to a third party from the browser or, without a user action, from the server; sender pictures are initials, no avatar service; the look for a new version sends nothing about the installation and can be switched off (`Updates:Check`); read receipts are never sent (D-77).

## 12. Supply chain

1. Central package management with exact versions; lock files; restore in locked mode in CI; one package source with source mapping.
2. NuGet audit covers direct and transitive packages and fails the build at every severity.
3. A licence allow-list is enforced in CI (13).
4. A software bill of materials is produced with every image. Base images are pinned by digest; the image is scanned before release.
5. **Fast lane.** HtmlSanitizer, AngleSharp, AngleSharp.Css, MimeKit, MailKit, Ical.Net, Npgsql and the ASP.NET Core servicing line are watched for advisories. An advisory in one of them leads to a patch release within three working days. Installations learn of it through the daily look for a new version (D-117), and the documented Compose file follows the minor version, so that `docker compose pull` brings it. The payload corpus, the golden files and the fuzz smoke run (14.1) are the acceptance gate for such an update; the pipeline version is bumped with it (3.7). Background: HtmlSanitizer had seven advisories in 2026, the last one fixed in 11.0.103, which is the lowest version allowed; MailKit and MimeKit had four security releases in December 2026.
6. Vendored JavaScript (D-34): manifest and build check are defined in `11`, 8.3. Security requirements on top: a named reviewer per update, the licence file committed beside the bundle, nothing from a bundle executed during the build, bundles served from cowlook's own origin only.
7. No Node.js toolchain exists to defend (D-42). Update tooling downloads into a quarantine directory and changes nothing by itself.
8. Secrets scanning runs on every change; test fixtures contain no real credentials or real mail.

## 13. Licence, clean-room and branding (D-52, D-43)

1. Until the owner chooses cowlook's licence (Q8), mailcow, SOGo, Roundcube, Nextcloud Mail and Wino-Mail are read-only references. Behaviour and ideas may be learned; code, structure, identifiers and comments are not ported. A session that reads copyleft code for a feature writes notes on behaviour, in its own words, and implements from the notes.
2. Allow-lists and heuristics are written from specifications and permissively licensed sources, with the provenance noted in the source file.
3. CI allows MIT, Apache-2.0, BSD, ISC, PostgreSQL and Unicode licences. It rejects GPL, AGPL and LGPL packages until Q8 is answered, and names TinyMCE, CKEditor 5, iframe-resizer 5 and ImageSharp explicitly (R15).
4. Deployment files for mailcow are written from scratch.
5. A third-party notices file is generated at build and shipped in the image and the client.
6. Branding: own name, logo and wording; no Microsoft names, logos, fonts, illustrations or sounds; the interface does not name Outlook. "mailcow" is a registered word mark and is used only descriptively. The About page states that the project is not affiliated with Microsoft or with mailcow's owner. Reference screenshots are not redistributed.
7. The code name echoes two trademarks. It needs clearance before any public release (Q24).

## 14. Verification

### 14.1 Security test plan

| Suite | Content | Runs |
|---|---|---|
| Payload corpus | Known cross-site-scripting and mutation payloads, `javascript:` links that open a new window, the reconstructed Proton chain (R15), CSS exfiltration patterns, large newsletters. Per payload three independent checks in Chromium, Firefox and WebKit through Playwright: (a) pipeline output in an unsandboxed page with scripting on issues no request and runs no script; (b) the raw payload in the real frame runs no script; (c) the raw payload under the frame policy alone, in a frame that would allow script, runs no script and issues no request | every change; fast lane |
| Pipeline properties | Idempotence of P5 to P7; the structural verifier on every corpus output; browser tree equals AngleSharp tree for corpus outputs; golden files for the allow-lists | every change |
| Resource tests | Depth, width, attribute and style bombs finish inside the budgets or are refused; no stack overflow at any depth; the watchdog and the poison marker work | every change |
| Fuzzing | Coverage-guided targets: the pipeline, the plain-text path, the colour rule of 5.1, URL normalisation and the address deny-list, and (owned by `08` and `09`) the reader of cowlook's own rule format, the iCalendar line model and the DAV XML reader. Invariants: no unexpected exception, time and memory bounds, output passes the structural verifier | short run per change, long run nightly |
| Outbound client | A hostile test server: redirect chains to denied addresses, a resolver that changes its answer, decimal, octal and hexadecimal IPv4 forms, mapped IPv6, user information, oversized, slow and compressed bodies, type lies | every change |
| Isolation | The suite of `03`, 11.2; shared-folder access changes; delete and recreate a mailbox on the mailcow rig | every change; rig nightly |
| Request filter | Cross-site and same-site posts with JSON, with a raw body and without a body; missing `Cowlook-Client`, on reads too; neither `Sec-Fetch-Site` nor `Origin`; form content types; every GET issued twice without a state change | every change |
| Headers and cookies | Each response class carries the headers of 9.1; cookie attributes per hosting style; sandbox value of the frame | every change |
| Secrets | A scenario with canary secrets; logs, traces, problem details, the page state handed to the client and a database dump are searched for the canaries; the server container and its image contain neither API key nor client secret | every change |
| Custody and sign-in | Authorisation-code flow with `state` replay; an administrator identity is refused; app password created with the four protocols and deleted after the last session; a disabled mailbox, a changed password, a deleted and a switched-off app password end the sessions (AC-19) | mailcow rig |
| Hostile server | A test client with the broker token tries every call with foreign, invented and old grant ids, replayed codes and mailbox addresses in every field (AC-20) | every change |
| Outgoing mail | No cowlook address and no dark colour in any sent message | every change |
| Container | The image runs read-only and non-root with all capabilities dropped; no shell; vulnerability scan | release |

### 14.2 Analysers and static rules

**Today** `ForbiddenInterfacesTests` holds the list. A test names every file that may use one of these interfaces, so using it elsewhere fails the build until somebody has looked. Regular expressions have a limit of two seconds for all of them, set as the first thing the process does, unless one has its own.

A banned-API list fails the build for: `MarkupString` and raw-HTML helpers outside `SandboxedFrame`; `HttpClient`, `HttpMessageHandler` and `Socket` construction outside the two client classes of section 7; file and stream results outside `SafeFileResult`; raw SQL with interpolated strings; `Process.Start`; `Regex` construction without the non-backtracking option or a timeout in projects that handle hostile input; reading the `Host` header to build URLs.

### 14.3 Review checklist

A change needs a security review when it touches: `Cowlook.Rendering`; the frame component or its module; `SafeFileResult`; either outbound client; the broker or its interface, a credential provider, the data-protection set-up or the session cookie; the request filter, the header middleware or a policy string; an endpoint's authorisation metadata or class; a parser of hostile input; logging of a new field; a new dependency; a kill-switch default. The reviewer checks the invariants of 2.6, that a test of 14.1 covers the change, and that the pipeline version was bumped where 3.7 demands it.

### 14.4 Operator kill switches

Switches take effect at restart (D-40). These are the ones R1 has:

| Switch (`12`) | Effect |
|---|---|
| `Rendering:TextOnly` | Every message uses 3.9 |
| `RemoteContent:Enabled` | Off: the proxy answers nothing (4.1) |
| `Identities:AllowFreeFormFrom` | Off: no typed From address (D-21, `07`) |
| `Rules:AllowedRedirectDomains` | R1.1: limits rules and forwarding to listed domains (`08`, Q19) |
| `Features:Rules`, `Features:Calendar` (**today** refused as not built) | Off: the module and its endpoints are gone |
| `AllowedUsers` | Who may sign in at all |
| `Diagnostics:ProtocolTrace:Accounts` | Empty: no protocol trace |

Other functions with a risk of their own, such as editing the quoted original or image previews, have a constant in the code, so that a patch release can switch them off. A setting that weakens a protection is reported at every start (`12`, 6.2).

### 14.5 Security spikes

Each belongs to the work package it blocks and must be finished before that package starts.

| Id | Question | Blocks | Section |
|---|---|---|---|
| SEC-1 | Sanitiser configuration: scripting off, deleted subtrees with `KeepChildNodes`, style blocks, verification step; worst-case time and memory on hostile input; no stack overflow | WP-113 | 3 |
| SEC-4 | Outbound client: pinning in `ConnectCallback`, IPv6 forms, redirect chains, decompression limit | WP-206 | 7 |
| SEC-6 | Preview of images, text and PDF under the file policy | WP-205 | 6 |
| SEC-7 | Frame in three engines: `srcdoc` under the shell policy, `'self'` and `frame-src` semantics, automatic height, listeners from the parent, `mailto:`, a `javascript:` link that opens a new window, cookies on images, print frame, focus | WP-113; part of G12 (WP-006) | 3.1, 3.10, 9.2 |
| SEC-3 | Split-key scheme: cookie size, tabs, restart, linger, long-lived connections | R2: WP-501 | `03`, 8.3 |
| SEC-2 | Colour mapping on 200 real mails: contrast before and after, cost | after R1: WP-505 | 5.2 |
| SEC-5 | Header capture on a live mailcow: external and internal message, each with one and with two forged result fields; position of the server's own field | after R1: WP-505 | 4.5 |

From the gating spikes, G2 and G3 settle 8.2, and G11 settles what the editor emits in dark mode (3.11).

## 15. Acceptance criteria

Criteria 1 to 22 hold before the first pilot user (WP-217). **Today** tests cover 1 to 3, 7 (without a resolver that changes its answer), 10 (without the browser's cache), 11, 12, 13 and the purge of 21; the others are open or covered in part.

1. For every payload of the corpus the three layer checks of 14.1 pass in Chromium, Firefox and WebKit, and no link opens a window that runs script.
2. The frame element's sandbox value is exactly the one of 3.10; a build with any other value fails.
3. Opening any corpus mail causes no browser request outside cowlook's origin, with remote content blocked and with it shown.
4. The server issues no outbound request for a message until the policy of 4.1 allows it; images caught by 4.4 are never requested.
5. No forged `Authentication-Results` field, wherever it is placed, makes the interface show a positive statement about the sender.
6. A proxy token of one account is refused for another principal, for another message, and after the message became unreadable for the principal.
7. The outbound client refuses every denied address form of the test server, also after a redirect and after a changed resolver answer, before opening a connection to it.
8. Inputs beyond each budget of 3.5 produce the documented state within the watchdog time; the process survives; a second request for the same content answers from the marker.
9. Changing any pinned parsing library without bumping the pipeline version fails a test; bumping it invalidates every cached rendition.
10. Every response of every route class carries the headers of 9.1; no route returns sender-derived content with an HTML content type; after opening and previewing attachments none of them is found in the browser's cache.
11. A cross-site and a same-site POST with a valid cookie are refused, with a JSON body, with a raw body and without a body; an API call without `Cowlook-Client` is refused; no GET changes state.
12. For every endpoint a second principal's replay with foreign ids gets the same answer as for missing ids; the event stream of one principal never carries another's changes.
13. Canary secrets appear in no log, trace, problem detail, client page state or database dump; no claim carries a secret.
14. The custody criteria of `03`, section 15 pass, among them AC-19 on the mailcow rig and AC-20 with the hostile test client.
15. A secret in an environment variable or as a literal in the configuration file stops the start, and so does a secret of the broker that the server can read.
16. An unauthenticated submission is never attempted, also when the server offers it.
17. Attachments of type HTML and SVG download or stay inert when opened directly; file names with bidirectional controls or path separators arrive neutralised.
18. In the dark theme every corpus mail without own colours is readable with a contrast of at least 4.5, every other one appears unchanged on a light card; the switch needs no request.
19. The containers run with a read-only root file system, non-root, without capabilities and without a shell; the broker is unreachable from other containers and has no published port.
20. Each kill switch of 14.4 has a test that shows its effect after a restart.
21. Audit records exist for every event of 11.2 that belongs to the delivery and contain no content and no secret; the purge command removes every row and file of a principal's accounts.
22. The build fails on a package with a known vulnerability, on HtmlSanitizer below 11.0.103, on a licence outside the allow-list, on a changed vendored file, and on a use of a banned API.

## 16. Open issues

| # | Issue | Handling |
|---|---|---|
| O-1 | A running render cannot be aborted in-process. **Today** its place in the pool is given back after 10 seconds although its thread still works, so for a moment more may run than the pool allows. | Budgets, watchdog and poison markers in R1; a worker process is the next hardening step. The renderer contract is already free of I/O. |
| O-2 | Behaviour of the frame in three engines, cookies on images in the frame | SEC-7 (G12) |
| O-3 | Password changes at LDAP or an identity provider are invisible (AC-19). | Documented; `session end`, "Sign out everywhere" |
| O-4 | Unauthenticated submission from the mailcow host (AC-21) | Not solvable in cowlook; a host of its own is recommended |

Owner questions that change this document: Q8, Q12, Q13, Q19, Q24, Q31, Q32 and Q49 in `../plan/06-open-questions.md`.

## Appendix A. In-stack variant (on demand, D-118)

What changes compared with this document if the variant is ever built (`02`, Appendix A; `03`, Appendix A):

- **Shared origin.** Under the sub-path cowlook shares its origin with the mailcow UI and SOGo; a script-injection bug on one side can act with the session on the other. `{app}` in 9.2 becomes the absolute application prefix, so that no script or image of the neighbours can be loaded; mailcow's nginx must not add its own header set (G1). SOGo's web interface renders mail in the same origin with a weaker filter and should then be closed (`02`, 4.7).
- **Internal network.** cowlook has a static address on mailcow's network. Allowed egress: Dovecot, Postfix submission, SOGo, cowlook's database, DNS, optionally mailcow's database with the read-only account and the Internet for remote content. It *could* also reach Redis, the database, the unauthenticated password check and the container that holds the Docker socket: here request forgery (section 7) does the most damage. Never used: the unauthenticated relay, ports without mail filter, mailcow's Docker API, Redis, php-fpm.
- **Secrets.** The impersonation credential opens every mailbox, so a compromised server does too; the broker's separation does not exist. The credential is a read-only file whose name lies outside `mailcow.local` (D-87). The bridge header counts only together with its secret, because every neighbour can reach cowlook. The optional database account may read only the tables Postfix evaluates and the mailbox state.
- **Tests.** A client-supplied bridge header never reaches cowlook together with the secret; another container that forges it is refused; cowlook never receives the mailcow session cookie.
