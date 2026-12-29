# 17 - Attaching to a mailcow server from outside (side-by-side)

> cowlook research report | 2026-12-26 | status: draft, not yet cross-verified

Evidence basis: **everything about mailcow is read from code only** (mailcow-dockerized@2dbcac6); no live mailcow was used. Statements marked **EXP** were tested with stock nginx 1.30.9 containers on Docker 29.10.2, not with mailcow. Pointers without a prefix are paths in mailcow-dockerized; `inc/` means `data/web/inc/`, `lib/` means `inc/lib/vendor/bshaffer/oauth2-server-php/src/OAuth2/`, `docs:` is mailcow-dockerized-docs.

## 1. Executive summary

| D-10 assumption | Verdict from source |
|---|---|
| 1. mailcow's OAuth2 login tells cowlook which mailbox the browser belongs to | **Holds.** Limits: a confirmation page at every sign-in, no PKCE, forced password/2FA set-up is not enforced on this path, an administrator's "login as" looks like the user. |
| 2. An API key can create a temporary app password for a named mailbox, valid for IMAP, submission, ManageSieve and DAV | **Holds.** The caller chooses the secret and names the mailbox in `username`. No id is returned and mailcow never expires the entry. |
| 3. SOGo's public DAV endpoint accepts it | **Authentication holds.** What SOGo does with the request afterwards is undecidable here (G4). |

- App passwords work for mailboxes with a second factor or an identity provider. They stop at an inactive mailbox or domain and at shared mailboxes.
- The mailbox's own protocol switches do **not** limit app passwords. D-10 says they apply; that is wrong.
- Deletion acts at once on DAV and within five minutes on IMAP, SMTP and ManageSieve. Open connections are not closed.
- On the same host, mailcow sees cowlook as the gateway of its own bridge (default `172.22.1.1`) (EXP). Every other container on that host has the same address, so the API allow-list hardly separates them, and Postfix treats the address as trusted.
- The ban allow-list matters only for a cowlook on another host with a public address. There it is mandatory.
- A loopback-published port cannot be reached by mailcow's nginx (EXP). The same-host recipe needs a port published on a host-internal bridge address.

## 2. Findings

### 2.1 OAuth2 server

| Topic | Fact | Evidence |
|---|---|---|
| Endpoints | `/oauth/authorize`, `/oauth/token`, `/oauth/profile`. No discovery, ID token, introspection, revocation or logout endpoint | `data/web/oauth/`; `data/web/lang/lang.en-gb.json:465` |
| Grants | Authorization code, refresh token, **and resource-owner password** for every client (the client's grant list is never filled, and empty means unrestricted) | `inc/prerequisites.inc.php:140-144`; `lib/Storage/Pdo.php:156-167`; `inc/functions.oauth2.inc.php:53` |
| Authorize parameters | `response_type=code`, `client_id`, `redirect_uri`, `scope=profile`, `state`. `state` is mandatory; `scope` defaults to `profile`, the only scope | `lib/Controller/AuthorizeController.php:204-346`; `inc/prerequisites.inc.php:133` |
| Redirect matching | Exact string comparison. The stored value may hold several addresses separated by spaces | `AuthorizeController.php:402-430` |
| PKCE | **Silently ignored.** Only the OpenID variant of the controller reads `code_challenge`, and mailcow does not enable it. Sending the parameters is harmless and protects nothing | `lib/Server.php:581-587`; `lib/OpenID/Controller/AuthorizeController.php:107-108` |
| Code | 40 characters, valid **30 seconds**, single use, bound to client and redirect address | `lib/ResponseType/AuthorizationCode.php:20,84-100`; `lib/GrantType/AuthorizationCode.php:69-85,173` |
| Token request | POST form; client id and secret as Basic header or in the body; repeat `redirect_uri` | `lib/ClientAssertionType/HttpBasic.php:115-125` |
| Tokens | Opaque, stored in clear in MariaDB. Access 86,400 s, refresh 2,678,400 s, replaced at each use. Removed on use, by "Revoke all client tokens" or with the mailbox | `inc/vars.inc.php:186-187`; `inc/init_db.inc.php:1600-1648`; `inc/functions.mailbox.inc.php:5734-5742` |
| Client registration | UI *System > Configuration > Access > OAuth2 Apps*, one field: redirect address. Or `POST add/oauth2-client {"redirect_uri"}`, then `GET get/oauth2-client/all`. Id (12 hex) and secret (24 hex) are generated | `inc/functions.oauth2.inc.php:15-66`; `data/web/templates/admin.twig:12`; `data/web/api/openapi.yaml:5034-5059` |

**Profile.** `GET /oauth/profile` with the bearer token returns (`data/web/oauth/profile.php:14-26`):

```json
{"success":true,"username":"u@example.org","id":"u@example.org","identifier":"u@example.org",
 "email":"u@example.org","full_name":"U","displayName":"U","created":"...","modified":"...","active":1}
```

- `username`, `id` and `identifier` repeat the session's login name; only `email` is read from the mailbox table (`profile.php:17-20`). An OIDC login keeps the provider's spelling of the address (`inc/functions.inc.php:2922`). **Use `email`, lower-cased.**
- The payload has no `sogo_access`, second-factor or auth-source information. `created` can serve as part of the incarnation marker (D-17).
- A missing or inactive mailbox yields HTTP **200** with `{"success":false}` (`profile.php:9,30-32`). An inactive *domain* is not checked.

**Confirmation page.** It appears on **every** authorisation; nothing remembers consent (`oauth/authorize.php:18-26`). It cannot be skipped from outside: the form carries a per-session token (`inc/sessions.inc.php:180-187`) and the page refuses foreign framing (`data/conf/nginx/templates/sites-default.conf.j2:19`). "Deny" only runs `window.history.back()` (`templates/oauth/authorize.twig:17`), so cowlook receives no `error=access_denied`.

**Session states at `/oauth/authorize`:**

| Browser state | Result | Evidence |
|---|---|---|
| Not signed in | The request is kept in the session, the user signs in at `/?oauth` and is sent back to the authorisation. Coded for password, second factor, passkey and OIDC. This return broke twice in past releases ([#6161](https://github.com/mailcow/mailcow-dockerized/issues/6161), [#6396](https://github.com/mailcow/mailcow-dockerized/issues/6396)) | `authorize.php:4-8`; `data/web/index.php:5-10`; `inc/triggers.user.inc.php:72-77,149-154`; `templates/base.twig:525-529` |
| Second factor open | No role is set yet, so authorisation cannot proceed | `inc/triggers.user.inc.php:140-174` |
| Forced password change | A blocking dialog covers the confirmation page; after the change the page reloads and the flow continues | `inc/triggers.user.inc.php:149-162`; `templates/base.twig:443-480` |
| Forced 2FA set-up | Same dialog. After TOTP or Yubico enrolment mailcow redirects to `/SOGo/so/` or `/user`: **the authorisation is lost** and the user must start again | `inc/triggers.global.inc.php:38-58` |
| Either forced state, dialog removed in the browser | `authorize.php` checks only that a role exists. The server does **not** enforce the pending state here | `authorize.php:4,28-35` |
| Administrator or domain administrator | Page says "Please login as mailbox owner to grant access via OAuth2." A forced POST yields a token whose profile is `success:false`. Administrator names cannot contain `@`, so they cannot collide with a mailbox | `templates/oauth/authorize.twig:8,22-24`; `inc/functions.admin.inc.php:22` |
| Administrator "login as" a mailbox | An ordinary user session; the token names the mailbox and nothing reveals the administrator. It works even with `ALLOW_ADMIN_EMAIL_LOGIN=n`, which only guards the SOGo jump | `inc/triggers.global.inc.php:10-21`; `data/web/sogo-auth.php:62-63` |

**Sign-out.** The mailcow session outlives cowlook's (idle limit three hours, `inc/vars.inc.php:161`), so the next sign-in needs only the confirmation click. `$OAUTH2_FORGET_SESSION_AFTER_LOGIN = true` in `vars.local.inc.php` destroys the mailcow session after each authorisation, for all OAuth clients (`vars.inc.php:189`; `authorize.php:38-41`). Alternatively a browser form POST with `logout=1` to mailcow ends it: that handler runs before the token check (`inc/sessions.inc.php:120-152,196`). The `SameSite=Lax` cookie is sent only if both host names share a registrable domain. Unverified (G2).

### 2.2 App passwords through the API

**Assumption 2 is confirmed.** The API specification says of `username`: "Mailbox the app password belongs to (required for API keys)" (`openapi.yaml:4229-4231`). The code accepts it when the caller may access the mailbox (`inc/functions.app_passwd.inc.php:17-29`), and a key acts as administrator with every user permission (`inc/sessions.inc.php:61-66`; `inc/functions.acl.inc.php:184-195`).

```http
POST /api/v1/add/app-passwd
X-API-Key: <read-write key>
Content-Type: application/json

{"username":"u@example.org","app_name":"cowlook webmail a1b2 7f3e9c",
 "app_passwd":"<secret>","app_passwd2":"<secret>","active":1,
 "protocols":["imap_access","smtp_access","sieve_access","dav_access"]}
```

Response: `[{"type":"success","log":[...],"msg":"app_passwd_added"}]`. The secret is masked in the response and the log.

| Topic | Fact | Evidence |
|---|---|---|
| Id | **Not returned.** Find it with `GET get/app-passwd/all/{mailbox}` by a unique name. That answer contains the password hashes of *all* the user's app passwords | `functions.app_passwd.inc.php:67-86`; `json_api.php:558-582`; `openapi.yaml:8106-8108` |
| Single read | `get/app-passwd/{id}` is broken upstream | `json_api.php:585`; `openapi.yaml:8167-8171` |
| Status | Failures also return HTTP 200; read `type` | `openapi.yaml:24-29` |
| Defaults | `active` defaults to 0; a protocol not listed is off | `functions.app_passwd.inc.php:38-45` |
| Password policy | Applies (length, letters, digits, case, special characters); read it with `get/passwordpolicy` | `functions.app_passwd.inc.php:55-57`; `inc/functions.inc.php:277-322` |
| Name | Up to 255 characters, not unique, HTML-escaped when stored **and** when read: use letters, digits, space, dot, hyphen | `inc/init_db.inc.php:776-792`; `functions.app_passwd.inc.php:35,219` |
| Limits | No maximum per mailbox. **No expiry field**: "temporary" is entirely cowlook's job | `init_db.inc.php:776-792` |
| Edit | `edit/app-passwd` without `username` tries to reassign the row to the pseudo-user `API`. Do not use it; create and delete | `functions.app_passwd.inc.php:31,139-161` |
| Delete | `POST delete/app-passwd [id]`. Not scoped to a mailbox: a wrong id deletes someone else's entry | `functions.app_passwd.inc.php:169-198` |
| Rename, delete mailbox | Rename moves the rows; deletion removes them | `inc/functions.mailbox.inc.php:3283-3286`; `init_db.inc.php:802-808` |

**What the user sees.** The entry appears in the user's *App passwords* tab, where it can be disabled or deleted, and with its name and address in the recent logins (`templates/user/AppPasswds.twig`; `js/site/user.js:100`). Users without the `app_passwds` permission do not see the tab, but the key can still create entries for them.

**Where it works:**

| Path | Check | Result |
|---|---|---|
| IMAP, ManageSieve | Dovecot asks `mailcowauth.php`, which tries app passwords before anything else | Works with the matching switch (`data/conf/dovecot/auth/mailcowauth.php:94-103`; `inc/functions.auth.inc.php:530-550`) |
| Submission 465/587 | Same chain; `reject_authenticated_sender_login_mismatch` comes first in the sender restrictions | Works; sender permissions of the mailbox are enforced (`data/conf/postfix/main.cf:98-107`) |
| `/SOGo/dav` | nginx calls `sogo-auth.php` per request, which runs `check_login(..., 'DAV')` including app passwords and passes user and password on to SOGo | Accepted with `dav_access` (`sites-default.conf.j2:247-255`; `sogo-auth.php:26-47`) |
| Second factor, identity provider | The app-password check looks at neither | Works; mail protocols even while the provider is down, because app passwords are checked first (`functions.auth.inc.php:516-550`; `mailcowauth.php:94-106`) |
| Mailbox inactive or "login disabled" (`active` 0 or 2), domain inactive, shared mailbox | Refused as "denied" | Creation succeeds, login does not (`functions.auth.inc.php:539-545`) |
| Mailbox protocol switches | "the protocols of the mailbox only limit direct user access, app passwords have their own" | **Not applied** (`functions.auth.inc.php:538`) |
| Forced password change or 2FA set-up | Not checked for app passwords or for the API key | cowlook must look at `force_pw_update` itself |

**After deletion.** Dovecot caches a positive result for 300 s, keyed by service, user and password (`data/conf/dovecot/dovecot.conf:68,276-277`); app-password deletion does not flush that cache. SMTP uses the same cache. DAV has no cache, so refusal is immediate. Established sessions continue until closed.

**DAV cost.** Each DAV request verifies the secret against the mailbox's app-password hashes one after another (`functions.auth.inc.php:530-534`). mailcow's default is bcrypt without an explicit cost (`inc/functions.inc.php:153-156`) on PHP 8.5 (`data/Dockerfiles/phpfpm/Dockerfile:1`), whose default cost is 12, roughly 160 to 330 ms by [published figures](https://bcryptgenerator.org/blog/bcrypt-php-tutorial). A user with several older app passwords may pay that several times per request. The API accepts a **pre-hashed** value such as `{SSHA512}...` (`functions.inc.php:135-138`); for a random 256-bit secret a fast hash is safe and removes cowlook's own share. This is undocumented; measure first (G4).

### 2.3 API key mechanics

- Create under *System > Configuration > Access > Administrators > API*: description, access, allowed addresses, skip option, active. Alternatively `API_KEY` and `API_ALLOW_FROM` in `mailcow.conf` (`docs:manual-guides/mailcow-UI/u_e-mailcow_ui-api.en.md`).
- Read-only keys may use `get` only; every other action answers 403 (`json_api.php:130-137`). There is no narrower key. A read-write key can create administrators and further keys.
- A wrong key and a wrong address both give HTTP 401 and count as a failed login. The address case names what mailcow saw: `api access denied for ip ...` (`inc/sessions.inc.php:74-96`). This is a useful set-up diagnostic.
- No rate limit was found. Calls are logged in `API_LOG` with address and masked secrets (`json_api.php:10-49`), not in the UI log. The log does not name the key.
- Every call without a cookie leaves an administrator session behind for up to three hours. Reusing one cookie avoids that, but parallel calls could then mix their messages. Recommendation: no cookie jar, few calls.

**Which address does mailcow see?** It takes the TCP peer; if the peer is in a private range or `TRUSTED_PROXIES`, it believes `X-Forwarded-For` (`sites-default.conf.j2:51-63,120`).

| cowlook's position | Address seen | Basis |
|---|---|---|
| Container in another Docker network, same host, mailcow publishes 443 itself | Gateway of **mailcow's** bridge: `<IPV4_NETWORK>.1`, default `172.22.1.1`. Identical for every local container and process | EXP (`userland-proxy` on, the default); also [reported in 2023](https://github.com/docker/docs/issues/17312). With the proxy off, that report says the connection hangs |
| Same host, operator's own reverse proxy in front of mailcow | cowlook's container address, if the proxy sets `X-Forwarded-For` as documented | Inferred from EXP |
| Another host | That host's public address; list IPv4 and IPv6 | Inferred |

Consequence: on the same host the allow-list is weak. Any local container that knows the key passes, and a forged `X-Forwarded-For` from a private peer is believed (EXP). The key's secrecy is the real protection. cowlook must never send `X-Forwarded-For` to mailcow.

**Minimal route list:**

| Route | Used for | Returns |
|---|---|---|
| `GET get/mailbox/{address}` | Sign-in gate, sender grants | `active` (0, 1, 2), `name`, `authsource`, quota, `created`, `attributes` with `sogo_access`, `force_pw_update`, `force_tfa`, `*_access`, `shared`; `sender_acl` (internal, non-group entries only) (`functions.mailbox.inc.php:4828-5001`) |
| `GET get/app-passwd/all/{address}` | Find id, clean up | Rows with id, name, flags, hash |
| `POST add/app-passwd`, `POST delete/app-passwd` | Life cycle | Message list |
| `GET get/passwordpolicy` | Secret generation | `length`, `chars`, `lowerupper`, `numbers`, `special_chars` |
| `GET get/alias/all/{domains}`, `get/alias-domain/all`, `get/mailbox-group/member/{address}` | List sender grants | `goto`, `sender_allowed`, `is_catch_all`; group `send_as`. The domain filter avoids loading every alias; aliases in other domains are then missed (`json_api.php:1397-1425`; R03) |
| `GET get/domain/{domain}` | Domain active? | Domain settings |

External sender addresses appear in no route (R03 §2.5), so D-21's probe stays the authority. The API cannot tell whether a mailbox has a second factor.

### 2.4 Ban allow-list

- **UI:** *System > Configuration > Options > Fail2ban parameters*, field "Allowlisted networks/hosts": addresses, networks or host names, active within a minute (`docs:.../u_e-mailcow_ui-netfilter.en.md`; `data/Dockerfiles/netfilter/modules/Netfilter.py:150-182`).
- **API:** `POST edit/fail2ban {"items":["203.0.113.10"],"attr":{"action":"whitelist"}}`. Without `items` the same call overwrites settings (`openapi.yaml:6649-6664`), so the operator should use the UI and cowlook should never call this.
- Defaults: 10 failures in 600 s, ban 1,800 s, doubling (`modules/Options.py:9-18`). A ban drops *all* traffic, HTTPS included.
- **Private addresses are never banned** (`Netfilter.py:127-130`). A same-host cowlook needs no entry; a remote one does.

| Event from cowlook | Counted? |
|---|---|
| Login with a **deleted** app password | Yes, per attempt: rule 3 for mail protocols, rule 1 for DAV (`mailcowauth.php:131-139`; `functions.auth.inc.php:62-73`; `modules/Regexes.py:12-15`) |
| Login with a **disabled** app password, inactive or shared mailbox | No, logged as "denied" |
| Wrong API key or address | Yes, per call |

So ten accounts whose app passwords vanish within ten minutes are enough to ban a remote cowlook. Independently, Dovecot delays logins from an address with failures by 2 to 15 seconds ([auth penalty](https://doc.dovecot.org/2.3/configuration_manual/authentication/auth_penalty/)). mailcow does not change this default, and all accounts share cowlook's address.

### 2.5 Ports, limits, special treatment

| Item | Value | Evidence |
|---|---|---|
| Published ports | 443, 993, 143, 465, 587, 4190 on all addresses by default | `docker-compose.yml:311-317,380-383,463-465` |
| Certificate name | `MAILCOW_HOSTNAME`; use that name for every protocol. ManageSieve and 143 require STARTTLS | `dovecot.conf:15` |
| IMAP | 500 connections per user and address; about 1,024 sessions server-wide (R04) | `dovecot.conf:267` |
| SMTP | Postfix default 50 parallel connections per client address. `mynetworks_style = subnet` exempts a same-host cowlook; a remote one is limited | `main.cf:19`; R04 §2.2 |
| Body size | `/SOGo` (DAV) 128 MB by default (`NGINX_MAX_BODY_SIZE`); UI and API 64 MB | `sites-default.conf.j2:26,271`; `generate_config.sh:218-220` |
| PHP workers | 50 for UI, API and DAV checks; 15 for mail logins | `data/conf/phpfpm/php-fpm.d/pools.conf` |
| nginx | No rate limits; 1,024 connections per worker, shared with the internal listener that verifies all mail logins | `nginx.conf.j2:8-10,185-206` |

**Trusted address in Postfix.** Seen as `172.22.1.1`, cowlook falls into `mynetworks`, and submission accepts such clients **without authentication** (`main.cf:11,19`; `master.cf:14,31`). This applies to every container on a mailcow host today. An authenticated session is still checked against the sender permissions first. cowlook must therefore treat a missing or failed AUTH as fatal and never continue with `MAIL FROM`. The sender probe of D-21 must run authenticated, otherwise it always answers "allowed".

### 2.6 Own host name on the mailcow host

**Reaching cowlook from mailcow's nginx container:**

| Option | Works? | Trade-off |
|---|---|---|
| Port on `127.0.0.1` | **No** from a container (EXP: refused); fine for a proxy running on the host | |
| Port on mailcow's bridge gateway | Yes (EXP) | The address disappears with mailcow's network (`docker compose down`, every update); restarting cowlook then fails (EXP) |
| **Port on the default bridge's gateway** (often `172.17.0.1`) | Yes (EXP) | **Recommended.** Independent of mailcow's life cycle (EXP: survives removal of mailcow's network), no change to mailcow's Compose files. Plain HTTP visible to all local containers; a host firewall may block it; cowlook sees its own gateway as peer, so it cannot tell nginx from other containers |
| Shared network joined by `nginx-mailcow` | Yes (EXP) | Needs mailcow's override file; mailcow would depend on a foreign network at start; cowlook could reach *all* nginx listeners (EXP), including port 9082, which accepts unauthenticated password checks (R02 §2.6) |
| cowlook joins mailcow's network | Yes | Rejected by D-04 |

**Example, written from scratch** (`data/conf/nginx/cowlook.conf`; the directory ignores `*.conf` in git, `.gitignore:30`). With the gateway address of the test machine this exact file passed `nginx -t` beside a cut-down copy of mailcow's server blocks, answered 502 without an upstream, served it once started, and left the mailcow name untouched (EXP). The port-80 branch and the certificate challenge were not exercised.

```nginx
server {
    include /etc/nginx/conf.d/listen_plain.active;
    include /etc/nginx/conf.d/listen_ssl.active;
    server_name webmail.example.org;
    ssl_certificate     /etc/ssl/mail/cert.pem;
    ssl_certificate_key /etc/ssl/mail/key.pem;
    ssl_protocols       TLSv1.2 TLSv1.3;
    server_tokens       off;

    location ^~ /.well-known/acme-challenge/ { root /web; default_type text/plain; }

    location / {
        if ($scheme = http) { return 301 https://$host$request_uri; }
        proxy_pass http://172.17.0.1:8480;               # literal address: no DNS at start
        proxy_http_version 1.1;
        proxy_set_header Host              $host;
        proxy_set_header X-Forwarded-For   $remote_addr;  # replace, never append
        proxy_set_header X-Forwarded-Proto https;
        proxy_set_header Connection        "";
        proxy_buffering      off;                         # event stream
        proxy_read_timeout   3600s;
        client_max_body_size 128m;
    }
}
```

**Certificate.** Add `ADDITIONAL_SAN=webmail.example.org` in `mailcow.conf` or in the ACME settings of the UI, then `docker compose up -d`. The name joins the server certificate, with `ENABLE_SSL_SNI` too (`data/Dockerfiles/acme/acme.sh:356-395`). It is skipped if DNS or the HTTP check fails, or with `ONLY_MAILCOW_HOSTNAME=y`. Do **not** add it to `ADDITIONAL_SERVER_NAMES`; that would serve the mailcow UI there (`docs:manual-guides/Nginx/u_e-nginx_custom.en.md`).

**Consequences.** cowlook is unreachable while mailcow's nginx restarts (updates). Each open event stream holds nginx connections that mail logins also need.

**Alternative: external reverse proxy.** The operator binds mailcow to loopback ports as documented (`docs:post_installation/reverse-proxy/r_p.en.md`) and publishes cowlook on `127.0.0.1:8480`. Nothing is placed in mailcow's directory and both products restart independently. This is the better choice where a proxy already exists. The API allow-list then needs cowlook's own Docker subnet, which must be fixed.

## 3. Implications and recommendations for cowlook

### 3.1 Operator checklist

1. DNS name for cowlook; certificate and proxy by one recipe of 2.6.
2. *OAuth2 Apps*: add the exact callback address; copy id and secret into secret files.
3. *API*: add a read-write key "cowlook"; allowed addresses per the table in 2.3. Never use the skip option.
4. Same host: map the mailcow host name to `host-gateway` in cowlook's Compose file, so traffic stays local and the certificate still matches.
5. Remote host with a public address: add it to the ban allow-list **before** first use.
6. Run cowlook's connection check: TLS name on 443, 993, 465, 4190; `get/passwordpolicy`; on 401 show the address mailcow reported.
7. Optional: app link, and the `/SOGo/so/` redirect of D-06. The redirect also repairs the lost flow after 2FA enrolment, because the user lands in cowlook, which restarts the sign-in.

### 3.2 Sign-in sequence

1. Redirect to `/oauth/authorize` with a random, browser-bound, single-use `state`.
2. On callback check `state`, exchange the code at once (30 s), read the profile, discard both tokens. No refresh token is needed.
3. Require `success` and take `email`. Otherwise show "sign in with a mailbox account".
4. `get/mailbox`: require `active` = 1, not `shared`, `sogo_access` = 1 (D-06). If `force_pw_update` = 1, send the user to mailcow. `force_tfa` cannot be judged, because it stays set after enrolment.
5. Compare `created` with the stored incarnation (D-17).
6. Obtain the app password (3.3), verify it with one IMAP login, start the session, write the audit entry.

### 3.3 App-password life cycle

- **Name:** `cowlook webmail <instance> <nonce>`. The instance label comes from configuration, so it survives loss of the database.
- **Create** under a per-account lock: store an intent with the nonce; generate 32 random bytes plus characters that satisfy the policy; add; list; match the exact name; store id and encrypted secret. Discard the other rows unlogged.
- **Reuse** while any session or linger exists. **Rotate** by creating, switching connections, then deleting the old one.
- **End:** close all connections first, then delete, then forget the secret. Up to five minutes of cached validity remain; harmless once the secret is destroyed.
- **Crash leftovers:** at start and periodically, list the mailboxes of open intents and ended accounts and delete entries with the own instance label that are not recorded. After a database loss, clean each mailbox at its next sign-in; offer an administrator command that walks all mailboxes, because no route lists app passwords across mailboxes.
- **Safety:** delete only ids just listed for that mailbox *and* carrying the own label, one per call.

### 3.4 Failure modes

| Situation | cowlook does | User sees |
|---|---|---|
| Authentication refused on a live account | No retry. List through the API: entry missing and session valid: create once. Entry disabled: respect it, end the account | Brief "reconnecting", or "Access was switched off in mailcow" |
| Many accounts refused at once | Circuit breaker for the whole back end; serial re-creation | "Mail server connection interrupted" |
| API answers 401 | Stop all API calls after the first; alert the operator | Existing sessions continue; new sign-ins: "temporarily unavailable" |
| Mailbox disabled or `sogo_access` withdrawn | Periodic `get/mailbox` ends the sessions | "Your access has ended" |
| User clicks Deny | Nothing arrives | Browser goes back; the start page offers sign-in again |
| Code expired or `state` unknown | Restart once, then stop | "Sign-in took too long, try again" |
| mailcow updating | Back off; keep the app password | Offline banner, cached mail readable |

### 3.5 Changes needed in the decision log

- **D-10:** assumptions 1 and 2 confirmed from source. Replace "so per-protocol switches apply": only the app password's own switches do. Add the `force_pw_update` check and the missing expiry. The confirmation page is certain, not "unless G2 finds otherwise".
- **D-04:** "never published directly" cannot hold for the same-host recipe; say "published only on a host-internal address". State which address mailcow sees.
- **D-05:** the same-host nginx recipe does place one file in mailcow's directory; the external-proxy recipe does not.
- **D-13:** the ban allow-list is needed only for remote public addresses. Add the no-retry rule and the circuit breaker.
- **D-21:** the probe must be authenticated, because a same-host cowlook is in Postfix's trusted networks.
- **D-25:** authentication confirmed; note the hashing cost per request.
- **D-57:** the allow-list does not isolate the key on a shared host.
- **D-06, D-07:** unchanged.

## 4. Risks, unknowns, and what needs an empirical spike

| Spike | Pass criteria |
|---|---|
| **G1** recipes | cowlook answers under its own name through both recipes; mailcow's nginx starts with cowlook stopped; `update.sh` leaves both working; the 401 message shows the predicted address for same-host and remote; works with the host firewall recommended by the docs |
| **G2** sign-in | Return to the authorisation succeeds for password, TOTP, passkey, OIDC and LDAP; `email` is canonical; admin session is refused cleanly; forced password change resumes; TOTP enrolment recovers through the redirect; logout form ends the mailcow session |
| **G3** app password | Created by key for a named mailbox, found by name, valid on 993, 465, 4190 and DAV; foreign sender rejected; works with 2FA and OIDC mailboxes; POP3 and ActiveSync refused; after deletion DAV fails at once and IMAP within 300 s; repeated for `active=2` |
| **G4** DAV | Calendar and contact round trip with the app password; time per request with 1 and 5 app passwords, bcrypt against pre-hashed |
| **G3** (failure load) | 20 deleted app passwords at once from a remote public address: ban without allow-list, none with it; login delay for unaffected accounts under 2 s |

Risks:

- The API key is administrator-wide and lives in the process that parses hostile mail. A separate small broker service holding the key and offering only the five calls of 3.3 would contain a compromise.
- The OAuth return path has regressed twice; pin a smoke test to each mailcow release.
- The OAuth client secret also permits the password grant, so a leaked secret allows password guessing (counted by the ban logic).
- Docker behaviour was tested on one version with IPv4 only. `userland-proxy` off, rootless Docker, IPv6 and PROXY protocol are untested.

## 5. Open questions for the product owner

1. Is one confirmation click at each sign-in acceptable, softened by a long cowlook session? Removing it needs a change in mailcow itself.
2. Should "sign out" of cowlook also end the mailcow session?
3. Administrators using "login as" can enter the webmail as that user, even where the SOGo equivalent is disabled. Accept, or forbid? cowlook cannot detect it.
4. Should cowlook refuse mailboxes whose IMAP access is switched off, or is `sogo_access` the only gate, as with SOGo today?
5. Is the broker service for the API key wanted in R1?

## 6. Source index

- mailcow-dockerized@2dbcac6: `data/web/oauth/*`; `data/web/index.php`; `data/web/json_api.php`; `data/web/sogo-auth.php`; `data/web/api/openapi.yaml`; `data/web/inc/` (`prerequisites`, `sessions`, `vars`, `functions`, `functions.auth`, `functions.app_passwd`, `functions.oauth2`, `functions.acl`, `functions.fail2ban`, `functions.mailbox`, `triggers.*`, `init_db`, `lib/mailcow/ApiKey`, bshaffer/oauth2-server-php v1.14.2); `data/web/templates/`; `data/conf/nginx/templates/*`; `data/conf/dovecot/*`; `data/conf/postfix/{main,master}.cf`; `data/conf/phpfpm/*`; `data/Dockerfiles/{netfilter,acme,nginx,phpfpm}`; `docker-compose.yml`; `generate_config.sh`.
- mailcow-dockerized-docs: API, netfilter, custom nginx, reverse proxy, SSL and Nextcloud guides.
- Web: mailcow issues [#6161](https://github.com/mailcow/mailcow-dockerized/issues/6161), [#6396](https://github.com/mailcow/mailcow-dockerized/issues/6396); [Docker docs issue #17312](https://github.com/docker/docs/issues/17312); [Dovecot auth penalty](https://doc.dovecot.org/2.3/configuration_manual/authentication/auth_penalty/); [PHP bcrypt cost change](https://php.watch/versions/8.4/password_hash-bcrypt-cost-increase).
- Experiments: `/home/vscode/cowlook/tmp/side-by-side/exp/` (nginx files only; containers removed).
- Earlier reports: 01 (§2.4, §3.2), 02 (§2.1, §2.5, §2.6), 03 (§2.5), 04 (§2.2, §2.7).
