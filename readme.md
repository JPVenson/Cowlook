# cowlook

A webmail client for [mailcow](https://mailcow.email/) with the look and the comfort people know from Outlook on the web. It runs in its own containers beside your mailcow, SOGo included, and changes nothing in mailcow's directory.

> **Status:** in development. It has been tried with a mailcow test server, but there is no release and no published image yet, so you build the image yourself.

## What it does

- **Mail:** conversations, search, categories, snooze, templates, undo and scheduled sending, signatures, S/MIME and OpenPGP
- **Sending from any address mailcow allows you**, typed into the From field: aliases, catch-all and domain-wide permissions
- **Rules, automatic replies and forwarding**, stored as Sieve filters on the server
- **Calendar, tasks and contacts** from SOGo, with invitations, reminders and sharing; phones stay in step
- **More mailboxes beside your own:** other IMAP servers, another mailcow, and Outlook.com (not yet tried with the real service)
- English and German, light and dark, usable by keyboard and on a phone

## How it fits beside mailcow

| Container | Task |
|---|---|
| `cowlook` | the web application; reads and sends over mailcow's IMAP, SMTP, ManageSieve and SOGo's CalDAV |
| `cowlook-broker` | the only one that holds mailcow's API key; makes one app password for each person who signs in |
| `cowlook-db`, `cowlook-backup` | its own PostgreSQL, and a daily backup of what only cowlook has |

People sign in on mailcow's own page, second factor included, so cowlook never sees their password. Mail, calendars and contacts stay in mailcow.

## Install

You need a host with Docker and Compose (the mailcow host or another one, 20 GB free), a DNS name such as `webmail.example.org`, root, and an administrator of mailcow. To build you also need the .NET 11 SDK, and Docker with the containerd image store.

**1. Build the image and the installation files.** `registry.example.org/cowlook` is a name of your choice.

```bash
dotnet restore Cowlook.slnx --locked-mode
COWLOOK_TEST_PLATFORMS=linux/amd64 scripts/release.sh 0.1.0 registry.example.org/cowlook
```

This also makes a trial installation, which asks for `sudo`, and publishes nothing. If cowlook will run on another host, `docker push registry.example.org/cowlook:0.1` to a registry it can reach and copy the archive there.

**2. Unpack and set up.**

```bash
sudo tar -xzf artifacts/release/cowlook-0.1.0.tar.gz -C /opt
cd /opt/cowlook
sudo ./setup.sh
```

`setup.sh` finds your mailcow and asks for the names. It then tells you what to create in mailcow's administration, an **OAuth2 app** and a **read-write API key**, asks for both, checks every connection and starts cowlook. You can run it again at any time; it keeps what is there.

**3. Connect your reverse proxy.** The finished server block is in `proxy/cowlook.conf`, for your own nginx or for mailcow's.

**4. Open `https://webmail.example.org` in a private window** and sign in with a mailbox, not as mailcow's administrator.

After an update of mailcow, run `sudo ./setup.sh --check`. The [operator guide](docs/guides/operator.md) covers backup, updates, more mail servers, troubleshooting and removal.

## Develop

Open the repository in its dev container, which starts a small mail server, a calendar server and PostgreSQL. Then:

```bash
scripts/dev-services.sh seed     # some letters for alice@example.test
scripts/test.sh                  # builds and runs all tests
dotnet run --project src/Cowlook.Server --configuration Release --no-build --no-restore
```

Open <http://localhost:5000> and sign in as `alice@example.test` with the password `cowlook-dev-only`.

## Documentation

[Operator guide](docs/guides/operator.md) · [User guide](docs/guides/user.md) · [Overview of all documents](docs/README.md) · [Development environment](docs/coding/03-development-environment.md) · [Decisions](docs/architecture/00-decisions.md)
