# 05 - SOGo feature parity, data and replacement options

> cowlook research report | 2026-12-26 | status: draft, not yet cross-verified

Pointer convention: `mailcow/` = mailcow-dockerized@2dbcac6, `docs/` = mailcow-dockerized-docs@9798373, `sogo/` = sogo@9e2adee (5.12.14). Nothing here was run against a live mailcow: all behaviour is read from source and documentation. Items marked UNVERIFIED or "not executed" are inferences that the spikes in section 4 must confirm.

## 1. Executive summary

- In mailcow, SOGo is three products in one container: (U) a web UI, (P) the only CalDAV / CardDAV / ActiveSync / free-busy server, and (J) the owner of groupware data in MySQL plus four cron jobs. "Replace the web UI" touches only the first; the other two disappear with the container (`SKIP_SOGO=y`).
- mailcow already runs SOGo as a head-less, proxy-authenticated service: `SOGoTrustProxyAuthentication=YES`, nginx validates credentials in PHP and passes `x-webobjects-remote-user`; SOGo's own login cannot work because `_sogo_static_view.c_password` is a random hash. Any container on the mailcow network can therefore act as any user against `sogo:20000` by sending that header, no password needed for calendar and contact operations (read from source, not executed).
- SOGo implements `sync-collection`, `calendar-query`, `calendar-multiget`, `addressbook-query/multiget`, ACL reports and RFC 6638-style implicit scheduling; it does not implement the RFC 4791 `free-busy-query` REPORT (free/busy is a scheduling POST or `freebusy.ifb`). Sync tokens are plain second-resolution timestamps and several preconditions (`If-None-Match: *`, `DAV:limit`) are ignored.
- Groupware data is simple to read: raw iCalendar / vCard text in `sogo_store.c_content`, folder registry in `sogo_folder_info`, ACLs in `sogo_acl`, preferences as two JSON blobs in `sogo_user_profile` (`c_defaults`, `c_settings`).
- SOGo owns one ManageSieve script called `sogo`, regenerated from JSON on every preferences save and by a 5-minute cron; it never parses Sieve. Two rule editors on the same mailbox will overwrite or deactivate each other unless ownership is assigned explicitly.
- ActiveSync is real usage, not legacy: mailcow's Android guide is EAS-only and iOS documents it for push mail. cowlook should never implement EAS; removing SOGo removes it.
- Recommended: strategy C. v1 = strategy A (cowlook replaces the UI and talks CalDAV / CardDAV to SOGo through the trusted header, exactly like any other CalDAV provider); keep SOGo for external clients, EAS, resources and cron jobs. Design the backend as a pluggable DAV provider so SOGo can later be swapped for a bundled DAV server (best fit found: Davis) without touching the UI.
- Never read or write SOGo's MySQL tables at runtime (memcached caching, schema ownership). Use SQL or the JSON endpoints only for a one-off, read-only preference import.
- Sieve: cowlook should own its own script and SOGo's filter, vacation and forward editors should be switched off in `sogo.conf` at cut-over.
- mailcow's roadmap (updated 2026-12-16) has no plan to drop SOGo; it lists JMAP and a user API as "planned" and has just added SOGo group calendars. Building on SOGo as backend is not betting on a deprecated component.

## 2. Findings

### 2.1 Feature inventory and classification (questions 1 and 2)

Class: U = web UI only, P = protocol service for external clients, J = background job. "Default" = SOGo default, not set by mailcow (`sogo/SoObjects/SOGo/SOGoDefaults.plist`).

| Area | Capability in mailcow's SOGo | Enabled by | Class |
|---|---|---|---|
| Mail | Folder tree, list, reading pane, threads, flags, search, quota, subscriptions, drag and drop, popup compose, HTML editor, attachments, save / export folder as zip, view source (`sogo/UI/MailerUI/product.plist`) | always | U |
| Mail | Labels = IMAP keywords `$label1`..`$label5`, user-defined keys; `$forwarded`, `$MDNSent` (`SOGoDefaults.plist:147-155`) | default | U (data in IMAP + `c_defaults`) |
| Mail | Folder sharing through IMAP ACL | `SOGoIMAPAclConformsToIMAPExt` (`mailcow/data/conf/sogo/sogo.conf:71`) | U |
| Mail | iTIP buttons in the reader: accept, decline, tentative, delegate, add to / delete from calendar (`sogo/UI/MailPartViewers/product.plist`); TNEF, vCard viewers | always | U |
| Mail | S/MIME sign, encrypt, decrypt server-side; PKCS#12 upload, key stored in `c_defaults.SOGoMailCertificate` (`sogo/SoObjects/Mailer/SOGoMailAccount.m:1442-1477`) | default `SOGoMailCertificateEnabled=YES` (`SOGoDefaults.plist:132`) | U |
| Mail | User-added external IMAP accounts (passwords in `c_defaults`, plain text because `SOGoSecretType` is unset) | `SOGoMailAuxiliaryUserAccountsEnabled=YES` (`sogo.conf:49`) | U |
| Mail | "Delete mail older than X" | `SOGoEnableMailCleaning=YES` (`sogo.conf:20`) | U |
| Calendar | Several calendars per user, colours, day / week / month / multi-column views, events and tasks (VTODO), recurrence with exceptions, categories, classification, time zones, print | always | U + P |
| Calendar | Sharing: per-user roles (viewer, date-and-time viewer, responder, modifier, creator, eraser) per classification; subscribe to other users' calendars | `SOGoCalendarDefaultRoles` (`sogo.conf:2-6`) | U + P (subscribed folders also appear in DAV) |
| Calendar | Web calendars (ICS URL), fetched by SOGo with libcurl and materialised as a folder; refresh only on login or manual reload (`sogo/SoObjects/Appointments/SOGoWebAppointmentFolder.m:104-222`) | always | U |
| Calendar | Import / export `.ics`; public links | `SOGoEnablePublicAccess=YES` (`sogo.conf:33`) | U + P |
| Calendar | Invitations: implicit scheduling on save, direct write into internal attendees' calendars, iMIP mail to others, conflict check, resource auto-accept (mailcow "Resources": `kind`, `multiple_bookings`, `mailcow/data/Dockerfiles/sogo/bootstrap-sogo.sh:89-94`) | `SOGoAppointmentSendEMailNotifications=YES` (`sogo.conf:10`) | P + U |
| Calendar | Reminders: browser pop-ups (U); e-mail alarms via `sogo_alarms_folder` + cron | `SOGoEnableEMailAlarms=YES` (`sogo.conf:14`) | U / J |
| Calendar | Free/busy: attendee editor (U), scheduling POST, `/SOGo/dav/<user>/freebusy.ifb`, public variant | always / public access | U + P |
| Contacts | Personal and extra address books, "collected" book, lists, categories, LDIF / vCard import-export, sharing, subscriptions | always | U + P |
| Contacts | Global address book per domain, read-only, fed from `_sogo_static_view` | domain `gal` flag (`bootstrap-sogo.sh:103-104,119`) | U + P |
| Preferences | Identities (name, e-mail, reply-to, signature, default), free From address | `SOGoMailCustomFromEnabled=YES` (`sogo.conf:51`) | U |
| Preferences | Filters, vacation (dates, times, weekdays, subject, addresses), forward | `SOGoSieveScriptsEnabled`, `SOGoVacationEnabled`, `SOGoForwardEnabled` = YES (`sogo.conf:80,82,17`); period default YES | U + J |
| Preferences | Notification by Sieve | default NO, off in mailcow | - |
| Preferences | Language, time zone, date formats, compose type, reply and signature placement, remote images (default `never`), calendar defaults, categories | defaults | U |
| Preferences | Password change, SOGo TOTP | `SOGoPasswordChangeEnabled=NO` (`sogo.conf:76`); login is by mailcow | not used |
| Delegation | Mail "send as" delegates (`c_settings.Mail.DelegateTo/DelegateFrom`, `sogo/SoObjects/SOGo/SOGoUser.m:913-958`); calendar-proxy | always | U + P |
| Protocol | CalDAV, CardDAV at `/SOGo/dav/` | defaults YES (`SOGoDefaults.plist:38-39`); per-mailbox `dav_access` in mailcow | P |
| Protocol | ActiveSync 2.5-14.1: mail, calendar, contacts, tasks, GAL search, OOF, Ping (`sogo/ActiveSync/SOGoActiveSyncDispatcher.m:4520-4522`); Microsoft licence caveat (`sogo/ActiveSync/README`) | built in image (`mailcow/data/Dockerfiles/sogo/Dockerfile:103-105`); `eas_access` | P |
| Jobs | `sogo-ealarms-notify` every minute, `sogo-tool update-autoreply` every 5 minutes, `expire-sessions` every minute, `backup ... ALL` daily (`mailcow/docker-compose.yml:246-253`) | ofelia labels | J |

Client documentation shows how much is P: Android = "Microsoft Exchange ActiveSync" only (`docs/docs/client/client-android.en.md:1-5`), iOS profile with CalDAV / CardDAV or EAS (`docs/docs/client/client-apple.en.md`), Thunderbird and DAV clients use `/SOGo/dav/<email>/Calendar/personal/` (`docs/docs/client/client-manual.en.md`). mailcow also hard-codes SOGo URLs in `.well-known` rewrites (`mailcow/data/conf/nginx/templates/sites-default.conf.j2:88-89`), `autodiscover.php:283-296` and `mobileconfig.php:150-207`.

### 2.2 Data model (question 3)

All tables live in the mailcow MySQL database (`mailcow/data/web/inc/init_db.inc.php:1368-1579`; URLs in `bootstrap-sogo.sh:41-66`).

| Table | Content | Notes |
|---|---|---|
| `sogo_folder_info` | One row per calendar / address book: `c_path` `/Users/<uid>/Calendar/<name>`, `c_path2` = owner, `c_foldername`, `c_folder_type` `Appointment` or `Contact` | `personal` is auto-created on first access (`sogo/SoObjects/SOGo/SOGoParentFolder.m:234-238`) |
| `sogo_store` | `(c_folder_id, c_name)` -> `c_content` (raw iCalendar or vCard, one resource per UID), `c_creationdate`, `c_lastmodified`, `c_version`, `c_deleted` | Soft deletes feed sync reports. Contact lists are a SOGo-specific `BEGIN:VLIST`, DAV type `text/x-vlist` (`sogo/SoObjects/Contacts/SOGoContactGCSList.m:57,100-103`) |
| `sogo_quick_appointment`, `sogo_quick_contact` | Denormalised index (start, end, cycle info, participants, next alarm; names, mail) | Derived, never migrate |
| `sogo_acl` | `c_folder_id`, `c_object` `/<owner>/Calendar/<name>`, `c_uid` (user, `<default>`, `anonymous`, `@group`), `c_role` | mailcow writes these rows itself for group grants (`mailcow/data/web/inc/lib/mailcow/MailboxGroup/Repository/GroupRepository.php:467`) and flushes memcached |
| `sogo_alarms_folder` | Pending e-mail alarms | Consumed by the cron |
| `sogo_sessions_folder` | Web sessions | Irrelevant with proxy auth |
| `sogo_cache_folder` | EAS device and folder sync state per `c_uid` | mailcow "EAS reset" deletes rows (`functions.mailbox.inc.php:5245`) |
| `sogo_admin` | Message of the day | - |
| `sogo_user_profile` | `c_uid`, `c_defaults` (JSON), `c_settings` (JSON) | Also cached in memcached |
| `_sogo_static_view` | User directory for SOGo: `c_uid`, `c_cn`, `mail`, `aliases`, `ad_aliases`, `ext_acl`, `kind`, `multiple_bookings`, random `c_password` | Rebuilt by `update_sogo_static_view()` (`mailcow/data/web/inc/functions.inc.php:983-1060`) |

Keys worth importing (`sogo/SoObjects/SOGo/SOGoUserDefaults.m`, `SOGoUserSettings.m`, `UI/Templates/PreferencesUI/UIxPreferences.wox`):

| Blob | Key | Shape |
|---|---|---|
| `c_defaults` | `SOGoMailIdentities` | array of `{fullName, email, replyTo, signature, isDefault}` (`SOGoUserDefaults.m:848-874`) |
| `c_defaults` | `SOGoSieveFilters` | array of `{name, active, match: all/any/allmessages, rules[{field, operator, value, custom_header}], actions[{method, argument}]}`. Fields: `to, cc, to_or_cc, from, subject, header, body, size`; operators: `is, contains, matches, regex, over, under` (+ `_not`); actions: `fileinto, addflag, removeflag, flag, redirect, reject, discard, keep, stop, notify` (`sogo/SoObjects/SOGo/SOGoSieveManager.m:130-217,304-653`) |
| `c_defaults` | `Vacation` | `enabled, autoReplyText, autoReplyEmailAddresses, daysBetweenResponse, customSubject(Enabled), startDate/endDate(+Enabled, epoch), startTime/endTime, weekdaysEnabled, days, ignoreLists, alwaysSend, discardMails` |
| `c_defaults` | `Forward` | `enabled, forwardAddress[], keepCopy, alwaysSend` |
| `c_defaults` | `SOGoMailLabelsColors` | `{keyword: [name, "#rrggbb"]}` |
| `c_defaults` | `AuxiliaryMailAccounts`, `SOGoMailCertificate` | external accounts incl. password; base64 certificate with key - sensitive |
| `c_defaults` | `SOGoLanguage`, `SOGoTimeZone`, `SOGoFirstDayOfWeek`, `SOGoDayStartTime/EndTime`, `SOGoCalendarDefaultReminder`, `SOGoCalendarCategories(Colors)`, `SOGoMailComposeMessageType`, `SOGoMailReplyPlacement`, `SOGoMailSignaturePlacement`, `SOGoMailDisplayRemoteInlineImages`, `SOGo{Drafts,Sent,Trash,Junk,Templates}FolderName` | scalars |
| `c_settings` | `Calendar.SubscribedFolders` (`"owner:Calendar/name"`), `FolderColors`, `FolderDisplayNames`, `FolderShowAlarms`, `FolderShowTasks`, `FolderSynchronize` (EAS), `InactiveFolders`, `FreeBusyExclusions`, `WebCalendars` (`{folderRef: url}`), `PreventInvitations(+Whitelist)`, `View` | per-module dictionaries |
| `c_settings` | `Contacts.SubscribedFolders`, `Mail.DelegateTo/DelegateFrom` | arrays |

Export paths: (1) SQL, simplest for migration; (2) `sogo-tool backup` - one property-list file per user with `preferences`, and `tables` = folder path -> `{displayname, records{c_name: c_content}, acl}` (`sogo/Tools/README.backup`, `SOGoToolBackup.m:312-456`); mailcow keeps a daily copy in `sogo-userdata-backup-vol-1`; (3) DAV: `GET /SOGo/dav/<user>/Calendar/<name>.ics`, per-item GET, LDIF export in the UI; (4) `sogo-tool user-preferences get` (documented in `sogo/Documentation/SOGoInstallationGuide.asciidoc:4224-4281`).

### 2.3 Driving SOGo head-less (question 4)

Listening: `WOPort = "0.0.0.0:20000"` (`sogo.conf:45`), container `${IPV4_NETWORK}.248`, alias `sogo` (`mailcow/docker-compose.yml:255-259`), 20 prefork workers (`sogo.conf:8`).

Authentication as deployed by mailcow:

| Mechanism | Works from a sibling container? | Evidence |
|---|---|---|
| Trusted header `x-webobjects-remote-user: <email>` | Yes. `checkLogin` returns YES unconditionally, no source-IP check | `sogo/Main/SOGo.m:355-356`; `sogo/SoObjects/SOGo/SOGoProxyAuthenticator.m:49-53,64`; `bootstrap-sogo.sh:49-50`; `docs/docs/troubleshooting/debug-admin_login_sogo.en.md:38-47` |
| Password for SOGo's own IMAP / SMTP use | Optional: `x-webobjects-auth-type: Basic` + `Authorization: Basic user:pass` | `SOGoProxyAuthenticator.m:114-149`; nginx sets all three (`sites-default.conf.j2:251-253`) |
| HTTP Basic directly against SOGo | No: the SQL source holds a random hash ("deny direct login") | `functions.inc.php:1001-1004`; `sogo/SoObjects/SOGo/SOGoDAVAuthenticator.m:49-70`. The Roundcube guide that uses `http://sogo:20000/SOGo/dav/` with the user password (`docs/docs/third_party/roundcube/third_party-roundcube.en.md:468-475`) looks stale - UNVERIFIED |
| Through nginx with Basic (user or app password) | Yes, what external clients do; PHP checks `dav_access` / `eas_access` | `mailcow/data/web/sogo-auth.php:26-53` |
| SSO master password | Only for SOGo itself: Dovecot accepts it from `.248` only | `mailcow/data/conf/dovecot/auth/mailcowauth.php:70-84` |

Two usable paths, to be chosen per deployment:

| | Direct: `http://sogo:20000` + trusted header | Public: `https://<host>/SOGo/dav` + Basic |
|---|---|---|
| Needs the user's password | no (background sync works while the user is logged out) | yes, or an app password, on every request |
| Cost per request | SOGo only | plus one PHP `auth_request` with a password check |
| Honours `dav_access`, logs to `sasl_log` | no (same as SOGo's own UI) | yes |
| Works when cowlook is not in the mailcow network | no | yes |
| Trust | cowlook can act as anyone; relies on mailcow's internal contract | none beyond a normal client |

URL layout: `/SOGo/dav/<user>/` (principal and home), `Calendar/` and `Contacts/` (home sets), `Calendar/personal/`, `Calendar/<id>/`, subscribed folders as `Calendar/<owner-as-CSS-id>_<name>/` (`sogo/SoObjects/SOGo/SOGoGCSFolder.m:134-164`), `Contacts/<domain>/` for the GAL, `Calendar/<name>.ics|.xml`, `freebusy.ifb`, `/SOGo/dav/public/<user>/...`.

Reports and methods (`sogo/SoObjects/SOGo/DAVReportMap.plist`): `sync-collection`, `calendar-query`, `calendar-multiget`, `addressbook-query`, `addressbook-multiget`, `expand-property`, `principal-property-search`, `principal-match`, `acl-principal-prop-set`, plus Inverse extensions `acl-query` (list, set, add, remove roles), `user-query`, `collection-query`, and POST `subscribe` / `unsubscribe` (`SOGoGCSFolder.m:1132-1139`, `SOGoObject.m:658-676`). Advertised classes: `calendar-access, calendar-schedule, calendar-auto-schedule, calendar-proxy, addressbook, access-control, extended-mkcol` (`SOGoObject.m:1231-1252`). `free-busy-query` is absent; free/busy is a `text/calendar` POST with `Originator` / `Recipient` headers to the calendar (`sogo/SoObjects/Appointments/SOGoAppointmentFolder.m:2436-2459,2545-2570`).

Quirks that shape the sync design:

| Quirk | Evidence |
|---|---|
| Sync token = `c_lastmodified` in seconds, "now - 1" adjustment, any number accepted, `DAV:limit` ignored | `SOGoGCSFolder.m:1269-1300,1487-1498,1505-1543`; python-caldav hints `sync-token: fragile`, `sync-token.limit: unsupported` |
| ctag = folder last-modified seconds | `SOGoGCSFolder.m:916-925` |
| `If-None-Match: *` and `If-Match: *` ignored on PUT; stale `If-Match` ignored on DELETE; UID clash = bare 409 | python-caldav hints (probed 2026-09..12) |
| ETag is a per-object version counter (`"gcs00000001"`, `sogo/SoObjects/SOGo/SOGoContentObject.m:411`); the server rewrites stored data (adds CLASS, RSVP, PARTSTAT, VTIMEZONE) yet returns a strong ETag | same; always re-GET after PUT |
| No server-side recurrence expansion, no text search, queries need a component type, no VJOURNAL | same |
| Behaviour varies by User-Agent (iPhone, iCal, Thunderbird, Android checks in about 20 places) | `SOGoAppointmentFolder.m:2586-2607`; `sogo/SoObjects/SOGo/WORequest+SOGo.h:31-40` |
| Scheduling: e-mail is skipped when `ORGANIZER` has `SCHEDULE-AGENT=CLIENT/NONE` or the component carries `X-SOGo-Send-Appointment-Notifications`; the write into internal attendees' calendars is not guarded and still runs (read in source, not executed) | `sogo/SoObjects/Appointments/SOGoAppointmentObject.m:555-569,1085-1112,1324-1334`; `SOGoCalendarComponent.m:800-802` |
| SOGo's own iMIP needs a password in the request (SMTP AUTH to port 588); without it the event is saved and the mail silently fails | `sogo/SoObjects/SOGo/SOGoMailer.m:296,356-388`; `SOGoCalendarComponent.m:920-926` |
| The user home also lists a `Mail` collection, which needs IMAP credentials; `calendar-proxy-*` collections are shown to Apple iCal only | `sogo/SoObjects/SOGo/SOGoUserFolder.m:67-83`; address `Calendar/` and `Contacts/` directly |
| No change notification; one request occupies one worker | poll ctags; limit concurrency |

Internal JSON endpoints (`/SOGo/so/<user>/Calendar/calendarslist`, `eventsblocks`, `jsonDefaults`, `jsonSettings`, `Preferences/save`, `.../userRights`; `sogo/UI/*/product.plist`): the XSRF check is skipped when the authenticator is not the web one (`sogo/UI/SOGoUI/UIxComponent.m:822-824`), so they are callable with the trusted header. They are undocumented and version-coupled; use them at most for the one-off preference import and for things DAV cannot do. The official REST API (5.12.2+) has only `Version` and `UserFolder` (`SOGoInstallationGuide.asciidoc:4283-4380`).

### 2.4 Replacement strategies (question 5)

| | A: replace UI, keep SOGo as back end | B: remove SOGo (`SKIP_SOGO=y`) | C: A now, B optional later |
|---|---|---|---|
| cowlook calendar / contact store | none (sync cache only) | own system of record, or bundled DAV server | cache only, backend pluggable |
| External DAV clients | unchanged | reconfigure everything, or serve the old `/SOGo/dav/<user>/...` paths from the new server; all clients resync | unchanged until an announced migration |
| ActiveSync | unchanged | lost (Android default setup, iOS push); only substitute found is Z-Push 2.8.0 (IMAP + CalDAV + CardDAV back ends, PHP) | unchanged |
| Existing data | stays in place | export `sogo_store`, map ACLs and subscriptions, convert VLIST, re-create web calendars | stays; migration tool written only if B is chosen |
| mailcow features | group calendar grants, resources, EAS reset, DAV / EAS access flags keep working | all lost or to be rebuilt | kept |
| Jobs | SOGo keeps e-mail alarms and backup | cowlook must add e-mail reminders, backup, free/busy | kept |
| RAM | SOGo stays (up to ~350 MiB per worker, 20 workers, `docs/docs/getstarted/prerequisite-system.en.md:30`) | saved | stays |
| Extra effort beyond a generic CalDAV / CardDAV provider (rough) | 1-2 person-weeks: header auth, quirk handling, sharing UI via `acl-query`, preference import | 8-14 person-weeks plus migration risk and support load | A, then 4-6 weeks if and when wanted |
| Main risk | SOGo quirks; two UIs during transition | data loss, broken phones, permanent divergence from upstream mailcow | lowest |

mailcow itself labels B's switch as "Skip SOGo: Will disable SOGo integration and therefore webmail, DAV protocols and ActiveSync support (experimental, unsupported, not fully implemented)" (`mailcow/generate_config.sh:340`), and the roadmap plans to replace `SKIP_*` by Compose profiles.

Candidates for a bundled DAV server in B (GitHub API, 2026-12-26):

| Server | Latest | Fit |
|---|---|---|
| Davis (PHP, sabre/dav, MIT) | v5.6.4, 2026-12-04 | Best: MariaDB / PostgreSQL, IMAP login against Dovecot with auto-create, sharing, scheduling with mail, public calendars, and "app keys" that let a webmail act as `<login>*<app_id>` without the user's password (Davis README) |
| Baïkal (PHP, sabre/dav, GPL-3) | 0.13.1, 2026-12-07 | Own user table only, slow-paced |
| Radicale (Python, GPL-3) | v3.9.4, 2026-12-22 | File storage; auth via `http_x_remote_user`, `imap`, `dovecot`; scheduling explicitly incomplete (Radicale docs) |
| Xandikos (Python, GPL-3) | v0.4.11, 2026-11-18 | Git storage, no auth, no sharing |
| Stalwart, Cyrus | v1.3.2 / 3.12.5 | Full mail servers, would replace Dovecot - out of scope |
| Own server in cowlook (.NET) | - | No mature .NET CalDAV server library found: `shinyorg/aspnet` and `simonsoanes/CalDav` were created in October 2026 (0-1 stars), `gismofx/CalDavSharp` stopped in 2021. A full RFC 4791 / 6352 / 6578 / 6638 server with client interoperability is a project of its own. Not recommended |

### 2.5 Coexistence during a transition (question 6)

- Sieve: script name is fixed to `sogo` (`SOGoSieveManager.m:63`). Every SOGo preferences save, even an unrelated one, deletes and re-uploads it (`UIxPreferences.m:2080-2090`, `SOGoSieveManager.m:1337-1363`). It is activated only if no other script is active; when one is, the Filters, Vacation and Forward tabs show an "external Sieve script detected" card whose override action makes the next save force-activate `sogo` (`SOGoSieveManager.m:854-871,922`; `sogo/UI/WebServerResources/js/Preferences/PreferencesController.js:335-338`). The 5-minute cron re-uploads the script for users with vacation enabled, using the Dovecot master user in `/etc/sogo/sieve.creds` (`sogo/Tools/SOGoToolUpdateAutoReply.m:182-184,299-331`; `mailcow/data/Dockerfiles/dovecot/docker-entrypoint.sh:180-190`). Dovecot has `date` and `relational`, so SOGo already embeds the vacation period as `currentdate` tests (`SOGoSieveManager.m:1070-1092`); cowlook can do the same and needs no job.
- All three SOGo editors return early when `SOGoSieveScriptsEnabled`, `SOGoVacationEnabled`, `SOGoForwardEnabled` are NO (`SOGoSieveManager.m:906-907`), which gives cowlook clean ownership. ActiveSync out-of-office writes the same `Vacation` key and is guarded by the same switch (`sogo/ActiveSync/SOGoActiveSyncDispatcher.m:3826-3877`), so phones lose "set OOF" when it is off.
- Keywords: adopt `$label1..5` (Thunderbird convention), `$Forwarded`, `$MDNSent`, `Junk` / `NotJunk`; import names and colours from `SOGoMailLabelsColors` so both UIs show the same labels.
- Special folders: SOGo matches by name (`Drafts`, `Sent`, `Trash`, `Junk`, `Templates`; `sogo.conf:11-12,77,81`), with per-user overrides in `c_defaults`; it does not use SPECIAL-USE. cowlook should prefer SPECIAL-USE and fall back to these names.
- Drafts: plain messages with `\Draft` in the Drafts folder (`sogo/SoObjects/Mailer/SOGoDraftObject.m:618`); in-progress state lives in SOGo's spool, so a draft being edited in SOGo is not visible elsewhere until saved.
- Identities: SOGo stores them in `c_defaults`; address rights come from `_sogo_static_view` and are enforced by Postfix. Import once, then treat cowlook's copy as authoritative; do not write back.
- Calendar: both UIs can edit the same data safely (ETag-based), but invitation mail would be sent twice if cowlook sends iMIP and SOGo is not suppressed.

### 2.6 Parity checklist (question 7)

| Feature | SOGo in mailcow today | cowlook tier | Dependency / note |
|---|---|---|---|
| Mail core (folders, list, reader, compose, search, flags, junk move) | yes | v1 must | other topics |
| Conversation view, quota, folder subscriptions | yes | v1 should | |
| Labels / categories | IMAP keywords | v1 should | import `SOGoMailLabelsColors` |
| iTIP in reader (accept / decline / tentative) | yes | v1 must | calendar back end |
| Read receipts, templates, zip export, TNEF | yes | later | |
| IMAP ACL folder sharing | yes | later | Dovecot ACL |
| S/MIME | yes, server-side | later | key custody decision |
| User-added external IMAP accounts | yes | never as UI (config-file model) | offer admin import |
| Mail auto-clean | yes | never | mailcow retention is on its roadmap |
| Multiple calendars, colours, views, recurrence, time zones | yes | v1 must | CalDAV to SOGo |
| Invitations out and in | yes | v1 must | suppress SOGo mail or pass password |
| Reminders pop-up / by e-mail | yes / yes | v1 must / later | e-mail alarms stay with SOGo cron |
| Free/busy for attendees | yes | v1 should | scheduling POST |
| Share calendars, open shared calendars | yes | v1 should | `acl-query`, `subscribe` |
| Web calendar subscriptions | yes (manual refresh) | v1 should | cowlook fetches itself, with a refresh job |
| ICS import / export, categories | yes | v1 should | |
| Tasks | yes | later | keep VTODO untouched |
| Resources, public links, print | yes | later | resources keep working via SOGo |
| Contact autocomplete incl. GAL | yes | v1 must | CardDAV to SOGo |
| Address book UI, lists, sharing, import / export | yes | v1 should / later | VLIST needs mapping |
| Identities, signatures, wildcard send-as | fixed list + free From | v1 must | topic 03 |
| Rules, auto-reply with dates, forwarding | yes | v1 must | own Sieve script, topic 07 |
| Compose and reading defaults, remote image policy | yes | v1 must (images) / should | |
| Calendar defaults, language, time zone | yes | v1 should / must | import |
| Dark mode | no | v1 must | new |
| Delegation (send on behalf) | yes | later | mailcow sender ACL |
| Password change, TOTP | off | never | mailcow UI |
| CalDAV / CardDAV / EAS / free-busy URL / autodiscover for external clients | yes | never (keep SOGo) | strategy A |
| E-mail alarms, backup, session expiry jobs | yes | never (keep SOGo) | strategy A |

## 3. Implications and recommendations for cowlook

1. Adopt strategy C. Treat "mailcow" as provider = IMAP + SMTP + ManageSieve to Dovecot / Postfix and CalDAV + CardDAV to `http://sogo:20000` with the trusted header. The CalDAV / CardDAV client is needed anyway for generic servers, so SOGo costs little extra and keeps every P and J capability alive.
2. Isolate SOGo specifics in a "SOGo dialect" of the DAV provider: header auth, fixed neutral User-Agent, ETag-diff sync (PROPFIND `getetag`) with ctag polling instead of trusting sync tokens, re-GET after PUT, client-side recurrence expansion and search, low request concurrency.
3. cowlook sends invitations itself (Outlook-style, correct identity) and marks events so SOGo stays quiet; SOGo still delivers to internal attendees. Confirm in a spike before committing.
4. Sieve ownership: cowlook writes and activates its own script; at cut-over set the three SOGo switches to NO and import `SOGoSieveFilters`, `Vacation`, `Forward` once. Until then cowlook shows which script is active and never edits `sogo`.
5. First-login import of preferences (identities, signatures, labels, folder names, locale, calendar defaults) from `jsonDefaults` / `jsonSettings` or read-only SQL. No write-back.
6. Hide, do not remove, SOGo's UI: nginx override for `/SOGo/so` via `site.*.custom` (`sites-default.conf.j2:304`), `sogo_access=0`, app link replaced; `/SOGo/dav` and `/Microsoft-Server-ActiveSync` stay.
7. Keep B possible but unbuilt: no SOGo SQL at runtime, no JSON-endpoint dependency in core flows. If B is ever required, bundle Davis rather than writing a DAV server, and plan a Z-Push decision for EAS.

## 4. Risks, unknowns, and what needs an empirical spike

- Header trust means cowlook becomes a gatekeeper for every calendar: it must never forward a client-supplied `x-webobjects-remote-user`, and a mailcow change to this mechanism would break the integration. Spike 1: PROPFIND, REPORT, PUT, DELETE, MKCALENDAR as a user from a sibling container without password.
- Scheduling suppression and internal delivery are read from source but not executed (spike 2); the same holds for `acl-query` / `subscribe` and the JSON endpoints under proxy auth (spike 3).
- Sync cost and worker starvation with 20 workers shared with EAS long-polls (spike 4: 5,000-event calendar, 50 users polling).
- Sieve coexistence and the autoreply cron on a mailbox with both scripts (spike 5).
- `SOGoWebAccessEnabled=NO` may also disable EAS (`sogo/Main/SOGo.m:435`); prefer the nginx approach (spike 6).
- Web-calendar credentials are encrypted with the request password or a key regenerated at every SOGo start (`bootstrap-sogo.sh:30,51-52`; `SOGoWebAppointmentFolder.m:64-71`) - likely already fragile; do not try to migrate them.
- Sensitive material in `c_defaults` (S/MIME private keys, external account passwords) must not be copied into cowlook without a decision.

## 5. Open questions for the product owner

1. Is keeping the SOGo container as a hidden CalDAV / CardDAV / ActiveSync back end acceptable for v1, or must the SOGo container be gone?
2. Are phones on ActiveSync and desktop DAV clients in scope to keep working unchanged?
3. Is a contacts ("People") module wanted in v1, or only recipient autocomplete?
4. May cowlook disable SOGo's filter / vacation / forward editors at cut-over?
5. Should users' existing SOGo external IMAP accounts be carried over, given the "config files only" model?
6. Is server-side S/MIME required at any stage?

## 6. Source index

Cloned sources (read 2026-12-26):
- mailcow-dockerized@2dbcac6: `docker-compose.yml`; `generate_config.sh`; `data/conf/sogo/sogo.conf`; `data/Dockerfiles/sogo/{Dockerfile,bootstrap-sogo.sh,docker-entrypoint.sh}`; `data/Dockerfiles/dovecot/docker-entrypoint.sh`; `data/conf/dovecot/{dovecot.conf,auth/mailcowauth.php}`; `data/conf/postfix/master.cf`; `data/conf/nginx/templates/{nginx.conf.j2,sites-default.conf.j2}`; `data/web/{sogo-auth.php,autodiscover.php,mobileconfig.php}`; `data/web/inc/{init_db.inc.php,functions.inc.php,functions.mailbox.inc.php}`; `data/web/inc/lib/mailcow/{Sogo,MailboxGroup}/`.
- mailcow-dockerized-docs@9798373: `docs/manual-guides/SOGo/u_e-sogo.en.md`; `docs/troubleshooting/debug-admin_login_sogo.en.md`; `docs/client/*.en.md`; `docs/third_party/roundcube/third_party-roundcube.en.md`; `docs/backup_restore/b_n_r-accidental_deletion.en.md`.
- sogo@9e2adee: `Main/SOGo.m`; `SoObjects/SOGo/{SOGoProxyAuthenticator,SOGoDAVAuthenticator,SOGoGCSFolder,SOGoObject,SOGoSieveManager,SOGoUser,SOGoUserDefaults,SOGoUserSettings,SOGoMailer,SOGoParentFolder}.m`, `DAVReportMap.plist`, `SOGoDefaults.plist`; `SoObjects/Appointments/{SOGoAppointmentFolder,SOGoAppointmentObject,SOGoCalendarComponent,SOGoWebAppointmentFolder}.m`; `SoObjects/Contacts/SOGoContactGCSList.m`; `SoObjects/Mailer/{SOGoMailAccount,SOGoDraftObject}.m`; `UI/*/product.plist`; `UI/PreferencesUI/*`; `UI/SOGoUI/UIxComponent.m`; `ActiveSync/SOGoActiveSyncDispatcher.m`; `Tools/{SOGoToolBackup,SOGoToolUpdateAutoReply}.m`, `Tools/README.backup`; `SOPE/GDLContentStore/`; `Documentation/SOGoInstallationGuide.asciidoc`.

Web (accessed 2026-12-26):
- https://mailcow.email/roadmap/ and https://mailcow.email/posts/2026/10-years-mailcow/
- https://raw.githubusercontent.com/python-caldav/caldav/master/caldav/compatibility_hints.py (`sogo` entry)
- https://raw.githubusercontent.com/tchapi/davis/main/README.md
- https://raw.githubusercontent.com/Kozea/Radicale/master/DOCUMENTATION.md
- https://raw.githubusercontent.com/Z-Hub/Z-Push/develop/README.md
- https://api.github.com/repos/{Kozea/Radicale,sabre-io/Baikal,tchapi/davis,jelmer/xandikos,stalwartlabs/stalwart,Z-Hub/Z-Push,cyrusimap/cyrus-imapd,Alinto/sogo,shinyorg/aspnet,simonsoanes/CalDav,gismofx/CalDavSharp} (release dates, repository age)

Sibling reports consulted for consistency (not modified): `01-mailcow-architecture-deployment.md` (nginx `site.*.custom`, `SKIP_SOGO`), `04-mailcow-dovecot-sieve-features.md` (Sieve extensions enabled by default, including `date` and `relational`).
