# 07 - Identities and sending

> cowlook | architecture | 2026-12-28 | status: draft v2, R1 as in section K of the decision log; built in a simpler form

### State of the implementation, 2026-12-28 (WP-115 to WP-117, WP-210, WP-211)

Somebody types an address, mailcow is asked, and the message leaves through an outbox that survives restarts. A line that begins with
**Today** says how the build differs from the section around it.

| Part | Today |
|---|---|
| Code | `Cowlook.Server/Services/Compose`: `SenderService`, `DraftService`, `ReplyPlan`, `MessageBuilder`, `OutboxService`, `OutboxWorker`, `SendJob`, `DraftCopier`. `SmtpTransport` and `SmtpSession` in `Cowlook.Providers.Imap` |
| Built early | sending later (8.4) |
| Not built | probe budgets, a limit of recipients for each hour |

## 1. Purpose, scope and releases

This document specifies how cowlook knows which addresses an account may send from, how identities including wildcard ones work, and how a message gets from "Send" to the recipients and into the Sent folder. It applies D-18, D-19, D-21, D-105, D-106, D-108 and D-119.

**The experience to reach.** SOGo's compose window offers a fixed list of senders and disables Send for anything else. mailcow's domain-wide, any-address and catch-all permissions never reach that list, so a user must first create one identity per exact address in SOGo's preferences (read from SOGo's source, verified). In cowlook the user types the address into the From field and sends. Nothing has to be prepared, cowlook never refuses an address because it is missing from a list, and the mail server decides.

**Attachment.** Side-by-side: every submission and every probe goes over TLS to mailcow's published port 465, authenticated with the account's temporary app password (D-10, D-19). Postfix checks the sender permissions of the mailbox for such a login as for any mail program. What differs in the in-stack variant, which is built on demand only (D-118), is in section 13.

What belongs to R1 is decided by `../plan/00-r1-core.md`. Owned elsewhere: endpoints (05), tables (06), configuration keys (12), credential providers and the broker (03), IMAP connections, the transport interface and drafts in the mailbox (04), calendar scheduling (09), the sanitiser (10), the From field and the settings pages (`../specs/ui-03-compose-and-identities.md`, `../specs/ui-04-settings-rules-and-view.md`).

| Feature | Delivery |
|---|---|
| Sender check of a typed From address, submission, Sent copy, outbox with unknown outcome, credential kept for a pending send | R1.0, already in M1 (D-101; WP-115 to WP-117) |
| Listing of sender permissions through the broker, identities, wildcard identities, remembered addresses, signatures, reply address, undo-send, audit log | R1.0 (M2; WP-210, WP-211) |
| Organiser addresses (section 14) | R1.2 |
| Send-later | after R1; built already (8.4) |
| Listing through mailcow's database; self-tests of the list | after R1 |
| Impersonated submission; import of identities from SOGo (section 13) | in-stack, on demand |
| Permission patterns from the configuration file for `imap` back ends | R2 |
| Grants and submission through Microsoft Graph, rewrite detection through Sent Items | R3 |

Statements about mailcow, Postfix, Rspamd, SOGo, MailKit and Exchange come from reading source code and documentation and were cross-checked. G3 and G6 have executed the ones about app passwords and senders (`../plan/03-spikes.md`). Where the design depends on such behaviour the text names the gating spike (G3, G6, G9) or says "unverified". Numbers without a key are constants of the build (D-115).

## 2. Requirements covered

| Requirement | Where |
|---|---|
| REQ-ID-01 several identities | 3.4, 6, 7 |
| REQ-ID-02 wildcard identities ("send as any") | 3.3, 4, 5, 6.2 to 6.5 |
| REQ-IMP-01 sending | 8, 9, 10 |
| REQ-IMP-06 identities and signatures stored on the server | 3.4, 3.5, 6.7 |
| REQ-IMP-09 invitations: who may be organiser | 14 |
| REQ-IMP-11 SOGo parity | 1, 6.2, 13 |
| REQ-IMP-13 audit trail | 12 |
| REQ-ARCH-02 the browser never supplies sender headers or speaks SMTP | 8.1, 9.1 |
| REQ-ARCH-03 one model for all back-end types | 3.6, 4.1, 8.12 |
| REQ-AUTH-01 pass-through: no permission system of cowlook's own | 3.1, 5.7, 8.6 |
| REQ-AUTH-02, REQ-AUTH-03 policy in configuration files | 4.5, 12.2, 20 |
| REQ-CONN-01, REQ-CONN-02, REQ-CONN-03 | 3.1, 4.5, 4.6, 8.12 |
| REQ-DEP-01 mailcow baseline | 4.2 to 4.4, 5, 8.6, 15 |

## 3. Model

### 3.1 Two layers (D-21)

1. A **sender grant** is a permission to send as one address, as every address of a domain, or as any address. Grants are derived from the back end; cowlook and its users never create, widen or edit them. For `imap` back ends the configuration file is the grantor (R2); on `graph` it can declare further addresses, about which Exchange decides (R3).
2. An **identity** is a user-owned sender profile, valid only inside a grant. A **wildcard identity** stores a pattern; the concrete address is chosen when composing.

An identity belongs to one account and thereby fixes the transport; a From address never crosses accounts. The list of grants serves to show choices early and can be incomplete. The authenticated submission is the authority (D-19).

### 3.2 Addresses, patterns, matching

| Term | Definition |
|---|---|
| address | One addr-spec `local@domain` with a dot-atom local part. Quoted local parts, comments, groups and routes are rejected. |
| pattern | An address, a domain wildcard `*@domain`, or the any-address wildcard `*`. No partial local-part and no sub-domain wildcards. |
| canonical form | Domain as A-labels in lower case, local part as typed. Stored and shown in this form. |
| match key | Canonical form with the local part in lower case. Every comparison uses match keys. (An `imap` back end can declare its local parts case-sensitive, R2.) |

Limits: local part at most 64 octets, address at most 254. Non-ASCII local parts require SMTPUTF8 on the back end; mailcow does not offer it. The empty sender is never used: Postfix skips the ownership check for it. Control characters, including carriage return and line feed, are rejected in addresses and display names; bidirectional control characters are removed from display names.

An address `l@d` is covered by an Exact grant with the same match key, by the Domain grant `*@d` and by an Any grant; `*@d` by the Domain grant `*@d` and by an Any grant; `*` only by an Any grant. A Domain grant does not cover sub-domains.

**Plus-addresses (D-83).** A plus-tag is not interpreted when matching grants. On mailcow the first lookup that finds an owner wins. As soon as *any* mailbox of the server holds `*`, or a domain or catch-all right for that domain, the lookup for `user+tag@domain` returns only that mailbox, and `user` itself is refused (read from source, G6). cowlook therefore uses a plus-tagged sender only after the probe accepted it and never selects one automatically.

### 3.3 Sender grant

```csharp
public enum SenderGrantKind { Exact, Domain, Any }

public enum SenderGrantSource
{
    OwnAddress, Alias, SharedAlias, AliasDomain, CatchAll,   // mailcow address tables
    Acl, AclExternal, Group,                                  // mailcow sender ACL; AclExternal only through the database
    Configuration,                                            // declared: imap (R2), graph (R3)
    GraphPrimary, GraphAlias, GraphSharedMailbox,             // graph back ends (R3)
    Probe                                                     // confirmed by the server, not listed
}

public sealed record SenderGrant(
    Guid AccountId, SenderGrantKind Kind, string Pattern, SenderGrantSource Source,
    bool ListedByDefault, bool? Hosted, string? DisplayNameHint, DateTimeOffset DiscoveredAt);
```

| Field | Meaning |
|---|---|
| `Pattern` | Canonical pattern (`anna@example.com`, `*@example.com`, `*`). With `AccountId` it identifies the grant. |
| `Source` | Why the back end allows it. Several sources for one pattern collapse to the first in the order OwnAddress, Alias, SharedAlias, AliasDomain, Group, Acl, AclExternal, Configuration, Graph sources, CatchAll, Probe. |
| `ListedByDefault` | Exact grants only: whether the system identity made from it starts visible in the From list. False for mailcow aliases whose "visible in SOGo" flag is off; they can still be typed. |
| `Hosted` | True: the back end serves the domain and is expected to sign for it. False: it does not. Null: unknown. Drives a warning only. |
| `DisplayNameHint` | Name proposed for the system identity (mailcow: the mailbox name). |

Grants are rebuildable. In R1 they may live in memory; losing them costs one read.

### 3.4 Identity

```csharp
public enum IdentityOrigin { System, User, Imported }
public enum GrantCoverage { Covered, NotCovered, Pending }
public enum SenderCapability { Unknown, Confirmed, Rewritten, Denied }
public enum CapabilityEvidence { None, Discovery, Probe, Send, SentCopy }

public sealed record Identity(
    Guid Id, Guid AccountId, string Pattern, string DisplayName, IReadOnlyList<string> ReplyTo,
    Guid? SignatureForNewId, Guid? SignatureForReplyId, Guid? SentFolderId,
    bool IsDefault, bool Hidden, int SortOrder, IdentityOrigin Origin, GrantCoverage Coverage,
    SenderCapability Capability, CapabilityEvidence Evidence, string? RewrittenTo,
    DateTimeOffset? CapabilityCheckedAt)
{
    public bool IsWildcard => Pattern[0] == '*';
    public bool IsUsable => Coverage != GrantCoverage.NotCovered && Capability != SenderCapability.Denied;
}
```

**Today** an identity is one address, or one pattern, with name, one reply address, default mark, the two signatures and a Sent folder (06, head), and it can be hidden. There is no order. Of several patterns the longest that fits an address counts
(`AddressPattern.Choose`). Its origin is `system` (the mailbox), `user` (added in the settings) or
`remembered` (typed and used). Coverage and capability are not stored.

| Field | Meaning |
|---|---|
| `Pattern` | Canonical address (fixed identity) or `*@domain` / `*` (wildcard identity). Unique per account. |
| `DisplayName` | Name placed in From; may be empty. |
| `ReplyTo` | Zero to five addresses for the Reply-To header. No back end polices them. |
| `SignatureForNewId`, `SignatureForReplyId` | Signatures for new messages and for replies or forwards (6.7). Null: the account default applies. |
| `SentFolderId` | Folder for the Sent copy. Null: the account's folder with the Sent role. |
| `IsDefault` | Exactly one identity per account; never a wildcard identity (6.6). |
| `Hidden` | Removed from the From list by the user; never selected automatically. |
| `Origin` | `System`: created from an Exact grant; pattern locked; cannot be deleted, only hidden. `User`: created by the user. `Imported`: section 13. |
| `Coverage` | `Covered`: a current grant covers the pattern. `NotCovered`: the server refused it, or the list is complete and none covers it; kept but unusable. `Pending`: no evidence yet; usable, shown as "not verified". |
| `Capability`, `Evidence`, `RewrittenTo`, `CapabilityCheckedAt` | What the server said about the sender and how cowlook learned it (section 11). For a wildcard identity they describe the pattern. |

Identities are durable user data (D-08) and belong to the principal's scope (D-58).

### 3.5 Supporting records

```csharp
public sealed record RememberedSender(           // typed address that was used (6.5)
    Guid Id, Guid AccountId, string Address, string? DisplayName, Guid? IdentityId,
    DateTimeOffset FirstUsedAt, DateTimeOffset LastUsedAt, int UseCount);

public sealed record SenderCheck(                // server verdict per concrete address (5.5, 11)
    Guid AccountId, string Address, SenderCapability Capability, CapabilityEvidence Evidence,
    string? RewrittenTo, string? ServerReply, DateTimeOffset CheckedAt);

public sealed record ResolvedSender(             // frozen into every send operation (6.3)
    Guid AccountId, Guid? IdentityId, string Address, string DisplayName,
    IReadOnlyList<string> ReplyTo, Guid? SentFolderId,
    SenderGrantKind? GrantKind, SenderGrantSource? GrantSource,   // null: no known grant, the server decides
    bool IsOwnAddress, bool? Hosted);

public sealed record Signature(Guid Id, Guid AccountId, string Name, string Html, string Text);
```

`RememberedSender` holds the display name last used with the address. `ResolvedSender.IsOwnAddress` is true for the mailbox's own address; it decides whether the send is audited (12.1).

### 3.6 Where the code lives (D-54, D-63)

| Project | Holds |
|---|---|
| `Cowlook.Core` | The records above; `IIdentityService` (sender check, sender resolution, reply selection, organiser addresses); `SendPipeline` (stages of the outbox); the interfaces `ISenderGrantProvider` and `IMessageComposer` |
| `Cowlook.Providers.Mailcow` | `MailcowSenderGrantProvider`, which asks the broker; in the broker, the read routes of 4.2; reply patterns of the mailcow profile |
| `Cowlook.Providers.Imap` | `SmtpSubmitter`, which submits and probes (04, 3.3 and 6.7); `PatternSenderGrantProvider` (R2) |
| `Cowlook.Providers.Graph` | `GraphSenderGrantSource`, `GraphMailTransport` (R3) |
| `Cowlook.Rendering` | `IMessageComposer`: builds the structured message and the `IMimeSource` that renders it into the spool (04, 3.3) |

## 4. Grant discovery

### 4.1 Common contract and refresh

```csharp
public interface ISenderGrantProvider
{
    Task<GrantDiscoveryResult> DiscoverAsync(AccountContext account, CancellationToken ct);
}

public sealed record GrantDiscoveryResult(
    IReadOnlyList<SenderGrant> Grants,
    bool IsComplete,                        // false: an address outside the list may still be permitted
    string? MailboxDisplayName);
```

**Listing and deciding are separate.** Discovery only fills lists: identities at start, domains to complete while typing, warnings. On mailcow the SMTP probe (section 5) and finally the submission decide.

| Method | Back end | List complete? | An address outside the list |
|---|---|---|---|
| Administration API, through the broker (R1) | `mailcow` | no: external sender addresses and aliases in other domains are missing (4.2) | is probed |
| Patterns of the configuration file (R2) | `imap` | yes: there the file is the permission (4.5) | is refused |
| Fixed method, plus declared addresses (R3) | `graph` | yes (4.6) | is refused |

The list is read at account activation when it is missing or older than 15 minutes, which is also the shortest interval the broker allows. A refresh is applied at once:

- The listed grants are replaced. Grants with source `Probe` stay until a probe or a send is refused.
- A system identity is created for every new listed Exact grant (`Hidden` is the negation of `ListedByDefault`).
- A system identity whose grant disappeared stays as `NotCovered` for 30 days, so that a transient fault does not destroy its settings, and is then removed. Rule 4 of 6.6 is applied.
- Remembered addresses stay. The next use asks the server.

**Today** the listed grants are read when they are needed, kept in memory for 15 minutes, and offered beside the stored identities; nothing is stored about
them.

If discovery fails, for example because the broker is down, the previous list stays in force, marked stale; the failure is logged and shown in the status. A failure is never read as "no grants". The Exact grant for the mailbox's own address exists without discovery, and typing works without it.

### 4.2 mailcow: listing grants (R1.0)

**The broker reads, not the server (D-102, D-119).** Only the broker talks to mailcow's administration API. The server asks for the permissions of a *grant*, never of a mailbox it names; the broker looks the mailbox up in its own list of current grants, performs the steps below and returns name, own domain with its alias domains, and the resulting patterns with source, listing and hosting flag (`../plan/00-r1-core.md`, 3.3). Nothing about other mailboxes leaves it.

The steps restate the behaviour of mailcow's sender map (R03 section 2.2). For mailbox M with local part L in domain D:

1. *Addresses that deliver to M.* Every address entry that is active, has its sender flag set, is not a catch-all entry, lists M among its targets and belongs to an active domain or alias domain yields an Exact grant. Source: `OwnAddress` for M itself, `Alias` when M is the only target, `SharedAlias` otherwise.
2. *Catch-all entries that deliver to M.* An active catch-all entry with the sender flag set for domain X yields a Domain grant `*@X`, source `CatchAll`. According to the map its targets may send as every address of X without a sender-enabled entry of its own; mailcow's documentation says the opposite (G6). The grant completes domains while typing. It is no evidence: an address covered only by it is always probed.
3. *Alias-domain twins.* For every active alias domain A that targets D: Exact grant `L@A`, source `AliasDomain`.
4. *Sender permissions of M.* `*` yields an Any grant. `@X` yields `*@X` and `*@A` for each alias domain A of X. An address `x@X` yields an Exact grant and `x@A` for each alias domain A of X. Source: `Group` when it comes from a mailbox group, else `Acl`.
5. *Merging.* Duplicate patterns collapse (3.3). `Hosted` is true for patterns in the domains read.

Not turned into grants: time-limited aliases, entries with the sender flag off, alias names at alias domains (not mirrored).

| Data for step | Route of mailcow's administration API |
|---|---|
| 1, 2 | `get/alias/all/{domains}`: `address`, `goto`, `active`, `sender_allowed`, `sogo_visible`, `is_catch_all` |
| 3 | `get/alias-domain/all` |
| 4, own entries; display name | `get/mailbox/{M}`: `sender_acl`, `name` |
| 4, through a group | `get/mailbox-group/member/{M}`: `send_as` |
| 4, external entries (addresses or domains that mailcow does not host) | **in no route** |

- The alias route is asked only for D, the alias domains of D and the domains in M's own permissions (D-95), because without a filter mailcow reads every alias of the server one by one. The broker keeps the answer for a domain in memory for 15 minutes, so that many accounts of one domain cost one call, and never logs or passes on other mailboxes' entries.
- Rows with unexpected values are ignored and counted in a warning. An answer without an expected field counts as a failed discovery.

**Full design (after R1, if needed): listing through mailcow's database.** Where cowlook can reach the database, a read-only account limited to the needed columns of `alias`, `alias_domain`, `sender_acl`, `domain` and `mailbox` (no password hashes, no keys) gives the complete list, external entries included, and could warn that an address belongs to another mailbox (`owned-by-other-mailbox`). It needs a second database driver. The probe still decides. D-114 leaves it out of R1.

### 4.3 Self-tests of the list (after R1)

R1 has none. A wrong list cannot cause a wrong send, because the server checks every submission; a listed address that the server refuses is reported at the send, marked `Denied` and leaves the list. The only run-time check of R1 is the control address of 5.7. Together with the database, checks of the schema and a cross-check of listed grants against the probe can be added later.

### 4.4 Addresses outside the list (R1.0)

An address that no known grant covers is **never refused for that reason** on a `mailcow` back end (D-21).

1. *Typed in compose.* The sender check of 6.2 probes the address. Accepted: it can be used at once, and an Exact grant with source `Probe` is kept.
2. *Saved as an identity.* The probe tests the address; for `*@d` a random local part at d; for `*` a random address under the reserved `.invalid` domain. Accepted: the identity is stored as `Covered`. Refused: the save is rejected with the server's reason. **Inconclusive: the identity is stored as `Pending`**, is shown as "not verified" and can be used; the first send decides.
3. *Found in a delivery header.* The address is offered for the reply and checked (section 7).

What the user loses without a complete list: automatic identities for some aliases, some warnings, completion of some domains. Never the right to send.

### 4.5 Generic IMAP: patterns from the configuration file (R2)

The operator declares per back end the grant patterns, each limited to sign-in addresses where it contains `*`. A pattern is an address, `*@domain` or `*` and may use the placeholders `{address}`, `{localPart}` and `{domain}` of the sign-in address. The own address is always granted. `PatternSenderGrantProvider` expands the applicable patterns into grants with source `Configuration`; an address outside them is refused. The first use of an address under a pattern runs the probe where the server supports it; if the server refuses, the server wins. Servers that judge the sender only after the message data, or rewrite From, cannot be predicted; the first real send is the evidence (section 11).

### 4.6 Microsoft Graph (R3)

Exchange has no wildcard sending. `GraphSenderGrantSource` yields Exact grants only; a typed From address is never offered and no probe exists. Details: document 13, 6.4.

| Source | Derived from | Initial capability |
|---|---|---|
| `GraphPrimary` | The mailbox address of the signed-in user | Confirmed (Discovery) |
| `GraphAlias` | The user's further SMTP proxy addresses | Unknown until a sent copy has shown the address. No Microsoft page says that Graph honours an alias; another mail client's code reports that Exchange silently replaces it with the primary address. |
| `Configuration` | Send-as and send-on-behalf addresses the operator declares; exact addresses only | Unknown until the first send |
| `GraphSharedMailbox` | The primary address of a declared shared mailbox. The mailbox itself becomes an account of its own (D-94) | Unknown until the first send |

A declaration is no permission: it only offers the address, and Exchange decides. A refusal is `403 ErrorSendAsDenied`.

## 5. The SMTP dry-run probe (R1.0)

### 5.1 Purpose

The probe asks the submission server whether the account may use one envelope sender, without sending a message. On mailcow it is the authority before a send, because it asks the component that enforces the permission (D-21). It cannot enumerate rights.

### 5.2 Command sequence

The probe opens its own short-lived connection to the same submission endpoint, with the same transport security and the same credential as a real send (04, 6.7).

```
C: <connect, TLS>                     S: 220 ...
C: EHLO <own host name>               S: 250-... AUTH PLAIN LOGIN ...
C: AUTH PLAIN <credentials>           S: 235 2.7.0 Authentication successful
C: MAIL FROM:<candidate>              S: 250 2.1.0 Ok
C: RCPT TO:<mailbox own address>      S: 250 2.1.5 Ok                      -> accepted
                                      S: 553 5.7.1 <candidate>: Sender address rejected:
                                         not owned by user <login>         -> refused
C: RSET                               S: 250 2.0.0 Ok
C: QUIT                               S: 221 2.0.0 Bye
```

- **A probe without authentication is worthless.** A cowlook on the mailcow host appears with an address of Postfix's trusted network, and Postfix then accepts every sender. If the login fails or is not offered, the probe ends as inconclusive and never continues.
- `DATA` is never sent. `MAIL FROM` carries no parameters and is never empty. Commands are not pipelined.
- The recipient is the mailbox's own address, so a refusal at `RCPT TO` can only concern the sender. mailcow's Postfix delays sender refusals to `RCPT TO` (R03); servers that answer at `MAIL FROM` end the probe there.
- The reply texts are from the Postfix source; G6 records the real ones.

### 5.3 Verdict

| Observation | Result |
|---|---|
| 250 to `MAIL FROM` and `RCPT TO` | `Confirmed`, evidence `Probe`; for an unlisted address after the control of 5.7 |
| 5xx at `MAIL FROM`; 5xx at `RCPT TO` with enhanced status 5.7.x or a text matching the profile's sender-refusal patterns (mailcow: "Sender address rejected") | `Denied` |
| 5xx at `RCPT TO` about the recipient | Inconclusive; logged as a configuration fault |
| 4xx, time-out (20 seconds in total), connection or TLS failure | Inconclusive |
| 535 at `AUTH` | Inconclusive; the refusal is reported to the credential layer; no second attempt with the same secret |

### 5.4 When it runs

It runs when the sender check of compose meets an address without a listed grant or fresh verdict (6.2), including the address a reply arrived at (section 7); when a user-defined identity is saved that no listed grant covers; and when the user chooses "Check again" in compose.

It does not run when compose opens, per keystroke, when identities are listed, for listed grants other than a catch-all, or before a real send: the real `MAIL FROM` and `RCPT TO` give the same answer before any message data is sent.

### 5.5 Caching

**Today** both verdicts are kept for one hour. "Check again" asks the mail server.

A verdict is kept per account and address: `Confirmed` 24 hours, `Denied` 5 minutes. "Check again" ignores it. An inconclusive result is not kept and holds back the next probe of that address for 30 seconds. A real send always overrides. In R1 the verdicts may live in memory.

### 5.6 Limits and side effects

**Today** there is no budget; the check counts against the general limit of reads.

- At most two candidates per connection; the connection ends after the first refusal. Postfix counts refusals as errors; mailcow slows a session after three and drops it after five (R03).
- One budget: 30 probes in 10 minutes per account, and two at a time per back end. **It never stops the user.** Beyond it the check answers verdict `unknown` with the reason `check-unavailable`, exactly as after an inconclusive probe; the message can be sent and the submission decides. The check never fails with `rate-limited`.
- **No limit per day**, neither on probes nor on new addresses. Somebody who uses one address per shop, or answers the mail of a catch-all all day long, needs a new one every few minutes. Bulk sending is bounded by the send limits of 12.2.

Side effects on mailcow, from source reading, to be confirmed by G6: no message, queue entry, signature, content scan or Sent copy; Postfix logs connection and login, and a refused candidate adds one "reject" line, which mailcow's ban rules do not match; the login appears under the app password's name in the mailbox's recent logins. Unverified: that Rspamd's rate-limit counters stay untouched by a session without message data.

### 5.7 The enforcement check

Probe and real send are only as strict as the server is. With an app password on a published port, Postfix applies the ownership check before any exemption for trusted networks (read from source; G3 confirms). An operator can switch that check off, and then every sender is accepted.

**Detection.** When a probe accepts an address that no listed grant covers, and no sender refusal was seen on this back end in the last 24 hours, the same connection asks for one **control address**: a random name under `.invalid`. No other test exists in R1; the set-up check does the same once with its test mailbox.

**Today** the control address is asked after every accepted probe. The result is one mark for the back end that the next probe replaces and a restart
forgets.

| Control address | State of the back end |
|---|---|
| refused | `Verified` for 24 hours. Every refused sender of any account renews it |
| accepted, and the list of this mailbox, read at most 15 minutes ago, contains no `*` | `Absent`; tested again with the next check, at most once an hour |
| accepted, and the mailbox holds `*` or its list cannot be read; or inconclusive | unchanged: `Unverified`, treated like `Verified` |

**While the state is `Absent`** nobody would check senders, which must not happen silently (D-106):

- The mailbox's own address and every address covered by a **listed** grant, including a listed domain, stay usable. A list is enough for them.
- Every other address is refused with `sender-enforcement-unavailable`, and the status page says so.
- One setting, `Identities:WhenServerDoesNotEnforce` = `Allow`, lifts the refusal. It needs nothing else, in particular no database. Each such send is audited with `enforcedBy: "none"`, and the status page keeps showing the state.

## 6. Identities: validation, wildcards, defaults

### 6.1 Validation of a user-defined identity

System identities come from grant refreshes; the user may change their display name, reply-to, signatures, Sent folder, visibility, default flag and order. For identities the user creates or changes, these rules apply in order; the first failure is returned.

1. The pattern has a form of 3.2 and respects its limits.
2. No other identity of the account has the same pattern.
3. Display name: at most 128 characters, no control characters, no `<` or `>`.
4. Reply-To: at most five valid addresses.
5. Sent folder: a folder of the same account, including its shared namespace, in which the account may insert messages. Signatures: owned by the same account.
6. The account has fewer than 50 identities.
7. A wildcard identity is not marked default.
8. A grant covers the pattern. If none does: on `mailcow` the probe decides (4.4 item 2; an inconclusive probe saves the identity as `Pending`); on `imap` and `graph` the answer is `sender-not-granted`.

### 6.2 The sender check for a typed From address

A user may type any address into the From field (`ui-03`, 5.4). The client sends it to the sender check (`senders/actions/check`; 05, 5.3) when the field is committed, never per keystroke. Typing is possible where the capability flag `freeFormFrom` is set: the operator has not switched it off (`Identities:AllowFreeFormFrom`), and the back end can check addresses. That is always so on `mailcow`; on `imap` when a pattern with `*` applies to the account (R2).

The first match decides:

| # | Situation | `verdict` | Capability shown |
|---|---|---|---|
| 1 | The text is not one address of 3.2 | problem `sender-invalid` | |
| 2 | The mailbox's own address, or the address of a fixed, usable identity | `allowed`, that identity applies | the identity's |
| 3 | `freeFormFrom` is off | `denied` | |
| 4 | A listed grant other than a catch-all covers the address, and it has no plus-tag | `allowed` | `Confirmed`, evidence `Discovery` |
| 5 | Enforcement is `Absent` (5.7) | `denied` with `sender-enforcement-unavailable`; `allowed` when the operator opted in | |
| 6 | A verdict is still valid (5.5) | as stored | as stored |
| 7 | No grant covers it, on `imap` or `graph` | `denied` | |
| 8 | The probe is accepted | `allowed` | `Confirmed`, evidence `Probe` |
| 9 | The probe is refused | `denied`, with the server's text | `Denied` |
| 10 | The probe is inconclusive or over budget | `unknown`, reason `check-unavailable`; the user may send, and the submission decides | `Unknown` |

- Warnings accompany `allowed` and `unknown`: `domain-not-hosted` (the message may leave unsigned) and `plus-address` (3.2); after R1 `owned-by-other-mailbox`. They are not failures.
- The answer also names the identity, display name and signatures that will apply (6.3). It is advisory: the pipeline evaluates the table again when a message is queued and when it is built, but without a probe.

### 6.3 How a sender is resolved

A wildcard identity holds no address; its display name, reply-to, signatures and Sent folder apply to every address used under it. It is a convenience: typing an address needs none.

A draft stores the concrete From address, a display name, and optionally an identity. `IIdentityService.ResolveSenderAsync` turns them into a `ResolvedSender` or an error:

1. With an identity: it belongs to the account and is usable. A fixed identity supplies the address; a different From address is an error. A wildcard identity requires an address its pattern covers.
2. Without an identity: the address selects the fixed identity with that address, else the most specific wildcard identity covering it (`*@domain` before `*`), else none.
3. Display name: the one the user gave in the draft; else the one remembered with the address (6.5); else that of the identity found; else that of the default identity. Without an identity there is no reply-to, and the account's Sent folder applies.
4. The address is evaluated by the table of 6.2, where rows 8 to 10 count as `unknown`. Only `denied` is an error (`sender-not-granted`, or `sender-enforcement-unavailable`). **On `mailcow` a missing grant alone is no error.** The most specific known grant is recorded; without one, grant kind and source stay empty.
5. The result is frozen into the send operation when it is queued; later edits of the identity do not change a queued message.

### 6.4 Domains offered while typing

The client completes a local part with, in this order: the mailbox's own domain, **always**; its alias domains; the domains of the other listed Domain grants, catch-alls included; the domains of wildcard identities. The probe decides whether the result is permitted. Presentation, keys and states of the From field belong to `ui-03`, section 5.

### 6.5 Remembered addresses

**Today** a remembered address is an identity of the origin `remembered`, without a limit. It is offered in the From field. The settings list them, where each can be kept
as a sender or removed. A refusal does not remove it.

- An address is remembered with its display name when the server accepted a send from it and no fixed identity has that address (8.8). Checks and failed sends remember nothing. The 100 most recently used are kept per account. The API resource is `remembered-senders`.
- They are offered in the From field (`ui-03`, 5.5) and are exact candidates in reply selection (section 7).
- The user can remove one or turn it into a fixed identity, which can then become default.
- One that the server refuses is deleted.

### 6.6 Default identity

1. On account creation the system identity of the mailbox's own address is created as default.
2. Marking another identity default clears the previous flag in the same transaction; storage enforces exactly one per account.
3. A wildcard, hidden or unusable identity cannot be default.
4. When the default becomes unusable or is deleted, the default returns to the own-address identity, which is made visible; the user is told.
5. A new message starts with the default identity of the account in view. The settings document names the default account (D-66); R1 has one account per principal (D-12).
6. The setting `mail.compose.alwaysUseDefaultIdentity` (`ui-04`) bypasses section 7, as SOGo's equivalent option does.

### 6.7 Signature and Sent folder

**Today** the server puts the signature into the text of the new draft, and the browser exchanges it when the sender changes. Both decide
with the same code: the choice of the sender or of its pattern, else the one of the account, else none. An address without an entry, for example one
typed for the first time, takes the one of the account, and if the account has none, that of the usual sender, as before. The choice of the account is
in the settings document (`mail.compose.signatures`, `ui-04` 5.4). In `core.identity` null means "as the account", and the empty id "none at all".
An id whose signature is gone counts as nothing chosen. The Sent copy always goes to the folder with the Sent role.

Signature (D-66). Signatures are named entries of a library per account; an identity refers to one for new messages and one for replies and forwards. Resolution: the identity's signature for the kind of message, else the account's default for that kind, else none. The server resolves it for the reply seed and in the sender check and returns its id; the editor inserts it and replaces it when the user switches From without having edited it. The server never appends a signature while sending. Signature HTML passes the sanitiser on save (D-34).

Sent folder. The copy goes to `ResolvedSender.SentFolderId`, else to the account's folder with the Sent role as resolved by cowlook (D-15). For an identity that stands for a shared mailbox on mailcow the user may choose that mailbox's Sent folder in the shared namespace (D-94) if its access rights allow inserting. The folder is stored by its durable id (D-61).

## 7. Reply identity selection

The server selects the sender when the client asks for the seed of a reply, reply-all or forward (`drafts/actions/seed`; 05, 5.8). The seed is not stored; the draft is created at the first change (`ui-03`, 11.2). The account is that of the original message. *Candidates* are usable, visible fixed identities, then remembered addresses. The *delivery address* is the topmost `X-Original-To` of the message (mailcow adds it with the address as given to Postfix: alias, catch-all match, alias-domain or plus address). A delivery address with a plus-tag is reduced to its base address (D-83).

**Today** `ReplyPlan` applies rules 2 to 6 without naming a reason. The draft is made on the server when somebody answers; the delivery headers are read
from the message itself.

The first rule with a result wins:

| # | Rule | Reason |
|---|---|---|
| 1 | The setting "always reply from the default identity" is on: the default identity. | `default` |
| 2 | Own sent message: the From address of the original equals a candidate, or the original lies in a folder with the Sent role and a listed grant covers its From. | `ownSent` |
| 3 | The delivery address equals a candidate. | `deliveredTo` |
| 4 | **The delivery address has no identity** (D-106): it is the proposed sender, *subject to the sender check* (below). | `deliveredTo` |
| 5 | The first address in To, then Cc, that equals a candidate. | `recipient` |
| 6 | The account's default identity. | `default` |

**Rule 4 in detail.** This is the case of a catch-all owner, of an alias in a foreign domain and of a permission no list shows. It closes Q17.

1. The seed returns at once. It carries the sender that rules 5 and 6 give, and names the delivery address in `addressToCheck` (05, 5.8). A verdict that is known already (a listed grant, a stored probe) is applied in the seed, without a check.
2. The client runs the ordinary sender check (6.2) while the user reads and writes.
3. `allowed`: the address becomes the sender. `denied` or `unknown`: the sender of the seed stays; the address remains in the From list as a suggestion. In every case the From row says in one line what happened (`ui-03`, 5.6).

Rule 4 applies only when all of this holds; otherwise the address is returned as a suggestion:

- The topmost `Delivered-To` names the mailbox to which the message's folder belongs (its base address): the user's own mailbox, or the owner of a shared folder. This proves that the message was delivered here and not copied in from another server with somebody else's headers. Presence and order of both headers per delivery path: G5, G6.
- `freeFormFrom` is set.

Further rules: To and Cc addresses without an identity are returned as suggestions, never preselected, so that the holder of a domain-wide permission who got a blind copy does not reply as a colleague by accident. Identities with capability `Rewritten` or `Denied` are skipped. Delivery headers are untrusted input, but can only select among senders the server accepts for this account.

Synchronisation fetches both headers with the envelope and stores the topmost address of each (04, 8.5). Graph list data has no such headers; rule 5 decides there.

## 8. Send pipeline

### 8.1 Principles

1. A send is an **operation** in the account's outbox with a client-generated operation id (D-18, D-24, D-108). The stage is persisted before every step with an external effect.
2. Submission is authenticated as the mailbox; the envelope sender equals the From address; the server builds exactly one From mailbox (D-19). The browser supplies addresses and text, never headers.
3. Acceptance by the submission server is the commit point. Nothing after it can cause a second submission.
4. A send with unknown outcome is never repeated automatically (D-18).
5. **A send never disappears silently.** Within 24 hours after it was due it has left, or it is back in Drafts with an explanation (D-105).
6. No stage loads an attachment or a whole message into memory (8.11).
7. The account's actor works on one send at a time. An item that waits for its next attempt, for a credential or for a decision does not hold up the others.

### 8.2 Stages

**Today** three stages are stored: `building`, `submitting` and `submitted`. What follows the acceptance (Sent copy, mark on the original, removal
of the draft, remembered people) is one step that repeats safely; the search by Message-ID keeps the copy single. States:
`scheduled`, `running`, `waiting`, `done`, `failed`, `unknown`, `canceled`. An unknown outcome stays until somebody decides, because no evidence is searched for.
A refused login waits like a temporary failure; the same app password is tried again only after the broker has said that it is in order (D-13; 04, 8.1). If the access has
ended, the message comes back to the drafts with `access-ended`.

Every permitted transition. Each is one transaction; what is not listed is refused. "Cancel" is the user's undo or cancel.

| From | Event | To | Written with it |
|---|---|---|---|
| none | send accepted (8.3) | `Queued` | frozen sender, Message-ID, `notBefore`, deadline = `notBefore` + 24 hours |
| `Queued` | cancel; the mailbox was recreated (04, 8.14) | `Cancelled` | draft unlocked, spooled message deleted |
| `Queued` | due, credential there, no spooled message | `Building` | attempt + 1 |
| `Queued` | due, credential there, spooled message intact (size and hash) | `Submitting` | attempt + 1, **data-started time cleared** |
| `Queued`, `Building` | access withdrawn at mailcow | `Failed` | draft unlocked, "Not sent" (D-122) |
| `Queued` | deadline passed | `Failed` | the last problem; draft unlocked (8.4) |
| `Building` | message prepared | `Submitting` | Date, spool reference, size, hash; **data-started time cleared** |
| `Building` | cancel | `Cancelled` | as above |
| `Building` | temporary failure: mail server not reachable for a forwarded part, no disk space | `Queued` | `waitReason: retry`, next attempt (8.10) |
| `Building` | sender denied; too large; a forwarded part or uploaded file no longer exists | `Failed` | problem; draft unlocked |
| `Submitting` | go-ahead for message data | `Submitting` | data-started time (8.6 step 6) |
| `Submitting` | connection, TLS or temporary login failure before data started; any 4xx reply, also at the end of data | `Queued` | `waitReason: retry`, next attempt |
| `Submitting` | login refused | `Queued` | `waitReason: credential`; refusal reported to the credential layer, which finds out whether the access was withdrawn |
| `Submitting` | 5xx reply | `Failed` | problem; draft unlocked |
| `Submitting` | no reply after data started | `Unknown` | audit record |
| `Submitting` | accepted | `Submitted` | reply, queue id, audit record |
| `Unknown` | user: send again | `Queued`, due at once | new deadline |
| `Unknown` | user: treat as sent; or evidence found (8.9) | `Submitted` | audit record |
| `Unknown` | user: back to drafts | `Cancelled` | draft unlocked |
| `Submitted` | the back end files the copy itself | `Completing` | |
| `Submitted` | otherwise | `SavingCopy` | |
| `SavingCopy` | copy found or appended | `Completing` | its message id |
| `SavingCopy` | temporary failure, no credential | `SavingCopy` | next attempt; the outbox goes on with other items |
| `SavingCopy` | lasting failure, or 24 hours | `Completing` | warning `sent-copy-not-saved`; spooled message kept |
| `Completing` | steps of 8.8 done | `Done` | |
| `Done` with that warning | user: retry the copy | `Done` | runs only the copy step; on success the warning goes and the spooled message is deleted |

- `Done`, `Failed` and `Cancelled` are final. A cancel in any stage from `Submitting` on is refused with `too-late`; an `Unknown` item is decided, not cancelled.
- **The data-started time belongs to one attempt.** It is cleared in the transaction that enters `Submitting`. Without that, a second attempt that ends before its message data would wrongly become `Unknown`, because the first attempt had got further.
- **After a crash:** `Building` is built again; `Submitting` without data-started time goes to `Queued`, with it to `Unknown`; later stages continue, `SavingCopy` with its search first.

How stages map to the operation states of the API is in 06, 4.8, and 05, 5.9.

### 8.3 Enqueue

**Today** the draft takes the place of the operation id: the first request locks it and creates the operation, the same request again returns that
operation (05, 5.9). There is one lock, and it is part of the version of the draft: every change names the revision and the lock it expects. So
neither a late save nor the copy in the mailbox nor a second request at the same moment can undo it, and nothing leaves twice or with another text. The preflight checks recipients, their number (500), the size (`MessageSize`, against the limit the mail server announces) and the sender.

The request names the operation id, the draft with its expected version, and optionally an undo interval. Contract: 05, 5.9. Steps inside the request:

1. Authorise draft, account and principal (D-49).
2. Look up the operation id (table below).
3. Preflight without contacting the mail server: at least one valid recipient and not more than the limit; sender resolved by 6.3; every attachment present; estimated size (body plus 1.37 times the attachment bytes) within the limit; the send rate within its limit (12.2). A sender without evidence passes: the submission decides.
4. One transaction: lock the draft (it rejects changes with `draft-locked` while an unfinished operation holds it) and insert the operation in stage `Queued` with the frozen `ResolvedSender`, a newly minted Message-ID, and `notBefore` = now plus the undo interval.
5. Answer 202 with the operation; the event stream announces that outbox and drafts changed (D-107).

**Repeating a request, and sending again after a failure:**

| Situation | What the server does | What the client sends |
|---|---|---|
| No answer (network, time-out, restart) | A known id with the same draft and version returns the stored operation; nothing is queued twice | the same request with the same id, as often as needed |
| Refused in steps 1 to 3, or a fault before step 4 committed | Nothing is stored; the id is unused | after a correction a new id; for a temporary fault the same id |
| The same id with another draft or version | `idempotency-mismatch` | a new id |
| The operation ended as `Failed` or `Cancelled` | Its draft is editable; the operation is never revived | Send creates a new operation with a new id and Message-ID |

### 8.4 Undo-send, waiting, and the credential (D-105)

- **Undo-send.** The interval is a user setting of 0 to 30 seconds, 5 by default (Q41). The server holds the delay, so closing the browser or signing out neither loses nor cancels the message.
- **A pending send keeps its credential.** While an account has an operation in any stage before `Done` other than `Unknown`, the server does not give up the temporary app password, whatever happened to the *sessions*: sign-out, expiry, a closed browser. The limit is the deadline of the operation. What happens to the *mailbox at mailcow* does remove it, at once: a changed password, a deleted or switched-off app password, an inactive mailbox (D-103; `../plan/00-r1-core.md`, 8.2).
- **Signing out** with unfinished sends warns first (`ui-03`, 12.3). The user can sign out; cowlook goes on trying. After "Sign out everywhere" what is due
  within a day still leaves, and then the app password is given back. A message somebody has put off for longer comes back to the drafts.
- **Access withdrawn at mailcow (D-122).** The operation ends as `Failed` at once; the draft is unlocked and marked "Not sent" with the reason. Nothing is sent after the next sign-in without the user.
- **Login refused although the access is in order**, or while that cannot be checked: the send waits with `waitReason: credential` and is tried again within the same deadline.
- **Deadline.** After 24 hours, whatever the reason for waiting, the operation ends as `Failed` with its last problem. The draft is unlocked and marked "Not sent" with the explanation; its copy is written to the Drafts folder as soon as the account is active (04, 10.4).
- The dispatcher activates the account for a due send without starting its watch connection (04, 8.1).

**Today send-later exists**, up to a year ahead. The app password is kept for background work after an ordinary sign-out (D-124), so a message can wait.
The broker ends it 31 days after the last sign-in; a later message then goes back to the drafts. The deadline of 24 hours counts from the chosen time.

**Send-later (after R1).** A send time instead of "now". It needs a credential when nobody may be signed in, for longer than 24 hours, hence an operator's permission for work while signed out (D-60, Q12). Until that exists the flag `sendLater` is off, the UI hides the function and a send time is refused with `unsupported-by-account`.

### 8.5 Building

**Today** the parts of other messages come from the file of the opened message (06, 7.1), and the message is built by `IMessageComposer` of
`Cowlook.Rendering` straight into the spool. The hidden recipients are not in it: the composer returns the Bcc header apart, and only the Sent copy
gets it. An attached message (`message/*`) is sent as `application/octet-stream` with the name `.eml`.

1. Resolve the sender again (6.3), without a probe. `denied` ends the operation as `Failed`.
2. **Fetch what is not in cowlook yet.** Attachments of a forwarded message, and the pictures of a quoted original, are references to parts of another message. Each part that is not in a stored file is streamed from the mail server into one (04, 9.2) over a short-lived work connection; this needs the IMAP credential, not a synchronised account. The source is found by its message id; if another program has moved the message meanwhile, by its Message-ID header. The step is repeatable: files already fetched are kept. Mail server not reachable: back to `Queued`. Source or part gone, and not in the body cache either: `Failed` with `attachment-unavailable` and the names of the files; the user removes or replaces them.
3. Compose through `IMessageComposer` the **structured message** (`OutgoingMessage`; 04, 3.3): the values of section 9.1, the HTML body through the sanitiser and without dark-mode colours (D-34), a plain-text alternative generated on the server, references to the attachments, and the relation to the message answered or forwarded. It is the same for every back end (D-93).
   A draft that proposes another time for a meeting adds its calendar part as the last alternative (09, 10.4a).
4. Call the transport's `PrepareAsync`. *SMTP* renders the MIME form to the spool while computing size and SHA-256: `multipart/alternative`, `multipart/related` for inline images, `multipart/mixed` for attachments. Only the transfer encodings 7bit, quoted-printable and base64 are produced, so no server forces re-encoding. *Graph* (R3) creates or updates the remote draft and uploads the attachments (13, 6.3).
5. Exact size above the limit: `Failed` with `message-too-large`.

Building sends nothing. The Message-ID comes from the operation and never changes. Once a message is spooled it is not built again: a retry and "send again" transmit the same bytes.

### 8.6 Submitting

The transport is `IMailTransportProvider` of document 04 (3.3; SMTP details in 04, 6.7). The steps describe SMTP; for Graph see 8.12.

1. Obtain the credential for `Transport` (03, 2.4).
2. Connect: on mailcow to the published port 465 with TLS, verified against mailcow's host name (D-64); elsewhere as configured.
3. Authenticate. If the server offers no authentication or refuses it, nothing is sent. **The transport never sends on an unauthenticated session**, although mailcow would accept it from any container on the same host, because these appear with an address of its own network. It never uses the ports that bypass the mail filter.
4. Envelope: `MAIL FROM` is `ResolvedSender.Address`, passed explicitly and never derived from headers by the library. `RCPT TO` for each distinct address of To, Cc and Bcc.
5. All or nothing. If the sender or any recipient is refused, the transaction is reset before `DATA`, nothing is sent, and the operation fails with the refused recipients. The compose window names them and offers to send without them (`ui-03`, 12.4).
6. After the server's go-ahead for `DATA` and before the first byte of message data, the observer persists the data-started time on the operation with a short synchronous write. If that write fails, the transport aborts without sending data, and the attempt counts as a temporary failure.
7. The spooled message is streamed. Bcc headers are not written to the wire.
8. Positive reply to the end of data: accepted. Reply text and queue id, where readable, are stored; the audit record is written in the same transaction (12.1).

What each reply leads to is in the table of 8.2 and, with problem codes, in section 10. A submission in flight is never cancelled. The dialogue is cowlook's own (04, 6.7), so the point of step 6 is exact: a reply after it means "the server answered", anything else "unknown".

### 8.7 Saving the Sent copy

1. Skipped when the back end files the copy itself.
2. Before every attempt the target folder is searched for the operation's Message-ID. Found: the step is complete.
3. The spooled message, with its Bcc header, is appended with `\Seen` through a work connection. The cache row is written with the UID the server returns (04, 10.3).
4. Target folder missing: the account's Sent role folder, as a last resort a new folder named `Sent`. No insert right: the account's own Sent folder, with a warning.
5. Temporary failures are retried with back-off for at most 24 hours. Over quota and other lasting failures end the step with the warning `sent-copy-not-saved`.

A failed copy never leads back to `Submitting`. The spooled message is then kept for 7 days so that the user can retry the save or download it (**today** both are offered in the Outbox).

### 8.8 Completing

Independent, repeatable steps; none can fail the operation:

1. Set `\Answered` on the message replied to, or `$Forwarded` on the message forwarded.
2. Delete the draft and its copy in the Drafts folder. The copy is found through the draft (04, 10.4).
3. If no fixed identity has the sender's address: insert or update the remembered address with its display name, and set its verdict to `Confirmed` with evidence `Send`.
4. Hand the recipients to the suggestion index (D-26).
5. Delete the spooled message unless 8.7 keeps it. Stage `Done`.

The operation row stays for 7 days as the idempotency record; a `Failed` one also drives the "Not sent" entry of the Outbox.

### 8.9 Unknown outcome

The operation stays `Unknown`, the draft stays locked, the spooled message is kept, and the audit log records it at once (12.1). The user decides (`resolve`; 05, 5.9):

| Choice | Effect |
|---|---|
| Send again | The same bytes with the same Message-ID (Graph: the same remote draft). A duplicate is possible; receivers may suppress it by Message-ID. |
| Treat as sent | Sent copy and completion, no submission. |
| Back to drafts | The draft becomes editable. |

Evidence can resolve the state without a second submission (**today** built for mail servers; the decision is recorded as `arrived`): synchronisation sees a message with the operation's Message-ID arrive in the account, or on Graph the Sent Items folder contains it. An `Unknown` operation does not expire and is shown at every sign-in until decided.

### 8.10 Retries and recovery

- Attempts after a temporary failure: after 30 seconds, 2, 10 and 30 minutes, then hourly until the deadline. Rate-limit replies start at 1 minute. The waiting operation is visible and can be cancelled.
- A refused login is never repeated with the same secret (D-13), unless the broker has confirmed it since.
- The server may stay silent for 60 seconds after a command and for ten minutes after the message data. Copies of drafts run beside the outbox, so a slow mailbox holds up nobody's mail.
- At start and in every round of 20 seconds the dispatcher applies the crash rules of 8.2 to everything that is called running although nobody works on it, for example after the database was away for a moment. On shutdown it takes no further due operations and lets a running submission finish within the shutdown time-out.
- Postfix and Dovecot restart at every certificate renewal (R01), and mailcow's updater stops them for minutes; these are ordinary temporary failures.

### 8.11 Attachments and memory

| Step | Rule |
|---|---|
| Upload | The browser sends a file as the body of one request; the server streams it into a staging file beside the spool (D-86) and enforces the per-file limit while receiving. Bytes never pass through WebAssembly memory (D-31). |
| Forwarded parts | Fetched in `Building` as streams into stored files (8.5 step 2). |
| Pinning | A stored file that a draft or an unfinished operation uses cannot be deleted (06, 4.8). |
| Compose | When the message is rendered, every attachment is a MIME part whose content is a read-only file stream, encoded while writing. The library's convenience call that copies attachment streams into memory is not used (R06). Inline images are parts with a content id; `data:` images from the editor are converted to parts. |
| Spool | The renderer writes straight to a spool file through a hashing stream. The spool is durable storage outside the evictable cache (06, 7.3). |
| Submit, append | The spool file is streamed to the submission server as it is. For the Sent copy MimeKit parses it. **Today** the memory of a large message was not measured. |

mailcow accepts messages up to 104,857,600 bytes including the transfer encoding, hence about 73 MB of attachments. The size the server advertises is the authority.

### 8.12 Graph accounts (R3)

The stages are the same; `GraphMailTransport` is defined in document 13, 6.3. It works from the structured message and calls the observer immediately before the one send call. Exchange sets the envelope sender and files the Sent copy itself (D-70), so `SavingCopy` is skipped. For identities other than the primary address the From of the Sent Items copy is compared with the intended address and gives `Confirmed` or `Rewritten` (section 11).

## 9. Headers, DKIM and the Sent copy

### 9.1 Header policy

Headers are built on the server from typed values through the MIME library's object model, never by string concatenation. The API has no field for raw headers.

| Header | Policy |
|---|---|
| From | Exactly one mailbox: display name and address of the `ResolvedSender`. |
| Sender | Not written by default: mailcow's model is plain "send as", and "send on behalf" is unsupported there (R03). Operator switch (`Identities:SenderHeader`, Q16): `Sender: <mailbox address>` whenever From is not the mailbox's own address, which discloses the real sender. |
| Reply-To | The identity's reply-to. Omitted when empty or equal to From. |
| To, Cc | From the draft. |
| Bcc | Envelope only. The header exists in the Sent copy and is never transmitted. |
| Message-ID | Minted at enqueue: 128 random bits, `@`, the A-label domain of the From address. Reveals no host name of the installation. |
| Date | Set when building, in UTC, so that no time zone is disclosed. |
| In-Reply-To, References | Derived on the server from the message the draft answers or forwards. |
| Subject, MIME headers | From the draft and the composer. |
| Importance | R1.0 should. High or low importance writes `Importance` and the matching `X-Priority` (1, 5), the fields synchronisation reads. Normal importance writes nothing. |
| User-Agent, X-Mailer, X-Originating-IP, Received | Never written. The browser's address goes only to the audit log. |
| Resent-*, Return-Path, DKIM-Signature, Auto-Submitted, List-*, `X-Cowlook-Draft` | Never sent, never accepted from a client. |

A draft can ask for a read receipt (`requestsReceipt`). Receipts of the user are sent by `ReceiptService` at once and past the Outbox: the message gets `$MDNSent` first, then the receipt (`IMessageComposer.ComposeReceiptAsync`, `multipart/report`) leaves over the usual transport, and if it is refused the mark is taken away again. An unknown outcome counts as sent, because two receipts are worse than none. The rules are in `../specs/ui-03-compose-and-identities.md`, 10.2. Delivery notifications are not built.

### 9.2 DKIM and DMARC alignment

cowlook does not sign. On mailcow, Rspamd signs authenticated submissions with the key of the envelope sender's domain. mailcow's domain rate limit and domain-wide footer follow the same domain, not that of the mailbox. Because the envelope sender equals the From address, the signing domain equals the From domain and the message aligns for DMARC through DKIM, and through SPF when the domain's record names the mailcow host.

| Sender domain | Expected (unverified, G6) |
|---|---|
| Hosted domain with a key | Signed and aligned. |
| Alias domain | Signed with the alias domain's own key if one exists. |
| Domain not hosted (external ACL entry, or any domain under an Any grant) | Signed only if an administrator imported a key; otherwise unsigned and likely to fail at the recipient. Compose shows the warning `domain-not-hosted`. |

### 9.3 Sent copy compared with what recipients get

The Sent copy is byte-identical to the transmitted message, plus the Bcc header, with `\Seen` and the time of submission. Recipients additionally see what the servers add: Received, DKIM signature, spam and delivery headers (mailcow anonymises the first Received line and removes the login, R03 F13), and a domain-wide footer if one is configured in mailcow. The footer is not in the Sent copy and can disclose the login if the administrator used that placeholder; the user guide says so.

## 10. Error mapping

**Today** the outbox knows `sender-denied`, `recipient-refused`, `too-many-recipients`, `message-too-large`, `message-refused`, `attachment-unavailable`, `access-ended` and
`provider-unreachable`; every temporary answer has the last one, with the text of the server beside it. A domain that the mail server does not host gives the warning `domain-not-hosted` at the check, because only mail of hosted domains is signed.

The transport classifies by stage, then reply class, then enhanced status code. Reply texts only separate cases that share a code, through the profile's pattern table. mailcow's codes and texts are from source reading; G6 records the real ones. The sanitised server reply (no control characters, at most 300 characters) travels as `providerDiagnostic`. The codes are those of 05, 3.10; the wording shown to the user is that of `ui-03`, 5.7 and 12.4. "Retry" means back to `Queued` until the deadline.

| Stage | Server evidence | Problem code | Retry | Other effect |
|---|---|---|---|---|
| enqueue, build | `denied` by the table of 6.2 | `sender-not-granted`, `sender-enforcement-unavailable` | no | draft editable |
| enqueue, build | size or recipient count above limit | `message-too-large`, `too-many-recipients` | no | |
| build | source of a forwarded part gone | `attachment-unavailable` | no | names of the files |
| build | mail server not reachable for a forwarded part | `provider-unreachable` | yes | |
| build | no disk space for the spool | `server-busy` | yes | status page |
| submit | login refused, access in order or unknown | none: the operation waits, `waitReason: credential` | tried again within 24 hours | cancel possible |
| any before data | access withdrawn at mailcow (D-122) | `Failed` | no | message in Drafts, "Your access was changed in mailcow; the message was not sent." |
| connect | DNS, TCP or TLS failure, 421 | `provider-unreachable` | yes | |
| AUTH | 535 | `account-unavailable` once the deadline passes; until then as "no credential" | not with the same secret | reported to the credential layer (03, 9) |
| AUTH | 454 | `provider-unreachable` | yes | |
| MAIL FROM, or delayed to RCPT TO | 553 5.7.1 "not owned by user" (Postfix); other 5.7.x sender refusals | `sender-denied` | no | verdict `Denied`, list read again, audit record |
| MAIL FROM | 552 or 5.3.4 for the declared size | `message-too-large` | no | |
| MAIL FROM | 501, 5.1.7, 5.1.8 | `sender-invalid` | no | |
| RCPT TO | 5xx about a recipient (5.1.x, relay denied, blocked) | `recipient-refused` with the addresses | no | nothing sent |
| RCPT TO | 452 or 5.5.3 | `too-many-recipients` | no | |
| before data | other 4xx | `provider-busy` | yes | |
| end of data | 4xx with a rate-limit text (Rspamd soft reject; code unverified) | `rate-limited` | yes, from 1 minute | |
| end of data | other 4xx | `provider-busy` | yes | |
| end of data | 552, 5.3.4 | `message-too-large` | no | |
| end of data | other 5xx (content, policy, virus) | `message-refused` | no | |
| after data started | no reply | `send-outcome-unknown` | never | choices of 8.9, audit record |
| Sent copy | over quota | `sent-copy-not-saved`, cause `over-quota` | no | spool kept |
| Sent copy | no right, folder missing, connection | `sent-copy-not-saved` | for connection faults | fallback folder, spool kept |
| Graph (R3) | 403 `ErrorSendAsDenied` | `sender-denied` | no | verdict `Denied` |

## 11. Capability state

`Coverage` says whether a known grant covers a sender; `Capability` records what the server did (D-21). Both exist per identity; `SenderCheck` holds the same per concrete address.

| State | Meaning | Set by | Effect |
|---|---|---|---|
| `Unknown` | No evidence. | Identities saved after an inconclusive probe; Graph aliases and declared addresses; configured patterns not yet used. | Usable; shown as "not verified". |
| `Confirmed` | The server allows the sender. | Evidence `Discovery` (listed mailcow grant other than a catch-all, Graph primary address), `Probe` (5.3), `Send` (a submission was accepted), `SentCopy` (the Graph copy shows the address unchanged). | Usable. |
| `Rewritten` | The server accepts the message and replaces the From address; `RewrittenTo` holds the address used. | Graph Sent Items comparison (R3). | Usable with a warning; never selected automatically. |
| `Denied` | The server refused the sender. | `Denied` probe; `sender-denied` on a real send; Graph `ErrorSendAsDenied`. | Not usable; left only through a new positive check. |

Evidence is replaced only by stronger or newer evidence: `Send` and `SentCopy` over `Probe` over `Discovery`. A refusal always wins.

This document owns the meaning of the capability flags of the group `send` (05, 5.2):

| Flag | True or value |
|---|---|
| `freeFormFrom` | A From address may be typed and is checked (6.2). On `mailcow` always, unless `Identities:AllowFreeFormFrom` is off |
| `wildcardIdentities`, `userDefinedIdentities` | A wildcard identity, or any own identity, can be created. R1 on `mailcow`: both follow `freeFormFrom` |
| `displayNameLocked` | Off in R1; an operator switch for it is after R1 |
| `senderProbe` | The back end can be asked without sending: `mailcow` always, `imap` with the probe enabled, `graph` never |
| `undoSend` | On in R1 |
| `sendLater` | Off in R1 (8.4) |
| `sentCopyByServer` | `graph`; `imap` back ends declared so |
| `maxMessageBytes`, `maxRecipients` | The smaller of cowlook's limit and what the server announces (04, 4) |
| `maxAttachmentBytes`, `maxIdentities` | From `Hosting:MaxUploadSize` and the message limit; 50 |

## 12. Audit and abuse safeguards

### 12.1 Audit records

A domain-wide grant lets a user write as every colleague, and mailcow removes the login from outgoing headers (R03 F13). Every send whose From is not the mailbox's own address is therefore written to the append-only audit log (D-21, D-53), in the transaction that changes the stage.

| Event | Written when |
|---|---|
| `send.accepted` | Stage becomes `Submitted`. |
| `send.unknown`, `send.resolved` | Stage becomes `Unknown`; the later decision. |
| `send.denied` | The server refused the sender. |
| `send.blocked` | cowlook refused: `denied` by 6.2, enforcement unavailable, limit exceeded. |
| `identity.created`, `identity.changed`, `identity.deleted` (**today** not written) | A user-defined or wildcard identity changed. |

```json
{
  "time": "2026-12-26T09:15:11.482Z",
  "event": "send.accepted",
  "backEnd": "mailcow",
  "account": "anna@example.com",
  "from": "returns-2026@shop.example.com",
  "fromName": "Example Shop",
  "grant": { "kind": "domain", "pattern": "*@shop.example.com", "source": "acl" },
  "enforcedBy": "server",
  "senderHeader": false,
  "messageId": "<5f2c9a6e1b7d4c0e8a3b@shop.example.com>",
  "recipientCount": 3,
  "sizeBytes": 48211,
  "operationId": "0193f0c4-6f2e-7c1a-9b1d-3a5e8f0c2b11",
  "serverReply": "250 2.0.0 Ok: queued as 4Zk3Xq1yTzz9",
  "clientAddress": "203.0.113.7",
  "sessionHash": "sha256:9c1f..."
}
```

`grant` is null when no known grant covered the address and the server decided. `enforcedBy` is `none` for a send under the opt-in of 5.7. The record holds no subject, body, attachment name or recipient address; Message-ID and queue id link it to the Postfix log, which has the recipients. The record is mirrored to the structured log; reading and retention (180 days, Q23): 12, 7.6. A session that an administrator opened with mailcow's "login as" cannot be told apart from the user's own (D-10, Q31), so the record names the mailbox.

### 12.2 Safeguards and operator switches

R1 has three switches, per back end, in the configuration file only (REQ-AUTH-03): `Identities:AllowFreeFormFrom` (default on), `Identities:WhenServerDoesNotEnforce` (default `Refuse`) and `Identities:SenderHeader` (default off). Everything else below is fixed until somebody needs a switch (D-115).

| Risk | Safeguard |
|---|---|
| cowlook allows more than the server | Submission is always authenticated as the mailbox; cowlook grants nothing itself; enforcement check (5.7) |
| Header forgery or injection | Server-built headers, one From mailbox, envelope sender equal to From, control characters rejected (3.2, 9.1) |
| Writing as a colleague under a domain-wide grant | Audit record; To and Cc addresses are never selected automatically (7) |
| Unsigned mail from foreign domains | Warning `domain-not-hosted` |
| Probing as oracle or load | Budget and concurrency limit (5.6) |
| Bulk sending from a hijacked session | Limits on sends (30 per minute) and on recipients (500 per hour) per account, beside mailcow's own limits, which are off by default. Exceeding returns `rate-limited` with a retry time and writes `send.blocked` |
| Misleading display names | Bidirectional controls removed. Display-name spoofing cannot be excluded on any mail system |

## 13. In-stack variant (on demand, D-118; WP-590)

Nothing here is built before the pilot or the owner asks for the variant.

**Submission.** cowlook would use mailcow's internal port 588 with STARTTLS and either impersonation or an app password. That port skips the sender check for logins whose name ends in `@mailcow.local`, the form of mailcow's own master user. cowlook's own master user therefore has a name outside that domain (D-87). Which login name Postfix sees for an impersonated session is open (G3): if it sees the plain mailbox name, impersonation is used and the probe is valid; if it sees the master login, it refuses every sender, and the credential for submission becomes an app password.

**Import of signatures from SOGo (today, side-by-side).** Whoever asks for it gets the signatures of their SOGo identities; where they come from is in document 02, 5.3a. Each becomes a signature of the account named `SOGo: <address>`, cleaned like any other, and pictures inside the text become pictures of the library. If cowlook has a sender with that address, it gets the signature, the name and the reply address, but only where nothing is set yet, and with new messages and answers as SOGo did it. Identities that existed in SOGo only to make an address selectable are not needed any more and are not made.

**Import of identities in-stack.** cowlook does not read SOGo's database side-by-side. In-stack, with the read-only database account, one import runs at the first sign-in (reader: 09, 5.9): `email`, `fullName`, `replyTo`, `signature` and `isDefault` of each SOGo identity become an identity with origin `Imported` and a library signature; an address equal to a system identity is merged into it; text is cleaned by 6.1 and sanitised. Entries start as `Pending` and are checked at first use. cowlook never writes to SOGo and never reads third-party passwords, S/MIME keys or delegation lists stored there.

## 14. Meeting organisers (R1.2)

SOGo decides who may organise a meeting on its calendars (D-26). It knows the mailbox address, the aliases visible to SOGo, alias-domain addresses and external sender addresses, but no catch-all or domain-wide permissions. It rewrites every organiser address it knows to the user's **default** SOGo identity, normally the mailbox address; for an address it does not know it does no scheduling at all (read from source; G4). Consequences (D-21, D-26):

1. `IIdentityService.GetOrganizerAddressesAsync` returns per account the addresses of usable fixed identities that are also in the organiser set the calendar back end reports (`organizerAddresses`; 09, 10.7). **On a SOGo calendar this is one address**; an alias cannot organise.
2. An attendee may *answer* with any address SOGo knows, so an invitation sent to an alias is answered from that alias.
3. Wildcard identities, remembered addresses and typed addresses are never organiser or reply addresses.
4. Invitation mail that cowlook sends in the `client` scheduling mode (D-27) goes through the pipeline of section 8 with an identity from these sets; another sender is refused before enqueue with `organizer-not-allowed`.
5. On Graph accounts the organiser is the mailbox's primary address (R3).

## 15. Test matrix for spike G6

G6 runs on a real mailcow with two hosted domains, one alias domain, one domain that is not hosted (with and without an imported DKIM key), a mailbox group, and one mailbox per grant situation. Login: a temporary app password on port 465, from a container on the mailcow host **and** from another host; a few rows on port 587 as cross-check. (Port 588 belongs to WP-590.) "Expected" is the prediction from source reading (R03 section 2.2).

**Part A: sender cases.**

| # | MAIL FROM used by login U | Expected |
|---|---|---|
| 1 | U's own address | accepted |
| 2 | Alias with U as only target, active, sender flag on | accepted |
| 3 | Shared alias with U among the targets | accepted |
| 4 | Alias of U with the sender flag off; the same while another mailbox owns a catch-all of the domain | refused for U; accepted for the catch-all owner |
| 5 | Inactive alias of U | refused |
| 6 | U's local part at an alias domain of U's domain | accepted |
| 7 | An alias name of U at the alias domain | refused |
| 8 | Sender ACL entry: address of another mailbox | accepted |
| 9 | The address of row 8 at an alias domain of its domain | accepted |
| 10 | Sender ACL `@domain`: random local part; existing mailbox of the domain; address at an alias domain of it | accepted three times |
| 11 | Sender ACL `*`: another hosted domain; a domain not hosted; a name under `.invalid` | accepted three times |
| 12 | External sender entry: address; whole domain | accepted; signed only with an imported key |
| 13 | Send-as entry of a mailbox group U belongs to | accepted |
| 14 | U is catch-all target: unassigned address; address with its own entry owned by another mailbox | accepted; refused (the documentation claims no right at all) |
| 15 | `u+tag@domain`: without broad grants on the server; while another mailbox holds a catch-all or `@domain` for the domain; while another mailbox holds `*` | accepted; refused; refused (D-83) |
| 16 | Time-limited alias of U | refused |
| 17 | Foreign address without any grant; a name under `.invalid` without any grant | refused with 553 |
| 18 | Upper-case and mixed-case variants of rows 1 and 2; an IDN domain as A-label | accepted |
| 19 | Row 17 **without** authentication, from the mailcow host and from another host | accepted; refused. Shows why the probe must authenticate |
| 20 | Row 17 with the sender check switched off in Postfix, `.invalid` included | accepted: the control address of 5.7 detects it |
| 21 | The address of rows 8, 10 and 11 typed by hand in SOGo's compose window | Send stays disabled |

To record for every row:

1. The login name Postfix logs; reply code, enhanced code and text at `MAIL FROM`, at `RCPT TO` and at the end of data of a real send.
2. The probe's verdict and whether it equals the outcome of the real send; its duration; whether it touches Rspamd or the ban service.
3. Whether the list of 4.2 predicts the outcome, and which rows it misses (expected: 12, and aliases of other domains).
4. On the delivered message: DKIM signing domain, DMARC result at an external receiver, first Received line, any header revealing the login, the domain-wide footer.
5. Additional cases: a mailbox with SMTP access switched off (expected: the app password still sends, Q28); a mailbox with a second factor; sending within five minutes after the app password was deleted; an exceeded per-mailbox rate limit; a message above the size limit; one refused recipient among several; an append to a full mailbox.

**Part B: delivery headers (input of section 7).** Deliver one message each to the mailbox address, an alias, a shared alias, an address matched by a catch-all, an alias-domain address, a plus address, a group address, the mailbox as blind-copy recipient, and through a Sieve redirect from another mailbox; copy one in over IMAP from another server. Record presence, order and values of `X-Original-To` and `Delivered-To` as fetched over IMAP.

## 16. Dependencies on neighbouring documents

| Document | What this design relies on |
|---|---|
| 03 | Credential per purpose (2.4); the broker's answer about sender permissions (4.6); an app password that is kept while a send is pending (8.2) |
| 04 | Transport and probe (3.3, 6.7); activation for a due send (8.1); delivery headers and draft marker with the metadata (8.5); streaming of parts (9.2); append with the new UID and search by Message-ID (10.3); the draft's copy (10.4) |
| 09 | The organiser set of a calendar back end (10.7) |
| 10 | Sanitiser for outgoing HTML and signatures |
| `ui-03`, `ui-04` | From field, sender-check feedback, signature insertion, undo toast, Outbox, warning at sign-out, settings pages |

## 17. Acceptance criteria

1. On the mailcow test rig, with default configuration, a mailbox with a sender permission for a whole domain types an address of that domain that was never configured anywhere, and sends. The delivered message carries that address in From and as envelope sender. The same works for an **external** sender address and for a **catch-all** owner. A mailbox without the permission sees the refusal in compose, before sending, and no message leaves (product criterion 5).
2. A capture of every submission in the integration tests shows an authenticated session, an envelope sender equal to the From address, exactly one From mailbox and no Bcc header. The Sent copy contains the Bcc header and is otherwise byte-identical to the transmitted message.
3. Against a server that offers no authentication or refuses it, no message is transmitted and no probe gives a verdict, also when the server would accept the client's network.
4. A probe trace never contains `DATA`; after a refused probe the server's queue is empty; at most two candidates are sent per connection.
5. The server process has no access to mailcow's administration API; the broker's answer contains no entry of another mailbox.
6. With the broker stopped or an API answer changed, sending is untouched: listed grants are marked stale and typed addresses are still checked.
7. Against a server that accepts every sender: the own address, an alias and an address of a listed domain can be sent from; another address is refused with `sender-enforcement-unavailable`; with the opt-in it is sent and audited with `enforcedBy: "none"`. No database is involved.
8. Stopping the process at every row of the table in 8.2 and restarting never produces a second submission. A first attempt that ended with a 4xx reply after its message data, followed by a second one stopped before its message data, is retried and not reported as unknown.
9. A forward whose original lies on a mail server that is down for five minutes is sent afterwards; a forward whose original was deleted meanwhile fails with the names of the missing files, and nothing is sent.
10. A Sent append that fails permanently ends in `Done` with `sent-copy-not-saved` and without a second submission; a repeated append after a lost reply creates no second copy; a later retry of the copy removes the warning.
11. A cancel within the undo interval restores the draft unchanged and opens no SMTP connection; a cancel after submission started is refused.
12. The user sends while the mail server is down, signs out and closes the browser. When the server returns within 24 hours, the message leaves without any session, and the app password is deleted afterwards. When it does not return, the message is in Drafts at the next sign-in, marked "Not sent" with the reason, and the app password is gone.
13. A fixture table (own sent message; alias; catch-all delivery with and without permission; foreign alias; plus address; blind copy; message copied in from another server; Any grant; probe not possible) yields the sender, the suggestion and the reason of section 7 for every row.
14. A user can type and send from a hundred different new addresses in one day. The 31st check within ten minutes answers `unknown`, and the message can still be sent.
15. A wildcard identity cannot be made default. An identity saved while the mail server is down exists as `Pending` and can be used.
16. Every accepted, unknown or refused send from an address other than the mailbox's own has exactly one audit record with the fields of 12.1 and without subject, body or recipient addresses.
17. Sending a 90 MiB message raises managed memory by less than 32 MiB.
18. Carriage return or line feed in a display name, subject, address or reply-to is refused and never reaches a header.
19. With `Identities:AllowFreeFormFrom` off, the sender check and the enqueue refuse a typed address and the capability flag `freeFormFrom` is off.
20. No mail-server credential and no server reply containing one reaches the browser (product criterion 7).
21. A plus-tagged sender is never preselected and is usable only after the probe accepted it.
22. R1.2: the calendar module is offered no wildcard, remembered or typed address as organiser, and on SOGo no alias.
23. R3: sending from an alias in a tenant without alias sending ends with capability `Rewritten` and the primary address in `RewrittenTo`.

## 18. Needs from the API

Document 05 owns the endpoints and names.

| # | Need | Served by |
|---|---|---|
| 1, 2, 4, 5 | Identities; sender grants with discovery state and enforcement; remembered addresses with display name; signatures | 05, 5.3 |
| 3 | Sender check | `senders/actions/check` |
| 6 | Reply seed with sender, reason, suggestions, signature, and `addressToCheck` (section 7, rule 4); sender fields of a draft; its `mailboxCopy` with the `messageId` of the copy | 05, 5.8 |
| 7 | Send operations with undo, decisions for an unknown outcome, retry of the copy, download of the kept message | 05, 5.9 |
| 8 | Problem codes of section 10 | 05, 3.10 |
| 9, 10 | Capability flags; organiser addresses | 05, 5.2 |
| 11 | Attachment upload | 05, 5.7 |
| 12 | Settings: undo interval, show From, always use the default identity | 05, 5.13; `ui-04` |
| 13 | State types `identity`, `signature`, `senderGrant`, `outbox`, `draft` (D-107) | 05, 6.1 |

## 19. Needs from storage

Document 06 owns the tables.

| # | Need | R1 |
|---|---|---|
| 1 | Grants with time and staleness; enforcement state per back end; sender verdicts | rebuildable, memory is enough |
| 2, 3 | Identities (unique pattern, at most one default); remembered addresses with display name | durable |
| 4 | Signatures and the two defaults | durable |
| 5, 7 | Send operation with stage, frozen sender, deadline, number of attempts, data-started time **of the current attempt**, data of the transport, spool reference with size and hash, Sent-copy state; draft lock | durable |
| 6 | Spool, part of the backup set | durable |
| 8 | Audit log with an index on the From address | durable |
| 9 | Delivery headers, match key of the From address, lookup by Message-ID; the draft's link to its copy (04, 17) | cache; the link with the draft |
| 10 | Import marker | in-stack only |
| 11 | Counters for probes and send rate | memory |

## 20. Configuration needs

Document 12 owns the keys. R1 needs:

| # | Need | Keys |
|---|---|---|
| 1, 8, 11 | Submission endpoint and trust anchor | `Smtp:*` |
| 5, 13 | Sender policy | `Identities:AllowFreeFormFrom`, `Identities:WhenServerDoesNotEnforce`, `Identities:SenderHeader` |
| 12 | Audit | `Retention:AuditLogAge` |

Not needed: a limit on new typed addresses per day, a switch for catch-all owners (section 7 covers them), probe budgets. The other needs of the numbered list in 12, section 10, are constants in R1 (probe, discovery interval, undo, retry times, retention of spool and operation records) or belong to later releases: database account (3), patterns for `imap` (4, 6), work while signed out (9), SOGo import (14), Graph (15).

## 21. Open issues

| # | Issue | Settled by |
|---|---|---|
| 1 | Delivery headers per path (part B of section 15). Of part A, G6 has run 40 cells; aliases that are shared, inactive or in an alias domain, groups and external entries are open. | G5, G6 |
| 2 | Cost of the alias route on domains with several thousand aliases. mailcow reads them one by one. If it is too slow, large sites do without the list; typing works without it. | G6, G8 |

Questions for the product owner that touch this document, with their defaults in `../plan/06-open-questions.md`: Q12 (work while signed out, hence send-later), Q16 (`Sender` header), Q17 (catch-all owners), Q23 (audit log), Q28 (switched-off SMTP access), Q31 ("login as").
