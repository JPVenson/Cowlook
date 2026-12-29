# 01 - Roadmap

> cowlook | plan | 2026-12-27 | status: execution started, owner answers recorded

What is built in which order, what must be true before the next step, and when to stop. Work packages are in
`02-work-packages.md`, spikes in `03-spikes.md`, tests in `04-test-strategy.md`. What the first release contains is
fixed in `00-r1-core.md`.

Sizes are relative (S, M, L), not calendar time. From the first package on, the time actually needed is written down;
after M1 the rest is calculated from it.

## 1. Principles

1. **The reason for the product comes first.** Sending from any permitted address is part of the first version anybody
   can use, not a later refinement.
2. **Unknowns before code.** Nearly everything known about mailcow's behaviour comes from reading its source. The
   spikes run first.
3. **Safety before pilots.** Nobody's real mail is opened before isolation tests, the hostile-mail tests, backup and
   restore, and the separate process for mailcow's administration key exist.
4. **Three deliveries instead of one large release.** SOGo stays usable for everything not yet built.
5. **Several accounts per person are in the data model and the API from the start**, in the product from R2.

## 2. Overview

```mermaid
flowchart LR
  M0[M0 Ground and spikes] --> M1[M1 Walking line]
  M1 --> G{Go on?}
  G --> M2[M2 Mail]
  M2 --> P1([R1.0 Mail])
  P1 --> M3[M3 Rules]
  M3 --> P2([R1.1 Rules])
  P2 --> M4[M4 Calendar]
  M4 --> P3([R1.2 Calendar])
  P3 --> M5[R2 More servers]
  M5 --> M6[R3 Microsoft]
```

| Milestone | What a user can do afterwards | Requirements reached | Size |
|---|---|---|---|
| M0 Ground and spikes | nothing yet; mock-ups approved | none | M |
| M1 Walking line | sign in through mailcow, read mail safely, see new mail arrive, **write a plain mail from any permitted address** | REQ-ARCH-01 to 04, REQ-AUTH-01 to 03, REQ-DEP-01, REQ-ID-02 in its first form | L |
| M2 Mail, ends with **R1.0** | use cowlook as daily mail program, light and dark | REQ-UI-01, 02, 04, 05, REQ-ID-01, 02, REQ-IMP-01 to 07, 11 to 16 for mail | L |
| M3 Rules, ends with **R1.1** | rules, automatic replies, forwarding | REQ-UI-03, REQ-IMP-10 | M |
| M4 Calendar, ends with **R1.2** | the calendar beside mail, editing, invitations, reminders | REQ-CAL-01, 02, REQ-IMP-08, 09 | L |
| M5, ends with **R2** | further IMAP and calendar servers, several accounts per person | REQ-CONN-01, 03 | L |
| M6, ends with **R3** | Outlook.com provider | REQ-CONN-02 | L |

M3 Rules is scheduled before M4 Calendar by the owner decision (Q50). The variant inside mailcow's own Compose project
is built only on demand (D-118).

## 3. Milestones

### M0 Ground and spikes
- **Contents:** solution, continuous integration, development services, mailcow test server, spikes G1 to G7, G9 to G13,
  the load of one large mailbox (first part of G8), the capture session on a real Outlook account, mock-ups.
  The owner chose to build cowlook (Q56). Alternative product trials are optional.
- **Exit:** each gating spike has a written result; decisions marked *Provisional* are confirmed or replaced; the owner
  has approved the mock-ups of mail, compose and calendar in light and dark.
- **Stop rules:**
  - G2 or G3 fails: no further work until the owner has chosen between app passwords typed by users and the variant
    inside mailcow.
  - G4 fails: R1 is mail and rules only; the calendar button keeps opening SOGo; calendar is planned again.
  - G12 fails in a browser people need: decide with the owner whether to continue with WebAssembly.

### M1 Walking line
- **Contents:** configuration, sign-in with the separate key process, temporary app password, folder list and inbox,
  windowed list, safe reading, live updates, plain compose with typed From address and Sent copy, shell in both
  themes, installation beside mailcow with the set-up script.
- **Exit:** a mailbox with 50,000 messages opens within the budget; the hostile-mail tests and isolation tests pass; a
  message from a never-configured address inside a permission arrives with that address, and one outside is refused
  before sending; an administrator who did not build it installs it in under an hour.
- **Decision point with the owner:** time needed so far, projection for M2 to M4, comparison with the alternatives.
  Continue, cut, or stop.

### M2 Mail
- **Contents:** organising, conversations, search, complete reading pane, editor, attachments, identities and
  signatures, view settings, keyboard, remote images, responsive phone layout for reading and answering (Q10);
  security test plan, backup and restore, status page, operator guide, translation.
- **Pilot:** a few volunteers, after the safety items of this milestone and one look at sign-in, app passwords and
  rendering by somebody outside the project.
- **Exit:** the pilot group has worked with it for two weeks without falling back to SOGo for mail; restore rehearsed.
  **Release R1.0.**

### M3 Rules
- **Exit:** the previous filter script keeps working after take-over; mailcow's spam filing still works. **R1.1.**

### M4 Calendar
- **Exit:** the time and recurrence tests pass; changes travel both ways between cowlook and a phone; no invitation is
  sent twice or not at all. **R1.2**, which fulfils the acceptance criteria for one mailcow server in section 8 of
  `../00-requirements.md`.

### M5 and M6
- **M5 (R2):** OAuth where available, account linking with accounts stacked vertically, servers without fast
  synchronisation, generic calendar servers.
- **M6 (R3)** covers personal Outlook.com only, as in `../architecture/13-microsoft-graph-provider.md`, starting with its own spikes.

## 4. Watching the competition

Checked at every milestone and at least every quarter. **Stop and talk to the owner** if SOGo 6 reaches a beta version
or Bulwark runs against mailcow with single sign-on and typed sender addresses before R1.0 is out.

## 5. What can run in parallel

| Track | Can start | Waits for |
|---|---|---|
| Rendering pipeline and its test collection | now | nothing |
| Pure libraries: date and recurrence arithmetic, calendar line model, rule generator | now | nothing |
| Shell and design system | after the capture session and G12 | measured values, browser result |
| Mail adapter and synchronisation | after G5 and G9 | server and library results |
| Editor | after G11 | choice of engine |
| Calendar surface | after G10 | choice of engine |
