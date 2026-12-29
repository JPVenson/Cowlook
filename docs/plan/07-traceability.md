# 07 - Traceability

> cowlook | plan | 2026-12-27 | status: draft v1, generated from the other documents

For every requirement: where it is designed and which work packages deliver it. Documents 01 to 13 are in
`../architecture/`, U1 to U6 are the UI specifications in `../specs/`. The decisions column lists only decisions that
name the requirement. Requirement texts are in `../00-requirements.md`.

| Requirement | Short text | Delivered in | Decisions | Documents | Work packages |
|---|---|---|---|---|---|
| REQ-ARCH-01 | The user interface is a Blazor WebAssembly application | R1.0 | D-30 | 01, 11, U1 | WP-001, WP-111 |
| REQ-ARCH-02 | An ASP.NET Core server sits between browser and mail servers | R1.0 | D-30 | 01, 03, 04, 05, 07, 08, 09, 10, 11, 12, 13, U3 | WP-001 |
| REQ-ARCH-03 | The server exposes one unified API covering all connected back ends | R1.0 | - | 01, 03, 04, 05, 06, 07, 08, 09, 11, 13, U2, U3, U5 | WP-103, WP-110 |
| REQ-ARCH-04 | Synchronisation with the mail servers is done by the server, not by the browser | R1.0 | - | 01, 04, 05, 06, 09, 11 | WP-102, WP-107, WP-109 |
| REQ-CONN-01 | IMAP servers can be connected (with the companion protocols needed to be useful | R1.0, R2 | D-02 | 01, 03, 04, 05, 06, 07, 08, 09, 10, 12 | WP-107, WP-501, WP-502 |
| REQ-CONN-02 | "Outlook" mail servers can be connected | R3 | D-02 | 01, 03, 04, 07, 09, 10, 12, 13 | WP-601, WP-602, WP-603, WP-604 |
| REQ-CONN-03 | More than one server can be connected at the same time, and their content is aggregated | R2 | D-12 | 01, 03, 04, 07, 09, 11, 12, U2, U3 | WP-504 |
| REQ-DEP-01 | cowlook installs into a mailcow-dockerized system as the replacement for SOGo | R1.0 | D-02 | 01, 02, 03, 04, 07, 08, 09, 10, 12 | WP-004, WP-106, WP-119, WP-590 |
| REQ-AUTH-01 | Authentication is passed through to the mail servers | R1.0, R2 | D-09 | 01, 02, 03, 04, 05, 07, 08, 09, 10, 12, 13 | WP-005, WP-104, WP-105, WP-106, WP-108, WP-501 |
| REQ-AUTH-02 | The mail servers are defined in configuration files | R1.0 | D-12, D-40 | 01, 03, 07, 08, 09, 10, 12, 13 | WP-101 |
| REQ-AUTH-03 | No user interface is needed for that configuration | R1.0 | D-12, D-40 | 01, 02, 03, 07, 08, 10, 12, 13, U4 | WP-101 |
| REQ-UI-01 | Look and feel replicate outlook.com | R1.0 | - | 01, 11, U1, U2, U3, U5 | WP-010, WP-112, WP-219 |
| REQ-UI-02 | Mail view (message list and reading) and folder view | R1.0 | - | 01, 04, 05, 06, 11, U1, U2 | WP-006, WP-114, WP-203, WP-205 |
| REQ-UI-03 | Rules options | R1.1, R2 | - | 01, 05, 08, 10, 11, 13, U2, U4 | WP-007, WP-301, WP-302, WP-303, WP-304, WP-306, WP-505 |
| REQ-UI-04 | Viewing settings | R1.0 | D-36 | 01, 04, 05, 11, U1, U2, U4 | WP-203, WP-205, WP-207 |
| REQ-UI-05 | Dark mode | R1.0, R2 | D-36 | 01, 05, 10, 11, U1, U2, U3, U4, U5 | WP-010, WP-112, WP-205, WP-207, WP-505 |
| REQ-CAL-01 | A calendar module in the style of Outlook's calendar sits next to mail in the same application | R1.2 | - | 01, 05, 09, 11, U1, U4, U5 | WP-008, WP-401, WP-406 |
| REQ-CAL-02 | It shows one or many calendars, taken from the connected mail servers | R1.2, R2, R3 | D-03 | 01, 02, 05, 06, 09, 10, 11, 12, 13, U1, U4, U5 | WP-007, WP-403, WP-404, WP-409, WP-503, WP-604 |
| REQ-ID-01 | Settings let a user send from several different identities | R1.0 | - | 01, 04, 05, 07, 11, 13, U3, U4 | WP-211 |
| REQ-ID-02 | Wildcard identities are supported | R1.0 | - | 01, 03, 04, 05, 07, 10, 11, 12, U3, U4 | WP-005, WP-115, WP-117, WP-211 |
| REQ-IMP-01 | Compose, reply, reply-all, forward, drafts, attachments, sending | R1.0 | - | 01, 04, 05, 07, 11, 13, U3 | WP-008, WP-116, WP-117, WP-208, WP-209, WP-210 |
| REQ-IMP-02 | Message actions | R1.0 | - | 01, 04, 05, 11, U2 | WP-201, WP-202 |
| REQ-IMP-03 | Search | R1.0 | - | 01, 04, 05, 11, U2 | WP-204 |
| REQ-IMP-04 | Safe rendering of HTML mail (sanitising, isolation, remote-content blocking) | R1.0 | - | 01, 04, 05, 09, 10, 11, 12, U1, U2, U3, U4 | WP-006, WP-009, WP-113, WP-118, WP-206, WP-217 |
| REQ-IMP-05 | Near-real-time arrival of new mail in the UI | R1.0 | - | 01, 04, 05, 09, 11, 13, U2 | WP-109, WP-110 |
| REQ-IMP-06 | Per-user settings stored on the server (view settings, identities, signatures, theme) | R1.0 | D-36 | 01, 05, 06, 07, 09, 11, U1, U2, U3, U4, U5 | WP-103, WP-207 |
| REQ-IMP-07 | Recipient auto-complete, hence some notion of contacts | R1.0 | - | 01, 05, 09, 11, U3, U6 | WP-212, WP-403, WP-412 |
| REQ-IMP-08 | Calendar editing (create/change/delete events, recurrence, reminders), not only display | R1.2 | - | 01, 05, 09, 11, 13, U5 | WP-402, WP-405, WP-407, WP-408, WP-411 |
| REQ-IMP-09 | Meeting invitations | R1.2, R2 | - | 01, 04, 05, 07, 09, 10, 11, 13, U2, U5 | WP-410, WP-503 |
| REQ-IMP-10 | Auto-reply (out of office) and forwarding settings | R1.1 | - | 01, 05, 08, 10, U4 | WP-305 |
| REQ-IMP-11 | Feature parity statement against SOGo | R1.0 | - | 01, 02, 07, 08, 09, U2, U3, U4, U5 | WP-219 |
| REQ-IMP-12 | Installation that survives mailcow updates and can be rolled back to SOGo | R1.0 | - | 01, 02, 08, 10, 12 | WP-119, WP-219 |
| REQ-IMP-13 | Operations basics | R1.0 | - | 01, 02, 03, 04, 05, 07, 08, 10, 12, 13 | WP-002, WP-003, WP-215, WP-216 |
| REQ-IMP-14 | Localisation-ready UI (English first | R1.0 | - | 01, 11, U1, U2, U4, U5 | WP-218 |
| REQ-IMP-15 | Keyboard operation and baseline accessibility | R1.0, R1.2 | - | 01, 11, U1, U2, U3, U4, U5 | WP-213, WP-218, WP-407 |
| REQ-IMP-16 | Usable on narrow screens (responsive layout) | R1.0 | - | 01, 11, U1, U2, U3, U4, U5 | WP-214 |

Every requirement has at least one document and one work package.
