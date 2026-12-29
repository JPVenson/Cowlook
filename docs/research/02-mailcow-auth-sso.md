# 02 - mailcow authentication, single sign-on, and acting on behalf of users from a middleman server

> cowlook research report | 2026-12-26 | status: draft, not yet cross-verified

Pointer prefixes: `mc:` = mailcow-dockerized@2dbcac6, `docs:` = mailcow-dockerized-docs@9798373 (`docs/` folder), `sogo:` = sogo@9e2adee, `dovecot:` = dovecot/core tag 2.3.21.1 (single files fetched from GitHub, see section 6). "Code reading" means not run; nothing in this report was tested against a live mailcow.

## 1. Executive summary

- **One PHP script decides every mail-protocol login.** Dovecot offers only PLAIN/LOGIN and asks `mailcowauth.php` over HTTPS for IMAP, POP3, ManageSieve and (through Postfix SASL) SMTP. DAV, ActiveSync and the web UI use the same PHP functions. Dovecot accepts no OAuth tokens at this commit.
- **SOGo authenticates nobody.** nginx asks `sogo-auth.php` who owns the mailcow session, then passes a trusted user header plus a per-install random "SSO password". `mailcowauth.php` accepts that password for any mailbox, but only from the SOGo container address (`IPV4_NETWORK.248`).
- **A plain login form cannot fully replace SOGo in mailcow.** Mailboxes with 2FA are refused on mail protocols with their main password, OIDC mailboxes have no mail password, forced 2FA setup / password update and admin "login as" exist only in the mailcow UI session, and mailboxes with IMAP switched off can only be opened by impersonation.
- **The mailcow session can be verified without touching tracked files.** A `data/conf/nginx/site.*.custom` location can run `auth_request` against mailcow's own `sogo-auth.php` and receive the mailbox name. This inherits 2FA, IdP login, pending-state blocking and admin login-as.
- **Dovecot master users** (`user*master@mailcow.local`) are regenerated at every Dovecot start (plaintext in `data/conf/sogo/sieve.creds`) or static through `mailcow.conf`. They bypass `mailcowauth.php` entirely and are not bound to an address.
- **mailcow's OAuth2 server proves identity only** (one scope `profile`, opaque tokens). Token login to Dovecot is open upstream work (PR #7656, issue #6673), not merged.
- **Brute-force bans come from Redis messages, and private addresses are never banned.** A middleman inside the mailcow network cannot be banned but hides attackers unless it forwards the client address and throttles itself.
- **The REST API has only admin-level keys**; no per-user token exists.
- **Recommended, mailcow mode:** session bridge for identity plus master-user impersonation for Dovecot protocols (the trust model SOGo has today), with password pass-through as fallback and an app-password mode as the stricter alternative.
- **Recommended, generic IMAP mode:** own login form with credential pass-through, credentials encrypted at rest for the session lifetime.
- **All integration points are git-ignored extension files** (`docker-compose.override.yml`, `data/conf/nginx/*.custom`, `data/conf/dovecot/extra.conf`, `data/hooks/dovecot/`). The auth PHP code is being refactored upstream, so cowlook needs contract tests against a real mailcow.

## 2. Findings

### 2.1 The authentication chain

| Entry point | Path to the decision | Evidence |
|---|---|---|
| IMAP 143/993, POP3 110/995, ManageSieve 4190 | Dovecot: `auth_mechanisms = plain login`, `disable_plaintext_auth = yes`. passdb 1 = master passwd-file; passdb 2 = Lua, which POSTs `{username, password, real_rip, client_ip, service}` to `https://nginx:9082`, served by php-fpm as `mailcowauth.php`. userdb = SQL on `mailbox` (active 1 or 2). | `mc:data/conf/dovecot/dovecot.conf:10,15,55-69`; `mc:data/conf/dovecot/auth/passwd-verify.lua:7-22`; `mc:data/conf/nginx/templates/nginx.conf.j2:186-201`; `mc:data/Dockerfiles/dovecot/docker-entrypoint.sh:131` |
| SMTP AUTH 587 (STARTTLS), 465 (TLS), 588 (internal, no TLS needed) | Postfix `smtpd_sasl_type = dovecot`, `smtpd_sasl_path = inet:dovecot:10001`, so the same chain with service `smtp`. | `mc:data/conf/postfix/main.cf:98-101`; `mc:data/conf/postfix/master.cf:13-52` |
| CalDAV/CardDAV `/SOGo/dav`, ActiveSync | nginx `auth_request` to `sogo-auth.php`, which checks the Basic credentials with `check_login(..., service DAV or EAS)` and hands the result to SOGo. | `mc:data/conf/nginx/templates/sites-default.conf.j2:178-187,196,247`; `mc:data/web/sogo-auth.php:35-53` |
| mailcow UI | `check_login(user, pass, role=user, service=MAILCOWUI)`; OIDC code flow through `?iam_sso`; passkey login. | `mc:data/web/inc/triggers.user.inc.php:3-29,104-115,136-141` |

Order inside `mailcowauth.php`: SOGo SSO password (only if `real_rip` is the SOGo address), then `apppass_login()`, then `user_login()` (`mc:data/conf/dovecot/auth/mailcowauth.php:70-122`). Outcomes: 200; 401 "denied" (right password, login not allowed, not counted); 401 "failed" (published for banning); 503 when the IdP is unreachable, which Dovecot treats as a temporary failure (`mailcowauth.php:110-141`, `passwd-verify.lua:38-47`).

| Topic | Fact | Evidence |
|---|---|---|
| Password schemes | New hashes use `MAILCOW_PASS_SCHEME` (default BLF-CRYPT); many legacy schemes verify. | `mc:data/web/inc/functions.inc.php:130-160,870-971` |
| App passwords | Own table with per-protocol flags (imap, smtp, dav, eas, pop3, sieve) and `active`. Checked before the mailbox password. Only the app password's own flags count. Not valid for the UI. Creation needs ACL `app_passwds` and no pending state. | `mc:data/web/inc/init_db.inc.php:776-810`; `mc:data/web/inc/functions.auth.inc.php:511-514,536-545`; `mc:data/web/inc/functions.app_passwd.inc.php:8-16` |
| Mailbox protocol switches | Attributes `imap_access`, `pop3_access`, `smtp_access`, `sieve_access`, `dav_access`, `eas_access` limit the mailbox password only. Upstream confirmed this after a short regression: the switch is "Allowed protocols for direct user access (does not affect app password protocols)". The docs sentence "An app password never allows a protocol that the mailbox itself does not allow" contradicts this and looks stale. | `mc:data/web/inc/vars.inc.php:221-237`; `functions.auth.inc.php:281-293`; https://github.com/mailcow/mailcow-dockerized/issues/7595 ; `docs:manual-guides/mailcow-UI/u_e-mailcow_ui-keycloak.en.md:112` |
| Forced password update, forced 2FA setup | Set session flags `pending_pw_update` / `pending_tfa_setup`, which block UI routes, the API, SOGo and app-password creation. By code reading they do **not** block IMAP/SMTP with the current password, although the UI text says "This user will only be able to login to %s". UNVERIFIED on a live system. | `functions.auth.inc.php:413-451`; `functions.inc.php:3590-3600`; `mc:data/web/json_api.php:109-126`; `sogo-auth.php:72,120-121`; `mc:data/web/lang/lang.en-gb.json:935` |
| Caching | Dovecot caches results for 300 s (negative 60 s), keyed by service, user and password. Revocation can lag five minutes; open IMAP sessions are not closed. | `dovecot.conf:68,275-278` |

Secret used on mail protocols per auth source (`mailbox.authsource`, `init_db.inc.php:356`):

| Auth source | Web UI login | Secret for IMAP/SMTP/Sieve |
|---|---|---|
| `mailcow` | password (+ 2FA) or passkey | mailbox password if no 2FA, else app password |
| `ldap` | LDAP password (bind) | LDAP password, or app password (`functions.auth.inc.php:355-409,779`) |
| `keycloak` | OIDC redirect | only with "Mailpassword flow": a hash kept in the Keycloak attribute `mailcow_password`; otherwise app password only (`functions.auth.inc.php:295-353,554-556,619-647`) |
| `generic-oidc` | OIDC redirect | no password path exists; app password only (`functions.auth.inc.php:294-458`; `docs:manual-guides/mailcow-UI/u_e-mailcow_ui-generic-oidc.en.md:67-72`) |

### 2.2 The SOGo SSO mechanism

1. Login in the mailcow UI calls `set_user_loggedin_session()`: new session id, `mailcow_cc_username`, `mailcow_cc_role = user`, and the mailbox is appended to `sogo-sso-user-allowed` (`functions.inc.php:3559-3569`). The browser is sent to `/SOGo/so/` when the mailbox attribute `sogo_access` is set and SOGo is not skipped (`triggers.user.inc.php:163-171`).
2. nginx `location ^~ /SOGo` runs `auth_request /sogo-auth-verify`, an internal location that proxies to `http://127.0.0.1:65510/sogo-auth` (`sites-default.conf.j2:178-187,219-273`). Only that listener sets the FastCGI parameter `SOGO_AUTH_INTERNAL=1`; outside clients cannot supply it (`nginx.conf.j2:45-48,89`; `sites-default.conf.j2:123`; `sogo-auth.php:11-13`).
3. `sogo-auth.php` requires that the session user (or the dual-login user) is in `sogo-sso-user-allowed` and that neither pending flag is set. It answers `X-User: <mailbox>`, `X-Auth: Basic base64(mailbox:SSO password)`, `X-Auth-Type: Basic`; otherwise 403 (`sogo-auth.php:101-137`). nginx turns the 403 into a redirect to `/user` for browsers (`sites-default.conf.j2:220,275-280`).
4. nginx forwards the values as `x-webobjects-remote-user`, `Authorization`, `x-webobjects-auth-type`. SOGo runs with `SOGoTrustProxyAuthentication = YES` (set in the generated `sogod.plist`, not in `sogo.conf`): any request with the user header gets the proxy authenticator, whose `checkLogin` returns YES and which takes the IMAP password from the Basic header (`mc:data/Dockerfiles/sogo/bootstrap-sogo.sh:49-50`; `sogo:Main/SOGo.m:355-356`; `sogo:SoObjects/SOGo/SOGoProxyAuthenticator.m:49-53,114-156`).
5. SOGo then logs in to Dovecot IMAP (`.250:143`, STARTTLS), ManageSieve (`:4190`) and Postfix (`.253:588`) as the mailbox with the SSO password (`bootstrap-sogo.sh:43-48`; `mc:data/conf/sogo/sogo.conf:52-53`). `mailcowauth.php` accepts it only when `real_rip` equals `IPV4_NETWORK.248` and records service `SOGO` in `sasl_log` (`mailcowauth.php:70-84`). For SMTP the address is what Postfix reports; Dovecot copies `rip` into `real_rip` when none is given (`dovecot:src/auth/auth-request-fields.c:148-153`).
6. **The secret:** 32 random characters written at every Dovecot container start to host path `data/conf/phpfpm/sogo-sso/sogo-sso.pass`, mounted into php-fpm as `/etc/sogo-sso/` (`docker-entrypoint.sh:217-219`; `mc:docker-compose.yml:144,276`). The static passdb file generated next to it is no longer included by `dovecot.conf` (`docker-entrypoint.sh:220-226`; `dovecot.conf:299-305`), so only `mailcowauth.php` accepts the secret. Plain-text login without TLS is allowed for the SOGo address only (`docker-entrypoint.sh:210-215`).
7. **`_sogo_static_view`** is SOGo's user source. mailcow fills its password column with a random hash "to deny direct login" (`bootstrap-sogo.sh:112`; `functions.inc.php:1001-1015`). nginx also answers 403 for `/SOGo/so/connect` (`sites-default.conf.j2:221-223`).
8. **Admin login-as:** `/sogo-auth.php?login=<mailbox>` needs ACL `login_as` and `ALLOW_ADMIN_EMAIL_LOGIN=y`, passes the tenant check `hasMailboxObjectAccess()`, refuses pending states, switches the session to "dual login" and logs service `SSO` (`sogo-auth.php:55-99`). Read-only API keys lose `login_as` (`mc:data/web/inc/functions.acl.inc.php:196-199`).

Why the SOGo login form is blocked: 2FA, pending password or 2FA setup, IdP logins without password and the tenant limit for admins are all evaluated in the mailcow PHP session, which SOGo cannot see. The docs state: "Users always open SOGo through the mailcow UI" (`docs:troubleshooting/debug-admin_login_sogo.en.md:51-53`).

Side finding: SOGo listens on `0.0.0.0:20000` inside the mailcow network (`sogo.conf:45`). Any container there can send the trust header and act as any user for calendars and contacts.

### 2.3 Dovecot master users

- Separator `*` (`dovecot.conf:51`); login name `mailbox@domain*<master>@mailcow.local` with the master password (`docs:manual-guides/Dovecot/u_e-dovecot-static_master.en.md:28-30`).
- At every Dovecot start a random user (16 chars) and password (24 chars) are generated unless `DOVECOT_MASTER_USER` and `DOVECOT_MASTER_PASS` are set. They are written as `{SHA1}` to `dovecot-master.passwd` and in plain text to `data/conf/sogo/sieve.creds`; `cron.creds` combines the master user name with the SSO password (`docker-entrypoint.sh:180-190,229`). The docs call the random variant "recommended".
- Users today: the imapsync runner inside the Dovecot container and SOGo's auto-reply cron (`mc:data/Dockerfiles/dovecot/imapsync_runner.py:258,318-319`; `docker-compose.yml:251`).
- The master passdb has no `pass = yes`, so Dovecot's default `result_success = return-ok` ends the lookup there: the Lua passdb is never asked (`dovecot:src/auth/auth.c:27-28,97-98`; `dovecot:src/auth/auth-request.c:833-838`).
- Consequences for a middleman: no protocol switches, no 2FA rule, no `sasl_log` entry, works for any active mailbox, and works from any address including the internet because the passwd-file line has no network limit. Failed master logins are banned by netfilter rule 8 (`mc:data/Dockerfiles/netfilter/modules/Regexes.py:20`).
- An address-bound master user is possible without tracked changes: executable hooks in `data/hooks/dovecot/` run after the files are generated (`docker-entrypoint.sh:362-368`; `mc:data/hooks/README.md`), and passwd-file extra fields support `allow_real_nets` (`auth-request.c:1832-1834`). UNVERIFIED on a live system.

### 2.4 mailcow UI session internals and a same-host bridge

- Cookie `MCSESSID`, HttpOnly, SameSite=Lax, Secure on HTTPS; idle lifetime 10800 s (`mc:data/web/inc/vars.inc.php:160-168`; `mc:data/web/inc/sessions.inc.php:3-47`). Domain and path are PHP defaults: host-only, path `/` (https://www.php.net/manual/en/session.configuration.php).
- Storage: phpredis handler, `tcp://redis:6379?auth=REDISPASS` (`mc:data/Dockerfiles/phpfpm/docker-entrypoint.sh:24-28`); key `PHPREDIS_SESSION:<id>`, no locking by default (https://github.com/phpredis/phpredis README).
- Keys: `mailcow_cc_username`, `mailcow_cc_role` (user, domainadmin, admin), `dual-login{username,role}`, `pending_mailcow_cc_username`, `pending_tfa_setup`, `pending_pw_update`, `sogo-sso-user-allowed[]`, `sogo-sso-pass`, `acl`, `CSRF`, `SESS_REMOTE_UA`, `LAST_ACTIVITY`, `iam_token`, `iam_refresh_token`, `mailcow_cc_api*`.

Three ways for an add-on served under the same host name to verify the session:

| Variant | How | Survives `update.sh`? | Assessment |
|---|---|---|---|
| V1 reuse `sogo-auth.php` (UNVERIFIED on a live system) | Own internal location in `site.<name>.custom` proxying to `http://127.0.0.1:65510/sogo-auth`, used with `auth_request` (2xx allows, 401/403 deny: https://nginx.org/en/docs/http/ngx_http_auth_request_module.html); read `X-User`. Works for any path that is not `/SOGo/dav` or ActiveSync (`sogo-auth.php:15-32,101-131`). The listener exists even with `SKIP_SOGO=y` (`nginx.conf.j2:89`). | Yes: `*.custom` is git-ignored and documented as persistent (`mc:.gitignore`; `docs:manual-guides/Nginx/u_e-nginx_custom.en.md:99-111`). | Preferred. No file in the web root, no secret. Depends on an undocumented response contract. |
| V2 own PHP file in `data/web/` | Small script that includes `vars.inc.php` + `sessions.inc.php` and returns session fields. | Yes: `update.sh` commits only tracked files (`git add -u`) and merges; untracked files stay. A later upstream file with the same path aborts the merge (`mc:update.sh:446-457`). OPcache does not revalidate, so edits need a php-fpm restart (`mc:data/conf/phpfpm/php-conf.d/opcache-recommended.ini:10`). | Fallback. Can expose dual-login and role. Any `.php` in the web root is publicly reachable, so it must reveal nothing beyond the caller's own session. |
| V3 read Redis | Parse `PHPREDIS_SESSION:<id>` in cowlook. | Yes. | Discouraged: cowlook would hold `REDISPASS` and see every session cookie, including admins'. |

Each auth check also refreshes `LAST_ACTIVITY`, keeping the mailcow session alive while the user works (`sessions.inc.php:42-47`). The cookie is host-only, so all variants require cowlook under the mailcow host name.

### 2.5 mailcow as OAuth2 provider

- Library bshaffer/oauth2-server-php; grants: authorization code, resource-owner password, refresh; scope `profile` only; access token 86400 s, refresh 2678400 s (`mc:data/web/inc/prerequisites.inc.php:117-144`; `vars.inc.php:185-189`).
- Endpoints `/oauth/authorize`, `/oauth/token`, `/oauth/profile` (`docs:third_party/nextcloud/third_party-nextcloud.en.md:44-46`). `authorize.php` stores the request in the session, sends the user to the login and shows a consent form on every run (`mc:data/web/oauth/authorize.php:4-26`; `mc:data/web/index.php:5-10`). It checks only that a role is set, not the pending flags (code reading, UNVERIFIED on a live system).
- Clients are created by an admin (UI or API); generated id and secret, one redirect URI (`mc:data/web/inc/functions.oauth2.inc.php:15-66`).
- Tokens are opaque 40-character strings stored in MariaDB (`init_db.inc.php:1600-1648`). No ID token, no discovery document, no JWKS: OAuth2, not OIDC.
- Dovecot: `auth_mechanisms = plain login`, no oauth2 passdb, so these tokens cannot open a mailbox. Upstream: issue #6673 is open ("undecided"); PR #7656 (open, targets `staging`) would add OAUTHBEARER/XOAUTH2 for tokens of an external OIDC issuer trusted per domain.
- **Roundcube guide:** no OAuth and no user SSO. It passes the typed password through (`imap_host dovecot:143`, `smtp_host postfix:588`, `smtp_user %u`, `smtp_pass %p`) and keeps it encrypted in the Roundcube session (`docs:third_party/roundcube/third_party-roundcube.en.md:79,95-99`). Password-less login exists only for admins: a third-party plugin logs in with the master user from `sieve.creds`, and the guide edits tracked mailcow files for the button (`:554-632`; https://gitlab.com/-/snippets/2038244). A docs PR for Roundcube OAuth was closed unmerged (https://github.com/mailcow/mailcow-dockerized-docs/pull/889).

### 2.6 Brute-force protection and client address attribution

- netfilter subscribes to Redis channel `F2B_CHANNEL` and matches regexes; defaults: 10 attempts in 600 s, ban 1800 s, doubling up to 10000 s (`mc:data/Dockerfiles/netfilter/modules/Netfilter.py:94-125`; `Options.py:9-18`).
- Failed IMAP/POP3/Sieve/SMTP logins are published by `mailcowauth.php` itself with `client_ip` (rule 3); UI, DAV, EAS and wrong 2FA codes by the PHP UI (rule 1); master failures come from the Dovecot log (rule 8) (`Regexes.py:12-21`; `mailcowauth.php:131-141`; `functions.auth.inc.php:63-72`).
- "Private and loopback addresses are never banned" (`Netfilter.py:127-130`). Requests from the SOGo address are not published at all (`mailcowauth.php:137-139`). "Denied" logins are logged, not counted.
- `client_ip` is Dovecot's `rip`. A client can replace it with the IMAP ID field `x-originating-ip` only when its own address is in `login_trusted_networks`, which mailcow leaves empty (`dovecot:src/imap-login/imap-login-cmd-id.c:74,112`; `dovecot:src/login-common/client-common.c:146-166`). Trusted networks are also treated as secured, so no TLS is needed. ManageSieve offers `XCLIENT` to trusted clients (Pigeonhole 0.5.21.1 `src/managesieve-login/client.c:89-91,182-189`). The Roundcube guide documents exactly this (`third_party-roundcube.en.md:490-531`).
- Without forwarding, a failed login through a middleman is published with the middleman's container address, which netfilter ignores: the attacker is never banned.
- The check endpoint `https://nginx:9082` has no authentication of its own: any container on the mailcow network can POST to it and choose `real_rip` and `client_ip` freely (`mailcowauth.php:12,70-72`). The Docker network is the trust boundary.
- `sasl_log` holds one row per service, address and user; the UI shows seven days and labels private addresses "Web/EAS/Internal" (`functions.inc.php:323-341,420-436`).
- nginx trusts `X-Forwarded-For` from all private ranges (`sites-default.conf.j2:51-63`), so HTTP calls from a container can carry the real client address.
- Other limits: a per-session delay in the UI, ten wrong 2FA codes lock the second factor for 15 minutes (`functions.inc.php:1863-1896`), `mail_max_userip_connections = 500`. There is no rate limit in nginx.

What a middleman must do: (1) throttle logins itself per client address and per account; (2) forward the client address with IMAP ID before authenticating and have its own address (a /32, not the whole subnet) added to `login_trusted_networks` in `data/conf/dovecot/extra.conf`; (3) accept `X-Real-IP` only from the mailcow nginx; (4) if it runs outside the mailcow network with a public address, be put on the netfilter allowlist, otherwise its users' typos ban it; (5) never retry a rejected password automatically.

### 2.7 Two-factor authentication

- Methods: TOTP, WebAuthn, Yubico OTP. Applied in the UI login for admins, domain admins and mailboxes; SOGo inherits it through the session.
- For a mailbox of auth source `mailcow` with an active second factor, a mail-protocol login with the main password is refused as "denied" (`functions.auth.inc.php:420-454`). Docs: "Their mailbox password is refused there" (`docs:manual-guides/mailcow-UI/u_e-mailcow_ui-tfa.en.md:1-3`). DAV/EAS with the main password also fail because the result is "pending" (`sogo-auth.php:42-52`).
- The refusal is coded only in the `mailcow` branch. For `ldap` and Keycloak mail-password mailboxes the internal check falls through to `return $result` and succeeds despite a second factor (`functions.auth.inc.php:350,409`). Code reading, UNVERIFIED; it looks like an upstream inconsistency.
- Not covered: app passwords, master users, the SSO password, API keys.
- Consequence for a login form that checks passwords against IMAP: 2FA users can only enter an app password (single factor, long-lived), OIDC users cannot log in at all, passkey login is not available, and forced enrolment is not enforced.

### 2.8 REST API authentication

- Header `X-API-Key`; table `api` with `allow_from` list or `skip_ip_check`, access `ro`/`rw`, `active`; service keys from `mailcow.conf` (`sessions.inc.php:49-97`; `init_db.inc.php:190-213`; `docs:manual-guides/mailcow-UI/u_e-mailcow_ui-api.en.md`). Every key acts as role `admin`. A wrong key counts as a failed login.
- A logged-in user can call the API with the session cookie, limited by role, for example `POST /api/v1/add/app-passwd` (`mc:data/web/api/openapi.yaml:4205-4260`).
- No per-user token. The only token is a one-time login token for domain admins, valid 30 seconds (`openapi.yaml:4606-4613`).

## 3. Implications and recommendations for cowlook

### 3.1 Options

| Option | Sequence | Server must store | mailcow coverage | Security | Update survivability |
|---|---|---|---|---|---|
| (a) Own login form, pass-through | Browser posts mail address and password to cowlook. cowlook logs in to the configured IMAP server (client address forwarded) and on success issues its own session cookie. The same secret opens SMTP, Sieve and DAV. | The password (or app password), reversibly encrypted, as long as connections must be opened: session lifetime at least, permanently if sync continues after logout. | No 2FA mailboxes unless the user types an app password; no OIDC users; no passkey login; no forced-setup gate; no login-as; no IMAP-disabled mailboxes. | cowlook becomes a password endpoint: needs throttling, address forwarding, encrypted storage. | Best: only public protocols, optional `extra.conf`. |
| (b) mailcow session bridge | Browser (with `MCSESSID`) calls `/cowlook/api/...`. nginx `auth_request` asks `sogo-auth.php` (V1). nginx passes `X-User` to cowlook. No session: 403, client goes to `/`. | Nothing secret per user. | Full: 2FA, IdP, pending states, tenant check, login-as, logout propagation. | Identity is delegated to mailcow. The nginx-to-cowlook hop must be authenticated (source address plus shared secret) or other containers can forge the header. cowlook shares the origin of the mailcow UI. | Good (git-ignored file); contract risk on `sogo-auth.php`. |
| (c) OAuth2 via mailcow | cowlook redirects to `/oauth/authorize`; mailcow logs the user in, shows consent, returns a code; cowlook calls `/oauth/token`, then `/oauth/profile`. | Client id and secret in configuration. Tokens can be dropped after the profile call. | Identity for 2FA and IdP users. Consent click on every login, no logout propagation, pending flags not checked. | Standard flow; works across host names, so it allows origin isolation. | Good: documented feature (Nextcloud guide). |
| (d1) Master-user impersonation | cowlook logs in to Dovecot as `mailbox*master` for IMAP and Sieve, and to Postfix through SASL (SMTP path UNVERIFIED). | One global secret, read from a mounted file, kept in memory, re-read after an auth failure (rotation at Dovecot restart). | All mailboxes, including IMAP-disabled ones; background sync without user secrets. | Highest privilege: whoever controls cowlook reads all mail. Bypasses `sasl_log` and protocol switches. Same trust SOGo, php-fpm and imapsync already hold. | Good: file mount only; optional hook. |
| (d2) SOGo SSO secret | As SOGo does. | Same as d1. | Only from address `.248`. | As d1, but address-bound. | Poor: the SOGo container keeps `.248` even with `SKIP_SOGO=y` (`mc:data/Dockerfiles/sogo/docker-entrypoint.sh:3-7`; `docker-compose.yml:257`); cowlook would have to take over that address and SOGo's DAV/ActiveSync would be gone. |
| (e) Combinations | b+d1 (same host), c+d1 (own host name), b + app password, a as fallback. | See parts. | | | |

Variant "b + app password": after the bridge has identified the user, an app password limited to imap, smtp, sieve and dav is created with the user's own session through the documented API (as mailcow does for Apple profiles, `mc:data/web/mobileconfig.php:46-71`) and stored encrypted. It is per user, visible and revocable in the mailcow UI, and goes through `mailcowauth.php`. It adds state and failure modes (deleted password, ACL off) and cowlook would act with the user's cookie, so it is a stricter alternative, not the default.

### 3.2 Recommendation

1. **Separate two concerns in the design:** a *session authenticator* (who is the user: `PassThrough`, `MailcowSession`, `OAuth2`) and a *backend credential provider* per account (`UserPassword`, `AppPassword`, `MasterImpersonation`, `BearerToken`). Microsoft 365 needs the token provider anyway, and upstream PR #7656 would fit it later.
2. **mailcow mode default: (b) V1 + (d1).** It is the only combination that covers 2FA, IdP and passkey users, forced setup, admin login-as and IMAP-disabled mailboxes, stores no user secret, and needs no tracked-file change. Its trust level equals SOGo's.
3. **Harden it:** apply `auth_request` to API and WebSocket paths, not to static files; pass only `X-User` on, never the `X-Auth` header that carries the SSO password; remove `MCSESSID` from the proxied request; let cowlook accept the user header only from the nginx address with a shared secret; use TLS to Dovecot; prefer a dedicated, address-bound master user created by a Dovecot hook over the shared `sieve.creds`.
4. **Keep (a) as fallback and as the generic IMAP default.** In mailcow mode it serves requests without a mailcow session only if the administrator enables it.
5. **Own host name:** use (c) for identity. It is also mailcow's only built-in "return to the application after login" path.
6. **Generic IMAP mode:** login form, validation against the primary server from the configuration file, credentials encrypted with a key kept outside the database, deleted at logout or expiry unless background sync is wanted.

Sketch of the bridge (illustration only, to be verified):

```nginx
location = /cowlook-auth { internal;
  proxy_pass http://127.0.0.1:65510/sogo-auth;
  proxy_pass_request_body off; proxy_set_header Content-Length "";
  proxy_set_header X-Original-URI $request_uri; proxy_set_header X-Real-IP $remote_addr; }
location ^~ /cowlook/api/ {
  auth_request /cowlook-auth; auth_request_set $cl_user $upstream_http_x_user;
  proxy_set_header X-Cowlook-User $cl_user; proxy_set_header X-Cowlook-Proxy-Secret "<secret>";
  proxy_pass http://cowlook:5000; }
```

## 4. Risks, unknowns, and what needs an empirical spike

Risks: the `sogo-auth.php` contract can change (auth code is moving into new `Mailcow\` classes, `mc:data/web/inc/lib/mailcow/README.md`; the 2026-11 release changed app-password behaviour and needed a same-day hotfix, issue #7595); a leaked master credential opens every mailbox from anywhere; header forgery from other containers; hidden attackers in pass-through mode; shared origin with the admin UI; background sync with a master user continues for mailboxes whose interactive login mailcow would refuse.

Gotcha: the auth subrequest forwards the client's request headers. A header named `X-API-Key` would be read by mailcow's session code as a mailcow API key (`sessions.inc.php:49-97`), so cowlook's own API must not use that name.

Spikes on a disposable mailcow (all statements above are from code reading):

1. Bridge V1 on a non-SOGo path, with `SKIP_SOGO` y and n, for user, admin, domain-admin and dual-login sessions, including logout and the 3-hour idle timeout.
2. Master login for IMAP, ManageSieve and SMTP AUTH from a third container; which login name Postfix applies to the sender check; a hook-created user with `allow_real_nets`.
3. IMAP ID `x-originating-ip` from MailKit with a /32 in `login_trusted_networks`: value in the php-fpm log, `sasl_log` and netfilter.
4. Whether `force_pw_update` really leaves IMAP open, and whether `/oauth/authorize` ignores pending flags.
5. App password against a mailbox with protocol switches off (after hotfix PR #7596).
6. SOGo DAV at `sogo:20000` with the trust header from another container.
7. Behaviour of open IMAP IDLE sessions after password change or deactivation.

Unknown: merge prospects of PR #7656; whether mailcow will ever accept its own OAuth tokens on Dovecot.

## 5. Open questions for the product owner

1. Is a server-held impersonation credential (Dovecot master user, the trust SOGo has today) acceptable in mailcow mode, or must access be limited to per-user secrets?
2. Must mail sync continue while a user is logged out? If yes, generic mode must keep user credentials at rest.
3. Same host name as the mailcow UI (cookie bridge, shared origin) or a separate host name (isolated origin, OAuth2 round trip with a consent click)?
4. "Auth passed through to the configured mail servers": does one login unlock every configured server with the same credentials, or does each extra account have its own? Where are those entered without a UI? Microsoft 365 needs an interactive consent or an admin-configured application.
5. Does SOGo keep running as CalDAV/CardDAV/ActiveSync backend, with cowlook replacing only its web UI?
6. Should cowlook in mailcow mode also show its own login form, accepting that 2FA and OIDC users then need app passwords?

## 6. Source index

Repositories (read-only clones under `/home/vscode/cowlook/research/`):

- mailcow-dockerized@2dbcac6 (2026-12-17): `data/web/sogo-auth.php`; `data/web/inc/functions.auth.inc.php`, `functions.inc.php`, `functions.acl.inc.php`, `functions.app_passwd.inc.php`, `functions.oauth2.inc.php`, `sessions.inc.php`, `prerequisites.inc.php`, `vars.inc.php`, `init_db.inc.php`, `triggers.user.inc.php`, `triggers.global.inc.php`; `data/web/index.php`, `json_api.php`, `mobileconfig.php`, `oauth/*.php`, `api/openapi.yaml`, `inc/lib/mailcow/README.md`; `data/conf/dovecot/dovecot.conf`, `auth/mailcowauth.php`, `auth/passwd-verify.lua`; `data/conf/nginx/templates/*.j2`; `data/conf/postfix/main.cf`, `master.cf`; `data/conf/sogo/sogo.conf`; `data/conf/phpfpm/**`; `data/Dockerfiles/{dovecot,sogo,phpfpm,nginx,netfilter}/**`; `data/hooks/README.md`; `docker-compose.yml`; `generate_config.sh`; `update.sh`; `.gitignore`.
- mailcow-dockerized-docs@9798373 (2026-12-22): `manual-guides/mailcow-UI/` (tfa, api, keycloak, generic-oidc, ldap, idp-sync, netfilter), `manual-guides/Dovecot/u_e-dovecot-static_master`, `manual-guides/Nginx/u_e-nginx_custom`, `manual-guides/u_e-update-hooks`, `models/model-passwd`, `third_party/roundcube`, `third_party/nextcloud`, `troubleshooting/debug-admin_login_sogo`.
- sogo@9e2adee: `Main/SOGo.m`, `SoObjects/SOGo/SOGoProxyAuthenticator.m`.

Web (accessed 2026-12-26):

- Dovecot 2.3.21.1 sources, raw.githubusercontent.com/dovecot/core/2.3.21.1/: `src/auth/auth-request.c`, `auth-request-fields.c`, `auth.c`, `auth-settings.c`, `src/imap-login/imap-login-cmd-id.c`, `src/login-common/client-common.c`; Pigeonhole 0.5.21.1 `src/managesieve-login/client.c` (copies in `/home/vscode/cowlook/tmp/mailcow-auth/dovecot-src/`).
- https://doc.dovecot.org/2.3/settings/core/ (`login_trusted_networks`, `auth_master_user_separator`, `disable_plaintext_auth`)
- https://nginx.org/en/docs/http/ngx_http_auth_request_module.html
- https://www.php.net/manual/en/session.configuration.php
- https://github.com/phpredis/phpredis (README, session handler)
- https://github.com/mailcow/mailcow-dockerized/issues/7595 , /issues/6673 , /pull/7656
- https://github.com/mailcow/mailcow-dockerized-docs/pull/889
- https://gitlab.com/-/snippets/2038244 (description only)
