# 06 - MailKit / MimeKit 5.2 capabilities and an IMAP/SMTP synchronisation design for a multi-user server-side cache

> cowlook research report | 2026-12-26 | status: draft, not yet cross-verified

Pointer shorthand (all clones under `/home/vscode/cowlook/research/`): **MK** = MailKit@ef48b9f, **MM** = MimeKit@5911665, **WM** = Wino-Mail@da19d39, **MC** = mailcow-dockerized@2dbcac6. **DC** = dovecot/core tag 2.3.21.1 on GitHub (fetched 2026-12-26). RFC text is quoted from `MK/rfc/`. Unless a path says otherwise, IMAP files are in `MK/MailKit/Net/Imap/`.

## 1. Executive summary

- **Fit.** MailKit 5.2.0 and MimeKit.Core 5.2.0 (MIT, released 2026-12-21) are the right foundation. Target frameworks: netstandard2.0/2.1, net462-net48, net8.0, net10.0. There is no net11.0 asset; .NET 11 consumes net10.0. Since 5.0 MailKit has no BouncyCastle: MailKit depends on MimeKit.Core and System.Formats.Asn1 only.
- **5.x is a breaking redesign aimed at sync layers.** Capability sets, `Enable(ImapFeatures)`, request objects with `OnStarted/OnCompleted`, typed errors (`CommandErrorType`, `IsTransient`, `ProtocolErrorType`), `ImapIdleSession`, `SendRequest/SendResult`, summaries detached from folders. 4.x-era snippets (and Wino-Mail, still on 4.18.1) do not compile unchanged.
- **Concurrency.** One `ImapClient` is one socket and one command at a time. It is not thread-safe, overlapping async calls throw, and cancelling a running command drops the connection. Use one single-reader queue ("connection actor") per connection.
- **Coverage.** Every sync-relevant extension is implemented: QRESYNC, CONDSTORE, IDLE, NOTIFY, UIDPLUS, MOVE, LIST-STATUS, ESEARCH, SORT, THREAD, SPECIAL-USE, OBJECTID, REPLACE (with fallback), PREVIEW, QUOTA, ACL, METADATA, COMPRESS, MULTIAPPEND. Missing: BINARY, CATENATE, UNAUTHENTICATE, MULTISEARCH.
- **No ManageSieve client.** Public and reusable: the `SaslMechanism` family, `IProtocolLogger`, proxy clients. Tokenizers and streams are internal, so cowlook writes its own small client.
- **mailcow reality (Dovecot 2.3.21.1).** QRESYNC, NOTIFY, LIST-STATUS, MOVE, UIDPLUS, PREVIEW, SORT/THREAD, METADATA, QUOTA and ACL are advertised. OBJECTID and REPLACE are not. SASL is PLAIN/LOGIN only. Postfix hides CHUNKING and SMTPUTF8.
- **Sync algorithm.** Per-folder checkpoint `(UIDVALIDITY, UIDNEXT, HIGHESTMODSEQ, count)`; QRESYNC open, then CONDSTORE, then plain fallback; newest-first progressive first sync in batches of about 200; metadata first, bodies on demand; advance a checkpoint only inside the DB commit that stores the data.
- **Change detection.** One watcher connection per account using NOTIFY plus `ImapIdleSession`; fallback is IDLE on INBOX plus a periodic `LIST ... RETURN (STATUS ...)`.
- **Write path.** Optimistic cache update, durable per-account outbox, idempotent replay (flags are idempotent, MOVE uses the COPYUID map, APPEND uses a marker header plus SEARCH). SMTP acceptance is the commit point and an "outcome unknown" state is unavoidable. Undo-send is a delayed outbox item.
- **Connection budget.** One sticky plus up to two burst connections per active account, activated by live sessions. mailcow allows 500 connections per user and IP, but only 1024 IMAP processes server-wide by default, and every TLS session also pins an imap-login process.
- **MimeKit.** BODYSTRUCTURE-driven part fetch, the FAQ `HtmlPreviewVisitor` pattern, TNEF to MIME (now including text/calendar), stream-backed `MimeContent`. `HtmlToHtml` is explicitly not a sanitizer.
- **Traps.** mailcow flags many folders `\Trash`/`\Sent` and MailKit keeps the last one; `N:*` always returns one message; `Dispose` sends no LOGOUT; no TCP keep-alive and an infinite read timeout during IDLE.

## 2. Findings

### 2.1 MailKit and MimeKit 5.x status (question 1)

| Aspect | Finding | Evidence |
|---|---|---|
| Version, licence | 5.2.0, MIT | MK/MailKit/MailKit.csproj:6; MK/nuget/MailKit.nuspec:9 |
| Target frameworks | netstandard2.0; netstandard2.1; net462; net47; net48; net8.0; net10.0 | MK/MailKit/MailKit.csproj:9; MM/MimeKit/MimeKit.csproj:11 |
| Dependencies on net8/net10 | MailKit: System.Formats.Asn1 10.0.0, MimeKit.Core 5.2.0. MimeKit.Core: none. MimeKit.Cryptography: BouncyCastle.Cryptography 2.7.0, System.Security.Cryptography.Pkcs 10.0.16 | MK/nuget/MailKit.nuspec:80-84; MM/nuget/MimeKit.Core.nuspec; MM/MimeKit.Cryptography/MimeKit.Cryptography.csproj:72,76 |
| Crypto split | S/MIME, PGP, DKIM, ARC, DMARC need MimeKit.Cryptography and `CryptographyModule.Initialize()`; without it multipart/signed parses as a plain `Multipart` | MM/ReleaseNotes.md:221-233; MK/ReleaseNotes.md:117-122 |
| Trimming, AOT | `IsAotCompatible=true` for net7+ in all three projects, with AOT smoke-test projects | MK/MailKit/MailKit.csproj:49; MM/MimeKit/MimeKit.csproj:57; MK/AotCompatibility/ |
| Async, cancellation | Every network API has a sync and an `*Async` variant taking a CancellationToken. `Timeout` is 120 s per read/write. `IAsyncDisposable` is implemented | MK/README.md:293-295; ImapClient.cs:71; MK/ReleaseNotes.md:296-299 |
| Thread safety | `SyncRoot` is documented for sync APIs only; the engine throws "currently busy" on overlap; there is no async lock; "SmtpClient is not thread-safe" | ImapEngine.cs:3257-3262; ImapClient.cs:128-139; MK/Documentation/Content/Sending-Messages-With-SMTP.aml:33-38 |
| Support | Only 5.x receives security fixes; one maintainer | MK/SECURITY.md:9-17 |
| Telemetry | Meters `mailkit.net.imap`, `.smtp`, `.socket` via `Telemetry.Configure(IMeterFactory)` | MK/MailKit/Telemetry.cs:372-391 |

Notable 4.x to 5.x changes (MK/ReleaseNotes.md:103-512, MK/PortingGuide.md): `MailKitLite` retired; `ImapCapabilities` is a set class (`Capabilities.Contains(ImapCapability.Idle)`, `GetValues("AUTH")`); `EnableQuickResync()` became `Enable(ImapFeatures.QuickResync | UTF8Accept)`; sizes and offsets are `long`; `IMessageSummary.Folder` is gone; `Send` returns a `SendResult` with accepted and rejected recipients; `CopyTo/MoveTo/Expunge/Store` take request objects whose callbacks report what the server applied, "laying the groundwork for an offline/sync layer" (:312-326); `Envelope` and `BodyPart` `ToString/TryParse` round-trip reliably and can serve as cache columns (:493-513); COMPRESS needs .NET 8+. 5.1: STARTTLS requires a fresh CAPABILITY. 5.2: quadratic BODYSTRUCTURE parsing fixed.

MimeKit 5.x (MM/ReleaseNotes.md:152-822): new non-recursive parser with optional compliance reporting, `MimeContentStorage` replaces the `persistent` flag, TNEF rewritten, new `HtmlToText`, `HtmlToMarkdown`, `RtfToHtml`, `EnrichedToHtml`, `HtmlToHtml.OutputHtmlFragment` and `NoScriptHandling`, DMARC, Autocrypt, inline OpenPGP discovery. `HtmlToHtml.FilterHtml` was removed: "Use a dedicated library such as HtmlSanitizer instead" (:268).

### 2.2 Feature matrix (question 2)

"mailcow" = advertised by Dovecot 2.3.21.1 as configured by mailcow, derived from source and configuration, not from a live capture (DC/configure.ac:792-793; DC/src/imap/imap-client.c:173-205; DC/src/lib-storage/mail-storage-settings.c:129; MC/data/Dockerfiles/dovecot/docker-entrypoint.sh:116-121).

| Extension | MailKit | API (file:line) | mailcow |
|---|---|---|---|
| IMAP4rev2 (9051) | opt-in | `Enable(ImapFeatures.IMAP4rev2)` ImapClient.cs:460 | rev1 only |
| CONDSTORE, QRESYNC (7162) | yes | `Enable(ImapFeatures.QuickResync)`; `ImapFolder.Open(access, uidValidity, highestModSeq, uids)` ImapFolder.cs:497; `FetchRequest.ChangedSince` ImapFolderFetch.cs:1164-1171; `StoreFlagsRequest.UnchangedSince` | yes |
| IDLE (2177) | yes | `IdleAsync` ImapClient.cs:1960; `CreateIdleSession` :1994 | yes |
| NOTIFY (5465) | yes | `Notify(status, eventGroups)` ImapClient.cs:2094; ImapEventGroup.cs | yes, when `mailbox_list_index` is on (default) |
| UIDPLUS (4315) | yes | `Expunge(uids, request)` ImapFolder.cs:4321; APPENDUID and COPYUID surface as `UniqueId?` and `UniqueIdMap` | yes |
| MOVE (6851) | yes, emulated otherwise | `MoveTo` ImapFolder.cs:5889-5925 | yes |
| SORT, THREAD (5256), ESORT | yes; `NotSupportedException` otherwise; client-side `MessageSorter`, `MessageThreader` | ImapFolderSearch.cs:1683, 2296 | yes |
| SPECIAL-USE (6154) | yes | `GetFolder(SpecialFolder)` ImapClient.cs:2274; `Create(name, specialUses)` ImapFolder.cs:1089 | yes |
| OBJECTID (8474) | yes | `MessageSummaryItems.EmailId/ThreadId` ImapFolderFetch.cs:863-868; `IMailFolder.Id` | no |
| REPLACE (8508) | yes; fallback APPEND, STORE \Deleted, UID EXPUNGE | `Replace` ImapFolder.cs:5164-5201 | no (Dovecot 2.4.1+, web, unverified) |
| ID (2971) | yes | `Identify(ImapImplementation)` ImapClient.cs:563 | yes |
| LIST-STATUS, LIST-EXTENDED | yes | `GetFolders(ns, StatusItems, subscribedOnly)` ImapEngine.cs:4204-4270 | yes |
| ESEARCH, WITHIN, SEARCH=FUZZY, PARTIAL (9394) | yes | `Search(SearchOptions, query[, PartialRange])` ImapFolderSearch.cs:1217, 1339 | ESEARCH yes, PARTIAL no |
| QUOTA (2087/9208) | yes | `GetQuota`, `SetQuota` ImapFolder.cs:3929, 4090 | yes |
| ACL (4314) | yes | `GetAccessControlList`, `GetMyAccessRights`, `Add/Remove/SetAccessRights` ImapFolder.cs:2387-3126 | yes |
| METADATA (5464) | yes | `GetMetadata`, `SetMetadata` ImapClient.cs:2509-2727; ImapFolder.cs:3253-3563 | yes |
| COMPRESS (4978) | yes, .NET 8+ | `Compress()` ImapClient.cs:342 | yes |
| MULTIAPPEND (3502) | yes, emulated otherwise | `Append(options, IList<IAppendRequest>)` ImapFolder.cs:4885 | yes |
| PREVIEW (8970) | yes; otherwise downloads 512 B of text or 16 KB of HTML per message | `MessageSummaryItems.PreviewText` ImapFolderFetch.cs:48-49, 809-817, 875-885 | yes |
| BINARY, CATENATE, UNAUTHENTICATE, MULTISEARCH, CONVERT | capability detected, not implemented | MK/TODO.md:5-11 | BINARY and CATENATE advertised, unusable through MailKit |
| SASL | PLAIN, LOGIN, SCRAM-SHA-1/256/512 (and -PLUS), XOAUTH2, OAUTHBEARER, CRAM-MD5, DIGEST-MD5, NTLM, GSSAPI, ANONYMOUS. OAuth is never auto-selected | MK/MailKit/Security/SaslMechanism.cs:75-93, 477-498 | `auth_mechanisms = plain login` (MC/data/conf/dovecot/dovecot.conf:10) |

SMTP (`MK/MailKit/Net/Smtp/SmtpClient.cs`):

| Feature | Finding |
|---|---|
| PIPELINING | automatic for MAIL FROM, RCPT TO, DATA (:2477-2501) |
| SIZE | `MaxSize`; `SIZE=` on MAIL FROM (:304, :2036-2039). mailcow limit: 100 MB (MC/data/conf/postfix/main.cf:30) |
| DSN | `SmtpSendRequest.DeliveryStatusNotifications`, `EnvelopeId`, `DeliveryStatusNotificationType` (SmtpSendRequest.cs:95-140) |
| 8BITMIME, BINARYMIME, CHUNKING | BDAT only for binary parts or when a subclass overrides `PreferSendAsBinaryData` (:287, :2469-2472) |
| SMTPUTF8 | automatic for international addresses, with validation (:2399-2404) |
| REQUIRETLS | `SmtpClient.RequireTLS` (:320, :2064-2070) |
| Envelope sender differing from From | `new SmtpSendRequest(message, sender, recipients)`; default precedence is Resent-Sender, Resent-From, Sender, From (:1858-1870) |
| Bcc | hidden on the wire by the default options only (MK/MailKit/MailTransport.cs:45-54); a custom `FormatOptions` must add `HiddenHeaders` itself |
| mailcow | Postfix discards the `chunking` and `smtputf8` EHLO keywords (MC/data/conf/postfix/main.cf:164) |

### 2.3 ManageSieve (question 3)

There is no client; MailKit only detects the `IMAPSIEVE` capability (ImapEngine.cs:1570). Reusable public pieces:

- `SaslMechanism` and subclasses: `Challenge(string base64)` / `ChallengeAsync`, `SupportsInitialResponse`, `IsAuthenticated`, `TryCreate(name, credentials, out sasl)` (MK/MailKit/Security/SaslMechanism.cs:389, 443, 522).
- `SaslMechanismPlain.AuthorizationId` (SaslMechanismPlain.cs:130), relevant for Dovecot master-user logins.
- `IProtocolLogger`, `ProtocolLogger`, `IAuthenticationSecretDetector`, `MailKit.Net.Proxy.*`.

Not reusable: `ImapStream`, `ImapToken`, `ImapEngine`, `SmtpStream`, `NetworkStream` and `MailService.ConnectNetwork` are internal (ImapStream.cs:62; MK/MailKit/MailService.cs:492). `SaslMechanism.ChannelBindingContext` is internal (:268), so `-PLUS` variants cannot be driven from outside. The AUTHENTICATE loop in ImapClient.cs (search `SaslMechanism.Rank`) is a 30-line template. RFC 5804 is line-based with quoted strings and `{n+}` literals, so an own client on `SslStream` and `PipeReader` is small.

### 2.4 Canonical patterns (question 4)

| Task | Pattern | Evidence |
|---|---|---|
| Enable QRESYNC | once per connection, after authentication and before any SELECT | MK/Documentation/Examples/ImapSyncExamples.cs:212-221 |
| QRESYNC resync | subscribe `MessagesVanished` and `MessageFlagsChanged`; `Open(access, uidValidity, modSeq, uids)`; flush if `folder.UidValidity` differs; fetch from the cached UIDNEXT; store the new UIDNEXT and HIGHESTMODSEQ | ImapSyncExamples.cs:223-272 |
| Known-UIDs argument | optional: "If the client did not provide the list of UIDs, the server acts as if the client has specified 1:<maxuid>". MailKit sends the set inline in SELECT, unsplit | MK/rfc/rfc7162.txt:1523-1529; ImapFolder.cs:354-357 |
| In-session delta | `Fetch(range, new FetchRequest(UniqueId, Flags, ModSeq) { ChangedSince = n })`; with QRESYNC enabled MailKit appends `VANISHED` | ImapFolderFetch.cs:1164-1171 |
| CONDSTORE only | CHANGEDSINCE fetch for flags; `Search(SearchQuery.All)` set difference for expunges | ImapSyncExamples.cs:169-209 |
| No CONDSTORE | UID SEARCH ALL, then re-fetch all flags | ImapSyncExamples.cs:136-167; MK/FAQ.md:1710-1805 |
| New messages | `new UniqueIdRange(cachedUidNext, UniqueId.MaxValue)`, then filter `uid >= cachedUidNext` because "N:* always matches at least the last message" | ImapSyncExamples.cs:110-134 |
| IDLE | `client.CreateIdleSession(options).WaitForChangesAsync(ct)`: re-issues IDLE every 9 min, polls with NOOP every minute without IDLE, coalesces 250 ms, sends DONE on cancel, reports non-selected folders too | ImapIdleSession.cs:38-60; ImapIdleOptions.cs:47-63; ImapFolder.cs:6515-6823 |
| Second connection | "use a separate ImapClient if you need to perform other operations concurrently" | MK/Documentation/Content/Working-With-IMAP.aml:377-384 |
| Summaries | `Fetch(uids, new FetchRequest(items, headers))` with UniqueId, Flags, InternalDate, Size, Envelope, BodyStructure, ModSeq, PreviewText, References. A UID set is split only by command length (64 KB for Dovecot), so batch by count yourself | ImapFolderFetch.cs:805-944; ImapEngine.cs:3417-3453 |
| Parts, streaming | `GetBodyPart(uid, BodyPart)`; `GetStream(uid, section, offset, count)` sends `BODY.PEEK[section]<o.c>`. Literals are buffered into `CreateStream()` (memory by default); override it and `CommitStream` in an `ImapFolder` subclass created through `ImapClient.CreateImapFolder` | ImapFolderFetch.cs:1850-1883, 4783; ImapClient.cs:243 |
| No implicit \Seen | "MailKit never implicitly marks messages as \Seen" | Working-With-IMAP.aml:116 |
| APPEND, REPLACE | `Append(new AppendRequest(msg, flags, keywords, internalDate))` returns `UniqueId?`; `Replace(uid, new ReplaceRequest(msg, MessageFlags.Draft))` | ImapFolder.cs:4666, 5164 |
| COPY, MOVE | `CopyTo/MoveTo(uids, request)` return a `UniqueIdMap`. Without MOVE "it is advisable for clients to implement their own logic" | ImapFolder.cs:5676, 5889, 5840-5844 |
| Folder operations | `Create`, `Rename(parent, name)`, `Delete`, `Subscribe`, `Unsubscribe`, `Status(items)` | ImapFolder.cs:932, 1256, 1381, 1480, 1575, 2225 |
| Namespaces and counts | `PersonalNamespaces`, `SharedNamespaces`, `OtherNamespaces`; `GetFolders(ns, StatusItems, subscribedOnly)` issues one `LIST ... RETURN (SUBSCRIBED CHILDREN STATUS (...))` | ImapEngine.cs:4204-4270 |
| Special-use | `GetFolder(SpecialFolder)` throws without SPECIAL-USE or XLIST; assignment is last-wins | ImapClient.cs:2274-2294; ImapEngine.cs:3785-3807 |
| Quota | `GetQuota()` and `FolderQuota.Resources` | ImapFolder.cs:3929 |

### 2.5 MimeKit for rendering and compose (question 5)

- **Parsing.** `MimeMessage.Load(options, stream, MimeContentStorage.Source)` references content in a seekable stream instead of copying it (MM/MimeKit/MimeContentStorage.cs; MimeMessage.cs:2206). Defaults: `MaxMimeDepth = 1024`, `MaxHeaderLength = 32 KiB` (ParserOptions.cs:52, 228-229). Parser, writer and disposal are non-recursive (MM/ReleaseNotes.md:537-552). Register `CodePagesEncodingProvider` at startup (MM/FAQ.md:1283-1297).
- **Best body.** `MimeMessage.TextBody/HtmlBody`, or the FAQ `HtmlPreviewVisitor`: walk multipart/alternative backwards, resolve `cid:` through the multipart/related stack, treat text/calendar, message/rfc822 and unused parts as attachments (MM/FAQ.md:282-548). IMAP equivalents without downloading: `MessageSummary.TextBody/HtmlBody/Attachments`, `BodyPartVisitor`, `BodyPartIterator` (MK/MailKit/MessageSummary.cs:261-375).
- **Converters.** `HtmlToHtml` (`HtmlTagCallback` for cid rewriting and remote-image blocking, `OutputHtmlFragment`, `NoScriptHandling.Unwrap`), `TextToHtml`, `FlowedToHtml` (`DeleteSpace` from `delsp`), `HtmlToText`, `HtmlToMarkdown`, `RtfToHtml`, `EnrichedToHtml`. "HtmlToHtml is not an HTML sanitizer" (MM/MimeKit/Text/HtmlToHtml.cs:270).
- **Charset.** `TextPart.Text` tries the charset parameter, a BOM, UTF-8, then ISO-8859-1; `TryDetectEncoding` adds an HTML meta prescan; `GetText(encoding)` overrides (TextPart.cs:370-381, 582-613). `ParserOptions.CharsetEncoding` covers raw 8-bit headers.
- **TNEF.** `TnefPart.LoadTnefMessage().ConvertToMime()` chooses the best body, maps inline images and generates text/calendar for meeting items (MM/ReleaseNotes.md:455-499).
- **Crypto hooks.** `CryptographyContext.Register(factory)` (no default S/MIME context), `MultipartSigned.Verify`, `MultipartEncrypted.Decrypt`, `ApplicationPkcs7Mime`, `CryptographicMimeVisitor`. Verification needs the complete raw message. A PostgreSQL certificate store ships as non-compiled source (MM/MimeKit.Cryptography/NpgsqlCertificateDatabase.cs).
- **DSN, MDN.** `MultipartReport` with `MessageDeliveryStatus` or `MessageDispositionNotification` (MK/FAQ.md:1965-1995).
- **Reply, forward.** FAQ recipes: `InReplyTo = MessageId`; `References` = original references plus Message-Id; subject prefix; quoting; `MessagePart` for forward-as-attachment (MM/FAQ.md:879-960, 1207-1281).
- **Large attachments.** `new MimePart { Content = new MimeContent(seekableStream) }` streams on write, whereas `BodyBuilder.Attachments.Add(name, stream)` copies into memory (MimeContent.cs:70-84; AttachmentCollection.cs:137-141). Outlook-compatible file names need `ParameterEncodingMethod.Rfc2047` (MM/FAQ.md:763-790).

### 2.6 Recommended synchronisation algorithm (question 6)

Per-folder state: path, delimiter, namespace kind, attributes, resolved role, subscribed, `uidvalidity`, `uidnext`, `highestmodseq`, message count, backfill cursor, strategy downgrade flag, last full reconcile.

1. **Folder reconciliation.** `GetFolders` per namespace with `Count | Unread | UidNext | UidValidity | HighestModSeq`; diff by path. Treat "path gone plus new path with identical UIDVALIDITY and UIDNEXT" as a rename (use MAILBOXID where offered). A folder needs syncing when any of the four values differs.
2. **First sync**, INBOX first. SELECT and take the frontier from the SELECT response: "Capture the server frontier before SEARCH/FETCH can observe later arrivals" (WM/src/Wino.Providers.Imap/Synchronizers/ImapSync/UnifiedImapSynchronizer.cs:651-653). `UID SEARCH ALL`, then summaries newest-first in batches of 200 (WM same file :44), committing each batch with the cursor. Older mail back-fills in the background or on scroll.
3. **Incremental.** QRESYNC open with the checkpoint and no UID list; apply vanished and flag events; a flag event for an unknown UID means "new": "A flags-only response must never create a blank cached message" (WM :484). Fetch from the cached UIDNEXT. Commit data and checkpoint together. With CONDSTORE only, skip the UID SEARCH when the server count equals cached count plus new messages. Run a full UID reconcile periodically (WM uses 12 h, :43).
4. **UIDVALIDITY change.** Drop the folder's rows, keep blobs by fingerprint, restart at step 2, fail pending operations for that folder.
5. **Move detection.** Own moves update the row from the `UniqueIdMap`. Foreign moves are re-linked by EMAILID where available, otherwise by a short-lived tombstone keyed on Message-ID, size and INTERNALDATE, so API ids, cached bodies and thread membership survive.
6. **Conversations across folders.** Server THREAD is per mailbox, so thread in PostgreSQL: a `(account, message-id hash) -> thread` table fed by Message-ID, In-Reply-To and References, merging threads on link. Use THREADID or X-GM-THRID where offered. `MessageThreader.GetThreadableSubject` (MK/MailKit/MessageThreader.cs:565) supports an optional subject fallback.
7. **Flags.** \Seen, \Flagged, \Answered, \Draft, `$Forwarded`, `$MDNSent`, `$Junk`/`$NotJunk`; categories as keywords only when PERMANENTFLAGS contains `\*`. Dovecot Maildir persists only 26 keywords per mailbox in file names (doc.dovecot.org Maildir page; mailcow uses Maildir, MC dovecot.conf:23). Hide but track messages carrying \Deleted (WM :50-53).
8. **Write path.** API call, then one DB transaction (optimistic row change plus outbox row with a client idempotency key); the account actor executes in order and coalesces flag operations.

| Operation | Idempotent replay |
|---|---|
| STORE +FLAGS.SILENT / -FLAGS.SILENT | naturally idempotent |
| MOVE, COPY | check which source UIDs still exist; look up the destination by Message-ID before repeating |
| APPEND, draft replace | unique marker header; `SearchQuery.HeaderContains(marker)` before retrying (WM/src/Wino.Providers.Imap/Synchronizers/ImapDraftUpdates.cs:18-88) |
| UID EXPUNGE, folder operations | treat `NotFound` / `AlreadyExists` as success |
| SMTP send | not replayable after DATA: if `OnStarted` ran and neither `OnCompleted` nor a `CommandException` followed, "it is unknown whether or not the server accepted the message" (MK/MailKit/SendRequest.cs:144-146) |

9. **Drafts, send, undo.** The editor saves to the cowlook DB (debounced); IMAP Drafts follows at a lower rate through REPLACE or its emulation. Send: SMTP; on acceptance append to Sent (\Seen, Bcc kept), flag the original, expunge the draft, each as its own outbox step: "SMTP acceptance is the commit point for sending" (WM/src/Wino.Providers.Imap/Synchronizers/ImapSynchronizer.cs:592-594). Skip the Sent append for providers that save automatically. Undo send is an outbox item with `not_before = now + n seconds`.
10. **Errors and reconnect.**

| Signal | Action |
|---|---|
| `AuthenticationException`, `SaslException` | stop, mark the account "needs attention", no retry |
| `CommandException.IsTransient` (TemporaryFailure, InUse) | retry with backoff |
| `QuotaExceeded`, `LimitExceeded`, `PermissionDenied`, `NotFound` | fail the operation, roll back the optimistic change, tell the user |
| `ImapProtocolException`, `IOException`, timeout | connection is dead: reconnect with backoff min(300 s, 2^n) plus jitter, then resync (WM ImapSynchronizer.cs:2285-2296) |
| our own cancellation | connection is dead too (ImapEngine.cs:3325-3327) |

### 2.7 Connection management (question 7)

- **Model.** Per account one actor that owns a sticky connection (watcher plus short commands; IDLE is ended before queued work, as in MK/samples/ImapClientDemo/ImapClientDemo/ImapSession.cs:257-290) and up to two burst connections for first sync, body and attachment transfer, and search, closed after about 60 s idle. SMTP connects per send. ManageSieve connects on demand.
- **Activation.** Start with the first live session and keep a grace period of 10-15 min after the last. Rules run server-side as Sieve, so always-on sync is needed only for push notifications; make it opt-in.
- **Server limits on mailcow.** `mail_max_userip_connections = 500` (MC/data/conf/dovecot/dovecot.conf:267). `service imap` keeps Dovecot's default `process_limit = 1024` with one process per connection (DC/src/imap/imap-settings.c:46-48; MC dovecot.conf:152-156). With TLS "the login process will not terminate, and remains to perform proxying" (doc.dovecot.org/2.3 login processes). Authenticated sessions without commands time out after 30 min (DC/src/imap/imap-common.h:5). Gmail allows 15 connections per account (secondary source).
- **Budget (estimate, UNVERIFIED).** MailKit buffers about 9 KB per connection (ImapStream.cs:66-76) plus TLS state. Plan 0.1-0.2 MB per connection and 0.3-0.5 MB per active user. Dovecot spends one or two processes per connection.
- **Liveness.** MailKit sets no SO_KEEPALIVE and disables the read timeout during IDLE (ImapCommand.cs:589-601). Create the socket yourself and pass it to `ConnectAsync(Socket, ...)`.
- **Authentication re-use.** None at protocol level; every connection authenticates. Dovecot caches results for 300 s (MC dovecot.conf:275-278). The secret must remain available for reconnects.
- **Logging.** Implement `IProtocolLogger` over `ILogger` with a connection id. `ProtocolLogger` redacts AUTHENTICATE and LOGIN secrets by default (MK/MailKit/ProtocolLogger.cs:73, 90) but logs message content, so enable it per account and time-boxed.

### 2.8 Pitfalls and changed advice (question 8)

1. The FAQ still says "All Async() method variants already do this locking for you" (MK/FAQ.md:1648-1649). The 5.2 source has no async lock (ImapEngine.cs:3257-3262). The 5.0 sample states the real rule: "IMAP commands and IDLE share one connection and must not run concurrently" (ImapSession.cs:46).
2. Cancellation: "Aborting that response could unnecessarily disconnect the client" (ImapSession.cs:104-105). Let commands finish and discard results.
3. Event handlers must not call the client: "the ImapFolder is not re-entrant" (MK/Documentation/Examples/ImapIdleExample.cs:205-206).
4. Only one folder is open per connection; opening a copy destination closes the source (MK/FAQ.md:1651-1663).
5. `MoveTo` without MOVE and UIDPLUS leaves \Deleted messages behind (MK/FAQ.md:1665-1688).
6. Indexes are unusable while NOTIFY selects MessageNew/MessageExpunge (ImapFolder.cs:176-182). Use UIDs only.
7. `DisposeAsync` sends no LOGOUT; call `DisconnectAsync(true)` on clean shutdown (MK/ReleaseNotes.md:296-299).
8. Oversized UIDVALIDITY values are rejected once QRESYNC is enabled (MK/ReleaseNotes.md:89-92).
9. mailcow declares about a dozen alias mailboxes per role with the same special-use flag (MC/data/conf/dovecot/dovecot.folders.conf:1-60). Resolve roles from `folder.Attributes` yourself.
10. Field quirks recorded by Wino-Mail (UnifiedImapSynchronizer.cs): servers that cap a large FETCH yet answer OK (:509-559), HIGHESTMODSEQ advancing without FETCH data (:692-703), iCloud losing the selection after a QRESYNC open (:823-835), ENVELOPE text downgraded without UTF8=ACCEPT (:1031-1066).
11. Changed advice in 5.x: prefer `ImapIdleSession` over hand-written IDLE loops; use `ErrorType` and `IsTransient` instead of parsing messages; `Envelope.ToString()` is now safe to persist.

## 3. Implications and recommendations for cowlook

| Decision | Options | Recommendation |
|---|---|---|
| Library | MailKit 5.2 or an own IMAP stack | MailKit 5.2.x and MimeKit.Core; add MimeKit.Cryptography only when S/MIME or PGP is in scope. Track 5.x releases closely. |
| Connection ownership | lock per client, or actor with a channel | Actor per connection with a sticky plus burst pool; never expose `IMailFolder` outside it. |
| Change feed | IDLE per folder, NOTIFY, or polling | NOTIFY plus `ImapIdleSession` where advertised; otherwise IDLE on INBOX and a LIST-STATUS poll every 1-2 min while active. |
| Cache depth | full mirror, or metadata plus on-demand bodies | Metadata for all folders; bodies and attachments on demand in a size-bounded blob cache. |
| Sync activation | always-on or session-driven | Session-driven with a grace period; always-on as an opt-in. |
| Lists and threads | server SORT/THREAD or database | PostgreSQL for lists, sorting and conversations; IMAP SEARCH for full text. |
| Idempotency | best effort or durable outbox | Durable outbox with marker headers and UID maps. |
| Wino-Mail | reuse code or learn from it | GPLv3 (WM/LICENSE.md): design reference only. |
| mailcow transport | TLS to Dovecot, or plaintext on the Docker network as SOGo does | Decide with topics 01/02; plaintext from a whitelisted address halves Dovecot processes. |

Challenge to the working interpretation: "authentication passed through, no password database" conflicts with reconnects, IDLE and any background sync unless cowlook keeps the user's secret in memory (lost on restart) or uses a server-side trust mechanism. mailcow already gives SOGo one: a master user and a static SSO passdb (MC/data/Dockerfiles/dovecot/docker-entrypoint.sh:186-226).

## 4. Risks, unknowns, and what needs an empirical spike

- **Spike A (capabilities).** Capture CAPABILITY, NAMESPACE and a NOTIFY session from a real mailcow; confirm NOTIFY reports changes in non-selected folders and the shared namespace.
- **Spike B (.NET 11).** Build and run MailKit 5.2.0 (net10.0 asset) on .NET 11; not verified here because package code was not executed.
- **Spike C (scale).** Measure cowlook memory per idle TLS connection and Dovecot process usage for 500 simulated users; validate the 1024-process ceiling and the effect of `imap_hibernate_timeout` (default 0, DC/src/imap/imap-settings.c:109).
- **Spike D (QRESYNC cost).** Time a QRESYNC open and a first sync on a 100k-message folder; verify Dovecot's VANISHED (EARLIER) behaviour for old checkpoints.
- **Unknown send outcomes.** A connection lost after DATA cannot be resolved by protocol; needs a product decision.
- **Supply chain.** Single-maintainer library with security fixes in four December 2026 releases (MailKit 5.1.1 and 5.2.0, MimeKit 5.1.1 and 5.2.0); plan for fast patch adoption.
- **UNVERIFIED.** Exchange Online IMAP connection limits; OAuth session lifetime after token expiry; OBJECTID support in Dovecot 2.4.

## 5. Open questions for the product owner

1. Should mail sync run only while a user has an open session, or also in the background (needed for push notifications)?
2. May cowlook hold a reusable credential (in memory, encrypted at rest, or a mailcow master/SSO login) so that it can reconnect without the user typing the password again?
3. How much mail should the server cache: metadata only, or bodies and attachments too, with what retention and quota per user?
4. If the SMTP server's answer is lost while sending, should cowlook resend automatically (risk: duplicate) or ask the user?
5. Are S/MIME and OpenPGP in scope for the first release?
6. Is changing mailcow's Dovecot configuration (process limits, a whitelisted address for cowlook) acceptable for the baseline install?

## 6. Source index

Cloned sources (read 2026-12-26):

- MK MailKit@ef48b9f: MailKit/MailKit.csproj; nuget/MailKit.nuspec; README.md; ReleaseNotes.md; PortingGuide.md; FAQ.md; TODO.md; SECURITY.md; Telemetry.md; rfc/rfc7162.txt, rfc/rfc5465.txt; MailKit/Net/Imap/{ImapClient, AsyncImapClient, ImapEngine, ImapFolder, ImapFolderFetch, ImapFolderSearch, ImapFolderFlags, ImapIdleSession, ImapIdleOptions, ImapIdleEvent, ImapIdleContext, ImapCommand, ImapStream, ImapCapability, ImapFeatures, ImapEventGroup, ImapImplementation}.cs; MailKit/Net/Smtp/{SmtpClient, SmtpCapability, SmtpSendRequest}.cs; MailKit/Security/{SaslMechanism, SaslMechanismPlain}.cs; MailKit/{MailService, MailTransport, SendRequest, FetchRequest, MessageSummary, MessageSummaryItems, MessageThreader, ProtocolLogger, Telemetry, CommandErrorType, ProtocolErrorType}.cs; Documentation/Examples/{ImapSyncExamples, ImapIdleExample, ImapIdleSessionExample}.cs; Documentation/Content/{Working-With-IMAP, Sending-Messages-With-SMTP}.aml; samples/ImapClientDemo/ImapClientDemo/ImapSession.cs and README.md.
- MM MimeKit@5911665: MimeKit/MimeKit.csproj; MimeKit.Cryptography/MimeKit.Cryptography.csproj; nuget/MimeKit.Core.nuspec; ReleaseNotes.md; FAQ.md; MimeKit/{MimeContent, MimeContentStorage, MimeMessage, TextPart, ParserOptions, AttachmentCollection}.cs; MimeKit/Text/{HtmlToHtml, TextPreviewer}.cs.
- WM Wino-Mail@da19d39 (GPLv3): Directory.Packages.props; src/Wino.Providers.Imap/Synchronizers/{ImapSynchronizer, ImapDraftUpdates}.cs; Synchronizers/ImapSync/UnifiedImapSynchronizer.cs; Integration/{ImapClientPool, ImapServerQuirks, WinoImapClient}.cs; src/Wino.Core/Services/MailKitSmtpTransport.cs.
- MC mailcow-dockerized@2dbcac6: data/conf/dovecot/dovecot.conf; data/conf/dovecot/dovecot.folders.conf; data/Dockerfiles/dovecot/docker-entrypoint.sh; data/conf/postfix/main.cf; data/conf/postfix/master.cf.

Web (accessed 2026-12-26):

- https://raw.githubusercontent.com/dovecot/core/2.3.21.1/configure.ac
- https://raw.githubusercontent.com/dovecot/core/2.3.21.1/src/imap/imap-settings.c
- https://raw.githubusercontent.com/dovecot/core/2.3.21.1/src/imap/imap-client.c
- https://raw.githubusercontent.com/dovecot/core/2.3.21.1/src/imap/imap-common.h
- https://raw.githubusercontent.com/dovecot/core/2.3.21.1/src/lib-storage/mail-storage-settings.c
- https://doc.dovecot.org/2.3/admin_manual/login_processes/
- https://doc.dovecot.org/latest/core/config/mailbox_formats/maildir.html
- https://github.com/dovecot/core/releases (REPLACE in 2.4.1; search-result summary, unverified)
- https://support.mozilla.org/en-US/kb/thunderbird-and-gmail (Gmail 15 connections)
