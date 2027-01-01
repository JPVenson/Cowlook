# cowlook

A webmail client for [mailcow](https://mailcow.email/) with the look and the comfort people know from Outlook on the web. It runs in its own containers beside mailcow and SOGo and changes nothing in mailcow's directory.

- **Mail** with search, categories, snooze, templates, undo and scheduled sending, S/MIME and OpenPGP
- **Sending from every address mailcow allows you**, typed into the From field
- **Rules and automatic replies** as Sieve filters on the server. Those from SOGo can be taken over, signatures too
- **Calendar, tasks and contacts** from SOGo, with invitations, reminders and sharing
- **More mailboxes** beside your own: other IMAP servers, another mailcow, Outlook.com

People sign in on mailcow's own page, second factor included. cowlook never sees their password.

> A young project: tried with a mailcow test server, not in daily use yet. The [releases](https://github.com/JPVenson/Cowlook/releases) say what is new.

## Install

**1. Set it up.** You need root on a host with Docker Compose, a DNS name for cowlook, and an administrator of mailcow.

```bash
docker run --rm -it --user 0 -v /opt/cowlook:/opt/cowlook ghcr.io/jpvenson/cowlook:0.0 setup
```

It makes the keys and passwords, asks for the names, says what to create in mailcow's administration, and writes everything to `/opt/cowlook`, `compose.yaml` included. Then it tries every connection, helps to correct what is wrong, and ends when all of them work. You can run it again at any time: it keeps what is there and checks again.

cowlook can also join a Docker network and reach mailcow's containers by their names, and each service can have a name and a port of its own: see the [guide](docs/guides/operator.md#over-a-docker-network-or-with-other-names-and-ports).

**2. Start it:**

```bash
cd /opt/cowlook && docker compose up -d --wait
```

**3. Pass `https://webmail.example.org` to port 8480.** The finished nginx block is in `proxy/cowlook.conf`. Open cowlook in a private window and sign in with a mailbox.

The image runs on amd64 and arm64. The tag `0.0` gets every correction: `docker compose pull && docker compose up -d`.

<details>
<summary>By hand, with a small compose file</summary>

**1. Create `/opt/cowlook/compose.yaml`:**

```yaml
services:
  cowlook:
    image: ghcr.io/jpvenson/cowlook:0.0
    restart: always
    depends_on: [cowlook-db, cowlook-broker]
    ports: ["127.0.0.1:8480:8080"]            # for your reverse proxy
    # extra_hosts: ["mail.example.org:host-gateway"]   # here and below, if mailcow is on this host
    volumes:
      - ./config:/opt/cowlook/config:ro
      - ./secrets/server:/opt/cowlook/secrets:ro
      - ./keys:/opt/cowlook/keys
      - ./data:/opt/cowlook/data

  cowlook-broker:                             # the only one with mailcow's API key
    image: ghcr.io/jpvenson/cowlook:0.0
    restart: always
    command: ["broker"]
    volumes:
      - ./config:/opt/cowlook/config:ro
      - ./secrets/broker:/opt/cowlook/secrets:ro
      - ./broker:/opt/cowlook/broker

  cowlook-db:
    image: postgres:18
    restart: always
    environment:
      POSTGRES_USER: cowlook
      POSTGRES_PASSWORD_FILE: /run/db.password
    volumes:
      - db:/var/lib/postgresql
      - ./secrets/server/db.password:/run/db.password:ro

volumes:
  db:

networks:
  default:
    ipam: { config: [{ subnet: 172.30.0.0/24 }] }      # its gateway is the trusted proxy below
```

**2. Create `/opt/cowlook/config/cowlook.json`:**

```json
{
  "Cowlook": {
    "Hosting": { "PublicUrl": "https://webmail.example.org/", "TrustedProxies": [ "172.30.0.1" ] },
    "BackEnds": {
      "mailcow": { "Type": "mailcow", "Hostname": "mail.example.org", "OAuth2": { "ClientId": "from step 3" } }
    }
  }
}
```

**3. In mailcow's administration** create an OAuth2 app with the redirect address `https://webmail.example.org/auth/oauth/mailcow/callback`, and a read-write API key that allows the address of this host. Then, as root in `/opt/cowlook`:

```bash
mkdir -p secrets/server secrets/broker keys data broker
openssl rand -hex 32 > secrets/server/db.password
openssl rand -hex 32 | tee secrets/server/broker.token > secrets/broker/broker.token
nano secrets/broker/mailcow-oauth.secret      # the client secret of the OAuth2 app
nano secrets/broker/mailcow-api.key           # the API key
chown -R 1654:1654 secrets keys data broker && chmod -R go= secrets keys data broker
chown 999 secrets/server/db.password && chmod g+r secrets/server/db.password      # the database reads it too
```

**4. Check and start:**

```bash
docker compose run --rm cowlook-broker check-config --broker --probe
docker compose up -d
```

</details>

<details>
<summary>Build the image yourself</summary>

This needs the .NET SDK 11.0.100 and Docker with the containerd image store. The image is then called as you name it here, `registry.example.org/cowlook:0.1`.

```bash
dotnet restore Cowlook.slnx --locked-mode
COWLOOK_TEST_PLATFORMS=linux/amd64 scripts/release.sh 0.1.0 registry.example.org/cowlook
```

</details>

## More

[Operator guide](docs/guides/operator.md) · [User guide](docs/guides/user.md) · [Development](docs/coding/03-development-environment.md) · [All documents](docs/README.md)
