# Development environment

> cowlook | coding | 2026-12-28 | status: describes the scripts and tests of the repository

## 1. Run the application

In the devcontainer, work in `/workspaces/cowlook`. Use the installed .NET SDK 11.0.100.
`global.json` names exactly this one, because the lock files hold packages that change with every patch of the SDK.
Raise it in one change: the version in `global.json` and in `.devcontainer/devcontainer.json`, then
`dotnet restore Cowlook.slnx --force-evaluate` for the lock files, then rebuild the devcontainer.
Documentation is in `docs/`. Keep large test files, corpora and screenshots under
`/home/vscode/cowlook`. Keep NuGet, Docker volumes and normal bin/obj output on local disk.
The shared compiler stays disabled.

```bash
scripts/dev-services.sh start   # PostgreSQL, Dovecot, Postfix, Radicale; the devcontainer already runs it at startup
scripts/dev-services.sh seed    # twelve letters for alice@example.test, or for the address you name
scripts/test.sh
dotnet run --project src/Cowlook.Server --configuration Release --no-build --no-restore
```

The server needs the local PostgreSQL. It creates and updates its tables at start. `dev-services.sh start` writes the
disposable password to `/opt/cowlook/secrets/db.password` if the file is missing. Without database the server waits for a
minute and exits with code 69. It also exits with 69 while another server uses the same database.
The keys that protect cookies are in `/opt/cowlook/keys`. `COWLOOK_ROOT_DIRECTORY` moves the whole directory elsewhere, for the
script and for the server alike.

Open [localhost on port 5000](http://localhost:5000/) through port forwarding and sign in as `alice@example.test` or `bob@example.test`
with the password `cowlook-dev-only`. This is the plain mail server of section 2: reading, writing, sending, rules and the outbox work as with
mailcow, and so do calendars, tasks and contacts at Radicale; sign-in and app passwords do not. Who may send as whom is fixed: everybody as themselves, `wildcard@dev.test` as everybody in its domain.

`seed` puts the letters of `deploy/dev/letters` into the mailbox and leaves out those that are there. They cover a conversation over two folders, a
newsletter with remote pictures, an invitation, a letter with a forged link, German text, an inline picture, attachments, old mail and spam. The header
`X-Seed-Folder` of a letter names its folder and `X-Seed-Time` its age in days and its time.

To forget everything, stop the server, drop the schemas `core`, `auth`, `cache` and `audit` and the table `__EFMigrationsHistory` in the database `cowlook`,
and delete `data/cache/messages`, `data/files` and `data/spool` below the root directory. **After migrations were put together or removed this is necessary** (section 3). Mail stays in the
mail server until `scripts/dev-services.sh reset`. Keep the server private to your development machine.

To try calendars from elsewhere (09, 12.1), add the calendars of the other person: address `http://localhost:5232/`, user name `bob@example.test`, the same password. That person has to have signed in once,
because only then a calendar exists. In Development the machine itself is an allowed address, elsewhere it is not.

To try mailboxes of another server (03, 10.2), choose "Add a mailbox" in the settings of your account. In Development the light server is offered a second time as "Neighbour" (`appsettings.Development.json`): address `bob@example.test`, the same password.

In VS Code, F5 builds the server in Debug, starts it with a debugger and opens the browser (`.vscode/launch.json`). Stop a server that already
runs first: both would need port 5000 and the same database. Ctrl+Shift+B builds the solution, and "Tasks: Run Task" offers the tests and the
services. Breakpoints work in the server only: for the client the server would have to offer the debug proxy of Blazor, which it does not.

To run a second server beside the first, give it another port, database and root directory: `ASPNETCORE_URLS`,
`Cowlook__Storage__Database__ConnectionString` and `COWLOOK_ROOT_DIRECTORY` with a copy of `secrets/db.password` in it.

Sign-in posts require the configured origin. If the forwarded browser origin changes, set
`Cowlook__Hosting__PublicUrl` to that exact origin before launch. Production requires HTTPS and a mailcow back end in the configuration.
No real mailbox credentials, production keys or real messages belong in this set-up.

## 2. Run the protocol fixtures

The devcontainer calls `scripts/dev-services.sh start` at startup. Its hook tolerates failure.
Run the command directly to see Docker errors. The application uses all of them but pgAdmin.

```bash
scripts/dev-services.sh start
scripts/dev-services.sh status
scripts/dev-services.sh test
```

The script waits for Docker and container health. It creates missing databases and initialises
seed mailboxes once. Data lives in project Docker volumes. Repeating start preserves it.
Use `scripts/dev-services.sh logs` to inspect recent output, `stop` to pause the services and
`start` to resume. After editing a fixture image, run `docker compose -f deploy/dev/compose.yaml build`
and then start. The destructive `reset` command requires typing DELETE.

| Loopback port | Service | Details |
|---|---|---|
| 5000 | cowlook | The development server, not a container |
| 5432 | PostgreSQL 18.7 | Databases cowlook and cowlook_test. User cowlook. Disposable development superuser. |
| 8081 | pgAdmin 9.11 | Preloaded connection to postgres. Local desktop mode. |
| 1143, 14190 | Dovecot | IMAP and ManageSieve. Bob can read Alice's shared inbox. |
| 3025 | Postfix | Authenticated submission to the local test mailboxes through LMTP. External relay disabled. |
| 5232 | Radicale | CalDAV and CardDAV with Basic authentication. |

Use the synthetic identities `alice@example.test`, `bob@example.test` and `wildcard@dev.test`.
The disposable password for these services and PostgreSQL is `cowlook-dev-only`. The light stack
uses plaintext protocols on loopback. Keep its ports private. No configuration file or production
secret is generated, only the password file of the disposable database. The smoke check exercises PostgreSQL, pgAdmin, DAV discovery, Sieve capabilities,
read-only sharing, sender rejection and local delivery. It deletes only its own test messages.
This stack cannot establish mailcow OAuth, app passwords, sender policy, SOGo or Sieve chaining. It has no `sendmail`, so automatic replies and
redirects of filters are not sent. Radicale sends no invitations, so nobody can be invited there. The mailboxes have a quota of 1 GiB. `/status` of the server answers `ok` or `degraded`; there is no `/health` any more.

**Radicale under load.** `deploy/dev/radicale/start-radicale` changes two things about waiting, because a run of all tests asks from everywhere at once:

- Any number of readers share the lock of its storage, and a writer waits until nobody reads. With ten readers that did not happen once in 15 s, and
  now and then a test that wrote something ended after 30 s without an answer. Readers who come later now wait behind a writer.
- It closes the connection after every answer, and Python lets only five new ones wait. About 300 attempts to connect were dropped in a run
  (`ListenOverflows` in `/proc/net/netstat` of the container). The queue has 1024 places now.

A development container from before gets it with `docker compose --project-name cowlook-dev --file deploy/dev/compose.yaml up --detach --build radicale`;
it works without. SOGo is not concerned.

**The limit of 128 watched mailboxes.** The kernel lets one user watch at most 128 mailboxes at a time (`fs.inotify.max_user_instances`), and all
containers of the machine share the number. Beyond it Dovecot looks for new mail by itself, but only every 30 seconds, so live updates seem to
hang. The Dovecot of the integration tests looks every second for that reason (`mailbox_idle_check_interval`). If a development server is slow to show new
mail, look for test containers or servers that still run.

## 2a. Run the mailcow test server

A complete, disposable mailcow (WP-004, spike G1). It answers what the light stack cannot: sign-in, app passwords, sender
permissions, SOGo, filter chaining.

```bash
scripts/mailcow-rig.sh up       # first start: about three minutes and 5 GB, to the share
scripts/mailcow-rig.sh seed     # test people and permissions
scripts/mailcow-rig.sh fill     # 50,000 messages for large@rig.test, a few seconds
scripts/mailcow-rig.sh update   # mailcow's own updater
scripts/mailcow-rig.sh status
scripts/mailcow-rig.sh exec docker compose logs --tail 50 sogo-mailcow
scripts/mailcow-rig.sh down     # frees the memory, keeps everything
```

**Where it lives.** mailcow needs symbolic links, owners and permissions, which the CIFS share does not have. Everything large lies
in one file on the share, `/home/vscode/cowlook/mailcow-rig/rig.ext4` (40 GB at most), which holds an ext4 file system and is
mounted at `/mnt/mailcow-rig`. A container with a Docker daemon of its own works in it, so mailcow's images, volumes, networks
and firewall rules never touch those of this machine. The local disk holds only the image of that container, about 400 MB.
Write barriers are off: a power failure or a lost share can destroy the rig, and in return databases are a hundred times
faster. `reset` and `up` make a new one.

**Addresses.** `mail.rig.test` and `webmail.rig.test` point to 127.0.0.2 (the script writes `/etc/hosts`), with the real ports
25, 80, 143, 443, 465, 587, 993 and 4190. Nobody outside this machine reaches them. The certificate comes from the rig's own
authority, `/mnt/mailcow-rig/opt/rig-ca/ca.pem`. Connections to port 25 outside are blocked, so test mail cannot leave. Names
are resolved through the resolver of this machine and without DNSSEC, because the network blocks direct queries.

| Person (`@rig.test`) | For |
|---|---|
| `plain` | no particular permission |
| `tfa` | second factor, TOTP secret `JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP` |
| `force` | has to change the password at the next sign-in |
| `nosogo` | switch "Direct forwarding to SOGo" off |
| `alias` | owns `office@rig.test` and may send as it |
| `domain`, `any` | may send as any address of the domain; as any address at all |
| `catchall` | receives everything for `second.test` |
| `large` | 50,000 generated messages after `scripts/mailcow-rig.sh fill` |

All passwords are `rig-only-Passw0rd`. The administrator is `admin` with `moohoo`. The key `rig-rig-rig-rig-rig` opens the
administration API for the scripts of the rig. Nothing of this is a secret, and no real data belongs there. A mailbox from an
identity provider is missing: it needs a Keycloak.

How the tests use this server is in section 3.

## 3. Check the build and configuration

`scripts/test.sh` restores locked dependencies, builds Release with warnings as errors, runs all xUnit v3 tests
on Microsoft.Testing.Platform, then checks configuration exit codes.

| Project below `tests` | Needs | Tests |
|---|---|---|
| `Cowlook.Tests` | .NET | rules without a store, configuration, client services, layout of the calendar, architecture |
| `Cowlook.Rendering.Tests` | .NET | the hostile collection, budgets, building messages, changed samples; about 20 seconds |
| `Cowlook.Providers.Sieve.Tests` | .NET | rules, script and protocol |
| `Cowlook.Providers.Dav.Tests` | .NET; Radicale (5232) and the rig for some | recurrence, zones, editing, protocol. `--filter-not-trait Category=Server` leaves out those that need a server |
| `Cowlook.Providers.Sieve.Integration.Tests` | the light Dovecot (14190), the rig | the filters on real servers |
| `Cowlook.Integration.Tests` | Docker | store, API, mail, sending, rules, calendars, tasks, contacts, clean-up, operator's commands and a restored backup. It starts a PostgreSQL, a Dovecot and a Radicale of its own and never touches the development database |

```bash
dotnet test --project tests/Cowlook.Tests             # fast
dotnet test --project tests/Cowlook.Integration.Tests  # needs Docker
dotnet test --project tests/Cowlook.Integration.Tests -- --filter-class Cowlook.Integration.Tests.ComposeTests
```

**Test servers of the integration tests.** `CowlookServer` is one server for the whole assembly; tests stay apart by signing in as people they invent.
`MailServer` is the Dovecot, where every address exists. `FakeSubmission` takes mail for sending and misbehaves by the domain of the recipient.
`FakeMailcow` stands for the pages and the API of mailcow. `DavServer` is a Radicale in a container of its own (`cowlook-integration-dav-*`), where every address exists too.
The Dovecot does not wait for the disk, which makes the suite fast. A server from `StartAnother` has a database and a directory of its own; one in Production answers only to the host `mail.example`.

**One at a time.** Whoever works beside others on this machine runs the integration tests, a browser journey and everything else of more than 20 seconds under one common lock: `flock -w 600 <lock file> <command>`. Two suites at once make both slow and their results wrong.
A server started from such a shell must not inherit the lock (`flock -o`), or it holds everybody up for as long as it runs. The fast tests and the libraries need no lock.

**Tests with the real mailcow.** Those for Sieve and DAV use the rig whenever it runs and skip themselves otherwise. `RigTests` of the integration tests run
only if you ask for them. They start a broker as a process of its own, sign people in through mailcow's pages, read their mail server and filters with the app
password they get, and send with a typed address. They wait at the end until their app passwords are deleted: mailcow tries every app password of a mailbox with every request, about 0.17 s each, so the ones a killed run leaves behind slow everything down. Delete them in mailcow. Run them after every `update` of the rig:

```bash
COWLOOK_RIG=1 dotnet test --project tests/Cowlook.Integration.Tests -- --filter-class Cowlook.Integration.Tests.RigTests
```

A change of the API shows as a difference to `src/Cowlook.Contracts/openapi.v1.json`. If it is intended, write the new
document and review the diff:

```bash
COWLOOK_UPDATE_SNAPSHOTS=1 dotnet test --project tests/Cowlook.Integration.Tests
```

A run that was killed can leave its containers behind. `docker ps --filter name=cowlook-integration` shows them.
Tests must not depend on the wall clock: on 2026-12-27 the clock of this WSL machine stepped back by two seconds every
30 seconds. Use `TestClock` where order or duration matters.

To change a table, edit the entity and its configuration class and add a migration. **A migration that a release contains is never changed or
removed**, because installations have run it. `git ls-tree --name-only v0.0.2 src/Cowlook.Persistence/Migrations/` lists those of a tag.

```bash
dotnet tool restore
dotnet ef migrations add <Name> --project src/Cowlook.Persistence --startup-project src/Cowlook.Persistence
```

What EF Core cannot express is written into the migration by hand, as `HandWrittenIndexes` is; without it `The_migrations_create_exactly_the_model`
fails. Read the result before committing. Before a release, migrations that came after the last tag may be put together into one: remove them
with `dotnet ef migrations remove`, add one, and empty your development database (section 1). When two branches have changed the model, take
the migrations of the one that was merged first, and make that of the other anew.

`scripts/upgrade-test.sh <image>` installs the last release with its files from GitHub, fills the tables only cowlook has, and upgrades it to
the image. A new durable table gets a line in `scripts/upgrade-test.sql` as soon as a release has it. `scripts/release.sh` runs this before
anything is published, and every build runs that script without publishing (section 5).

The following command validates configuration without opening a listener.

```bash
dotnet run --project src/Cowlook.Server --configuration Release --no-build -- check-config
```

Append `--config /absolute/path/to/cowlook.json` to use a specific installation file, `--print` to see every key with value
and source, `--strict` to fail on warnings, `--broker` to check for the broker. See
[what has an effect today](../architecture/12-configuration-and-operations.md).

## 4. Check the browser

The journey is `tests/browser/smoke.cjs`: list, conversation, pictures, search, writing and sending, calendar, tasks, flagged messages, people, categories and snooze, every setting of the list and the reading pane, dark, German,
and 360 px width. Every state it photographs is checked with the rules of WCAG 2.2 AA a program can check (axe-core). It needs the development server on port 5000. The mailbox is that of alice, and the script fills it before.
It deletes what it sends and resets the settings of alice. `COWLOOK_URL`, `COWLOOK_ADDRESS` and `COWLOOK_PASSWORD` name another server or person.

```bash
BROWSERS=chromium,firefox,webkit scripts/browser-test.sh
```

After the journey `tests/browser/hostile.cjs` opens every letter of `tests/browser/hostile-markup.json` in the mailbox of bob, or of
`COWLOOK_HOSTILE_ADDRESS`: as the server cleans it, and the letter itself behind the sandbox and behind the content policy alone. An attack that runs or asks a
foreign server fails the build. The C# tests of `Cowlook.Rendering.Tests` read the same file, so a new attack is one line there. `STEPS` names single
steps of the journey, separated by commas, and `STEPS="hostile mail"` runs only the attacks.

With no BROWSERS variable, only Chromium runs. Docker supplies Playwright 1.66.1 and the browser
engines. No host Node.js is needed. Screenshots go to `/home/vscode/cowlook/testdata/browser`.
Use COWLOOK_BROWSER_OUTPUT to override the path in CI. WebKit on Linux covers engine behaviour.
On GitHub each browser has a job, and with it a mailbox, of its own. A job that fails keeps its pictures for seven days.
That machine is slow: a check that reads what follows a click goes through `eventually`, which repeats it until it is right.
Real Safari still needs testing under [G12](../plan/03-spikes.md). On a busy machine Firefox has failed in steps of mail and passed when it was alone; the cause is not known.

**The pictures of the readme** are in `docs/images`. After a change of what they show, build in Release and take them anew with
`scripts/screenshots.sh`, or some of them with `ONLY=search,rules`. It fills mailboxes of its own with letters of an invented company
(`tests/browser/screenshots.cjs`) and touches none of the development services. Never photograph a real mailbox.

## 5. Check production images

**Every build makes a release on trial:** `scripts/release.sh 9999.0.0-trial ghcr.io/owner/cowlook` without `--push`. It builds and starts both images, installs
the result as an operator does (`scripts/install-test.sh`), and upgrades the last release to it. So what would stop a release is known before there
is a tag. The machines of GitHub have two Dockers: root uses the one of the system, and the
user the one the workflow starts. They share their images, because both use the containerd of the system, but not their networks and containers. So a script
that needs root does everything with `sudo docker`.

After locked restore, `scripts/ci-image.sh` uses the .NET SDK to publish both Linux architectures
into the local Docker image store, check the 4.5 MiB static startup budget and start each image against a
temporary PostgreSQL. It uses Git metadata
or the GITHUB_SHA and SOURCE_DATE_EPOCH variables. The script requires a multi-platform containerd
store and an ARM64-capable runner or registered emulator. CI sets up QEMU. The local x64 devcontainer
has no registered ARM64 interpreter, so local ARM64 health was verified separately under user-mode
QEMU, on 2026-12-27 with the database: it migrated, took the lock and served the login page. No image was uploaded. The images were not built again since mail,
sending and rules were added.
