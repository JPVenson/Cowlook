# 04 - Providers and mail synchronisation

> cowlook | architecture | 2026-12-28 | status: draft v2, R1 as in section K of the decision log; built in a simpler form

### State of the implementation, 2026-12-28 (WP-107 to WP-110, WP-115, WP-202, WP-215, WP-220)

Mail is read, organised, followed and sent through this design with fewer parts. A line that begins with **Today** says how the build
differs from the section around it. What has no such line works as described or, if it is a number or a fallback, is not measured.

| Component | Today |
|---|---|
| Engine: `MailboxEngine`, `AccountActor`, `FolderReader`, `TroubleFinder`, `ChangePublisher`, `ChangeHub` | in `Cowlook.Server/Services/Sync` |
| Snoozed messages: `SnoozeWorker` (10.7) | in `Cowlook.Server/Services/Mail` |
| Adapter: `ImapMailStore` on MailKit, `SmtpTransport` with a dialogue of its own | in `Cowlook.Providers.Imap`; interfaces `IMailStore` and `IMailTransport` in `Cowlook.Core/Mail` |
| Servers of added mailboxes: `ServerConnectors` finds the server through the credential (03, 10.2); slower paths of 5.3 | in `Cowlook.Providers.Imap`; tried against Dovecot with hidden capabilities and against a second mailcow mailbox over TLS |
| Not built | prefetch, metrics |

This document defines how `Cowlook.Core` talks to mail back ends, how `Cowlook.Providers.Imap` drives IMAP and SMTP through MailKit 5.2, and how the synchronisation engine keeps the PostgreSQL cache equal to the server. What belongs to R1 is decided by `../plan/00-r1-core.md` ("00-core"); endpoints, tables and configuration keys belong to documents 05, 06 and 12.

**Everything here is R1.0 unless the heading, row or sentence says otherwise** ("after R1", R2, R3, or "in-stack, on demand"). The text describes the attachment side-by-side: cowlook is outside mailcow's network, uses its published TLS ports and works with one temporary app password per account (D-04, D-10). Numbers without a key are constants of the build (D-115). Server and library behaviour was read in sources and cross-checked, but not executed; where the design depends on it, the spike is named or the statement is marked unverified.

## 1. Requirements covered

| Requirement | Section |
|---|---|
| REQ-ARCH-02, REQ-ARCH-03 | 3, 4: the protocol stays behind provider interfaces and capability flags |
| REQ-ARCH-04, REQ-IMP-05 | 6.1, 7, 8: the server synchronises and watches for new mail |
| REQ-CONN-01, REQ-CONN-02, REQ-CONN-03 | 6 (mailcow, R1), 5.3 (other IMAP servers, R2), 13 (Graph, R3); one actor and one provider set per account |
| REQ-DEP-01 | 5.2, 6.3, 7: mailcow profile, transport security, connection budget |
| REQ-AUTH-01 | 6.2: every connection takes its credential from the credential provider |
| REQ-UI-02, REQ-IMP-02 | 8.2, 8.3, 10: folders, roles, message actions |
| REQ-UI-04 | 8.5 to 8.7, 8.11, 8.12: metadata for lists, conversations and filters |
| REQ-IMP-01, REQ-ID-01, REQ-ID-02 | 3.3, 6.7, 10.4 (submission, drafts, Sent copy); 8.5 (delivery headers) |
| REQ-IMP-03 | 11 |
| REQ-IMP-04, REQ-IMP-09 | 8.5, 9: synchronisation reads structure only; an invitation is read when it is opened |
| REQ-IMP-13 | 12 |

## 2. Structure and deliveries

| Component | Project (D-54) | Responsibility |
|---|---|---|
| `AccountSupervisor` | `Cowlook.Core` | Registry of account actors, activation, supervision, global budgets |
| `AccountActor` | `Cowlook.Core` | One per active account: priority mailbox, scheduling, applying results |
| `SyncApplier` | `Cowlook.Core`, store access through interfaces implemented in `Cowlook.Persistence` | Applies one batch in one transaction: change counter (D-20), rows, threads, counters, checkpoint (D-17) |
| Provider set | `Cowlook.Providers.*` | Speaks the protocol, returns snapshots, never touches the store |
| `ImapAccountSession`, `ImapConnection`, `SmtpSubmitter` | `Cowlook.Providers.Imap` | The connections of one account, each owned by a single-reader queue (D-15) |
| `MailProfile` | Record in `Cowlook.Core`; the mailcow instance comes from `Cowlook.Providers.Mailcow`, which composes the back-end type (D-63) | Fixed behavioural differences of a back-end type (D-55) |

**Today** the names of this table are those of the target. The provider set is one `IMailStore` for each connection, without profile
and without capability flags; a server without QRESYNC is refused.

The provider decides how to ask the server; the engine decides when, in which order, and what an answer means for the cache.

| Feature | Delivery |
|---|---|
| Interfaces, capability flags, one actor per account, IMAP and SMTP adapter with the mailcow profile, one synchronisation path (8.7), both watch modes, folders of the shared namespace, pins as keywords | R1.0 |
| Reading the calendar part of an opened invitation (9.2) | R1.2 |
| Categories (D-114); editing folder permissions; always-on synchronisation (D-60) | after R1 |
| Other IMAP servers: feature detection, role heuristics, servers without QRESYNC, recognising moves of other clients, preview fill, emulated move, OBJECTID, REPLACE | R2 |
| Microsoft Graph provider | R3 |
| Endpoints on mailcow's network and impersonation | in-stack, on demand (D-118) |

## 3. Provider interfaces

### 3.1 The shape shared by all providers

1. One provider set exists per active account. The back-end type creates it when the account actor starts; the actor disposes it.
2. Methods return immutable snapshots. No protocol-library type crosses the interface; remote identifiers and checkpoints are opaque to `Cowlook.Core`.
3. A `CancellationToken` means "the caller no longer needs the result". It never aborts a running protocol command (section 6.1).
4. Providers read the cache only through a read-only view passed in by the engine and never write to the store.
5. Credentials come from the credential provider (03, 2.1) and are requested again at every connect, with the purpose `MailStore` or `Transport`. A definitive rejection is reported to it and never repeated with the same secret (D-13).
6. Failures are `ProviderException` with a kind from one taxonomy (section 3.4).

```csharp
// Cowlook.Core. One implementation per back-end type: mailcow, imap (R2), graph (R3) (D-14).
public interface IBackEndType
{
    string Name { get; }
    // Connects, authenticates, detects capabilities.
    Task<IAccountProviders> OpenAccountAsync(AccountContext context, CancellationToken ct);
}

public sealed record AccountContext(
    AccountId Account, string BackEndId, MailProfile Profile,
    IBackendCredentialProvider Credentials,   // document 03, 2.1
    IPAddress? ClientAddress,          // browser address for D-13, only with a typed password (R2); else null
    TimeProvider Clock);

public interface IAccountProviders : IAsyncDisposable
{
    ProviderDescriptor Descriptor { get; }      // back-end type, server identification, limits
    MailCapabilities Capabilities { get; }      // section 4
    event Action? CapabilitiesChanged;
    IMailStoreProvider Store { get; }
    IMailTransportProvider Transport { get; }
    // Further members (D-14): sender grants (07), rules and automatic replies (08), calendar and contacts (09).
}

public readonly record struct RemoteFolderRef(string Path);                        // IMAP: full path
public readonly record struct RemoteMessageKey(long Number, string? Text = null);  // IMAP: UID; Graph: id in Text
public sealed record SyncCheckpoint(string Provider, int Version, string Payload); // stored verbatim
public enum WorkClass { Interactive, UserOperation, LiveSync, InteractiveFill, Backfill, Prefetch, Maintenance }
```

The interfaces carry the suffix `Provider`, because MailKit defines `IMailStore` and `IMailTransport`.

**Today** mail reports failures as `BackEndUnavailableException`, `BackEndRefusedException`, `CredentialRefusedException` and
`FolderChangedException` (`Cowlook.Core/Errors`). Only calendars and address books use `ProviderException`.

### 3.2 Mail store

**Today** `IMailStore` stands for one open connection. `ReadChangesAsync` and `ReadOlderAsync` return a `FolderStep` with new
messages, marks, removals and the next `FolderCursor`; the other calls are one per command. Content comes as a whole message, never
as a part.

```csharp
public interface IMailStoreProvider
{
    // Folders with attributes, rights, server counters and an opaque change token each.
    Task<FolderListSnapshot> ListFoldersAsync(WorkClass work, CancellationToken ct);

    // One bounded step for one folder. The engine commits the batch and its checkpoint in one transaction (D-17).
    Task<FolderSyncBatch> SyncFolderAsync(FolderSyncRequest request, CancellationToken ct);
    // Previews for rows that were stored without one (section 8.13).
    Task<IReadOnlyList<RemotePreview>> FetchPreviewsAsync(
        RemoteFolderRef folder, IReadOnlyList<RemoteMessageKey> keys, WorkClass work, CancellationToken ct);

    // "Folder X may have changed", "folder list may have changed", "watching lost".
    IAsyncEnumerable<MailChangeSignal> WatchAsync(CancellationToken ct);

    // Content, streamed into a sink with bounded memory (section 9).
    Task<TransferResult> FetchPartAsync(PartFetchRequest request, IPartSink sink, CancellationToken ct);
    Task<TransferResult> FetchRawAsync(RemoteMessageRef message, IPartSink sink, CancellationToken ct);
    // Only for messages whose structure was unknown at synchronisation (D-93, section 9.1). IMAP never needs it.
    Task<OpenedMessage> OpenAsync(RemoteMessageRef message, IPartSink sink, CancellationToken ct);
    Task<IReadOnlyList<HeaderField>> FetchHeadersAsync(RemoteMessageRef message, WorkClass work, CancellationToken ct);

    // Confirmed writes (section 10).
    Task<MailWriteResult> ApplyAsync(MailWrite write, WorkClass work, CancellationToken ct);
    Task<AppendResult> AppendAsync(AppendRequest request, WorkClass work, CancellationToken ct); // key and folder validity
    Task<FolderWriteResult> ApplyFolderAsync(FolderWrite write, WorkClass work, CancellationToken ct);

    // Body search delegated to the back end (section 11).
    IAsyncEnumerable<SearchHitBatch> SearchAsync(MailSearchRequest request, CancellationToken ct);

    Task<string> GetIncarnationMarkerAsync(CancellationToken ct);    // section 8.14
    Task<QuotaSnapshot?> GetQuotaAsync(CancellationToken ct);
}

public enum SyncMode { Head, Incremental, Fill, Backfill, Reconcile }   // Reconcile: the full comparison of 8.9

public sealed record FolderSyncRequest(
    RemoteFolderRef Folder, SyncCheckpoint? Checkpoint, SyncMode Mode, int MaxMessages, bool WithPreview,
    WorkClass Work, ICachedFolderView Cache, KeyRange? Wanted = null);   // Wanted: range for Fill

public sealed record FolderSyncBatch(
    SyncCheckpoint Checkpoint,
    FolderCounters Counters,                      // total and unread as the server reports them
    IReadOnlyList<RemoteMessage> Upserts,         // metadata of section 8.5; the structure may be missing (9.1)
    IReadOnlyList<RemoteFlagState> FlagChanges,   // only for keys the cache holds
    IReadOnlyList<RemoteMessageKey> Removed,
    FolderCoverage Coverage,                      // the part of the folder the cache covers now
    bool More,                                    // further steps of this mode are pending
    FolderReset? Reset);                          // discard the folder's cache first

public interface ICachedFolderView                // implemented by the engine over the store
{
    ValueTask<int> CountAsync(CancellationToken ct);
    IAsyncEnumerable<CachedMessageState> ReadAsync(KeyRange range, CancellationToken ct); // key, flags, keywords
}
```

`MailWrite` names **one source folder** and is a closed set: `SetFlags` (flags and keywords to add and to remove for a list of keys), `Move`, `Copy`, `Expunge` (listed keys only). `MailWriteResult` reports every key as applied, not found or failed and carries the map from old to new key for moves and copies.

### 3.3 Mail transport

**Today** `IMailTransport` has two calls: `SubmitAsync` takes the finished message as a stream and a function that runs right before
the first byte; `ProbeAsync` asks for a sender. The message is built by the server before (07, 8.5).

```csharp
public interface IMailTransportProvider
{
    Task<TransportLimits> GetLimitsAsync(CancellationToken ct);   // size limit, DSN, international addresses
    // Stage Building; repeatable, sends nothing. SMTP: renders the MIME and checks its size.
    // Graph: creates or updates the remote draft and uploads attachments.
    Task PrepareAsync(SubmitRequest request, CancellationToken ct);
    // Stage Submitting. One attempt, never retried inside.
    Task<SubmitResult> SubmitAsync(SubmitRequest request, ISubmissionObserver observer, CancellationToken ct);
    // Authenticate, MAIL FROM, RCPT TO, reset; no message data (D-21; document 07, section 5).
    Task<SenderProbeResult> ProbeSenderAsync(MailAddress sender, MailAddress recipient, CancellationToken ct);
}

// Called once, immediately before the step after which the outcome can be unknown: on SMTP after the server's
// go-ahead and before the first byte of message data, on Graph before the send call. Synchronous, because
// MailKit's hook is. An exception aborts the submission without sending data.
public interface ISubmissionObserver { void DataStarting(); }

public sealed record SubmitRequest(
    Guid OperationId,
    OutgoingMessage Message,                    // structured, the same for every back end (D-93)
    IMimeSource Mime,                           // renders it on demand; Graph never asks
    ITransportState State);                     // opaque data the transport reads and saves (used by Graph, R3)

public sealed record OutgoingMessage(           // built by the send pipeline (document 07, sections 8.5 and 9.1)
    MailAddress From, MailAddress? Sender, IReadOnlyList<MailAddress> ReplyTo,
    IReadOnlyList<MailAddress> To, IReadOnlyList<MailAddress> Cc, IReadOnlyList<MailAddress> Bcc,
    string Subject, string MessageId, DateTimeOffset Date, Importance Importance,
    string TextBody, string? HtmlBody,          // sanitised
    IReadOnlyList<OutgoingAttachment> Attachments,   // name, type, size, content id, inline; content opened as a stream
    OutgoingCalendarPart? Calendar,             // invitation mail in client mode (R2; document 09, 10.1)
    MessageRelation? Relation);                 // reply, reply all or forward: remote key, Message-ID and references of the original

public interface IMimeSource                    // implemented by Cowlook.Rendering
{
    // The first call writes the message to the spool; later calls, also after a restart, return the same bytes.
    Task<SpooledMessage> GetAsync(CancellationToken ct);
}

public enum SubmitOutcome { Accepted, RejectedPermanently, RejectedTemporarily, OutcomeUnknown }
public enum SubmitStage { None, Connect, Authenticate, Size, Sender, Recipients, Data, AfterData }

public sealed record SubmitResult(
    SubmitOutcome Outcome, SubmitStage FailedAt, string? ServerResponse,
    IReadOnlyList<RecipientResult> Recipients, TimeSpan? RetryAfter);

public enum SenderVerdict { Accepted, Refused, Inconclusive }
public sealed record SenderProbeResult(SenderVerdict Verdict, SubmitStage DecidedAt, string? ServerResponse);
```

The transport receives a structured message and a way to render it, not finished MIME, because Microsoft Graph sends a server-side draft (D-93; 13, 6.3). `OutcomeUnknown` means that the connection ended after the observer was called and before the final reply. The transport never resolves that state (D-18; 07, 8.9).

### 3.4 Errors

```csharp
public enum ProviderErrorKind
{
    AuthenticationFailed, AuthenticationUnavailable, Unreachable, TlsFailure, ConnectionLost, Timeout,
    Transient, Throttled, LimitExceeded, QuotaExceeded, PermissionDenied, NotFound, AlreadyExists,
    NotSupported, Rejected, ProtocolViolation, Bug
}

public sealed class ProviderException : Exception
{
    public ProviderErrorKind Kind { get; }
    public TimeSpan? RetryAfter { get; }
    public string? Diagnostic { get; }    // sanitised server text: no credentials, no message content
}
```

Section 12.1 maps library signals to kinds and kinds to actions.

## 4. Capability flags for mail

The types live in `Cowlook.Contracts` (D-54); the spelling is that of document 05, 5.2, group `mail`. A provider fills them at connect from profile and detection. The client hides what a flag denies (D-14). The group `send` belongs to 07, section 11.

| Flag | Meaning | mailcow (R1) | generic IMAP (R2) | Graph (R3) |
|---|---|---|---|---|
| `keywords` | Free keywords on messages | yes | if the folder allows new keywords | no |
| `categories` | `server`, `local` (kept in cowlook only, D-75) or `none` | `none`; after R1 `server`, as keywords | `server`, else `local` | `server` |
| `pin` | The same three values | `server`, as keyword | `server`, else `local` | `local` |
| `categoryColorsOnServer`, `maxCategories` | Colours stored by the back end; categories per account | no; after R1 15 | no; 15 | yes; document 13 |
| `flagStates` | Follow-up flag has "complete" and dates | no | no | yes |
| `reportJunk` | Junk and not-junk commands | yes, server learns | if a Junk folder resolves | yes |
| `archive` | Archive command | yes | if resolved or creatable | yes |
| `expungeSelected` | Permanent delete of single messages | yes | with UIDPLUS | yes |
| `sharedFolders` | Folders of other mailboxes are listed | yes | with a shared namespace | declared mailboxes |
| `bodySearch` | `none`, `unindexed`, `indexed` | `indexed` until section 11 finds otherwise | `unindexed` | `indexed` |
| `rawMessage` | Original bytes can be downloaded | yes | yes | regenerated |
| `quota` | Storage use and limit known | yes | with QUOTA | no |
| `internationalAddresses` | Non-ASCII local parts can be sent | no | with SMTPUTF8 | yes |

The provider also reports the server's size and recipient limits (07, 11). Each folder carries `rights` derived from the server's access list (05, 5.4).

Provider traits stay inside the engine: `AtomicMove`, `ReturnsNewKeys`, `StableRemoteKeys`, `ServerThreadKeys`, `ServerStoresSentCopy`, `PushSignals`, and `MaxConcurrentCalls`, which the actor never exceeds.

## 5. Back-end types and profiles

### 5.1 Profile record

```csharp
public sealed record MailProfile(
    string Name,                                                    // "mailcow" or "generic"
    IReadOnlyDictionary<FolderRole, string> PinnedFolders,          // role to literal path
    IReadOnlyDictionary<FolderRole, IReadOnlyList<string>> WellKnownNames,   // R2
    JunkPolicy Junk, SharedNamespacePolicy Shared, KeywordPolicy Keywords,
    IReadOnlyList<string> DeliveryHeaders, bool ServerStoresSentCopy,
    MailLimits Limits, ExpectedCapabilities Expect);
```

A profile is an assumption. At every connect the adapter compares `Expect` with what the server advertises, logs a mismatch once and uses detection for that item. The one capability R1 cannot do without is QRESYNC (8.7).

### 5.2 What the mailcow profile fixes

Source: reports 04 and 06, from mailcow's configuration at one commit and Dovecot 2.3.21.1 sources. G5 captures the live values. Sections 5 to 8 must be checked again when mailcow ships Dovecot 2.4.

| Item | Value |
|---|---|
| Namespaces | Personal: empty prefix, separator `/`. Shared: `Shared/<owner address>/<folder>`. |
| Special folders | Roles are pinned to the literal paths `Drafts`, `Sent`, `Trash`, `Junk`, `Archive`, which mailcow creates and subscribes. 92 further names carry the same special-use attributes when such a folder exists (for example `Sent Items`); for cowlook they are ordinary folders (D-15). |
| Sent copy | The server stores none; cowlook appends after acceptance (D-19). |
| Shared namespace | Shared mailboxes appear as folders inside the user's account (D-94), listed in full. The read state is shared by all users of a folder. Quota of other owners is hidden. Rights granted through mailbox groups are read-only. |
| Keywords | New keywords allowed, at most 50 characters. Maildir persists only 26 distinct keywords per folder in file names. |
| Delivery headers | `X-Original-To`, then `Delivered-To`; the first occurrence of each. |
| Limits | Message size 104,857,600 bytes; 1,000 recipients; no SMTPUTF8; DSN available. A rate limit answers with a temporary rejection after the message data. |
| Expected capabilities | QRESYNC, CONDSTORE, NOTIFY, IDLE, UIDPLUS, MOVE, LIST-STATUS, SPECIAL-USE, ESEARCH, PREVIEW, ID, ENABLE, UNSELECT, QUOTA, ACL. Never expected: OBJECTID, REPLACE, UTF8=ACCEPT. |
| Authentication | PLAIN and LOGIN only. The app password's own protocol switches count, not those of the mailbox (D-10). |
| Full-text index | Optional (D-23): installations upgraded from older versions run without it. With it, `Junk`, `Trash` and folders with more than 20 recent messages are indexed only by the first search in them. |

Junk and ham learning is triggered by mailbox name and command, not by flags (G5 confirms):

| Action | IMAP command | Server reaction |
|---|---|---|
| Mark as junk | MOVE into `Junk` | Learns spam inside the command (slow: several HTTP calls per message) |
| Not junk | MOVE from `Junk` to the Inbox | Learns ham |
| Delete from Junk | MOVE to `Trash`, or expunge in place | None. Any other target learns ham; this is why Trash is pinned to the literal name. |
| Move or archive from Junk elsewhere | MOVE | Learns ham. mailcow's contract; a client cannot suppress it. |
| Append to Junk, keyword changes; Junk of a shared mailbox | APPEND, STORE; MOVE | None; cowlook sets no junk keywords on mailcow |

### 5.3 Feature detection for generic IMAP servers (R2)

**Today** built for added mailboxes, with these differences from the table:

- Without QRESYNC messages that are gone are noticed by their number, once a folder is known completely. Until then it is looked at again in every round.
- With CONDSTORE alone the changed marks are asked for by number. Without it a folder is compared as a whole when its number of messages or of unread ones has changed. A flag set elsewhere is therefore seen only with the next such change.
- Without IDLE the server is asked every 20 seconds.
- Without UIDPLUS a stored message is searched by its Message-ID. Otherwise the copy of a draft would never be replaced and always be added.
- The connection has to be encrypted from the start for IMAP. For SMTP and ManageSieve STARTTLS is possible; a server that does not offer it, or says something before the encryption that was not asked for, is not used.
- All mailboxes share the cap `Imap:MaxConnections` of the own server.
- Not tried: Gmail, whose folder "All Mail" has every message a second time, iCloud, GMX and web.de. Outlook.com works with tokens in place of passwords (13, section 0), tried against a stand-in only.
- A refused sign-in with `[UNAVAILABLE]`, `[INUSE]`, `[LIMIT]` or `[SERVERBUG]` (RFC 5530), or Exchange's "User is authenticated but not connected", says nothing about the password. It is tried again later. This holds for the own server too.

| Capability | When absent |
|---|---|
| NAMESPACE; SPECIAL-USE, XLIST; LIST-STATUS | Empty prefix, separator from LIST; name heuristics (8.3); STATUS per folder |
| QRESYNC, CONDSTORE | The paths of 8.7 for R2 |
| NOTIFY; IDLE | IDLE on the Inbox plus status poll; NOOP polling by MailKit |
| UIDPLUS | New keys are searched by marker after append and copy; `expungeSelected` off |
| MOVE | Emulation (10.3) |
| PREVIEW; OBJECTID; REPLACE | 8.13; fingerprint (8.10); append, then expunge |
| ESEARCH, UTF8=ACCEPT, ID, QUOTA, ACL | Skipped; flags off; full rights assumed in the personal namespace |
| SMTP SIZE, DSN, SMTPUTF8 | Size unknown; flags off |

Not used in any release: SORT and THREAD (lists and conversations come from PostgreSQL), COMPRESS (memory per connection).

## 6. IMAP and SMTP adapter

The adapter is written against the MailKit 5.x API only (D-15). API behaviour cited here was read in the 5.2.0 source; G9 confirms build and behaviour on .NET 11.

### 6.1 Connection ownership and command queue

An `ImapConnection` is one MailKit client, one bounded channel of jobs and one loop reading it. Nothing else touches the client. A job has a work class, a cost, a deadline and an `Abandon` token, which is never passed to MailKit.

1. One job runs at a time. MailKit has no asynchronous lock. An overlapping call throws, **but its command stays queued in MailKit and runs with the next one**, so a call that seems to have failed may still change the mailbox. The single reader is a correctness rule.
2. A running command is never cancelled, because MailKit then disconnects. `Abandon` before start drops the job. `Abandon` during the run lets it finish; a read result is discarded, a write result is still applied to the cache.
3. Waiting for changes is the exception: cancelling the token of the idle session's wait ends IDLE with DONE and keeps the connection usable. On a dead connection that wait never returns; hence the watchdog below.
4. A job past its deadline means a stuck connection: the connection is disposed and the job fails with `ConnectionLost`.
5. MailKit event handlers only append to job-local lists and never call the client. Jobs return records and arrays; folder objects, summaries and MIME entities stay inside the loop.
6. One folder is open per connection; the loop opens what a job names. A synchronisation step always starts with a fresh open.
7. Messages are addressed by UID. Sequence numbers are used only for head pages (8.6) and only on a connection that has not registered NOTIFY.
8. Flags are changed with additive or subtractive STORE, never a replacing one, so keywords of other clients survive.

**Today** an account has two connections. One does all work, one job at a time in the order interactive, command, delivery, live,
fill. The other only watches. Both stay open as long as the account is active, so an idle user costs two connections, and a long
search or a large message holds up everything else of that person.

An account has one **watch connection** and at most two **work connections** (D-16). Jobs are routed by cost:

| Cost | Jobs | Connection |
|---|---|---|
| Short | Folder list, incremental step, write on at most 50 messages (no junk moves on mailcow), folder operation, header fetch, previews, body part up to 512 KiB | A free open work connection; otherwise the watch connection, whose wait is ended first |
| Long | Head pages of other folders, fill, backfill, full comparison, larger parts, raw messages, search, larger write chunks, junk moves on mailcow, append | A work connection, opened on demand, closed after 60 s without jobs |

A short job never opens a work connection, except while the watch connection reconnects or in the state `SendOnly` (8.1). An idle user therefore costs one connection.

**Today** the watch opens the inbox and waits there with IDLE, at most one minute. After every change and every minute all folders are
listed with their state, and those whose token moved are read. NOTIFY is not used, so a change outside of the inbox shows within a
minute. The watch opens the inbox before the first look, so nothing slips through between the two. `TimeLimitedStream` replaces the
watchdog: a connection on which one read or one write gets no further for two minutes is given up (11 minutes for submission, because
Postfix may think for ten minutes at the end of a message). TCP keep-alive finds a computer that is gone.

**Watching** (D-16; read in MailKit's source, behaviour unverified until G5). The order matters:

1. Enable QRESYNC (6.2), then list all folders. MailKit reports events only for folders it already knows, and Dovecot reports modification sequences of other folders only after QRESYNC is enabled.
2. Select the Inbox and keep it selected; MailKit can wait only with a folder selected.
3. With NOTIFY: register message-new, message-expunge and flag-change events for the *selected* group (without it the Inbox itself falls silent), the personal namespace and the shared subtree, plus mailbox-name and subscription events. Run one status listing to close the window since step 1. Then wait in MailKit's idle session.
4. Every event becomes one signal "folder F may have changed". The loop also subscribes to the client's folder events, because changes that arrive while another command runs are not part of the next batch of the idle session.
5. **Catch-up poll.** With NOTIFY the loop ends the wait every 10 minutes and compares change tokens (8.2). Folders that turn out not to be reported (possibly the shared namespace) stay on the interval of step 6.
6. Without NOTIFY it does so every 120 s; IDLE covers only the Inbox.
7. **Watchdog.** It runs outside the loop and sees the time of the last byte from the server through the protocol logger. It disposes the connection after 5 minutes of silence (Dovecot sends a sign of life about every two minutes during IDLE), or when an ended wait has not returned after 30 s. Servers without a sign of life (R2): only the second rule, at every IDLE refresh.

### 6.2 Opening a connection

1. Take a slot from the budget (section 7), or wait or fail according to the work class.
2. Create the socket in cowlook, because MailKit sets no TCP keep-alive; connect with a timeout. Hand it to MailKit with the TLS mode and the expected certificate name (6.3).
3. If the server offers ID, send client name and version.
4. Get a credential for the purpose `MailStore` and authenticate with SASL PLAIN (LOGIN as fallback).
5. Enable QRESYNC, and UTF8=ACCEPT where advertised: once per connection and before any folder is opened, otherwise MailKit refuses it.
6. Take the capability snapshot and compare it with the profile.

**Today** steps 1, 3 and 6 are missing, and step 6 is one question: does the server offer QRESYNC?

A rejected credential gives `AuthenticationFailed`. The adapter reports it to the credential provider and does not present the same secret again, because each attempt counts as a failed login at mailcow (D-13). The broker then checks the grant (8.1; 03, 8.2). **No app password is created again behind the user's back (D-103).** Many rejections at once open the circuit breaker of the back end (03, 8.1). Dovecot accepts a deleted app password for up to five minutes from its cache, and open connections continue.

### 6.3 Transport security (D-64)

Every connection uses TLS and checks the certificate against mailcow's public host name; there is no fallback to plaintext and no retry without a check. IMAP uses the published port 993, submission port 465, both with implicit TLS. `Tls:TrustAnchorFile` adds a private certificate authority. Revocation is not checked, because the egress list of D-51 has no route to revocation services.

On the mailcow host the name is mapped to the host gateway, so the connection stays local (D-04). mailcow restarts Dovecot and Postfix at every certificate renewal; all connections then drop at once (12.2).

*In-stack, on demand:* STARTTLS on Dovecot's and Postfix's service aliases, ports 143 and 588 (G3), with mailcow's public name passed to MailKit as the handshake host, and the login name in the master form (03, Appendix A).

### 6.4 Client address forwarding (R2, D-13)

With a password the user typed (`UserPassword`), at sign-in and at reconnects of that session, the ID command carries `x-originating-ip` with the browser address before authentication. Dovecot honours it only from its trusted networks. **With app passwords nothing is forwarded**, so R1 needs no entry at mailcow: a stale server-side credential must not get a user's address banned. Set-up: 03, 6.5.

### 6.5 Timeouts and keep-alive (starting values, G8)

| Item | Value |
|---|---|
| TCP connect; TLS handshake with greeting | 10 s each |
| MailKit read and write timeout, IMAP | 120 s |
| TCP keep-alive | Idle 60 s, interval 15 s, 4 probes. Detects a dead peer in about two minutes, also during IDLE, where MailKit disables its read timeout. |
| IDLE refresh; watchdog | 5 minutes (library default 9; the protocol requires less than 29); 5 minutes of silence or 30 s after an ended wait (6.1) |
| Job deadlines | Short job 30 s; step 120 s; search per folder 90 s (10 minutes while `unindexed`); transfer window 120 s; junk chunk 120 s |
| SMTP | Connect 10 s; read and write 300 s, because content scanning precedes the final reply |

### 6.6 Protocol logging with redaction (D-53)

Off by default; `Diagnostics:ProtocolTrace:Accounts` turns it on for at most five mailboxes until 24 hours after the start.
**Today** the trace covers IMAP, submission, ManageSieve and the calendar server, all in one file for each mailbox: `data/traces/<address>-<start>.log`, readable for the user of the server only. A line has the time, the protocol with the number of the connection, `C` or `S`, and what was said. `ImapTrace` reads the dialogue itself, because the pieces that reach a logger of MailKit begin and end anywhere.
Names of folders, addresses of people and search results as numbers are in it. Left out are all that is said while signing in, every literal, answers to FETCH unless they consist of marks and numbers only, and what somebody searched for. Messages, scripts and calendar entries show as a length.
A file ends at 50 MiB, all of them 24 hours after the start, and they are deleted after 7 days. The start is written to the log and as `trace.started` to the audit log, and `status` says until when it runs.

A trace shows client commands without literals, tagged responses and untagged status lines; untagged FETCH data and literals are replaced by their length. Credentials are removed with the byte ranges of MailKit's authentication-secret detector.

### 6.7 SMTP adapter

**Today** the dialogue is cowlook's own (`SmtpSession`) and not MailKit's, so that the stored bytes leave unchanged, the moment
before the first byte is known exactly, and nobody gets the message unless every recipient was accepted. The rules below hold;
points 5 and 6 no longer depend on MailKit, and cowlook greets as `cowlook.invalid`.

Each submission uses its own connection.

1. Refuse before connecting if an address has a non-ASCII local part and the server lacks SMTPUTF8.
2. Connect with the TLS mode of 6.3, EHLO with the host name of cowlook's public address (not the container host name), authenticate as the mailbox with the credential for `Transport` (D-19). Without authentication the attempt ends here (07, 8.6).
3. Compare the size of the rendered message with the advertised limit; too large is `RejectedPermanently` at stage `Size`.
4. MAIL FROM with the From address of the request (D-19), always passed explicitly (otherwise MailKit derives it from the headers) and never empty, because Postfix skips the ownership check for the empty sender; RCPT TO for each distinct address of To, Cc and Bcc. The adapter sets the hidden-header list itself so that `Bcc` never reaches the wire.
5. A rejected sender is `RejectedPermanently` at stage `Sender` with the server text (mailcow answers 553 for an address the login does not own; G6 captures the texts). If any recipient is rejected, the transaction is reset before DATA and the rejected ones are reported one by one (07, 8.6); how MailKit behaves here under PIPELINING is unverified (G6).
6. The observer is called from MailKit's start hook. After it, a command exception means the server answered and refused; any other exception is `OutcomeUnknown`.
7. Final reply 2xx is `Accepted`, 4xx `RejectedTemporarily` (mailcow's rate limit), 5xx `RejectedPermanently`.

The sender probe uses the same connect and authenticate path: MAIL FROM, RCPT TO and RSET without DATA. It tests at most two candidates per connection, because Postfix counts rejections as errors.

## 7. Connection budget and activation (D-16)

| Item | Starting value | Note |
|---|---|---|
| Connections per active account | 1 watch, at most 2 work | Expected: 1 for an idle user, 2 while reading, 3 during first synchronisation |
| Global cap per mailcow back end | 400 (`Imap:MaxConnections`) | About 40 % of Dovecot's default of 1,024 IMAP processes, which all clients share. Raising it: Q14. |
| Dovecot processes per connection | 2 | The session and, because of TLS, a login process that lives as long (own limit: 10,000) |
| New connections per back end | 10 per second | Dampens the storm after a Dovecot restart |
| Linger | 10 minutes | |
| Status poll with NOTIFY; without; polling mode | 10 minutes; 120 s; 300 s | |
| SMTP submissions at once | 1 per account, 8 per back end | |
| Reconnect back-off | 1 s doubling to 5 minutes, 20 % jitter | |

**Today** `ConnectionBudget` keeps all connections of the engine below `Imap:MaxConnections`. A tenth of them is never used only to wait for news. Whoever needs a connection for work and finds none waits for 5 s, then the request fails as retryable. Meanwhile one is given up, in this order: one of an account that has nothing to do; those of an account whose owner is not here; the one that waits for news. An account without that one is looked at every two minutes and gets it back when there is room. `status` and the line in the log say how many are in use, and `status` has a notice for 15 minutes after somebody had to wait. Submission, filter scripts and the sender check do not count: they are short and have limits of their own. The steps "one work connection for each account" and "`LimitExceeded` lowers the cap" are not built; every account has only one work connection anyway.

Every account has exactly one actor, which begins to
work when it is asked for the first time. An account stays connected for 12 minutes after the last
request or sign of life of an event stream. Every 15 minutes the engine visits the mailboxes whose owner is not here but whose app
password is held, one after the other, for about a minute each (D-124).

Activation:

1. **Somebody is there** while the principal has an open event stream or made an API request in the last 120 s. Sign-in counts as a request, so data is ready when the client has started.
2. When nobody is there any more, also after sign-out, the account stays active for the linger. Then the actor closes its connections.
3. The app password does not depend on the actor: it is given up when the principal has no session left, the linger is over and no send is pending (03, 3.4; D-105).
4. Stopping: running jobs get 10 s, connections log out. The cache stays; document 06 defines retention (D-50).
5. Background synchronisation may continue after sign-out when the operator enables protected work while signed out. It uses the server-side credential policy recorded for the account (Q12, D-60).

At the global cap the supervisor degrades in this order: close idle work connections at once; stop lingering accounts, oldest first; allow one work connection per account; run newly activated accounts in polling mode (connect, synchronise changed folders, disconnect, every 300 s; `isPolling` in the account); let interactive requests wait 5 s for a slot, then fail as retryable. A `LimitExceeded` answer lowers the effective cap for ten minutes.

**G8 measures** in M0, with one mailbox of 50,000 messages: first synchronisation with a cold and a warm Dovecot cache, with and without previews; a QRESYNC open with an old checkpoint; a full comparison; windowed transfer of 50 MiB. Before R1.0, with up to 200 people at once (Q25): processes and memory per connection, memory per account in cowlook (estimate 0.3 to 0.5 MB), latency of NOTIFY, and the reconnect of all accounts after a Dovecot restart.

## 8. Synchronisation (D-17)

R1 has **one** path: incremental steps with QRESYNC, and a full comparison of the folder on any doubt.

### 8.1 Account actor

**Today** the actor reports `starting`, `live`, `backfilling`, `reconnecting` and `stopped`. While the server cannot be reached
the connection is `unavailable` at once, with `back-end-unreachable` or `back-end-fault`. After a failure it tries again after 1 s,
doubling to 5 minutes. After a refused login the broker is asked at once: if mailcow has taken the app password away, the access ends,
and otherwise the same password is tried again only after the broker has said that it is in order (`RefusedCredentials`, D-13).
`SendOnly` needs no state, because sending has its own connection. `Faulted` does not exist: a job that fails unexpectedly is logged
and the next one runs.

One actor exists per active account. Its states, and what the API reports (05, 5.2):

| State | Meaning | `sync.state` | `connection.state` |
|---|---|---|---|
| `Stopped` | No actor, no connection | `stopped` | last value |
| `SendOnly` | Nobody is there, but a waiting message is due (D-105): submission, and a work connection for forwarded parts and the Sent copy; no synchronisation | `stopped` | last value |
| `Starting` | Opens the watch connection, runs the incarnation check (8.14) | `starting` | last value |
| `Priming` | First synchronisation until folder list and first Inbox page are committed | `priming` | `active` |
| `Live` | The watch connection works; back-filling is a property of this state | `backfilling` while a folder has gaps, else `live` | `active` |
| `Lingering` | As `Live`, but nobody is there | as `Live` | `active` |
| `Reconnecting` | The server cannot be reached | `reconnecting` | `active` for 30 s, then `unavailable`, `back-end-unreachable` |
| `Unavailable` | The account cannot be opened: login refused although the grant is in order, wrong certificate, no QRESYNC. Time or the operator helps | `stopped` | `unavailable`, `back-end-fault` |
| `AttentionRequired` (R2, R3) | The credential of a *linked* account was rejected, or none is stored. Only the user helps. A primary account never gets here (03, 9) | `stopped` | `attentionRequired` with reason and action |
| `Faulted` | The actor failed repeatedly | `faulted` with `problem` | last value |

Every transition; what is not listed does not happen. "Somebody is there" is defined in section 7.

| From | Event | To | Action |
|---|---|---|---|
| `Stopped` | sign-in; request or stream of a session | `Starting` | |
| `Stopped` | a send is due, nobody is there | `SendOnly` | |
| `SendOnly` | no send is due any more; somebody comes | `Stopped`; `Starting` | a running send goes on |
| `Starting`, `Reconnecting` | connected, same incarnation | `Live`; `Priming` if the first Inbox page is not cached | folder list, then every folder whose change token moved, the Inbox first; `Priming`: 8.6 |
| `Starting`, `Reconnecting` | connected, UIDVALIDITY of the Inbox differs | `Priming` | purge the cache first (8.14) |
| `Priming` | folder list and first Inbox page committed | `Live` | |
| `Live` | nobody there for 120 s | `Lingering` | prefetch stops |
| `Lingering` | somebody comes; 10 minutes over | `Live`; `Stopped` | the session, if any, goes on |
| `Starting`, `Priming`, `Reconnecting`, `Unavailable`, `AttentionRequired`, `Faulted` | nobody there for the same 12 minutes | `Stopped` | gaps and checkpoints stay |
| `Starting`, `Priming`, `Live`, `Lingering` | watch connection cannot be opened, or is lost | `Reconnecting` | first attempt at once, then the back-off of section 7 until one succeeds |
| any with connections | login refused, and the broker finds the grant in order (03, 8.2) or cannot be asked; certificate wrong; no QRESYNC | `Unavailable` | |
| `Unavailable` | 1, 5, 15 minutes later, then every 15; "Synchronise now" (05, 5.2); sign-in | `Starting`, or `SendOnly` if nobody is there | after a refused login only when a new check finds the grant in order |
| any with connections (R2, R3) | credential of a linked account rejected or missing | `AttentionRequired` | **no automatic attempt**; the cache stays readable, writes answer `account-needs-auth` |
| `AttentionRequired` | the user enters the password or signs in again | `Starting` | the reason is stored, so an activation without that leads back here |
| any | five unexpected failures in ten minutes (12.3) | `Faulted` | |
| `Faulted` | "Synchronise now"; sign-in | `Starting` | |
| any with connections | the operator purged the cache, so a batch is refused (06, 5.2) | `Starting` | |
| any | grant ended (D-103, D-122) | `Stopped` | below |
| any | the process ends | `Stopped` | 12.3 |

If a send is due when an account would become `Stopped`, it becomes `SendOnly`, except when the grant ended. **Sending does not depend on synchronisation:** the outbox has its own connections and retry times (07, 8.2), so `Reconnecting` or `Faulted` does not hold a message back; only a refused login does.

**When the grant ends** (password changed at mailcow, app password deleted or switched off, mailbox inactive, or the operator's `session end`; 03, 4.5), all sessions of the mailbox end, and the actor

1. accepts no more work;
2. closes its IMAP connections at once, without waiting for running commands, because mailcow does not close them. Only a submission whose message data has begun may finish; breaking it would leave an unknown outcome;
3. **gives waiting messages back at once** (D-122): each send that has not begun its message data ends as `Failed`, its draft is unlocked with the reason (07, 8.2), and nothing leaves later by itself. The copy in the mailbox's Drafts folder follows when the account is `Live` again (10.4).

The cache stays, unserved, until the next sign-in or its purge. The end of a cowlook *session* (sign-out, time limit) is different: it leaves a waiting message its credential for up to 24 hours (D-105).

**Work.** The actor reads one prioritised mailbox. Work classes, highest first: `Interactive` (open message, first page of a folder), `UserOperation` (writes, steps of a due send), `LiveSync` (signalled folders, folder list, a comparison caused by doubt), `InteractiveFill` (ranges and previews the user scrolled to, search), `Backfill`, `Prefetch`, `Maintenance`.

Every item names the folders it touches: none, one, two (a move) or the folder list. It starts when the provider has a free call slot and these folders are free. This **folder lease** lasts until the result is committed, so no step can run between a move on the server and the re-keying of the moved rows. A **step** is one `SyncFolderAsync` call for at most 500 messages, committed in one transaction.

### 8.2 Folder list reconciliation

Runs at start, on a folder-list signal and at every status or catch-up poll.

**Today** point 4 compares UIDVALIDITY alone and only takes the clear case: one folder is gone, one is new, and nobody else has that
number. Folders below a renamed one move along. The open folder is closed before the states are asked for, because a server may answer
for it from an old view (RFC 3501, 6.3.10). A folder of somebody else is read from the moment somebody opens it, and from then on with
the others. Dovecot looks only once an hour on the same connection whether somebody new shares folders (seen on mailcow). So the work
connection is renewed before a listing when it is older than five minutes, and at once when somebody refreshes by hand. `MYRIGHTS` is asked
once for each shared folder and connection.

1. List both namespaces in full, with subscription, special-use attributes and status values, in one command (LIST-STATUS). Outside the personal namespace the user's rights are read as well.
2. From the status values (UIDVALIDITY, UIDNEXT, HIGHESTMODSEQ, messages, unseen) the provider builds an opaque **change token** per folder.
3. Match by path. A folder present on both sides gets new attributes and counters, and needs an incremental step when its token differs from the one recorded with its last completed step.
4. A vanished path and a new path with equal UIDVALIDITY and UIDNEXT are one renamed folder, which keeps its id and messages. (That Dovecot keeps UIDVALIDITY is unverified, G5.)
5. Any other vanished path removes the folder and its messages. Its durable id is kept for a while (D-61; 06, 4.4). Any other new path is a new folder without messages.
6. Non-selectable nodes are kept as containers. Roles are resolved (8.3). All changes commit in one transaction.

Above 2,000 folders per account the shared namespace is cut off and the account status says so. Messages of a shared folder are synchronised only if the user opened it within the last 30 days.

### 8.3 Special-folder roles

The Inbox is the server's INBOX. For Drafts, Sent, Trash, Junk and Archive the first rule that yields an existing folder of the personal namespace wins:

1. The literal path pinned by the profile (mailcow), or set in the configuration file (R2).
2. The role stored for the account, while that folder exists and still qualifies. A new folder with the same attribute does not take a role over.
3. The special-use attribute. Among several candidates: top level before nested, the canonical English name, subscribed before unsubscribed, then the smallest path in ordinal order.
4. The profile's well-known names, compared without case at top level and directly under the Inbox (R2).
5. Nothing found: Drafts, Sent, Trash and Archive are created with canonical names on first use. Junk is never created on a generic server; `reportJunk` is then off.

MailKit's special-folder helper is not used (D-15).

**Today** rule 3 comes first and the usual names follow (`UsualFolderNames`): what mail programs and providers call these folders in about 25 languages, compared without case, accents, spaces and hyphens, at the top level first and then
directly below the inbox. Words that could just as well be a folder of somebody's own, such as "Bin" or "Bulk", are not among them. Of several folders with a usual name the one with the name cowlook would create wins. Rules 1 and 2 are missing. A missing folder is created
when it is needed for the first time, Junk included, where the server wants folders to be: some servers (Courier, older Cyrus) keep every folder below the inbox and say so in `NAMESPACE`.

### 8.4 Checkpoint

**Today** the checkpoint consists of columns of `cache.folder`: `uid_validity`, `uid_next`, `highest_mod_seq`, `covered_from`, the
lowest UID that is known, and `synced_token`, the change token of the last complete step. There is one gap at most, below
`covered_from`.

The engine stores the provider's checkpoint per folder verbatim. The IMAP payload, version 1:

| Field | Meaning |
|---|---|
| `uidValidity`, `uidNext`, `highestModSeq`, `count` | Taken from the response to the open that started the step |
| `gaps` | UID ranges that exist on the server and are not cached: one below the head page after the first synchronisation, another after a large catch-up |
| `skipped` | At most 100 UIDs the server repeatedly failed to deliver |

A checkpoint advances only in the transaction that stores its batch. Applying a batch twice is harmless.

### 8.5 Metadata fetched per message

**Bodies and calendar parts are never fetched or parsed during synchronisation** (D-45, D-111).

| Datum | IMAP source | Use |
|---|---|---|
| Key; flags and keywords | UID; FLAGS | Location; 8.12 |
| Received time; size | INTERNALDATE; RFC822.SIZE | Sort key with the id as tie-breaker; fingerprint |
| Envelope; references | ENVELOPE; header field | Date, subject, addresses, Message-ID; threading |
| Delivery headers | Header fields named by the profile | Reply identity selection (D-21) |
| Importance | `Importance`, `X-Priority` | List icon and filter |
| Structure | BODYSTRUCTURE | 9.1: attachments, invitation marker |
| Preview | PREVIEW, newest messages only | 8.13 |

**Today** delivery headers and structure are not stored. An answer reads the delivery headers from the message itself; of the
structure only "has attachments" and the method of an invitation are kept.

The engine strips control and bidirectional control characters from text fields. A flags-only response never creates a row: an unknown UID in it joins the list of messages to fetch.

### 8.6 First synchronisation

**Today** the first look reads the newest 50 messages of every folder with their previews, the inbox first. Older ones follow in steps
of 500 whenever nothing else is to do, folder after folder, and at once when somebody scrolls to the end. The older ones wait while the
disk is short of space (06, 9.1). Points 5 and 6 are missing, and nothing was measured with 50,000 messages.

Targets for 50,000 messages, counted from the accepted sign-in; estimates until G8.

| By | The user has | Steps |
|---|---|---|
| 1 s | Folder tree with counts; the newest 50 Inbox rows with preview | 1 to 3 |
| 3 s | Visible messages open in under 300 ms; unread and flagged Inbox messages complete | 4 to 7 |
| 10 s | Several thousand Inbox rows; the newest rows of every folder | 8, 9 |
| 1 to 3 minutes | Every folder complete | 9 |

1. Open the watch connection (6.2) and run the incarnation check (8.14).
2. Reconcile the folder list, resolve roles, commit, publish.
3. Head page of the Inbox, before NOTIFY is registered: select the Inbox and keep UIDVALIDITY, UIDNEXT, HIGHESTMODSEQ and the count from the response as the frontier. Fetch the metadata of the 50 highest sequence numbers. Commit with a checkpoint at the frontier and one gap below the lowest fetched UID; publish.
4. Start watching (6.1). Open one work connection.
5. Prefetch the displayable part of the ten newest unread Inbox messages (9.4).
6. Search the Inbox gap for unseen and for flagged messages and fetch their metadata newest first, 200 per batch, at most 1,000 each.
7. Fill the next 500 Inbox messages.
8. Head pages of the other folders: Drafts, Sent, Archive, user folders in tree order, Junk, Trash.
9. Backfill, 500 per batch, newest first: the Inbox until its gap closes, then round-robin over the other folders; at most four accounts at a time. If a fetch returns fewer messages than asked (some servers cap a large FETCH and still answer OK), the provider checks which missing UIDs exist and retries those in a smaller batch; a UID that fails three times goes to `skipped`.

Backfill moves no state token. Opening a folder, scrolling past the covered range or a search hit in a gap raises that range to `InteractiveFill`, in batches of 200.

**Free disk space (D-116).** Below `Storage:MinFreeSpace` backfill, prefetch and the caching of bodies stop; bodies are passed through (9.2). Live changes, head pages and ranges the user asks for are still stored.

### 8.7 Incremental synchronisation

1. Open the folder afresh with QRESYNC, giving UIDVALIDITY and HIGHESTMODSEQ of the checkpoint and no list of known UIDs. The response is the frontier (`uidNextNow`, `modSeqNow`, `countNow`), taken before any other command so that later arrivals are not skipped. A different UIDVALIDITY: 8.8.
2. Removals are the vanished UIDs of the response that the cache holds; flag changes are its flag responses. Both are ignored inside a gap.
3. New messages are fetched with an explicit range from the cached UIDNEXT to `uidNextNow - 1`. The form with `*` is not used; it always returns the last message. If more than 500 are new, the provider fetches the newest 500 and turns the rest into a gap.
4. In a folder without gaps the cached messages plus `skipped` must now equal `countNow`.
5. The batch carries the frontier as checkpoint.

**Doubt leads to a full comparison (8.9) in the same step:** the QRESYNC open fails or leaves no folder selected; the folder has no HIGHESTMODSEQ, or a lower one than the checkpoint; the count of rule 4 differs; the last step of the folder ended with a protocol error.

**R2, servers without QRESYNC.** R1 refuses such a server. In R2 the steps stay, the sources differ, and the checkpoint gains the field `strategy`:

| | With CONDSTORE | With neither |
|---|---|---|
| Removals | None if `countNow` equals the old count plus new messages; otherwise search all UIDs and subtract | The same count test; on mismatch a full comparison |
| Flag changes | Fetch flags changed since the checkpoint's HIGHESTMODSEQ | Compare the newest 500 messages at every step, all every 30 minutes |

A folder falls back one column when its open fails twice or two full comparisons in a row find a deviation, and returns when the server's capabilities change.

### 8.8 UIDVALIDITY reset

The batch carries `Reset`: the folder's rows are discarded and it starts again with a head page. Messages get new ids; the folder keeps its id (D-61). Cached parts are taken over through the fingerprint (9.3), a draft's copy through its header (10.4).

### 8.9 Full comparison

**Today** it runs when the number of messages differs after a step, and not once a day.

It fetches UID and flags for all covered ranges of a folder and compares them with `ICachedFolderView`: rows the server no longer has are removed, differing flags corrected, missing UIDs fetched. Caused by doubt it runs at once. Otherwise it runs once per folder and day while the account is active, as `Maintenance`, one folder at a time; it is skipped when the folder has no gap, its change token equals the one of the last comparison, and cached and server counts agree. Corrections are counted as drift (12.4). If the counts still differ afterwards, the step has failed (12.1).

### 8.10 Moves made by other clients (D-24)

**R1:** a message that another program moved is a removal in one folder and an arrival in the other, with a new row and id. Its conversation is found again through the references (8.11), its cached parts through the fingerprint (9.3). Durable references, such as the source of a draft, also hold the Message-ID and find it that way. Moves made through cowlook keep the id (10.3).

The **fingerprint** is a 128-bit hash over the Message-ID (if absent: envelope date, first From address and subject), the INTERNALDATE in seconds and the size. A move on the server keeps all three.

**R2, recognition by fingerprint.** The steps caused by one group of signals form a **pass** (at most 8 folders), applied in one transaction. It first waits 300 ms for further signals, or without NOTIFY runs one status listing, to include the destination. An arrival whose fingerprint equals that of a removal in the pass re-keys the removed row in place, equal ones in ascending key order; what stays unmatched is deleted. With OBJECTID the object id replaces the fingerprint. The match rate on real mailboxes is unverified.

**R3, stable remote key** (trait `StableRemoteKeys`, D-93). Across the folders of a pass, upserts are applied before removals. An upsert whose key exists in another folder changes the folder of that row; a removal counts only if the row still belongs to the folder that reported it (13, 7.4).

### 8.11 Conversations across folders

Threads belong to the account, not to a folder. The applier maintains them inside the transaction of the batch.

1. For a new message hash its Message-ID (or a private identifier), In-Reply-To ids and References ids, and look them up in the account's map from identifier hash to thread.
2. Join the found thread whose base subject equals the message's. Several such threads are merged into the oldest; their messages and map entries are re-pointed. If there is none, create a thread. The base subject is the subject without reply and forward prefixes, list tags and outer white space, compared without case.
3. Add the message's identifiers that the map lacks, including references to messages not yet seen. Arrival order therefore does not matter; backfill, which runs newest first, depends on this.
4. A thread without messages is removed with its map entries. Counts per thread and folder are computed when a list is read (06, 8.3).
5. R2, R3: a server thread key (OBJECTID, Graph) replaces rules 1 to 3.

A merge changes the thread id of the moved messages, which clients see as a `message` change (05, 5.6).

**Today** a conversation has no row of its own. It is an id on the message, and `cache.thread_ref` maps a hash of Message-ID and base
subject to it.

### 8.12 Flags, keywords, pin

| cowlook | IMAP | Note |
|---|---|---|
| Read; flagged; draft | `\Seen`; `\Flagged`; `\Draft` | IMAP has no "complete" flag state |
| Replied; forwarded | `\Answered`; `$Forwarded` | Set on the original when a send completes (07, 8.8) |
| Marked deleted by another client | `\Deleted` | The row stays, marked; lists and counts omit it |
| Pin | Keyword `$Pinned` | cowlook's own name. Without the right `setKeywords` a folder has no pins |
| Other keywords | Stored with the message | Never removed by cowlook |

Keywords are compared without case. Folder counters are the server's (messages, unseen) minus cached rows marked deleted; they follow status signals at once and confirmed writes by delta.

**After R1, categories (D-66, D-114):** one keyword each, fixed at creation: `$label1` to `$label5` first, the convention SOGo and Thunderbird share, then an ASCII slug of the first name; at most 15 because of the limit in 5.2. **R2:** where a folder accepts no new keywords, pin and category are kept in cowlook, keyed by fingerprint (D-75).

### 8.13 Preview text

To produce a preview the server may have to open the body, which for whole mailboxes could overload its disk on the first day. Therefore (D-116):

1. PREVIEW is fetched with the metadata only for the head page of a folder, the next 150 Inbox messages and mail that arrives later.
2. When a window contains rows without a preview, the list shows them at once, the engine fetches their previews as `InteractiveFill`, at most 100 per command, and announces a change of the folder.
3. Opening a message writes its preview if it is missing.

**Today** rule 1 is 50 messages for every folder and all later mail, and rule 3 is missing.

The stored preview is plain text with collapsed white space, at most 255 characters. **R2, servers without PREVIEW:** MailKit would download part of every body, so rule 1 is off and rule 2 fetches the first 2 KiB of the text part.

### 8.14 Incarnation check (D-17, D-50, D-67)

It keeps the owner of a re-used address from finding the previous owner's mail and settings. The markers are durable (06, 4.1).

| Evidence | Source | When it is compared |
|---|---|---|
| Creation time of the mailbox (mailcow) | The broker (03, 4.3 and 4.5) | At sign-in, before a session exists, and hourly |
| UIDVALIDITY of the Inbox (every IMAP server) | `GetIncarnationMarkerAsync` | In `Starting` and `Reconnecting`. API requests wait for the result, bounded by the connect timeout. If the server cannot be reached, the cache is served, because on mailcow the creation time was already compared |

No stored marker: store it. Equal: continue. Different:

| What differs | Cache | Drafts, settings, waiting sends |
|---|---|---|
| The creation time: the mailbox was recreated | Purged | Deleted with the old principal; the sign-in continues with a new, empty one (06, 9.3 and 9.4) |
| Only UIDVALIDITY, while the creation time is known and equal: the server rebuilt its index | Purged | Kept |
| UIDVALIDITY, and nothing better is known (R2) | Purged | Sends cancelled; the rest withheld, and deleted after 30 days unless the operator restores it (Q36) |

A purge raises the cache generation, so every token of the account differs and clients ask everything again (06, 5.4).

**Today** the creation time is compared at sign-in and hourly. UIDVALIDITY is compared for each folder when it is read (8.8), not as
a mark of the account.

## 9. Bodies and attachments

### 9.1 Structure

The adapter converts BODYSTRUCTURE into a flat, neutral `MessageStructure`: per part the specifier, media type, charset, transfer encoding, encoded size, content id, disposition, decoded file name and the parameters `method`, `format` and `delsp`. Conversion stops at the depth and part limits of document 10 (32 levels, 1,000 parts) and marks the structure as truncated.

Derived at synchronisation time and stored: the displayable parts (HTML and plain alternative); the attachment list (attachment disposition, a file name, an embedded message, or a non-text part outside a related group). Parts in a related group with a content id count as inline until the HTML was parsed on open.

**Invitation marker (D-111).** A `text/calendar` part with a `method` parameter sets "has invitation" and the message kind: `REQUEST` invitation, `REPLY` response, `CANCEL` cancellation, anything else other. Nothing of the part is fetched. Until R1.2 such a message is an ordinary one with an attachment.

**Structure known only after opening (D-93; R3).** The store accepts a message without a structure; IMAP always supplies one. Consumers treat the absent attachment list as "not known yet", not as "none". The first opening calls `OpenAsync`, which returns structure and header fields and writes the decoded body into the blob cache as ordinary parts; the transaction that stores the structure corrects the derived fields and changes the message.

### 9.2 Fetch on demand

**Today** the whole message is fetched once, when somebody opens it, and kept as one file below `{root}/cache/messages` (06, 7).
Text, pictures and attachments come from that file. There is no transfer in windows. While the disk is short of space the file is gone as
soon as it is closed.

1. A request names message and part. The engine looks in the blob cache (06, 7.2); on a miss the actor calls `FetchPartAsync`. Concurrent requests for one part share one transfer.
2. The adapter fetches with PEEK; the read flag never changes implicitly. A part up to one window is one command. A larger part is fetched in windows of 4 MiB with partial fetches, and `Abandon` is honoured between windows, so a download the browser gave up stops without losing the connection.
3. Each window passes a streaming decoder (base64, quoted-printable) that keeps its state across window borders, into the sink: a staging file of the blob cache, or the HTTP response for parts above 25 MiB and while disk space is short (8.6). Memory per transfer is one window plus library buffers.
4. A complete staging file is committed to the blob cache; an incomplete one is deleted. Raw messages use the same transfer.

If G8 shows that partial fetches are slow on Dovecot (each window may re-read a compressed, encrypted message from its start), large parts use one command whose literal goes into a file-backed stream.

Decoding and sanitising happen in `Cowlook.Rendering` when a message is opened. At the first opening the provider also delivers the `Received` and `Authentication-Results` fields in their original order (`FetchHeadersAsync`) for the warning of 10, 4.5; the outcome is stored with the message. The calendar part of an invitation is fetched the same way when its card is requested, at most 256 KiB (R1.2; 09, 10.2).

### 9.3 Cache keys

A cached part belongs to an account and a message row, so re-keying keeps it. The cache also records fingerprint and structure hash; a row created anew after a reset or a move by another client takes over the parts when both match. Parts are never shared between accounts.

### 9.4 Bounded resources

At most two transfers per account and 32 in the process, each holding one window. Prefetch covers the displayable part of the ten newest unread Inbox messages if it is at most 256 KiB, runs only while somebody is there and yields to every other class except `Maintenance`.

## 10. Write path

### 10.1 Two kinds of writes (D-107, D-108)

| Kind | Writes | Execution |
|---|---|---|
| Inside the request | Flags, pin, move, copy, delete, archive, junk, on one message or many; empty folder, mark all as read; folder create, rename, move, delete; the copy of a draft | At once; the request waits for the confirmed result. Nothing is stored about the request |
| Outbox | Sending | `core.send_operation`, stage by stage (07, 8) |

Only sends have an operation id and a stored outcome. Every other write except a copy is safe to repeat (10.3), and after a crash the next synchronisation restores the truth.

### 10.2 A write inside the request

1. Authorise every id against the session (D-49); resolve messages to folder and key.
2. **Source folder (D-121).** Delete, move, archive, junk and not junk name the folder they apply to (`sourceFolderId`; 05, 5.5). A message that is no longer there counts as done, and nothing happens to it. Otherwise a repeated delete would find the message in Trash and remove it for good. The check is made under the folder lease, because the first copy of the request may still be running. Deleting a folder names its parent folder for the same reason.
3. The actor runs the write as `UserOperation` once the touched folders are free (8.1). The provider returns per-item results.
4. One transaction: rows updated from the confirmed result (flags; folder and key for moves), counters by delta, change counter.
5. Answer with per-item results; the event stream names the changed folders.

**Today** a batch works in chunks of 200 for every folder and answers when all is done: no limit of 20 seconds, no
`isComplete`, no answer 504. A browser that goes away gets no answer; the running chunk ends and is stored.

The cache never holds a guessed state. If the back end is unreachable or refuses, the request fails and the browser reverts its optimistic change. If it does not confirm the write or chunk **within 15 s**, the answer is 504 `not-confirmed` (05, 3.9); the command goes on, and its result is applied and announced when it arrives. Undo of a move is a second write by the client.

**Many messages** are processed in chunks of 200, 20 for moves into or out of `Junk` on mailcow. Each chunk is a write with its own transaction; the folder lease is released in between, so due sends and `Interactive` work go first. After about 20 s the running chunk is finished and the answer is `isComplete: false` with `remaining`; the client sends the request again. When the browser goes away, the running chunk is the last.

"Empty folder" and "mark all as read" list the UIDs on the server, so messages that are not cached yet are included. Other whole-folder selections work on the cached messages.

Signals for a folder within one second after cowlook's own write there lead to one step, which finds nothing to change and moves no state token.

### 10.3 How each write is executed and repeated

| Write | Execution | Repeated, or cut off |
|---|---|---|
| Flags and keywords | Additive or subtractive silent STORE by UID | Repeat as is |
| Move, archive, junk | UID MOVE. MailKit splits a large move into batches; the map from old to new UIDs is taken **per batch** from the completion callback of the move request, not from the return value, which is lost when a later batch fails (D-24). Rows are re-keyed in place and keep their id | UIDs the source folder no longer has count as done; both folders get a step |
| The same without new UIDs in the answer (possible across namespaces, G5) | Search the destination by Message-ID above its former UIDNEXT. Not found: delete the row; the next step brings the message with a new id | As for move |
| Copy | UID COPY; rows with new ids from the map and one metadata fetch | Not repeated automatically (05, 3.9) |
| Delete | Move to the account's Trash. In Trash and Junk, or if permanent: mark deleted and expunge exactly those UIDs | "Not found" is success |
| Append (draft, Sent copy) | Note the folder's UIDNEXT, append, take UID and UIDVALIDITY from the answer, fetch the metadata, upsert | First search for the marker: header `X-Cowlook-Draft` for drafts, Message-ID for Sent copies. Found means done |
| Folder create, rename, delete | Command; apply the result | "Already exists" and "not found" are success |

**R2, servers without MOVE:** with UIDPLUS copy, mark deleted, expunge those UIDs; without it no expunge, because a plain expunge would remove messages other clients marked.

### 10.4 Drafts and Sent copies

When a draft is copied: `../specs/ui-03-compose-and-identities.md`, 11.3. Stages of a send: 07, 8.

**Today** the copy of a new revision is a new row with a new id, and the search after a crash is missing: a copy whose place was lost
shows up as a second draft. The header `X-Cowlook-Draft` lets cowlook recognise its own drafts when they are opened from the list. The
message is built before the work of the account begins, because parts of a forwarded message may have to be fetched by the same actor.
The copy names the hidden recipients. `SetCopyAsync` changes only the place of the copy, never the draft; the older copy goes afterwards,
or the new one if the draft was sent or thrown away meanwhile. So there is one copy at any time.

**The link.** `core.draft` holds folder, UID and UIDVALIDITY of the copy, taken from the answer to the append (06, 4.8). The message row with this folder and UID is the `messageId` of the draft's `mailboxCopy` (05, 5.8): opening that row opens the draft, and discarding or sending removes exactly this message. The copy also carries the header `X-Cowlook-Draft` with draft id and revision, needed only for recovery.

**Writing a new revision**, under the lease of the Drafts folder:

1. Append it with `\Draft` and `\Seen`, streamed with bounded memory.
2. One transaction: folder, UID, UIDVALIDITY and revision in the draft; the message row of the old copy is re-keyed to the new UID and gets the new metadata, so its id stays over all revisions.
3. Expunge the old UID.

| Situation | What happens |
|---|---|
| Crash or lost answer in between; UIDVALIDITY of the folder differs | Once after each start and after a reset of the folder, the actor searches Drafts for the header, links the highest revision of each open draft and expunges the older ones |
| Another program removed the copy | The link is cleared (`none`). The draft stays in cowlook's store, because nobody knows whether it was sent, edited or deleted there (*Proposed*) |
| The account is not active, for example when a send failed at its deadline or its grant ended (07, 8.4) | The copy is written when the account is `Live` again |

A Sent copy is appended with `\Seen`. If the returned UIDVALIDITY differs from the checkpoint, which can happen in `SendOnly`, no row is written; the next step brings it.

### 10.5 The outbox and the actor

The outbox is specified in 07, section 8. The actor guarantees: a stage is persisted before it starts; a due send runs before the next chunk of a large write; one send at a time per account; a submission with unknown outcome is never repeated by itself (D-18).

**Full design (after R1, if needed):** a durable queue per account for writes on many messages and "run rule now", with progress and cancel (06, 4.8). Due sends go first, then bulk writes, then rule runs; a rule run never deletes permanently (D-82).

### 10.6 After a crash

A write inside a request is not resumed: the next step of its folders shows what the server did, a move that was executed but not stored appears like a move by another program (8.10), and the client repeats its request. An uncommitted batch is repeated from the stored checkpoint. A send in flight follows 07, 8.2. Staging files are deleted.

### 10.7 Snoozed messages (WP-220, not in the original plan)

IMAP knows no "later". A snoozed message is moved to the folder `Snoozed` at the top level (role `snoozed`), and `core.snooze` keeps its
Message-ID, the folder it came from and the time (06). The note is written before the move: a note without a message does no harm.

1. `SnoozeWorker` looks every 20 seconds for what is due. If the mailbox cannot be reached it tries again after ten minutes.
2. The message is appended to its old folder, or to the inbox if that is gone, with the present time as its arrival, unread and with its
   other marks, then the one in `Snoozed` is deleted. So it stands at the top in every program.
3. Whoever has taken the message out of `Snoozed` does not want it back: the note is dropped. As long as the folders of the mailbox have not
   been read, for example after a purge or a restore, the note waits.
4. If a message with that Message-ID lies in the target already, the snoozed one is moved there and nothing is deleted. At worst there are two.
5. Snoozing again replaces the time. A message without a Message-ID cannot be snoozed, and nothing for longer than a year.

## 11. Search delegation (D-23)

**Today** a search first answers from the store (06, 8). The client then asks once more with `isInBody`, and the mail server searches
the same folders one after the other, at most 1,000 hits for each and 8 seconds in all, on the connection that does all work. The
answer says whether that succeeded. A hit in a part of the folder that is not cached yet is left out. There is no search resource and
no state for each account.

Stage one, full-text search over cached metadata, is defined in 06, section 8. Stage two:

1. The search service evaluates predicates on cached fields (addresses, subject, dates, flags, size, attachments) in PostgreSQL. Free-text terms also go to the account's provider unless its flag `bodySearch` is `none`.
2. The IMAP provider searches folder by folder on a work connection: the current folder, then Inbox, Sent, Archive and the rest. Junk and Trash only when the user searches inside them. Each term becomes a TEXT key; a date range of the query is added.
3. The provider yields keys per folder, the 500 highest UIDs of a result. The engine maps keys to cached messages; a hit inside a gap is fetched as `InteractiveFill` and then included.
4. The search service intersects these hits with the cached predicates and merges them with those of stage one, newest first, at most 1,000 in total.
5. Per account the search reports `pending`, `done`, `failed` or `unsupported` (05, 5.10). With an index, an account that has finished no folder within 20 s is reported as failed; without one it stays pending until the folder deadline of 6.5. Hits already found are kept.
6. One delegated search runs per account. A new search abandons the previous one between folders. A folder search past its deadline costs the work connection (6.1).

**The full-text index is optional in mailcow**, and IMAP does not reveal whether it exists. With an index, the first search in a folder may have to build it (5.2). Without one the server scans the bodies: results are correct but slow. R1 has no setting for this: when a second search in the same folder again takes longer than 20 s, the provider reports `unindexed` until the process restarts, and the default scope of body search becomes the current folder (*Proposed*). The index matches words and prefixes, not substrings; the user guide says so.

## 12. Errors, recovery, supervision, observability

### 12.1 Taxonomy

| Signal (MailKit 5.x) | Kind |
|---|---|
| Authentication or SASL exception | `AuthenticationFailed`; `AuthenticationUnavailable` if the server marks it temporary |
| Socket error at connect, name resolution failure | `Unreachable` |
| TLS handshake exception | `TlsFailure` |
| Protocol or I/O exception, disconnect, deadline exceeded | `ConnectionLost`, `Timeout` |
| Command exception flagged transient, or typed (quota, limit, permission, not found, already exists, not supported) | The kind of the same name |
| Other rejections; invalid or oversized responses | `Rejected`; `ProtocolViolation` |
| SMTP command exception | Mapped by reply class and stage into `SubmitResult`, not thrown |
| Anything else | `Bug` |

What a send does with an error is in 07, 8.2 and 10. The problem codes shown to clients are those of 05, 3.10.

| Kind | Synchronisation | Read or write inside a request |
|---|---|---|
| `ConnectionLost`, `Timeout`, `Unreachable` | `Reconnecting`, repeat the step | One retry after reconnect (not for copies; appends search first, 10.3), then fail as retryable |
| `Transient`, `Throttled`, `AuthenticationUnavailable` | Repeat after the given delay or back-off | Fail as retryable with the delay |
| `AuthenticationFailed` | Check by the broker, then `Unavailable` or `Stopped` (8.1) | Fail: `account-unavailable` |
| `TlsFailure` | `Unavailable` | Fail: `account-unavailable` |
| `LimitExceeded` | Lower the effective budget (section 7) | Wait 5 s for a slot, then fail as retryable |
| `QuotaExceeded`, `PermissionDenied`, `NotFound`, `AlreadyExists` | Log | Per-item result (10.3) or failure, not retryable |
| `Rejected`, `NotSupported`, `ProtocolViolation`, `Bug` | Full comparison, then quarantine of the folder after three consecutive failures | Fail, not retryable |

A quarantined folder is not synchronised automatically for one hour, doubling to 24 hours. Its state is part of the folder (05, 5.4); other folders continue.

**Today** there is no quarantine, but nothing holds up the rest either. A folder that cannot be opened is tried again with the next round of a
minute. A message the mail server itself cannot read (Dovecot ends the connection then) is found by `TroubleFinder`: a step that fails is
repeated with an eighth of the messages until one is left, and after three more failures that one is passed over. More than 100 in one
folder are taken as trouble with the folder. The list does not show such a message, and nobody is told. What was passed over is forgotten when the
actor ends.

### 12.2 Reconnect

A lost work connection is reopened only when a job needs it; a lost watch connection as in 8.1. When all connections to a back end fail, the supervisor marks it unreachable and tests it with one probe connection and back-off. On success, accounts reconnect through the connection-rate limit in order of last user activity.

### 12.3 Supervision (D-38)

- `AccountSupervisor` is a hosted service whose loop catches every exception. After one, an actor restarts after 1 s, doubling to 5 minutes; five in ten minutes lead to `Faulted`.
- Shutdown: refuse new writes as unavailable, let running jobs finish within the host's shutdown limit, log out. All state is in the database; a hard stop is safe.
- After a restart only accounts with due sends start by themselves (`SendOnly`), the others when a browser returns.

### 12.4 Observability

**Today** there are log lines and no metrics.

Names and labels are in 12, 7.5. The engine measures: actors by state; connections by role; quarantined folders; steps by mode and result; full comparisons by reason, and their corrections; UIDVALIDITY resets; purges; reconnects by cause; errors by kind; time to the first Inbox page; duration of steps and writes; wait for a connection slot.

Logs carry back-end id, account id and connection id, never subjects, addresses of correspondents, bodies or credentials (D-53).

## 13. Microsoft Graph provider: differences (R3)

Defined in `13-microsoft-graph-provider.md` (D-29). Interfaces, actor, applier, outbox and supervision are unchanged. Three points of the R1 interfaces exist for Graph alone (D-93): the structured outgoing message (3.3), moves by stable remote key (8.10) and the late structure (9.1). A lost authorisation leads to `AttentionRequired`; a shared mailbox is an account of its own (D-94).

## 14. Tests (D-42)

| Layer | Subject | Means |
|---|---|---|
| Unit | Every row of 8.1, applier, threading, leases, priorities, back-off, budget ladder | Scriptable fake provider and fake clock |
| Adapter | Steps and full comparison, both watch modes, writes, transfers, roles, shared namespace | A Dovecot 2.3.21 container configured from scratch (D-52): several passwords per user, one revocable during a test; shared namespace with ACL; duplicate special-use attributes; a recording script in place of the junk-learning pipes; a variant without NOTIFY |
| Faults | Capped fetch, missing copy-UID response, lost selection after a QRESYNC open, falling HIGHESTMODSEQ; cut, delayed and silent connections; kills at commit boundaries | A scripted IMAP server; a TCP proxy before Dovecot |
| mailcow rig; load | Capabilities, NOTIFY, junk learning, app password after deletion, submission replies; section 7 | G1, G3, G5, G6; G8 |

The central test is **convergence**: while cowlook synchronises, a second client applies a seeded random sequence of appends, flag changes, moves, copies, expunges and folder renames. Afterwards the cache equals a fresh full listing. It runs per watch mode, and again with the engine killed at random commit boundaries.

## 15. Acceptance criteria

R1.0 unless marked.

1. No MailKit or MimeKit type appears in a public signature of `Cowlook.Core`.
2. Under parallel load no two commands overlap on one IMAP connection. Abandoning a read never disconnects.
3. A peer that falls silent during IDLE is detected within six minutes.
4. Roles resolve to the literal names of 5.2 while other folders carry the same attributes; a folder created later takes no role over.
5. Junk, not junk and delete from Junk cause exactly the learning reactions of 5.2.
6. The targets of 8.6 are met with cowlook on the mailcow host or in its local network.
7. The convergence test passes in both watch modes and with process kills. Each doubt of 8.7 leads to a full comparison that repairs the folder.
8. A change by another client in the personal namespace reaches the cache within 2 s with NOTIFY, and within the poll interval plus 5 s without.
9. A move through cowlook keeps the message's public id; a copy gets a new one. A move by another client leaves exactly one message, in the right folder and the same conversation (R2: with its id).
10. A message, its reply and the sent answer in three folders form one thread in either synchronisation order; related references with different base subjects form two.
11. Keywords set by another client survive every flag write of cowlook.
12. Synchronisation fetches no body content and no calendar parts, backfill no previews; opening a message never sets the read flag implicitly.
13. Every write of 10.3 except copy, executed twice, changes the server once. **A delete repeated after a lost answer leaves the message in Trash.** Cut at any point, the cache equals the server after the next step.
14. "Empty folder" on 20,000 messages finishes over several requests; a send that falls due meanwhile is submitted before the next chunk.
15. A submission cut after the message data started ends as `OutcomeUnknown` and is not sent again without a user decision.
16. After a mailbox is recreated under the same address, no request returns data or settings of the previous one. A changed UIDVALIDITY with an unchanged creation time costs only the cache.
17. At the global cap existing accounts keep working, further ones run in polling mode, and the cap is never exceeded.
18. A failing folder or account stops no other one, nor the host.
19. A trace contains no credential and no message content. A 100 MiB attachment downloads with less than 16 MiB of additional process memory.
20. A delegated search includes hits from ranges not cached before.
21. A move of which a later batch fails re-keys the rows of the finished batches; the others stay in the source folder.
22. A rejected app password is presented once. When the grant ends, the account has no open IMAP connection five seconds later, waiting messages are drafts again, and nothing is created or sent again without a sign-in.
23. A message sent just before the last sign-out leaves without a watch connection; a due send also leaves in `Faulted`.
24. No connection to a mail server is ever used without TLS and a verified name.
25. Below the minimum of free disk space new mail still appears and can be read.
26. After ten revisions of a draft, with a kill during one of them, Drafts holds one copy, and opening it opens the draft.
27. A fake transport that never asks for MIME can send every kind of message.
28. (R3) With stable remote keys a move keeps the id in whichever order the folders report it; a message stored without structure has its attachment list after the first opening.

## 16. Needs from the API

Served by document 05: account and folder status with manual synchronisation (5.2, 5.4); windows whose request raises missing ranges and previews (3.7); writes with source folder, chunked answers and `not-confirmed` (3.9, 5.5); content streams, where a client disconnect is `Abandon` (5.7); search sessions (5.10).

## 17. Needs from storage

Served by document 06, section 4: per account the markers of 8.14, cache generation, capabilities and states; per folder the fields of 8.2 to 8.4 and the time of the last full comparison; per message the fields of 8.5 with fingerprint and thread, an ordered read of key, flags and keywords by key range, and lookup by Message-ID; the map from identifier hash to thread; one transaction per batch; the draft's link to its copy (10.4); blob cache with staging and re-linking; purge in batches.

## 18. Configuration needs

Keys of R1 (00-core, 7.1; 12): `Imap:Host`, `Imap:Port`, `Imap:MaxConnections`, `Smtp:Host`, `Smtp:Port`, `Tls:TrustAnchorFile`, `Storage:MinFreeSpace`, `Storage:Blobs:QuotaTotal`, `Diagnostics:ProtocolTrace:Accounts`. All other numbers of this document are constants of the build.

R2 needs, per back end: transport security and server name, folder paths by role, listing of the shared namespace, full-text index yes or no, delivery headers, "the server files Sent copies itself", forwarding of the client address.

## 19. Open issues

| # | Issue | Settled by |
|---|---|---|
| 1 | NOTIFY for the shared namespace, UIDVALIDITY across a rename, new UIDs in the answer to a move across namespaces, the exact capability list. Each has a fallback (6.1, 8.2, 10.3) | G5 |
| 2 | Every number of sections 7 and 8.6, the cost of previews and how many to fetch at once (8.13), duration of a full comparison, windowed transfer of large attachments | G8 |
| 3 | How much a second work connection would help while a long search or a large message holds up the only one (6.1) | G8 |

Owner questions that touch this document (`../plan/06-open-questions.md`): Q12, Q14, Q25.
