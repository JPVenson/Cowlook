# 03 - Spikes

> cowlook | plan | 2026-12-28 | status: G1 to G4, G6, G7 and G9 have results; G5, G8 and G10 to G13 are open

A spike answers one question with an experiment and is then thrown away. The gating spikes G1 to G13
can change the architecture; they belong to milestone M0, except the second half of G8. Write the result under each entry and update
the decision log on the same day.

**Result format:** date, versions used, what was run, observed facts, verdict (*confirmed*, *fallback
applies*, *decide again*), decisions changed.

**Rig.** G1 builds it: a disposable mailcow on a Docker volume or another Linux host (not on the
network share), with these mailboxes: plain; with second factor; from an identity provider if one can
be provided; with forced password change; with webmail access switched off; with a large inbox
(50,000 messages, generated); and with these sender permissions: none, one alias, a whole domain, any
address, owner of a catch-all.

**Reference devices.** An office PC of about 2019 with 8 GB of memory, a mid-range tablet and a mid-range Android phone;
Chromium, Firefox and Safari on a real Mac, iPad or iPhone (the test tools only offer Safari's engine on Linux).

## 1. Order

G1 first, then G2, G3 and G6 (sign-in, credential, sending), then G4, G5 and G7. G9 to G13 need no mailcow and can run
beside them. G8 has two halves: one large mailbox in M0, many accounts before the release of R1.0.

## 2. Gating spikes

### G1 mailcow rig and side-by-side recipes
- **Do:** install mailcow; attach a stand-in container side-by-side through each recipe of
  `../architecture/02-mailcow-integration.md`; run mailcow's updater; remove everything again.
- **Pass:** the stand-in is reachable under its own host name with a valid certificate in the same-host
  recipe; the updater reports no local changes caused by cowlook; removal leaves no trace.
- **Fallback:** external reverse proxy as the only documented recipe.

**Result, 2026-12-27: confirmed.** mailcow 2026-11b, updated to 2026-12a (2dbcac6), in a
Docker host of its own (`coding/03`, section 2a), without ClamAV, full-text index and public certificates. cowlook ran as the real
production image with PostgreSQL 18, not as a stand-in. Broker and backup service were left out, because they do not exist yet.

| Question | Observed |
|---|---|
| Installation | Unattended in under three minutes. 1.3 to 1.6 GB of memory without load |
| Recipe b, through mailcow's nginx | Works as printed: certificate check passes, HTTP is redirected, HTTP/2, `172.30.0.1` is the trusted proxy, invented `X-Forwarded-For` values do not get around the sign-in limit. The database role is no superuser |
| Recipe a, own nginx, cowlook on another Docker host than mailcow | Works as printed, same checks |
| `update.sh` | Exit code 0. No commit of the updater contains anything of cowlook, `cowlook.conf` survived, cowlook's containers kept running with the same ids |
| Interruption | mailcow and, with recipe b, cowlook's address were gone for 80 seconds, of which nginx was missing for 70. cowlook itself answered throughout on its internal port, so with recipe a its pages stay reachable |
| Removal (02, 3.7, steps 2 and 4) | No container, network, volume, image or file with cowlook's name is left, also not in mailcow's git history. Steps 1 and 3 need the broker and an OAuth2 application |

Learned on the way:

1. An alias created through the API without `sender_allowed` receives mail but its owner must not send as it: Postfix answers 553.
   The form in the browser ticks the box. For cowlook this is one more reason to trust the probe and not the list of aliases (D-21).
2. After the first domain was created, SOGo answered 403 to everybody until it was restarted ("No authentication sources defined").
   It concerns new installations only.
3. Sender permissions behave as D-21 assumes for the cases tried here: own address, own alias, a domain and any address are accepted,
   a foreign alias is refused with 553 at RCPT. The full matrix is G6.
4. mailcow resolves names from the root servers down. In a network that allows only its own resolver, Postfix waits two minutes at
   every start and then runs without DNS. This network is one, so the rig forwards to the local resolver, as mailcow's manual
   describes. It is worth a line in the operator's guide.
5. mailcow itself leaves three tracked files modified after a normal start. "No local changes" is therefore the wrong question; the
   right one is whether a change mentions cowlook.

Not covered: IPv6, a certificate from Let's Encrypt, mailcow behind the operator's proxy, a mailbox from an identity provider.
**Decisions changed:** none.

### G2 Sign-in through mailcow
- **Do:** register an application; walk the flow for every mailbox of the rig, signed in and signed out
  at mailcow, first time and repeated, and as administrator using "login as".
- **Record:** pages shown, fields returned, what blocks and what does not, lifetime, sign-out effect.
- **Pass:** the mailbox address is delivered reliably; an existing second factor cannot be skipped; a forced password
  change is recognised through the API.
- **Known gap, no reason to fail:** somebody who has been told to set up a second factor but has not done so gets in,
  because mailcow's sign-in for other applications does not enforce it. Look for a reliable sign; without one the gap
  is documented for operators.
- **Fallback:** the sign-in form with an app password typed by the user, or the variant inside mailcow. Owner decision.
- **Also try:** signing out through mailcow from cowlook, with host names of the same and of different domains.

**Result: confirmed on 2026-12-27** against the rig, with the mailboxes plain, tfa, force, nosogo and alias.

| Question | Answer |
|---|---|
| Pages | Without a session at mailcow: its sign-in page, then a confirmation page, then back to cowlook. With a session: the confirmation page at once. mailcow asks for confirmation every time |
| Fields returned | `username`, `id`, `identifier` and `email` hold the address; also `full_name`, `displayName`, `created`, `modified`, `active` |
| Lifetime | Access token 24 hours, with a refresh token. A code works once; the second use is answered `invalid_grant` |
| Second factor | Cannot be skipped. After the password alone, `/oauth/authorize` leads back to the sign-in |
| Forced password change | mailcow issues a code all the same and shows the demand only as a dialog. The API shows `attributes.force_pw_update = "1"`, so the broker checks it |
| Told to set up a second factor, but has not | Gets in. No sign was found that tells "told to" from "has done so" beyond `force_tfa`; the gap goes into the operator's guide |
| Administrator | The page has no button to confirm and nothing comes back. After "login as" the mailbox is authorised as usual. cowlook's sign-in page therefore has to explain an unfinished attempt |
| Wrong redirect address | mailcow shows `redirect_uri_mismatch` as JSON and nothing comes back |
| Refusals of the token call | Wrong secret: 400 `invalid_client`. Unknown code: 400 `invalid_grant` |
| Sign-out | A form with `logout=1` posted to `/` from cowlook's address ends mailcow's session |

Learned on the way: the API answers a missing mailbox with `{}`, numbers often come as text, and the Content Security Policy
directive `form-action` has to name mailcow's address on the pages that send somebody there.

Not covered: sign-out with host names of different domains, and a mailbox from an identity provider.

### G3 Temporary app password
- **Do:** with an administration-API key create, list and delete an app password for a named mailbox;
  use it for IMAP, submission, ManageSieve and DAV; delete it and measure how long it still works on
  each path; repeat for the second-factor and identity-provider mailboxes; try a sender address
  without permission.
- **Pass:** works on all four paths for all mailbox kinds; Postfix refuses the unpermitted sender; the
  delay after deletion is known.
- **Fallback:** as G2.
- **Also record:** does the mailbox's password-change stamp move for changes by the user, an administrator and the
  recovery page (D-103); what a password reset does to an existing app password.

**Result: confirmed on 2026-12-27** for the mailboxes plain, tfa, force and nosogo.

| Question | Answer |
|---|---|
| Paths | IMAP, submission, ManageSieve and DAV accept the app password for all four mailboxes |
| Foreign sender | 553 at RCPT |
| After deletion | DAV refuses at once. IMAP, submission and ManageSieve accepted it for about five and a half minutes: tried every 10 seconds or so, the first refusal came after 335 seconds |
| An open IMAP connection | Stays open and usable after the deletion. cowlook has to close its own connections |
| Switched off instead of deleted | Shown as `active = 0`; DAV refuses at once |
| Password-change stamp | Moves when the user or an administrator changes the password, and for no other edit |
| Password change and app passwords | They keep working. mailcow does not end them, so the broker does (D-103) |
| Password rules | They also apply to app passwords (`password_complexity`) |

Not covered: the recovery page (the rig sends no mail to the outside) and a mailbox from an identity provider, which has no such
stamp.

### G4 SOGo as calendar back end
- **Do:** discover, list, read, create, change and delete events and contacts through the public
  endpoint with the app password; measure latency with 1, 5 and 20 parallel requests; run the
  invitation matrix (scheduling agent set or not, internal or external attendee; create, update,
  cancel, reply) and collect every mail sent.
- **Pass:** for each cell it is known who sends what, so that the scheduling mode of D-27 can be fixed
  without duplicate or missing mail.
- **Fallback:** mode `server`, with SOGo's wording and without a message of the user.
- **Also try:** marking a meeting as cancelled without deleting it, and answering again after a meeting was moved.

**Result: confirmed on 2026-12-27 for the cells below.** SOGo 5.12.14 in the rig, through the public endpoint, **with the password of
the mailbox and not with an app password**. That DAV accepts the app password is known from G3.

| Question | Observed |
|---|---|
| First access | `personal` exists afterwards. An attendee who had apparently never opened SOGo got the mail but no calendar entry (seen once) |
| Collections | MKCALENDAR, PROPPATCH and DELETE work; an existing name gives 405. Address books need the extended MKCOL |
| Finding changes | Tag and sync-token are the same, in whole seconds, `-1` when empty. `sync-collection` works, reports deletions as 404, and accepts any token: with rubbish it lists everything |
| ETag | A counter that starts at `"gcs00000000"` and comes with the answer to PUT. **An object that was deleted and made again starts at the same ETag**; only `getlastmodified`, which PROPFIND alone delivers, tells them apart |
| `If-Match` | Stale on PUT: 412. Stale on DELETE: ignored, it deletes. **On an object that was deleted: PUT creates it again** |
| `If-None-Match: *` | Ignored, it overwrites (204) |
| Same UID twice | 409 for events, accepted for contacts |
| Rewriting | Adds `CLASS:PUBLIC` and a missing VTIMEZONE, moves PRODID, folds anew. Floating times become `Etc/UTC`. A `METHOD` stays |
| Queries | Without a component filter nothing is found. Filters for UID, VEVENT and VTODO and time ranges work, multiget too |
| Tasks | Create, read, update, recurrence and exceptions work, in the same collections as events |
| Contacts | vCard 3.0 only; a 4.0 card is relabelled, not converted. The global address book can be listed and read, but `addressbook-query` gives 501, its ETags have no quotes, and it claims all privileges although it is read-only |
| Attendee with a lower SEQUENCE | 403 |

Time for one request, 200 events, median and 95th percentile in milliseconds, no failures. The machine was shared with other work.

| Request | 1 at a time | 5 | 20 |
|---|---|---|---|
| Look at `Calendar/` | 209 / 222 | 215 / 218 | 294 / 498 |
| ETags of 200 objects | 217 / 223 | 205 / 211 | 270 / 463 |
| Multiget of 50 | 198 / 203 | 199 / 207 | 256 / 397 |
| PUT | 202 / 208 | 222 / 250 | 378 / 596 |

About 190 ms go by whatever is asked, probably for checking the password (not isolated).

Mail that SOGo sends by itself:

| Mark in the event | Create | Move | Description only | Delete | Entry at an internal attendee |
|---|---|---|---|---|---|
| none | REQUEST | REQUEST | none | CANCEL | yes, updated and removed |
| `SCHEDULE-AGENT` CLIENT or NONE on the organiser | none | none | none | none | yes, updated and removed |
| the same on the attendee | REQUEST | REQUEST | none | CANCEL | yes |
| none, attendee in another domain of the server | REQUEST | REQUEST | none | CANCEL | no |

- An excluded date, an exception and `STATUS:CANCELLED` each send one REQUEST, also the last one. A move or an excluded date sets all
  answers back to "needs action".
- An answer sends REPLY and updates the organiser's copy. If only the organiser changes the status of an attendee, nobody gets mail.
- Storing a foreign invitation as accepted sends REPLY, as "needs action" nothing. Marking a copy as cancelled sends nothing.
- Deleting an accepted or cancelled copy sends REPLY with DECLINED, deleting a declined one nothing. A later move puts it back.
- An event in the past sends no mail but still appears at the attendee.
- SOGo passes on one change per write (seen on 2026-12-28 in the browser). A series that moves together with its changed occurrences reaches its attendees only after a second write in which the series alone differs (09, 10.1).
- Every app password of a mailbox costs each request about 0.17 s: with eleven of them 2.06 s instead of 0.19 s.

Not covered: app passwords that were deleted or switched off, inactive mailboxes; an alias, an alias domain or a typed address as
organiser; calendars of groups and colleagues, subscribed ones; resources; the double write of 09, 10.4; recipients outside of the
server; load beside ActiveSync (G8).
**Decisions changed:** none. Mode `server` of D-27 holds for these cells. 09, 5.3 and 5.4 carry the two surprises about ETags.

### G5 Capabilities of the real server
- **Do:** record the capability lists before and after sign-in; watch all folders with one connection
  while another client delivers, flags, moves and deletes; move mail to and from Junk and inspect the
  learning log; read the delivery headers of mail to aliases, plus-addresses and catch-alls.
- **Pass:** one watching connection reports changes in all folders; delivery headers identify the
  address used.
- **Fallback:** inbox watching plus periodic status poll.

**Partial result, 2026-12-27.** mailcow announces every Sieve extension the generator uses; `MAXREDIRECTS` is 100 and is told only after
signing in (light stack: 4). Everything else is open. The fallback is what was built (04, 8.1).

### G6 Send matrix
- **Do:** for every sender permission of the rig and the addresses own, alias, other mailbox of the
  domain, invented address of the domain, plus-address, foreign domain: first the dry-run probe, then
  a real message. Do the same once by hand in SOGo's compose window.
- **Record:** the server's exact answers; whether probe and reality agree; what SOGo allows.
- **Pass:** the probe predicts the outcome in every cell.
- **Fallback:** send without prediction and show the server's refusal while keeping the message.

**Result: confirmed on 2026-12-27.** Probe and real message agree in all 40 cells (five people, eight addresses each).

| Permission | May send as |
|---|---|
| None | The own address only |
| Alias with "may send" | The alias |
| A domain | Every address of it, invented ones and plus-addresses included |
| Any (`*`) | Everything, also domains that do not exist |
| Goal of a catch-all | Every address of that domain |

A plus-address of the own mailbox or of an alias is refused, although mail to it arrives. The refusal reads
`553 5.7.1 <address>: Sender address rejected: not owned by user <login>` and comes at RCPT, not at MAIL FROM. Without signing in,
port 465 also accepts MAIL FROM and refuses at RCPT with 554.

Not done: the comparison with SOGo's compose window by hand.

### G7 Filter script next to mailcow's own filters
- **Do:** install a script written by hand in the layout of `../architecture/08-rules-and-mailbox-settings.md` that
  includes the user's previous script; send ordinary, spam-marked, tagged and duplicate mail; have SOGo save its own
  filters meanwhile; try an automatic reply and forwarding in both scripts at once.
- **Pass:** spam still reaches Junk; cowlook's rules and the included old script both apply; exactly one automatic reply
  is sent; SOGo does not switch cowlook's script off.
- **Fallback:** the old script is replaced instead of included, after showing it to the user.

**Result: confirmed on 2026-12-27, except for what SOGo does meanwhile, which was not tried.** Scripts in the layout of 08, 6 on
Pigeonhole 0.5.21.1 in the rig, for the mailbox plain.

| Question | Observed |
|---|---|
| The example of 08, 6.7 | Accepted. Errors read `line N: error: …`, at most five of them; warnings arrive as `OK (WARNINGS)` |
| Spam | Mail with `X-Spam-Flag: YES` landed in Junk, and no rule, former script, reply or forwarding saw it. The header was set by the sender of the test, not by Rspamd |
| Former script, included by name | It and the rules both apply. A flag set by a rule survives into it, a message a rule has stopped never reaches it. If it is deleted, it is skipped |
| Automatic reply in both scripts | **No reply at all.** The log says `duplicate vacation action not allowed`; the message stays in the inbox and loses the flags of the rules |
| Automatic reply in one script | One reply for the first message, none for the next of the same sender within the interval. A new text goes out at once |
| Who gets a reply | Mailing lists, spam and blind copies get none, mail to `plain+tag@` does. A forged inner From with an outer envelope sender gets the text for people outside |
| Period | Comparing dates works. A period in the future sends nothing |
| The same target in both scripts | One copy arrives |
| Forwarding without a copy | The message leaves the mailbox. Sent to its own tagged address it ends as one copy in the inbox |
| Headers of a forwarded message | From stays, the envelope sender is the mailbox, `X-Sieve-Redirected-From` is added |
| Target folder missing | The message goes to the inbox without the flags of the rule |
| Same Message-ID twice | Without a rule that files it the second one is dropped, with one both are filed |
| Name in `:from` | **Quoted names with umlauts arrive broken**, so cowlook encodes them itself (RFC 2047) |

Not covered: a script SOGo really wrote, SOGo saving its filters while cowlook's script is active, ActiveSync, filters of the
administrator before and after, subfolders for tags, replies for aliases and catch-all addresses, DMARC at outside receivers, two
mailboxes that forward to each other.
**Decisions changed:** none. cowlook refuses to create an automatic reply in both scripts and warns if it finds one (08, 11.1).

### G8 Load
- **First half (M0):** one mailbox with 50,000 messages: time, disk reads and processor time on the mail server during the
  first synchronisation, with and without message previews.
- **Second half (before R1.0):** 50, 200 and 500 simulated accounts: connections and processes on the mail server, memory
  per account in cowlook, calendar requests against SOGo's workers and mailcow's password checks (before R1.2).
- **Pass:** the budgets of D-16 hold with room for other clients, or new numbers are written down.

### G9 Libraries on .NET 11
- **Do:** build and run the mail library against the light mail stack through the synchronisation paths
  of `../architecture/04-providers-and-mail-sync.md`; run both lines of the calendar library against a
  corpus of recurring events and time zones.
- **Pass:** no unsupported behaviour; one calendar library line chosen.

**Result, 2026-12-28: mail library confirmed, calendar library replaced.**

| Library | Observed |
|---|---|
| MailKit 5.2.0 | Runs on .NET 11 against the light Dovecot through the paths of 04 that are built: first run, QRESYNC, IDLE, moves, appending. Folder states have to be asked with no folder open. Submission does not use it (07, 8.6) |
| Ical.Net 5.2.4 | About 5,250 of 5,280 comparable random rules agree with cowlook's own evaluator. The differences that were examined were faults of the library: an hour off on the day of a clock change when a rule names hours, dates twice with `BYWEEKNO`, `BYMONTH` ignored beside `BYYEARDAY`. The prerelease 6.0 was not tried |

**Decision taken:** recurrence is an evaluator of cowlook's own on NodaTime (08, row 21).

### G10 Calendar surface
- **Do:** show a week and a month with 1,000 synthetic events in light and dark in three variants: EventCalendar,
  FullCalendar standard, and a small prototype of an own surface; move and resize events; compare with the approved
  mock-ups and the appearance rules of `../specs/ui-05-calendar.md`.
- **Pass:** one variant meets the rules marked as binding and the performance targets on the reference devices. A
  ready-made engine wins unless the own surface is clearly better (D-110).

### G11 Editor round trip
- **Do:** load, edit and save 50 anonymised real messages in both candidate engines; paste from office
  programs; switch signatures; compose in dark mode.
- **Pass:** untouched quoted content is byte-identical (opaque block); no dark colours in the output;
  inline images survive.
- **Fallback:** the second engine; editing the quoted original switched off.

### G12 Browser reality
- **Do:** start the platform skeleton behind nginx under its own host name and under a sub-path, with
  the final security headers, in Chromium, Firefox and Safari; show sample messages in the script-less
  frame; measure automatic height, links, printing, cookies on images inside the frame, a `javascript:` link that opens a new
  window, start-up time.
- **Pass:** all three browsers work with the policy unchanged.
- **Fallback:** per finding; signed image addresses, an internally scrolling frame, print in a new tab.

**Partial run on 2026-12-27.** SDK 11.0.100, ASP.NET Core and Blazor 11.0.1, Playwright 1.66.1
on Linux. Kestrel served the published Release app in Development on localhost. Chromium, Firefox and
WebKit passed at 1440 × 920 and 360 × 780. The journey tests keyboard sign-in, stalled and malformed
query recovery, filtering, search, reply preview, view settings, German, reload, mobile reading and
composition, empty folders and sign-out. No page errors or policy violations were observed. The final
single run from pressing Enter to the first row took 1.08 s, 1.05 s and 1.18 s respectively. These are
local observations, without controlled network, CPU or cache conditions. Screenshots are under
`/home/vscode/cowlook/testdata/browser`.

The global switch disabling reflection JSON caused a Blazor startup failure. Keep the SDK default
and require generated metadata for the application's client HTTP calls. WebKit's screenshot helper
attempted an inline style on the login page. Skip that one screenshot and retain login checks and CSP.
**Verdict pending.** Exercise nginx, host and path variants, actual Safari, reference hardware and all
frame, image, link and print cases in SEC-7. The journeys above used the fictional mailbox that has been removed since; the frame
exists since, but the hostile collection has not been run through it in any browser.

### G13 Message list
- **Do:** 50,000 synthetic messages in the windowed list with group headers, selection, mail arriving while scrolling,
  drag and drop and keyboard, on the reference devices; one check with a screen reader.
- **Pass:** no visible jumps, scrolling without gaps longer than a tenth of a second, memory within the budget of
  `../architecture/11-client-architecture.md`.
- **Fallback:** a simpler list without variable heights.

## 3. Security spikes

Details and pass criteria are in `../architecture/10-security.md`, section 14.5. They belong to the work package
they block, not to M0, except where a gating spike covers them.

| ID | Question | Before |
|---|---|---|
| SEC-1 | Sanitiser configuration and its worst case on hostile input | WP-113 |
| SEC-2 | Dark colour mapping on 200 real messages | after R1 (WP-505) |
| SEC-3 | Split-key scheme | WP-501 |
| SEC-4 | Hardened outbound client | WP-206 |
| SEC-5 | Which authentication-results header is genuine on mailcow | after R1, with the sender lists (WP-505) |
| SEC-6 | Preview of PDF and media files | WP-205 |
| SEC-7 | The mail frame in three browser engines | part of G12 |

## 4. Capture session (work package WP-010, before visual approval of the shell)

Half a day on a real outlook.com account: about 40 screenshots in light and dark at three widths and the
computed sizes of the elements listed as unmeasured in the five UI specifications. Store them under
`/home/vscode/cowlook/research/ui-refs/`.

## 5. Later spikes

The Microsoft provider has its own list (SG-1 to SG-10) in
`../architecture/13-microsoft-graph-provider.md`, to be run at the start of M6. Forwarding the client's address for
user-typed passwords is checked at the start of M5.
