# 01 - mailcow architecture, how SOGo is wired in, and deploying a third-party web app into mailcow

> cowlook research report | 2026-12-26 | status: draft, not yet cross-verified

Pointer notation: **MC** = mailcow-dockerized@2dbcac6, **DOCS** = mailcow-dockerized-docs@9798373 (paths below `docs/`, English pages), **SOGO** = sogo@9e2adee, **EXP** and **EXP2** = own experiments with the official `nginx:1.30.9-alpine` image and hand-written stand-in files (section 6). UNVERIFIED = not confirmed from source or experiment.

## 1. Executive summary

- mailcow is 18 Compose services on one bridge network (`mailcow-network`, default 172.22.1.0/24). `nginx-mailcow` terminates TLS and routes all HTTP. Its config is rendered from tracked Jinja2 templates at every container start, so only the documented include files can be customised safely.
- Update-safe extension points exist and are sufficient for an add-on: `docker-compose.override.yml`, `data/conf/nginx/*.conf` and `site.*.custom`, `mailcow.conf`, `vars.local.inc.php`, app links, `extra.conf`, ofelia labels, update hooks. An add-on listed in the official docs already ships as one container using exactly these.
- SOGo is not only the webmail. It is mailcow's only CalDAV/CardDAV/ActiveSync server and its calendar and contact store. "SOGo replacement" therefore has two very different scopes: replace the web UI and keep SOGo headless, or remove it (`SKIP_SOGO=y`) and lose DAV and ActiveSync for every phone and desktop client.
- `SKIP_SOGO=y` is labelled "experimental, unsupported, not fully implemented", leaves dead links, and is about to be replaced by Compose profiles (roadmap). The baseline should not depend on it.
- SOGo's single sign-on consists of an nginx `auth_request` to `sogo-auth.php` on a loopback listener, a trusted user header, and a random master password that Dovecot's auth backend accepts only from the fixed address `.248`.
- The post-login redirect to `/SOGo/so/` is hard-coded in three tracked PHP files; no setting changes the target. Exact-match nginx locations in a `site.*.custom` file do take precedence over mailcow's `/SOGo` block, so the entry points can be redirected without patching (verified by experiment).
- Mailboxes with 2FA cannot log in to IMAP with their main password, only with app passwords. A plain credential login form is therefore not at parity with SOGo's SSO. This is the main input for topic 02.
- Recommended mailcow topology: service `cowlook-mailcow` (plus `cowlook-db-mailcow`) in `docker-compose.override.yml` on `mailcow-network` with a static IP, plain HTTP on 8080, published through one nginx include. Default URL: a sub-path on `MAILCOW_HOSTNAME`; optional dedicated host name via `ADDITIONAL_SAN`.
- Three nginx pitfalls, all verified: a second `location ^~ /SOGo` or a literal unresolvable `proxy_pass` host stops nginx from starting, and a plain prefix location loses against mailcow's `.php` regex locations. A dead nginx takes down the UI, DAV, ACME and also mail logins, because Dovecot checks passwords through `nginx:9082`.
- `update.sh` stops all containers, merges upstream with `-X theirs`, pulls and restarts, including override services. Patches to tracked files survive only until upstream touches the same lines. The backup script covers a fixed list of volumes plus the whole MariaDB instance, not add-on volumes.
- A container on `mailcow-network` is inside mailcow's trust boundary: dockerapi is unauthenticated and returns the environment of every container, php-fpm's FastCGI ports are reachable, and SOGo trusts a header. This matters for a component that parses hostile mail.
- mailcow is GPL-3.0. A separate container that talks over sockets is an aggregate and may carry any licence. Files derived from mailcow files, and PHP shims that include mailcow code, are GPL-3.0.

## 2. Findings

### 2.1 Container inventory and variables (question 1)

Source: MC `docker-compose.yml:4-701`. IPs are `${IPV4_NETWORK:-172.22.1}.x`.

| Service | Image | Fixed IP / alias | Published ports | Notes (internal ports) |
|---|---|---|---|---|
| unbound-mailcow | ghcr.io/mailcow/unbound:1.26.3-1 | .254 / unbound | - | resolver of all services (`dns:`) |
| mysql-mailcow | mariadb:10.11 | - / mysql | 127.0.0.1:13306 | 3306, socket in `mysql-socket-vol-1` |
| redis-mailcow | redis:7.4.12-alpine | .249 / redis | 127.0.0.1:7654 | settings, PHP sessions, logs, ban channel |
| clamd-mailcow | ghcr.io/mailcow/clamd:1.4.7-1 | - / clamd | - | optional |
| rspamd-mailcow | ghcr.io/mailcow/rspamd:4.3.2-1 | - / rspamd | - | 11334 UI |
| php-fpm-mailcow | ghcr.io/mailcow/phpfpm:8.5.14-1 | - / phpfpm | - | FastCGI 9001/9002; UI, API, auth backend, schema init |
| sogo-mailcow | ghcr.io/mailcow/sogo:5.12.14-1 | .248 / sogo | - | 20000 |
| dovecot-mailcow | ghcr.io/mailcow/dovecot:2.3.21.1-6 | .250 / dovecot | 143, 993, 110, 995, 4190, 127.0.0.1:19991 | doveadm 12345 |
| postfix-mailcow | ghcr.io/mailcow/postfix:3.10.13-2 | .253 / postfix | 25, 465, 587 | 588 (webmail submission), 590, 591 |
| postfix-tlspol-mailcow | ghcr.io/mailcow/postfix-tlspol:1.14.5 | - | - | |
| memcached-mailcow | memcached:alpine | - / memcached | - | used by SOGo only |
| nginx-mailcow | ghcr.io/mailcow/nginx:1.30.9-1 | - / nginx | HTTP_PORT, HTTPS_PORT | 8081, 9081, 9082 (Dovecot auth backend), 127.0.0.1:65510 |
| acme-mailcow | ghcr.io/mailcow/acme:2.00 | - / acme | - | |
| netfilter-mailcow | ghcr.io/mailcow/netfilter:1.67 | host network, privileged | - | bans, isolation rule |
| watchdog-mailcow | ghcr.io/mailcow/watchdog:2.14 | - / watchdog | - | fixed list of checks |
| dockerapi-mailcow | ghcr.io/mailcow/dockerapi:2.17 | - / dockerapi | - | HTTPS 443, docker.sock, no authentication |
| olefy-mailcow | ghcr.io/mailcow/olefy:1.16 | - / olefy | - | |
| ofelia-mailcow | mcuadros/ofelia:latest | - / ofelia | - | cron from container labels |

Network: bridge `br-mailcow`, IPv4 /24 plus IPv6 ULA /64, `enable_ipv6: ${ENABLE_IPV6:-true}` (`docker-compose.yml:677-687`); twelve named volumes (`:689-701`). Supported architectures are x86_64 and ARM64, minimum 6 GiB RAM plus 1 GiB swap (DOCS `getstarted/prerequisite-system:15-20`).

Main flows: browser to nginx to php-fpm (9002) or SOGo (20000). Dovecot checks every password by HTTPS POST to `nginx:9082` (`mailcowauth.php`; MC `data/conf/dovecot/auth/passwd-verify.lua:19-29`); Postfix authenticates through Dovecot. PHP, watchdog and acme drive containers through dockerapi, whose `GET /containers/json` returns the full inspect data of every container, environment included (MC `data/Dockerfiles/dockerapi/main.py:112-121`). netfilter reads the Redis channel `F2B_CHANNEL` and isolates only ports 3306, 6379, 8983 and 12345 from outside the bridge (MC `data/Dockerfiles/netfilter/modules/Netfilter.py:14-15`).

`mailcow.conf` variables that matter to an add-on (MC `generate_config.sh:168-466`):

| Variable | Relevance |
|---|---|
| `MAILCOW_HOSTNAME` | public FQDN, certificate name, base URL of UI, API and DAV |
| `IPV4_NETWORK`, `IPV6_NETWORK`, `ENABLE_IPV6`, `COMPOSE_PROJECT_NAME` | subnet for a static IP and trust rules; network and volume name prefix (default `mailcowdockerized`) |
| `HTTP_PORT`, `HTTPS_PORT`, `HTTP_BIND`, `HTTPS_BIND`, `HTTP_REDIRECT` | nginx listens on these ports inside the container too; with `HTTP_REDIRECT=y` (default for new installs) `http://nginx` only redirects |
| `ADDITIONAL_SAN`, `ADDITIONAL_SERVER_NAMES`, `ENABLE_SSL_SNI` | certificate and server names |
| `SKIP_SOGO`, `ALLOW_ADMIN_EMAIL_LOGIN` | SOGo behaviour |
| `API_KEY`, `API_KEY_READ_ONLY`, `API_ALLOW_FROM` | service API keys with IP allow list |
| `DOVECOT_MASTER_USER`, `DOVECOT_MASTER_PASS` | optional static Dovecot master user |
| `DBNAME`, `DBUSER`, `DBPASS`, `DBROOT`, `REDISPASS` | only if the add-on uses mailcow's MariaDB or Redis |
| `IMAP_PORT`, `IMAPS_PORT`, `SIEVE_PORT`, `SMTPS_PORT`, `SUBMISSION_PORT` | host bindings only; container ports are fixed |
| `TZ`, `TRUSTED_PROXIES`, `NGINX_MAX_BODY_SIZE`, `SNAT_TO_SOURCE`, `MASTER` | time zone, client IP handling, body size of SOGo routes only, outbound source IP, replica mode |

### 2.2 How SOGo is wired in (question 2)

nginx routes (MC `data/conf/nginx/templates/sites-default.conf.j2`, rendered by `data/Dockerfiles/nginx/bootstrap.py`):

| Route | Handling | Lines |
|---|---|---|
| `location ^~ /SOGo` | `auth_request /sogo-auth-verify`, then proxy to `http://{{ SOGOHOST }}:20000` with `x-webobjects-remote-user`, `Authorization`, `x-webobjects-auth-type`, `x-webobjects-server-*`; body limit `NGINX_MAX_BODY_SIZE`; a 403 goes to `@sogo_mailcow_login` (302 to `/user` for browsers, else 401) | 219-280 |
| `^/SOGo(\.woa)?/(so/)?connect` | 403: SOGo's own login is blocked | 221-223 |
| `^/SOGo/so/.*\.(xml\|js\|html\|xhtml)$` | proxied, content type forced to `text/plain` | 224-246 |
| `/Microsoft-Server-ActiveSync` | 401 Basic challenge without credentials, `auth_request`, proxy to `/SOGo/Microsoft-Server-ActiveSync`, 3600 s timeouts | 189-217 |
| `/sogo-auth-verify` (internal) | proxy to `http://127.0.0.1:65510/sogo-auth` with `X-Original-URI`, no body | 178-187 |
| `/.well-known/caldav`, `/.well-known/carddav` | server-level 301 to `/SOGo/dav/`, not conditional on `SKIP_SOGO` | 88-89 |
| `/principals`, `~* /sogo$` | 301 to `/SOGo/dav`, 301 to `/SOGo` | 174-176, 282-284 |
| `/SOGo.woa/WebServerResources/`, `/.woa/WebServerResources/`, `/SOGo/WebServerResources/` | static files from volume `sogo-web-vol-1`, which SOGo fills by rsync at start | 286-300; `bootstrap-sogo.sh:158-160` |

`SOGOHOST` defaults to `IPV4_NETWORK.248` and can be set in `mailcow.conf` (`bootstrap.py:78`, `docker-compose.yml:445`). Autodiscover, autoconfig and the Apple profile advertise `/SOGo/dav/<email>` and the ActiveSync URL (MC `data/web/autodiscover.php:283-297`, `mobileconfig.php:148-189`, `inc/vars.inc.php:63-73`).

Sign-on flow:

1. The mailcow site also listens on `127.0.0.1:65510`. `map $server_port $sogo_auth_internal` marks requests on that port, and the flag reaches PHP as a FastCGI parameter that clients cannot set (`nginx.conf.j2:45-55, 89`; `sites-default.conf.j2:123`).
2. `sogo-auth.php` handles three cases. Basic credentials for DAV and EAS are verified with `check_login(..., service DAV|EAS)`. A browser request needs a mailcow session whose user is in `$_SESSION['sogo-sso-user-allowed']`. `?login=` implements admin login-as and redirects to `/SOGo/so/` (MC `data/web/sogo-auth.php:26-53, 55-99, 101-137`).
3. On success it returns `X-User` and `X-Auth: Basic base64(user:password)`. For browser sessions the password is the content of `/etc/sogo-sso/sogo-sso.pass` (`sogo-auth.php:123-127`).
4. SOGo runs with `SOGoTrustProxyAuthentication = YES` (`bootstrap-sogo.sh:49-50`). With the user header present SOGo selects an authenticator whose `checkLogin` always returns YES (SOGO `Main/SOGo.m:355-356`, `SoObjects/SOGo/SOGoProxyAuthenticator.m:49-53`). The password is only passed on to IMAP, Sieve and SMTP.
5. Dovecot's entrypoint creates the SSO password at every start. The auth backend accepts it only when the connection to Dovecot came from `.248`, and then also skips protocol-access checks (MC `data/Dockerfiles/dovecot/docker-entrypoint.sh:210-229`; `data/conf/dovecot/auth/mailcowauth.php:70-90`). The same entrypoint allows plaintext auth from `.248` and writes a rotating Dovecot master user to `data/conf/sogo/sieve.creds` (`:180-190`).

Authentication facts that shape the deployment: Dovecot offers only `plain login` (`data/conf/dovecot/dovecot.conf:10`), so no OAuth bearer tokens. For a mailbox with 2FA the right main password is denied on IMAP, SMTP and Sieve: "TFA accounts use app passwords in mail clients" (MC `data/web/inc/functions.auth.inc.php:419-453`; DOCS `manual-guides/mailcow-UI/u_e-mailcow_ui-netfilter:20-25`).

Other wiring:

| Aspect | Detail |
|---|---|
| Backends | IMAP `.250:143` and ManageSieve `.250:4190` with STARTTLS, SMTP `.253:588`, all with `tlsVerifyMode=none`; MariaDB over the socket; memcached (`bootstrap-sogo.sh:41-66`; `data/conf/sogo/sogo.conf:45-46`) |
| Config generation | `sogod.plist` is built at start from the `domain` table, so a new domain needs a SOGo restart, which the UI triggers through dockerapi (`bootstrap-sogo.sh:69-119`; `data/web/inc/functions.mailbox.inc.php:488-489`) |
| ofelia jobs | `sogo_sessions` and `sogo_ealarms` every minute, `sogo_eautoreply` every 5 minutes, `sogo_backup` daily into `sogo-userdata-backup-vol-1` (`docker-compose.yml:244-253`) |
| Watchdog | `check_http -u /SOGo.index/ -p 20000`, threshold 3, restart through dockerapi; only with `SKIP_SOGO=n` and `USE_WATCHDOG=y` (`data/Dockerfiles/watchdog/watchdog.sh:19-23, 425-448, 912-923`) |
| dockerapi tasks | restart, `sogo__rename_user`, `sogo__subscribe`, `sogo__init_user` (`data/Dockerfiles/dockerapi/modules/DockerApi.py:47, 421, 437, 455`) |
| Logs and bans | syslog-ng pushes to Redis list `SOGO_LOG` and publishes to `F2B_CHANNEL`; netfilter rules 6 and 7 are SOGo specific (`data/Dockerfiles/sogo/syslog-ng.conf:26, 35`; `netfilter/modules/Regexes.py:18-19`) |
| DB objects | table `_sogo_static_view` (SOGo's user source, filled by `update_sogo_static_view()` with a random password hash "to deny direct login"); views `grouped_mail_aliases`, `grouped_sender_acl`, `grouped_sender_acl_external`, `grouped_domain_alias_address`; tables `sogo_acl`, `sogo_alarms_folder`, `sogo_cache_folder`, `sogo_folder_info`, `sogo_quick_appointment`, `sogo_quick_contact`, `sogo_sessions_folder`, `sogo_store`, `sogo_admin`, `sogo_user_profile`; no trigger remains (`data/web/inc/init_db.inc.php:40-68, 122-148, 1368-1570, 2152`; `inc/functions.inc.php:983-1060`) |

### 2.3 What `SKIP_SOGO=y` changes (question 3)

| Layer | Effect | Evidence |
|---|---|---|
| Compose | The service stays defined and started. The container prints a message and sleeps 365 days, keeps `.248`; nginx still depends on it; the ofelia `sogo_*` jobs stay defined | `sogo/docker-entrypoint.sh:3-7`; `docker-compose.yml:209-259, 426-430` |
| nginx | No wait for SOGo. The whole block `sites-default.conf.j2:173-301` is not rendered, including `/sogo-auth-verify`. The `.well-known` redirects and the 65510 listener remain | `nginx/docker-entrypoint.sh:11-16` |
| PHP UI | Twig global `skip_sogo` hides the webmail button, SOGo options, EAS and profile reset and the full Apple profile; app entries matching `SOGo` are hidden; login redirects to `/user`; the static view is no longer updated | `inc/header.inc.php:99`; `templates/user/tab-user-auth.twig:15, 72, 90`; `templates/base.twig:116`; `index.php:15`; `inc/functions.inc.php:984` |
| Autodiscover | Type forced to IMAP, CalDAV and CardDAV omitted, no ActiveSync in the JSON variant | `autodiscover.php:66-68, 283`; `autodiscover-json.php:11` |
| Not adapted | autoconfig still announces `<loginPage .../SOGo/>`; `/mobileconfig.php` without `only_email` still emits DAV payloads; "Restart SOGo" and the SOGo log tab remain | `autoconfig.php:95-97`; `mobileconfig.php:148-189`; `templates/base.twig:80` |
| Watchdog | SOGo check not started | `watchdog.sh:912` |
| Quirk | PHP compares with exactly `"y"`; shell and Python accept `y`/`yes` in any case | `index.php:15`; `bootstrap.py:72` |

For users: the webmail disappears and login ends on `/user`. CalDAV, CardDAV and ActiveSync endpoints are gone, so calendar, contact and EAS sync on phones and desktops stops (the data stays in the `sogo_*` tables). The global address list, resource booking, calendar e-mail alarms, expiry handling of SOGo-managed auto-replies and SOGo backups stop. `generate_config.sh:340` calls the switch "experimental, unsupported, not fully implemented". The roadmap lists "Compose profiles instead of SKIP_*" as in development (https://mailcow.email/roadmap/).

### 2.4 Documented patterns for third-party apps (question 4)

| Mechanism | Convention | Update-safe | Evidence |
|---|---|---|---|
| `docker-compose.override.yml` | Service `<app>-mailcow` on `mailcow-network` with an alias, `dns: ${IPV4_NETWORK}.254`, `restart: always`, extra variables in `mailcow.conf`. One bundled example gives an add-on a static IP (`.209`), another neutralises a core service by swapping its image for a no-op | yes, gitignored. `update.sh` validates it with `docker compose config -q`, then stops, pulls and restarts its services | `.gitignore:73`; DOCS `third_party/roundcube:227-280`, `portainer:5-19`, `gitea:13-26`; MC `helper-scripts/docker-compose.override.yml.d/PROMETHEUS_EXPORTER`, `EXTERNAL_MYSQL_SOCKET`; `update.sh:380, 409, 477, 562` |
| `data/conf/nginx/<name>.conf` | http-level include for an own `server {}`, `upstream` or `map`. Use `include /etc/nginx/conf.d/listen_plain.active;` and `listen_ssl.active;` plus the shared certificate | yes. Avoid `site.conf`, `dynmaps.conf`, `meta_exporter.conf`, `mailcow_auth.conf`: these names are not ignored | `nginx.conf.j2:208`; DOCS `manual-guides/Nginx/u_e-nginx_custom:9-50`; `.gitignore:1-3, 28-31, 80` |
| `data/conf/nginx/site.<name>.custom` | Included in every mailcow server block after the built-in locations. Body limit is 64 MB unless the location sets its own | yes | `sites-default.conf.j2:26, 304`; DOCS `u_e-nginx_custom:103-113` |
| Load order | Default server (`MAILCOW_HOSTNAME autodiscover.* autoconfig.* mta-sts.*`), one server per `ADDITIONAL_SERVER_NAMES`, internal servers, then `*.conf`, then generated servers for SNI certificate folders | - | `nginx.conf.j2:88-233` |
| Own host name and TLS | `ADDITIONAL_SAN=webmail.example.org` adds the name to the shared certificate `/etc/ssl/mail/cert.pem` (`data/assets/ssl/`; per-domain folders with `ENABLE_SSL_SNI=y`). `ADDITIONAL_SERVER_NAMES` only makes the mailcow UI answer on more names: "Please do not add ADDITIONAL_SERVER_NAMES when you plan to use a different web root" | yes | DOCS `post_installation/firststeps-ssl:60-103`; `u_e-nginx_custom:3-5`; `u_e-nginx_webmail-site:1-48` |
| `mailcow.conf` | Custom keys are kept; updates only append missing known options | yes | `_modules/scripts/new_options.sh:67-72` |
| `data/web/inc/vars.local.inc.php` | Overrides `vars.inc.php` (apps, mailbox defaults, autodiscover). Restart php-fpm afterwards | yes | `inc/vars.inc.php:6-7`; DOCS `manual-guides/mailcow-UI/u_e-mailcow_ui-config:1-21` |
| App links | Redis key `APP_LINKS`, edited in the admin UI or API; `%u` becomes the user name | yes | `inc/functions.customize.inc.php:122-153, 314-342`; `inc/header.inc.php:63-77` |
| `data/conf/dovecot/extra.conf`, `data/conf/postfix/extra.cf` | Service overrides | yes | `data/conf/dovecot/dovecot.conf:302`; `.gitignore:15, 37` |
| `data/hooks/<service>/` | Executable scripts run at the end of that image's entrypoint. There is no hook directory for nginx | yes | `data/hooks/README.md`; `.gitignore:57-62` |
| Update hooks | `pre_update_hook.sh`, `post_update_hook.sh` in the mailcow root | yes | `update.sh:92-94, 569-571`; DOCS `manual-guides/u_e-update-hooks` |
| ofelia labels | `ofelia.job-exec.*` on any container of the Compose project | yes | `docker-compose.yml:659`; DOCS `roundcube:205-221` |
| Tracked files | Local edits are committed and upstream is merged with `-X theirs`. Non-conflicting edits survive, conflicting hunks silently become upstream. A diff is saved to `update_diffs/` | fragile | `update.sh:393-401, 446-464` |

What the Roundcube guide does and does not do (DOCS `third_party/roundcube`):

- Standalone variant: own containers in the override file, alias `roundcube`, `location /rc/ { proxy_pass http://roundcube:80/; }` in `site.roundcube.custom` (lines 227-297). IMAP `dovecot:143`, ManageSieve `dovecot:4190`, SMTP `postfix:588` with the user's credentials (95-117).
- Plaintext auth inside the network needs `remote <subnet> { disable_plaintext_auth = no }` in `extra.conf` (186-203). Forwarding the client address needs `login_trusted_networks` plus a client plugin, so that failed webmail logins are banned like direct IMAP logins (490-531).
- Password change goes through the mailcow API with a read-write admin API key (397-442). Address books use SOGo CardDAV at `http://sogo:20000/SOGo/dav/` with the user's credentials (444-478). Given the random hash in `_sogo_static_view`, whether that direct login still works is UNVERIFIED.
- The app link is added through `$MAILCOW_APPS` in `vars.local.inc.php` (533-552).
- Admin login-as requires patching four tracked files and adding two PHP files (554-632).
- Not covered: changing the post-login redirect, replacing the webmail buttons, OAuth. OAuth2 is documented only for Nextcloud: mailcow offers `/oauth/authorize`, `/oauth/token`, `/oauth/profile` with scope `profile` (DOCS `third_party/nextcloud:9-50`; MC `data/web/oauth/`).

Two more precedents. The Mailman guide keeps the app in its own Compose project, lets `nginx-mailcow` and `postfix-mailcow` join that network, and resolves the upstream at request time "so nginx still starts when mailman-web is down" (DOCS `third_party/mailman3/third_party-mailman3_mailcow_nginx:214-270`). The DMARC/TLS reports add-on is one MIT-licensed container that only uses the override file, `*.custom`, the custom CSS file and app links (DOCS `third_party/mailcow-report-dashboard:7-45`; https://github.com/ThxGiving/dmarc-tls-reports-for-mailcow).

`update.sh` runs, in order: pre hook, `docker compose config -q`, `docker compose down`, `mailcow.conf` adaptation, commit and merge, `docker compose pull`, `up -d --remove-orphans`, image garbage collection, post hook (`update.sh:92-94, 380-477, 557-571`). Garbage collection offers to delete local images whose repository matches `mailcow/` and that are not listed in `docker-compose.yml` (`_modules/scripts/core.sh:132-178`), so an add-on image should not have `mailcow/` in its repository path. After a certificate renewal acme reloads nginx and restarts Dovecot and Postfix (`data/Dockerfiles/acme/reload-configurations.sh:35-45`).

Backup: `helper-scripts/backup_and_restore.sh` accepts only `vmail|crypt|redis|rspamd|postfix|mysql|all` and copies `mailcow.conf`. The MySQL part is a `mariabackup` of the whole instance (`:14-15, 147-195`). There is no hook for extra volumes. The cold-standby script rsyncs the mailcow directory and every volume whose name contains the project name, without quiescing add-on databases (`helper-scripts/_cold-standby.sh:155, 182`).

### 2.5 Where the UI links to SOGo and how to repoint it (question 5)

| Entry point | Where | Without patching tracked files |
|---|---|---|
| Redirect after login to `/SOGo/so/` if `sogo_access=1`, no dual login, `SKIP_SOGO != y` | `index.php:15-16`; `inc/triggers.user.inc.php:86-91, 163-168`; `inc/triggers.global.inc.php:51-52` | The target is not configurable. (a) Exact-match locations `= /SOGo/so/`, `= /SOGo/so`, `= /SOGo`, `= /SOGo/` in a `site.*.custom` file returning a 302 (EXP: accepted next to `^~ /SOGo`, win for exactly these URIs, deeper SOGo and DAV paths unaffected). (b) Set `sogo_access=0` ("Direct forwarding to SOGo"); for new mailboxes via `$MAILBOX_DEFAULT_ATTRIBUTES['sogo_access']` in `vars.local.inc.php`. Users then land on `/user` |
| "Webmail" button on `/user` | `templates/user/tab-user-auth.twig:15-32` (`/SOGo/so`, or `/sogo-auth.php?login=` in dual login) | Covered by (a); another label or target needs a Twig patch |
| Admin "SOGo" login-as button | `js/site/mailbox.js:997-999`, then `sogo-auth.php:92` redirects to `/SOGo/so/` | Covered by (a); requires `ALLOW_ADMIN_EMAIL_LOGIN=y` |
| Apps menu and login-page buttons | `$MAILCOW_APPS`, default "Webmail" to `/SOGo/so` (`inc/vars.inc.php:133-140`), plus Redis app links; rendered in `templates/base.twig:111-128`, `user_index.twig:83-104` | Fully supported: `vars.local.inc.php` or app links |
| Thunderbird autoconfig webmail hint | `autoconfig.php:95-97` | Covered by (a) |
| `.well-known/caldav`, `.well-known/carddav` | server-level rewrite | Cannot be overridden from an include (EXP) |

The same include mechanism can reuse the session check: a custom location may call `auth_request /sogo-auth-verify` (present while `SKIP_SOGO=n`) and receives the mailbox name in `X-User`. This relies on an undocumented internal contract.

### 2.6 Licence (question 7)

mailcow is GPL-3.0 (MC `LICENSE`; `README.md`, section "License"). "mailcow is a registered word mark of The Infrastructure Company GmbH" (`README.md`). GPLv3 section 5: "Inclusion of a covered work in an aggregate does not cause this License to apply to the other parts of the aggregate" (`LICENSE:235-243`). The FSF FAQ treats "pipes, sockets and command-line arguments" as mechanisms "normally used between two separate programs" and states that containers do not change the analysis (https://www.gnu.org/licenses/gpl-faq.html#MereAggregation, #AggregateContainers).

Consequences (an engineering reading, not legal advice):

- The cowlook container, speaking IMAP, SMTP, ManageSieve and HTTP to mailcow, is a separate work and can have any licence. Self-written integration files (Compose override, nginx include, sample `vars.local.inc.php`) are configuration and can be licensed freely.
- Anything copied or adapted from mailcow files (template fragments, patched PHP, Twig or JS, patch files with context lines) is a derivative and must be GPL-3.0. The same holds for a PHP shim that runs inside mailcow's PHP and includes `prerequisites.inc.php`. Keep such files in a separate GPL-licensed integration package, never inside the application image.
- The existing add-on declares itself "not affiliated with or endorsed by The Infrastructure Company GmbH". Do the same, and have the product name cleared: the code name alludes to two trademarks.

## 3. Implications and recommendations for cowlook

### 3.1 Scope: keep SOGo as a headless backend

Under the working interpretation the calendars come "from the connected mail servers", which in mailcow means SOGo's CalDAV. The baseline should therefore keep `SKIP_SOGO=n`, replace only the web UI, and leave DAV and ActiveSync for native clients untouched. A full replacement would require cowlook to be a CalDAV, CardDAV and possibly ActiveSync server with data migration. That is a separate product decision (section 5).

### 3.2 Topology options

| Option | Description | Pros | Cons |
|---|---|---|---|
| T1 (recommended) | Services in mailcow's `docker-compose.override.yml`, attached to `mailcow-network`, static IP | Official pattern; one file; visible in the mailcow dashboard, which lists every container of the project (MC `data/web/inc/functions.docker.inc.php:60-99`); reaches Dovecot, Postfix 588 and SOGo internally | Inside mailcow's trust boundary, and cowlook's own environment is readable through dockerapi; stopped and restarted by every `update.sh`; a broken override blocks updates |
| T1h | As T1, but cowlook sits on a separate network that nginx, Dovecot, Postfix and SOGo join through override entries | cowlook cannot reach dockerapi, php-fpm, MariaDB or Redis | Four overrides on core services. In a test, a second non-internal network took over the default route of a multi-homed container; an `internal` network or `gw_priority: 1` on the mailcow attachment kept it (EXP2). Without that Postfix would send through the wrong bridge. cowlook then needs a second network for its own outbound traffic |
| T2 | Own Compose project that joins `mailcowdockerized_mailcow-network` as an external network | Independent life cycle; survives `update.sh` running | `docker compose down` leaves the network in place while a foreign container is attached, and `up` reuses it (EXP2). Network changes that need a recreate (IPv6 switch, subnet) are therefore not applied until the add-on is stopped as well. Same trust exposure as T1 |
| T3 | Standalone on any host, uses mailcow's public ports like any client | No coupling; this is also the non-mailcow topology | No internal shortcuts, no SSO, own TLS and proxy |

### 3.3 Recommended mailcow profile

Sketch of the override (names follow mailcow conventions):

```yaml
services:
  cowlook-mailcow:
    image: <registry>/<org>/cowlook:<pinned version>   # no "mailcow/" in the path; amd64 + arm64
    restart: always
    depends_on: [cowlook-db-mailcow]
    dns: [ "${IPV4_NETWORK:-172.22.1}.254" ]
    environment:
      - TZ=${TZ}
      - MAILCOW_HOSTNAME=${MAILCOW_HOSTNAME}
      - IPV4_NETWORK=${IPV4_NETWORK:-172.22.1}
    volumes:
      - /opt/cowlook/config:/etc/cowlook:ro        # server definitions, outside the git tree
      - cowlook-data-vol-1:/data                   # key ring, temporary files
    read_only: true
    tmpfs: [/tmp]
    cap_drop: [ALL]
    security_opt: [no-new-privileges:true]
    healthcheck: { test: ["CMD", "<self probe>"], interval: 30s, timeout: 5s, retries: 3 }
    networks:
      mailcow-network:
        ipv4_address: ${IPV4_NETWORK:-172.22.1}.230   # example
        aliases: [cowlook]
  cowlook-db-mailcow:
    image: postgres:<pinned>
    restart: always
    volumes: [ "cowlook-db-vol-1:/var/lib/postgresql/data" ]
    networks: { mailcow-network: { aliases: [cowlook-db] } }
volumes: { cowlook-data-vol-1: , cowlook-db-vol-1: }
```

nginx include `data/conf/nginx/site.cowlook.custom` (sub-path variant):

```nginx
location ^~ /cowlook/ {                      # ^~ keeps mailcow's .php/.twig regex locations away (EXP)
    resolver 127.0.0.11 valid=30s;
    set $cowlook_upstream cowlook-mailcow:8080;
    proxy_pass http://$cowlook_upstream;     # variable: nginx starts even if cowlook is down (EXP)
    proxy_http_version 1.1;
    proxy_set_header Host $http_host;
    proxy_set_header X-Real-IP $remote_addr;
    proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
    proxy_set_header X-Forwarded-Proto $client_req_scheme;
    proxy_read_timeout 3600;
    client_max_body_size 128m;               # the mailcow site default is 64m
}
```

Design notes:

- Plain HTTP on 8080 inside the network. nginx-mailcow terminates TLS, so cowlook needs no certificate handling. The application must honour a path base and forwarded headers and trust only nginx as proxy.
- The static IP allows `/32` rules instead of the whole subnet used in the Roundcube guide: `login_trusted_networks` in `extra.conf` for client-IP forwarding, and API key allow lists. Without client-IP forwarding, failed logins are attributed to a private address, and "private and loopback addresses are never banned" (`Netfilter.py:127-130`). cowlook's login would then be an unthrottled password oracle.
- Use TLS to Dovecot and Postfix and validate the certificate against `MAILCOW_HOSTNAME` while connecting to the service alias. Then authentication needs no Dovecot change.
- mailcow's watchdog has a fixed list of checks. cowlook needs its own health check and must exit on unrecoverable errors, because Docker restarts on exit, not on "unhealthy".
- Dovecot and Postfix restart at every certificate renewal, and Dovecot waits for the schema migration after an update (DOCS `maintenance/update:18-23`). The sync engine must reconnect with back-off.
- Footprint, to be measured: an estimated 0.3 to 0.6 GiB for server plus PostgreSQL at small scale, on top of mailcow's 6 GiB baseline.

Integration touchpoints and survivability:

| Touchpoint | File or store | Survives `update.sh` |
|---|---|---|
| Containers, network, volumes | `docker-compose.override.yml` | yes; restarted and re-pulled each update, so pin the image version |
| Routing | `data/conf/nginx/site.cowlook.custom` or `cowlook.conf` | yes; breaks only if template variables such as `$client_req_scheme` are renamed |
| Certificate for an own host name | `ADDITIONAL_SAN` in `mailcow.conf` | yes |
| App menu entry | `vars.local.inc.php` or app links | yes |
| Entry redirect from `/SOGo/so/` | exact-match locations in the same include | yes; depends on the redirect target staying `/SOGo/so/` |
| No auto-redirect to SOGo for new mailboxes | `$MAILBOX_DEFAULT_ATTRIBUTES['sogo_access'] = false` | yes |
| Client IP forwarding, plaintext exception | `data/conf/dovecot/extra.conf` | yes; the syntax will change with Dovecot 2.4 (roadmap) |
| Ban rule for cowlook's own login failures | Redis `F2B_REGEX` plus publishing to `F2B_CHANNEL` (needs `REDISPASS`) | yes; admin rules are kept (`Regexes.py:22-23`) |
| Password change, identities | mailcow API key | yes; the key is admin-wide, a user-level API is only "planned" |
| Session SSO | `auth_request /sogo-auth-verify`, `X-User` | undocumented contract; needs `SKIP_SOGO=n` |
| Post-login redirect target, button labels | tracked PHP, Twig, JS | no; avoid |
| Configuration directory | `/opt/cowlook`, or a path listed in `.git/info/exclude` | yes; untracked paths inside the tree can be swept into a local commit by `git add -A` (`update.sh:461`) |

### 3.4 Entry points and sign-on (input for topic 02)

Two models follow from the findings. The choice belongs to topic 02.

- Credential login: cowlook shows its own form and passes the credentials to IMAP. No mailcow-specific trust, works in every topology, but 2FA users need an app password.
- Session sign-on: the exact-match redirect sends users from the mailcow login to cowlook, a location with `auth_request /sogo-auth-verify` supplies the mailbox name, and cowlook reaches the mail store with a Dovecot master user (static through `DOVECOT_MASTER_USER`, or the rotating one in `sieve.creds`). This works on the same host only, and cowlook then holds a credential valid for every mailbox, as SOGo does today.

### 3.5 Sub-path or own host name

| | Sub-path on `MAILCOW_HOSTNAME` | Own host name |
|---|---|---|
| Setup | one include file | DNS record, `ADDITIONAL_SAN`, own `server {}`; extra work behind an external reverse proxy |
| SSO with the mailcow session | possible: cookie `MCSESSID` is sent | not by cookie; OAuth2 or own login |
| Isolation | same origin as the mailcow admin UI and SOGo: shared storage and XSS blast radius, as SOGo has today | separate origin, own headers and CSP |
| Headers | inherits mailcow's server-level `add_header` set, which has no CSP (`sites-default.conf.j2:15-21`) | must set everything itself |

Recommendation: implement a configurable public base URL and support both. Use the sub-path as the baseline for "SOGo replacement", and document the own host name for installations that put isolation first or aggregate several servers.

### 3.6 Standalone topology

Same image in its own Compose project under `/opt/cowlook`: cowlook, PostgreSQL, and a reverse proxy with automatic certificates or the operator's own proxy. The configuration lists IMAP, SMTP, ManageSieve, CalDAV, CardDAV and Graph endpoints by public host name with verified TLS. A mailcow server can be attached this way too (T3).

### 3.7 State and backup

mailcow's backup ignores add-on volumes. Either cowlook treats its database as a rebuildable cache and keeps durable user data in mailcow-backed stores, or it ships its own dump job (for example an ofelia label running `pg_dump` nightly) and documents restore. A database inside mailcow's MariaDB would be covered by `mariabackup` automatically, at the price of a MySQL provider and coupling to mailcow's database life cycle.

## 4. Risks, unknowns, and what needs an empirical spike

- Only the nginx behaviour (EXP), the override sketch syntax and the Docker network behaviour (EXP2) are verified by experiment. Everything else is source reading; resource footprint and ARM64 images of the .NET 11 container are not measured. A real mailcow test instance is needed. Constraints: about 6 GiB RAM, a privileged netfilter container on the host network, and a checkout on a file system with symlinks (`generate_config.sh:8` requires `.env` to be a symlink; on the CIFS share it is a plain file).
- Session sign-on (section 3.4) is UNVERIFIED end to end, including SMTP submission with a master login and admin login-as.
- Internal contracts can change at any monthly release: `sogo-auth.php` headers, the `.248` rule, `sieve.creds`, template variable names. The roadmap announces Dovecot 2.4, Compose profiles instead of `SKIP_*`, an external database and JMAP.
- A mistake in the include stops nginx, and with it the UI, DAV, ACME and new IMAP, SMTP and Sieve logins (Dovecot's password check posts to `nginx:9082`, MC `data/conf/dovecot/auth/passwd-verify.lua:19-41`). A mistake in the override blocks `update.sh`. An installer must run `nginx -t` and `docker compose config -q` before applying changes.
- To be tested through mailcow's nginx: WebSocket or server-sent events (timeouts, buffering, HTTP/2), pass-through of pre-compressed WebAssembly assets (mailcow's `gzip_types` has no wasm type), upload limits.
- Multi-network variants (T1h, T2) were tested only with stand-in containers (EXP2), not with mailcow's netfilter, SNAT and IPv6 rules. Disabling the `sogo-mailcow` service by `scale: 0` or an image swap is UNVERIFIED.
- Trust boundary: a compromised cowlook container on `mailcow-network` can read every container's secrets through dockerapi, restart containers, and reach php-fpm's FastCGI ports.

## 5. Open questions for the product owner

1. Does "SOGo replacement" mean replacing the web UI only (SOGo stays as CalDAV, CardDAV and ActiveSync backend), or removing SOGo completely, which makes cowlook a DAV server for phones?
2. On mailcow, is a cowlook login form acceptable (2FA users must then enter an app password), or must users arrive signed in from the mailcow login as with SOGo? The latter means cowlook holds a master credential.
3. Sub-path on the mail host name or a dedicated host name as the default?
4. Is modifying tracked mailcow files ever acceptable, or are documented extension points the hard limit?
5. May cowlook keep durable user data in its own database with its own backup procedure?
6. Must the old SOGo web UI become unreachable, or is "no longer linked, still reachable by deep link" sufficient?
7. Expected installation size, and are ARM64 hosts a target?

## 6. Source index

Cloned sources (read only; exact files and lines are given inline):

- mailcow-dockerized@2dbcac6 (2026-12-17): root scripts and Compose file, `_modules/scripts/`, `data/conf/`, `data/Dockerfiles/`, `data/web/`, `helper-scripts/`, `data/hooks/`.
- mailcow-dockerized-docs@9798373: `third_party/`, `manual-guides/`, `post_installation/`, `troubleshooting/`, `maintenance/`, `backup_restore/`, `getstarted/`.
- sogo@9e2adee: `Main/SOGo.m`, `SoObjects/SOGo/SOGoProxyAuthenticator.m`.

Web (accessed 2026-12-26):

- https://mailcow.email/roadmap/ (page dated 2026-12-16)
- https://github.com/ThxGiving/dmarc-tls-reports-for-mailcow
- https://docs.docker.com/reference/compose-file/merge/
- https://docs.docker.com/engine/network/
- https://www.gnu.org/licenses/gpl-faq.html#MereAggregation

Experiments (hand-written stand-in files under `/home/vscode/cowlook/tmp/mailcow-arch/`; no mailcow code was executed):

- EXP, nginx 1.30.9 (`nginx-test/`, output `nginx-test-result.txt`): exact-match locations coexist with and win over `location ^~ /SOGo`; a second `location ^~ /SOGo` gives `[emerg] duplicate location "/SOGo"`; a literal unresolvable `proxy_pass` host gives `[emerg] host not found in upstream` at config test, while the variable form starts and answers 502; `/plain/evil.php` under a plain prefix location is captured by the `.php` regex location, under `^~` it is not; the server-level `.well-known/caldav` rewrite wins over a custom exact-match location.
- EXP2, Docker 29.10.2 and Compose 2.40.3 (`net-test/`, `compose-test/`, output `net-test-result.txt`): the override sketch of section 3.3 passes `docker compose config`; `docker compose down` of a base project with a foreign container on its network exits 0, reports "Resource is still in use" and keeps the network, and a later `up -d` reuses it; a container on the base network and on a second non-internal network whose name sorts first got its default route through the second network, while `gw_priority: 1` on the base attachment or an internal second network kept it on the base network.
