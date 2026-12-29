# 04 - mailcow's Dovecot, Postfix, Sieve and per-user mail features as seen by an IMAP / ManageSieve client

> cowlook research report | 2026-12-26 | status: draft, not yet cross-verified

Pointer shorthand: **MC** = mailcow-dockerized@2dbcac6, **DOC** = mailcow-dockerized-docs@9798373, **SOGO** = sogo@9e2adee (all under `/home/vscode/cowlook/research/`); **DC** = dovecot/core tag 2.3.21.1, **PH** = dovecot/pigeonhole tag 0.5.21.1, **RSP** = rspamd/rspamd tag 4.3.2, **FC** = dovecot-fts-flatcurve v1.0.5 (raw files fetched from GitHub today). `dovecot.conf` = MC `data/conf/dovecot/dovecot.conf`; `entrypoint` = MC `data/Dockerfiles/dovecot/docker-entrypoint.sh`. "LIVE CHECK" = derived from source and configuration only; no mailcow instance was started in this phase.

## 1. Executive summary

- mailcow runs **Dovecot 2.3.21.1 + Pigeonhole 0.5.21.1 + Flatcurve 1.0.5**, deliberately pinned to 2.3 (built from Alpine 3.21 packaging), Postfix 3.10.13, Rspamd 4.3.2. OBJECTID, REPLACE and UTF8=ACCEPT are not advertised by this version.
- The sync-relevant IMAP set is certain: CONDSTORE, QRESYNC, IDLE, MOVE, UIDPLUS, LIST-EXTENDED, LIST-STATUS, SORT, THREAD, ESEARCH, BINARY, CATENATE, MULTIAPPEND, PREVIEW, SAVEDATE, STATUS=SIZE are compiled in; NOTIFY, SPECIAL-USE, METADATA, ACL, QUOTA, COMPRESS=DEFLATE follow from the configuration.
- **Not available**: SEARCH=FUZZY (Flatcurve is not a fuzzy backend), FILTER=SIEVE (plugin not loaded), IMAPSIEVE user scripts, URLAUTH, APPENDLIMIT. "Run rules now" therefore cannot be delegated to the server by default.
- Auth is **PLAIN/LOGIN only**, TLS required except from SOGo's fixed IP; every uncached login is an HTTPS call into mailcow's PHP (cached 300 s). No OAuth mechanism.
- The binding limit for a middleman is **server-wide**: `service imap` keeps Dovecot's default `process_limit = 1024` (one process per connection). The per-user+IP limit is 500. Use one NOTIFY/IDLE connection per account plus a small pool.
- **Junk learning is move-based and name-based**: COPY/MOVE into the mailbox literally named `Junk` learns spam; COPY/MOVE out of `Junk` to anything except literal `Trash` learns ham. APPEND and keywords do nothing.
- Nothing is expunged automatically (Trash, Junk) and **no Sent copy is stored server-side**: the client must APPEND.
- User rules = the single active ManageSieve script. mailcow's own prefilter/postfilter are separate admin-managed SQL scripts. The global after-script (spam to `Junk`, plus-tag subfolders, duplicate discard) only runs if the user script leaves "keep" in effect, so a generated rule script needs a spam guard at the top.
- SOGo writes a script named `sogo` and does not steal activation from another active script; once cowlook activates its own script, SOGo-defined filters, vacation and forwarding stop running.
- Vacation and forwarding do **not** exist in the mailcow UI (they are SOGo Sieve features), so cowlook must implement them. Spam thresholds, allow/deny lists, quarantine, temporary aliases, tagging, app passwords, TLS policy, Pushover and sync jobs live in the mailcow UI and REST API, but API keys act as administrator.
- Outgoing: authenticate as the user (587 STARTTLS, 465 TLS, internal 588). Postfix enforces send-as ACLs, Rspamd signs DKIM, appends domain footers and applies rate limits (temporary 4xx). Limit 100 MiB; DSN offered; no SMTPUTF8, no CHUNKING.
- A container on the mailcow network is inside Postfix `mynetworks`: unauthenticated relay without sender checks is technically possible and must never be used.

## 2. Findings

### 2.1 Dovecot as configured

**Version and build.** `ghcr.io/mailcow/dovecot:2.3.21.1-6` (MC `docker-compose.yml:262`); "Alpine >= 3.22 only ships Dovecot 2.4, Dovecot 2.3 is built from the Alpine 3.21 packaging" (MC `data/Dockerfiles/dovecot/Dockerfile:1`); the pinned aports commit builds `pkgver=2.3.21.1`, `_pigeonholever=0.5.21.1`, Flatcurve `1.0.5` (alpinelinux/aports@55126a1 `main/dovecot/APKBUILD`, `community/dovecot-fts-flatcurve/APKBUILD`). `/etc/dovecot` is replaced by mailcow's directory (`docker-compose.yml:273`), so the effective configuration is compile-time defaults + `dovecot.conf` + generated includes + `extra.conf`.

**Protocols, ports, TLS, auth.**

| Item | Value | Evidence |
|---|---|---|
| Protocols | `imap sieve lmtp pop3` (no `submission`) | `dovecot.conf:78` |
| Published ports | 143 (STARTTLS), 993 (TLS), 110, 995, 4190 (ManageSieve, STARTTLS); doveadm on 127.0.0.1:19991 | `docker-compose.yml:311-317` |
| PROXY-protocol listeners (container only) | 10143, 10993, 14190, 10110, 10995 | `dovecot.conf:114-150` |
| TLS | `ssl_min_protocol = TLSv1.2`; certificate of `MAILCOW_HOSTNAME` plus SNI | `dovecot.conf:37,167-168`, `entrypoint:163-178` |
| Mechanisms | `auth_mechanisms = plain login` | `dovecot.conf:10` |
| Plaintext auth | `disable_plaintext_auth = yes`; exceptions only 127.0.0.1 and SOGo's IP `.248` | `dovecot.conf:15,263-265`, `entrypoint:210-215` |
| Password check | Lua passdb, POST to `https://nginx:9082` (`mailcowauth.php`): app passwords first, then mailbox password or IdP; per-protocol `*_access` flags | `dovecot.conf:66-69`, MC `data/conf/dovecot/auth/passwd-verify.lua:19-29`, `mailcowauth.php:94-109` |
| Auth cache | positive 300 s, negative 60 s, key `service:user:password` | `dovecot.conf:68,275-278` |
| Master user | `user*master@mailcow.local`, random per start unless `DOVECOT_MASTER_USER/PASS` set | `dovecot.conf:51,55-60`, `entrypoint:180-190` |

**Namespaces.**

| Namespace | Prefix / separator | Notes | Evidence |
|---|---|---|---|
| Private `inbox` | `""` / `/` | Maildir++; folders are siblings of INBOX, `INBOX/x` also possible; `listescape` allows dots | `dovecot.folders.conf:1-4,307`, `dovecot.conf:23,224` |
| Shared | `Shared/%u/` / `/` | `list = children`, `subscriptions = no`, per-user index only (no INDEXPVT, so `\Seen` is shared); owner INBOX appears as `Shared/<owner>/INBOX` | `entrypoint:197-207`, `dovecot.conf:52`, DOC `u_e-dovecot-public_folder.en.md:18` |
| Public | none by default | admin recipe adds `Public/` | DOC `manual-guides/Dovecot/u_e-dovecot-public_folder.en.md:5-16` |

**Special-use folders.** Auto-created and subscribed: `Trash` (\Trash), `Archive` (\Archive), `Sent` (\Sent), `Drafts` (\Drafts), `Junk` (\Junk) (`dovecot.folders.conf:5-8,75-78,109-112,167-170,195-198`). Another 94 localized names ("Deleted Items", "Papierkorb", "Sent Items", "Spam" ...) only receive the flag if they exist (`dovecot.folders.conf:9-306`), so **several folders can carry the same special-use flag**. No \All, \Flagged or virtual folders.

**Mail plugins** (`entrypoint:113-123`; FTS variant): global `quota acl zlib mail_crypt mail_crypt_acl mail_log notify fts fts_flatcurve listescape replication lazy_expunge`; imap adds `imap_quota imap_acl imap_zlib imap_sieve`; lmtp adds `sieve`.

- Quota: dict/SQL root `Userquota`, storage limit from the mailbox row, `Trash` gets +100 %, warnings at 80 % and 95 % (`dovecot.conf:196-197,214-215`, `entrypoint:131`). A mailbox with quota 0 returns no QUOTA line (DC `src/plugins/imap-quota/imap-quota-plugin.c:66-68`).
- Full-text search: **Flatcurve (Xapian)**, `fts_autoindex = yes` excluding \Junk and \Trash, languages `en es de`, no substring search by default (MC `data/conf/dovecot/conf.d/fts.conf:3-24`, DOC `u_e-dovecot-fts.en.md:171-180`). Enabled on new installs (`generate_config.sh:345` `SKIP_FTS=n`), disabled on upgraded ones (`_modules/scripts/new_options.sh:159`). FTS may be absent.
- Compression at rest `zlib_save = lz4`; encryption at rest `mail_crypt` with global EC keys (`dovecot.conf:236-241`). Both transparent to IMAP.
- Push: none beyond IDLE/NOTIFY (no push-notification plugin). Pushover is an Rspamd exporter at SMTP time (MC `data/conf/rspamd/local.d/metadata_exporter.conf:14-19`).
- `lazy_expunge` is loaded but unconfigured; an optional `.EXPUNGED` "recover deleted items" recipe exists (DOC `u_e-dovecot-lazy_expunge.en.md:16-45`).

**IMAP capabilities.**

| Capability | On mailcow | Basis |
|---|---|---|
| IMAP4rev1 SASL-IR LOGIN-REFERRALS ID ENABLE IDLE SORT SORT=DISPLAY THREAD=REFERENCES THREAD=REFS THREAD=ORDEREDSUBJECT MULTIAPPEND URL-PARTIAL CATENATE UNSELECT CHILDREN NAMESPACE UIDPLUS LIST-EXTENDED I18NLEVEL=1 CONDSTORE QRESYNC ESEARCH ESORT SEARCHRES WITHIN CONTEXT=SEARCH LIST-STATUS BINARY MOVE SNIPPET=FUZZY PREVIEW=FUZZY PREVIEW STATUS=SIZE SAVEDATE | **Certain** (compiled-in string; mailcow sets no `imap_capability`) | DC `configure.ac:792-793` |
| LITERAL+, NOTIFY, METADATA, SPECIAL-USE | **Certain** by config: `imap_literal_minus` off, `mailbox_list_index` default yes, `imap_metadata = yes` + attribute dict, special-use mailboxes defined | DC `src/imap/imap-client.c:173-205`, DC `src/lib-storage/mail-storage-settings.c:129`, `dovecot.conf:178-182` |
| QUOTA, ACL + RIGHTS=texk, COMPRESS=DEFLATE | **Certain** (plugins loaded) | DC `imap-quota-plugin.c:239`, `imap-acl-plugin.c:1095-1096`, `imap-zlib-plugin.c:161` |
| STARTTLS, LOGINDISABLED, AUTH=PLAIN, AUTH=LOGIN | pre-login | DC `src/imap-login/imap-login-client.c:108-118` |
| SEARCH=FUZZY | **Absent**: advertised only for fuzzy backends; Flatcurve sets only `FTS_BACKEND_FLAG_TOKENIZED_INPUT` | DC `src/plugins/fts/fts-storage.c:919-920`, FC `src/fts-backend-flatcurve.c:702` |
| FILTER=SIEVE | **Absent**: `imap_filter_sieve` not in the plugin list (enable via `extra.conf`) | PH `src/plugins/imap-filter-sieve/imap-filter-sieve-plugin.c:21-22` |
| IMAPSIEVE=url | **Absent**: no `imapsieve_url`, so only admin rules run | PH `src/plugins/imapsieve/imap-sieve-plugin.c:24-34` |
| URLAUTH | Absent (no `imap_urlauth_host`) | DC `imap-client.c:191-198` |
| OBJECTID, REPLACE, UTF8=ACCEPT, APPENDLIMIT, CREATE-SPECIAL-USE, MULTISEARCH, IMAP4rev2 | **Absent** in 2.3.21.1 (not in the string; no REPLACE command) | DC `configure.ac:793`, `src/imap/imap-commands.c:19-78` |

LIVE CHECK items: exact advertised string, NOTIFY behaviour on Docker volumes, PREVIEW cost, METADATA size limits, COPYUID on cross-namespace moves.

### 2.2 Limits for a middleman on one container IP

| Limit | Value | Meaning for cowlook | Tunable | Evidence |
|---|---|---|---|---|
| `mail_max_userip_connections` | 500 (default 10) | per user + IP + protocol; harmless | `extra.conf` | `dovecot.conf:267`, DC `src/login-common/login-settings.c:75` |
| `service imap` process_limit | **1024** default, `client_limit = 1` | max 1024 concurrent IMAP sessions for the whole server, all clients | `extra.conf` (`service imap { process_limit = N }`) | `dovecot.conf:152-156`, DC `src/imap/imap-settings.c:46-47` |
| `service imap-login` | `service_count = 1`, `process_limit = 10000` | one login process per connection; for TLS sessions it stays as TLS proxy and keeps counting | `extra.conf` | `dovecot.conf:122-126`, https://doc.dovecot.org/2.3/admin_manual/login_processes/ |
| `service managesieve` | `process_limit = 256`; managesieve-login falls back to `default_process_limit = 100`, which also caps logged-in STARTTLS sessions | never hold ManageSieve connections open | `extra.conf` | `dovecot.conf:110-121,157-159`, DC `src/master/master-settings.c:216` |
| `default_client_limit`, `default_vsz_limit` | 10400, 1024 M | set after the `extra.conf` include, so not overridable there | edit `dovecot.conf` | `dovecot.conf:302,306-307` |
| Container ulimits | nproc 65535, nofile 20000/40000 | | compose override | `docker-compose.yml:339-343` |
| Idle timeouts | 30 min without client input outside IDLE; inside IDLE the 2-minute keepalive resets the timer, so IDLE never times out; pre-login 3 min; hibernation off | generic servers still need re-IDLE below 29 min | `imap_idle_notify_interval` | DC `src/imap/imap-common.h:5`, `src/imap/cmd-idle.c:124-127`, `imap-settings.c:97,109`, `src/lib-master/master-interface.h:114` |
| `imap_max_line_length` | 2 M (default 64 k) | long UID sets fine | `extra.conf` | `dovecot.conf:274` |
| Message size | Postfix 104857600 bytes; Rspamd 128 MiB; ClamAV scans up to 20 MB; no IMAP APPEND limit except quota | | `extra.cf` + Rspamd files | MC `data/conf/postfix/main.cf:30`, `data/conf/rspamd/local.d/options.inc:13`, `antivirus.conf:10`, DOC `u_e-postfix-attachment_size.en.md` |
| Recipients | Postfix defaults: 1000 per message, 1000 alias expansion | | `extra.cf` | https://www.postfix.org/postconf.5.html (`smtpd_recipient_limit`), DOC `u_e-mailcow_ui-groups.en.md:41-42` |
| SMTP connections per client IP | default 50, clients in `mynetworks` exempt | | `extra.cf` | postconf(5) `smtpd_client_connection_count_limit`, `smtpd_client_event_limit_exceptions`; `main.cf:19` |
| Sending rate limits | none by default; per mailbox or domain "N / 1{s,m,h,d}" in Redis `RL_VALUE`, only for authenticated senders | 4xx soft reject | mailcow UI/API (admin) | MC `data/web/inc/functions.ratelimit.inc.php:58,119`, `data/conf/rspamd/lua/rspamd.local.lua:738-800` |
| Failed-login bans | 10 attempts / 600 s, ban 1800 s; **private addresses are never banned** | no brute-force protection through cowlook unless the client IP is forwarded | UI | MC `data/Dockerfiles/netfilter/modules/Options.py:9-18`, `Netfilter.py:127-130` |

Real client IPs can be forwarded only if the admin sets `login_trusted_networks` (IMAP `ID x-originating-ip`, DC `src/imap-login/imap-login-cmd-id.c:72-83`); mailcow's own Roundcube guide uses exactly this plus a `remote <net> { disable_plaintext_auth = no }` block (DOC `third_party/roundcube/third_party-roundcube.en.md:186-203,490-531`).

### 2.3 Server-side reactions to IMAP actions

| Client action | Server reaction | Evidence |
|---|---|---|
| COPY or MOVE into `Junk` | `report-spam.sieve` pipes the message to Rspamd: fuzzy delete (flag 13), `learnspam`, fuzzy add (flag 11) | `dovecot.conf:203-205`, MC `data/Dockerfiles/dovecot/report-spam.sieve`, `rspamd-pipe-spam:6-8` |
| COPY or MOVE from `Junk` to any folder | `report-ham.sieve` learns ham, **unless** the destination is literally `Trash` | `dovecot.conf:208-211`, `report-ham.sieve:3-11` |
| APPEND to Junk, STORE flags | nothing: causes are `COPY` only; MOVE counts as COPY | PH `src/plugins/imapsieve/imap-sieve-storage.c:650-662` |
| Folder matching | by exact mailbox name (`Junk`), not by \Junk flag; a folder named "Spam" or `Shared/x/Junk` does not trigger | PH `imap-sieve-storage.c:1074-1085` |
| Delivery with `X-Spam-Flag: YES` | filed into `Junk` by the global after-script | MC `data/conf/dovecot/global_sieve_after:11-13` |
| Delivery to `user+tag@` with `X-Moo-Tag` | filed into `INBOX/<Tag>` (created on demand) when the user chose "subfolder" | `global_sieve_after:15-25` |
| Duplicate Message-ID within 1 min | discarded | `global_sieve_after:27-30`, `dovecot.conf:232-233` |
| Quota at 80 % / 95 % | warning mail delivered into the mailbox | `dovecot.conf:214-215,250-257`, MC `data/Dockerfiles/dovecot/quota_notify.py:57-67` |
| Trash / Junk ageing | **none** (no `autoexpunge`); only an optional admin cron | DOC `u_e-dovecot-expunge.en.md:1-3,66-116` |

Learning is global (Bayes without `per_user`, MC `data/conf/rspamd/local.d/statistic.conf`) and synchronous inside the COPY/MOVE command (three HTTP calls per message), so bulk junk moves are slow. The docs state the contract in one line: "Rspamd learns mail as spam or ham when you move a message in or out of the junk folder to any mailbox besides trash" (DOC `manual-guides/Rspamd/u-e-rspamd-work-with-spamdata.en.md:3`).

**Keywords.** The mailcow configuration reacts to no keyword. SOGo uses `$label1`-`$label5`, `$forwarded`, `$mdnsent` (SOGO `SoObjects/SOGo/SOGoDefaults.plist:147-155`). Dovecot accepts arbitrary keywords up to 50 characters (DC `mail-storage-settings.c:118`); Maildir stores 26 per folder in file names, more only in the index (https://doc.dovecot.org/2.3/admin_manual/mailbox_formats/maildir/).

### 2.4 Sieve and ManageSieve

**Extensions** (`dovecot.conf:199,217-218`; defaults from PH `src/lib-sieve/sieve-extensions.c:115-129,150-158,171-175`):

| Class | Extensions |
|---|---|
| Default on | fileinto, reject, envelope, encoded-character, vacation, subaddress, comparator-i;ascii-numeric, relational, regex, imap4flags, copy, include, body, variables, enotify (mailto), environment, mailbox, date, index, ihave, duplicate, mime, foreverypart, extracttext |
| Added by mailcow | vacation-seconds, editheader, and deprecated `notify`, `imapflags` |
| Global scripts only | vnd.dovecot.pipe, vnd.dovecot.execute |
| Not available | spamtest, spamtestplus, virustest, special-use, mboxmetadata, servermetadata, ereject; `fcc` does not exist in 0.5.21.1 |

Limits: script size 1 M, `sieve_max_redirects = 100`, `sieve_max_actions = 101`, unlimited script count and storage (`dovecot.conf:219-223`). Vacation: minimum period 5 s, **default period 60 s** (always emit `:days`/`:seconds`), replies sent from the recipient address; redirect uses the recipient as envelope sender (`dovecot.conf:200-201,225-227`). Vacation only answers when the user's address is in the headers; aliases must be listed in `:addresses` (DOC `u_e-dovecot-catchall_vacation.en.md`).

**ManageSieve.** Port 4190, STARTTLS, PLAIN/LOGIN, same passdb (service name `sieve`, gated by `sieve_access`). Post-login CAPABILITY lists `IMPLEMENTATION`, `SIEVE`, `MAXREDIRECTS "100"`, `NOTIFY`, `VERSION "1.0"` (PH `src/managesieve/cmd-capability.c:26-52`). XCLIENT is offered to trusted networks only (PH `src/managesieve-login/client.c:88-90`).

**Storage and the single active script.** `sieve = /var/vmail/sieve/%u.sieve` has no driver prefix, so Pigeonhole's legacy mode applies: that path is the **active-script symlink**, scripts live in `~/sieve/` (PH `src/lib-sieve/sieve-storage.c:412-477`, `storage/file/sieve-file-storage.c:586-615`). Several scripts, exactly one active (SETACTIVE).

**Execution sequence at delivery** (`dovecot.conf:228-231`, comment in `global_sieve_after:2`):

1. `global_sieve_before.sieve` (admin, empty by default)
2. per-user **prefilter** from the mailcow UI (SQL table `sieve_filters`, dict lookup `name=active`)
3. the user's active ManageSieve script
4. per-user **postfilter** from the mailcow UI
5. `global_sieve_after.sieve`

"the next script is only executed if an implicit or explicit "keep" is in effect" (PH `INSTALL:407-409`). Consequence: a user rule that does `fileinto`/`discard`/`redirect` without keep ends the chain; spam-to-Junk, tag handling and duplicate discard are skipped for that message.

**mailcow UI filters.** Stored in MySQL (`sieve_filters`, views `sieve_before`/`sieve_after`; MC `data/web/inc/init_db.inc.php:63-68,746-775`, `entrypoint:64-109`). One active script per type and mailbox. Creating them needs the `filters` ACL, which only admins and domain admins have (`functions.mailbox.inc.php:206-215`, MC `data/web/api/openapi.yaml:13039-13042`); mailbox users can only view. They are invisible to ManageSieve and unaffected by SETACTIVE.

**SOGo.** Script name `sogo` (SOGO `SoObjects/SOGo/SOGoSieveManager.m:63`); every save deletes and re-uploads it and activates it only if no other script is active (`:854-870,922,1336-1363`). A five-minute cron (`sogo-tool update-autoreply`) logs in with the Dovecot master user (MC `docker-compose.yml:250-251`). mailcow's user UI has no vacation or forwarding setting at all (MC `data/web/templates/user/*.twig`).

**FILTER=SIEVE**: not enabled (2.1).

### 2.5 Shared folders and ACLs

- Backend `acl = vfile` with `acl_shared_dict` (`dovecot.conf:190-195`); IMAP commands GETACL, SETACL, DELETEACL, LISTRIGHTS, MYRIGHTS are available to every user. Identifiers: user name, `$group`, `anyone`, `authenticated`, `-` prefix for negative rights (DC `imap-acl-plugin.c:25-29`).
- `ACL_ANYONE=disallow` is the default (`generate_config.sh:259`, `entrypoint:111`); SETACL then fails with "'anyone' identifier is disallowed" (DC `imap-acl-plugin.c:790-822`).
- Grantees see `Shared/<owner>/<folder>` only where they hold `l`; subscriptions are stored in their own namespace. `GETQUOTAROOT` on shared folders answers "Not showing other users' quota" (DC `imap-quota-plugin.c:100-103`).
- **Mailbox groups** (new): a group share becomes ACL `group=mcg_<id>` on every folder of the owner, members get the group through userdb `acl_groups`; rights presets read `lrs`, write, full; optional auto-subscribe; reconciled every 15 minutes (MC `data/web/inc/lib/mailcow/MailboxGroup/Service/SharingService.php:15-31,50-56`, `entrypoint:130-131`, DOC `manual-guides/mailcow-UI/u_e-mailcow_ui-groups.en.md:71-89`). In IMAP these show as `$mcg_<id>`. "Shared mailboxes" have no login of their own (`u_e-mailcow_ui-groups.en.md:110-118`).
- `acl.diff` only touches SOGo's ACL editor template: it filters the user list to `userClass: 'normal'`, hiding the "any authenticated user"/public pseudo-users (MC `data/Dockerfiles/sogo/acl.diff:7-8`). At this commit the patch is copied into the image but its application is commented out (`bootstrap-sogo.sh:134-145`); Dovecot's `acl_anyone` is what actually enforces the rule for mail.

### 2.6 Per-user features outside the webmail

User ACL columns gate each feature in the UI (`init_db.inc.php:830-849`). API keys become role `admin` (MC `data/web/inc/sessions.inc.php:61-62`) and admins get every ACL (`functions.acl.inc.php:183-195`), so **user ACLs are not enforced for key-based calls** and no endpoint reads them.

| Feature | API (all under `/api/v1/`) | Recommendation |
|---|---|---|
| Quota, protocol flags, rate limit, last logins | `get/mailbox/{mailbox}` | IMAP QUOTA is enough; API optional |
| Spam thresholds | `get/spam-score/{mailbox}`, `edit/spam-score` | deep-link first; good proxy candidate |
| Allow / deny sender lists | `get/policy_wl_mailbox/{m}`, `get/policy_bl_mailbox/{m}`, `add/mailbox-policy`, `delete/mailbox-policy` | maps to Outlook safe/blocked senders; proxy candidate |
| Quarantine | `get/quarantine/all`, `get/quarantine/{id}`, `edit/qitem` (release, learnham, learnspam) | deep-link `/quarantine`; a key sees every user's items |
| Temporary aliases | `get/time_limited_aliases/{m}`, `add/`, `edit/`, `delete/time_limited_alias` | proxy candidate |
| Tagged-mail handling | `edit/delimiter_action` (no read endpoint; state in Redis) | deep-link |
| TLS policy, quarantine notification | `edit/tls_policy`, `edit/quarantine_notification`, `edit/quarantine_category`; read via mailbox attributes | deep-link |
| App passwords, password, 2FA, FIDO2 | `get/`, `add/`, `edit/`, `delete/app-passwd`; `edit/mailbox` | deep-link (security-sensitive) |
| Sync jobs (imapsync, incl. XOAUTH2 sources) | `get/syncjobs/{m}`, `add/`, `edit/`, `delete/syncjob` | deep-link |
| Pushover | `edit/pushover`, `edit/pushover-test` | deep-link |
| Admin Sieve filters (read-only for users) | `get/filters/{m}`, `get/active-user-sieve/{m}` | optional "filters set by your administrator" note |
| Forwarding, auto-reply | none (Sieve) | implement in cowlook |

SOGo itself only deep-links: its toolbar gets a "mailcow Preferences" button pointing to `/user` (MC `data/Dockerfiles/sogo/navMailcowBtns.diff:2-6`).

### 2.7 mailcow REST API

- Shape: `GET /api/v1/get/...`; `POST /api/v1/{add,edit,delete}/...` with JSON (`edit` = `{"items": [...], "attr": {...}}`); failures also return HTTP 200, check `type` (`openapi.yaml:16-29`). 244 documented paths.
- Auth: header `X-API-Key`; keys are read-only or read-write, bound to IPs/CIDRs or "skip IP check", several keys can exist; "A key acts as an administrator" (`openapi.yaml:8-13`, DOC `manual-guides/mailcow-UI/u_e-mailcow_ui-api.en.md:7-15,53-61`). A wrong key from a public IP feeds fail2ban (`sessions.inc.php:74-96`).
- The same routes work with a logged-in UI session cookie (`MCSESSID`, 3 h, bound to the User-Agent) and then act as that user with the user's ACLs (MC `data/web/inc/vars.inc.php:161-168`, `sessions.inc.php:155-165`). Non-fetch requests are refused via `Sec-Fetch-Dest` (`json_api.php:51-55`).
- Limits: no rate limiting; nginx body limit 64 MB for UI/API (DOC `u_e-postfix-attachment_size.en.md:29`); every call is logged to Redis `API_LOG` (`json_api.php:10-41`).
- Internal URL used by mailcow's own Roundcube guide: `http://nginx` (DOC `third_party-roundcube.en.md:416-432`).

### 2.8 Outgoing path

| Topic | Fact | Evidence |
|---|---|---|
| Ports | 587 STARTTLS mandatory, 465 implicit TLS, 588 internal (AUTH without TLS, built for SOGo), 25 for MX | MC `data/conf/postfix/master.cf:2-8,12-18,30-36,48-53`, `docker-compose.yml:380-383` |
| Auth | SASL through Dovecot (same passdb, service `smtp`); `smtpd_tls_auth_only = yes` except 588 | `main.cf:98-101,109` |
| Sender check | `reject_authenticated_sender_login_mismatch` against `smtpd_sender_login_maps` (aliases, sender ACL including `*` and `@domain`) | `main.cf:102-107`, MC `data/Dockerfiles/postfix/postfix.sh:329-384` |
| Unauthenticated path | the Docker subnet is `mynetworks` (`mynetworks_style = subnet`): relay and sender checks are skipped | `main.cf:11-13,19`, `master.cf:6-8`, DOC `u_e-postfix-unauthenticated-relaying.en.md:1-3` |
| Sent copy | not stored by the server; Dovecot's `submission_host = postfix:588` only serves Sieve | `dovecot.conf:78,266` |
| DKIM | Rspamd signs authenticated mail, domain taken from the **envelope** sender, keys per domain in Redis | MC `data/conf/rspamd/local.d/dkim_signing.conf:10,16,22,26-30` |
| ARC | inbound and forwarded mail only (`sign_authenticated = false`) | `local.d/arc.conf:10,31` |
| Body changes after submission | optional domain-wide footer added by Rspamd; first `Received` anonymized, `X-Originating-IP` removed | `rspamd.local.lua:831-916`, MC `data/conf/postfix/anonymize_headers.pcre:1-5,17` |
| ESMTP | `chunking`, `smtputf8` discarded; DSN remains | `main.cf:164` |
| Queue | bounce after 5 d, delay warning after 4 h | `main.cf:24,28,29` |
| Rate-limit rejection | Rspamd "soft reject" with text `Ratelimit "<name>" exceeded`, i.e. a temporary 4xx at end of DATA (exact code LIVE CHECK) | RSP `src/plugins/lua/ratelimit.lua:70-71,445-447` |

Bounces are ordinary Postfix DSNs delivered to the envelope sender's INBOX. An identity not owned by the login is refused at RCPT with Postfix's 553 "not owned by user" reply (wording LIVE CHECK).

### 2.9 Capability sheet

| Area | Assume on mailcow | Feature-detect on generic IMAP |
|---|---|---|
| Delta sync | CONDSTORE + QRESYNC, UIDPLUS, MOVE | all; fall back to UID/flag diff |
| Change notification | IDLE; NOTIFY for whole-account watching | NOTIFY rare; IDLE per folder or polling |
| Folders | separator `/`, empty prefix, SPECIAL-USE, LIST-STATUS, `Junk`/`Trash`/`Sent`/`Drafts`/`Archive` exist | NAMESPACE, separator, special-use by flag then by name heuristics, XLIST |
| Search / sort | SORT, THREAD=REFS, ESEARCH, WITHIN; FTS **optional** | plain SEARCH only; local index needed anyway |
| Preview, size | PREVIEW, STATUS=SIZE, SAVEDATE | fetch body part |
| Compose | BINARY, CATENATE, MULTIAPPEND; APPEND to Sent required | Gmail and others save Sent themselves |
| Junk reporting | move in/out of `Junk` | move only; no learning guarantee |
| Rules | ManageSieve 4190 with the extension set of section 2.4, MAXREDIRECTS 100 | probe ManageSieve, read `SIEVE` capability, else no rules |
| Sharing | ACL, shared namespace `Shared/` | ACL/MYRIGHTS optional |
| Quota, metadata | QUOTA (may be empty), METADATA | optional |
| Connections | 500 per user+IP; 1024 server-wide | often 5-15 per account |
| Never assume | OBJECTID, REPLACE, FILTER=SIEVE, SEARCH=FUZZY, UTF8=ACCEPT, SMTPUTF8, server-side Sent copy | |

## 3. Implications and recommendations for cowlook

1. **Connection budget.** Options: (a) one IDLE per watched folder; (b) one NOTIFY connection per account plus an on-demand pool; (c) polling. Recommend (b) on mailcow (fallback: IDLE on INBOX plus STATUS polling), with configurable caps (default 3 per account, global cap well below 1024) and jittered reconnects. Ask admins to raise `service imap { process_limit }` in `extra.conf` for more than about 300 concurrent users.
2. **Transport inside the stack.** Options: STARTTLS with certificate pinning or hostname mapping; plaintext via a `remote <cowlook-ip> { disable_plaintext_auth = no }` block; or `login_trusted_networks`. Recommend STARTTLS by default and document the trusted-network variant, because only that one forwards the real client IP to mailcow's fail2ban. cowlook needs its own login throttling either way.
3. **Mailcow profile for folders.** Pin junk, trash, sent, drafts, archive to the literal English names when the server is declared as mailcow; never "delete from Junk" by moving to a differently named trash folder (that would learn ham): move to `Trash` or expunge in place. Run junk moves on a background connection with optimistic UI.
4. **Rules engine.** Own one script (for example `cowlook`) and keep the structured rule model in cowlook's store, regenerating the script on change. Start every script with `if header :contains "X-Spam-Flag" "YES" { stop; }` so mailcow's junk filing still wins. Use only extensions announced by ManageSieve. Always emit an explicit vacation period and `:addresses`. On first activation, detect an active `sogo` script and offer import (or `include :personal "sogo"`) instead of silently disabling it.
5. **"Run rules now".** Not available server-side. Options: client-side evaluation in the cowlook server over the cache (recommended, also works for Graph and generic IMAP), or optional use of FILTER=SIEVE when detected.
6. **Sent copy and drafts.** After a successful SMTP submission, APPEND to `Sent` with `\Seen`; surface APPEND failures (quota) separately from send failures. Tell users that domain footers are not part of the Sent copy.
7. **mailcow-specific settings.** Options: (A) deep links to `/user` and `/quarantine`; (B) server-side proxy with an admin API key, pinned to the authenticated user and an endpoint allow-list; (C) forwarding the user's mailcow UI session cookie. Recommend A for the first release; B as an opt-in "mailcow integration" for spam score, allow/deny lists, temporary aliases and read-only mailbox data. C honours user ACLs but couples to UI internals.
8. **Sharing UI.** Implement folder permissions with plain IMAP ACL; render `$mcg_*` entries read-only ("managed by group"), hide `anyone` unless SETACL accepts it, and show `Shared/<owner>` trees as additional mailboxes like Outlook does.

## 4. Risks, unknowns, and what needs an empirical spike

- **Spike 1 (half a day):** start mailcow, capture pre- and post-login CAPABILITY, NAMESPACE, LIST of shared folders, ManageSieve CAPABILITY; confirm the tables in 2.1 and 2.4.
- **Spike 2:** NOTIFY reliability and event latency with MailKit on Docker volumes; QRESYNC resync after expunge; COPYUID for moves into `Shared/`.
- **Spike 3:** junk learning timing for bulk moves (100 messages) and confirmation that moving from `Junk` to a non-`Trash` \Trash folder learns ham.
- **Spike 4:** exact SMTP replies for rate limit, sender mismatch, oversize, over-quota APPEND.
- Process exhaustion: cowlook can consume the server-wide 1024 IMAP processes and lock out phones and desktop clients.
- FTS is off on upgraded installations; search quality and speed vary per server. Substring search is off by default.
- Coexistence with SOGo while it stays installed for ActiveSync/DAV: users editing filters in SOGo will see them not applied.
- mailcow's UI/API layer is being rewritten module by module (MC `data/web/inc/lib/mailcow/README.md:3-4`); anything beyond IMAP/SMTP/ManageSieve is a moving target.
- UNVERIFIED: ManageSieve idle timeout, METADATA quotas.

Cross-topic observations found on the way:

- (02) Direct IMAP/SMTP/Sieve logins with the mailbox password are denied for mailcow-authenticated accounts with an active second factor ("TFA accounts use app passwords in mail clients"), for shared mailboxes and when the per-protocol flag is off; SOGo is exempt only through its fixed IP plus an SSO password (MC `data/web/inc/functions.auth.inc.php:283-293,419-453`, `mailcowauth.php:70-92`). App passwords carry their own protocol flags and can be created via `add/app-passwd` (`openapi.yaml:4205`).
- (03) `get/mailbox/{id}` returns `sender_acl`; group memberships via `get/mailbox-group/member/{username}` (`openapi.yaml:9823`).
- (05) Rspamd allow-lists senders found in SOGo address books (MC `data/conf/rspamd/dynmaps/settings.php:76-95,209-232`); this is lost if contacts leave SOGo's tables.
- (09/10) mailcow sync jobs now support XOAUTH2 sources (`init_db.inc.php:1091-1117`).

## 5. Open questions for the product owner

1. Is an admin-wide mailcow API key acceptable inside cowlook for optional integrations, or must cowlook work with user credentials only (deep links)?
2. May the installation guide require edits to mailcow's `extra.conf` (trusted network, `process_limit`, optionally `imap_filter_sieve`), or must cowlook run on an untouched mailcow?
3. Does SOGo stay installed (ActiveSync, DAV) next to cowlook? This decides whether SOGo rule import and coexistence are in scope.
4. Should cowlook expose folder sharing (IMAP ACL) and mailcow shared mailboxes in the first release?
5. Is quarantine handling expected inside cowlook, or is the mailcow quarantine page sufficient?
6. What is the target scale (concurrent users per mailcow host)? It drives the connection strategy.

## 6. Source index

Cloned repositories (read-only):

- mailcow-dockerized@2dbcac6 (2026-12-17): `docker-compose.yml`, `generate_config.sh`, `_modules/scripts/new_options.sh`, `data/conf/dovecot/{dovecot.conf,dovecot.folders.conf,global_sieve_before,global_sieve_after,conf.d/fts.conf,auth/passwd-verify.lua,auth/mailcowauth.php}`, `data/Dockerfiles/dovecot/{Dockerfile,docker-entrypoint.sh,report-spam.sieve,report-ham.sieve,rspamd-pipe-spam,rspamd-pipe-ham,quota_notify.py}`, `data/Dockerfiles/sogo/{acl.diff,navMailcowBtns.diff,bootstrap-sogo.sh}`, `data/conf/sogo/sogo.conf`, `data/conf/postfix/{main.cf,master.cf,anonymize_headers.pcre}`, `data/Dockerfiles/postfix/postfix.sh`, `data/conf/rspamd/{local.d/*,override.d/ratelimit.conf,lua/rspamd.local.lua,lua/ratelimit.lua,dynmaps/settings.php}`, `data/Dockerfiles/netfilter/modules/{Options.py,Regexes.py,Netfilter.py}`, `data/Dockerfiles/dockerapi/modules/DockerApi.py`, `data/web/{json_api.php,user.php,api/openapi.yaml}`, `data/web/inc/{functions.mailbox.inc.php,functions.auth.inc.php,functions.acl.inc.php,functions.ratelimit.inc.php,sessions.inc.php,vars.inc.php,init_db.inc.php}`, `data/web/inc/lib/mailcow/{README.md,MailboxGroup/Service/SharingService.php,Dovecot/Service/DovecotService.php}`, `data/web/templates/user/*.twig`.
- mailcow-dockerized-docs@9798373 (2026-12-22): `docs/manual-guides/Dovecot/*`, `docs/manual-guides/Postfix/*`, `docs/manual-guides/Rspamd/*`, `docs/manual-guides/mailcow-UI/{u_e-mailcow_ui-api,u_e-mailcow_ui-groups,u_e-mailcow_ui-sub_addressing,u_e-mailcow_ui-spamalias,u_e-mailcow_ui-spamfilter}.en.md`, `docs/third_party/roundcube/third_party-roundcube.en.md`, `docs/client/client-manual.en.md`.
- sogo@9e2adee: `SoObjects/SOGo/SOGoSieveManager.m`, `SoObjects/SOGo/SOGoDefaults.plist`.

Web sources (accessed 2026-12-26; raw files saved under `/home/vscode/cowlook/tmp/dovecot-sieve/`):

- https://raw.githubusercontent.com/alpinelinux/aports/55126a11a4b9dcd14de3068e3348e9951d144ca6/main/dovecot/APKBUILD and `.../community/dovecot-fts-flatcurve/APKBUILD`
- https://raw.githubusercontent.com/dovecot/core/2.3.21.1/ : `configure.ac`, `src/imap/{imap-client.c,imap-commands.c,imap-common.h,imap-settings.c,cmd-idle.c}`, `src/imap-login/{imap-login-client.c,imap-login-cmd-id.c,imap-login-settings.c}`, `src/login-common/login-settings.c`, `src/master/master-settings.c`, `src/lib-master/master-interface.h`, `src/lib-storage/mail-storage-settings.c`, `src/plugins/{imap-acl,imap-quota,imap-zlib,fts}/*`
- https://raw.githubusercontent.com/dovecot/pigeonhole/0.5.21.1/ : `src/lib-sieve/{sieve-extensions.c,sieve-limits.h,sieve-storage.c}`, `src/lib-sieve/storage/file/sieve-file-storage.c`, `src/managesieve/cmd-capability.c`, `src/managesieve-login/client.c`, `src/plugins/imapsieve/{imap-sieve-plugin.c,imap-sieve-storage.c}`, `src/plugins/imap-filter-sieve/imap-filter-sieve-plugin.c`, `INSTALL`, `doc/plugins/imapsieve.txt`
- https://raw.githubusercontent.com/slusarz/dovecot-fts-flatcurve/v1.0.5/src/fts-backend-flatcurve.c
- https://raw.githubusercontent.com/rspamd/rspamd/4.3.2/src/plugins/lua/ratelimit.lua
- https://www.postfix.org/postconf.5.html
- https://doc.dovecot.org/2.3/admin_manual/mailbox_formats/maildir/
- https://doc.dovecot.org/2.3/admin_manual/login_processes/
