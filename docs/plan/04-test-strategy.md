# 04 - Test strategy

> cowlook | plan | 2026-12-27 | status: draft v2, after the independent review

## 1. Levels

| Level | Scope | Tools | When |
|---|---|---|---|
| Unit | pure logic, stores, parsers, algorithms | xUnit v3 | every build |
| Component | Razor components without a browser | bUnit | every build |
| Contract | JSON shapes, OpenAPI document, error catalogue against a stored baseline | xUnit, snapshot files | every build |
| Architecture | project references (D-63), forbidden types such as `MarkupString` outside the frame | reflection tests | every build |
| Integration | store with PostgreSQL; providers against the light mail stack; endpoints in-process | Testcontainers, `WebApplicationFactory` | every merge |
| mailcow | sign-in, app passwords, sender permissions, Sieve chaining, SOGo calendars | the G1 rig | nightly and before a release |
| End to end | main journeys in Chromium, a smoke set in Firefox and WebKit | Playwright | every merge (smoke), nightly (all) |
| Visual | shell, list, reading pane, compose, calendar in both themes, compared with the approved mock-ups | Playwright screenshots | nightly |
| Performance | first load size, time to list, scroll, calendar layout, first synchronisation | budgets that fail the build | size every build, rest nightly |
| Security | hostile-mail corpus, isolation, outbound client, headers | see section 3 | every merge |

## 2. Fixture suites to write before the code they protect

| Suite | Protects | Content |
|---|---|---|
| Time and recurrence | calendar | series with exceptions, daylight-saving changes, all-day and floating times, zones Berlin, New York, Lord Howe, Kathmandu, Apia |
| Event layout | calendar surface | overlap clusters, very short events, events across midnight |
| Filter script | rules | everything cowlook writes is read back unchanged; damaged and foreign scripts are recognised and left alone |
| iCalendar patching | calendar | resources of several producers; untouched lines stay byte-identical |
| Sender validation and reply identity | sending | every permission kind against every address kind; delivery to alias, catch-all, plus-address |
| Synchronisation | mail store | scripted server histories: moves, expunges, folder rebuilt, connection lost at every step |
| Rendering | security | see below |

## 3. Security tests

1. **Rendering:** a corpus of script, style, link, form, vector-graphic and parser-difference attacks. In
   a real browser, assert that no script ran, no request left for a foreign host, and nothing changed
   outside the frame.
2. **Isolation:** for every endpoint that takes an id, call it with an id of another account and expect
   "not found". The list of endpoints is generated from the OpenAPI document, so a new endpoint without a
   test fails the build.
3. **Request filter:** cross-site and same-site-other-origin calls on every unsafe method are refused.
4. **Outbound client:** loopback, private, link-local and mapped addresses, redirects and changing name
   answers are refused.
5. **Secrets:** run the main journeys with full logging and search logs, traces, database and browser
   storage for the test secrets.
6. **Parsers:** fuzz the Sieve, iCalendar, DAV and MIME entry points.

## 4. Acceptance journeys (automated)

1. Sign in through mailcow with a second factor and see the inbox.
2. Receive a message while the list is open.
3. Read a message with remote images: blocked, then allowed for the sender.
   Change the password in mailcow: all cowlook sessions of the mailbox end.
4. **Type a never-configured address covered by a domain permission, send, and check the sender the
   recipient sees. Repeat without the permission and check the refusal.**
5. Reply to a message that arrived at an alias and at a catch-all address; that address is preselected.
6. Create a rule from a message and see it act on the next delivery, while an older script keeps working.
7. Set an automatic reply with a date range.
8. Create a weekly event, move one occurrence, and see both on a second client through SOGo.
9. Accept an invitation from the reading pane.
10. Switch to dark mode, sign in from another browser, find the same setting.
11. Lose the network, make a change, reconnect.
12. Sign out; the temporary app password is gone from mailcow and the mailcow session has ended. Sign out while a
    message is still waiting: the message leaves, then the password goes.
13. With a compromised server simulated (all its secrets known), no app password for another mailbox can be obtained.

## 5. Test data

Generated mailboxes of 1,000 and 50,000 messages, the corpora above and calendar collections live on the
share under `/home/vscode/cowlook/testdata/`. The repository holds only the generators and small
anonymised samples. No real mail of real people.

## 6. Not automated

Screen-reader checks (list, reading pane, compose, calendar) by hand before a release; the visual
comparison with the reference using the checklists in the UI specifications; the restore rehearsal.
