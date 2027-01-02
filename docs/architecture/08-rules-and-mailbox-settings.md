# 08 - Rules and mailbox settings

> cowlook | architecture | 2026-12-28 | status: draft v2, reduced to the scope of R1; R1.1 is built

### State of the implementation, 2026-12-28 (WP-301 to WP-306)

Rules, automatic replies and forwarding work from the settings page down to ManageSieve, tested with the light Dovecot and in parts with
mailcow (G7, `../plan/03-spikes.md`). A line that begins with **Today** says how the build differs from the section around it. Missing: `Features:Rules`, the
notice in the mail view, `folders/{folderId}/usage`, and what G7 has not covered.

This document specifies the server side of mail rules, automatic replies and forwarding: one provider-neutral model, its realisation as a Sieve script managed over ManageSieve, and its mapping to Microsoft Graph. It applies D-22 in the simplified form of D-109. What R1 contains is fixed in `../plan/00-r1-core.md`. Everything here belongs to delivery **R1.1** unless a section, row or option says "after R1", R2 or R3.

Not specified here, with the owning document: HTTP endpoints (`05-unified-api.md`), tables (`06-data-model-and-storage.md`), configuration keys (`12-configuration-and-operations.md`), credentials (`03-authentication-and-sessions.md`), folder events (`04-providers-and-mail-sync.md`), sender grants and the user's addresses (`07-identities-and-sending.md`), the Graph client (`13-microsoft-graph-provider.md`), the settings pages (`../specs/ui-04-settings-rules-and-view.md`).

Statements about Dovecot, Pigeonhole, mailcow, SOGo and Microsoft Graph come from reading source code and documentation (R04, R05, R07, R09, RFC 6609). G3 and G7 have executed most of what R1.1 depends on; what the text still calls "unverified" nobody has tried.

## 1. Requirements covered

| Requirement | Where in this document |
|---|---|
| REQ-UI-03 rules: view, create, edit, order, enable or disable, delete | server side in 3, 4, 6, 7, 9 |
| REQ-IMP-10 automatic reply and forwarding | 11.1, 11.2 |
| REQ-IMP-11 SOGo parity: filters, vacation, forward | 10, 11 |
| REQ-IMP-12 roll back to SOGo | 10.3 |
| REQ-DEP-01 works on mailcow with no other server | 6, 10, 14 |
| REQ-ARCH-02, REQ-ARCH-03 middleman, one API for all back-end types | 3, 5 |
| REQ-CONN-01 ManageSieve where available; REQ-CONN-02 Microsoft accounts | 8, 5 |
| REQ-AUTH-01, REQ-AUTH-02, REQ-AUTH-03 | 8.3; 13.3, 18 |
| REQ-IMP-13 operations basics: audit, limits, tests | 9.5, 13.2, 14 |

| Feature | Release |
|---|---|
| Rule model, generator and reader of cowlook's own script, ManageSieve client, conflict detection, one previous version | R1.1 |
| Keeping the script that was active before, shown as text, with a switch | R1.1 |
| Automatic replies in plain text, with another text or none for outside senders; forwarding | R1.1 |
| Regeneration after a renamed folder or a changed alias | R1.1 |
| Options beyond Outlook's (operators, "not", reject), further conditions and actions marked in section 3 | after R1 (Q39) |
| Automatic replies as HTML | **today** built, without pictures (11.1) |
| Additional addresses kept by the user | after R1 |
| Blocked and safe senders (11.3) | after R1 (D-114) |
| "Run rule now" (12) | **today** built |
| `imap` back ends with ManageSieve | R2 |
| Microsoft Graph rules and automatic replies (5, 11.4) | R3 |
| Parsing scripts of other programs, raw blocks, a script editor, a longer version history | not planned (D-109) |
| Rules executed by cowlook for accounts with neither ManageSieve nor Graph | not planned (D-22) |

## 2. Components, interfaces and states

### 2.1 Where the code lives

| Component | Project (D-54) |
|---|---|
| Wire types of the model, capability flags, problem codes | `Cowlook.Contracts` |
| Domain model, validation, `IRuleProvider`, `IMailboxSettingsProvider` | `Cowlook.Core/Rules` |
| `MailboxFilterService` (version check, previous version, audit, regeneration) and `FilterWatcher` (looks every 15 minutes, follows folders) | `Cowlook.Server/Services/Rules` |
| Generator, reader, ManageSieve client, `SieveFilterProvider` | `Cowlook.Providers.Sieve` |
| mailcow profile values: guard header, recipient delimiter. Junk and Trash are the folders with these roles | `Cowlook.Core/Rules`, `FilterContextReader` |
| `GraphRuleProvider`, `GraphMailboxSettingsProvider` (R3) | `Cowlook.Providers.Graph` |

`Cowlook.Providers.Sieve` references no other library. Every call of the interfaces below also takes the `FilterContext`, the reading ones included, because warnings
depend on it.

```csharp
// Cowlook.Core. One instance per account whose back end has server-side rules.
public interface IRuleProvider
{
    RuleCapabilities Capabilities { get; }
    Task<FilterSnapshot> ReadAsync(CancellationToken ct);                         // always asks the back end
    // The whole rule set, including the switch of the previous script (6.5).
    Task<FilterSnapshot> ReplaceRulesAsync(RuleSet rules, string expectedRevision, FilterContext ctx, CancellationToken ct);

    // Makes cowlook's script the active one: first take-over, later take-over, activation after it was switched off.
    Task<FilterSnapshot> ActivateAsync(ActivationRequest request, FilterContext ctx, CancellationToken ct);
    // Replaces a script that was changed by another program, or returns to the previous version (9.4).
    Task<FilterSnapshot> RestoreAsync(RestoreSource source, string expectedRevision, FilterContext ctx, CancellationToken ct);
    Task<FilterSnapshot> ReleaseAsync(string expectedRevision, CancellationToken ct);              // 10.3
}

public interface IMailboxSettingsProvider   // automatic replies, forwarding; sender lists after R1
{
    MailboxSettingsCapabilities Capabilities { get; }
    Task<FilterSnapshot> ApplyAsync(MailboxSettingsChange change, string expectedRevision,
                                    FilterContext ctx, CancellationToken ct);
}

// ExpectedActiveScript: name and revision of the script the user was shown; null when none is active.
// IncludePrevious: keep that script running; null leaves the setting of an existing cowlook script unchanged.
public sealed record ActivationRequest(ScriptRef? ExpectedActiveScript, bool? IncludePrevious);
```

- `FilterSnapshot`: revision, state, rules, automatic reply, forwarding, previous script (name, text, included or not, missing or not, findings of 10.2), warnings, and the list of addresses mail is redirected to (9.5).
- `FilterContext`: what generation needs from other parts of the system: folder path by id, Junk and Trash paths, the user's own addresses (6.4), name and address of the primary identity, the redirect policy.

On a Sieve back end one class implements both interfaces over one script and one revision. On Graph the two are independent.

### 2.2 States on a Sieve back end

ManageSieve allows several stored scripts and at most one active script (RFC 5804 section 1.4). cowlook writes the script named `cowlook` and no other (D-22).

| State | When | What cowlook does |
|---|---|---|
| `empty` | No script is active and there is no `cowlook`. | Shows empty lists. The first save creates and activates the script without a question (D-72). |
| `foreignActive` | A script of another program is active (`sogo`, `roundcube`, a hand-written one) and there is no `cowlook`. | Shows that script as text. A save is refused with `rules/foreign-active-script` until the user confirmed the take-over (10). |
| `managed` | `cowlook` is active and genuine (7.1). | Normal operation. |
| `managedInactive` | `cowlook` exists, but another script or none is active. | Shows cowlook's rules read-only with a warning that they do not run; offers "Activate again". |
| `modifiedExternally` | `cowlook` is active, but its code is not what cowlook wrote. | Shows the text read-only and offers to restore cowlook's version (9.4). Every other write is refused with `rules/modified-externally`. |
| `unavailable` | ManageSieve cannot be reached or refuses the login. | Serves the last read snapshot, marked stale and read-only. |

Graph accounts are always `managed`.

## 3. Unified rule model

### 3.1 Shape

```json
{
  "accountId": "0193e39f-11aa-7c05-b1f0-3d2a9e7c4410",
  "scriptRevision": "sha256:9f2c41d0…",
  "backend": { "kind": "sieve", "state": "managed", "scriptName": "cowlook", "activeScriptName": "cowlook" },
  "items": [
    { "kind": "rule",
      "id": "0193e3a2-7c1e-7b4f-9a55-2f6c1d0e8b11",
      "name": "Newsletters",
      "enabled": true,
      "match": "all",
      "conditions": [
        { "type": "from", "addresses": ["news@example.org"] },
        { "type": "subject", "op": "contains", "values": ["[list]", "digest"] },
        { "type": "size", "minBytes": 102400 } ],
      "exceptions": [ { "type": "recipientIsMe", "scope": "to" } ],
      "actions": [
        { "type": "markAsRead" },
        { "type": "moveToFolder", "folderId": "0193e2b0-…", "folderPath": "Newsletters" } ],
      "stopProcessing": true,
      "state": { "editable": true, "hasError": false, "warnings": [] } } ],
  "previousScript": { "name": "sogo", "isIncluded": true, "isMissing": false, "findings": ["redirect"] },
  "warnings": []
}
```

**Today** a rule has `warnings` directly and neither `kind` nor `state`, conditions have no `op`, and the set also has `abilities` (3.5).

- Items are ordered; the order is the execution order. Ids are server-assigned (D-24) and stable across edits and reordering. `kind` is always `rule` in R1.
- Several `values` inside one condition are alternatives. `match` is `all` or `any` and applies to `conditions`; a rule does not apply when any entry of `exceptions` matches (Outlook's semantics, R07).
- `stopProcessing` ends the evaluation of all later rules **and of the previous script**. It is on for a new rule, as in Outlook.
- `state.warnings` of a rule uses the codes `missing-folder`, `policy-violation`, `unsupported-on-server` and `provider-error`; `warnings` of the set uses `regeneration-pending` (13.1) and `two-replies` (10.4).
- `providerData` (not shown) carries the raw provider object of Graph rules (section 5).
- Conditions and actions are records with `type` as JSON discriminator, serialised through the source-generated context.

### 3.2 Catalogue of conditions

Ids are stable and never reused.

| Id | Parameters | R1.1 | Outlook option |
|---|---|---|---|
| `from` | `addresses[]` (exact) | yes | From |
| `to` | `addresses[]`; matches To and Cc | yes | To |
| `subject` | `values[]` | yes | Subject includes |
| `senderAddress` | `values[]` | yes | Sender address includes |
| `recipientAddress` | `values[]` | yes | Recipient address includes |
| `hasAttachment` | none | yes | Has attachment |
| `size` | `minBytes`, `maxBytes` (inclusive; at least one) | yes | Message size at least, at most |
| `all` | none; must be the only condition | yes | Apply to all messages |
| `recipientIsMe` | `scope`: `to`, `cc`, `toOrCc`, `notTo`, `only` | yes | I'm on the To line; on the Cc line; and so on |
| `subjectOrBody`, `body` | `values[]` | yes | Subject or body includes; Message body includes |
| `header` | `name` (null means any header, Graph only), `values[]` | yes | Message header includes |
| `importance` | `value`: `low`, `normal`, `high` | after R1 | Importance |
| `sensitivity` | `value`: `normal`, `personal`, `private`, `confidential` | after R1 | Sensitivity |
| `flag` | `value`: `any`, `call`, `doNotForward`, `followUp`, `fyi`, `forward`, `noResponseNecessary`, `read`, `reply`, `replyToAll`, `review` | after R1 | Flag |
| `messageType` | `value`: `automaticReply`, `automaticForward`, `meetingRequest`, `meetingResponse`, `nonDeliveryReport`, `readReceipt`, `signed`, `encrypted`, `approvalRequest`, `permissionControlled`, `voicemail` | after R1 | Type |
| `received` | `after`, `before` (instants) | after R1 | Received after, before |
| `category` | `categoryIds[]` | R3 | exists in Graph only |

Parameters after R1, all beyond Outlook's dialog (Q39): `op` with `is`, `matches` or `regex` besides `contains`; `negate`; `caseSensitive`; To only or Cc only for `to` and `recipientAddress`. The catalogue covers the predicates of Graph's message rule (5.1).

### 3.3 Catalogue of actions

| Id | Parameters | R1.1 | Outlook option | Group |
|---|---|---|---|---|
| `markAsRead` | none | yes | Mark as read | mark |
| `copyToFolder` | `folderId` | yes | Copy to | copy |
| `moveToFolder` | `folderId` | yes | Move to | final |
| `delete` | none | yes | Delete | final |
| `flag` | none | yes | Flag message | mark |
| `pin` | none | after R1 | Pin to top | mark |
| `redirectTo` | `recipients[]` | yes | Redirect to | route |
| `markAsJunk` | none | yes | Mark as Junk | final |
| `permanentDelete` | none | after R1 | Permanent delete | final |
| `clearFlag`, `markImportance` | none; `value` | after R1 | Clear flag; Mark with importance | mark |
| `categorize` | `category`, the keyword of one category; several actions for several | **today** | Categorize | mark |
| `clearCategories` | none | after R1 | Clear categories | mark |
| `addKeyword`, `reject`, `keep` | `keyword`; `reason`; none | after R1 (Q39) | none | mark; final; final |
| `forwardTo`, `forwardAsAttachmentTo` | `recipients[]` | R3, Graph only | Forward to; Forward as attachment | route |

`redirectTo` keeps the message in the mailbox, as in Outlook. Not modelled: "Display desktop alert" and "Play a sound" (no back end can run them), "Complete flag" (no equivalent in IMAP or Graph v1.0).

### 3.4 Normalisation and validation

The server normalises every rule before it is stored and returns the normalised form.

1. Actions are ordered by group: mark, copy, route, final. Inside a group the user's order is kept; duplicates are merged.
2. At most one final action. `moveToFolder` to the Trash folder becomes `delete`, to the Junk folder `markAsJunk`.
3. Addresses are canonicalised with the rules of document 07. Empty values and duplicates are removed.
4. Required: a name of 1 to 255 characters without line breaks, at least one condition, at least one action. Values contain no NUL and no line breaks.
5. Every condition and action must be allowed by the account's capability flags; folders must exist; a folder of somebody else is a target only with the right to post (**today**, see below); recipients must pass the redirect policy (13.3); the limits of 13.2 hold.

Violations produce `rules/validation` with one entry per defect: item id, JSON pointer inside the item, reason code.

6. A defect that is there already does not block other changes: a missing folder or a target that is no longer allowed is refused only where a rule
   gains it or is switched on.
7. `all` cannot be an exception.

**Folders of other people (today).** A filter runs at delivery, and there RFC 4314 has a right of its own: `p`, to post. Tried with Dovecot: with `i`, which is enough for moving by hand, the message stays in the inbox and nobody hears of it. So `FilterContextReader.MayDeliver` asks for `p`, and `FolderSummary.CanDeliver` tells the client, which shows all other folders but does not let them be chosen. Of cowlook's own steps of sharing only "Everything, sharing too" has it. When the owner takes the right back, the mail server leaves the message in the inbox, and the rule is shown with a folder that is missing.

### 3.5 Capability flags

**Today** the account only says `rules: true`. The details are lists of usable conditions and actions with their limits in the rule set (`abilities`), and a few
yes and no in the two settings documents (05, 5.11 and 5.12). They are empty until the server was asked for the first time.

Every account exposes this object among its capability flags (D-14). It is computed, never configured by the user. The example is the expected result for mailcow in R1.1 (extension list from R04 and R07; captured by G5).

```json
{
  "rules": {
    "supported": true, "backend": "sieve", "state": "managed",
    "matchAny": true, "negate": false, "caseSensitive": false, "operators": ["contains"],
    "conditions": {
      "from": true, "to": true, "recipientFields": false, "recipientIsMe": true,
      "subject": true, "body": true, "subjectOrBody": true,
      "senderAddress": true, "recipientAddress": true,
      "header": { "named": true, "anyName": false },
      "importance": false, "sensitivity": false, "flag": [], "messageType": [],
      "hasAttachment": "heuristic", "size": true, "received": false, "category": false },
    "actions": {
      "markAsRead": true, "flag": true, "copyToFolder": true, "moveToFolder": true, "delete": true, "markAsJunk": true,
      "redirectTo": { "maxRecipients": 10, "allowedDomains": null },
      "forwardTo": false, "forwardAsAttachmentTo": false },
    "previousScript": true, "previousVersion": true, "takeOver": true, "runNow": "none",
    "limits": { "maxRules": 500, "maxScriptBytes": 1048576, "maxRedirectsPerDelivery": 100 } },
  "autoReply": { "supported": true, "schedule": true, "externalMessage": true,
                 "externalAudience": ["none", "all"], "html": false, "subject": true, "replyInterval": true },
  "forwarding": { "supported": true, "keepCopy": true, "maxAddresses": 10, "allowedDomains": null },
  "senderLists": { "blocked": false, "safe": false }
}
```

| Back end | How the flags are computed |
|---|---|
| Sieve | From the `SIEVE`, `MAXREDIRECTS` and `VERSION` capabilities after login, the profile and the operator policy. An entry is on when it is built (3.2, 3.3) and all extensions of its row in section 4 are announced. `autoReply` needs `vacation`, its schedule `date` and `relational`, its external message `envelope`; `previousScript` needs `include`. |
| Graph (R3) | Fixed table of section 5. |
| `imap` without ManageSieve (R2) | `supported` is false everywhere; the pages are not shown (D-22). |

## 4. Mapping to Sieve

"Extension" names what must appear in `require` and therefore in the server's capability list. Pigeonhole 0.5.21 as configured by mailcow announces all extensions used here (R04, R07; confirmed by G5).

### 4.1 Conditions

| Condition | Test | Extension | Caveat |
|---|---|---|---|
| `from` | `address :is :all "from" [a, …]` | none | Compares the address only, not the display name. |
| `to` | `address :is :all ["to", "cc"] [a, …]` | none | Bcc recipients are invisible to Sieve. |
| `senderAddress` | `address :contains :all "from" [v, …]` | none | |
| `recipientAddress` | `address :contains :all ["to", "cc"] [v, …]` | none | |
| `recipientIsMe` `to` / `cc` | `string :is "${cl_me_to}" "1"` / `"${cl_me_cc}"` | `variables` | The variables are set once at the top (6.4), so rules contain no address list. |
| `recipientIsMe` `toOrCc`, `notTo` | `anyof` of both tests; `string :is "${cl_me_to}" ""` | `variables` | |
| `recipientIsMe` `only` | `allof (string :is "${cl_me_to}" "1", address :count "eq" :comparator "i;ascii-numeric" ["to", "cc"] "1")` | `variables`, `relational`, `comparator-i;ascii-numeric` | |
| `subject` | `header :contains "subject" [v, …]` | none | Case-insensitive for ASCII letters only. |
| `body` | `body :text :contains [v, …]` | `body` | Text parts only; costly on large messages. |
| `subjectOrBody` | `anyof (header :contains "subject" [v, …], body :text :contains [v, …])` | `body` | |
| `header` | `header :contains "<name>" [v, …]` | none | "Any header" cannot be expressed. |
| `hasAttachment` | `header :mime :anychild :contains "Content-Disposition" "attachment"` | `mime` | Heuristic: misses attachments without that header, may count signatures. |
| `size` | `size :over <minBytes - 1>`, `size :under <maxBytes + 1>` | none | Sieve's size tests are strict, hence the offset by one byte. |
| `all` | `true` | none | |

After R1: `importance` tests the headers `Importance` and `X-Priority`; `sensitivity` tests the header of that name; `flag` `any` tests for `X-Message-Flag`; `messageType` tests `Auto-Submitted`, the content type `text/calendar` with its `method`, `multipart/report` with its `report-type`, or the signed and encrypted types (extension `mime`); `received` uses `currentdate` as in 11.1; `op` selects `:is`, `:matches` or `:regex`; `negate` is `not`; `caseSensitive` adds the comparator `i;octet`.

### 4.2 Actions

| Action | Command | Extension | Caveat |
|---|---|---|---|
| `markAsRead`, `flag` | `addflag "\\Seen";`, `addflag "\\Flagged";` | `imap4flags` | Flag commands precede the command that stores the message. |
| `categorize` | `addflag "<keyword>";` | `imap4flags` | **Today.** The keyword is checked as in the list of categories (a `$` if need be, then up to 40 of `a` to `z`, `0` to `9`, `_` and `-`), so nothing in it has a meaning in Sieve. Maildir keeps 26 keywords per folder in file names (R04); Dovecot keeps further ones in its index only. |
| `copyToFolder` | `fileinto :copy "<path>";` | `fileinto`, `copy` | |
| `redirectTo` | `redirect :copy "<address>";` per recipient | `copy` | Effects on envelope and DMARC: 11.2. |
| `moveToFolder` | `fileinto "<path>";` | `fileinto` | By name, UTF-8, with the server's hierarchy delimiter. No `:create`: a missing folder is reported, not re-created; Sieve then keeps the message in the Inbox, without the flags the rule has set (G7). |
| `delete`, `markAsJunk` | `fileinto "<Trash path>";`, `fileinto "<Junk path>";` | `fileinto` | Delivery into Junk does not train mailcow's spam filter (R04). |
| `stopProcessing` | `stop;` as last command | none | Ends cowlook's script and with it the previous script. mailcow's later scripts still run while the message is kept (6.3). |

**Today** the rule holds the keyword of a category and not its name. Renaming or recolouring a category changes no rule. After it was deleted the rule goes on setting the keyword, as the messages keep theirs, and the page says that the category is not in the list any more. Nothing else in the script changed with this action, so the generator has the same version, and a script from before is still cowlook's own. A cowlook from before does not know the action, and a script with it is a changed one for it.

After R1: `pin` as `addflag` with the keyword of document 04; `permanentDelete` as `discard`; `clearFlag` and `clearCategories` as `removeflag`; `addKeyword` as `addflag`; `markImportance` with `editheader`; `reject`; `keep`.

### 4.3 Rule frame

| Model | Code |
|---|---|
| one condition, no exception | `if <test> { … }` |
| `match: all` | `if allof (C1, …, Cn, not E1, …, not Em) { … }` |
| `match: any` | `if anyof (C1, …, Cn) { … }`; with exceptions `if allof (anyof (C1, …, Cn), not E1, …, not Em) { … }` |
| `all` with exceptions | `if allof (true, not E1, …, not Em) { … }` |
| disabled rule | no code; the rule exists only in the model block (6.6) |

Every rule is preceded by a line `# rule:[<name>]`, the convention Roundcube uses, so that a person who reads the script finds the rule. The line has no meaning for cowlook.

### 4.4 What Sieve cannot express

`forwardTo` and `forwardAsAttachmentTo` (Sieve cannot compose a new message; `redirectTo` is offered instead), `category` as a condition (a message has no keywords before delivery), `header` without a name, "sender is in my contacts", case-insensitive matching beyond ASCII.

## 5. Mapping to Microsoft Graph (R3)

Graph exposes rules of the Inbox as individual `messageRule` objects with create, read, update and delete; there is no reorder call and no run call. Rules and automatic replies need the delegated permission `MailboxSettings.ReadWrite` (R09).

### 5.1 Rule and conditions

| Model | Graph `messageRule` |
|---|---|
| `name`, `enabled`, position in `items` | `displayName`, `isEnabled`, `sequence` (position + 1) |
| `conditions`, `exceptions` | `conditions`, `exceptions` (both `messageRulePredicates`) |
| `stopProcessing` | `actions.stopProcessingRules` |
| `state.editable`, `state.hasError` | not `isReadOnly`, `hasError` |

| Condition | Graph predicate | Restriction |
|---|---|---|
| `from`, `to` | `fromAddresses`, `sentToAddresses` | |
| `recipientIsMe` `to`, `cc`, `toOrCc`, `notTo`, `only` | `sentToMe`, `sentCcMe`, `sentToOrCcMe`, `notSentToMe`, `sentOnlyToMe` | |
| `subject`, `body`, `subjectOrBody` | `subjectContains`, `bodyContains`, `bodyOrSubjectContains` | `contains` only |
| `senderAddress`, `recipientAddress` | `senderContains`, `recipientContains` | `contains` only |
| `header` | `headerContains` | `name` must be null |
| `importance`, `sensitivity`, `flag` | `importance`, `sensitivity`, `messageActionFlag` | all values |
| `messageType` | `isAutomaticReply`, `isAutomaticForward`, `isMeetingRequest`, `isMeetingResponse`, `isNonDeliveryReport`, `isReadReceipt`, `isSigned`, `isEncrypted`, `isApprovalRequest`, `isPermissionControlled`, `isVoicemail` | |
| `hasAttachment`, `category` | `hasAttachments`, `categories` | |
| `size` | `withinSizeRange` | kilobytes; cowlook rounds and reports the rounded value |
| `all` | no `conditions` member | |
| `received` | none | not offered |

### 5.2 Actions

| Action | Graph `messageRuleActions` | Restriction |
|---|---|---|
| `moveToFolder`, `copyToFolder` | `moveToFolder`, `copyToFolder` (folder id) | one folder each |
| `delete`, `permanentDelete`, `markAsRead` | the same names | |
| `markImportance`, `categorize` | `markImportance`, `assignCategories` | |
| `forwardTo`, `forwardAsAttachmentTo`, `redirectTo` | the same names | Exchange Online allows 10 recipients per redirect rule (R07) |
| `pin`, `markAsJunk`, `flag`, `clearFlag`, `clearCategories`, `addKeyword`, `reject`, `keep` | none | not offered |

Not expressible on Graph: `match: any`, `negate`, operators other than `contains`, `caseSensitive`, named headers, ordered actions, a previous script.

### 5.3 Reading and writing

1. Every rule keeps the provider's raw JSON object as `providerData`. An update sends only top-level properties that changed; when `conditions`, `exceptions` or `actions` change, the object sent is the complete raw object with the mapped members replaced and removed members set to null (document 13, 6.5), so that members cowlook does not model survive. Whether Graph merges or replaces nested objects is unverified (R07); an R3 spike must settle it before the editor is enabled.
2. A rule whose raw object contains a member cowlook cannot map, or whose `isReadOnly` is true, is listed with `editable: false`; other rules can be moved around it.
3. Conflict detection is per rule: before update or delete the rule is read and compared with the cached raw object; a difference yields `rules/conflict`. The rule-set revision is a hash over the ordered raw objects.
4. Reordering updates `sequence` on each moved rule. There is no transaction: on a partial failure the provider reads the list again and returns it with the error.
5. Limits are the server's: 256 KB for all rules of a mailbox; violations surface as `rules/quota`. A tenant may block external forwarding; this shows as `hasError` or as a send failure (R09, unverified).

## 6. The `cowlook` script on Sieve servers

### 6.1 Name, activation, ownership

1. cowlook writes only the script named `cowlook`. It never uploads, changes, deletes or renames another one.
2. The script is created by the first change a user makes, not at sign-in. An account without rules has no `cowlook` script.
3. It is activated with SETACTIVE when it is created or taken over. Later changes replace it in place with PUTSCRIPT, which is atomic and leaves it active (RFC 5804 section 2.6); there is never a moment without filtering.
4. Once created it stays active even when it has no rules, so that no other tool silently takes activation back.
5. The script on the server is the source of truth (D-22). The database holds a copy of the last read state and one previous version (9.4).

### 6.2 Layout

The script consists of the model block (6.6), one `require` command and the code in this fixed order. A part without content is left out.

| # | Part | Content | Reason for the position |
|---|---|---|---|
| 1 | Guard | Spam guard (6.3) | Mail flagged as spam reaches no reply, forwarding, rule or previous script. |
| 2 | Prelude | Helper variables (6.4) | Must precede every user of the variables. |
| 3 | Automatic reply | 11.1 | `vacation` does not cancel the keep. It stands before forwarding because forwarding without a copy stops the script. |
| 4 | Forwarding | 11.2 | Applies to all remaining mail regardless of rules, as mailbox forwarding does in Exchange. |
| 5 | Rules | In the user's order (4.3) | |
| 6 | Previous script | `include` (6.5) | Runs for everything no cowlook rule has stopped. |

G7 confirms the order.

### 6.3 Guard

On mailcow, delivery runs five scripts in sequence: a global "before" script, the administrator's per-mailbox prefilter, the user's active script, the administrator's postfilter, and a global "after" script that files mail carrying `X-Spam-Flag: YES` into Junk, files tagged mail into subfolders and discards duplicates. Pigeonhole runs the next script only while a keep is still in effect (R04, R07). A user rule that files a message therefore skips the Junk filing. The guard prevents that:

```sieve
if header :contains "X-Spam-Flag" "YES" { stop; }
```

`stop` ends the script with the implicit keep in effect, so mailcow's later scripts run and file the message into Junk. Header name and value come from the profile; for `imap` back ends (R2) the guard is off unless the operator configures a header. The mechanism rests on source reading until G7 has run.

### 6.4 Prelude and the user's own addresses

```sieve
set "cl_d" "$";
if address :is :all "to" ["anna@example.org", "a.schmidt@example.org"] { set "cl_me_to" "1"; }
if address :is :all "cc" ["anna@example.org", "a.schmidt@example.org"] { set "cl_me_cc" "1"; }
```

- `cl_d` serves to write a literal `${` (7.3). The two flags say "the mailbox is addressed in To" and "in Cc". Rules contain no address list, so a change of aliases rewrites this part only (13.1).
- The **own addresses** are every exact address that delivers to the mailbox and every domain whose catch-all delivers to it, both from document 07; domains use `address :is :domain`. Where the profile declares a recipient delimiter (mailcow: `+`), a `:matches` pattern `local+*@domain` is added per exact address (unverified, G7). A list of additional addresses kept by the user is after R1.
- Variables of an included script are separate from these (RFC 6609, section 3.4).

### 6.5 The previous script

```sieve
include :personal :optional "sogo";
```

The script that was active when cowlook took over is not copied or changed (D-109), and parsed only if somebody wants rules made of it (10.5). cowlook runs it by name **as the last statement**. A switch, part of the rule set, leaves the statement out; the script itself stays on the server either way.

**Why after cowlook's rules and not before:**

1. A `stop` inside an included script ends all processing, also that of the including script (RFC 6609, section 3.2). Before cowlook's rules, one old rule that stops would keep new rules from running, and the user could not see why.
2. In the last position the rule the user has just made wins, and its "stop processing", on by default, keeps the old script from filing the same message a second time.
3. Old filters can be rebuilt in cowlook one by one: each new rule takes precedence at once, and at the end the old script is switched off.

**Consequences, stated in the take-over dialog:** messages that a cowlook rule stops do not reach the old script, hence neither its automatic reply nor its forwarding; mail flagged as spam no longer reaches it either (6.3).

**Why by name and not as a copy:** SOGo rewrites its script `sogo` whenever its preferences are saved, also when a phone sets an out-of-office message. By name, those changes keep working for as long as the switch is on (10.4). SOGo deletes the script before it writes it again (read from source); `:optional` makes the server skip it while it is missing, where a plain `include` would be a run-time error.

There is one previous script at most. A run-time error inside it ends the whole evaluation, and the message stays in the Inbox (unverified, G7).

### 6.6 Model block

The first lines of the script are comments that hold the complete model. They are the only thing cowlook reads back.

| Line | JSON content |
|---|---|
| `# cowlook:script {…}` | `v`: version of the generator |
| `# cowlook:guard {…}` | header name and value |
| `# cowlook:own {…}` | the own addresses and domains the prelude was generated from |
| `# cowlook:folders {…}` | the paths of Trash and Junk |
| `# cowlook:autoReply {…}` | the fields of 11.1, the reply counter, the sender line used |
| `# cowlook:forwarding {…}` | the fields of 11.2 |
| `# cowlook:rule {…}` | one line per rule in order: the rule of 3.1 without `state`, with folder id and folder path |
| `# cowlook:previous {…}` | `name`, `enabled`; absent when no script was active before |
| `# cowlook:end {…}` | end of the block, with a SHA-256 over all other lines of the script |

1. Each JSON value is one line. Every character outside printable ASCII is escaped as `\uXXXX`, so no text of a user can end the comment.
2. The block contains every input of the generator, also switched-off rules and settings, which produce no code. Generating from the block alone therefore yields the script.
3. The digest catches changes that have no effect on the code, such as another address in the `own` line; without it criterion 4 of section 15 would fail.
4. The model never overrules the code: it is trusted only when the code below it is what it generates (7.1). A manipulated comment cannot make cowlook display a rule that differs from what the server executes.

### 6.7 Complete example

The build writes the prelude only where a rule or a text needs it, nests the reply as `{reply, number, from}`, and adds the lines `folders` and the digest. The number
of the handle begins at the seconds since 2026, so that a lost script does not reuse an old handle and silence a new reply.

```sieve
# cowlook:script {"v":1}
# cowlook:guard {"header":"X-Spam-Flag","value":"YES"}
# cowlook:own {"addresses":["anna@example.org","a.schmidt@example.org"],"domains":[],"delimiter":null}
# cowlook:autoReply {"mode":"scheduled","start":"2026-12-24T07:00:00Z","end":"2027-01-04T07:00:00Z","text":"I am away until 4 January.","externalAudience":"all","externalText":null,"subject":"Out of office","days":7,"n":3,"from":"Anna Schmidt <anna@example.org>"}
# cowlook:forwarding {"enabled":true,"addresses":["anna@private.example"],"keepCopy":true}
# cowlook:rule {"id":"0193e3a2-7c1e-7b4f-9a55-2f6c1d0e8b11","name":"Newsletters","enabled":true,"match":"all","conditions":[{"type":"from","addresses":["news@example.org"]},{"type":"subject","op":"contains","values":["[list]","digest"]},{"type":"size","minBytes":102400}],"exceptions":[{"type":"recipientIsMe","scope":"to"}],"actions":[{"type":"markAsRead"},{"type":"moveToFolder","folderId":"0193e2b0-0000-7000-8000-000000000001","folderPath":"Newsletters"}],"stopProcessing":true}
# cowlook:previous {"name":"sogo","enabled":true}
# cowlook:end
# Managed by cowlook. Changes made here by hand are reported to the user and not kept.
require ["fileinto", "copy", "imap4flags", "variables", "relational", "date", "vacation", "include"];

if header :contains "X-Spam-Flag" "YES" { stop; }

set "cl_d" "$";
if address :is :all "to" ["anna@example.org", "a.schmidt@example.org"] { set "cl_me_to" "1"; }
if address :is :all "cc" ["anna@example.org", "a.schmidt@example.org"] { set "cl_me_cc" "1"; }

if allof (currentdate :zone "+0000" :value "ge" "iso8601" "2026-12-24T07:00:00+00:00",
          currentdate :zone "+0000" :value "lt" "iso8601" "2027-01-04T07:00:00+00:00",
          not exists ["list-id", "list-unsubscribe", "list-post"],
          not header :contains "auto-submitted" ["auto-replied", "auto-generated", "auto-notified"],
          not header :is "precedence" ["bulk", "list", "junk"]) {
  vacation :days 7 :handle "cowlook-3" :subject "Out of office"
           :from "Anna Schmidt <anna@example.org>"
           :addresses ["anna@example.org", "a.schmidt@example.org"]
           "I am away until 4 January.";
}

redirect :copy "anna@private.example";

# rule:[Newsletters]
if allof (address :is :all "from" ["news@example.org"],
          header :contains "subject" ["[list]", "digest"],
          size :over 102399,
          not string :is "${cl_me_to}" "1") {
  addflag "\\Seen";
  fileinto "Newsletters";
  stop;
}

include :personal :optional "sogo";
```

### 6.8 Effects of mailcow's script chain that users will notice

To be measured by G7 and then stated in the user documentation: (1) a rule that moves, deletes or redirects without keeping a copy ends the chain for that message, so there is no tag subfolder, no duplicate discard and no administrator postfilter; (2) a prefilter set by an administrator that files a message runs before cowlook's script and pre-empts it. Prefilters and postfilters live in mailcow's database and are invisible over ManageSieve (R04).

## 7. Reader and generator

`Cowlook.Providers.Sieve` contains a generator and a reader for its own output. There is no Sieve parser.

### 7.1 Reading

1. Input is at most 2 MiB. The reader takes the lines from the first line `# cowlook:script` to `# cowlook:end` and deserialises each JSON value with the source-generated context: nesting depth at most 16, unknown members ignored.
2. The script is **genuine** when one of these holds:
   a. the SHA-256 of its bytes equals the revision cowlook stored after its last write;
   b. the generator produces exactly these bytes from the block.
3. A genuine script is `managed`, and the block is the model. Rule (b) covers a lost database and a crash between the upload and the database write (9.2). Rule (a) covers an update of cowlook that brings a new generator version: the old script stays valid and is written in the new form at the next change.
4. Everything else, including a missing or unreadable block and a version newer than the running cowlook, is `modifiedExternally`.

### 7.2 Generation

1. The generator is a pure function from the block to bytes: CRLF line ends, fixed indentation, one test per line. Equal input gives equal bytes.
2. The `require` list is the union of what the code needs, in a fixed order. Each entry must be in the server's `SIEVE` capability; otherwise the write fails with `rules/unsupported` before anything is sent.
3. Folder paths are UTF-8 mailbox names with the hierarchy delimiter of the IMAP namespace (mailcow: `/`).
4. It also returns a source map from line ranges to rule ids and settings, for error messages of the server (9.3).
5. A change of any template raises the generator version.

### 7.3 String safety

All user-supplied text reaches the script through two functions: one writes JSON for the block (6.6), the other writes Sieve strings.

1. Strings are quoted with `"` and `\` escaped; multi-line texts are `text:` blocks with dot-stuffing. NUL is rejected by validation.
2. The script requires `variables`, so `${name}` inside any string would be substituted (RFC 5229). Every `${` in user text is therefore written as `${cl_d}{`.
3. Header names must match RFC 5322 field-name characters; addresses must be valid and must not contain `${`; folder paths and names contain no control characters.
4. Text is never concatenated into commands anywhere else.

### 7.4 Property and fuzzing targets

| # | Target | Property |
|---|---|---|
| 1 | Generator and reader on random valid models | `read(generate(m))` equals `m`; generating again gives identical bytes |
| 2 | Reader on arbitrary bytes and hostile JSON | No exception, no hang, bounded memory; never `managed` unless rule (a) or (b) holds |
| 3 | String functions on random Unicode, including quotes, backslashes, `${`, line breaks, lone surrogates | The script passes CHECKSCRIPT in the Dovecot container, and a test delivery shows the literal value |
| 4 | ManageSieve response reader behind a fake server (truncated literals, huge sizes, invalid base64, `BYE`) | Typed error, bounded allocation, time-out honoured |

## 8. ManageSieve client

### 8.1 Shape

A small client for RFC 5804 written for cowlook (D-22): `SslStream` for transport, an own reader for quoted strings and literals, SASL PLAIN.

```csharp
public interface IManageSieveClient : IAsyncDisposable
{
    ManageSieveCapabilities Capabilities { get; }   // replaced after STARTTLS and after login
    Task ConnectAsync(SieveEndpoint endpoint, BackendTlsPolicy tls, CancellationToken ct);
    Task AuthenticateAsync(BackendCredential credential, CancellationToken ct);
    Task<IReadOnlyList<SieveScriptInfo>> ListScriptsAsync(CancellationToken ct);         // name, isActive
    Task<ReadOnlyMemory<byte>> GetScriptAsync(string name, CancellationToken ct);
    Task<SieveCheckResult> CheckScriptAsync(ReadOnlyMemory<byte> script, CancellationToken ct);
    Task<SieveCheckResult> PutScriptAsync(string name, ReadOnlyMemory<byte> script, CancellationToken ct);
    Task SetActiveAsync(string name, CancellationToken ct);
    Task LogoutAsync(CancellationToken ct);
}
```

One connection serves one operation and is closed with LOGOUT. Connections are never pooled or kept idle: mailcow caps ManageSieve login processes at Dovecot's default of 100 and session processes at 256 (R04).

### 8.2 Commands used

| Command | Use |
|---|---|
| greeting, CAPABILITY | `SIEVE`, `SASL`, `STARTTLS`, `MAXREDIRECTS`, `VERSION`. The list from before STARTTLS is discarded; after login the client asks again, because the list may differ. |
| STARTTLS, AUTHENTICATE | 8.3 |
| LISTSCRIPTS, GETSCRIPT | State and content; scripts arrive as literals and are kept as bytes. |
| CHECKSCRIPT | Validation without storing (`VERSION "1.0"`). |
| PUTSCRIPT | Atomic write as non-synchronising literal. |
| SETACTIVE | Creation, take-over, activation, release. |
| LOGOUT | End of every operation. |

For `imap` back ends (R2) follow HAVESPACE, a replacement for CHECKSCRIPT on old servers, and XCLIENT to pass on the browser's address (D-13). Referrals are not followed and are reported as `rules/backend-unavailable`.

### 8.3 Transport security and authentication

- The client connects to the published port 4190 of the mailcow host, or to `Sieve:Host` and `Sieve:Port`. STARTTLS with TLS 1.2 or newer is required, and the certificate is checked against mailcow's name; there is no fall-back to plain text (D-64).
- It authenticates with SASL PLAIN, the mailbox address and the account's temporary app password, which document 03 creates with the permission for Sieve (G3). Once the password is deleted, no ManageSieve operation is possible until the next sign-in.
- A refused login yields `rules/auth-denied` and is not repeated with the same secret (D-13).
- R2 adds SCRAM and OAUTHBEARER for other servers. The in-stack variant (on demand, D-118) uses the internal address and impersonation.

### 8.4 Limits and errors

| Limit (constant) | Value |
|---|---|
| Concurrent connections per back end | 4 |
| Concurrent operations per account | 1 (9.2) |
| Connect time-out, command time-out, whole operation | 10 s, 30 s, 60 s |
| Largest literal accepted; longest response line | 2 MiB; 64 KiB |

Responses map to typed errors: `NO` on AUTHENTICATE to `auth-denied`; `QUOTA` codes to `quota`; `NONEXISTENT`, `ACTIVE`, `ALREADYEXISTS` to an internal state error followed by a new read; `TRYLATER`, `BYE`, time-outs and transport errors to `backend-unavailable` (retryable); any other `NO` on CHECKSCRIPT or PUTSCRIPT to `script-rejected` with the server's text. Protocol traces are off by default and redact the AUTHENTICATE exchange (D-53).

## 9. Reading and writing

### 9.1 Reading

1. A read connects, lists the scripts, fetches the active one, `cowlook` if it is a different one, and the previous script. It computes the revision `sha256:<hex of the script bytes>` of the active script (`none` when no script is active) and the state of 2.2.
2. Reads happen when a client opens a rules or mailbox-settings page, soon after somebody has come, and every 15 minutes while the account is active. A write compares the script right before it replaces it. ManageSieve has no change notification.
3. If anything differs from the stored copy, the copy is replaced and the event stream says that the account's rules changed (D-107). Redirect targets that appeared are written to the audit log (9.5).
4. If the back end cannot be reached, the stored copy is returned with `isStale: true` and state `unavailable`. The copy lives in the memory of the server. After a
   restart there is none, and the answer is `provider-unreachable`, not old rules.

### 9.2 Read-modify-write

ManageSieve has no conditional write (R07). Every change therefore follows one sequence under a lock per account.

```mermaid
sequenceDiagram
    participant C as client
    participant S as MailboxFilterService
    participant M as ManageSieve server
    C->>S: new rules or setting, version the client last saw
    S->>M: STARTTLS, AUTHENTICATE, LISTSCRIPTS, GETSCRIPT
    Note over S: 1. compare with the version, else conflict
    Note over S: 2. validate the model, generate
    S->>M: CHECKSCRIPT (new script)
    S->>M: GETSCRIPT (compare again)
    S->>M: PUTSCRIPT "cowlook"
    S->>M: SETACTIVE "cowlook" (only at creation and take-over), LOGOUT
    S->>S: one transaction: stored copy, previous version, audit
    S-->>C: new snapshot
```

1. The API has one version (ETag) per document: rule set, automatic reply, forwarding. The service compares it after its fresh read, so a changed rule does not invalidate an open automatic-reply form.
2. A mismatch fails with `rules/conflict`. The answer names the current version, and the client reads the fresh state with one more request. Nothing is merged automatically.
3. Directly before PUTSCRIPT the script is fetched again and compared. This narrows the window in which a write by another program could be overwritten to the time between two commands; the residual risk is accepted.
4. The request waits for the server's answer (D-18). If the back end is unreachable, the request fails as retryable and nothing changes.
5. **Repeating is safe without a stored outcome** (D-107). A client that lost the answer sends the same request again; if the first one took effect, it gets the conflict with a fresh state equal to what it wanted and treats that as success.

**After a crash between two writes.** The order is fixed: PUTSCRIPT, then SETACTIVE, then the database. Whatever step was last, a usable script is active:

| Crash after | Situation | Recovery |
|---|---|---|
| CHECKSCRIPT or earlier | nothing changed | the user repeats the save |
| PUTSCRIPT at creation or take-over | the old script is still active, `cowlook` is stored | state `managedInactive`: "Activate again" finishes the take-over |
| PUTSCRIPT or SETACTIVE otherwise | the new script is active, the database holds the old copy | the next read recognises the script by rule (b) of 7.1 and adopts it; added redirect targets are audited then |

### 9.3 Validation through the server

1. CHECKSCRIPT with the complete new script precedes every PUTSCRIPT. A refusal stores nothing.
2. Pigeonhole reports at most five compile errors as text lines with a line number (`line N: error: …`). The provider extracts the numbers with a tolerant pattern and maps them through the source map to a rule or setting. Text that cannot be read is returned whole.
3. An `OK` with the `WARNINGS` code is success; the warnings are attached to the snapshot.

### 9.4 The previous version and external changes

1. With every write the database keeps the script bytes that were replaced, with time and actor, as **one previous version** (D-109). `RestoreAsync` with source `previousVersion` writes that model again through 9.2; the version it replaces becomes the previous one, so a second restore undoes the first.
2. In state `modifiedExternally` the user can only restore: from the model block if it is readable, else from cowlook's stored copy, else an empty rule set. The changed script becomes the previous version, as text only, so nothing is lost. A user who wants to keep the changed script stores it under another name with the program that changed it and makes it active; cowlook then includes it as previous script (10.1).
3. An external change that adds nothing but white space or comments is treated the same way. cowlook does not judge foreign edits.

### 9.5 Audit and visibility of redirects

A forwarding rule is a classic way to keep access to a mailbox after an intrusion (R15). Therefore:

1. Every snapshot lists all addresses mail is currently redirected to with the setting or rule that causes it. For a script cowlook cannot read, that is a previous script that is switched on and any script in state `foreignActive` or `modifiedExternally`, the finding `redirect` or `notify` stands in for the addresses. The Rules page shows both; a banner in the mail view is after R1.
2. Every write compares the list before and after. An added target is written to the append-only audit log (D-53) with principal, account, client address and targets. Targets found by a read are logged with actor "external". A take-over logs name and hash of the previous script and its word findings.
3. Rule edits without redirects are not audited.

### 9.6 Error model

The codes name error kinds inside the server. Document 05 (3.10) owns the public problem codes; section 16 maps one to the other.

| Code | Raised when |
|---|---|
| `rules/backend-unavailable` | Connection, TLS or time-out failure, `BYE`, `TRYLATER`, Graph 5xx. Retryable; the stored copy is served read-only. |
| `rules/auth-denied` | Login refused, Sieve access switched off for the credential, Graph consent missing. |
| `rules/conflict` | The document changed elsewhere. Carries the fresh snapshot. |
| `rules/foreign-active-script` | Write in state `foreignActive` or `managedInactive`. |
| `rules/modified-externally` | Write other than restore in that state. |
| `rules/two-replies` | Automatic replies would be on in cowlook and in the previous script (10.4). |
| `rules/validation` | Model validation failed; list of item id, pointer, reason code. A folder that no longer exists is such an entry on write and the warning `missing-folder` on read. |
| `rules/unsupported` | The change needs a capability or extension the account lacks. |
| `rules/script-rejected` | CHECKSCRIPT or PUTSCRIPT refused the script; server text, line, mapped rule. |
| `rules/limit-exceeded`, `rules/quota` | A limit of 13.2; the server's quota. |
| `rules/policy-violation` | Redirect policy (13.3); lists the targets. |
| `rules/read-only` | Graph rule with `isReadOnly`. |
| `rules/provider-error` | Other refusal by the back end, with a sanitised detail. |

## 10. Taking over from another program

### 10.1 First activation

While a script of another program is active, cowlook changes nothing. The first save, or a button on the page, leads to one confirmation.

1. The page shows name and complete text of the active script, the findings of 10.2, and the consequences named in 6.5.
2. The user confirms with the choice **keep running** (default) or **switch off**. The request names the revision of the script that was shown; if it changed since, the page is loaded again.
3. cowlook writes its script with the `previous` line, checks it, uploads it and activates it. SETACTIVE switches from the old script to the new one in one step.
4. A take-over is never silent (D-72). In state `empty` there is nothing to confirm.

The same sequence serves `managedInactive`. If the active script is the one already named in the model block, or none is active, "Activate again" suffices and changes no setting. If it is another script, the confirmation offers that one as previous script instead. cowlook's own rules are kept in every case.

### 10.2 What cowlook knows about the previous script

Only its name, its bytes, whether it exists, and whether its text contains the words `vacation`, `redirect` or `notify`, compared without case. This is a text search, not a parser: a hit inside a comment leads to an unnecessary question and to nothing worse. Text that is not valid UTF-8 is shown with replacement characters. Only a script named `sogo` is parsed, and only when somebody asks for it (10.5).

### 10.3 Going back

`ReleaseAsync` takes the name from the `previous` line and makes that script the active one. The `cowlook` script stays on the server, inactive, and can be activated again. If the former script is gone, or no script was active before the take-over, there is nothing to return to: the call answers `not-found` and the page does not offer it. Such a user switches cowlook's rules off and, if SOGo is to filter again, confirms SOGo's prompt when saving filters there.

### 10.4 Automatic replies and forwarding in both scripts

| The user | and the previous script, switched on, | Handling |
|---|---|---|
| switches automatic replies on in cowlook | contains `vacation` | Refused with `rules/two-replies`. A second `vacation` in one delivery is a run-time error in Pigeonhole (seen in G7): no reply is sent and no rule takes effect. The page offers "Switch off the previous filters and turn this reply on"; one write does both. |
| switches the previous script on again | contains `vacation` while cowlook's reply is on | Refused in the same way. |
| has cowlook's reply on | gets a `vacation` later, because an out-of-office message was set in SOGo or on a phone | Found at the next read. The snapshot carries the warning `two-replies`, the settings pages and a banner in the mail view show it, and the user decides which one to keep. Until then such mail stays in the Inbox unanswered and unsorted. The page for automatic replies says beforehand that only one place may be used. |
| switches forwarding on in cowlook with a copy | contains `redirect` | Allowed with a notice: both apply. Two redirects to the same address are sent once (G7). |
| switches forwarding on without a copy | anything | Allowed with a notice: forwarded mail reaches neither rules nor the previous script (11.2). |

While cowlook's own reply and forwarding are off, those of the previous script keep working, except for messages a cowlook rule stops.

**Phones and SOGo (Q37).** SOGo writes the out-of-office message of an ActiveSync device into its own script and does not activate that script while another one is active (R05, R07; G7). While the previous script is `sogo` and switched on, such a message still works. Once it is switched off, or when there was no `sogo` script at the take-over, it has no effect; the dialog says so. If a user confirms SOGo's prompt to take over, or if SOGo's check for other scripts fails, `sogo` becomes active and cowlook reports `managedInactive` (document 02, 5.2).

### 10.5 Turning SOGo's filters into rules (**today**)

On request cowlook makes rules, an automatic reply and a forwarding of its own out of what somebody has in SOGo. Where the settings come from is in document 02, 5.3a. If there are none, the script `sogo` is parsed, whether it is active or the previous script.

**Reading.** SOGo's settings are read by `SogoSettingsReader`, and its script by a real Sieve parser with limits (`SieveParser`) together with `SogoScriptReader`, which knows the forms SOGo 5 writes. What it does not know becomes an entry with its text and without a rule. Both lead to the same model, `SogoSettings`.

**Converting** (`SogoConverter`). A rule that catches other mail than the filter did would be worse than none. So each entry becomes a rule that does the same, or a rule with a named difference, or no rule and the reason.

| In SOGo | In cowlook |
|---|---|
| all of, any of; `is`, `contains`, `matches` with stars at the ends | conditions. `is` on a text becomes "contains", with a note; on a whole address it stays exact |
| a "not" under "all of" | an exception |
| a "not" under "any of"; other patterns and regular expressions | **no rule** |
| a label | the category with the same keyword, in lower case, because the mail server does not tell the two apart. cowlook invents no name for it: if it is not among the categories of the person, the dialog and the page of the rules show the keyword and say so |
| file into a folder, flag, mark as read, send on, stop, keep | the same. A "keep" after an earlier filter that moves puts the message into the inbox as well, as SOGo's did |
| discard | delete, which means into the trash, with a note |
| a label whose keyword has other characters than a category; a mark such as "deleted", "answered" or "junk"; send back with a text; notify | **no rule** |
| a folder that does not exist | it is created with the rule, because SOGo's script would do so with the first message. If the mail server refuses that, nothing is taken over, SOGo's filters go on, and the dialog says which folder it was |
| a folder in the mailbox of somebody else, `Shared/<owner>/INBOX` | the same, if mail may be delivered there (3.4). Otherwise **no rule** and the name of the folder; it is never created. The namespaces of the mail server tell whose a folder would be |
| a switched off filter | a switched off rule |
| reply with a period; only on some days or hours | the same; the text comes along, switched off, with a note |
| forwarding | cowlook's forwarding, which comes before all rules. If a filter of SOGo could stop a message before that, it becomes **the last rule** instead, so that nothing is sent on that was not before |

**Taking over.** `AdoptAsync` writes rules, reply and forwarding in one script, and SOGo's script does not run any more: together they would do everything twice. It is not changed and can be made active again (10.3). If SOGo has taken the filters back (`managedInactive`), the rules cowlook has kept stay, and SOGo's are added. The script of a third program goes on if it filters now. The request names the version that was shown; if the filters have changed since, the answer is `state-mismatch`, and the page shows the new state. Rules that exist already are recognised by what they do, so it can be repeated. A reply or forwarding somebody has set up in cowlook stays. New targets of redirects are audited as with every other write (9.5), and the operator's list of domains holds (13.3).

**Tested** with the same letters twice, filtered by SOGo's script and then by the rules made of it: they lie in the same folders with the same flags. The samples in `tests/Cowlook.Providers.Sieve.Tests/Sogo` were written by a real SOGo.

## 11. Automatic replies, forwarding, sender lists

Each setting is one line of the model block and one part of the code. Writes follow 9.2.

### 11.1 Automatic replies

**Today** the texts are the members `text` and `externalText`, and with formatting also `html` and `externalHtml`; the rest is as below. While another filter is active, `status` is `off`.

```json
{ "mode": "scheduled", "start": "2026-12-24T07:00:00Z", "end": "2027-01-04T07:00:00Z",
  "subject": null, "internal": { "html": null, "text": "I am away until 4 January." },
  "externalAudience": "all", "external": { "html": null, "text": "I am away." },
  "replyIntervalDays": 7, "status": "scheduled" }
```

| Field | Rule | Sieve |
|---|---|---|
| `mode` | `disabled`, `alwaysEnabled`, `scheduled` | no code; no date tests; date tests |
| `start`, `end` | Instants. `scheduled` needs at least one; `end` after `start` and, when switching on, in the future | the `currentdate` tests of 6.7 (string comparison in UTC) |
| `subject` | At most 255 characters. Null: the server's default, "Auto: " and the original subject (RFC 5230) | `:subject` |
| `internal.text` | The message; required unless disabled; at most 64 KiB | the reason |
| `externalAudience` | `all` (default) or `none`; `contactsOnly` exists only on Graph | `none`: the reply is sent only when the internal test holds |
| `external` | Null: the same message for everyone | `if <internal test> { vacation … } else { vacation … }` with the second handle `cowlook-<n>x` |
| `html` members | **Today** `html` and `externalHtml`: the same with formatting, or null for a reply in plain text. Where one is set, the server makes the text from it. Each at most 64 KiB | `:mime` with the entity of point 6 |
| `replyIntervalDays` | 1 to 30, default 7. Always written, because mailcow's default interval is 60 seconds (R04) | `:days` |
| `status` | Derived by the server: `off`, `scheduled`, `active`, `ended`. No job runs when a period ends; the date tests stop matching | none |

1. **Who gets a reply.** Sieve replies only if one of the user's addresses is in To or Cc; `:addresses` lists all exact own addresses (6.4). Mail that arrived through a catch-all or as a blind copy gets no reply. The three `not` tests of 6.7 exclude mailing lists and automatic mail.
2. **Sender of the reply.** `:from` carries name and address of the primary identity if that address is one of the own addresses, else the mailbox address. **Today** always the mailbox address with the name mailcow has for it. Names with characters beyond ASCII are encoded by cowlook (RFC 2047), because Pigeonhole breaks quoted ones (G7).
3. **New text.** The server remembers per handle who got a reply. The handle is `cowlook-<n>`; `n` grows when the reply is switched on or its text or subject changes, so correspondents receive the new text at once.
4. **Who is internal.** The test is `allof (address :is :domain "from" [D], envelope :is :domain "from" [D])`, where D are the domains of the account's own addresses. The envelope is tested too because the reply goes to the envelope sender: a forged From line alone must not obtain the internal text. Without the extension `envelope` the audience is always `all` and there is one text.
5. **One reply per delivery:** 10.4. A `vacation` in an administrator's prefilter is invisible to cowlook; the effect is measured in G7.

6. **Formatting.** **Today** a reply with `html` is written as `vacation … :mime` with a `multipart/alternative` of the text and the HTML. The HTML passes the outgoing sanitiser of document 10 before it is stored, and once more before it is shown, because other programs can write to the script as well. Pictures are taken out and leave their description: the mail server sends the reply by itself and has no files for it. Both parts are quoted-printable in lines of at most 76 characters. `$`, and a dot at the beginning of a line, are encoded too, so no text becomes a variable or ends the string. The boundary begins with `=_`, which quoted-printable never contains. cowlook writes the entity itself and not with MimeKit, because the same model has to give the same bytes in every version.
7. **Scripts of older versions.** A reply without `html` gives exactly the script of v0.0.3, with the header `{"v":1}`. Only one with formatting has `{"v":2}`. An older cowlook that is put back takes such a script for one changed elsewhere and offers to restore it.

After R1: a placeholder for the original subject.

### 11.2 Forwarding

| Field | Rule |
|---|---|
| `enabled` | |
| `addresses` | 1 to 10 addresses; none of the user's own addresses (loop); redirect policy of 13.3 |
| `keepCopy` | Default true |

With a copy the code is `redirect :copy "<address>";` per address, without a copy `redirect "<address>";` per address followed by `stop;`.

1. Forwarding applies to all mail that passed the guard, before the rules. Mail flagged as spam is not forwarded.
2. Without a copy neither rules nor the previous script run. The automatic reply is still sent, because it comes first.
3. Pigeonhole drops a redirect when it recognises a loop or a repeated message, and then leaves the implicit keep in effect (seen in G7 with the own tagged address). This is why the form without copy is a plain `redirect` and not `redirect :copy` with `discard`, which would lose such a message.
4. The From line stays that of the original sender; mailcow uses the mailbox as envelope sender (R04). The receiving server's DMARC check then depends on the original DKIM signature. Strict receivers may refuse forwarded mail; the refusal is reported to the mailbox. To be measured in G7 and stated in the user documentation.
5. Every change of targets is audited (9.5).

### 11.3 Blocked and safe senders (after R1)

Not in R1 (D-114, Q40): mailcow's own allow and deny lists act earlier and more strongly, and cowlook links to them (`../specs/ui-04-settings-rules-and-view.md`, section 13). The design for later: two lists of addresses and domains; blocked senders are filed into Junk by a part between prelude and automatic reply that stops the script; a safe sender passes the guard and is kept out of Junk only when the message passed DMARC according to the field mailcow itself added (D-81). The form of that test needs a spike of its own, because it must not match text a sender controls.

### 11.4 Microsoft Graph (R3)

| Setting | Graph equivalent | Difference |
|---|---|---|
| Automatic replies | `automaticRepliesSetting` of the mailbox settings: status, scheduled start and end, internal and external message, `externalAudience` `none`, `contactsOnly` or `all` | A schedule needs both start and end. No subject and no interval: Exchange decides. Messages are HTML. The answer to an update is incomplete, so the provider reads the setting again (document 13, 6.6). |
| Forwarding | none in the mailbox settings | `forwarding.supported` is false. The user creates a rule with `forwardTo` or `redirectTo`; tenants often block external targets (R09, unverified). |
| Blocked and safe senders | none in v1.0 | Both flags are false. |

## 12. "Run rule now" (after R1)

**Today** built (WP-505), smaller than the design below:

- `POST accounts/{accountId}/rules/actions/match` with `ruleId` and `folderId` answers how many messages of the folder a saved rule applies to, and which (the newest 10,000). It changes nothing. That is the dry run.
- The client then carries out the actions with the ordinary `messages/batch`, 200 messages at a time, in the order copy, mark, flag, move. So the set of messages is fixed, the progress is what the browser has done, and "Stop" ends it after a step. When the browser is closed it stops as well; running the rule again goes on, because what is done has moved or does not change any more.
- `RuleMatcher` in Core decides over what the store has: addresses, subject, size, attachments. For the text and for other headers the mail server searches with IMAP `BODY` and `HEADER`, at most 20 s for one folder. mailcow answers from its full-text index and finds parts of words, phrases and umlauts all the same (tried with 2026-12a). A server that enforces such an index could find less than its filter.
- Existing mail is never sent on. "Delete" means the trash in every folder. What is marked as junk is moved to Junk by the person, so mailcow learns from it, other than from the filter. Position, switch and "stop processing" play no part.
- A test sends the same letters through Pigeonhole and compares its decision with cowlook's for every condition, and `RigTests` does it with mailcow for six conditions.

The design for later, in short:

1. One saved rule runs against one folder over the synchronised cache. The set of messages is fixed at the start; position, enabled switch and "stop processing" play no part.
2. Only moving, copying, deleting and marking are executed. A run never sends mail and never deletes permanently: `permanentDelete` becomes a move to Trash (D-82).
3. It runs in chunks behind due sends, can be stopped, reports examined, matched and changed messages, and offers a dry run first.
4. The evaluator consumes the normalised model of 3.4, implements the Sieve comparators itself, and is compared with Pigeonhole by a differential test in the container; accepted deviations are listed.

## 12a. DMARC reports (**today**, WP-224)

Receivers of mail report once a day which servers have sent them mail in the name of a domain, and whether it passed (RFC 9989 and RFC 9990 of May 2026, before that RFC 7489). A person names the address the reports are sent to. cowlook finds them in the mailbox, counts, and says what to do. The page is `../specs/ui-04-settings-rules-and-view.md`, 12.6d, the calls are in `05`, 5.2, the tables in `06`, 4.10.

**From message to numbers**

1. `DmarcWorker` looks every ten minutes, and at once after the address was set, whether the person is there or not. New mail is in the store by then: connected mailboxes hear of it, all others are visited every 15 minutes (04).
2. A message counts if the address is among its recipients, in every folder but trash, sent and drafts. So the address has to arrive in this mailbox: as an alias of it, or as the mailbox itself.
3. Up to five attachments are read. GZIP, ZIP or plain XML is told from the first bytes, because names and types of these files are often wrong. Both forms of a report are understood, the one of 2026 and the one before it.
4. A report is stored once: the same domain, reporter and report id count only the first time. A message without a report is left alone and counted.
5. Anybody can write to the address. If the own mail server found that a message does not come from its sender (`dmarc=fail` in the topmost `Authentication-Results` of that server), its report is listed but counts for nothing, and never keeps the true one out.
6. Then the message stays, is marked as read or goes to the trash, as the person has chosen. A message without a report and a forged one always stay.

The worker remembers the last message it has seen. Folders are synchronised side by side, so one with an earlier id can be stored later; the next look begins two minutes before the end of the last one.

**What it says** (`DmarcAnalysis`, which knows nothing but the reports and the DNS entry):

| Kind of server | When |
|---|---|
| `passes` | At least a part of its mail has a valid signature of the domain or is allowed by its SPF entry |
| `forwards` | It passes the check of another domain, and there is a broken signature of this one, or the receiver has noted a mailing list or a forwarder |
| `unaligned` | It passes the check of another domain only, as a service for newsletters does that was not set up |
| `unknown` | Nothing speaks for it |

| Code | Level | When |
|---|---|---|
| `recordMissing`, `addressMissing`, `notAuthorized` | problem | The DNS has no entry, does not name the address, or the domain of the address has not agreed (RFC 9990, section 4) |
| `ownMailFails` | problem | In the last seven days more than a fifth of the mail of a `passes` server failed, at least five messages |
| `unaligned`, `dkimMissing`, `spfMissing` | warning | At least five messages of one server; `spfMissing` only if its return address is in the domain |
| `unknownSenders` | warning with the policy `none`, otherwise hint | There is an `unknown` server |
| `silence` | warning | The latest report is about a day at least four days ago |
| `testing` | hint | A policy is asked for, but only for a part of the mail (`pct`) or as a test (`t=y`) |
| `canBeStricter` | hint | Reports about 14 days and 20 messages, at most 2 % of the mail of all servers that are not `unknown` has failed |
| `forgedReports`, `unreadable` | hint | There are some |

**The DNS entry.** `DmarcRecordCheck` asks for `_dmarc.<domain>`, then for the domains above, and proposes the text that is missing. It never changes the DNS. An answer is kept for five minutes. Names of servers (PTR) are looked up as well, for at most 1.5 seconds; what comes later is there the next time.

**Not there:** reports about single messages (`ruf`), which contain text of other people and are hardly sent any more; reports about encrypted transport (TLS-RPT, RFC 8460); one page for all domains of a server. Tried with reports of both forms that were made for it and with the light servers; not yet with real reports in a mailcow.

## 13. Regeneration, limits and operator policy

### 13.1 Regeneration triggers (WP-306)

Some generated text depends on data outside the script. When that data changes, `MailboxFilterService` rewrites the script.

| Change | Detected by | What changes in the script |
|---|---|---|
| Alias added or removed | A refresh of the sender grants (document 07) yields other own addresses than the `own` line | `own` line, prelude, `:addresses` |
| Name or address of the primary identity | The identity write (document 07) | the sender line of the automatic reply |
| Folder renamed or moved, by cowlook or another client | The folder write, or the folder list reconciliation (document 04, 8.2), which report old and new path | every `folderPath` at or below the old path |

1. **One rule for all three:** at each trigger and at each read (9.1) the service builds the model block from the stored rules and today's context. If the result differs from the block on the server, it writes the script through 9.2 with actor "system". Nothing has to be remembered: a missed trigger is caught by the next read.
2. It happens only in state `managed`. Triggers within 2 seconds are combined. After a conflict it reads again and retries once.
3. If no credential exists or the server is unreachable, the old script keeps running and the snapshot carries `regeneration-pending`. A user who never signs in keeps the old script.
4. The regenerated script replaces the active one but not the user's previous version of 9.4.
5. **Renamed folder:** the rule is matched by the durable folder id (D-61), not by its path. Between a rename and the rewritten script, mail for that folder stays in the Inbox, for seconds. **Today** this holds for renames in cowlook. A folder that another program renamed keeps its id too (04, 8.2), but nothing triggers the regeneration: the script follows with the next look, at most 15 minutes later while somebody is here, and until then its mail stays in the Inbox.
6. **Deleted folder:** the rule is neither changed nor disabled. It gets the warning `missing-folder`; the server keeps the message in the Inbox (G7). A folder in the trash counts as deleted, so rules do not follow it there. Before cowlook deletes a folder it tells the user which rules use it.
7. The previous script is never adapted. If it files into a renamed folder, its mail stays in the Inbox or, with `:create` as SOGo writes it, creates the folder again.

### 13.2 Limits

All values are constants.

| Limit | Value |
|---|---|
| Script size | 1 MiB on mailcow (R04), model block included |
| Rules | 500 |
| Conditions, exceptions, actions per rule | 50, 50, 20 |
| Values per condition; length of a value | 100; 1,000 characters |
| Recipients per redirect rule; forwarding addresses | 10; 10 |
| Redirects one message can trigger | `MAXREDIRECTS` of the server (mailcow 100) |

The redirects one message can trigger are counted as the worst case: forwarding plus the redirects of all enabled rules. The previous script is not counted. Violations yield `rules/limit-exceeded`.

### 13.3 Operator policy for redirects

Per back end the operator can set a list of external domains that mail may be redirected to (document 12). Without the list every target is allowed (Q19). With it, the domains of the account's own addresses stay allowed, an empty list allows only them, and a domain does not include its subdomains.

1. **Covered:** forwarding, `redirectTo`, and on Graph `forwardTo` and `forwardAsAttachmentTo`. Checked when a target is added or changed and when the previous version is restored. Violations yield `rules/policy-violation` with targets and allowed domains.
2. **Not covered: the previous script.** It ran before cowlook came, and cowlook does not parse it. Take-over and every switching on are audited with the findings of 10.2.
3. **Existing violations** (policy tightened later) are not removed. The rule carries the warning `policy-violation` and can be disabled or deleted; the other rules stay editable.
4. **Reach.** The policy binds writes through cowlook only. A binding ban belongs into the mail server.

One feature switch turns the whole subject off (document 12; **today** the key is refused as not built). It hides the pages and refuses writes; it does not stop what the script already does.

## 14. Test strategy and spike G7

### 14.1 Generator and reader

Golden files, one per condition, action and setting; a changed golden file requires a new generator version. Targets 1, 2 and 4 of 7.4 as property tests with a short run per change and a long run every night.

### 14.2 Dovecot container

The development container set (document 12) contains the Dovecot and Pigeonhole versions mailcow ships. For these tests it runs with the same extension set and limits and with a chain of before and after scripts written for cowlook that reproduce the observable behaviour of mailcow's: spam to Junk, tag subfolder, duplicate discard, a prefilter that files, a postfilter that flags. The tests deliver messages over LMTP and check folder, flags, copies, replies and redirects. They cover all R1.1 rows of 4.1 and 4.2, the rows of 10.4, conflict and connection-loss cases of 9.2 (a proxy cuts the connection before and after PUTSCRIPT), and the server's error texts.

### 14.3 What spike G7 must show

G7 runs on a real mailcow, side-by-side, with an app password on port 4190.

| # | Question | Expected | If not |
|---|---|---|---|
| 1 | Does the example of 6.7 pass CHECKSCRIPT, and what do errors and warnings look like? | accepted; texts contain line numbers | adapt the code; show the text without mapping |
| 2 | Spam-flagged message that matches a rule and the previous script, with automatic reply and forwarding on | in Junk; no other effect | the guard files into Junk itself and stops |
| 3 | `include` of the real `sogo` script: filters, vacation, forward; a flag set by a cowlook rule before it; its variables | all apply; the flag is kept; no interference | the old script is replaced instead of included, after showing it |
| 4 | The previous script is missing, is deleted and rewritten during deliveries, or fails at run time | skipped; mail stays in the Inbox at worst | copy the script under a name of cowlook's own and include the copy |
| 5 | `vacation` in both scripts; `redirect` to the same and to different addresses in both | run-time error, mail in the Inbox; one copy per address | adapt 10.4 |
| 6 | SOGo preferences saved, five-minute job, out-of-office from an ActiveSync device, "let SOGo handle everything" | `cowlook` stays active in the first three, the out-of-office message works; `managedInactive` in the last | warn more strongly |
| 7 | Tagged address `user+tag@…` with tag subfolders on: no rule, a filing rule, `recipientIsMe` | subfolder; the rule's folder; matches | drop the `local+*` pattern |
| 8 | Same Message-ID twice within a minute, with and without a filing rule | second copy discarded; both filed | document |
| 9 | Administrator prefilter that files or replies, postfilter that flags | the prefilter wins; the postfilter runs only for kept mail | document |
| 10 | Automatic reply to alias, catch-all, tagged address and blind copy; period limits; interval; new handle | as 11.1 | adapt 11.1 |
| 11 | Redirect with and without copy: envelope sender, DKIM and DMARC result outside, refusal, two mailboxes that forward to each other | as 11.2; no loop, no loss | user warning; reconsider "without copy" |
| 12 | `fileinto` to a missing folder, non-ASCII and nested folder names | Inbox; correct folder | disable rules on deletion |

G5 captures the extension list; G3 settles login and behaviour after the app password is deleted.

## 15. Acceptance criteria (R1.1)

"Rig" is the mailcow test server, "container" the light stack of 14.2.

| # | Criterion | Tested on |
|---|---|---|
| 1 | A user without any script creates a rule; `cowlook` exists, is active, and the next matching message is filed. No file of mailcow was changed. | rig |
| 2 | Every condition and action whose capability flag is on has the expected effect on a delivered message. | container |
| 3 | For 10,000 random models, reading a generated script yields the model, and generating it again yields the same bytes. | unit |
| 4 | A script in which one byte of code or model block was changed is never shown as `managed`. | unit |
| 5 | A script changed by another client between read and save yields a conflict with the fresh state, and nothing is written. | container |
| 6 | Cutting the connection or killing the server at any point of 9.2 leaves the old or the new script active, never none; the state afterwards is the one of the table in 9.2, and one click or none completes it. | container |
| 7 | While another script is active, nothing is changed before the user confirmed. Afterwards the `sogo` script of the rig still files, replies and forwards as before for mail no cowlook rule stops; switching it off ends that; its bytes never change. | rig |
| 8 | Going back activates the former script; cowlook's rules are kept and can be activated again. Without a former script nothing is offered and nothing changes. | container |
| 9 | Spam-flagged mail reaches Junk whatever rules, reply, forwarding or previous script exist. | rig |
| 10 | An automatic reply is sent at most once per sender and interval, only within the period, and never to mailing lists or automatic messages; outside senders receive only the external text, also with a forged internal From line. Turning it on beside a previous script with `vacation` is refused, and the offered combined action works. | container |
| 11 | Renaming a folder in cowlook updates all rules that use it; a rename by another client is followed after the next read; deleting it marks the rules and changes nothing else. A new alias is in the script after the next grant refresh. | container |
| 12 | A redirect to a domain outside the operator's list is refused in a rule, in forwarding and at restore. Every added target is in the audit log, whoever added it. | container |
| 13 | The fuzz targets run for 24 hours without crash, hang or unbounded memory. User text containing quotes, backslashes, line breaks or `${…}` never changes the structure of the script. | nightly |

## 16. Needs from the API

Document 05 serves these (its coverage table uses the same numbers).

1. **State:** the states of 2.2 with script names, the stale marker, warnings and the redirect targets with their origin (9.5), also as account facts for the banners in the mail view.
2. **Versions:** one ETag per document (9.2).
3. **Taking over:** name, text and findings of the foreign and the previous script; `take-over` with `includePrevious`, conditional on the revision shown, which also activates cowlook's script again; the same member when the rule set is saved; `release`; `restore` from the previous version and after an external change.
4. **Settings:** the fields of 11.1 and 11.2; `includePrevious: false` in the request that switches the reply on (10.4).
5. **Folders:** which rules use a folder, for the warning before deletion.
6. **Problem codes:**

| Error kind (9.6) | Code in document 05 |
|---|---|
| `rules/backend-unavailable`, `rules/auth-denied` | `provider-unreachable`, `permission-denied` |
| `rules/conflict` | `state-mismatch` with `currentEtag` |
| `rules/foreign-active-script`, `rules/modified-externally` | `rules-foreign-script` with the state |
| `rules/two-replies`, `rules/read-only` | `conflict` with a reason |
| `rules/validation`, `rules/unsupported` | `validation-failed`, `unsupported-by-account` |
| `rules/script-rejected`, `rules/provider-error` | `rules-script-rejected`, `provider-refused` |
| `rules/limit-exceeded`, `rules/quota` | `limit-exceeded`, `over-quota` |
| `rules/policy-violation` | `policy-violation` |

## 17. Needs from storage

1. Rebuildable, per account, kept in memory: the last script bytes, revision and state; the model; name, bytes and findings of the previous or foreign script; time of the last read; a change value per document.
2. Durable, per account: what cowlook wrote last, one previous version (bytes, and whether cowlook wrote them), the known redirect targets, the time (`core.rule_version`).
3. Audit entries (9.5).
4. Folder ids in rules are the durable container ids (D-61).

No job, ledger, version list, pending import or list of additional addresses is needed in R1. The lock of 9.2 is held in the process.

## 18. Configuration needs

Key names and defaults belong to document 12.

1. Per back end: ManageSieve host and port; the list of allowed external domains (13.3).
2. Global: one switch for rules, automatic replies and forwarding together (`Features:Rules`).
3. R2: guard header name and value, TLS details for other servers, further internal domains.

Everything else in this document is a constant (D-115); the client learns the limits it needs from the capability flags.

## 19. Open issues

| # | Issue | Depends on | Handling here |
|---|---|---|---|
| 1 | A script SOGo really wrote as previous script, and SOGo saving its filters meanwhile | G7 rows 3 to 5 | 6.5, with the fallback of row 3 |
| 2 | An out-of-office message set on a phone while cowlook's own reply is on leaves mail unanswered until the user reacts | Q37 | 10.4: detected, not prevented |
| 3 | Administrators' prefilters and postfilters are invisible to users | R04 | A note on the Rules page |
| 4 | A rule whose folder another program renamed | 04, 8.2 | The warning `missing-folder`; following it needs folders that are recognised again |
