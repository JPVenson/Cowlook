# 06 - Questions for the product owner

> cowlook | plan | 2026-12-27 | status: owner answers recorded, execution started

All 13 questions raised for this milestone have answers. Section 2 keeps the inherited decisions.
The licence, publication date and mailcow login hand-off are deferred. Reference material will follow later.

## 1. Owner answers recorded 2026-12-27

| # | Answer recorded | Planning consequence |
|---|---|---|
| Q56 | Yes, build it. | Proceed with cowlook implementation. |
| Q55 | The owner builds it with multiple coding agents. | Work is parallelized across the execution plan. |
| Q51 | Yes, additional servers come later. Accounts appear below each other. | Keep R1 focused on one mailcow server and stack account sections vertically in later releases. |
| Q50 | Rules first. | Deliver R1.1 rules before R1.2 calendar. |
| Q9 | Stay close to outlook.com in layout and look and feel. Build original resources and do not use trademarked resources. | Use the documented interaction and layout patterns with an original name, logo, icons and assets. |
| Q52 | Yes, later. | Capture the reference account or screenshots before visual calibration work. |
| Q10 | Responsive web design is important. | Treat responsive behavior as a first-class requirement across the web UI. |
| Q32 | Seven days is fine. | Use a seven-day idle sign-in lifetime. |
| Q12 | Yes, the server should work in the background while the user is not logged in. | Design synchronization and background processing to continue independently of an active browser session, with credentials protected by the server-side security model. |
| Q8 | Open source later. | Keep the project publication-ready without treating the initial implementation as a public release. |
| Q54 | Decide later. Logging in through its own domain and OAuth is acceptable in the first step. | Start with cowlook's own domain and OAuth-capable authentication flow. Defer mailcow login hand-off. |
| Q1 | OAuth is preferred where possible. | Prefer OAuth for additional accounts and providers, with secure fallback only where required. |
| Q4 | Outlook.com only. | Limit the Microsoft provider scope to consumer Outlook.com for the initial Microsoft work. |


## 2. Decided for you

Overrule any of these by number.

| # | Subject | Decision |
|---|---|---|
| Q2 | SOGo | *Your answer:* stays, runs beside cowlook |
| Q3 | cowlook login page for mailcow users | Start on the cowlook domain, then use mailcow OAuth. Only mailcow asks for a password. |
| Q5 | Wildcard sending | *Your answer:* as mailcow permits, directly in the compose window |
| Q6 | Contacts | Suggestions while composing; editing stays in SOGo |
| Q7 | Languages | English and German |
| Q11 | Authentication | *Your answer:* mailcow, temporary material only. To create that material cowlook needs a **permanent administrator key** of mailcow; it is kept in a separate small process (D-102) |
| Q13 | Remote images | Blocked until allowed per sender, fetched through the server |
| Q14 | Optional settings on the mailcow server | Documented, never required |
| Q15 | Attachment to mailcow | *Your answer:* side-by-side |
| Q16 | Showing the real sender when sending from a wildcard address | No; can be switched on |
| Q17 | Catch-all owners replying as the address that was written to | Yes, whenever mailcow accepts it |
| Q18 | Existing SOGo filters when cowlook takes over rules | Keep running unchanged, visible, can be switched off; only after confirmation |
| Q19 | Forwarding to outside addresses | Allowed; can be restricted |
| Q20 | Mail and calendar on one screen | Separate modules |
| Q21 | Calendars of colleagues | After R1; what SOGo already shows appears |
| Q22 | Reminders | While cowlook is open; SOGo's e-mail reminders continue |
| Q23 | Audit log | File and table, 180 days, read by the operator |
| Q24 | Name | Working name; it alludes to two trademarks |
| Q25 | Size | Up to 200 people at the same time |
| Q26 | Microsoft application registration | One per installation |
| Q27 | Who may use cowlook | Every active mailbox; optional allow-list |
| Q28 | Mailboxes with IMAP switched off | May use cowlook, as they may use SOGo today |
| Q29 | Administrator key in a separate process | Yes (D-102) |
| Q30 | Signing out | Ends cowlook and mailcow |
| Q31 | mailcow administrators using "login as" | Possible; cowlook cannot recognise it |
| Q33 | Format of the configuration file | JSON with comments |
| Q34 | Backup | Daily, 14 kept |
| Q35 | Settings of people who stay away | Kept until the mailbox is gone |
| Q36 | Generic IMAP: mailbox that may have been recreated | Settings withheld for 30 days |
| Q37 | Out-of-office set on a phone | Keeps working as long as the older filters stay switched on; not together with cowlook's own automatic reply. People are told |
| Q38 | S/MIME, tasks, other languages | Later; in SOGo until then |
| Q39 | Filter options beyond Outlook's | Later |
| Q40 | Blocked and safe senders | mailcow's own lists; cowlook's page later |
| Q41 | Calling back a sent message | 5 seconds |
| Q42 | Deleting in a shared mailbox | Goes to your own Deleted Items, as in Outlook |
| Q43 | Single-key shortcuts | On, can be switched off, and in mail those of Gmail instead of Outlook's |
| Q44 | Position of reply text and signature | Above the quoted text |
| Q45, Q46 | Microsoft: as main sign-in; shared mailboxes | Personal sign-in only. Shared company mailboxes are outside Q4. |
| Q47 | Message list | Complete, about 160 MB per 50,000 messages |
| Q48 | Remote images from colleagues | Same rule as Q13 |
| Q49 | Blocking SOGo's web interface | Not by default; a recipe is documented |
| Q53 | Variant inside mailcow's own Compose project | Only if somebody asks for it (D-118) |
| Q57 | People who were told to set up a second factor in mailcow but have not done it yet | Can use cowlook until they have; mailcow does not enforce it for sign-ins of other applications and gives no reliable sign |
