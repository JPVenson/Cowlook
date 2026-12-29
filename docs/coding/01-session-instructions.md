# Instructions for coding sessions

> cowlook | coding | 2026-12-27 | status: draft v2, after the independent review

Read this at the start of every coding session, human or agent. It is short on purpose; follow the
links when a task touches the subject.

## 1. Before writing code

1. Find the work package in `../plan/02-work-packages.md`. No package, no code: add or amend one first.
2. Read `../plan/00-r1-core.md` first: it says what belongs to the first release. Then the sections of the detailed
   documents your package names. If they disagree, `../architecture/00-decisions.md` wins, its section K above all.
   Ignore everything marked "after R1", R2, R3 or in-stack.
3. If the package depends on a spike (G1 to G13) without a result in `../plan/03-spikes.md`, run the
   spike first. Do not build on behaviour marked "unverified".
4. If something is missing or contradictory, write down the smallest sensible choice in the package,
   mark it *Proposed*, and carry on. Ask the owner only about the topics in
   `../plan/06-open-questions.md` or when a choice is hard to undo.

## 2. Where things go

| What | Where |
|---|---|
| Source code, tests, deployment files, scripts | the repository (`/workspaces/cowlook`) |
| Documentation, plans, decisions, coding instructions | `docs/` in the repository, changed together with the code. Comments in the code name documents relative to it, for example `architecture/09` |
| Temporary files, downloads, mail and calendar corpora, large test data | `/home/vscode/cowlook` (network share), never `/tmp` and never the repository |
| Development configuration and run-time data | `/opt/cowlook` |

The share is slow and has no symbolic links or Unix permissions. Build output may stay in the
repository's `bin` and `obj`. The mailcow test server needs a real file system, so it lives in a
disk image on the share (`coding/03`, section 2a).

## 3. Rules that are never bent

1. **The browser gets no mail credential**: not in a claim, a header, a URL, a log line or an error.
2. **Sender markup never enters the application's DOM** outside the mail frame, and never without the
   rendering pipeline. `MarkupString` is forbidden outside the frame component.
3. **Every server query is scoped to the account of the session.** Ids from a request are looked up
   inside that scope, never globally. Each new endpoint gets an isolation test.
4. **The key for mailcow's administration exists only in the broker process.** No code of the server reads it, and the
   broker acts only for a mailbox that has just signed in or has a current grant.
5. **A send with an unknown outcome is never repeated automatically.**
6. **No outbound request to an address a user or sender can influence** except through the hardened
   client.
7. **No code from the reference projects** under `/home/vscode/cowlook/research` (D-52). Learn the
   behaviour, close the file, write your own.
8. **No Microsoft names, logos, fonts or artwork** in the product.
9. **Nothing in mailcow's directory is edited** except the optional files named in
   `../architecture/02-mailcow-integration.md`.

## 4. Working style

- Small vertical slices: contract, server, client, tests, in one change.
- Tests first for pure logic: Sieve parsing, iCalendar patching, recurrence, layout, sanitising,
  identity selection, sender validation.
- Contracts change by addition. A breaking change needs a decision entry.
- A new package needs a permissive licence, an exact version and a line in the dependency table.
- Behaviour that differs between servers becomes a capability flag, not an `if` on the server type.
- Every user-visible string is a resource, in English and German.
- Every list whose length depends on mailbox content is windowed.

## 5. Definition of done

1. The acceptance criteria of the work package are covered by tests that fail without the change.
2. `dotnet build -warnaserror` and all fast tests pass; integration tests pass when the change touches a
   provider, the store or an endpoint.
3. The feature works in the browser, in light and dark theme, by keyboard, and in the empty, loading
   and error states.
4. New configuration keys, endpoints or tables are recorded in their owning document (05, 06, 12).
5. Documents that became wrong are corrected in the same session.
6. The package is marked done in `../plan/02-work-packages.md`, with the hours it took and deviations noted.
