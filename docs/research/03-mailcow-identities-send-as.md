# 03 - Identities, aliases and send-as (including wildcard / send-as-any) in mailcow

> cowlook research report | 2026-12-26 | status: draft, not yet cross-verified

Pointer prefixes: `mc/` = mailcow-dockerized@2dbcac6, `mcdocs/` = mailcow-dockerized-docs@9798373, `sogo/` = sogo@9e2adee, `rc/` = roundcubemail@59c64c8, `wino/` = Wino-Mail@da19d39 (all under `/home/vscode/cowlook/research/`). "Spike" = must be confirmed on a running mailcow; nothing in this report was executed.

## 1. Executive summary

- **Only the envelope sender is policed.** mailcow checks the SMTP `MAIL FROM` of authenticated sessions against one SQL map (`smtpd_sender_login_maps`). The `From:` header is checked nowhere (not in Postfix, not in Rspamd). cowlook must therefore always submit with `MAIL FROM` == header `From` address; only then does mailcow's ACL also govern the visible sender.
- **Wildcard send-as already exists in mailcow**: `sender_acl.send_as` may be an address, `@domain` (any address at that domain and its alias domains) or `*` (any address at any domain, admin-only grant). cowlook needs discovery, UX and validation, not a permission system of its own.
- **Further sources of sender rights**: own address, aliases and shared aliases with `sender_allowed=1`, the alias-domain twin of the own address, external addresses/domains, mailbox groups (new module, writes `sender_acl` rows), and, per the SQL, catch-all aliases (owner may use any unassigned address; the docs say the opposite, spike).
- **Recommended submission path**: authenticate as the user on `postfix:588` (internal port, the documented pattern for Roundcube) or 587. Postfix stays the enforcement point and per-user rate limits, footers, DKIM and logging keep working.
- **Never use unauthenticated relay**: the whole docker network is `mynetworks`; every smtpd port accepts any sender from it without ACL, rate limit or user attribution. Ports 590/591 additionally skip Rspamd (no DKIM).
- **DKIM follows the envelope domain** (`use_domain = "envelope"`). Envelope == From keeps DMARC alignment; non-hosted domains are only signed if an admin imported a key.
- **SOGo shows** mailbox address + `sogo_visible` aliases + alias-domain twins + external addresses (from `_sogo_static_view`) merged with a per-user JSON list; custom From is enabled, so wildcard rights are never listed, the user types the address and Postfix decides.
- **`_sogo_static_view` is not usable as source of truth**: it is not maintained when `SKIP_SOGO=y`, ignores `sender_allowed` and lacks all ACL grants.
- **No REST route returns the full list**; four calls with an administrator-wide key are needed and external sender addresses are missing. Most robust: read-only SQL on the tables Postfix reads, plus an SMTP dry-run probe (`MAIL FROM`/`RCPT TO`, no `DATA`) as authority and universal fallback.
- **Inbound**: mailcow adds `X-Original-To` (address as given to Postfix) and `Delivered-To` (final mailbox). They allow correct reply-identity selection for aliases, catch-alls and plus-addresses; SOGo only matches To/Cc.
- **Proposed model**: server-derived *sender grants* (Exact / Domain / Any) versus user-owned *identities* validated against grants; free-form From in compose within grants; same model fed by config patterns (generic IMAP) and by `proxyAddresses` plus user-declared shared mailboxes (Graph).
- **Abuse**: a `@domain` grant lets a user impersonate every colleague; mailcow strips the authenticated login from `Received`, so recipients cannot see the real sender. cowlook should audit-log every non-own-address send.

## 2. Findings

### 2.1 Data model

| Object | Columns that matter | Meaning | Who edits |
|---|---|---|---|
| `mailbox` | `username` (= login = address), `name`, `local_part`, `domain`, `active` (2 = no login), `attributes` JSON (`smtp_access`, `imap_access`, `sogo_access`, `shared`, ...) | Every mailbox also gets an `alias` row address = goto = username (`mc/data/web/inc/functions.mailbox.inc.php:1144`) | admin, domain admin |
| `alias` | `address`, `goto` (comma list), `domain`, `active`, `sogo_visible` (default 1), `internal` (default 0), `sender_allowed` (default 1), `group_id` (`mc/data/web/inc/init_db.inc.php:680-718`) | Catch-all = address `@domain` (`functions.mailbox.inc.php:689-702`); shared alias = several gotos; `internal` = Rspamd rejects envelope senders outside the domain (`mc/data/conf/rspamd/dynmaps/settings.php:473-500`); `sender_allowed=0` = receive-only | admin, domain admin |
| `alias_domain` | `alias_domain`, `target_domain`, `active` (`init_db.inc.php:865-883`) | Every mailbox `u@target` is also `u@alias_domain`; aliases are not mirrored (`mcdocs/docs/models/model-sender_rcv.en.md:15-22`) | admin; domain admin only with ACL `alias_domains` (default 0, `init_db.inc.php:1051`) |
| `sender_acl` | `logged_in_as`, `send_as`, `external`, `group_id` (`init_db.inc.php:719-745`) | `send_as` = address, `@domain` or `*`. `external=1` rows are addresses or `@domain` of non-hosted domains | see below |
| `mailbox_group*` | `mailbox_group_send_as(group_id, address)`, `mailbox_group.sender_allowed` (`init_db.inc.php:392-493`) | Group members get one `sender_acl` row per send-as entry, tagged `group_id` (`mc/data/web/inc/lib/mailcow/MailboxGroup/Repository/GroupRepository.php:165-171`); the group address is an alias row | admin; domain admin with ACL `mailbox_groups` |
| `spamalias` | time-limited aliases | Receive-only (not in the sender map) | the user |

Edit rules for "Allow to send as" on the mailbox page (`functions.mailbox.inc.php:2950-3076`): domain admins may add addresses and `@domain` of domains they manage; `*` is admin-only (`:3012-3021`); UI text for `@domain` is "Disable sender check for domain %s (+ alias domains)". External sender addresses need ACL `extend_sender_acl` (domain-admin default 0), must not be hosted domains (`:2890-2948`) and are deleted when the domain is later added (`:419`, `:819`). Mailbox users can edit none of this; their page only displays direct/shared aliases, "also allowed to send as", wildcard domains, groups and catch-all (`mc/data/web/templates/user/tab-user-details.twig:11-81`). Shared mailboxes (`attributes.shared`) cannot log in at all; teams get them through a group share plus send-as (`mcdocs/docs/manual-guides/mailcow-UI/u_e-mailcow_ui-groups.en.md:110-118`). "Send on behalf of" is explicitly unsupported (`:150-151`).

### 2.2 Enforcement

`mc/data/conf/postfix/main.cf:102-107`:

```
smtpd_sender_login_maps = proxy:mysql:/opt/postfix/conf/sql/mysql_virtual_sender_acl.cf
smtpd_sender_restrictions = reject_authenticated_sender_login_mismatch,
  permit_mynetworks, permit_sasl_authenticated, reject_unlisted_sender, reject_unknown_sender_domain
```

The map (`mc/data/Dockerfiles/postfix/postfix.sh:336-383`, whitespace condensed) returns the logins that own `%s`:

```sql
SELECT goto FROM alias WHERE id IN (SELECT COALESCE(
    (SELECT id FROM alias WHERE address='%s'  AND (active='1' OR active='2') AND sender_allowed='1'),
    (SELECT id FROM alias WHERE address='@%d' AND (active='1' OR active='2') AND sender_allowed='1')))
  AND active='1' AND sender_allowed='1'
  AND (domain IN (SELECT domain FROM domain WHERE domain='%d' AND active='1')
    OR domain in (SELECT alias_domain FROM alias_domain WHERE alias_domain='%d' AND active='1'))
UNION
SELECT logged_in_as FROM sender_acl WHERE send_as='@%d' OR send_as='%s' OR send_as='*'
  OR send_as IN (SELECT CONCAT('@',target_domain) FROM alias_domain WHERE alias_domain = '%d')
  OR send_as IN (SELECT CONCAT('%u','@',target_domain) FROM alias_domain WHERE alias_domain = '%d')
  AND logged_in_as NOT IN (SELECT goto FROM alias WHERE address='%s')
UNION
SELECT username FROM mailbox, alias_domain WHERE alias_domain.alias_domain = '%d'
  AND mailbox.username = CONCAT('%u','@',alias_domain.target_domain)
  AND (mailbox.active = '1' OR mailbox.active ='2') AND alias_domain.active='1';
```

Postfix semantics (source: `smtpd_check.c` `reject_auth_sender_login_mismatch`, called with `FORBID_UNKNOWN_SENDER`): an authenticated client is rejected with `553 5.7.1 <addr>: Sender address rejected: not owned by user <login>` when the map has no entry or the login is not in the comma list; the null sender is skipped; rows are comma-joined; the first non-empty lookup wins (`user+ext@domain`, then `user@domain`).

| MAIL FROM used by login U | Result | Why |
|---|---|---|
| own address; alias or shared alias pointing to U | allowed | part 1, needs alias active and `sender_allowed=1` |
| alias with `sender_allowed=0` | denied, unless an ACL row overrides | part 1 skipped; note the COALESCE then falls through to a catch-all owner |
| unassigned address at a domain whose catch-all points to U | allowed (de-facto wildcard) | second COALESCE branch. Docs claim the own address stays "the only available send-as option" (`model-sender_rcv.en.md:24-28`). Spike. |
| `local@aliasdomain` of own mailbox | allowed | part 3 |
| alias name at an alias domain | denied | not mirrored |
| ACL address / `@domain` / `*` (incl. external and group rows) | allowed; `@domain` also covers alias domains of it and existing mailboxes; `*` covers non-hosted domains | part 2; the `external` column is not used for enforcement |
| `u+tag@domain` | fragile: rejected as soon as a catch-all, `@domain` or any `*` grant makes the first lookup non-empty | inferred from SQL + Postfix lookup order. Spike. |
| time-limited alias | denied | table not in the map |

Header From: Postfix documents that it does not compare From with MAIL FROM (postconf(5), `reject_authenticated_sender_login_mismatch` note); mailcow configures no `header_checks` or milter for it. Rspamd uses header From only for black/whitelists, a monitoring exclusion and `SPOOFED_UNAUTH`, which requires `!MAILCOW_AUTH` (`mc/data/conf/rspamd/local.d/composites.conf:24-28`), and it skips its result headers for authenticated mail (`local.d/milter_headers.conf:3`). Consequence: any SMTP client can already put a colleague's address into `From:` while using its own envelope sender.

DKIM (`mc/data/conf/rspamd/local.d/dkim_signing.conf:4-22`): `sign_authenticated = true`, `sign_local = true`, `allow_hdrfrom_mismatch = true`, `allow_username_mismatch = true`, `use_domain = "envelope"`, keys in Redis. The signature domain is the envelope domain; a domain without a key is not signed (inferred from the Rspamd docs). Admins may import keys for arbitrary domains (`mc/data/web/inc/functions.dkim.inc.php:159-196`); the UI hint for external senders says "A DKIM domain key should be imported" and to extend SPF.

### 2.3 Submission paths

| Path | Authentication | Sender ACL | Rspamd effects | Attribution |
|---|---|---|---|---|
| 587 / 465 (published; `mc/data/conf/postfix/master.cf:12-18,30-36`) | SASL via Dovecot, TLS mandatory | enforced | DKIM; rate limit by user, else by envelope domain (`mc/data/conf/rspamd/lua/rspamd.local.lua:737-806`); domain-wide footer (`:830-845`) | Postfix log `sasl_username`, `sasl_log`; `Received` anonymised by `anonymize_headers.pcre` |
| 588 "used by SOGo" (internal only; `master.cf:46-53`) | SASL; AUTH allowed without TLS | same, but `check_sasl_access` lets logins matching `/^(.+)@mailcow.local/` (Dovecot master user) bypass it (`mc/data/conf/postfix/allow_mailcow_local.regexp:1`) | same | syslog name `postfix/sogo` |
| any smtpd port, no AUTH, from the docker network | none (`mynetworks_style = subnet`, `permit_mynetworks`; `main.cf:11-13,19,104`). mailcow's own containers do this: `mc/data/Dockerfiles/dovecot/quota_notify.py:85-87` (588), `mc/data/web/inc/functions.inc.php:3487-3489` (25, `SMTPAuth = false`) | none: any sender | DKIM yes (`sign_local`); no user, so no rate limit and no footer | none |
| 25 (`master.cf:6-8`) | SASL disabled | none for `mynetworks` | as above | none |
| 590 / 591 re-injection (`master.cf:56-71`) | `mynetworks` only | none | milters disabled: no DKIM, no scan | do not use |

SOGo itself uses `smtp://<net>.253:588/?TLS=YES` with `SOGoSMTPAuthenticationType = plain`, logs in as the user and sets MAIL FROM to the From address (`mc/data/Dockerfiles/sogo/bootstrap-sogo.sh:47-48`; `sogo/SoObjects/SOGo/SOGoMailer.m:380-397,522`). The mailcow Roundcube guide uses `smtp_host = 'postfix:588'`, `smtp_user = '%u'`, `smtp_pass = '%p'` (`mcdocs/docs/third_party/roundcube/third_party-roundcube.en.md:96-99`).

Caveat: protocol switches are enforced per service. Logins coming from SOGo's fixed IP (.248) skip them (`mc/data/conf/dovecot/auth/mailcowauth.php:70-92`); from any other container a mailbox with `smtp_access=0` cannot send (`mc/data/web/inc/functions.auth.inc.php:280-293`).

### 2.4 How SOGo gets and presents identities

- User source = table `_sogo_static_view` with `MailFieldNames = aliases, ad_aliases, ext_acl` (`bootstrap-sogo.sh:84-88,111-112`). SOGo splits these columns on spaces into the user's e-mail list (`sogo/SoObjects/SOGo/SQLSource.m:704-722`).
- The table is filled by `update_sogo_static_view()` (`mc/data/web/inc/functions.inc.php:983-1060`): `aliases` = aliases with the mailbox in `goto`, `active=1`, `sogo_visible=1`, not catch-all (view `grouped_mail_aliases`, `init_db.inc.php:40-46`, no `sender_allowed` filter); `ad_aliases` = alias-domain twins; `ext_acl` = external ACL addresses, not `@domain` entries (`:55-58`). Internal ACL grants are deliberately left out ("Unused at the moment", `:47-54`). The function returns immediately when `SKIP_SOGO=y` (`functions.inc.php:984-986`).
- SOGo merges the user JSON `SOGoMailIdentities` (keys `email`, `fullName`, `replyTo`, `signature`, `isDefault`; stored in `sogo_user_profile.c_defaults`) with one read-only identity per remaining address (`sogo/SoObjects/SOGo/SOGoUser.m:818-911`). Because `SOGoMailCustomFromEnabled = YES` (`mc/data/conf/sogo/sogo.conf:51`), a custom e-mail is not forced back to a known address (`SOGoUser.m:836-844`).
- Wildcard, mailbox-to-mailbox and group grants therefore never appear: users add an identity by hand or use SOGo delegation (`mc/data/web/lang/lang.en-gb.json:1018`; groups doc `:50`).
- On reply SOGo picks the first To/Cc/Bcc address that equals an identity, else the default (`sogo/SoObjects/Mailer/SOGoDraftObject.m:715-757`); delivery headers are not used.

### 2.5 Obtaining the definitive list for a mailbox

| Method | Delivers | Gaps / cost |
|---|---|---|
| A. REST with `X-API-Key` (read-only key suffices) | `get/mailbox/{u}` → `sender_acl` (internal, non-group); `get/alias/all` → `goto`, `sender_allowed`, `is_catch_all`, `sogo_visible`; `get/alias-domain/all`; `get/mailbox-group/member/{u}` → `send_as` (`mc/data/web/api/openapi.yaml:705-709,9736,9823-9862`) | External sender ACL is in no GET route (only `sender_acl_handles`, used by `edit.php:159`); `sender_acl` omits external and group rows (`functions.mailbox.inc.php:4985-5001`). `alias/all` loads every alias of every domain with separate queries (`mc/data/web/json_api.php:1397-1425`). "A key acts as an administrator" over all domains (`openapi.yaml:7-14`; `mc/data/web/inc/sessions.inc.php:50-73`). |
| B. Read-only SQL | Exactly what Postfix evaluates: `alias`, `alias_domain`, `sender_acl`, `domain`, a few `mailbox` columns | Coupled to the schema (`sender_allowed`, `group_id` are recent); needs a dedicated MariaDB account (same pattern as the Roundcube guide, `third_party-roundcube.en.md:68-72`) and a MySQL client library next to PostgreSQL |
| C. `_sogo_static_view` | SOGo's display list | Frozen with `SKIP_SOGO=y`; no grants, wildcards, catch-all; ignores `sender_allowed` |
| D. SMTP dry-run probe as the user | Authoritative yes/no per address, including wildcard tests with a random local part or a foreign domain | Cannot enumerate; one rejected-RCPT log line per denied probe (default netfilter rules do not match it, `mc/data/Dockerfiles/netfilter/modules/Regexes.py:12-21`) |
| E. User session on the mailcow JSON API | Own `sender_acl` and group `send_as` ("A mailbox user may read its own") | Aliases are HTML-only; needs a UI login; fragile |

Recommendation: **B as primary, D as authority and fallback, A only if no DB account is granted, C never.** D validates user-typed addresses, detects schema drift and is the only method that also works for non-mailcow servers.

Enumeration sketch for B (MariaDB; add the domain-active conditions of the Postfix query; mailcow stores `goto` comma-joined without spaces, `functions.mailbox.inc.php:606`, and uses `FIND_IN_SET` itself, `functions.inc.php:1025`):

```sql
SELECT address, sogo_visible FROM alias            -- own address, aliases, shared aliases
 WHERE active='1' AND sender_allowed='1' AND address NOT LIKE '@%' AND FIND_IN_SET(:u, goto) > 0;
SELECT domain FROM alias                           -- catch-all domains owned by :u
 WHERE active='1' AND sender_allowed='1' AND address LIKE '@%' AND FIND_IN_SET(:u, goto) > 0;
SELECT CONCAT(m.local_part,'@',d.alias_domain) FROM mailbox m   -- alias-domain twins
  JOIN alias_domain d ON d.target_domain = m.domain AND d.active='1' WHERE m.username = :u;
SELECT send_as, external, group_id FROM sender_acl WHERE logged_in_as = :u;   -- address, @domain, *
```

"May U send as X" should reuse the Postfix query text verbatim. Probe for D: `AUTH` as the user, `MAIL FROM:<candidate>`, `RCPT TO:<own address>`, then `RSET`/`QUIT` without `DATA`; with `smtpd_delay_reject = yes` (`main.cf:86`) the verdict arrives at RCPT: 250 = allowed, `553 5.7.1` = denied. A random local part tests a Domain grant, a foreign domain tests `*`. Keep to one or two candidates per connection: rejected commands count as errors (`smtpd_soft_error_limit = 3`, `smtpd_error_sleep_time = 10s`, hard limit 5; `main.cf:87-89,108`).

### 2.6 Inbound: which address was the message delivered to

- Postfix hands mail to Dovecot with `lmtp ... flags=O` (`master.cf:106`) and `lmtp_destination_recipient_limit=1` (`main.cf:170-171`). smtp(8): flag O prepends "X-Original-To: recipient ... with the recipient address as given to Postfix". This is the alias, catch-all match, alias-domain or plus address.
- Dovecot LMTP adds `Delivered-To` with the final RCPT address (`lmtp_hdr_delivery_address` default `final`; not overridden in `mc/data/conf/dovecot/dovecot.conf`), i.e. the mailbox, including a propagated `+tag`.
- No `Envelope-To`. Use the first (topmost) `X-Original-To`; older ones may come from upstream hops or Sieve redirects. Messages copied in by IMAP or imapsync carry no trustworthy value.
- Prior art: Roundcube matches To/Cc, then From, then Return-Path, and optionally configured headers (`rc/program/include/rcmail_sendmail.php:1578-1703`; `rc/plugins/identity_select/identity_select.php:9-13`).

### 2.7 Proposed identity model for cowlook

| Entity | Fields | Owner |
|---|---|---|
| **SenderGrant** (per account, cached, refreshed) | `kind` Exact / Domain / Any; `pattern`; `source` (Own, Alias, SharedAlias, AliasDomain, CatchAll, Acl, AclExternal, Group, Config, GraphProxy, GraphDelegate); `listedByDefault`; `capability` Confirmed / Unknown / Denied / Rewritten; `checkedAt` | server, read-only |
| **Identity** | `accountId`, `email`, `displayName`, `replyTo`, `signatureId`, `sentFolder`, `isDefault`, `origin` System / User, `status` Valid / Unverified / Invalid | user (System identities: address locked) |

Rules:

1. Every listed Exact grant yields a System identity; display name from `mailbox.name`. `alias.sogo_visible=0` only hides it by default.
2. Domain/Any grants allow User identities with any matching address, and a free-form "Other address" entry in compose (the Outlook on the web equivalent). Both are validated on the server against grants and, where configured, by probe.
3. The identity fixes the account and therefore the transport. The server builds the MIME From and uses the same address as MAIL FROM. The browser never supplies raw sender headers.
4. Defaults: one default identity per account, one default account; optional "always use default" (SOGo's `SOGoMailForceDefaultIdentity`).
5. Auto-select on reply, within the message's account: (a) own sent message → its From identity; (b) first `X-Original-To` / `Delivered-To` (configurable header list per server) equal to an identity; (c) To/Cc match, name+address preferred; (d) the same addresses matched against Domain grants → offer an ad-hoc identity "reply from the address it was sent to"; (e) retry without `+tag` and reply from the base address; (f) default. Never auto-match against an Any grant or a `sender_allowed=0` alias.
6. A `553 5.7.1 ... not owned by user` answer marks the identity Invalid and triggers a grant refresh.
7. Sent copy: IMAP APPEND to `sentFolder` (default the account's `\Sent`; for shared mailboxes `Shared/<mailbox>/Sent` if the ACL allows).

Feeding the model:

- **mailcow**: methods B/D/A above.
- **Generic IMAP** (config file, no discovery), for example:

```json
"Identities": {
  "Discovery": "None",                  // MailcowSql | MailcowApi | None
  "Verify": "SmtpProbe",                // SmtpProbe | None
  "Patterns": [ { "Pattern": "{login}" },
                { "Pattern": "*@{loginDomain}", "Users": ["boss@example.org"] },
                { "Pattern": "*", "Users": ["relay@example.org"] } ],
  "AllowUserDefined": true, "AllowFreeForm": true,
  "DeliveredToHeaders": ["X-Original-To", "Delivered-To", "Envelope-To"],
  "SenderHeader": "Never"               // Never | WhenNotOwn
}
```
- **Microsoft Graph**: Exact grants from `GET /me?$select=mail,proxyAddresses` (`smtp:` entries), capability Unknown until a Sent item shows the alias was kept, because Exchange silently rewrites to the primary address unless the tenant enables sending from aliases (prior art `wino/src/Wino.Providers.Outlook/Synchronizers/OutlookSynchronizer.cs:3441-3503`, `OutlookSynchronizer.SharedMailboxes.cs:570-616`). Shared mailboxes, Send As and Send on Behalf need `Mail.Send.Shared`, are not discoverable ("It's not currently possible to use Microsoft Graph to query which mailboxes the authenticated user has permissions for") and must be user- or config-declared; set `from`, Graph sets `sender`; denial is `403 ErrorSendAsDenied`. No wildcard concept. Consumer Outlook.com aliases: UNVERIFIED.

### 2.8 Abuse and safety

- `@domain` permits impersonating every address of the domain, including existing mailboxes; `*` additionally permits foreign domains, which leave unsigned and usually fail SPF/DMARC, damaging server reputation.
- mailcow rewrites the `Received` line of authenticated submissions and removes the login (`mc/data/conf/postfix/anonymize_headers.pcre:1-5`, used by `smtp_sender_cleanup`, `master.cf:113-114`). Only Postfix and Rspamd logs show who sent.
- cowlook should: enforce From == MAIL FROM and a single From mailbox; reject CR/LF, normalise IDN and case before matching; audit-log login, From, Message-ID, time and client IP for every send that is not a System identity; optionally add `Sender: <login>` for such sends; show a warning for non-hosted domains; allow disabling free-form From per server.
- Display-name spoofing remains possible everywhere; an optional "lock display name" setting would mirror SOGo's non-custom-From mode (`sogo/SoObjects/SOGo/SOGoUser.m:851-856`).
- Using master-user or unauthenticated submission would make cowlook the only enforcement point. Avoid.

## 3. Implications and recommendations for cowlook

1. **Do not build a permission system for mailcow mode.** Treat mailcow as the authority; cowlook discovers grants, presents them, validates early, and lets Postfix have the last word. Options compared: (a) user-authenticated submission (recommended: zero trust in cowlook, native rate limits and logs), (b) master-user/bypass submission (cowlook must re-implement the ACL; a bug becomes tenant-wide spoofing), (c) unauthenticated relay (no ACL at all).
2. **Discovery**: implement an `ISenderGrantSource` abstraction with `MailcowSql`, `MailcowApi`, `StaticConfig`, `Graph` providers and a provider-independent `SmtpProbeVerifier`. Ship the SQL as one clearly versioned file and guard it with a probe-based self-test at start-up.
3. **Unified API**: `GET /identities`, `POST/PATCH/DELETE /identities`, `GET /accounts/{id}/sender-grants`, `POST /accounts/{id}/sender-check`; compose accepts `{identityId}` or `{address, name}`.
4. **Parity plus**: honour `sogo_visible` as "listed by default", import `SOGoMailIdentities` on migration, and exceed SOGo with header-based reply selection and catch-all "reply as recipient address".
5. **Always fetch** `X-Original-To` and `Delivered-To` with the envelope during sync so the reply logic needs no extra round trip.
6. **Deployment note**: because cowlook is not on SOGo's IP, mailboxes with `smtp_access=0` or `imap_access=0` will not work; document this or solve it in the authentication design.

Challenges to the working interpretation:

- "Wildcard identities" should be read as *server-granted* rights that cowlook surfaces. cowlook must never be the grantor in mailcow mode; for other servers the config file is the grantor.
- "Authentication passed through" has a consequence for sending: Postfix can only enforce the ACL if the SASL login is the user, so cowlook needs the user's secret (session password, app password or token) whenever it submits, including scheduled or delayed sends.
- "One unified API" does not mean one identity pool: an identity belongs to exactly one account and fixes the transport; there is no cross-account From.
- "No admin UI" leaves the identity policy (patterns, free-form switch, audit log) in configuration and log files; the user-facing identity settings still need UI.

## 4. Risks, unknowns, and what needs an empirical spike

| # | Item | Spike |
|---|---|---|
| 1 | Catch-all owner as wildcard sender; fallback for `sender_allowed=0` aliases | Send matrix on a test mailcow, record SMTP replies |
| 2 | Plus-addressed senders rejected when broad grants exist | same matrix |
| 3 | SMTP probe: reply is given at RCPT, no side effects, no netfilter ban, acceptable latency | scripted probe, inspect logs |
| 4 | Port 588 from an add-on container: AUTH without TLS, SASL name seen by Postfix for master-user logins, `smtp_access=0`, rate limit and footer applied | manual session + Rspamd history |
| 5 | Header order and presence of `X-Original-To` / `Delivered-To` for alias, catch-all, alias domain, `+tag`, group address, BCC, Sieve redirect | deliver samples, IMAP header fetch |
| 6 | DKIM domain for alias-domain and external identities | inspect signatures |
| 7 | Read-only DB account with column grants; query cost on large installs; REST `alias/all` latency | MariaDB test |
| 8 | Graph alias rewrite, shared mailbox send, consumer accounts | topic 09 tenant test |
| 9 | Schema drift on mailcow updates (`DB_VERSION`) | probe self-test, pin tested versions |

Not found: any mailcow test covering the sender map; any REST route for external sender ACL.

## 5. Open questions for the product owner

1. May cowlook receive a read-only database account in mailcow, or must it work with user credentials only (self-declared identities plus SMTP probe), or with a read-only admin API key?
2. Wildcard UX: free-form From per message (as Outlook's "Other email address"), saved identities only, or both? Should catch-all owners be offered "reply from the address the mail was sent to" automatically?
3. Pure "send as" (mailcow behaviour) or optional disclosure with a `Sender:` header?
4. Is an audit log of non-own-address sends required, with which retention, and who reads it without an admin UI?
5. Should aliases hidden for SOGo (`sogo_visible=0`) stay hidden in cowlook?
6. Are shared mailboxes / send-on-behalf for Microsoft 365 in scope for the first release?

## 6. Source index

Cloned sources (read 2026-12-26):

- mailcow-dockerized@2dbcac6: `data/Dockerfiles/postfix/postfix.sh`; `data/conf/postfix/{main.cf,master.cf,allow_mailcow_local.regexp,anonymize_headers.pcre}`; `data/Dockerfiles/sogo/bootstrap-sogo.sh`; `data/conf/sogo/sogo.conf`; `data/conf/rspamd/local.d/{dkim_signing.conf,composites.conf,milter_headers.conf,multimap.conf,options.inc}`; `data/conf/rspamd/lua/rspamd.local.lua`; `data/conf/rspamd/dynmaps/settings.php`; `data/conf/dovecot/{dovecot.conf,auth/mailcowauth.php,auth/passwd-verify.lua}`; `data/Dockerfiles/dovecot/docker-entrypoint.sh`; `data/Dockerfiles/netfilter/modules/Regexes.py`; `data/web/inc/{init_db.inc.php,functions.inc.php,functions.mailbox.inc.php,functions.auth.inc.php,functions.dkim.inc.php,functions.ratelimit.inc.php,sessions.inc.php,vars.inc.php}`; `data/web/inc/lib/mailcow/{README.md,MailboxGroup/**,ApiKey/**}`; `data/web/{json_api.php,user.php,edit.php}`; `data/web/templates/{edit/mailbox.twig,edit/alias.twig,user/tab-user-details.twig}`; `data/web/lang/lang.en-gb.json`; `data/web/api/openapi.yaml`; `docker-compose.yml`.
- mailcow-dockerized-docs@9798373: `docs/models/model-sender_rcv.en.md`; `docs/manual-guides/mailcow-UI/u_e-mailcow_ui-groups.en.md`; `docs/manual-guides/Postfix/u_e-postfix-disable_sender_verification.en.md`; `docs/third_party/roundcube/third_party-roundcube.en.md`.
- sogo@9e2adee: `SoObjects/SOGo/{SOGoUser.m,SOGoUserDefaults.m,SQLSource.m,SOGoMailer.m,SOGoDomainDefaults.m}`; `SoObjects/Mailer/{SOGoDraftObject.m,SOGoMailAccount.m}`; `UI/PreferencesUI/UIxPreferences.m`; `Documentation/SOGoInstallationGuide.asciidoc`.
- roundcubemail@59c64c8: `program/include/rcmail_sendmail.php`; `plugins/identity_select/identity_select.php`; `config/defaults.inc.php` (`identities_level`).
- Wino-Mail@da19d39: `src/Wino.Core.Domain/Entities/Mail/MailAccountAlias.cs`; `src/Wino.Providers.Outlook/Synchronizers/OutlookSynchronizer*.cs`.
- nextcloud-mail@5d0a91f: `lib/Db/Alias.php`.

Web (accessed 2026-12-26):

- https://www.postfix.org/postconf.5.html (`smtpd_sender_login_maps`, `reject_authenticated_sender_login_mismatch`, `check_sasl_access`)
- https://www.postfix.org/smtp.8.html (`flags=DORX`)
- https://www.postfix.org/mysql_table.5.html (`%u`, `%d`, multi-row results)
- https://raw.githubusercontent.com/vdukhovni/postfix/master/postfix/src/smtpd/smtpd_check.c and `.../src/global/mail_addr_find.c` (master branch, not the 3.10.13 tag shipped by mailcow)
- https://docs.rspamd.com/modules/dkim_signing/
- https://doc.dovecot.org/2.3/settings/core/ (`lmtp_hdr_delivery_address`)
- https://learn.microsoft.com/en-us/graph/outlook-send-mail-from-other-user
- https://techcommunity.microsoft.com/blog/exchange/sending-from-email-aliases-%E2%80%93-public-preview/3070501 (via search summary; secondary)
