# 07 - Mail rules: Outlook rule model, Sieve + ManageSieve, Graph messageRules and a round-trippable unified rule model

> cowlook research report | 2026-12-26 | status: draft, not yet cross-verified

Abbreviations for evidence pointers: `RC` = roundcubemail@59c64c8 `plugins/managesieve/`, `NC` = nextcloud-mail@5d0a91f, `SOGO` = sogo@9e2adee, `MC` = mailcow-dockerized@2dbcac6, `MK` = MailKit@ef48b9f, `PH` = dovecot/pigeonhole tag release-0.5.21 (GitHub raw), `TMS` = Transiever.ManageSieve@8a594fe, `TSR` = Transiever.SieveRuler@2884732, `WINO` = Wino-Mail@da19d39. All URLs accessed 2026-12-26.

## 1. Executive summary

- **Three rule back ends, one model.** mailcow and most IMAP servers expose rules as one active Sieve script over ManageSieve (RFC 5804); Microsoft accounts expose per-rule REST objects (`messageRule`); plain IMAP has nothing. cowlook needs a provider-neutral model plus per-account capability flags.
- **Graph `messageRule` is a good vocabulary, not a good canonical schema.** It is a flat property bag (30 predicates, 11 actions), AND-only, "contains"-only, and lacks things the Outlook web UI itself offers (received-date conditions, pin, mark as junk, flag actions). Use a typed predicate/action list that is a superset and maps losslessly to Graph.
- **Almost the whole Outlook rule dialog is expressible in Sieve on mailcow.** Pigeonhole 0.5.21 enables body, copy, date, relational, imap4flags, mime, variables, include, duplicate by default; mailcow adds editheader and vacation-seconds. Not expressible: forward as attachment, a true "forward", approval/RMS message types, "sender is in my contacts", alerts/sounds.
- **No mature .NET library exists.** NuGet has one young ManageSieve client (Transiever.ManageSieve 1.5.0, MIT, first release 2026-06) and no general Sieve parser. Recommendation: write a small ManageSieve client (estimate: about 1,000 lines, reusing MailKit's public SASL classes) and an own lossless Sieve parser/serialiser.
- **Prior art fails in three different ways.** Roundcube parses the script back and silently drops what it does not understand; Nextcloud Mail embeds JSON in comments and never parses; SOGo keeps the model in its own database, regenerates script `sogo` wholesale and sidelines foreign scripts.
- **Recommended round trip:** cowlook owns a script named `cowlook`, embeds the rule model per rule in marker comments with a hash, preserves everything it does not own verbatim as "custom Sieve" blocks, detects external edits by hash, and imports foreign scripts by parsing. The server script is the source of truth; cowlook's database is a cache plus history.
- **Coexistence with SOGo works by design:** SOGo does not activate its script while a differently named script is active, unless the user presses "Let SOGo handle everything" (`SOGO SoObjects/SOGo/SOGoSieveManager.m:922`).
- **mailcow execution order matters:** the global after-script (spam to Junk, plus-tags, duplicate discard) only runs while "keep" is still in effect. A user rule that files a message bypasses the Junk filing. cowlook should emit a spam guard prologue.
- **"Run rule now" must be a cowlook executor.** Dovecot's FILTER=SIEVE is not loaded in mailcow, is marked experimental, ignores before/after scripts, and MailKit cannot send the command. Graph has no run-now API.
- **Rules on new mail for plain IMAP accounts** need always-on sync and credentials at rest; new Outlook itself offers no rules for third-party accounts. Recommend: not in v1.
- **Auto-reply, forwarding and blocked/safe senders** fit the same mechanism as managed sections of the cowlook script; on Graph only auto-reply (mailboxSettings) and rules exist, forwarding must be a rule, junk lists are not available in v1.0.
- **Permissions for Graph:** `MailboxSettings.ReadWrite` covers both messageRules and automatic replies.

## 2. Findings

### 2.1 Outlook on the web rules as the UI target

**Location and list.** Settings > Mail > Rules, next to the sibling pages Sweep and Junk email (screenshot `research/ui-refs/mail/outlookcom-settings-junkemail.png`). The list has "+ Add new rule"; each row shows an enable toggle, the name, a generated natural-language sentence, and icons for run rule now, move up, move down, edit, delete (`research/ui-refs/mail/enable-disable-rule.png`; https://support.microsoft.com/en-us/outlook/mail/manage-email-messages-by-using-rules-in-outlook).

**Dialog.** Title "Rules", buttons Save / Discard, then three numbered steps: (1) "Name your rule", (2) "Add a condition" with "Add another condition", (3) "Add an action" with "Add another action", then "Add an exception" and the check box "Stop processing more rules" (`research/ui-refs/mail/owa-createruledialog.png`). Microsoft: "Every rule needs at least three things: a name, a condition, and an action" and "By default, the Stop processing more rules option is turned on". A quick path exists from the message context menu (Rules > Create rule: move all mail from this sender to a folder, "More options" opens the dialog).

**Conditions** (also the exception list). Source: dropdown pasted by a user on Microsoft Q&A, 2024-02 (https://learn.microsoft.com/en-us/answers/questions/e0d3538b-5db4-43f2-a550-cf6633c84997/); group names confirmed by a 2026 walkthrough. Treat as medium confidence until topic 11 verifies against the live UI.

| Group | Options |
|---|---|
| People | From; To |
| My name is | I'm on the To line; I'm on the Cc line; I'm on the To or Cc line; I'm not on the To line; I'm the only recipient |
| Subject | Subject includes; Subject or body includes |
| Keywords | Message body includes; Sender address includes; Recipient address includes; Message header includes |
| Marked with | Importance; Sensitivity |
| Message includes | Flag; Type; Has attachment |
| Message size | At least; At most |
| Received | Before; After |
| All messages | Apply to all messages |

**Actions.** Source: third-party walkthrough of the 2026 UI (https://technologydots.com/create-outlook-online-inbox-rules/), consistent with the cloud-only parameters of `New-InboxRule` (PinMessage, PermanentDelete, FlagMessage, ClearFlag, CompleteFlag, ClearCategories, DisplayAlert, PlaySound).

| Group | Options |
|---|---|
| Organize | Move to; Copy to; Delete; Pin to top; Permanent delete |
| Mark message | Mark as read; Mark as Junk; Mark with importance; Categorize; Clear categories; Clear flag; Complete flag; Flag message |
| Route | Forward to; Forward as attachment; Redirect to |
| Notify | Display desktop alert; Play a sound |

**Semantics.** Conditions are ANDed, several values inside one condition are ORed, any matching exception cancels the rule. Rules run top to bottom in list order on arrival in the Inbox. "Type" values per `New-InboxRule -MessageTypeMatches`: AutomaticReply, AutomaticForward, Encrypted, Calendaring, CalendaringResponse, PermissionControlled, Voicemail, Signed, ApprovalRequest, ReadReceipt, NonDeliveryReport (https://learn.microsoft.com/en-us/powershell/module/exchangepowershell/new-inboxrule?view=exchange-ps). Forward creates a new message from the user; redirect "keeps the original sender on the From line".

**Limits.** Exchange Online: all inbox rules of a mailbox share 256 KB; a redirect rule may have at most 10 recipients ("Forwardee limit") and a message is auto-redirected at most once (https://learn.microsoft.com/en-us/office365/servicedescriptions/exchange-online-service-description/exchange-online-limits). New Outlook "does not support rules for managing third-party accounts like Gmail, Yahoo, and iCloud". Outlook.com: "you can't run inbox rules on existing messages".

**Adjacent features.**
- *Sweep*: per-sender clean-up from the command bar, not available in Junk, Drafts, Sent, Deleted. Four choices (labels from third-party guides): move all messages from the folder; move all and any future messages; always keep the latest and move the rest; always move messages older than 10 days. Model per `New-SweepRule`: Sender, SourceFolder, DestinationFolder (default Deleted Items), KeepLatest or KeepForDays, Enabled. "Sweep rules run once per day. Inbox rules run as soon as email arrives in your mailbox." (https://support.microsoft.com/en-us/outlook/organize-your-inbox-with-archive-sweep-and-other-tools-in-outlook-on-the-web).
- *Automatic replies*: on/off, optional time period, internal message, optional external message (all or contacts only).
- *Forwarding*: "Enable forwarding", address, "Keep a copy of forwarded messages".
- *Junk email*: "Blocked senders and domains", "Safe senders and domains", safe mailing lists, filter "Only trust email from addresses in my Safe senders and domains list and Safe mailing lists", "Trust email from my contacts". Limits: 1,024 safe entries, 510 KB total (https://learn.microsoft.com/en-us/defender-office-365/configure-junk-email-settings-on-exo-mailboxes).

### 2.2 Microsoft Graph `messageRule`

Endpoint `/me/mailFolders/inbox/messageRules` (list, get, create, update, delete; no reorder, no run). Rule properties: `id`, `displayName`, `sequence` (Int32 order), `isEnabled`, `isReadOnly`, `hasError`, `conditions`, `exceptions` (both `messageRulePredicates`), `actions` (https://learn.microsoft.com/en-us/graph/api/resources/messagerule?view=graph-rest-1.0).

**Predicates (30):** `bodyContains`, `bodyOrSubjectContains`, `categories`, `fromAddresses`, `hasAttachments`, `headerContains`, `importance`, `isApprovalRequest`, `isAutomaticForward`, `isAutomaticReply`, `isEncrypted`, `isMeetingRequest`, `isMeetingResponse`, `isNonDeliveryReport`, `isPermissionControlled`, `isReadReceipt`, `isSigned`, `isVoicemail`, `messageActionFlag`, `notSentToMe`, `recipientContains`, `senderContains`, `sensitivity`, `sentCcMe`, `sentOnlyToMe`, `sentToAddresses`, `sentToMe`, `sentToOrCcMe`, `subjectContains`, `withinSizeRange` (KB).

**Actions (11):** `assignCategories`, `copyToFolder`, `delete`, `forwardAsAttachmentTo`, `forwardTo`, `markAsRead`, `markImportance`, `moveToFolder`, `permanentDelete`, `redirectTo`, `stopProcessingRules`. Folders are Graph folder IDs.

**Assessment.** Strengths: stable names, the Outlook AND/OR/exception semantics, `isReadOnly` and `hasError` state. Weaknesses as a canonical model: one property per predicate type (no repetition, no negation, no match-any, substring match only, `headerContains` cannot name a header); no ordered action list; missing versus the web UI: received before/after, pin, mark as junk, flag/clear actions, alerts; several predicates are meaningless outside Exchange. A client that rebuilds `conditions` from a smaller model risks dropping predicates on PATCH; Wino-Mail reads only six predicate types and writes the rule back from that subset (`WINO src/Wino.Providers.Outlook/Synchronizers/OutlookSynchronizer.cs:5769-5770, 5802-5842`). Whether Graph merges or replaces the nested object is UNVERIFIED. Conclusion: adopt Graph's names and semantics, model predicates and actions as typed lists, and keep the raw provider object next to each rule.

### 2.3 Mapping to Sieve

"PH" column: available in mailcow's Pigeonhole 0.5.21.1 for user scripts. Default-enabled extensions per `PH src/lib-sieve/sieve-extensions.c:115-128`: fileinto, reject, envelope, encoded-character, vacation, subaddress, comparator-i;ascii-numeric, relational, regex, imap4flags, copy, include, body, variables, enotify, environment, mailbox, date, index, ihave, duplicate, mime, foreverypart, extracttext. mailcow adds `+notify +imapflags +vacation-seconds +editheader` (`MC data/conf/dovecot/dovecot.conf:218`). Registered but off: spamtest, virustest, special-use, mboxmetadata, servermetadata (`sieve-extensions.c:150-157`); ereject is "unfinished" (`sieve-extensions.c:188-190`); replace, enclose, extlists, mailboxid, fcc do not exist in 0.5.21.

| Outlook / Graph | Sieve | Extension | PH | Caveat |
|---|---|---|---|---|
| From / `fromAddresses` | `address :is :all "from" [...]` | base | yes | addr-spec only, no directory resolution |
| To / `sentToAddresses` | `address :is ["to","cc"] [...]` | base | yes | Bcc invisible; `envelope "to"` gives the delivery address |
| My name on To, Cc, To or Cc, not on To | `address :is "to" [own addresses]`, `not ...` | base | yes | needs the full alias list (topic 03); wildcard identities need `:matches` or `:domain`; regenerate when aliases change |
| Only recipient / `sentOnlyToMe` | above plus `address :count "eq" :comparator "i;ascii-numeric" ["to","cc"] "1"` | relational | yes | RFC 5231 section 4.2 |
| Subject includes | `header :contains "subject" [...]` | base | yes | case-insensitive for ASCII only (i;ascii-casemap) |
| Body includes | `body :text :contains [...]` | body | yes | text parts only, costly |
| Subject or body | `anyof(header..., body...)` | body | yes | |
| Sender / recipient address includes | `address :contains "from"` or `["to","cc"]` | base | yes | use `header` to include display names |
| Header includes / `headerContains` | `header :contains "<name>" [...]` | base | yes | Graph means any header; Sieve must name it |
| Importance | `header :is "importance" "high"`, `header :matches "x-priority" ["1*","2*"]` | base | yes | header conventions |
| Sensitivity | `header :is "sensitivity" [...]` | base | yes | normal means header absent |
| Flag / `messageActionFlag` | `header :contains "x-message-flag" ...` | base | partial | Exchange-specific header, heuristic |
| Type | per type: `Auto-Submitted`, `Content-Type` (multipart/signed, pkcs7-mime, multipart/report report-type), `header :mime :anychild :contenttype` for text/calendar plus method | mime | partial | heuristics; approval request and permission controlled not expressible |
| Has attachment | `header :mime :anychild :contains "Content-Disposition" "attachment"` | mime | yes | heuristic (inline images, signatures); idiom also used by `TSR .../SieveGenerator.cs:160` |
| Size at least / at most | `not size :under N` / `not size :over N` | base | yes | K, M, G are 1024-based |
| Received before / after (not in Graph) | `currentdate :value "lt"/"ge" "date" "YYYY-MM-DD"` | date, relational | yes | evaluated at delivery |
| Sender in an address list / contacts | none (extlists missing) | - | no | only by inlining addresses |
| Apply to all | no `if` | base | yes | |
| Move to | `fileinto "Folder"` (`:create` optional) | fileinto, mailbox | yes | by name, UTF-8, delimiter `/` on mailcow; renames break rules |
| Copy to | `fileinto :copy` | copy | yes | |
| Delete | `fileinto "<Trash>"` | fileinto | yes | resolve special-use name when generating |
| Permanent delete | `discard` | base | yes | irreversible |
| Pin to top (not in Graph) | `addflag "<pin keyword>"` | imap4flags | yes | needs a cowlook keyword convention |
| Mark as read | `addflag "\\Seen"` | imap4flags | yes | emit before fileinto |
| Mark as Junk (not in Graph) | `fileinto "<Junk>"` | fileinto | yes | no rspamd learning at delivery |
| Mark importance | `deleteheader` + `addheader "Importance"` | editheader | yes on mailcow | off by default in Pigeonhole; alters the stored message |
| Categorize, flag, clear flag | `addflag` / `removeflag` keyword or `\\Flagged` | imap4flags | yes | category to keyword mapping needed; "complete flag" has no IMAP equivalent |
| Forward to | approximated by `redirect :copy` | copy | yes | Sieve cannot compose a forward; DMARC issues; `sieve_max_redirects` |
| Forward as attachment | none | - | no | |
| Redirect to | `redirect :copy` (Outlook keeps a copy) | copy | yes | mailcow sets envelope sender to the recipient (`dovecot.conf:201`) |
| Stop processing | `stop;` | base | yes | ends the user script only |
| Alert, sound | none (client side) | - | no | |

Sieve-only features worth exposing as "advanced" because imported scripts contain them: `anyof`, `:is`/`:matches`/`:regex`, `reject`, `envelope`, `notify`, `duplicate`.

**mailcow limits:** script 1 MB, 101 actions and 100 redirects per execution, unlimited scripts and storage (`dovecot.conf:219-223`); Pigeonhole defaults are 1 MB, 32 actions, 4 redirects.

**Execution order on mailcow** (`dovecot.conf:228-231`, `MC data/conf/dovecot/global_sieve_before`): global before, mailcow UI prefilter, user's active ManageSieve script, mailcow UI postfilter, global after. Dovecot: 'the next script is only executed if an implicit or explicit "keep" is in effect' (https://doc.dovecot.org/2.3/_sources/configuration_manual/sieve/configuration.rst.txt; code: `PH src/lib-sieve/sieve.c:829-830`). The global after-script files `X-Spam-Flag: YES` mail into Junk, handles plus-tags and discards duplicates (`MC data/conf/dovecot/global_sieve_after`). The mailcow UI filters live in MySQL (`sieve_filters`, `MC data/web/inc/functions.mailbox.inc.php:206-304`) and are invisible to ManageSieve.

### 2.4 ManageSieve and .NET options

**Protocol (RFC 5804).** Line based, port 4190, SRV `_sieve._tcp`. Greeting and CAPABILITY list `IMPLEMENTATION`, `SASL`, `SIEVE` (extension list), `STARTTLS`, `MAXREDIRECTS`, `NOTIFY`, `VERSION`. Commands: STARTTLS, AUTHENTICATE (SASL exchange, base64 in strings; the RFC mandates STARTTLS and SCRAM-SHA-1, real servers mostly offer PLAIN/LOGIN), LOGOUT, CAPABILITY, HAVESPACE, PUTSCRIPT, LISTSCRIPTS, SETACTIVE, GETSCRIPT, DELETESCRIPT, and with `VERSION "1.0"` also RENAMESCRIPT, CHECKSCRIPT, NOOP (optional UNAUTHENTICATE). Client literals are non-synchronising `{n+}`. Responses OK / NO / BYE with codes QUOTA, QUOTA/MAXSCRIPTS, QUOTA/MAXSIZE, ACTIVE, NONEXISTENT, ALREADYEXISTS, WARNINGS, TRYLATER, AUTH-TOO-WEAK, ENCRYPT-NEEDED.
- *Single active script*: "Users may have zero or one active script" (section 1.4); `SETACTIVE ""` disables filtering; the active script cannot be deleted.
- *Names*: UTF-8, no control characters, servers must accept 128 characters (section 1.6).
- *PUTSCRIPT* validates and replaces atomically: "The old script MUST NOT be overwritten if PUTSCRIPT fails" (section 2.6).
- *CHECKSCRIPT* validates without storing and without quota check; errors are human-readable text that "SHOULD contain ... the line number" (section 2.12). Roundcube extracts them with `/line (\d+):(.*)/i` (`RC lib/Roundcube/rcube_sieve.php:186-196`).
- *No ETag or compare-and-swap*: concurrency can only be get, compare, put.

**mailcow specifics.** `auth_mechanisms = plain login`, `disable_plaintext_auth = yes` (`dovecot.conf:10,15`), so STARTTLS is mandatory; the certificate is issued for the public host name, so a client connecting to `dovecot:4190` needs a configurable name check. SOGo connects with `sieve://<net>.250:4190/?TLS=YES&tlsVerifyMode=none` (`MC data/Dockerfiles/sogo/bootstrap-sogo.sh:46`). ManageSieve login is gated per mailbox and per app password by `sieve_access` (`MC tests/php/Auth/AppPasswordLoginTest.php:18`, `MC data/web/api/openapi.yaml:570`).

**Libraries (NuGet search API, GitHub search).**

| Candidate | Version, date | Licence | Assessment |
|---|---|---|---|
| Transiever.ManageSieve | 1.5.0, 2026-09-21 (first 2026-06-28) | MIT | net10.0, async, full RFC 5804 command set, PLAIN, SCRAM-SHA-256(-PLUS), OAUTHBEARER, EXTERNAL, Testcontainers tests against Dovecot. One maintainer, 1 star, about 3,800 downloads. Blocker for mailcow: "The public client always uses platform TLS validation" (`TMS src/Transiever.ManageSieve/README.md:142-145`); no built-in LOGIN or XOAUTH2 |
| Transiever.SieveRuler | 1.3.0, 2026-11-17 | MIT | JSON rules to Sieve with managed region and hashes; only 6 condition and 5 action types (`TSR docs/rules-and-metadata.md:25-43`). Good design reference, too narrow |
| devio/MgSieve | 2018 | none | abandoned |
| GCore.Antlr.Grammers.Sieve | 1.5969.18, 2021-12 | WTFPL | prebuilt ANTLR grammar only, stale |
| "Sieve" (8.8 M downloads) | - | - | unrelated (API filtering library) |
| MailKit | 5.2.0 | MIT | no ManageSieve, no Sieve; SASL classes are public and reusable (`MK MailKit/Security/SaslMechanism.cs:49,389`) |

**Recommendation.** Write an own client: transport with `SslStream` STARTTLS and a certificate-validation policy from configuration, a tokenizer for quoted strings and literals, the 14 commands, SASL through MailKit's `SaslMechanism` (PLAIN, LOGIN, SCRAM, OAUTHBEARER, XOAUTH2). Size reference: Transiever's client, reader and transport total about 1,450 lines. Write an own Sieve parser as well: the RFC 5228 grammar is small and uniform (command = identifier, arguments, `;` or block), so a lossless syntax tree with source spans and comments is a few hundred lines; rule recognition is a separate layer on top.

### 2.5 Round-trip strategies in prior art

| | Roundcube | Nextcloud Mail | SOGo |
|---|---|---|---|
| Model lives in | the script text only | JSON inside the script | SOGo user preferences (`SOGoSieveFilters`, `Vacation`, `Forward`; `SOGO SoObjects/SOGo/SOGoUserDefaults.m:995-1022`) |
| Metadata | `# rule:[name]` before each `if` (`RC lib/Roundcube/rcube_sieve_script.php:247,644`); disabled rule = `if false # <tests>` (`:394,727`) | marker lines `### Nextcloud Mail: Filters ### DON'T EDIT ###` and `# FILTER: <json>` (`NC lib/Service/MailFilter/FilterBuilder.php:21-22,126`); same for vacation with `# DATA:` (`NC lib/Service/OutOfOffice/OutOfOfficeParser.php:22-23`) | none |
| Parse-back | yes, own tokenizer; `elsif` becomes `if` plus `stop` (`RC lib/Roundcube/rcube_sieve.php:413-433`) | never; only finds the markers (`NC lib/Service/MailFilter/FilterParser.php:32-65`) | never |
| Foreign content | unknown tests are skipped, nested `if` is ignored (`rcube_sieve_script.php:925-927`); on save it is gone. Own fixture: a nested vacation rule and an if/elsif/else tree disappear (`RC tests/src/parser_nesting` versus `parser_nesting.out`); free comments are dropped (`parser_comments.out`) | everything outside the markers is kept verbatim ("untouched script"); generated rules are appended after it | other scripts are left alone but lose activation |
| Script | active one, else first, else creates `roundcube` and activates it (`RC lib/Roundcube/rcube_sieve_engine.php:278-287,3436-3459`); several "filter sets" | active script, else `nextcloud` (`NC lib/Service/SieveService.php:56-57`) | always `sogo` (`SOGoSieveManager.m:63`); SETACTIVE "", DELETESCRIPT, PUTSCRIPT, SETACTIVE (`:1337-1363`), a window without filtering |
| Disabled rules | kept in the script | kept in the JSON, no code | kept in preferences, no code (`:677`) |
| External edits | implicit (always re-parsed) | not detected; edits inside the markers are overwritten | not detected; if another script is active SOGo uploads but does not activate (`:854-871,922`) and shows "An external Sieve script is active ... Let SOGo handle everything" (`SOGO UI/Templates/PreferencesUI/UIxPreferences.wox:1498-1512`) |
| Raw editing | yes (`managesieve_raw_editor`, `rcube_sieve_engine.php:513-535`) | yes, whole active script (`NC lib/Controller/SieveController.php:67-98`) | no |
| Validation | PUTSCRIPT only | PUTSCRIPT only; own validator: 3 fields, 3 operators (`NC lib/Service/MailFilter/FilterValidator.php:16-25`) | PUTSCRIPT only |
| Vacation dates | `currentdate :value "ge"/"le"` (`RC lib/Roundcube/rcube_sieve_vacation.php:880-903`) | same, UTC iso8601 (`OutOfOfficeParser.php:118-120`) | same when date and relational exist, else a cron job rewrites the script (`MC docker-compose.yml:251`) |

A fourth, newer design (`TSR src/Transiever.SieveRuler/Services/SieveImporter.cs:14-21`, `SieveScriptComposer.cs:107-125`): a managed region `# BEGIN SIEVERULER RULES v1` holding base64 JSON plus `# Metadata-SHA256:` and `# Body-SHA256:` lines, so edits inside the region are detected; foreign rules are imported as "external" with source spans; all requires are merged into one leading statement; composition is blocked when foreign code ends in an unconditional `stop` before the region.

### 2.6 Run rule now, and accounts without ManageSieve

**FILTER=SIEVE.** Pigeonhole 0.5.2 added a vendor IMAP capability: `UID FILTER SIEVE SCRIPT {literal} <search keys>` runs an inline script over matching messages of the selected mailbox; variants DELIVERY, PERSONAL name, GLOBAL name; per-message `FILTERED` responses; vacation and reject are ignored, redirect is executed, cancelled keep sets `\Deleted` (`PH doc/rfc/draft-bosch-imap-filter-sieve-00.txt` sections 3.2, 4). It would give exact Sieve semantics, but: mailcow loads `imap_sieve` and not `imap_filter_sieve` (`MC data/Dockerfiles/dovecot/docker-entrypoint.sh:116,121`); the plugin text says "This plugin is experimental and the specification is likely to change" and "The sieve_before and sieve_after scripts are currently ignored" (`PH doc/plugins/imap_filter_sieve.txt`); MailKit can detect it (`MK MailKit/Net/Imap/ImapCapabilities.cs:175`, `Contains("FILTER=SIEVE")`) but cannot send it because `ImapEngine` and `ImapCommand` are internal (`MK MailKit/Net/Imap/ImapEngine.cs:143`). Verdict: optional optimisation behind a capability flag, not the baseline.

**cowlook executor.** One evaluator for the unified model, used for run-now on every provider:
1. Candidate selection: query the sync cache for cached facts (sender, recipients, subject, size, date, flags, has-attachment); use IMAP SEARCH (`FROM`, `TO`, `CC`, `SUBJECT`, `BODY`, `HEADER`, `LARGER`, `SMALLER`, `SINCE`, `BEFORE`, `KEYWORD`) or Graph `$filter`/`$search` only for body and uncached headers.
2. Exact evaluation in process (IMAP SEARCH is substring-only and cannot express "only recipient" or has-attachment).
3. Actions through the normal mail command pipeline: UID MOVE / COPY / STORE, keywords, expunge; Graph move, copy, patch.
4. A background job with dry-run count, progress, cancel, and a ledger keyed by rule, message and folder for idempotent resume (pattern from `WINO src/Wino.Core.Domain/Entities/Mail/MailFilter.cs:101-123`).

Limits: scope is the current folder (Outlook: Inbox); only mailbox-local actions by default. Redirect, forward and mark-importance on existing mail should be excluded (bulk re-sending, loops, IMAP messages are immutable). Semantics can differ slightly from the server's Sieve engine (comparators, MIME decoding).

**New-mail rules for plain IMAP.** Possible only as "cowlook-executed rules": IDLE on the Inbox while nobody is logged in, a UID watermark for catch-up, and SMTP submission for redirects. Costs: credentials stored at rest (conflicts with pass-through authentication), rules run late and only while cowlook is up, other clients see the message first, loop and backscatter risk for redirect and auto-reply. Wino-Mail does this for a desktop client (`RunsLocalMailRules`, `WINO src/Wino.Core.Domain/Models/Accounts/MailProviderTraits.cs:88-91`); Microsoft does not. Sweep's "keep latest" and "older than N days" need the same scheduler on every provider: Sieve has no time trigger, and no sweep API was found in Graph v1.0.

### 2.7 Auto-reply, forwarding, blocked and safe senders

| Setting | Sieve (managed sections of the cowlook script) | Graph |
|---|---|---|
| Auto-reply | `vacation :days N :subject :from :addresses [aliases] (:mime) "text"` inside `currentdate :value "ge"/"le" "iso8601"` (UTC) for the period; internal versus external by sender domain test; skip lists and auto-submitted mail. Always emit `:days` (mailcow default period is 60 s, minimum 5 s, `dovecot.conf:225-227`). `:addresses` is required for aliases because mailcow checks the recipient (`mailcow-dockerized-docs docs/manual-guides/Dovecot/u_e-dovecot-catchall_vacation.en.md`). "Contacts only" audience not available | `PATCH /me/mailboxSettings` `automaticRepliesSetting`: `status` disabled, alwaysEnabled, scheduled; `scheduledStartDateTime`, `scheduledEndDateTime`; `internalReplyMessage`, `externalReplyMessage` (HTML); `externalAudience` none, contactsOnly, all. Permission `MailboxSettings.ReadWrite` |
| Forwarding | early statement: `redirect :copy "addr";` (keep copy) or `redirect "addr"; stop;` (no copy); honour `MAXREDIRECTS`; optional admin policy for allowed domains (SOGo and Roundcube have one) | not in `mailboxSettings` (its nine properties cover automatic replies, locale, formats, time zone, working hours, archive folder, delegate options and mailbox purpose). Use a messageRule without conditions and `forwardTo` or `redirectTo`; no copy = add `delete`. Limit 10 recipients; tenants may block external auto-forwarding |
| Blocked senders | prologue: `if address :is :all "from" [...] { fileinto "<Junk>"; stop; }`, domains with `:domain` | no API in v1.0. `markAsJunk` (beta) is deprecated; `reportMessage` reports and moves one message. Emulate with a rule `fromAddresses` to Junk, or mark unsupported |
| Safe senders | must override mailcow's after-script: safe sender and no rule filed the message, then `fileinto "INBOX";` (cancels keep, so the Junk filing is skipped); needs a `variables` flag set by filing rules | not available |
| Spam guard (mailcow) | prologue: `if allof(header :contains "X-Spam-Flag" "YES", not <safe test>) { stop; }` so spam skips user rules and still reaches Junk | n/a (Exchange filters junk before rules) |

mailcow also has rspamd-level per-mailbox allow/deny lists in its API (`MC data/web/api/openapi.yaml:13269,13316,13351`), stronger than Sieve but outside pass-through authentication.

### 2.8 Unified schema, capabilities, errors

```json
{ "accountId": "acc1", "etag": "sha256:9f2c...",
  "backend": { "kind": "sieve", "script": "cowlook", "active": true, "ownership": "managed" },
  "items": [
    { "kind": "rule", "id": "r_01JF", "name": "Newsletters", "enabled": true, "stopProcessing": true,
      "match": "all",
      "conditions": [
        { "type": "from", "addresses": ["news@example.org"] },
        { "type": "subject", "op": "contains", "values": ["[list]", "digest"] },
        { "type": "recipientIsMe", "scope": "toOrCc" },
        { "type": "size", "minBytes": 1048576 } ],
      "exceptions": [ { "type": "hasAttachment" } ],
      "actions": [
        { "type": "markAsRead" },
        { "type": "categorize", "categories": ["Blue"] },
        { "type": "moveToFolder", "folderId": "f_42" } ],
      "state": { "origin": "cowlook", "editable": true, "hasError": false, "warnings": [] },
      "providerData": null },
    { "kind": "rawBlock", "id": "x_7", "language": "sieve", "editable": "rawOnly",
      "summary": "Custom Sieve, 6 lines", "text": "if header :regex ..." } ] }
```

- Condition types: `from`, `to`, `senderAddress`, `recipientAddress`, `recipientIsMe` (to, cc, toOrCc, notTo, only), `subject`, `body`, `subjectOrBody`, `header` (optional `name`), `importance`, `sensitivity`, `flag`, `messageType`, `hasAttachment`, `size`, `received`, `category`, `all`. Text types carry `op` (contains by default; is, matches, regex where supported) and `values` (ORed).
- Action types: `moveToFolder`, `copyToFolder`, `delete`, `permanentDelete`, `pin`, `markAsRead`, `markAsJunk`, `markImportance`, `categorize`, `clearCategories`, `flag`, `clearFlag`, `forwardTo`, `forwardAsAttachmentTo`, `redirectTo`, `reject`. Order is significant.
- Separate resources: `autoReply`, `forwarding`, `junk` (blocked, safe), plus `script` (raw text) and `runs` (executor jobs).
- API shape: per-rule create, update, delete, reorder with `If-Match: etag`; the server serialises writes per account.

**Capabilities** (computed from provider kind, ManageSieve `SIEVE` list, `MAXREDIRECTS`, `VERSION`, IMAP capabilities, and configuration policy):

```json
{ "rules": { "supported": true, "backend": "sieve", "takeoverRequired": false,
    "matchAny": true, "operators": ["contains","is","matches","regex"],
    "conditions": { "body": true, "hasAttachment": "heuristic", "received": true,
                    "headerAnyName": false, "messageType": ["automaticReply","meetingRequest","signed","encrypted"] },
    "actions": { "markImportance": true, "forwardAsAttachmentTo": false, "pin": true,
                 "redirectTo": { "max": 100, "allowedDomains": null } },
    "rawScript": true, "runNow": "executor", "maxScriptBytes": 1048576 },
  "autoReply": { "supported": true, "schedule": true, "externalAudience": ["none","all"], "html": true },
  "forwarding": { "supported": true, "keepCopy": true }, "junkLists": { "blocked": true, "safe": true },
  "sweep": { "once": true, "scheduled": false } }
```

**Errors** (RFC 9457 problem details, `type` suffix): `rules/backend-unavailable` (connect, TLS, TRYLATER), `rules/auth-denied` (login refused, `sieve_access` off, Graph consent missing), `rules/conflict` (etag mismatch: changed elsewhere, returns the new state), `rules/foreign-active-script` (take-over decision needed), `rules/validation` (per rule and field), `rules/unsupported` (capability list), `rules/script-rejected` (server text plus line mapped to a rule id through a generated source map), `rules/quota` (QUOTA codes; Exchange 256 KB), `rules/read-only` (Graph `isReadOnly`), `rules/provider-error` (Graph `hasError`), `rules/missing-folder`.

## 3. Implications and recommendations for cowlook

1. **Canonical model**: typed predicate and action lists as in 2.8, superset of Graph, with `providerData` and `rawBlock`. Alternative "Graph schema as is" is rejected (2.2). The UI shows exactly the Outlook lists by default and reveals Sieve-only options only where a rule already uses them or in an advanced mode.
2. **Script ownership**: one script, name from configuration (default `cowlook`), activated by cowlook. Never modify a script cowlook does not own. Rejected: editing the active script in place (SOGo deletes and recreates `sogo`; Roundcube strips comments).
3. **Embedding**: one leading `require`, then sections in fixed order: junk and spam guard, forwarding, auto-reply, rules, safe-sender epilogue. Each rule: `# rule:[Name]` (Roundcube-compatible), `# cowlook:rule <compact JSON with id, generator version, body hash>`, then the `if`. Disabled rules use Roundcube's `if false # ...` form so the script stays readable elsewhere.
4. **External edits**: remember the SHA-256 of the last script seen; on every read compare; before PUTSCRIPT re-read and compare, else return `rules/conflict`. Per-rule hash mismatch: re-recognise that rule, or demote it to a raw block. Missing markers (for example after a Roundcube save): full re-import.
5. **Import and take-over**: parse the active foreign script; recognised top-level `if` rules become rules (names from `# rule:[...]`, Ingo and Open-Xchange `## Flag:` comments), vacation and unconditional redirect idioms become settings, everything else becomes raw blocks in original order. Save as `cowlook`, activate, leave the old script inactive as a rollback point. Optional "chain" mode: `include :personal :optional "<old>"` in front of the managed region when another tool must keep working. For SOGo migration prefer the SOGo preference JSON when reachable, because the generated `sogo` script has no names and omits disabled rules.
6. **Validation and activation**: model validation against capabilities, generate, CHECKSCRIPT (fallback: PUTSCRIPT to a temporary name), PUTSCRIPT in place, SETACTIVE only at take-over. Keep the last versions in cowlook's database instead of server-side backup scripts (quota-neutral).
7. **Raw mode**: whole-script editor with CHECKSCRIPT feedback; after save re-import. Scripts the parser cannot read are raw-only.
8. **mailcow UI filters**: the prefilter and postfilter cannot be read or changed over ManageSieve. Document that a prefilter which files or discards mail pre-empts cowlook rules; a read-only display would need the mailcow API (`get/active-user-sieve` shows the reverse direction, `MC data/web/api/openapi.yaml:13234-13241`).
9. **Run now**: executor of 2.6; FILTER=SIEVE later as an optional fast path. **Plain IMAP**: no automatic rules in v1; rules UI hidden, run-once clean-ups (Sweep option 1) allowed.
10. **Libraries**: own `Cowlook.ManageSieve` and `Cowlook.Sieve` (parser, model mapper, generator); one short-lived connection per operation (the RFC allows servers a 30-minute idle logout; mailcow caps ManageSieve processes, `MC data/conf/dovecot/dovecot.conf:110-121,157-159`); test against the mailcow Dovecot image with Testcontainers; Roundcube's parser fixtures are a ready test corpus (GPL, check licence before copying).

## 4. Risks, unknowns, and what needs an empirical spike

- **Graph fidelity (high).** UNVERIFIED: how rules with web-only actions (pin, mark as junk, flag, received date) appear through Graph and whether PATCH destroys them. Spike with a work and a consumer account.
- **Semantic drift (medium)** between Sieve at delivery and the executor at run-now. Spike: shared test corpus through both.
- **mailcow order and junk (medium).** Verify spam guard and safe-sender epilogue on a live mailcow; verify the real CAPABILITY string, the CHECKSCRIPT error format, and behaviour with `sieve_access` off.
- **SOGo coexistence (medium).** Verify that saving SOGo preferences and the `sogo-tool update-autoreply` cron (`forceActivation: NO`, `SOGO Tools/SOGoToolUpdateAutoReply.m:253`) never reactivate `sogo`.
- **Heuristic predicates (medium).** Has-attachment and message type on real mail; non-ASCII case-insensitivity.
- **Alias drift (medium).** "My name is" tests and `:addresses` embed the alias list; a change in mailcow needs regeneration.
- **Folder renames (medium).** Sieve references folders by name; cowlook must rewrite rules on rename and flag missing folders.
- **Dovecot 2.4 (low, UNVERIFIED).** mailcow still builds 2.3 (`MC data/Dockerfiles/dovecot/Dockerfile:1`); extension defaults and FILTER=SIEVE status must be rechecked when it moves.
- **Roundcube interoperability (low).** A Roundcube save removes cowlook metadata; recovery by re-import needs a test.

## 5. Open questions for the product owner

1. Should cowlook run rules itself for plain IMAP accounts (needs stored credentials and always-on sync), or hide rules there as new Outlook does?
2. Must SOGo and cowlook manage the same mailbox in parallel during migration, or is a one-time take-over acceptable?
3. Is an expert raw Sieve editor in scope for the first release?
4. Strict Outlook option lists only, or an advanced mode for Sieve-only features (regex, reject, any-of)?
5. Forwarding policy: unrestricted external redirect, or an allow-list / switch in the configuration file?
6. Blocked and safe senders on mailcow: Sieve lists in the user script, or integration with mailcow's rspamd lists through its API?

## 6. Source index

**Cloned repositories** (under `/home/vscode/cowlook/research/`)
- roundcubemail@59c64c8: `plugins/managesieve/lib/Roundcube/{rcube_sieve.php, rcube_sieve_script.php, rcube_sieve_engine.php, rcube_sieve_vacation.php, rcube_sieve_forward.php}`, `config.inc.php.dist`, `tests/src/parser*`
- nextcloud-mail@5d0a91f: `lib/Service/{FilterService.php, SieveService.php}`, `lib/Service/MailFilter/*`, `lib/Service/OutOfOffice/OutOfOfficeParser.php`, `lib/Controller/SieveController.php`, `src/models/mailFilter.ts`
- sogo@9e2adee: `SoObjects/SOGo/SOGoSieveManager.m`, `SoObjects/SOGo/SOGoUserDefaults.m`, `UI/Templates/PreferencesUI/UIxPreferences.wox`, `UI/WebServerResources/js/Preferences/FiltersDialogController.js`, `Tests/spec/SieveSpec.js`
- mailcow-dockerized@2dbcac6: `data/conf/dovecot/{dovecot.conf, global_sieve_before, global_sieve_after}`, `data/Dockerfiles/dovecot/docker-entrypoint.sh`, `data/Dockerfiles/sogo/bootstrap-sogo.sh`, `data/conf/sogo/sogo.conf`, `data/web/inc/functions.mailbox.inc.php`, `data/web/api/openapi.yaml`; mailcow-dockerized-docs@9798373
- MailKit@ef48b9f: `MailKit/Net/Imap/{ImapEngine.cs, ImapCapabilities.cs}`, `MailKit/Security/SaslMechanism*.cs`
- Wino-Mail@da19d39: `src/Wino.Core.Domain/Entities/Mail/MailFilter.cs`, `src/Wino.Services/MailFilterService.cs`, `src/Wino.Providers.Outlook/Synchronizers/OutlookSynchronizer.cs`
- Cloned for this topic: Transiever.ManageSieve@8a594fe, Transiever.SieveRuler@2884732 (https://github.com/SeWieland)
- Screenshots collected by a peer agent: `ui-refs/mail/{owa-createruledialog, enable-disable-rule, inbox-sweep-in-outlook-on-the-web, outlookcom-settings-junkemail}.png`

**Web**
- Microsoft Support: rules, sweep (URLs in 2.1); automatic replies https://support.microsoft.com/en-us/outlook/send-automatic-out-of-office-replies-from-outlook-com-or-outlook-on-the-web ; forwarding https://support.microsoft.com/en-us/office/turn-on-automatic-forwarding-in-outlook-7f2670a1-7fff-4475-8a3c-5822d63b0c8e (labels via search result summaries)
- Microsoft Learn: New-InboxRule, New-SweepRule, Exchange Online limits, junk email settings (URLs in 2.1); Graph https://learn.microsoft.com/en-us/graph/api/resources/messagerulepredicates?view=graph-rest-1.0 , `.../messageruleactions`, `.../messagerule`, https://learn.microsoft.com/en-us/graph/api/mailfolder-post-messagerules?view=graph-rest-1.0 , `.../mailfolder-list-messagerules`, `.../resources/mailboxsettings`, `.../resources/automaticrepliessetting`, `.../user-update-mailboxsettings`, `.../message-markasjunk?view=graph-rest-beta`, `.../message-reportmessage`
- RFC texts from https://www.rfc-editor.org/rfc/ : 5228, 5229, 5230, 5231, 5232, 5233, 5173, 5183, 5260, 5293, 5429, 5435, 5703, 6609, 7352, 5804, 6785, 3894, 5490, 8579
- Dovecot 2.3 documentation sources: https://doc.dovecot.org/2.3/_sources/configuration_manual/sieve/{pigeonhole_sieve_interpreter, configuration, managesieve/configuration, plugins/imapsieve, extensions/vacation, extensions/editheader, extensions/include}.rst.txt
- Pigeonhole release-0.5.21: https://raw.githubusercontent.com/dovecot/pigeonhole/release-0.5.21/{NEWS, src/lib-sieve/sieve-extensions.c, src/lib-sieve/sieve.c, doc/plugins/imap_filter_sieve.txt, doc/rfc/draft-bosch-imap-filter-sieve-00.txt}
- NuGet: https://azuresearch-usnc.nuget.org/query?q=managesieve (also `sieve`, `rfc5804`), https://api.nuget.org/v3/registration5-gz-semver2/transiever.managesieve/index.json ; GitHub repository search `managesieve language:C#`
- Third party (lower confidence): https://technologydots.com/create-outlook-online-inbox-rules/
