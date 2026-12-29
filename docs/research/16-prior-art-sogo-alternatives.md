# 16 - Prior art and demand: SOGo alternatives in the mailcow ecosystem, Outlook-like open-source web clients, and lessons for scope

> cowlook research report | 2026-12-26 | status: draft, not yet cross-verified

Evidence notation: `repo/path:line` points into the clones under `/home/vscode/cowlook/research` (commits in section 6). `#1234` is an issue or pull request in `github.com/mailcow/mailcow-dockerized`. Role tags (MEMBER, COLLABORATOR, CONTRIBUTOR) are GitHub's author-association labels on the quoted comment. All URLs were accessed on 2026-12-26. "n/v" means not verified; UNVERIFIED marks a claim from memory or from a secondary source.

Limits of this research: the mailcow community forum sits behind an anti-bot challenge, so forum threads are cited from search-engine snippets only and were not read in full. Two web searches about SOGo vulnerability identifiers were refused by the search tool, so the security history below comes from SOGo's own release notes and carries no CVE numbers. Reaction counts are as shown by the GitHub API on the access date.

## 1. Executive summary

- **mailcow will neither build nor bundle a second webmail.** "It doesn't intend to have its own web mail interface, it just wants to provide a good one that is maintained by an external open-source project" (mkuron, MEMBER, 2026-07-29, #7382). "There are no plans to ship multiple webmail solutions" (patschi, MEMBER, 2025-09-25, #4971). cowlook will always be a third-party add-on and must integrate only through supported extension points.
- **SOGo cannot be removed, only its web UI can be replaced.** SOGo is mailcow's only CalDAV/CardDAV server and its ActiveSync endpoint; `SKIP_SOGO` is "experimental, unsupported, not fully implemented" (`mailcow-dockerized/generate_config.sh:340`). The 2026-11 groups feature provisions SOGo calendars and address books. The working interpretation "taking over SOGo's role as the web UI" is right; "SOGo replacement" in the wider sense is not achievable for a web client.
- **SOGo 6 is the main strategic unknown.** It is a full rewrite (Next.js 16 and React 19 front end, Python/Flask REST back end), public alpha 1 on 2026-07-17 and alpha 2 on 2026-10-06. mailcow will adopt it only after a non-alpha release (#6796). The published plan still lists its CalDAV, CardDAV and ActiveSync servers at 0%. It will probably end the dated-UI and dark-mode complaints, so cowlook needs differentiators that survive it.
- **SOGo 5 pain points are well documented**: no dark mode, a 2015-era Material UI on AngularJS, slow message lists on large mailboxes, all-or-nothing Sieve handling, no sending from catch-all or tagged addresses (#5836), about 350 MiB RAM per worker, and five consecutive security releases between August and November 2026.
- **What users will not give up** (ranked, section 2.2): ActiveSync push, the DAV server, shared and group calendars with invitations, Sieve filters with vacation and forward, single sign-on from the mailcow login, and automatic alias identities with the global address list. The first two are server protocols a webmail cannot replace; cowlook must leave them with SOGo.
- **The niche is no longer empty.** Bulwark (AGPL, Next.js, JMAP, first commit March 2026) now ships a "legacy-proxy" that translates JMAP to IMAP, SMTP, ManageSieve, CardDAV and CalDAV and names mailcow as a target. Seven small projects active in 2026 give mailcow a different web client, one with an Outlook skin and a written "Outlook.com web parity plan", one on .NET 9 with MailKit. All have 0 to 5 GitHub stars, none uses Blazor, none aggregates Microsoft Graph or several calendar servers.
- **There is no open-source Blazor webmail of note.** Closest are Nullify.WebMail (.NET 11, Apache-2.0, zero stars), which started as ASP.NET Core plus Blazor WebAssembly and switched to Blazor Server in October 2026, and BlazoriseOutlookClone (MIT, a UI-only demo). Wino Mail (GPL-3.0) is the best .NET reference for a multi-provider sync engine.
- **Durable differentiators**: Outlook-web familiarity, one mail and calendar UI over several servers including Microsoft 365, wildcard identities that respect the server's sender rules, mailcow-native single sign-on with no login page, rules that coexist with existing Sieve scripts, and a single .NET container.
- **Wildcard identities have precedent, but no polished open-source web experience.** Fastmail's `*@domain` alias, Thunderbird's catch-all identity (since 78.0), Roundcube's `custom_from` plugin and Bulwark's "reply from the address it was sent to" are the references; Thunderbird's bug history lists the edge cases.
- **A unified multi-server calendar on the web has almost no open-source precedent** and is, after the sync engine, the highest product risk. Desktop clients needed "months" for recurrence, RSVP and cross-provider details (Mailspring 2.0).
- **Scope traps seen in prior art**: parity before first release (SOGo 6 needed at least 17 months to reach alpha), turning into a groupware server, crowd-funded over-promising (Roundcube Next), Focused Inbox cloning (added and removed again by a mailcow add-on), patching mailcow's own files (broke the admin UI in 2026-11, #7601), and feature sprawl into AI, file storage and webhooks.
- **Recommendation**: build cowlook as an Outlook-style unified client add-on with SOGo retained headless as DAV and ActiveSync back end; deliver mailcow mail, rules, identities, dark mode and single sign-on first, SOGo-backed calendar second, further IMAP servers third and Microsoft Graph fourth. Never implement a DAV or ActiveSync server.

## 2. Findings

### 2.1 What maintainers and users say about SOGo, and plans that affect an add-on webmail

**Maintainer position**

| Statement | Who, when | Source |
|---|---|---|
| "Mailcow only makes a minimal modification to SOGo to show its own settings button. It doesn't intend to have its own web mail interface, it just wants to provide a good one that is maintained by an external open-source project." | mkuron (MEMBER), 2026-07-29 | #7382 |
| "the next major version, SOGo 6, will actually have a completely new UI. So I suggest you work with the upstream project" | mkuron (MEMBER), 2026-07-29 | #7382 |
| "Roundcube doesn't provide CardDAV, CalDAV nor ActiveSync. If you want Roundcube, feel free to add a corresponding container using `docker-compose.override.yaml` file. There are no plans to ship multiple webmail solutions." | patschi (MEMBER), 2025-09-25 | #4971 |
| "Won't add this sorry... we don't like roundcube that much..." (closing a request with 22 upvotes) | DerLinkman (MEMBER), 2024-09-24 | #4971 |
| "I don't see any reason why we should continue on allowing making sogo disabled. If you need it, then mailcow is most likely not the option for you." Next day: "It is not decided completely [...] mailcow relies on sogo in a few parts (Cal/CardDav for example)." | DerLinkman (MEMBER), 2024-09-02 and 09-03 | #6055 |
| "SOGo does not support that. It can only use its internal DAV server." (on pointing SOGo at an external DAV store) | mkuron (MEMBER), 2023-01-18 | #4971 |
| "We have this on track and are in close contact with Alinto regarding our partnership and the usage of SOGo in mailcow" | DerLinkman (MEMBER), 2025-10-01 | #6796 |
| "SOGo 6 is still in alpha so I guess until theres no real release it wont be in mailcow" | MAGICCC (MEMBER), 2026-07-23 | #6796 |
| "Any pull-request or issue regarding a Nextcloud reintegration [...] will be closed/declined instantly" (helper script removed) | mailcow blog, 2025-02-04 | https://mailcow.email/posts/2025/release-2025-01/ |

Context: DerLinkman left the team on 2026-05-01 (https://mailcow.email/posts/2026/derlinkman-leave/). In 2026 FreddleSpl0it wrote 252 of 330 human commits, and 51% of human-opened pull requests were merged (https://mailcow.email/posts/2026/mailcow-moo-ments-2026/). The project has one dominant maintainer with a full queue. Upstream adoption of an add-on is unlikely; plan for self-sufficiency.

**User pain points with SOGo 5 in mailcow**

| Pain point | Evidence |
|---|---|
| No dark mode | Request to add Roundcube officially, 22 upvotes: "One reason might be that SOGo doesn't have dark mode" (#4971, 2023-01-09). Community workaround `Sub-7/mailcow-sogo-darkmode` (2026) applies a page-wide colour filter and adds resizable panes and per-area text size (https://github.com/Sub-7/mailcow-sogo-darkmode). Forum thread "SOGo dark mode" answered as an upstream matter (https://community.mailcow.email/d/2500-sogo-dark-mode, snippet only). |
| Dated UI | "the old design is very much inspired by early 2015s material design" (#7382, 2026-07-30). "I don't like its entire UX and UI design at all" (#6055, 2024-12-18, 4 upvotes). Upstream: "SOGo 5 was using AngularJS and Objective-c" (https://www.sogo.nu/news/2025/sogo-v6-septembre.html). |
| Slow on large mailboxes | "I have a mailbox with 250k emails and SOGo is basically unusable (locks up the browser tab for over a minute every time I load it [...])" and "it loads the whole inbox at once" (#4011, 2021-03). |
| Memory | "A single SOGo worker can acquire ~350 MiB RAM before it gets purged. [...] A default configuration spawns 20 workers." (`mailcow-dockerized-docs/docs/getstarted/prerequisite-system.en.md:30`). |
| Sieve handling | SOGo takes over the active script: "If you let SOGo handle your filters, vacation and forward settings, your active script will be disabled." (`sogo/UI/PreferencesUI/English.lproj/Localizable.strings:510`). Users: "That's the SoGo way to say, My way or the highway. But still no option to import something." (#4971, 2025-11-15); "I don't even have date-based filters available within Sogo" (#13, 2021-01-15). |
| Catch-all and tagged senders | #5836 (open, 7 upvotes): the composer rejects any From address that is not a known identity even when mailcow's sender check is disabled. "I tend to create e-mail aliases a lot (I have over 600) [...] My 'workaround' is to use thunderbird" (2026-08-20). A collaborator called it "the limitations of sogo". |
| Data silo against Nextcloud | "I must use Nextclouds DAV Servers, but SOGo don't let me." (#4971, 2026-01-13). |
| ActiveSync defects | #4594 "Do not recommend using ActiveSync on Android" (open since 2022). Six new ActiveSync issues in 2026 (#7110, #7236, #7458, #7664, #7709, #7826). |
| Security cadence | SOGo 5.12.10 to 5.12.14 (2026-08-13 to 2026-11-24) were all security releases: SQL injection, cross-site scripting through crafted mail, server-side request forgery, password-reset poisoning, an insecure direct object reference, LDAP filter injection, path traversal, "Impersonification", Sieve injection and script injection through a custom theme (https://github.com/Alinto/sogo/releases). A user asked to disable SOGo while waiting for a fix (#6055, 2026-10-21). |
| Regressions after updates | #7105 "Sogo functionalities broken after 2026-03", #7292 "Webmail deletes/moves are not committed [...] (since 2026-03 from-source build)", #7369 logout leaves the SOGo session active. |
| Wish to run without SOGo | #785 (2017, 11 upvotes), #6055 (open): "it is therefore not worthwhile for me to add an extra 2GB of RAM to my VPS just to be able to run something that I don't actually use". |

Not everyone is unhappy: "I think SOGo is not bad, a dark mode or some Themes would be great" (#4971, 2026-01-13). The demand is for a modern, themeable client, not for dropping groupware.

**Official plans and recent changes that affect an add-on webmail**

| Item | Status and date | Consequence for cowlook |
|---|---|---|
| SOGo 6 integration | Waiting for a non-alpha release (#6796). Upstream: alpha 1 2026-07-17, alpha 2 2026-10-06 (https://github.com/Alinto/SOGo6-UI/releases). No beta date published. | DAV paths, authentication hooks and database change with it; keep the SOGo dependency behind one adapter. |
| ActiveSync in SOGo 6 | Removal announced 2025-09-29, reversed 2025-11-26: "ActiveSync support may arrive after the first release" (https://www.sogo.nu/news/2025/sogo-v6-november.html). | mailcow must keep ActiveSync alive somehow; do not depend on it and do not try to replace it. |
| Web logins only through the mailcow login | Direct SOGo login disabled 2025-03-25; enforced by the server since 2026-12 (https://mailcow.email/posts/2025/release-2025-03/, https://mailcow.email/posts/2026/release-2026-12/). After login, users with `sogo_access` are redirected to `/SOGo/so/` (`mailcow-dockerized/data/web/index.php:15`), and the default "Webmail" app link points to `/SOGo/so` (`data/web/inc/vars.inc.php:133-140`). | Matches the owner's "no login UI"; there is no hook to redirect to another webmail, so entry needs an app link or a proxy rule. |
| Identity providers, forced two-factor setup, app passwords | Keycloak, LDAP and generic OIDC since 2025-03; "2FA protected mailboxes will need an app password for authentication with mail protocols"; forced two-factor setup since 2026-03. | A password typed at the mailcow login may not be usable for IMAP. Pass-through needs a design that does not rely on the web password (topic 02). |
| OAuth bearer login for IMAP and SMTP | #6673 open, labelled "undecided"; community PR #7656 (2026-11-13) adds OAUTHBEARER and XOAUTH2. | Not available today; do not plan on it. |
| nginx | Templates generated with Jinja2 since 2025-01; custom sites still included (`data/conf/nginx/templates/sites-default.conf.j2:304`). Since 2026-11 custom locations are limited to 64 MB unless they set `client_max_body_size` (`sites-default.conf.j2:26`, https://mailcow.email/posts/2026/release-2026-11/). | Use an own server block or set the body size explicitly, or large attachments fail with 413. |
| API | Multiple API keys and locked "service keys" from `mailcow.conf` since 2026-11 (`mailcow-dockerized/generate_config.sh:416-424`). "API for domain admins and users" is planned (https://mailcow.email/roadmap/, updated 2026-12-16). | A read-only service key fits the "configuration files only" rule; a user-scoped API does not exist yet. |
| Per-mailbox limits for ActiveSync and DAV; configurable send permissions for aliases | 2026-01 (PRs #7022 and #7021). | Calendar access may be denied per mailbox; alias sending rules are now configurable (topic 03). |
| Groups, shared mailboxes, send-as for groups, SOGo group calendars | 2026-11 (PR #7566). | New identity type "group address"; group calendars exist only in SOGo. |
| Dovecot 2.4 | "In development" on the roadmap. PR #6692 is still a draft, opened 2025-08-28 by DerLinkman, last author activity 2026-03-04; issue #7554 notes that mailcow is "stuck" on 2.3.21.1. | Sieve paths and the Lua authentication script will change when it lands, date unknown (topic 04). |
| JMAP | "Planned" on the roadmap; #7314 has no maintainer answer and Dovecot has no JMAP. | No near-term effect. If it arrives, JMAP clients such as Bulwark fit mailcow directly. |
| Compose profiles instead of `SKIP_*` | "In development" on the roadmap. | The way optional containers are declared will change; keep the override file minimal. |

### 2.2 SOGo capabilities users say they cannot live without

| Rank | Capability | Evidence | What it means for cowlook |
|---|---|---|---|
| 1 | ActiveSync: push and one-step setup on phone mail apps, Outlook on Windows | SOGo reversed its removal after protests: "ActiveSync is the only protocol natively supported by first party apps on iOS and Android, with a one-step configuration". "This would be a massive feature loss and in my opinion an argument not using mailcow / sogo anymore" (#6796, 6 upvotes); "the most important change I've seen for my users" (#6796). A mailcow user on the SOGo list sets up iOS as "Exchange" "so that push works rather than a minimum 15-minute fetch cycle" (https://www.mail-archive.com/users@sogo.nu/msg34143.html). mailcow's autodiscover offers ActiveSync to Outlook on Windows by default (`docs/manual-guides/u_e-autodiscover_config.en.md:16-18`). Sizing advice assumes "15 phones (EAS enabled)" (`prerequisite-system.en.md:34`). 201 mailcow issues mention ActiveSync. Dissent: #4594, and "I don't need EAS/Active Sync" (#6055). | Out of scope for any webmail. SOGo must keep running. |
| 2 | CalDAV and CardDAV server | "SOGo is required for much of the functionality, like the ActiveSync, support for CalDAV and CardDAV" (#2375, 2019). "It's a pretty good, standards-compliant DAV server" (#4971). 103 issues mention CalDAV, 81 CardDAV. | Use SOGo as the calendar and contact store for mailcow accounts. A separate store would recreate the Nextcloud complaint. |
| 3 | Shared and group calendars and address books, resources, invitations | 2026-11 groups: "calendars and address books for groups in SOGo" (https://mailcow.email/posts/2026/10-years-mailcow/). Open requests #4699 (resources), #7744 (invitations from alias domains). Forum: shared calendars appear on iOS automatically only through ActiveSync (https://community.mailcow.email/d/4798-mailcowconf-config-options-explanation, snippet only). | The calendar must show subscribed and group calendars and handle invitations. Managing sharing rights is SOGo-specific; a link back to SOGo is an acceptable first step. |
| 4 | Sieve filters, vacation, forward | Enabled in mailcow's SOGo configuration (`data/conf/sogo/sogo.conf:17`, `:80`, `:82`). A recurring complaint about other clients lacking it (#1461) and about SOGo's rigidity (#4971, #13). | Baseline feature. Must coexist with scripts written by SOGo or by hand. |
| 5 | Single sign-on from the mailcow login, admin "log in as user", two-factor rules | Direct SOGo login removed in 2025-03. #6428 (8 upvotes) asks for a user choice of landing page; #740 "2FA in SOGo" (86 comments); #3849 asked for admin login into Roundcube. | Required for parity. No other add-on has a supported equivalent: Bulwark's proxy states "Single sign-on doesn't work", Roundcube's admin login relies on patched mailcow files, Astral Mail drives mailcow's login page from outside. |
| 6 | Automatic identities from aliases, global address list | mailcow feeds `aliases`, `ad_aliases` and `ext_acl` to SOGo as mail fields and defines a per-domain "GAL" (`data/Dockerfiles/sogo/bootstrap-sogo.sh:83-87`, `:99-100`). #7451 (aliases in the address list), #7667 (group mailbox as identity). | Identities must appear without user set-up; autocomplete needs the address list. |
| 7 | Additional external IMAP accounts | Enabled by mailcow (`sogo.conf:49`). One user moved to SnappyMail for "support for multiple accounts" (#6055). | Already a core cowlook goal. |
| 8 | Mailbox delegation, S/MIME, TOTP inside SOGo | 22 issues mention delegation; S/MIME fixes still land (PR #7776). | Later phases; confirm with the owner. |

Method: explicit statements first, then reaction counts, then maintainer investment, then issue counts (a noisy proxy).

### 2.3 Comparison of alternatives

Table A: established projects. Versions and dates are the latest releases on 2026-12-26 (GitHub release feeds).

| Product, latest release | Stack, licence | Mail, calendar, contacts | Rules UI | Several accounts | Identities, any-address sending | Dark mode, mobile | Use with mailcow | Main weaknesses |
|---|---|---|---|---|---|---|---|---|
| SOGo 5.12.14 (2026-11-24) | Objective-C, AngularJS; GPL-2.0 | All three, plus DAV server and ActiveSync | Form-based Sieve, takes over the active script | Auxiliary IMAP accounts, no unified inbox (no such UI string in `sogo/UI/MailerUI`) | Several identities; custom From is switched on by mailcow (`sogo.conf:51`) but still rejected for catch-all and tagged addresses (#5836) | No dark mode; responsive | Built in: SQL view, auth through nginx, auto identities | See 2.1; upstream does "only patches and bugfixes" for SOGo 5 (2025-09-29) |
| SOGo 6.0.0-alpha2 (2026-10-06) | Next.js 16, React 19, Radix, Tailwind; Python Flask API; GPL-3.0 | Mail mostly done; calendar and contacts partial; DAV and ActiveSync servers 0% | Sieve filters and vacation mostly done | External accounts done | Identities done; sender check option 0% | Theme and service-worker libraries present (`next-themes`, `serwist`) | Not integrated yet | Alpha, "not suitable for a production environment"; data migration from v5 at 0% |
| Roundcube 1.7.7 (2026-11-23) | PHP, jQuery, Bootstrap; GPL-3.0+ | Mail and address book; calendar only through third-party Kolab plugin | `managesieve` plugin: forms plus raw editor | None in core (no account plugin in `roundcubemail/plugins/`) | `identities_level` 0 lets users add any address (`roundcubemail/config/defaults.inc.php:809-815`); third-party `custom_from` gives a free-text From and reply-from-recipient | Dark mode and responsive layout (`skins/elastic/meta.json:11`) | Documented by mailcow: IMAP password login, CardDAV to SOGo, password change through the API, admin login by patching mailcow files (`docs/third_party/roundcube/third_party-roundcube.en.md`) | No calendar, no aggregation; the admin-login patch broke the admin UI in 2026-11 (#7601) |
| SnappyMail 3.3.3.1 (2026-12-17) | PHP 8.2, Knockout-based JS; AGPL-3.0 | Mail, contacts; no calendar in its README | "Advanced Sieve scripts editor" | Additional accounts by switching, no unified inbox (UNVERIFIED, from memory) | Several identities; "Set Sender" | Dark mode; responsive | No official guide; IMAP password login in its own container | One lead maintainer; no calendar |
| Cypht 2.15.0 (2026-11-23) | PHP modules; LGPL-2.1 | Mail; a `calendar` module (scope n/v); local, LDAP and Gmail contacts | Sieve filter module | Yes: combined inbox, unread, flagged and search over IMAP, JMAP and EWS accounts | "Profiles" pair IMAP and SMTP accounts with a signature and reply-to | Themes; mobile n/v | None documented | Plain UI; no DAV; no shared calendars |
| Bulwark 1.25.2 (2026-12-25) with legacy-proxy 1.2 | Next.js 16, React 19, Tailwind, own JMAP client; proxy on Node.js with SQLite; AGPL-3.0 | All three plus files on Stalwart; through the proxy: mail, filters, contacts and calendars "as far as the mail server offers them" | Visual rule builder with live match count, raw editor, keeps a marked "Server rules" block | Up to 50 accounts; unified inbox across accounts if the admin allows it; no cross-account calendar | Identities with sub-addressing; reply from the address a message was sent to, including "Any address on my domains"; From can be typed | Light and dark themes; mobile layout, PWA, beta phone apps | Proxy README names mailcow, but docs say tests "were not run against a real mailcow"; proxy stores mail passwords encrypted; "Single sign-on doesn't work"; calendars and contacts "can't be shared" | Nine months old; three security releases on 2026-12-25; no Microsoft 365; "no third-party security audit" |
| Nextcloud Mail 5.13.8, 6.0.0-rc.2 (2026-12-22) and Calendar 6.7.2 | PHP app inside Nextcloud (the clone requires Nextcloud 33 to 36), Vue 3 from 6.0; AGPL-3.0 (`nextcloud-mail/appinfo/info.xml:38`, `:56`) | All three inside Nextcloud | Filter builder plus Sieve (`lib/Service/MailFilter`); out-of-office | Yes: "Multiple mail accounts [...] a nice unified inbox" (`README.md`) | Aliases per account; provisioning from LDAP | Nextcloud themes; responsive | Sign-in to Nextcloud through mailcow OAuth2 (`docs/third_party/nextcloud/third_party-nextcloud.en.md:41-50`); mail still needs a password or provisioning (Dovecot master user since 5.13.0) | Needs a full Nextcloud; calendars live in Nextcloud, not SOGo; mailcow removed its helper script in 2025 |
| grommunio Web 5.3 (2026-12-18) | PHP 8.2 with the `mapi` extension, JS client descended from Zarafa/Kopano WebApp; AGPL-3.0 | Mail, calendar, contacts, tasks, notes | Outlook-style rules, delegates, out of office | n/a (own store) | n/v | Light and dark mode; PWA | Not usable: "Required backend: gromox-zcore" | Replaces the mail stack |
| Carbonio CE (mails UI 1.54.7, 2026-12-23) | React modules; AGPL-3.0 | Mail, calendar, contacts and more | Filters (details n/v) | n/a (own store) | n/v | n/v | Not usable: needs a Carbonio installation | Replaces the mail stack |
| Zimbra 10.1 (community builds) | Java server; classic web client under CPAL | Mail, calendar, contacts | Filters | n/a (own store) | Personas (n/v) | Modern UI only in the paid edition (secondary sources) | Not usable | No vendor builds of the open-source edition; replaces the mail stack |
| OX App Suite 8.55 (2026-12-02) | Java middleware, JS UI; AGPL-3.0 per vendor page | Mail on IMAP, calendar, contacts | Filters (n/v) | External accounts (n/v) | n/v | n/v | Theoretically on Dovecot, but version 8 expects Kubernetes and a subscription | No community product for v8 (secondary sources) |
| Mailspring 2.0.3 (2026-12-24) | Electron and React UI, C++ sync engine; GPL-3.0 | Desktop: mail; calendar and contacts new in 2.0 | Mail rules | Unified inbox | n/v | Themes; desktop only | As an IMAP and CalDAV client | Not a web client |
| Wino Mail 2.2.23 (2026-12-26) | .NET with native UI per platform; GPL-3.0 | Desktop: mail, calendar, contacts, tasks over IMAP, Gmail, Microsoft 365, Exchange, CalDAV | Mail filters | "Account groups" with one combined inbox | Aliases with source and send capability (`Wino-Mail/src/Wino.Core.Domain/Entities/Mail/MailAccountAlias.cs:10-55`) | Light and dark; desktop only | As an IMAP and CalDAV client | Not a web client; copyleft |

Table B: small projects active in 2026: seven that target mailcow specifically and one generic .NET client. All have 0 to 5 GitHub stars and were assessed from their READMEs only.

| Project | Stack, licence | Approach | Notable |
|---|---|---|---|
| jr551/mailcow-rest-api v0.29.0 (2026-11-24) | Node.js API, Svelte client; MIT | One container: REST and OpenAPI over IMAP, SMTP, Sieve, SOGo CalDAV and mailcow's database; bundled webmail with an "Outlook" skin (default) and a "Gmail" skin | States the goal "a faithful clone of Outlook.com webmail" and keeps a parity audit (`webmail/docs/OUTLOOK-PARITY.md`); added Focused/Other tabs in v0.27 and removed them in v0.29; also AI, file storage, webhooks, tracking pixels |
| wcws-hq/astral-mail (2026-12) | Node.js; AGPL-3.0 | Front end over mailcow's login page and SOGo's web endpoints; never stores the password; phone apps | Admits "mailcow does not publish its login page and SOGo endpoints as a stable interface"; warns that mailcow "may have banned the address of this computer" |
| innovayse/innovayse-email (2026-09) | ASP.NET Core on .NET 9 with MailKit; Nuxt 4 client; MIT | Gmail-style mail-only client "without SOGo or Roundcube" | The only .NET and MailKit project found for mailcow; one mailbox per session |
| rotomic/rotomail (2026-06) | Bun, Hono, React; Apache-2.0 | Stateless: credentials in a sealed cookie, no database | Fork of a Cloudflare sample with the AI parts removed; polling instead of push |
| isi1988/Mailfold v0.1.0 (2026-07) | Go, React; PolyForm Noncommercial | Admin panel plus webmail on the mailcow API | Open-core; not free for commercial use |
| RubsNeto/rn-openmail 1.2.0 (2026-08) | JavaScript and CSS; GPL | Restyles the mailcow UI and SOGo, with backup and rollback installer | A skin, not a client |
| motwok/mailcow-roundcube (2026-12) | PHP, shell; AGPL-3.0 | Roundcube as a Compose extension | "WORK IN PROGRESS"; single sign-on is on its to-do list |
| simonsoanes/Webmail "Nullify.WebMail" (2026-11) | .NET 11, Blazor Server, SQLite or PostgreSQL; Apache-2.0 | Generic IMAP, SMTP, ManageSieve, CalDAV, CardDAV client with hand-written protocol code; per-domain server mapping; no password database | Not mailcow-specific. Design note of 2026-10-23 records the switch from Blazor WebAssembly plus API to Blazor Server |

### 2.4 Outlook look-alikes, component demos and .NET prior art

| Reference | What it is | Worth studying for |
|---|---|---|
| jr551/mailcow-rest-api (MIT) | Outlook-skin webmail for mailcow, see Table B | Its Outlook parity audit, reading-pane options and API route list (https://github.com/jr551/mailcow-rest-api) |
| grommunio Web (AGPL-3.0) | In this author's assessment the most complete Outlook-style open-source web client (Zarafa/Kopano WebApp lineage); needs its own MAPI server | Rules, delegates, categories and calendar dialogs (https://github.com/grommunio/grommunio-web) |
| Megabit/BlazoriseOutlookClone (MIT, 42 stars) | "Outlook-like UI built entirely with Blazorise", Fluent 2 theming, light and dark | Blazor layout of folder pane, list and reading pane; no back end (https://github.com/Megabit/BlazoriseOutlookClone) |
| Syncfusion showcase-webmail | Outlook-inspired demo for JavaScript, Angular, ASP.NET Core and MVC; no Blazor variant listed; commercial components | Layout ideas only (https://github.com/syncfusion/showcase-webmail) |
| simonsoanes/Webmail (Apache-2.0) | Blazor Server webmail on .NET 11 | Sandboxed message display, credential handling, per-domain server mapping, the reasons for leaving WebAssembly (https://github.com/simonsoanes/Webmail/blob/master/docs/design.md) |
| Wino Mail (GPL-3.0) | .NET mail, calendar and contacts client with provider projects `Wino.Providers.Imap`, `.Gmail`, `.Outlook`, `.Exchange`, `.Dav` | Provider abstraction, alias model, calendar model. Read for ideas only; copying code would bind cowlook to GPL-3.0 |
| Bulwark and legacy-proxy (AGPL-3.0) | Modern React client plus a protocol-translating middleman | Rule builder, cross-account views, dark-mode recolouring of HTML mail, credential vault and app-password logic (https://docs.bulwarkmail.org/imap-proxy/security) |
| SOGo 6 UI (GPL-3.0) | Next.js client on Radix components with `react-big-calendar` | The REST API of what will probably become mailcow's bundled groupware (https://github.com/Alinto/SOGo6-server) |
| aksoftware98/BlazorOutlookCalendar (79 stars) | Blazor WebAssembly calendar on Microsoft Graph | Small Graph calendar sample |
| microsoft/fluentui-blazor | Component library (MIT, `fluentui-blazor/LICENSE.TXT:1`) | No mail or Outlook sample in the repository (searched `examples/`) |

Not found: any DevExpress or Telerik open mail-client sample; any open-source Blazor WebAssembly webmail with real users.

### 2.5 Differentiators, must-not-regress list and scope traps

**Differentiators** (each maps to a documented gap)

1. Outlook-web look and behaviour on a standard IMAP back end. Among established projects only grommunio Web looks like Outlook, and it needs its own server; the only attempt on IMAP is the two-star jr551 project.
2. One UI over several servers, including Microsoft 365 through Graph. Cypht aggregates mail only; Bulwark's proxy states "Microsoft 365 and Outlook.com don't work"; SOGo and Roundcube have no unified view.
3. One calendar view over several servers (section 2.6).
4. Wildcard identities driven by the server's sender rules: the gap in #5836.
5. Single sign-on with mailcow and no separate login page.
6. Rules that respect existing Sieve scripts and mailcow's global filters.
7. Real dark mode, including HTML mail, and a message list that stays fast on very large folders.
8. One .NET container with configuration files only. The mailcow-specific projects run on Node, Bun, Go or PHP, apart from one .NET 9 API paired with a Vue client.

**Must not regress against SOGo in mailcow**

| Area | Requirement | Source |
|---|---|---|
| Device sync | ActiveSync, CalDAV and CardDAV endpoints keep working: SOGo stays enabled | `generate_config.sh:340` |
| Calendar data | Events and contacts for mailcow accounts stay in SOGo, so phones see the same data | #4971 (Nextcloud complaint) |
| Sign-in | Entry from the mailcow login without a second password prompt; respects `sogo_access`-style per-user switches, forced two-factor setup and logout | `data/web/index.php:15`, #7369 |
| Brute-force protection | Failed logins must reach mailcow's netfilter with the real client address, and the add-on's own address must never get banned | `third_party-roundcube.en.md:490-531`; Astral Mail README |
| Identities | Aliases, alias-domain addresses and send-as grants appear automatically; group addresses since 2026-11 | `bootstrap-sogo.sh:83-87` |
| Address completion | Per-domain global address list | `bootstrap-sogo.sh:99-100` |
| Filters | Vacation, forward and filters; no silent replacement of a foreign script | `Localizable.strings:509-511` |
| Sharing | Shared and group calendars and address books are visible; invitations can be answered | 2026-11 release notes |
| External accounts | Users can add further IMAP accounts where the operator allows it | `sogo.conf:49` |
| Upgrade safety | No edits inside mailcow's tree; survive `update.sh` | #7601, jr551 README ("mailcow's tree (which `update.sh` resets)") |
| Languages and mobile | German and English at least; usable on a phone | SOGo and mailcow are both multilingual and responsive |
| Footprint | Users count RAM per container; an extra application container plus a PostgreSQL container will be noticed | #6055 |

**Scope traps other projects fell into**

| Trap | What happened |
|---|---|
| Parity before release | SOGo 6: announced February 2025 with the goal "to cover all SOGo 5 functionalities"; first alpha July 2026; DAV and ActiveSync still 0% (https://www.sogo.nu/files/docs/v6/SOGo6-DevDoc/alpha/SOGo6Plan.html, "Last update: 2026/06/02", possibly stale). |
| Promising a suite | Roundcube Next raised US$103,541 in 2015 for mail plus calendar, chat and files and was never released (https://en.wikipedia.org/wiki/Roundcube, https://www.phoronix.com/scan.php?page=news_item&px=RoundCube-Next-Drags-On). |
| Becoming the groupware server | SOGo carries a DAV server and ActiveSync; ActiveSync was the part upstream wanted to drop "for performance and troubleshooting reasons". |
| Cloning Outlook features that need a classifier | jr551 shipped Focused/Other tabs in v0.27.0 and removed them in v0.29.0. |
| Calendar details | Mailspring 2.0: "The community spent months refining the hard stuff: recurrence exceptions, proposed times, RSVPs across providers". FluidCalendar (Google, Outlook, CalDAV) labels itself "VERY BUGGY". |
| Any-address sending | Thunderbird's first catch-all patch was rejected as "far too complex for the perceived advantage"; the shipped version broke forwarding and newsgroup replies and still has open bugs for reply-all and for calendar invitations (https://bugzilla.mozilla.org/show_bug.cgi?id=1518025). |
| Patching the host product | mailcow's own Roundcube guide edits `mailbox.js`, PHP and Twig files for admin login; after 2026-11 this left the admin UI empty (#7601, #7677). |
| Unstable private interfaces | Astral Mail drives SOGo's web endpoints and warns they are not a stable interface; jr551 reads mailcow's database directly. |
| Credentials for background work | Bulwark's proxy: "To watch for new mail, the proxy stores the mail passwords, encrypted", with a vault key, per-table keys and a 24-hour state machine for app passwords. Nullify.WebMail avoids storage and therefore signs everyone out on restart. |
| WebAssembly plus API plumbing | Nullify.WebMail dropped its "ASP.NET Core host + standalone Blazor WebAssembly client" for Blazor Server because its server-side HTTP loopback "cannot carry or set the browser's auth cookie". This was a design error, not a platform limit, but it shows where the effort goes. |
| Feature sprawl | jr551: AI, text-to-speech, web search, file storage, webhooks, tracking pixels. Mailspring 2.0 and Wino added AI assistants. Bulwark, the fastest-growing project, states it "has no AI features". |
| Vendor withdrawal | Zimbra stopped publishing open-source builds; RainLoop stalled in 2022 and lives on only as the SnappyMail fork. Relevant if cowlook depends on SOGo-specific behaviour. |

### 2.6 Requested features with little or no open-source precedent

| Feature in the owner's request | Precedent | Design references |
|---|---|---|
| Wildcard identities ("send as any") | No open-source webmail has a first-class, rule-aware version. SOGo refuses it (#5836). | Fastmail: a `*@domain` alias makes the local part of From editable (https://www.fastmail.help/hc/en-us/articles/1500000277942-Catch-all-wildcard-aliases); a 2019 user report says replies did not pre-fill the receiving address (search snippet). Thunderbird: "Reply from this identity when delivery headers match" with patterns such as `*@example.org` (bug 1518025). Roundcube `custom_from`: a button turns the identity list into a text box and replies default to the address the mail was sent to (https://github.com/r3c/custom_from); the core `identity_select` plugin picks the identity from headers such as `Delivered-To` (`roundcubemail/plugins/identity_select/identity_select.php:4-13`). Bulwark: "Any address on my domains" (https://docs.bulwarkmail.org/features/email). Wino's alias model with source and send capability. mailcow's sender rules are covered by topic 03. |
| Unified calendar over several servers | Desktop only: Thunderbird, Mailspring 2.0, Wino Mail. Web: FluidCalendar (MIT, self-described as buggy). Bulwark documents no cross-account calendar. Nextcloud Calendar and SOGo 5 show their own server's calendars plus subscribed read-only feeds (UNVERIFIED, from memory). | Outlook on the web itself (topic 12); Mailspring and Wino for the provider-neutral event model; FluidCalendar's Google, Outlook and CalDAV connectors (https://github.com/dotnetfactory/fluid-calendar). |
| One API over IMAP servers and Microsoft Graph | Cypht (IMAP, JMAP, EWS in PHP), Wino Mail (.NET, desktop), Bulwark's proxy (JMAP as the unified API over IMAP only), jr551 (REST over one mailcow). None combines IMAP and Graph behind a web API. | Bulwark's reference page lists exactly which JMAP semantics do not survive IMAP: one folder per message, new identifiers after a move, change tracking limited to a log (https://docs.bulwarkmail.org/imap-proxy/reference). |
| Authentication passed through with no login UI, plus background sync | SOGo inside mailcow (private mechanism). Nextcloud Mail provisioning with a Dovecot master user (`nextcloud-mail/CHANGELOG.md`, 5.13.0). Roundcube with `dovecot_impersonate` (`third_party-roundcube.en.md:554-632`). | Bulwark's vault and token rules; jr551's hand-off button injected by the reverse proxy; the community Lua approach in #6673. Topic 02 owns the decision. |
| Outlook-style rules on Sieve and on Graph | Roundcube `managesieve`, SOGo, Bulwark's builder (keeps foreign and server blocks), grommunio (MAPI rules). None maps one rule model to both Sieve and Graph. | Bulwark's filter documentation (https://docs.bulwarkmail.org/features/email/filters); topic 07. |
| Servers declared only in configuration files | Common: Bulwark `providers.json` with routing by domain, Nullify's domain table, Roundcube's config file. | Low risk. |
| Blazor WebAssembly mail client | None in production use found. | BlazoriseOutlookClone for layout; Nullify.WebMail for .NET mail handling. |

## 3. Implications and recommendations for cowlook

**Positioning options**

| Option | Benefit | Cost or risk | Verdict |
|---|---|---|---|
| A. Outlook-style unified client; SOGo stays as headless DAV and ActiveSync back end | Keeps everything users refuse to lose; matches the maintainers' model of add-ons; smallest server-side scope | Depends on SOGo 5 now and SOGo 6 later | Recommended |
| B. Remove SOGo (`SKIP_SOGO=y`) and bring an own calendar store | Lower RAM, full control | Unsupported switch that maintainers wanted to drop; loses ActiveSync and mailcow's group calendars; turns cowlook into a groupware server | Reject |
| C. Adopt Bulwark with its proxy, or Roundcube, and restyle it | Working software quickly | Not .NET or Blazor; AGPL or PHP; no Graph; no single sign-on in proxy mode; contradicts the owner's request | Reject as a base, keep as benchmark |
| D. Wait for SOGo 6 and build on its REST API | One back end for mail, calendar and contacts | No release date, API still changing, mailcow-only, GPL server | Not now; keep an adapter seam so SOGo 6 can become a provider later |

**Recommended scope order**, derived from the ranking in 2.2 and the traps in 2.5

1. mailcow account, single sign-on, mail (folder pane, virtualised list, reading pane, compose), identities including wildcard, dark mode, view settings, German and English. This alone answers the top three SOGo complaints.
2. Rules with vacation and forward on ManageSieve, non-destructive.
3. Calendar and contact completion on SOGo's CalDAV and CardDAV, including subscribed and group calendars and invitation replies.
4. Further IMAP servers from configuration, with unified inbox.
5. Microsoft Graph mail and calendar, then the overlaid multi-server calendar.

Design the provider abstraction and the unified API in step 1 (Wino's provider-per-back-end layout is the reference), but implement providers in this order.

**Integration rules taken from other projects' failures**

- Touch nothing inside the mailcow tree. Use `docker-compose.override.yml`, an nginx server block or `site.*.custom` file with an explicit body size, an app link, and an API service key from `mailcow.conf`.
- Do not read mailcow's database and do not call SOGo's web endpoints; use the mailcow API and DAV.
- Forward the client address to Dovecot and rate-limit before mailcow does.
- Treat "Outlook look and feel" as familiar layout and behaviour, not a pixel copy: no Microsoft logos, product names or bundled Segoe fonts (legal position UNVERIFIED; get advice before public distribution).
- Write a one-page "not in scope" list now: ActiveSync, DAV server, Focused Inbox, AI features, file storage, plugin system, admin UI, native phone apps.

**Benchmarks to match or beat**: Bulwark's rule builder and cross-account views, Roundcube with `custom_from` for any-address sending, SOGo's automatic identities, jr551's Outlook parity list.

## 4. Risks, unknowns, and what needs an empirical spike

| Risk or unknown | Severity | Mitigation or spike |
|---|---|---|
| SOGo 6 lands in mailcow with a modern UI and dark mode and removes the main reason to switch | High | Lead with multi-server aggregation, Outlook familiarity and wildcard identities; track SOGo 6 releases each quarter |
| SOGo 6 changes DAV URLs, sharing behaviour and sign-on hooks | Medium | One SOGo adapter; spike: run cowlook's DAV client against SOGo 6 alpha once its DAV server exists |
| Bulwark with legacy-proxy becomes the community's default answer for mailcow | Medium | It lacks Graph, single sign-on and shared calendars today; re-check every quarter |
| Pass-through authentication conflicts with background sync, app passwords, forced two-factor setup and identity-provider logins | High | Topic 02; spike against a mailcow instance with two-factor and OIDC users |
| Sharing and delegation management through CalDAV is SOGo-specific | Medium | Spike: list, subscribe and change rights on a SOGo shared calendar via WebDAV ACL; fall back to a link into SOGo |
| Any-address sending edge cases: reply-all, invitations, display name, SPF and DKIM alignment | Medium | Write the Thunderbird bug list as test cases before designing the composer |
| mailcow updates break the add-on (nginx templates, body limits, Compose profiles, Dovecot 2.4) | Medium | Nightly smoke test against mailcow nightly; keep the override minimal |
| No reference implementation of a Blazor WebAssembly mail client | Medium | Early spike on list virtualisation with 100,000 messages and on sandboxed HTML mail (topics 13 to 15) |
| Copyleft contamination from studying Wino (GPL), Bulwark (AGPL) or SOGo (GPL) | Low | Read for design only; record a licence decision for cowlook |

Unknown and not resolved here: SOGo 6 release dates; when Dovecot 2.4 will reach mailcow (draft PR #6692); how mailcow intends to provide JMAP; size of the mailcow user base that wants an Outlook-style client (only indirect signals: 22 upvotes for an alternative webmail, seven hobby projects in one year).

## 5. Open questions for the product owner

1. Is it acceptable that SOGo keeps running headless as the calendar, contact and ActiveSync back end, so that cowlook replaces only its web interface?
2. Should cowlook be published as open source, and under which licence? This decides how freely GPL and AGPL prior art may be reused and whether the mailcow community can adopt it.
3. How close must the Outlook resemblance be: familiar layout and behaviour, or a near copy including features such as Focused Inbox?
4. May the first release cover a single mailcow server, with further IMAP servers and Microsoft 365 following in later releases, provided the API is multi-server from the start?
5. Is managing calendar sharing and delegation inside cowlook required, or is a link to SOGo's own dialogs acceptable at first?
6. Is a server-side store of user credentials (encrypted) acceptable for background sync, or must sync run only while the user is signed in?

## 6. Source index

**Cloned sources** (read-only, under `/home/vscode/cowlook/research`)

- `mailcow-dockerized` @ 2dbcac6 (2026-12-17): `generate_config.sh:340-341`, `:416-424`; `data/web/index.php:15-16`; `data/web/inc/vars.inc.php:133-140`; `data/conf/nginx/templates/sites-default.conf.j2:25-26`, `:304`; `data/conf/sogo/sogo.conf:17`, `:49`, `:51`, `:80`, `:82`; `data/Dockerfiles/sogo/bootstrap-sogo.sh:83-87`, `:99-100`.
- `mailcow-dockerized-docs` @ 9798373: `docs/third_party/roundcube/third_party-roundcube.en.md` (lines 95-99, 186-203, 444-477, 490-531, 554-632); `docs/third_party/nextcloud/third_party-nextcloud.en.md:14`, `:41-50`; `docs/getstarted/prerequisite-system.en.md:30`, `:34`; `docs/manual-guides/mailcow-UI/u_e-mailcow_ui-api.en.md:17-47`; `docs/manual-guides/u_e-autodiscover_config.en.md:16-18`.
- `sogo` @ 9e2adee (5.12.14): `UI/PreferencesUI/English.lproj/Localizable.strings:509-511`; `UI/MailerUI/English.lproj/Localizable.strings` (searched for a unified inbox, none); `Documentation/SOGoInstallationGuide.asciidoc:2735`, `:2986` (auxiliary accounts, custom From).
- `roundcubemail` @ 59c64c8: `config/defaults.inc.php:809-815`; `skins/elastic/meta.json:11`; `plugins/identity_select/identity_select.php:4-13`; `plugins/` (listing); `CHANGELOG.md`.
- `nextcloud-mail` @ 5d0a91f: `appinfo/info.xml:37-38`, `:55-56`; `README.md`; `CHANGELOG.md` (6.0.0, 5.13.0, 5.11.0); `lib/Service/MailFilter/`.
- `Wino-Mail` @ da19d39: `README.md`; `LICENSE.md`; `src/Wino.Core.Domain/Entities/Mail/MailAccountAlias.cs:10-55`; `src/Wino.Providers.*`.
- `fluentui-blazor` @ feb48a6: `LICENSE.TXT:1`; `examples/` (searched, no mail sample).

**mailcow** (issues at `https://github.com/mailcow/mailcow-dockerized/issues/<n>`)

- Issues and pull requests: 13, 120, 393, 740, 785, 1461, 2375, 3849, 4011, 4594, 4699, 4971, 5836, 6055, 6428, 6673, 6692, 6796, 7021, 7022, 7105, 7110, 7236, 7292, 7314, 7369, 7382, 7451, 7458, 7554, 7566, 7601, 7656, 7664, 7667, 7677, 7709, 7744, 7776, 7826.
- https://mailcow.email/roadmap/ (updated 2026-12-16)
- https://mailcow.email/posts/2026/10-years-mailcow/ (2026-12-09)
- https://mailcow.email/posts/2026/mailcow-moo-ments-2026/ (2026-12-22)
- https://mailcow.email/posts/2026/release-2026-12/, `/release-2026-11/`, `/release-2026-10/`, `/release-2026-03/`, `/release-2026-01/`
- https://mailcow.email/posts/2026/derlinkman-leave/ (2026-04-24)
- https://mailcow.email/posts/2025/release-2025-03/, https://mailcow.email/posts/2025/release-2025-01/
- Forum threads, search snippets only: https://community.mailcow.email/d/2500-sogo-dark-mode, `/d/6174-sogo-dark-mode-for-mailcow-update-safe-resizable-panes-text-size-per-area`, `/d/1030-sogo-allow-dynamic-from-address`, `/d/875-send-from-an-alias-catchall`, `/d/4798-mailcowconf-config-options-explanation`, `/d/5490-increasing-activesync-resources`

**SOGo**

- https://www.sogo.nu/news/2025/sogo-v6-septembre.html (2025-09-29), https://www.sogo.nu/news/2025/sogo-v6-november.html (2025-11-26), https://www.sogo.nu/news/2026/sogo-v6-public-release.html (2026-07-17)
- https://www.sogo.nu/support/faq/sogo6-activesync.html
- https://www.sogo.nu/files/docs/v6/SOGo6-DevDoc/alpha/SOGo6Plan.html
- https://github.com/Alinto/SOGo6-UI (README, `package.json`, releases), https://github.com/Alinto/SOGo6-server (README, releases), https://github.com/Alinto/sogo/releases (5.12.10 to 5.12.14)
- https://www.mail-archive.com/users@sogo.nu/msg34143.html

**Alternatives**

- Roundcube: https://github.com/roundcube/roundcubemail/releases, https://github.com/r3c/custom_from
- SnappyMail: https://github.com/the-djmaze/snappymail (README, releases), https://snappymail.eu/comparison
- Cypht: https://github.com/cypht-org/cypht (README, `.env.example`, LICENSE), https://cypht.org/features
- Bulwark: https://github.com/bulwarkmail/webmail, https://github.com/bulwarkmail/legacy-proxy, https://docs.bulwarkmail.org/guides/multi-account, `/features/email`, `/features/email/filters`, `/imap-proxy`, `/imap-proxy/reference`, `/imap-proxy/security`
- grommunio Web: https://github.com/grommunio/grommunio-web (README.rst)
- Carbonio: https://github.com/zextras/carbonio-mails-ui
- Zimbra and OX App Suite: secondary sources only (https://en.wikipedia.org/wiki/Zimbra, https://github.com/maldua/zimbra-foss, https://ox.io/licenses-ox-app-suite/, https://www.linoxa.de/wissen/open-xchange/)
- Mailspring: https://github.com/Foundry376/Mailspring
- Modoboa, Twake Mail, Horde, Stalwart (release feeds only; Stalwart's own webmail is announced but not shipped: https://stalw.art/blog/roadmap/)
- mailcow-specific: https://github.com/jr551/mailcow-rest-api (README, `webmail/docs/OUTLOOK-PARITY.md`), https://github.com/wcws-hq/astral-mail, https://github.com/innovayse/innovayse-email, https://github.com/rotomic/rotomail, https://github.com/isi1988/Mailfold, https://github.com/RubsNeto/rn-openmail, https://github.com/motwok/mailcow-roundcube, https://github.com/Sub-7/mailcow-sogo-darkmode

**Outlook look-alikes, .NET and design references**

- https://github.com/simonsoanes/Webmail (README, `docs/design.md`)
- https://github.com/Megabit/BlazoriseOutlookClone
- https://github.com/syncfusion/showcase-webmail
- https://github.com/dotnetfactory/fluid-calendar
- https://bugzilla.mozilla.org/show_bug.cgi?id=1518025
- https://www.fastmail.help/hc/en-us/articles/1500000277942-Catch-all-wildcard-aliases (search snippet)
- https://en.wikipedia.org/wiki/Roundcube, https://www.phoronix.com/scan.php?page=news_item&px=RoundCube-Next-Drags-On (search snippets)

Scratch material (downloaded READMEs, issue JSON, release feeds): `/home/vscode/cowlook/tmp/prior-art/`.
