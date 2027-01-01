# 02 - mailcow integration

> cowlook | architecture | 2026-12-27 | status: draft v2, after the independent review

This document describes how cowlook is attached to a mailcow server, how users get into it, how it lives beside SOGo, and how it is updated and removed. cowlook is attached **side-by-side** (D-04, D-57): it runs in its own Compose project and is pointed at the mailcow server. The in-stack variant is built only on demand and not before R2 (D-118); everything about it is in Appendix A.

R1 arrives as R1.0 (mail), R1.1 (rules) and R1.2 (calendar). Sections 3, 4 and 8 to 10 belong to R1.0.

Not repeated here: sign-in, broker and app passwords (`03-authentication-and-sessions.md`), configuration keys and operations (`12-configuration-and-operations.md`), the DAV dialect and invitations (`09-calendar-and-contacts.md`), rules (`08-rules-and-mailbox-settings.md`), the threat model (`10-security.md`).

How far statements are proven. Nothing here has run against a live mailcow; behaviour of mailcow is read from its source at commit 2dbcac6 of 2026-12-17 (R01, R02, R17). **[T]** marks a snippet or claim that was executed with stand-in containers: stock nginx 1.30.9 playing mailcow's nginx, cowlook and the broker, PostgreSQL 18.7, Docker 29.10.2, IPv4 only. **Gn** names the spike that settles the rest. Examples use `mail.example.org` for mailcow and `webmail.example.org` for cowlook; paths with `<mailcow>` start in mailcow's installation directory.

## 1. Requirements covered

| Requirement | Where |
|---|---|
| REQ-DEP-01 replaces SOGo in a mailcow system, works without any other server | 3, 4, 5 |
| REQ-IMP-11 parity statement against SOGo | 6 |
| REQ-IMP-12 survives mailcow updates, can be rolled back to SOGo | 3.7, 8, 9 |
| REQ-IMP-13 operations basics, the mailcow part | 3.6, 9, 10 |
| REQ-AUTH-01, REQ-AUTH-03 mailcow decides who signs in; set-up without a cowlook administration page | 3.3, 3.8 |
| REQ-CAL-02 calendars from the mail server | 5 |

## 2. What cowlook relies on in mailcow

"Documented" means described in mailcow's documentation or API specification. "Internal" means read from source; it can change with any release.

| Interface | Status | What breaks if it changes |
|---|---|---|
| OAuth2 pages `/oauth/authorize`, `/oauth/token`, `/oauth/profile` | documented | Nobody can sign in; existing sessions continue. |
| Administration API: mailbox and domain details, password policy, app passwords (add, list, delete) | documented | No new app passwords, hence no new sign-ins. |
| Administration API: aliases, alias domains, group membership | documented | Sender grants are no longer listed; the probe still decides (D-21). |
| App passwords accepted on IMAP, submission, ManageSieve and DAV by their own switches | documented | The affected protocol stops for every user. |
| Published ports 443, 993, 465, 4190; certificate for the mailcow host name | documented | Connections fail; ports are configurable. |
| SOGo's DAV endpoint `/SOGo/dav/` | documented for clients | Calendar and contacts unavailable. |
| Include points for nginx: `data/conf/nginx/*.conf` and `site.*.custom` | documented | cowlook's host name (recipe b), the redirect (4.2) or the closing of SOGo (4.7) stops working. |
| Files `listen_plain.active`, `listen_ssl.active` | documented | nginx refuses to start with the include (3.5). |
| Redirect to `/SOGo/so/` after signing in at mailcow (used by 4.2) | internal | Users land in SOGo or on mailcow's user page. |
| Folder names, junk learning on move, delivery headers, order of the Sieve scripts, sender check at submission | internal | See 04, 07 and 08. |
| Time stamp of the last password change in the mailbox attributes | internal | A changed password no longer ends sessions (03, 4.5). |
| Sign-out form of mailcow's interface | internal | Signing out of cowlook leaves the mailcow session open (4.5). |

## 3. Side-by-side installation

The normal way is the set-up script (3.8): it asks a few questions, writes every file of this section and repeats the connection check until it passes. Sections 3.2 to 3.6 say what it does and are the instructions for doing it by hand. Target: a mailcow administrator who has never seen cowlook finishes within 60 minutes (WP-119).

### 3.1 Topology

```mermaid
flowchart LR
  B[Browser]
  subgraph H[Docker host]
    P[Reverse proxy with TLS:<br/>recipe a the operator's own,<br/>recipe b mailcow's nginx]
    subgraph C[Compose project cowlook]
      S[cowlook :8080]
      R[cowlook-broker<br/>API key, client secret]
      D[(cowlook-db)]
      K[cowlook-backup]
    end
  end
  subgraph M[mailcow, same host or another one]
    N[nginx 443: OAuth2 pages, API, /SOGo/dav]
    V[Dovecot 993, 4190]
    X[Postfix 465]
    G[SOGo]
  end
  B -- "webmail.example.org" --> P -- "HTTP, host-internal port 8480" --> S
  B -- "mail.example.org: sign-in" --> N
  S -- "one-time code, grant ids" --> R
  R -- "HTTPS: code, API" --> N
  S -- "HTTPS: DAV only" --> N --> G
  S -- TLS --> V
  S -- TLS --> X
  S --- D
  K --- D
```

By default cowlook is on none of mailcow's networks. It uses the ports mailcow publishes to everybody, always with TLS and a check of the certificate against the mailcow host name (D-64). Only the broker talks to mailcow's OAuth2 and administration API (D-102, D-119).

**Today** two things can be different, each by itself:

- **Every service has its own host and port** (12, 4.5 to 4.8). `WebUrl` stays what browsers see; `Web:Host` and `Web:Port` say where cowlook goes instead. The request still carries the name and `Host` of `WebUrl`, so mailcow answers as it does to a browser. The certificate has to be for mailcow's name or for `ServerName`.
- **cowlook joins a Docker network that is there already** (`MAILCOW_NETWORK`) and reaches mailcow's containers by their names. Server and broker join it; database and backup do not. The names are `nginx-mailcow`, `dovecot-mailcow` and `postfix-mailcow`, because they stay when a container is made anew.

**Which network?** Whoever is in mailcow's own one is inside its trust boundary: `dockerapi` answers there without a password and holds Docker's socket. The server parses hostile mail, so it does not belong there. The operator's guide shows a small network with only these three containers, made with `docker-compose.override.yml`. From it `dockerapi` and Redis were neither known by name nor reachable by address, while both were from mailcow's own network [T]. It has to be made with `--internal`: Docker gives a container its way out through the network whose name comes first in the alphabet, so with an ordinary `cowlook-mail` Postfix and Dovecot sent everything through it [T], past mailcow's rule for `SNAT_TO_SOURCE`, which knows only `IPV4_NETWORK` (read from source). An internal network is never the way out [T].

**Why not the ports of the host?** Older versions of Docker hand a connection from a container to a port of its own host to the host itself, where a firewall such as ufw drops it: nobody answers, on every port [T, with the rule of the older versions put in by hand]. The set-up says so when somebody chooses a network with `dockerapi` in it, and does not forbid it.

### 3.2 The Compose project

The files live in `/opt/cowlook`, outside mailcow's directory. Three files make the project start: `compose.yaml`, `.env` and `init/10-cowlook.sql`. They were started as printed, with directories and secrets created as below and a stand-in for the cowlook image; all four services became healthy [T].

**The files are `deploy/compose` in the repository**, and a release brings them as `cowlook-<version>.tar.gz` (12, 7.1): `compose.yaml`, `env.example`, `cowlook.json.example`, `init/10-cowlook.sql`, `setup.sh`, and `bin/` with the two backup scripts. They are not repeated here. Services:

| Service | Image | Purpose | Networks |
|---|---|---|---|
| `cowlook` | cowlook | the server; has no secret of mailcow | `front`, `broker`, `db` |
| `cowlook-broker` | cowlook, verb `broker` | holds mailcow's API key and client secret (D-102) | `broker`, `broker-out` |
| `cowlook-db` | `postgres:18` | database | `db` |
| `cowlook-backup` | `postgres:18` | a backup every day, 14 sets (12, 7.7); healthy while the newest is younger than 36 hours | `db` |
| `cowlook-restore` | `postgres:18` | only when it is called (12, 7.7) | `db` |

`.env` holds addresses only, never a secret: `COWLOOK_IMAGE` with the tag of the minor version, `COWLOOK_BIND`, `MAILCOW_HOST`, `MAILCOW_ADDRESS` (`host-gateway`, or the address of another host), `MAILCOW_NETWORK` and `PROXY_NETWORK` (networks to join, normally empty), the two subnets and `COWLOOK_BACKUP_KEEP`. Compose cannot join a network only sometimes, so the set-up makes `compose.override.yaml` out of the two names, anew at every run, and takes it away without them. A file of the operator with that name stays; then it is `compose.networks.yaml`, and a note says what to do.

`setup.sh` does the paragraph below and asks for what is needed (3.8). Whoever prefers to write `.env` and `config/cowlook.json` by hand fills in both before calling it.

**Directories and generated secrets.** No container runs as root, so ownership matters. Run as root:

```sh
cd /opt/cowlook
install -d -o 1654 -g 1654 -m 0700 keys data broker
install -d -o 1654 -g 1654 -m 0750 backup
install -d -o root -g 1654 -m 0750 config secrets secrets/server secrets/broker
install -d -m 0755 bin init                                   # files of deploy/compose, readable for all
( umask 077; openssl rand -hex 32 > secrets/server/db.password
             openssl rand -hex 32 > secrets/server/broker.token )
chown 999:1654 secrets/server/db.password; chmod 0440 secrets/server/db.password
install -o root -g 1654 -m 0640 secrets/server/broker.token secrets/broker/broker.token
chown root:1654 secrets/server/broker.token; chmod 0640 secrets/server/broker.token
```

**Secrets that come from mailcow** (3.3). The command waits for the pasted value; end with Enter and Ctrl-D. The value appears in no command line and no shell history:

```sh
install -o root -g 1654 -m 0640 /dev/stdin secrets/broker/mailcow-oauth.secret
install -o root -g 1654 -m 0640 /dev/stdin secrets/broker/mailcow-api.key
```

| Secret file | Comes from | Readable by |
|---|---|---|
| `secrets/server/db.password` | generated | database (999), server and backup (1654) |
| `secrets/server/broker.token`, `secrets/broker/broker.token` | generated, same content | server; broker |
| `secrets/broker/mailcow-oauth.secret` | client secret of the OAuth2 application | broker only |
| `secrets/broker/mailcow-api.key` | administration API key | broker only |
| `secrets/server/keyring.pfx`, `keyring.password` | optional: certificate that encrypts the key ring; commands in 12, 7.9 | server |

What was checked with the stand-ins [T]:

- The role `cowlook` is no superuser, owns its database, can create the extension `btree_gin` and dump its schemas. It is the only database role cowlook uses (D-115). The superuser `postgres` cannot sign in over the network, because the init script removes its password; `docker compose exec cowlook-db psql -U postgres` still works for the operator.
- The server reaches the broker by name; the database and other containers of the host do not. Programs running directly on the host can reach it, which is one reason for the shared `broker.token`. The server's container contains no secret of mailcow.
- A password file `root:1654`, mode 0640, is unreadable for a database started as 999; `999:1654`, mode 0440, works for both.
- A new named volume belongs to root. Therefore everything cowlook writes is a host directory with the right owner; only the database uses a named volume, whose owner PostgreSQL's image sets itself.
- Free space of `/` inside the container is the free space of Docker's data directory. The guard of D-116 (12, 7.10) therefore watches the disk that holds the database volume as well as `./data`.

`host-gateway` is the address of Docker's default bridge on the host. It works while mailcow, or the proxy in front of it, listens on all addresses, which is mailcow's default. If mailcow's ports are bound to one address, write that address instead. If one of the two subnets is in use, change it in `.env` and in `TrustedProxies`.

`config/cowlook.json` for this set-up is printed in 12, section 5.1.

### 3.3 Checklist in mailcow's administration

Done once by an administrator of mailcow. Menu names are those of the English interface. These steps touch no file of mailcow; recipe b, the redirect (4.2) and the closing of SOGo's interface (4.7) do.

| # | Step | Where | Value |
|---|---|---|---|
| 1 | DNS record for cowlook's host name | operator's DNS | `webmail.example.org`, pointing to the reverse proxy. Best under the same registrable domain as mailcow, otherwise signing out of mailcow needs an extra click (4.5) |
| 2 | OAuth2 application | *System > Configuration > Access > OAuth2 Apps > Add OAuth2 client* | Redirect URI, character by character: `https://webmail.example.org/auth/oauth/mailcow/callback` (`mailcow` is the back-end id in `cowlook.json`). mailcow compares it exactly. The client id goes into `cowlook.json`, the client secret into its secret file. |
| 3 | API key | *Access > Administrators > API*, read-write | A key used by nothing else. "Allow API access from these IPs/CIDR network notations": the broker's address from the table below. Never tick "Skip IP check for API". |
| 4 | Ban allow-list, only if mailcow sees cowlook under a public address | *Options > Fail2ban parameters > Allowlisted networks/hosts* | cowlook's public address, IPv4 and IPv6, **before the first use** (D-13) |
| 5 | Optional: app link | *Options > Customize > App links* | name, link and user link `https://webmail.example.org/`; "Hide for login" as wanted (4.1) |

Which address of the broker mailcow sees, and what belongs on the API allow-list:

| cowlook's position | Address mailcow sees | Evidence |
|---|---|---|
| Same host, mailcow publishes port 443 itself (recipe b) | The gateway of **mailcow's** network: `IPV4_NETWORK` with `.1`, by default `172.22.1.1` | [T] |
| Same host, the operator's own proxy in front of mailcow (recipe a) | The address of the broker container. List its subnet, `172.30.1.0/24`, not the server's. Holds if the proxy sets `X-Forwarded-For` as mailcow's guide shows. | [T] |
| In a Docker network with mailcow's nginx (`MAILCOW_NETWORK`) | The address of the broker container in that network. List the network's subnet, for example `172.22.1.0/24` | [T] |
| Another host | The public address of that host, IPv4 and IPv6 | inferred |

On a shared host the allow-list is weak. Every local container appears under the same gateway address, and mailcow believes an `X-Forwarded-For` header that a local container invents [T]. The protection of the key is therefore its secrecy, which is why it is kept out of the server (section 10). cowlook never sends `X-Forwarded-For` to mailcow.

Mail protocols need no entry anywhere: IMAP, submission and ManageSieve are open to every client that authenticates. Two consequences for a cowlook on the mailcow host follow from its private address: mailcow never bans it, and Postfix counts it to its own network and accepts mail from it **without** authentication on every port, submission included (read from source, G3). cowlook treats missing or refused authentication at submission as an error and never continues without it (D-19, D-21).

### 3.4 Recipe a: the operator's own reverse proxy

Use this recipe when a proxy already runs on the host, or when cowlook runs on another host than mailcow. Nothing is placed in mailcow's directory and both products restart independently.

`.env`: `COWLOOK_BIND=127.0.0.1` for a proxy that runs directly on the host. A proxy in a container cannot reach a loopback port. **Today** cowlook joins the proxy's network instead (`PROXY_NETWORK`), the proxy uses `http://cowlook:8080`, and the subnet of that network is a trusted proxy.

Example for nginx on the host [T, except certificate paths and IPv6]:

```nginx
server {
    listen 80;
    listen [::]:80;
    server_name webmail.example.org;
    return 301 https://$host$request_uri;
}
server {
    listen 443 ssl;
    listen [::]:443 ssl;
    http2 on;                                    # every open tab holds one event stream
    server_name webmail.example.org;
    ssl_certificate     /etc/letsencrypt/live/webmail.example.org/fullchain.pem;
    ssl_certificate_key /etc/letsencrypt/live/webmail.example.org/privkey.pem;

    location / {
        proxy_pass http://127.0.0.1:8480;
        proxy_http_version 1.1;
        proxy_set_header Connection        "";
        proxy_set_header Host              $host;
        proxy_set_header X-Forwarded-Proto https;
        proxy_set_header X-Forwarded-For   $remote_addr;   # replace, never append
        proxy_buffering         off;             # event stream
        proxy_request_buffering off;             # uploads
        proxy_read_timeout      1h;
        client_max_body_size    128m;            # not below cowlook's upload limit
        add_header Strict-Transport-Security "max-age=31536000" always;
    }
}
```

What any other proxy must do: pass `Host` unchanged; set scheme and client address itself; offer HTTP/2; not buffer the event stream and not cut it (cowlook sends a ping every 20 seconds, D-79); accept request bodies up to cowlook's upload limit.

cowlook sees such a proxy as the gateway of its own network, `172.30.0.1` [T]. That address is the trusted proxy in `cowlook.json`. In several networks Docker takes the gateway of the one whose name comes first in the alphabet [T], so the set-up trusts the gateways of all of them. If mailcow is behind the same proxy, the host firewall must let cowlook's subnet reach port 443 of the host.

### 3.5 Recipe b: same host, through mailcow's nginx

Use this recipe when mailcow owns ports 80 and 443 and there is no other proxy. mailcow's nginx gets one more server block, which mailcow documents as an extension point: **one new file and one changed line in `mailcow.conf`**. Limits: cowlook is unreachable while mailcow's nginx restarts, and every open tab occupies connections of that nginx, which also checks every mail login; from about 200 open tabs use recipe a (10.4). Behind a further proxy in front of mailcow use recipe a as well.

1. **Host-internal port.** mailcow's nginx runs in a container and cannot reach `127.0.0.1` of the host. `COWLOOK_BIND` is therefore the gateway of Docker's default bridge:

   ```sh
   docker network inspect bridge -f '{{(index .IPAM.Config 0).Gateway}}'
   ```

   Often this is `172.17.0.1`, but not always; on the test machine it was `172.18.0.1`. The address belongs to no Compose project, so it survives mailcow's updates: cowlook restarted while the stand-in for mailcow's network was removed, and worked again after it had been re-created [T]. The port is plain HTTP and visible to every container of the host. Do not use the gateway of mailcow's own network: it disappears with every update.

2. **Certificate name.** In `<mailcow>/mailcow.conf` add the name to `ADDITIONAL_SAN` (comma-separated), then run `docker compose up -d` there. The name joins mailcow's server certificate. It is skipped if DNS does not point to this host or if `ONLY_MAILCOW_HOSTNAME=y` is set. Do **not** add it to `ADDITIONAL_SERVER_NAMES`: mailcow's own interface would answer under it.

3. **Server block.** New file `<mailcow>/data/conf/nginx/cowlook.conf`. mailcow's git repository ignores `*.conf` in this directory. Tested as printed, with the address of the test machine [T]:

   ```nginx
   server {
       include /etc/nginx/conf.d/listen_plain.active;       # written by mailcow at every start
       include /etc/nginx/conf.d/listen_ssl.active;
       server_name webmail.example.org;

       ssl_certificate     /etc/ssl/mail/cert.pem;
       ssl_certificate_key /etc/ssl/mail/key.pem;
       ssl_protocols       TLSv1.2 TLSv1.3;
       server_tokens       off;

       location ^~ /.well-known/acme-challenge/ {           # mailcow's certificate client
           root /web;
           default_type text/plain;
       }

       location / {
           if ($scheme = http) { return 301 https://$host$request_uri; }

           proxy_pass http://172.17.0.1:8480;   # COWLOOK_BIND; an address needs no lookup at start
           proxy_http_version 1.1;
           proxy_set_header Connection        "";
           proxy_set_header Host              $host;
           proxy_set_header X-Forwarded-Proto https;
           proxy_set_header X-Forwarded-For   $remote_addr;
           proxy_buffering         off;
           proxy_request_buffering off;
           proxy_read_timeout      1h;
           client_max_body_size    128m;
           add_header Strict-Transport-Security "max-age=31536000" always;
       }
   }
   ```

4. **Check, then reload.** A broken include does not disturb the running nginx, but it prevents the next start, and without nginx mailcow cannot check passwords: every mail login that is not in Dovecot's five-minute cache then fails (D-06). So always:

   ```sh
   cd <mailcow>
   docker compose exec nginx-mailcow nginx -t \
     && docker compose exec nginx-mailcow nginx -s reload \
     || mv data/conf/nginx/cowlook.conf data/conf/nginx/cowlook.conf.disabled
   ```

Observed with stand-ins [T]: nginx starts and passes its test while cowlook is stopped, answers 502 for cowlook's name only, and serves it again without a reload; the mailcow name is unaffected; HTTP is redirected; the certificate challenge is served; a forged `X-Forwarded-For` from the browser is replaced; a 20 MB upload and a slow stream pass unbuffered. The trusted proxy is `172.30.0.1`, as in recipe a.

### 3.5a Several names for one cowlook (**today**)

One installation can be opened under several names, for example one for each domain of mailcow. `Hosting:PublicUrl` is the main one, and `Hosting:AdditionalUrls` has the others (12, 4.2). The set-up takes them with commas, and writes one server block with all names.

1. **Each name needs** DNS, a certificate, and a proxy that passes on `Host` unchanged. With recipe b all of them go into `ADDITIONAL_SAN`.
2. **mailcow knows only the main one.** mailcow's OAuth2 application has one redirect address in its form, and the Entra admin centre wants each one entered by hand. So the browser always comes back to the main address, which sends it on to the one it began at (03, 4.2a).
3. **Sessions are separate.** The cookie belongs to one name (`__Host-`), so whoever opens another name signs in there again. mailcow still knows them, so that is one click.
4. **Links** in what somebody reads have the name they are at. Addresses that go to others or are kept, such as those of published calendars, have the main name.

Tried with the test mailcow on 2027-01-01: signing in at the second name ends there, with the main one in between.

### 3.6 Connection check

```sh
cd /opt/cowlook
docker compose up -d --wait cowlook-db          # the check also looks at the database
docker compose run --rm --no-deps cowlook-broker check-config --broker --probe
docker compose run --rm --no-deps cowlook check-config --probe
docker compose up -d
```

The first check runs where the secrets are: it calls one read route of the API and submits a deliberately invalid code to the OAuth2 client. If mailcow refuses the API call, its answer names the address it saw; the check prints it, ready for step 3 of 3.3. The redirect address cannot be tested; the check prints the value to compare. The second check looks at the database, connects to 443, 993, 465 and 4190 and compares the certificate name. Details: 12, section 6. After the first sign-in `docker compose exec cowlook /app/Cowlook.Server diagnose <address>` shows whether every protocol works.

**First sign-in: use a mailbox.** Whoever just did the steps of 3.3 is signed in at mailcow as administrator. An administrator has no mailbox; mailcow then shows "Please login as mailbox owner to grant access via OAuth2" and no button leads back. Open cowlook in a private window, or sign out of mailcow first (4.6).

### 3.7 Removal

1. In cowlook's directory: `docker compose exec cowlook-broker /app/Cowlook.Server app-password sweep --all` deletes this installation's app passwords at mailcow. Without this step they stay in the users' lists, because mailcow never expires them.
2. Delete the include files of 4.2 and 4.7 and, with recipe b, `cowlook.conf`; test and reload nginx (3.5, step 4).
3. In mailcow: delete the OAuth2 application, the API key, the app link and the ban entry; with recipe b remove the name from `ADDITIONAL_SAN`.
4. `docker compose down -v`, then delete `/opt/cowlook`.

What stays: mail, calendars and contacts, which were never moved, and the Sieve script `cowlook` of every user who took over rules. It keeps filtering on the mail server without cowlook. Section 9 describes how a user returns to SOGo's filters.

### 3.8 The set-up script

`setup.sh` in `deploy/compose` does 3.2 to 3.6. It runs as root in cowlook's directory, needs only Docker with Compose, and can be repeated.

**Today** it is a thin wrapper around the set-up of the image (3.9), which asks, writes and checks. Both ask the same, because it is the same program. The script adds what only the host knows:

- The two networks are the first free pair below 172.30.0.0/16, compared with Docker's networks **and the routes of the host**, which a container does not see.
- Notes that stop nothing: a name without DNS, port 8480 in use, little free space.
- It gives the set-up Docker's socket, so that it can find mailcow's networks and containers. Whoever runs the script is root on the host already.
- It starts cowlook at the end and waits until it is healthy.
- Without a terminal it asks nothing and starts nothing. Answers can be given as variables, listed at the top of the script.

`setup.sh --check` runs only the connection check, for example after an update of mailcow.

### 3.9 The set-up inside the image (**today**)

`docker run --rm -it --user 0 -v /opt/cowlook:/opt/cowlook <image> setup` does everything but start cowlook, with nothing but the image. The files of `deploy/compose` and `deploy/backup` are part of the program, which writes them into the mounted directory; `scripts/install-test.sh` compares the result with that of `setup.sh`, owners included.

| Step | What it does |
|---|---|
| 1 Prepare | Directories with their owners, the password of the database, the token between server and broker. Nothing that is there is replaced. A changed `compose.yaml` stays, and the one of this version is written as `compose.yaml.new` |
| 2 Ask | mailcow's name, cowlook's name, and the name people see. Where mailcow is it finds out by itself: if the ports 443 and 993 of the host show a certificate for mailcow's name, it is this host. If both show the same certificate it proposes mailcow's nginx as the proxy |
| 2a Network | If it sees Docker networks it lists them and asks for the one to join; "none" is the proposal while mailcow's ports answer, otherwise a network with mailcow's mail server. One with its web server alone, as that of a reverse proxy, is not proposed |
| 2b Places | A table says where each service is: what was found in the network, otherwise mailcow's name and the usual port. "no" asks for each of them. The name in a certificate that is not mailcow's is read there and written as `ServerName` |
| 2c Rest | The reverse proxy (`own`, `mailcow`, `container`; if another container has port 443 of the host, it proposes that one and its network), the check for new versions, and what people may do in cowlook (5.5 to 5.7) |
| 3 Show | What to create in mailcow, then client ID, client secret and API key; the last two are not shown |
| 4 Check | The probes of `check-config --probe` for server and broker, each with its own secrets only. After a failure it says what to do and takes another client, another key, or all answers again. A certificate of an authority of one's own is taken from `config/ca.pem` |
| 5 End | With exit code 0 only when everything works. It prints `docker compose up` and what the reverse proxy needs |

1. **It starts no containers and does not need Docker's socket**, because whoever has that is root on the host. Without it, it takes 172.30.0.0/24 and 172.30.1.0/24, others with `COWLOOK_SUBNET` and `BROKER_SUBNET`, and Docker says at the start if one of them is taken.
2. Root is needed inside the container to give files to the users of the other containers, and to write mailcow's address into its own `/etc/hosts`, so that the check takes the way the services will take (`extra_hosts`). Without `--user 0` or without a directory it says how to start it.
3. The check calls mailcow's API from this container. Behind a proxy of one's own on the same host mailcow sees its address and not that of the broker, so the allow-list needs both for the moment; the text says so.
4. Database and broker are not checked, because they do not run yet.
5. Started again it asks for nothing that is there and checks again, for example after an update of mailcow. Without a terminal the answers come from the variables of `setup.sh`, and the two secrets of mailcow from their files.

**How it finds the containers** (row 214 of the decisions). There are two ways, and both end with the same settings [T]:

| Started with | What it does |
|---|---|
| `-v /var/run/docker.sock:/var/run/docker.sock` | Asks Docker for networks, containers, their names and their ports, and takes mailcow's host name from the environment of its containers. It changes one thing: its own container joins the chosen network, so that the check can use the names |
| `--network <name>` | Knows only the network it is in. It tries the ports of mailcow at its neighbours and asks Docker's name service who they are |

Either way the port says which service it is, and the certificate whose: one for mailcow's name wins, and a web server without it counts only if its container is called mailcow. Web servers are looked for at 443 and 8443, and at every port of a container named nginx, because `HTTPS_PORT` is also the port inside of the network. Calendars are where the web server is. If the set-up is in none of the networks that `.env` names and cannot join, it prints the command with `--network` and stops, because a check would say nothing.

Tried in a terminal against the test mailcow with a certificate nobody trusts, a wrong key and their correction; the installation it wrote was started and led to mailcow's sign-in. Tried again on 2026-12-31 through `setup.sh`, over mailcow's ports, its own network and a small one: signing in, sending, receiving, calendars and rules worked, also after mailcow's network had been made anew.

### 3.10 The key directory (optional)

With `Publishing:Keys` other people's mail programs find the public keys of your users (`10-security.md`, 7.5). They ask `https://openpgpkey.<domain>/` first, for each mail domain. Not tried with a real domain.

1. DNS: `openpgpkey.<domain>` leads to the host with the web server.
2. The certificate has to hold that name. With recipe b add `openpgpkey.*` to `ADDITIONAL_SAN`; mailcow puts its mail domains in place of the star.
3. One more server block beside the one for cowlook. `Host` is cowlook's own name, because cowlook answers under no other:

```nginx
server {
    listen 443 ssl;
    listen [::]:443 ssl;
    server_name openpgpkey.example.org;
    ssl_certificate     /etc/letsencrypt/live/openpgpkey.example.org/fullchain.pem;
    ssl_certificate_key /etc/letsencrypt/live/openpgpkey.example.org/privkey.pem;

    location /.well-known/openpgpkey/ {
        proxy_pass http://127.0.0.1:8480;
        proxy_set_header Host              webmail.example.org;
        proxy_set_header X-Forwarded-Proto https;
        proxy_set_header X-Forwarded-For   $remote_addr;
    }
    location / { return 404; }
}
```

Without such a name, programs ask the web server of the domain itself: `https://<domain>/.well-known/openpgpkey/hu/<hash>`. That one has to pass the question on as `/.well-known/openpgpkey/<domain>/hu/<hash>`. If the name `openpgpkey.<domain>` exists in DNS, this second way is not used.

## 4. Entry points and navigation

### 4.1 How users reach cowlook

| Entry | Needs | Result |
|---|---|---|
| cowlook's own address, as a bookmark | nothing | cowlook's start page, sign-in at mailcow if necessary, one confirmation, then the inbox |
| App link in mailcow's interface | step 5 of 3.3 | A button in the *Apps* menu and, unless hidden, on mailcow's login page |
| Signing in at mailcow | redirect (4.2) and "Direct forwarding to SOGo" switched on for the mailbox | Ends in cowlook instead of SOGo |
| Button "Webmail" on mailcow's user page and in its *Apps* menu | redirect (4.2) | Opens cowlook. The label stays (D-05). |

Without the redirect both buttons still open SOGo, and users see two webmails. That is right for a pilot; the owner decides when the redirect is installed (Q54). In R1.0 and R1.1 cowlook's calendar button opens SOGo's calendar (D-100), so SOGo must stay reachable until R1.2.

### 4.2 Optional redirect of SOGo's entry addresses

mailcow sends a user to the fixed address `/SOGo/so/` after signing in. One include file with four exact matches leads that address to cowlook (D-06) [T]:

```nginx
# <mailcow>/data/conf/nginx/site.cowlook.custom
location = /SOGo     { return 302 https://webmail.example.org/; }
location = /SOGo/    { return 302 https://webmail.example.org/; }
location = /SOGo/so  { return 302 https://webmail.example.org/; }
location = /SOGo/so/ { return 302 https://webmail.example.org/; }
```

Install it with the check of 3.5, step 4. Longer addresses such as `/SOGo/so/<mailbox>/Mail/view`, the whole of `/SOGo/dav/` and ActiveSync are not affected [T]. Do not write prefix matches: a second prefix location for `/SOGo` keeps nginx from starting.

The redirect also repairs one weak spot. When mailcow forces a user to enrol a second factor during cowlook's sign-in, it forgets the pending authorisation and continues to `/SOGo/so/`; with the redirect the user lands in cowlook, which offers the sign-in again (G2).

The redirect catches phones too. Until the phone layout of D-120 is finished, install it only where that is acceptable.

### 4.3 What the switch "Direct forwarding to SOGo" does

mailcow stores a per-mailbox attribute `sogo_access`. It decides one thing: whether the user is redirected to `/SOGo/so/` after signing in at mailcow or lands on mailcow's user page. It is **not** a permission. With the switch off the "Webmail" button is still there, SOGo still opens, and DAV and ActiveSync work. cowlook therefore does not evaluate it (D-06). Who may use cowlook is limited in cowlook's configuration (`AllowedUsers`, 12), if at all.

For the operator: leave the switch on where signing in at mailcow should end in cowlook. Switch it off for mailboxes that should land on mailcow's user page.

### 4.4 Links back to mailcow

cowlook links to mailcow's pages for what it does not manage itself: password and second factor, app passwords for phones, device profiles, and spam filter, sender lists, quarantine and temporary aliases where the operator does not offer them in cowlook (5.5 to 5.7). The targets and their places in the UI are in `../specs/ui-04-settings-rules-and-view.md`, section 13. The links lead to another host name and open in a new tab; mailcow asks for a sign-in if its session has ended (idle limit three hours).

Links to SOGo, above all the calendar button before R1.2, must point to a longer address, because with the redirect the short ones lead back to cowlook: `/SOGo/so/<mailbox>/Calendar/view`, `.../Mail/view` or `.../Contacts/view` (unverified, G1). SOGo opens only with a live mailcow session. Saving filters there has the side effect of 5.2.

### 4.5 Signing out

Signing out of cowlook also ends the mailcow session of the browser (D-104). mailcow has no logout address for OAuth2 applications, but its interface ends the session on a form post with the field `logout` to its start page, before any token check (read from source, G2). The flow is in 03, section 3.6. What the operator should know:

- The browser sends mailcow's session cookie with such a post only if both host names share a registrable domain, as `mail.example.org` and `webmail.example.org` do. Otherwise mailcow's session stays; mailcow then shows the user's page, and the user signs out there.
- The user ends on mailcow's sign-in page. After "login as" mailcow ends only the "login as" and returns to the administrator's session.
- An operator can also let mailcow end its session after every authorisation, with a line in mailcow's own override file `<mailcow>/data/web/inc/vars.local.inc.php`: `$OAUTH2_FORGET_SESSION_AFTER_LOGIN = true;`. It is valid for every OAuth2 application of this mailcow and costs a full sign-in for the links of 4.4 (unverified, G2).

Signing out at mailcow does not end the cowlook session (03, 4.5).

### 4.6 Administrators and "login as"

An administrator's own session has no mailbox. mailcow's authorisation page then shows only "Please login as mailbox owner to grant access via OAuth2", without a button and without returning to cowlook (read from source). cowlook therefore explains the case on its own start page when the same browser comes back with an unfinished sign-in (03, 4.2).

After "login as", mailcow holds an ordinary session of that mailbox, and its OAuth2 pages authorise it without a hint at the administrator, even where `ALLOW_ADMIN_EMAIL_LOGIN=n` blocks the same step into SOGo. cowlook cannot detect or forbid this and records a normal sign-in (Q31). For the administrator's guide: the cowlook session outlives the "login as", so choose "This is a shared computer", sign out of cowlook explicitly or use a private window; mailcow's log, not cowlook's, names the administrator.

### 4.7 Optional: closing SOGo's web interface

SOGo's web interface stays reachable by long addresses after 4.2. It is a second webmail to patch; five SOGo security releases appeared in 2026 (R16). Whoever no longer needs it can close it with one more include (Q49, not the default). It replaces the file of 4.2 and leaves DAV, ActiveSync and free/busy addresses open [T]:

```nginx
# <mailcow>/data/conf/nginx/site.cowlook-closed.custom
# Everything of SOGo except DAV (calendars, contacts, free/busy) and its static files goes to cowlook.
if ($uri ~* "^/SOGo(\.woa)?($|/(?!dav(/|$)|WebServerResources/))") {
    return 302 https://webmail.example.org/;
}
```

It works as a list of what stays allowed, so that variants such as `/SOGo.woa/so/`, `/SOGo/<mailbox>/Mail` or `/SOGo/dav/../so/` are closed as well [T]. Install it with the check of 3.5, step 4. Consequences: everything section 6 leaves to SOGo's interface is gone (contacts module, tasks, sharing, S/MIME), links in SOGo's own mails lead to cowlook's start page, and filters can no longer be changed there. Not before R1.2 is in use.

## 5. Living beside SOGo

### 5.1 What keeps running

`SKIP_SOGO` stays `n` (D-01). The SOGo container continues to serve CalDAV, CardDAV, ActiveSync and free/busy addresses, stores calendars and address books, evaluates resources, sends e-mail reminders, and runs its daily backup. Phones and desktop programs need no change and see the same calendars as cowlook, because cowlook is one more DAV client. Autodiscovery and Apple device profiles keep pointing to SOGo.

SOGo's web interface is unlinked, not removed (4.7 closes it). Both interfaces may be used side by side: mail lives in IMAP and calendars in SOGo, so neither sees a copy. Three areas need care: filters (5.2), invitation mail (5.4) and settings, which are separate in both products.

### 5.2 Filters, automatic reply, forwarding (R1.1)

A mailbox has one active Sieve script. SOGo writes one called `sogo`; cowlook writes one called `cowlook` and never changes a foreign one. Until R1.1 cowlook touches no script, and SOGo's pages work as before.

1. Until the user agrees, SOGo's script stays active. cowlook shows its text read-only.
2. The user opens Rules, Automatic replies or Forwarding and confirms. cowlook activates its own script, which **includes the old one, so the old filters keep running unchanged** (D-109; G7 tests the inclusion). The page shows the old script as text with a switch to turn it off. **Today** it can also turn SOGo's filters into rules of its own, if the user asks for it (5.3a); then the old script is off.
3. While the old script is included, changes made on SOGo's pages *Filters*, *Vacation* and *Forward*, and an out-of-office message set on a phone through ActiveSync, keep having an effect, because SOGo rewrites the same script (read from source, G7). Once the user has switched the old script off, they have none; cowlook says so (Q37). If a phone switches on an out-of-office while cowlook's own reply is on, the mail server reports an error for the script and mail stays unsorted and unanswered; cowlook detects this and asks the user to switch one off (08, 11.1).
4. SOGo can take the activation back: when a user saves filters there and confirms SOGo's own prompt, or when its check for other scripts fails. cowlook compares the active script at sign-in and before every write, tells the user and offers to take over again.

SOGo's editors cannot be switched off without editing `data/conf/sogo/sogo.conf`, a file mailcow tracks. cowlook does not require it (D-05). mailcow's server-wide filters run before and after the user's script in both cases (08).

### 5.3 What cowlook takes over from SOGo

cowlook does not read SOGo's database (D-25). It takes over what the protocols expose, and what the user brings (5.3a):

| Data | Taken over? | How, or what the user does |
|---|---|---|
| Mail, folders, flags, drafts | yes | IMAP |
| Calendars, events, tasks, own and subscribed, with colours | yes | DAV; tasks are kept but not shown |
| Address books, the "collected" book, global address book | read-only | DAV; feeds the recipient suggestions |
| Active filters, automatic reply, forwarding | they keep running, or become rules (**today**) | Shown as text (5.2), and converted on request (5.3a) |
| Names of filters, inactive filters, switched-off vacation text | **today**, on request | From SOGo's settings (5.3a) |
| Aliases and sender permissions | yes | mailcow's API through the broker, and the probe (D-21) |
| Identities a user created in SOGo, signatures | **today**, on request | Signatures with their pictures, and name and reply address for a sender that has none here yet (5.3a). Identities are mostly unnecessary, because any permitted address can be typed |
| Labels on messages | the keyword stays | Categories follow after R1 (D-114); names and colours changed in SOGo are lost |
| Web calendars (subscribed addresses) | **frozen copy** | See below |
| External mail accounts, S/MIME certificate, SOGo's calendar preferences | no | Not readable, and partly secret |

**Web calendars.** SOGo refreshes subscribed calendars only from its own web interface. As soon as nobody opens it, their content stops changing, while the calendar still looks normal in cowlook and on phones. cowlook cannot tell them from ordinary calendars and has no subscriptions of its own in R1 (D-114). It says so once at the first start of the calendar (R1.2) and in the user guide: whoever needs the feed opens SOGo's calendar from time to time, or subscribes on the phone. Own subscriptions follow after R1 (09, section 12).

### 5.3a Filters and signatures from SOGo (**today**)

A person can take over filters, automatic reply, forwarding and signatures. cowlook first shows what becomes of every entry (08, 10.5; 07, 13). There are two sources, and the better one wins:

| Source | What it has | How cowlook gets it |
|---|---|---|
| The Sieve script `sogo` | Filters that are switched on, without their names; reply and forwarding, if they are on | ManageSieve, with the app password cowlook has anyway |
| SOGo's settings (`SOGoSieveFilters`, `Vacation`, `Forward`, `SOGoMailIdentities`) | Everything, with names, switched off filters and signatures | See below |

**How the settings get here.** SOGo has them in its database and shows them at `/SOGo/so/<mailbox>/jsonDefaults`. mailcow lets an app password in only at `/SOGo/dav` and ActiveSync, and SOGo's DAV interface does not hand them out [T]. cowlook does not look for a way around that. So either the person or the operator helps:

1. **The person's browser.** The page opens for whoever is signed in at mailcow, which everybody is right after signing in to cowlook [T]. They save or copy it and give it to cowlook. It also has passwords of other mailboxes, private keys and much else, so the browser takes the seven entries it needs out of the text, and sends nothing else (`SogoFile`).
2. **One address in mailcow's nginx.** The set-up writes `proxy/site.cowlook-sogo.custom`, which the operator copies to `data/conf/nginx/`. `GET /SOGo/dav/cowlook-settings` then answers with the settings of the mailbox that signs in, through the same check as calendars (`/sogo-auth-verify`): 401 with a wrong password, and nobody else's settings with a right one [T]. The name lies below the DAV address, so that the app password is good for it, and cowlook asks there by itself. Without the file SOGo answers something else, and cowlook takes that for "not there".

The second way is not on by default, and the guide says why: a password for calendars, such as the one on a phone, then also opens those settings. cowlook keeps nothing of them but what it takes over, and writes none of it to a log.

With SOGo's interface closed (4.7) the first way is closed as well, while the second still works, because it is below `/SOGo/dav/`.

Tried with the test mailcow on 2027-01-01, in a browser and with both ways: 9 rules with their folders, a reply with a period, forwarding, and 2 signatures, one of them with a picture.

### 5.4 Invitation mail (R1.2)

The working assumption is D-27: SOGo sends invitations, updates, cancellations and replies, because it receives the app password with every write and phones rely on the same behaviour. cowlook writes only the calendar object. Incoming replies and cancellations take effect when the user opens the message, as in SOGo's mail interface today (D-111). G4 confirms every cell; details are in 09, section 10.

### 5.5 Quarantine (**today**, D-102)

mailcow keeps mail its spam filter has rejected, and copies of what it put into Junk Email, for the person to look at. cowlook shows that in its settings (`../specs/ui-04-settings-rules-and-view.md`, 12.6), if the operator switches it on (`Quarantine:Enabled`, 12, 4.7).

1. mailcow's calls know no owner for an administrator's key: the list has the messages of everybody, and every number can be read, released and deleted. So the broker does it, for the mailbox of a grant only. It looks for the number in the list of that mailbox before every step, and answers the same for a foreign number as for one that does not exist.
2. **It is off by default**, because mailcow can forbid single people the quarantine (the permission `quarantine` of a mailbox) and its interface does not tell that to other programs. With the switch on, everybody has it. The set-up script asks. If it is off, the links to mailcow's own page stay.
3. Releasing is mailcow's own: it sends the message to the mailbox, removes it from the quarantine and teaches the spam filter that it was wanted. A failure to learn is not reported. mailcow answers 200 in any case, so the broker looks for `item_released` in the answer.
4. A message in which mailcow has found a virus can be looked at and deleted, not released. An administrator can still do that in mailcow.
5. The broker passes the message on and does not read it. The server renders it as text, without pictures, links and files.
6. The list is kept for 20 seconds for everybody together. A message larger than 8 MiB is not shown; it can be released and deleted.

Tried with the test mailcow: list, preview, release and deletion, and a message of somebody else.

### 5.6 Temporary addresses (**today**)

mailcow can make up addresses such as `kebobu.namik@example.org` that end after some time (its "temporary e-mail aliases", which SOGo has not). cowlook has a page for them (`../specs/ui-04-settings-rules-and-view.md`, 12.6a), if the operator switches it on (`TemporaryAddresses:Enabled`, `12`).

1. The calls are `get/time_limited_aliases/{mailbox}`, `add`, `edit` and `delete/time_limited_alias`. With an administrator's key mailcow does them for every mailbox, so the broker does them for the mailbox of a grant only, and looks for an address in the list of that mailbox before it changes or deletes it.
2. It is off by default for the same reason as the quarantine: the permission `spam_alias` of a mailbox is not told to other programs.
3. mailcow chooses the address and does not say which it was. cowlook takes the domain of the mailbox, and shows the list afterwards. mailcow has no limit; the broker stops at 100 for a mailbox.
4. An end is counted in hours from now on, ten years at most, or there is none.
5. The audit log keeps `temporary-address.added` and `temporary-address.deleted` with the address, because mailcow forgets whose one was.

Tried with the test mailcow: made, given another end, deleted, and out of reach for somebody else.

### 5.7 The spam filter of a mailbox (**today**)

What SOGo never had and mailcow's own pages offer: how strict the filter is, whom it lets through and whom it refuses, how often mailcow writes about what it holds back, and whether mail has to travel encrypted. cowlook has a page for it (`../specs/ui-04-settings-rules-and-view.md`, 12.6b), if the operator switches it on (`SpamFilter:Enabled`, `12`).

1. Read with `get/spam-score/{mailbox}`, `get/policy_wl_mailbox/{mailbox}`, `get/policy_bl_mailbox/{mailbox}` and the attributes in `get/mailbox/{mailbox}`. For a name that is no address the first one answers with the numbers for everybody, which cowlook needs to say "as usual".
2. Written with `edit/spam-score`, `add/mailbox-policy`, `delete/mailbox-policy`, `edit/quarantine_notification`, `edit/quarantine_category` and `edit/tls_policy`, always for the mailbox of the grant. An entry of a list is deleted by a number, for which mailcow does not check whose it is; the broker takes only numbers it has just read for that mailbox.
3. Stricter and more lenient move only the points from which a message is junk: 0.6 and 1.6 times the usual ones, and always below those from which mail is refused. Numbers somebody has chosen in mailcow are shown as "your own" and stay until something else is chosen.
4. mailcow compares the whole address, with `*` for anything. A domain becomes `*@domain`, umlauts their ASCII form. Addresses with other characters than letters, digits, `.`, `-` and `_`, for example a plus sign, are not taken by mailcow, so cowlook refuses them. A sender is in one list only; the broker stops at 500 for a mailbox.
5. Entries of the domain, which only an administrator can make, are shown and cannot be taken away. Contacts in SOGo's address books, and so those of cowlook, are let through by mailcow anyway.
6. mailcow offers no way to read what it does with addresses such as `name+tag@`, so that stays on its own pages.
7. The audit log keeps `protection.changed` with what was changed.

Tried with the test mailcow: every setting changed, read again and put back.

### 5.8 Rooms and equipment (**today**)

An administrator sets up "resources" in mailcow: rooms, groups and things, with the number of bookings they take at the same time. SOGo accepts for them and refuses what is too much.

1. SOGo lists them in the directory of the domain among the people and says nowhere that they are rooms, not even as `calendar-user-type`. So the broker reads `get/resource/all` and tells the active ones of the domain of the mailbox, for five minutes from memory. They are in SOGo's directory anyway, so no setting is needed for it.
2. A room is invited as an attendee with `CUTYPE=ROOM` or `RESOURCE` and the **role of everybody else**. With `ROLE=NON-PARTICIPANT`, which RFC 5545 suggests, SOGo 5.12 says ACCEPTED but books nothing: the room stays free and can be booked again.
3. If it is taken, SOGo answers the write with 409 and a sentence in `{"reject":"…"}`. It names the room and the event that is in the way, also one of somebody else. cowlook shows the sentence as it is.
4. When a room is busy is told like that of a colleague (free/busy). A room that takes several bookings is busy only when they are used up; one without a limit is always free.
5. Deleting the event gives the room back.

Tried with the test mailcow: booked, refused a second time, booked at another hour, given back.

### 5.9 Mail from an old mailbox (**today**)

mailcow can fetch the mail of a mailbox somewhere else again and again (its "sync jobs"). Since it has "sources", an administrator names the servers for that and says for whom they are: everybody, a domain, or single people. cowlook builds on these and takes no address of a server from anybody (`../specs/ui-04-settings-rules-and-view.md`, 12.6c).

1. Read with `get/syncjob_source/all` and `get/syncjobs/{mailbox}/no_log`. An administrator's key sees the sources of everybody, so the broker tells only those with the scope `all`, those of the domain of the mailbox, and those of the mailbox itself. Sources that need a consent at the other provider (`XOAUTH2`) are left out, because people give it in mailcow's own pages.
2. Written with `add`, `edit` and `delete/syncjob`. A job is changed or deleted only if it is in the list of the mailbox of the grant. cowlook always sends `delete1` and `delete2` as 0, so nothing is deleted at either end, and never sends `custom_params`, with which options of `imapsync` itself could be set. Folders named spam or junk are left out, as mailcow proposes.
3. A new password also resets `last_run`, so that it is tried within a minute and not after the interval.
4. `exit_status` is told in five words: wrong sign-in, no answer, mailbox full, done, or not everything. mailcow writes its times without a zone, so cowlook does not show when that was.
5. At most five jobs for a mailbox, one for each user name at a source. mailcow runs the jobs of everybody one after the other unless the administrator allows more.
6. The password of the other mailbox goes through cowlook and the broker to mailcow, which has to keep it readable. cowlook stores and logs it nowhere.
7. There is no switch for it: a source that is released for people is meant to be used. A mailcow without sources has nothing to offer, and the page is not there.

Tried with the test mailcow: a wrong password, the right one, mail that arrived, a pause, the end.

## 6. SOGo parity statement

This is the statement REQ-IMP-11 asks for. It covers the checklist of R05 (2.1 and 2.6) and the tier corrections of D-77.

- **SOGo**: SOGo keeps doing it; cowlook does not touch it.
- **R1.0, R1.1, R1.2**: replaced by cowlook in that delivery, as *must* unless marked *should*. The tables in `../specs/` are binding for the tier. Until a delivery is installed, SOGo's page keeps doing it.
- **later**: not in R1. Until then SOGo's web interface can be used where the note says so (4.4).
- **dropped**: not planned in cowlook.
- **today**: built in the development version, whatever delivery it was planned for. Checked on 2026-12-28. What people read about it is in `../guides/user.md`.

| SOGo function | Decision | Note |
|---|---|---|
| **Mail** | | |
| Folders, list, reading, flags, move, delete, junk, drag and drop, search | R1.0 | Junk moves reach mailcow's learning |
| Conversations | R1.0 | |
| Quota display | **today** built | Settings, Storage |
| Folder subscriptions | dropped | All folders are shown, as mailcow configures SOGo today; favourites replace the purpose |
| Compose, HTML, attachments, drafts, reply, forward, separate window | R1.0; windows of their own for reading and for writing | |
| Placement of reply text and signature | dropped | Always above the quoted text |
| Compose templates | **today** built | Those of SOGo stay in their folder as ordinary messages |
| Labels | **today** built, as categories | The keyword on the message is the same |
| Print, view source, download message, download all attachments | R1.0 | |
| Export a folder as archive | **today** built | `ui-02` 7.6 |
| Read receipts | built | `ui-03` 10.2; tried between two people of the test server |
| S/MIME: checking signatures, decrypting, keeping certificates | **today** built (WP-221), with OpenPGP, which SOGo 5 has not | `ui-02` 9.11. SOGo stores the private key in the clear; here a passphrase protects it. A certificate in SOGo has to be added here once more |
| S/MIME: signing and encrypting while writing | **today** built (WP-221), with OpenPGP, a hidden subject and separate copies for Bcc | `ui-03` 10.5 |
| Outlook attachment container (`winmail.dat`) | **today** built | `ui-02` 9.7 |
| Contact card viewer | **today** built | `ui-02` 9.7. A card can be added to the contacts |
| Work in folders and mailboxes shared by others | R1.0 | |
| Grant folder rights to others | **today** built (WP-506) | `ui-02` 7.8 |
| External IMAP accounts added by the user | dropped in this form | R2 brings several accounts, with servers declared by the operator |
| "Delete mail older than …" | **today** built, once a day | `ui-02` 8.15, and the trash can be emptied at every sign-out |
| Remote images blocked, allowed per sender | R1.0 | Fetched through the server |
| **Sending and preferences** | | |
| Several identities, reply address, signature, default identity | R1.0 | |
| Sending from an address without preparing an identity | R1.0 | SOGo cannot do this (D-21) |
| Edit a message as new | **today** built | `ui-03` 13 |
| Send on behalf of another person, mail delegation | later | Sending *as* follows mailcow's permission in R1.0 |
| Filters | R1.1 | Existing ones keep running (5.2) or become rules (5.3a). A rule can also be run on existing mail, which SOGo cannot |
| Automatic reply with dates, forwarding | R1.1 | |
| Automatic reply by weekday or time of day, discarding mail while away | dropped | An existing one keeps running with the old script. Taken over, its text comes along and it is switched off |
| Language | R1.0: English, German | SOGo offers many more; other languages follow demand (Q7) |
| Time zone, date format, first day of the week, working hours | R1.0; working hours R1.2 | Set once in cowlook |
| Password, second factor | mailcow's page | Off in mailcow's SOGo already; cowlook links there |
| **Calendar** | | |
| Several calendars, colours, day, week and month views, recurrence with exceptions, time zones | R1.2 | "This and following" is *should* |
| One column per calendar | yes | Split view (`../specs/ui-05-calendar.md`, 4.1) |
| Private and confidential events | R1.2 for private | Confidential is preserved |
| Invite, update, cancel; accept, decline, tentative in mail and calendar | R1.2 | D-27, D-111, G4 |
| Delegate an invitation to someone else | **today** built | "Send somebody else…"; SOGo tells the organiser and the delegate (`ui-05`, 8.5a) |
| Free/busy of attendees | **today** built (WP-506) | With a proposal of the next free time; `ui-05` 8.9 |
| Rooms and equipment with automatic acceptance | **today** built | Chosen in the form, booked by SOGo when the event is written (5.8) |
| Leaving a calendar out of free/busy | **today** built | "Others see when I am busy here" in the menu of a calendar; the property `schedule-calendar-transp` of RFC 6638, which SOGo reads and writes |
| Blocking invitations | SOGo | Existing settings stay in force; changed in SOGo, which tells no other program |
| Reminders on screen | R1.2 | While cowlook is open |
| Reminders by e-mail | **today** built, SOGo sends them | `ui-05` 8.6. mailcow runs `sogo-ealarms-notify` every minute |
| Categories | **today** built (WP-408) | Those of other programs are kept, with their names |
| Calendars shared by colleagues and group calendars | **today** also adding and leaving them (WP-506) | `ui-05` 11.8 |
| Grant rights on own calendars, to-do lists and mail folders | **today** built (WP-506) | `ui-05` 11.8, `ui-02` 7.8. Address books: SOGo |
| Subscribed web calendars | **today** built, cowlook's own | Those of SOGo are frozen while nobody opens SOGo (5.3) |
| Import a calendar file | **today** built | |
| Print a calendar | **today** built | `ui-05` 4.5 |
| Export a calendar, public links | **today** built; links only if the operator switches them on (`Publishing:Calendars`) | `ui-05` 11.9. Links from SOGo keep working and are managed there |
| Tasks | **today** built, beyond R1 | Lists are SOGo's calendars, so phones and SOGo show the same tasks (`../specs/ui-06-tasks-and-people.md`) |
| **Contacts** | | |
| Suggestions from personal, collected and global address books | R1.0 | cowlook lists and caches the global book (D-26, G4) |
| Address book module: edit, new address books | **today** built, beyond R1 | `../specs/ui-06-tasks-and-people.md` |
| Sharing address books | **today** built (09, 5.7; `../specs/ui-06-tasks-and-people.md`, 3.6) | WP-506 |
| Distribution lists | **today** made, edited and read (09, 7; `../specs/ui-06-tasks-and-people.md`, 3.4) | Q6. In a message a list is replaced by its members |
| Setting pictures of contacts | **today** built (`../specs/ui-06-tasks-and-people.md`, 3.4) | Q6 |
| Import and export of contacts and calendars | **today** built (09, 12.2) | Q6. No LDIF |
| **Protocols and jobs** | | |
| CalDAV, CardDAV, ActiveSync, free/busy address, autodiscovery, device profiles | SOGo | Never part of cowlook |
| E-mail alarms, session clean-up, renewal of SOGo's own automatic reply, daily backup of calendars and contacts | SOGo | Four jobs of mailcow's scheduler |
| Reset of ActiveSync devices and SOGo profile | mailcow's page | |
| **Not in SOGo today** | | |
| Dark mode, wildcard senders in the compose window, undo send, live updates, one interface for several servers (R2) | cowlook | Dark mode, senders, undo and live updates in R1.0 |

Consequences for the operator's decision: nobody needs SOGo's interface for S/MIME any more, but has to add the certificate to cowlook once. On phones, reading and answering mail is *should* in R1.0 and the calendar follows after R1 (D-120); SOGo's interface is responsive today.

## 7. In-stack variant

Not part of R1; built only if somebody asks for it (D-118, Q53). See Appendix A.

## 8. Updates and compatibility

### 8.1 What mailcow's updater does

`update.sh` validates the merged Compose files, stops and removes all mailcow containers, commits local changes to tracked files, merges the new version (in a conflict the new version wins), pulls images, starts everything, offers to delete unused images whose name contains `mailcow/`, and calls `post_update_hook.sh` if it exists.

| | Effect on cowlook |
|---|---|
| cowlook's containers | not touched |
| cowlook's files in mailcow's directory | recipe b, redirect and closing of SOGo only; untracked, so they survive |
| While mailcow is down (80 seconds in G1) | Cached mail stays readable; sign-in and changes answer "temporarily unavailable". A message already sent by the user waits with its credential for up to 24 hours (D-105). Recipe b: cowlook is unreachable until nginx is back |
| Danger | nginx does not start if an include has become invalid |
| After the update | `setup.sh --check` |

An untracked file whose name a future mailcow version ships itself makes the update abort. All names chosen here contain `cowlook` for that reason. cowlook is updated on its own (12, section 7.8).

### 8.2 Tested versions

1. Each cowlook release names the mailcow versions it was tested with: at least the two latest monthly releases at that time.
2. An untested version is allowed. The connection check finds changes at the interfaces of section 2.
3. An announced change of an interface is handled in a cowlook release before mailcow ships it, if the change is visible in mailcow's development branch.

### 8.3 Nightly test

The rig of G1 runs mailcow's current release every night and its development branch once a week. Checked are:

- sign-in through OAuth2 with password and with a second factor, the return to the authorisation after the sign-in, and the field `email` of the profile. The return broke twice in past mailcow releases;
- app password: add, find by name, use on four protocols, refuse on POP3 and ActiveSync, delete;
- a foreign sender address is refused at submission;
- a password change moves the time stamp of the mailbox; the sign-out form ends the session;
- the target `/SOGo/so/` after signing in, the redirect of 4.2 and the closing of 4.7;
- `nginx -t` with every include against the freshly rendered configuration;
- calendar and contact round trip; capability lists of Dovecot; order of the Sieve scripts.

### 8.4 Announced changes upstream

| Change | State, December 2026 | Effect |
|---|---|---|
| SOGo 6 | Second alpha of 2026-10-06; its plan lists the DAV and ActiveSync servers at 0 %. mailcow waits for a finished release | None soon. DAV paths and quirks will differ; all of it sits in one provider (D-25). SOGo 6 also brings a new web interface, which is a reason to compare again, not a technical risk |
| Dovecot 2.4 | in development at mailcow | Other configuration syntax (`extra.conf`), new capabilities; repeat G5 and G7 |
| API for users and domain administrators | planned | Could replace the administrator-wide key; only the broker would change |

## 9. Backup, restore, going back to SOGo

| Data | Saved by |
|---|---|
| Mail, SOGo's calendars and contacts, Sieve scripts, OAuth2 application, API key, app passwords | mailcow's backup |
| cowlook's settings, identities, signatures, send queue, rule history | cowlook's daily dump (12, section 7.7) |
| `/opt/cowlook/config`, `secrets`, `.env`; the include files in mailcow's directory | the operator's file backup; mailcow's backup contains neither |

mailcow's backup covers a fixed list of its own volumes, so it never includes cowlook.

- **After restoring mailcow** from a backup: a client or key created later is missing and must be created again. App passwords created since the backup are gone; the affected users sign in again (D-103). Mailboxes with a different creation time are treated as new (D-67); a renamed mailbox is a new address as well (D-85).
- **After restoring cowlook:** everybody signs in again and mail synchronises again. The broker deletes app passwords nobody uses any more (03, 8.2).

**Going back to SOGo** needs no data migration, for one user or for all:

1. Remove the redirect (4.2). mailcow then opens SOGo again after signing in.
2. Rules (from R1.1 on): the user chooses "return to the previous filters" in cowlook, which activates SOGo's old script (08). Without cowlook the same happens in SOGo's preferences, where SOGo offers to take over from an external script. Rules created in cowlook are not visible in SOGo.
3. Not available in SOGo: identities, signatures and settings made in cowlook.

There is no way to switch the scripts of all users back centrally, because cowlook has a credential only while a user is signed in. Do step 2 before cowlook is removed.

## 10. Hardening, trust boundary, footprint and tuning

### 10.1 Trust boundary

| cowlook trusts mailcow to | mailcow trusts cowlook with |
|---|---|
| say who the user is, with password, second factor and identity provider; decide which sender addresses are allowed | the **broker**: an administrator-wide API key and the OAuth2 client secret; the **server**: one app password per mailbox with a session |

The server is the process that parses hostile mail. If it is taken over, the attacker reaches the mailboxes that have a session or sign in meanwhile, but neither mailcow's administration nor any other mailbox (D-102; 10, 2.5). An operator who can read the secret files or the running memory can reach everything, as an administrator of mailcow can anyway.

### 10.2 Hardening checklist

1. Give the API key to nothing else, never enable "Skip IP check", and replace it at the least suspicion. Never place it in the server's secret directory; the server refuses to start if it finds it there (12, 6.1).
2. Keep secrets in files (D-68). mailcow's Docker API container shows the environment of **every** container of the host to mailcow's network, including those of cowlook's own project.
3. Allow outgoing traffic of the server only to mailcow's ports 443, 993, 465 and 4190, to DNS and, for remote images, to the Internet on 80 and 443 but not to private networks (D-47, D-51); of the broker only to mailcow's port 443 and DNS. Compose cannot express this; use the host firewall. The start-up summary prints both lists.
4. Never publish port 8480 on a public address. With recipe b every container of the host can reach it and could invent a client address; it still needs a session.
5. Encrypt the disk under `/opt/cowlook` and the database volume (D-50).
6. **Prefer a host of its own** if there is a choice. Postfix accepts mail from every container on the mailcow host without a password and with any sender (3.3). That is so today without cowlook, and cowlook never uses it, but whoever takes over a container there, cowlook's included, can send as anybody. A firewall cannot separate it, because the authenticated port accepts it as well. On another host the hole does not exist.
7. Close SOGo's web interface when nobody needs it any more (4.7).
8. If cowlook joins a Docker network with mailcow's containers, use a small one without `dockerapi` (3.1).

### 10.3 Footprint

Four more containers, two of them nearly idle (broker, daily dump): about 0.4 to 0.7 GiB of memory at small scale, estimated, on top of mailcow's 6 GiB. SOGo's memory is not freed. Disk is the resource to watch, because a full disk stops mailcow too: cowlook stops caching below a floor of free space (D-116), and sizes are in 12, section 7.10. WP-009 measures one large mailbox on the test server before the first release.

### 10.4 Tuning advice for mailcow

| Limit in mailcow | Default | When to act | How |
|---|---|---|---|
| IMAP sessions, whole server | 1,024 | cowlook's cap plus phones and desktop clients exceed about 70 % | `<mailcow>/data/conf/dovecot/extra.conf`, untracked: `service imap { process_limit = 2048 }`; restart Dovecot. Plan memory: one process per session, one login process more |
| SOGo workers | 20, shared with ActiveSync | cowlook reports slow calendar requests | First lower cowlook's request limit and polling. The number is in `sogo.conf`, a tracked file: a local change survives updates until mailcow changes the same lines. The operator's decision, never the installer's |
| PHP workers for interface, API and DAV checks | 50 | many calendar users (R1.2) | Each DAV request verifies the app password with a slow hash, estimated at 0.15 to 0.35 s of processor time, more if the user has several app passwords. A rough calculation for 300 users with open calendars gives one processor core. cowlook polls fast only while a calendar is visible (D-25); G4 measures and tries a fast pre-hashed value |
| Connections of mailcow's nginx | 1,024 per worker process, shared with the check of all mail logins | recipe b with more than about 200 open tabs | Change to recipe a |
| Connections per client address at Postfix | 50, not applied to a cowlook on the same host | large remote installations | cowlook's own limit is far below |

## 11. Which spike settles what

| Spike | Statements of this document |
|---|---|
| G1 | Both recipes, certificate name, redirect, closing of SOGo's interface, `update.sh`, removal; the address in the API refusal; a host firewall as mailcow's guide recommends; Docker without its user-land proxy, rootless, IPv6; ownership of volumes with the real image; links of 4.4 |
| G2 | Sign-in, lost authorisation after second-factor enrolment, "login as", both ways to end the mailcow session (4.5) |
| G3 | App passwords on four protocols; submission without authentication from the same host |
| G4 | Calendars over the public endpoint, processor cost per request, invitation mail, resources, global address book |
| G7 | Old script included in cowlook's, take-back by SOGo, out-of-office from a phone |
| G8 | Footprint and all numbers of 10.4 |

## 12. Acceptance criteria

1. A mailcow administrator who has never seen cowlook attaches it to a stock mailcow with `setup.sh` within 60 minutes, once with each recipe, and signs in. The manual way of 3.2 to 3.6 leads to the same files.
2. What changes in mailcow's directory depends on the recipe. Recipe a: nothing, `git status` shows no change and no file of cowlook exists there. Recipe b: one new, ignored file `data/conf/nginx/cowlook.conf` and one changed line in `mailcow.conf`. Redirect or closing of SOGo's interface: one more ignored file.
3. mailcow's updater runs without a question about cowlook; afterwards the connection check passes and an open browser tab continues without a new sign-in.
4. mailcow's nginx starts while cowlook is stopped.
5. With a wrong allow-list entry the connection check prints the address to enter.
6. With the redirect, signing in at mailcow ends in cowlook. `/SOGo/dav/`, ActiveSync and a long SOGo address behave as before. With 4.7 the long address leads to cowlook too, and DAV and ActiveSync still work.
7. A mailbox with "Direct forwarding to SOGo" switched off can use cowlook.
8. A phone synchronised through ActiveSync and one through CalDAV keep working during installation, use and removal, and (R1.2) show an event created in cowlook.
9. (R1.1) A user with SOGo filters keeps them running before and after confirming the take-over, and gets SOGo's script back as the active one with one action.
10. After removal by 3.7 no app password, application, key, file or certificate name of cowlook is left at mailcow.
11. Every function named in R05, section 2.6, has exactly one decision in section 6, and every *later* row that names SOGo as interim works there.
12. No secret appears in the environment of any container (`docker inspect`), and none of mailcow's secrets exists inside the server's container.
13. Signing out of cowlook ends the mailcow session where both host names share a registrable domain; an administrator who opens cowlook gets the explanation of 4.6, not a loop.

## 13. Open issues

| # | Issue | Handling here |
|---|---|---|
| 1 | Users lose out-of-office messages set on a phone once they take over rules (5.2). | Shown at take-over (Q37). |
| 2 | No central way to return all users to SOGo's scripts (9). | Documented. |
| 3 | The names `/SOGo/so/<mailbox>/…/view` for deep links and the sign-out form are not documented interfaces of mailcow. | Checked in the nightly test (8.3). |

## Appendix A. In-stack variant (on demand, not before R2)

cowlook's containers join mailcow's Compose project. Users who are signed in at mailcow arrive in cowlook without a confirmation. No read-write key and no temporary app password are needed; to check the state of a mailbox cowlook uses a read-only database account or a read-only API key (D-57). The price: the variant depends on internal interfaces of mailcow, shares the browser origin with mailcow's administration (D-07), and holds a credential that opens every mailbox, as SOGo does today. The files would be in `deploy/mailcow-in-stack`. The text below is the tested design, kept so that nobody has to find it again.

Additional interfaces of mailcow it relies on, all internal except the first two: `docker-compose.override.yml`; `data/hooks/dovecot/`; the session check `sogo-auth.php` on the loopback listener 65510; master login at Dovecot, its credential file and port 588 of Postfix; SOGo's trusted user header on port 20000; the tables behind the sender check. If one of them changes, sign-in, mail or calendar stop for every user.

### A.1 Compose override

`<mailcow>/docker-compose.override.yml` holds the services `cowlook-mailcow` and `cowlook-db-mailcow`. They equal the ones of 3.2 except: no published port; mailcow's resolver as `dns`; public address, trusted proxies and host name passed from `mailcow.conf`; the network `mailcow-network` with the static address `${IPV4_NETWORK:-172.22.1}.230`, so that others may trust exactly this one; the database only on an internal network of its own. The daily dump runs through labels for mailcow's scheduler (D-08).

### A.2 nginx include with the session bridge

Two files in `<mailcow>/data/conf/nginx/`, readable by root only, because the second contains the bridge secret. They fulfil the contract of 03, Appendix A, and passed its cases with stand-ins [T]. mailcow loads `site.*.custom`; the first file has no effect alone.

```nginx
# cowlook-proxy.custom : shared part
resolver 127.0.0.11 valid=10s ipv6=off;
set $cowlook_upstream cowlook-mailcow:8080;        # a variable: nginx starts while cowlook is down
set $cowlook_scheme $scheme;
if ($http_x_forwarded_proto = https) { set $cowlook_scheme https; }
set $cowlook_cookie "";                            # only cowlook's own cookie goes on
if ($http_cookie ~ "(?:^|;\s*)(__Secure-cowlook=[^;]*)") { set $cowlook_cookie $1; }
proxy_pass http://$cowlook_upstream;
proxy_http_version 1.1;
proxy_set_header Connection        "";
proxy_set_header Host              $http_host;
proxy_set_header X-Forwarded-Proto $cowlook_scheme;
proxy_set_header X-Forwarded-For   $remote_addr;
proxy_set_header Cookie            $cowlook_cookie;
proxy_buffering         off;
proxy_request_buffering off;
proxy_read_timeout      1h;
client_max_body_size    128m;
error_page 502 504 = @cowlook_down;
recursive_error_pages on;
add_header Strict-Transport-Security "max-age=31536000" always;   # and none of mailcow's headers
```

```nginx
# site.cowlook.custom : written by the installer. SECRET stands for the bridge secret.
location = /SOGo/so/ { return 302 /cowlook/; }     # likewise /SOGo, /SOGo/ and /SOGo/so
location = /cowlook  { return 302 /cowlook/; }

location ^~ /cowlook/_framework/ {                 # static files, unchecked; likewise _content/
    include /etc/nginx/conf.d/cowlook-proxy.custom;
    proxy_set_header X-Cowlook-Bridge "";
}
location ^~ /cowlook/ {
    auth_request /cowlook-bridge-verify;
    auth_request_set $cowlook_mailbox $upstream_http_x_user;
    error_page 401 403 = @cowlook_no_session;
    include /etc/nginx/conf.d/cowlook-proxy.custom;
    proxy_set_header X-Cowlook-Bridge "v1 SECRET verified $cowlook_mailbox";
}
location @cowlook_no_session {
    include /etc/nginx/conf.d/cowlook-proxy.custom;
    proxy_set_header X-Cowlook-Bridge "v1 SECRET none";
}
location = /cowlook-bridge-verify {
    internal;
    if ($cookie_MCSESSID = "") { return 403; }     # anonymous: do not start a PHP session
    proxy_pass http://127.0.0.1:65510/sogo-auth;
    proxy_pass_request_body off;
    client_max_body_size 0;                        # otherwise large uploads fail in the check
    proxy_set_header Content-Length "";
    proxy_set_header Host           $http_host;
    proxy_set_header X-Real-IP      $remote_addr;
    proxy_set_header X-Original-URI /cowlook/;     # neither a DAV nor an ActiveSync path
    proxy_set_header Authorization  "";
    proxy_set_header X-API-Key      "";
}
location @cowlook_down {
    default_type text/plain;
    add_header Retry-After 10 always;
    return 503 "cowlook is not available\n";
}
```

Observed [T]: a bridge header sent by the browser is replaced; the mailcow cookie never reaches cowlook; method and body survive both branches; a failing check gives 500 and forwards nothing; a request without a mailcow cookie does not call the check.

### A.3 Impersonation credential and trusted header

mailcow writes a master user with a new random password at every start of Dovecot. cowlook can read it from `<mailcow>/data/conf/sogo/sieve.creds` (fallback). The target is an own master user that Dovecot accepts only from cowlook's address: the installer places an executable script in `<mailcow>/data/hooks/dovecot/`, which mailcow runs after it has written its own file. The script appends one line if it is missing:

```
cowlook@cowlook.invalid:{SHA512-CRYPT}<hash>::::::allow_real_nets=172.22.1.230/32
```

- The script must always end with status 0, otherwise Dovecot does not start. It was run as a plain shell script only; everything else is G3.
- The name must **not** contain `@mailcow.local`, as mailcow's own master user does. Port 588 of mailcow's Postfix exempts such login names from the sender check. Whether Postfix sees the master part of the login name at all is open (G3); another name avoids the risk.

Towards SOGo cowlook sends SOGo's user header to `http://sogo:20000` (03, Appendix A). No set-up is needed.

### A.4 Installer and limits

The installer is a repeatable shell script that checks everything before it changes anything: root; tested mailcow version; `SKIP_SOGO=n`; address `.230` and path `/cowlook/` free; no foreign `docker-compose.override.yml` (otherwise it prints the fragment to merge). It then generates database password, bridge secret and master password, sets up the mailbox check (read-only database account, or a read-only API key whose allow-list holds only `172.22.1.230`), writes and validates the override, starts the services, places the Dovecot hook and restarts Dovecot once, writes the two nginx files and removes them again if `nginx -t` fails. The uninstaller runs the steps backwards. Neither edits `mailcow.conf` or a tracked file. mailcow's updater stops, pulls and restarts these services with its own; an invalid override stops the update before it begins.

- The bridge needs the sub-path on mailcow's host name, because mailcow's session cookie is bound to that name. With a host name of its own, an in-stack cowlook signs users in through OAuth2.
- Each call to cowlook's API costs one check in mailcow's PHP (50 workers shared with its interface); 03, Appendix A has a reduced mode.
- An open tab keeps the mailcow session alive, and deactivating a mailbox does not end it. cowlook applies its own limits and checks the mailbox itself (D-10).
- "Login as" reaches the bridge only from the SOGo button of mailcow's mailbox list and only with `ALLOW_ADMIN_EMAIL_LOGIN=y`.
- Extra: a one-off, read-only import of SOGo identities, signatures, filters and preferences (D-25).
- To be tested then: forged bridge headers have no effect; a failing session check never signs a user out; an upload of the maximum size passes; the uninstaller restores the state before the installation; both master users, trusted header and session check against the current mailcow.
