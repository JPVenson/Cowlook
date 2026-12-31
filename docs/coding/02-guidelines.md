# Coding guidelines

> cowlook | coding | 2026-12-27 | status: draft v2, after the independent review

## 1. C# in general

- .NET 11, latest C#, nullable enabled, warnings are errors, analysers at the recommended level. One
  `Directory.Build.props` and central package versions with lock files.
- File-scoped namespaces, one public type per file, `sealed` by default, records for data,
  `required` over constructor noise. No regions, no `dynamic`, no service locator.
- Async all the way with a `CancellationToken` as last parameter. No `async void`, no `.Result`.
  Exception: a running IMAP command is never cancelled (D-15); drop the result instead.
- Time: inject `TimeProvider`. Domain dates and zones use the four kinds of time from
  `../architecture/09-calendar-and-contacts.md`; `DateTime` does not appear in contracts.
- Ids are strongly typed records around a UUID in server code and `Guid` in contracts. An id a client makes is a UUID of version 7
  and carries `[NewId]` in its contract.
- Logging through source-generated messages with event ids. Never log secrets, subjects, bodies or
  full recipient lists.
- Expected failures are results or typed exceptions mapped to the error catalogue in
  `../architecture/05-unified-api.md`; never leak library exceptions through an endpoint.

## 2. Server

- Controllers, one per resource, derived from `ApiControllerBase` (D-126). An action binds its model, calls one service
  and chooses the status. It contains no try/catch, no body parsing and no query.
- Validation attributes sit on the **parameters** of a contract record. MVC refuses them on its properties.
- Services hold the rules and decide what is one transaction (`IUnitOfWork`). Repositories hold the queries, take a scope
  as their first argument and return DTOs. Neither a context nor an entity leaves `Cowlook.Persistence`.
- Every group is under `/api/v1` with authorisation and the request filter of D-49. Only sending carries an operation
  id with a stored outcome; other writes are safe to repeat or use a version check (D-107).
- One owner per account and per connection: work is sent to the owner as a message, results come back
  as snapshots. No locks around MailKit objects, and none of them leaves the IMAP provider.
- A database transaction starts with the change counter (D-20) and contains data and checkpoint
  together. No network call inside a transaction.
- EF Core for reads and simple writes, set-based SQL for synchronisation batches. Every query on
  account data starts from the scoped repository.
- Background loops are supervised: catch, record, back off, continue. An exception never ends the host.

## 3. Client

- Services and repositories live in `Cowlook.Client.Core` without Razor and are tested on the server runtime (14, section 2).
- Components take parameters and callbacks, use services, and contain no HTTP code. Every component has a `.razor.cs` file.
- C# component names carry no prefix; CSS variables (`--cl-*`), classes (`cl-*`) and data attributes
  (`data-cl-*`) do (D-92).
- Every control that does something carries the id of its command as `data-cl-command`. A button without one is a review finding. (D-37 wants a registry
  behind the ids; it does not exist yet.)
- Render hot paths as plain HTML with stable `@key`s. No component per table cell or time slot. A row that looks the same is not
  drawn again (`TaskLine`, `EventBlock`).
- Menus are `Menu` or `ContextMenu`, questions go through `ShellContext`. Nobody positions a list by hand.
- JavaScript only as a plain module beside its component, called through `Services/ScriptModule`; no build step, vendored engines with
  version and checksum. No high-frequency calls into .NET.
- Optimistic change, then reconcile with the confirmed answer, then undo toast. Never leave a guess
  on screen after an error.

## 4. Styles

- CSS in `wwwroot` with the `--cl-*` variables of `app.css`; no literal colours, sizes in the density variables, logical properties
  instead of left and right. SCSS follows if the design system asks for it (`../plan/08-autonomous-decisions.md`, row 23).
- Check both themes and forced colours for each new component.

## 5. Tests

- xUnit v3. Names read as sentences: `Typed_address_outside_the_grant_is_refused`.
- Fast tests need no container. Integration tests start PostgreSQL and a mail server with
  Testcontainers; tests against a real mailcow skip themselves when it is not there (`03-development-environment.md`, section 3).
- Parsers get a corpus and a fuzz target. Corpora live on the share, small anonymised samples in the
  repository.
- Never use real mail of real people in the repository.

## 6. Commits

- Small commits in the imperative with the work-package id: `WP-203 Window the message list`.
- Work on branches; the main branch always builds.
- **From one release to the next everything is carried over** (owner, 2026-12-30). That is every tag `v1.2.3`, the first one being v0.0.2:
  its migrations stay as they are, its configuration keys, stored formats and files of an installation are still understood or are
  converted, and nobody has to do more than section 4 of `../guides/operator.md` says. Between two commits none of this counts. What came
  after the last tag may be changed, merged or taken out again. `scripts/upgrade-test.sh` tries it with every build.
- The repository exists since 2026-12-27, locally and without a remote. Commits are signed. No secret goes into it: the
  devcontainer takes `GATEWAY_API_KEY` from the environment of the host.
