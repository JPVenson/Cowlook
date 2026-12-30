# cowlook: analysis and plan

> 2026-12-28 | Mail, rules, calendar, to-do list and people work in development, nothing released

cowlook is a responsive webmail client built with Blazor WebAssembly and ASP.NET Core. The first release targets
one mailcow server alongside SOGo. The owner and multiple agents are building it for eventual open sourcing.

**Guides:** [for operators](guides/operator.md) and [for users](guides/user.md), also [in German](guides/user.de.md). The guide for users is what "Help" shows inside the application.

**Try it** using the [development instructions](coding/03-development-environment.md), with a small mail server or a complete mailcow for tests.
Sign-in through mailcow, reading, search, writing, sending, rules, automatic replies, calendars with invitations and reminders, tasks and contacts work there. What is missing in each part is in the
[work packages](plan/02-work-packages.md). The sections below describe the planned product.

## 1. How it works

```mermaid
flowchart LR
  B[Browser: cowlook] --> S[cowlook server]
  S --> D[(own database)]
  S --> K[key process]
  K -->|sign-in, app passwords| M
  S -->|mail, sending, rules| M[mailcow]
  S -->|calendar, contacts| G[SOGo in mailcow]
```

- **Beside mailcow, not inside it.** cowlook runs in its own containers with its own web address and is pointed at your
  mailcow server in a configuration file. mailcow's updates do not touch it.
- **You sign in at mailcow**, including the second factor. cowlook never sees your password. The broker manages a temporary
  mailbox credential. Sign-out ends browser access. Background sync needs separate protected access under Q12.
- **SOGo keeps running** for calendars, contacts and phones. Only its web pages are replaced.
- **Sending from any address:** you type the address into the From field. cowlook asks mailcow whether it is allowed
  before the message leaves. SOGo cannot do this: its compose window accepts only addresses from a fixed list.

## 2. What you get, and when

| Delivery | What you can do | Until then |
|---|---|---|
| **R1.0 Mail** | Folders, reading, search, writing with any permitted sender, identities and signatures, view settings, light and dark | |
| **R1.1 Rules** | Rules, automatic replies, forwarding | SOGo's filter page |
| **R1.2 Calendar** | Day, week, month; editing, invitations, reminders | the calendar button opens SOGo |
| **R2 More servers** | Further IMAP and calendar servers, several mailboxes per person | |
| **R3 Microsoft** | Personal Outlook.com accounts only | **Today** mail and calendars of such a mailbox beside the own one, not yet tried with the real service (13, section 0) |

Rules come first (Q50). Further accounts appear below each other in the folder pane (Q51).

## 3. What differs from your request

1. **Several servers at once come after the first release.** Your request names them first; the plan starts with one
   mailcow server so that something usable exists early.
2. **One permanent secret is unavoidable.** To create temporary app passwords, cowlook needs a key for mailcow's
   administration, and mailcow offers no key with fewer rights. It is kept in a separate small process that never
   handles mail.
3. **Visual direction.** Match the layout and feel of outlook.com with original icons, logo, artwork and branding.
4. **One click more than today:** mailcow shows a confirmation page at every sign-in. A session therefore lasts 7 days
   without use.
5. **Not in the first release:** several mailboxes in one window. (Subscribed web calendars,
   sharing of mail folders, calendars, to-do lists and address books, and busy times of colleagues are built.) Most of it stays available in SOGo or mailcow.
6. **On SOGo calendars** you can invite people only with your main address, and invitations use SOGo's wording.

## 4. How sure is this?

- **Checked:** 223 key statements from the research were compared with their sources by independent reviewers. 184 were
  right, 38 needed a correction, none was plainly wrong; one could not be checked. The plan was then reviewed from an
  owner's, a developer's and an operator's side and cut down as a result.
- **Tried with a real mailcow:** sign-in, app passwords, sender permissions, filters and SOGo's calendars, in [small experiments](plan/03-spikes.md).
  A few are still open.
- **Largest risks:** the amount of work for one builder; behaviour of mailcow and SOGo that differs from their source;
  other projects reaching the same goal first.

## 5. Decisions and progress

The [owner answers](plan/06-open-questions.md) set the release order, provider scope and design direction.
The [work packages](plan/02-work-packages.md) track implementation and [spikes](plan/03-spikes.md) track evidence.

## 6. Reading path

| You want to | Read |
|---|---|
| review decisions | this page, [owner answers](plan/06-open-questions.md) |
| understand the order of work and the stop rules | [roadmap](plan/01-roadmap.md), [risks](plan/05-risks.md) |
| know exactly what the first release contains | [R1 core](plan/00-r1-core.md) |
| see how the From field will work | [compose and identities](specs/ui-03-compose-and-identities.md), section 5 |
| install it beside mailcow | [mailcow integration](architecture/02-mailcow-integration.md), section 3 |
| build it | [session instructions](coding/01-session-instructions.md), [R1 core](plan/00-r1-core.md), [work packages](plan/02-work-packages.md) |
| know why something was decided | [decision log](architecture/00-decisions.md), section K first |

## 7. All documents

| Folder | Content |
|---|---|
| [00-requirements.md](00-requirements.md) | your request as numbered requirements, your later statements, acceptance criteria |
| `plan/` | 00 R1 core, 01 roadmap, 02 work packages, 03 spikes, 04 tests, 05 risks, 06 questions, 07 traceability, 08 decisions taken without the owner |
| `architecture/` | 00 decision log, 01 overview, 02 mailcow integration, 03 sign-in, 04 mail synchronisation, 05 API, 06 data model, 07 identities and sending, 08 rules, 09 calendar and contacts, 10 security, 11 client, 12 configuration and operation, 13 Microsoft, 14 layered implementation |
| `specs/` | 01 design system, 02 mail, 03 compose, 04 settings and rules, 05 calendar, 06 to-do list and people |
| `coding/` | instructions for coding sessions, guidelines, development environment |
| `research/` | 17 reports with sources, results of the verification |

The detailed documents describe more than the first release. What does not belong to it is marked there; the R1 core
document has the last word.
