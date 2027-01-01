# UI specification 02: Mail module

> cowlook | specification | 2026-12-28 | status: draft v2, cut to the R1 deliveries; most of the module is built

### State of the implementation, 2026-12-28

Folders, list, search, reading and actions work with real mail. A paragraph that begins with **Today** says how the build differs from the section around it. What is missing
for each package is in `plan/02-work-packages.md`, WP-201 to WP-214. Nothing was compared with the reference or measured on the reference devices.

## 1. Scope and conventions

This document specifies the mail module as cowlook builds it: the mail behaviour of the header and its search box, the module rail as seen from mail, the command bar, the folder pane, the message list, the reading pane and mail notifications.

Out of scope, with the owning document:

| Topic | Owner |
|---|---|
| Dimensions, colours, type styles, density values, icon catalogue, shell frame, splitters, breakpoints, illustrations | `specs/ui-01-design-system.md` |
| Compose, drafts, From selection, reply and forward content, rows and actions of the Outbox, tabs of open drafts | `specs/ui-03-compose-and-identities.md` |
| Settings dialog, view-settings pages, rule editor, categories page, blocked senders, remote-content allow-list page, choice of shortcut scheme | `specs/ui-04-settings-rules-and-view.md` |
| Content and actions of the invitation card, event forms, the agenda pane | `specs/ui-05-calendar.md` |
| Stores, component names, command registry, script modules, event-stream client | `architecture/11-client-architecture.md` |
| Rendering pipeline, frame policy, remote-content proxy | `architecture/10-security.md` |

**Reference.** "The reference" is Outlook on the web as of December 2026 in its default style with the single-row command bar (D-43). Its anatomy is recorded in `research/11-outlook-web-mail-ui-spec.md` (R11) sections 2.1 to 2.5 and 2.9 and in the screenshots under `/home/vscode/cowlook/research/ui-refs/mail/`. This document does not repeat that anatomy. It states what cowlook builds, points to R11 for the reference, and lists every deliberate deviation in section 13. Reference details that R11 could not check on a live account are marked "unverified".

**Deliveries and tiers.** R1 arrives as R1.0 (mail), R1.1 (rules) and R1.2 (calendar) (D-100). What belongs to them is decided in `plan/00-r1-core.md`; section 12 repeats it for the mail module.

| Tier | Meaning |
|---|---|
| must | The named delivery does not ship without it. |
| should | Starts when all musts of the delivery work, and never delays it. |
| after R1, later | Not built in R1. The design keeps it possible. |
| omit | Deliberately not built. |

Unless a paragraph says otherwise, everything in sections 3 to 11 is R1.0 must.

**Other conventions.**

- Labels are given in English. Every string is a RESX resource with a German translation (D-41). cowlook uses its own wording; help texts and empty-state texts of the reference are not copied (D-43).
- Endpoint, property and flag names are those of `architecture/05-unified-api.md`, settings keys those of `ui-04` section 5, configuration keys those of `architecture/12-configuration-and-operations.md`.
- Command ids (section 6) are defined by this document; component names follow `architecture/11-client-architecture.md` 7.4.
- Numbers quoted from R11 are screenshot measurements with a tolerance of 10 % and are not binding; `ui-01` owns every dimension.
- Icon names are Fluent System Icons names, checked against the regular icon index saved by R11 (`icons_regular.md`, 2026-12-26). Filled variants for selected states are assumed to exist under the same names (unverified). The binding list is the icon catalogue of `ui-01` (D-32).

## 2. Requirements covered

| Requirement | Where in this document |
|---|---|
| REQ-UI-01 look and feel | all sections; deviations in 13; checklist in 15 |
| REQ-UI-02 mail view and folder view | 7, 8, 9 |
| REQ-UI-03 rules | entry points only: `mail.rules`, `mail.createRule`, `mail.blockSender` in 6.5 and 6.7 |
| REQ-UI-04 viewing settings | View tab 6.6; list options 8.2 to 8.7; reading pane 9.1; persisted view state 14.2 |
| REQ-UI-05 dark mode | 9.8 (original colours, light reading pane); tokens in `ui-01` |
| REQ-IMP-02 message and folder actions | 6.5, 6.7, 7.5 to 7.7, 8.9 to 8.11 |
| REQ-IMP-03 search | 4 |
| REQ-IMP-04 safe rendering | UI side in 9.5 and 9.8 |
| REQ-IMP-05 near-real-time arrival | 8.13, 10.1, 10.2 |
| REQ-IMP-06 settings on the server | 14.2 |
| REQ-IMP-09 invitations in mail | 9.6 (R1.2) |
| REQ-IMP-11 SOGo parity | quota line 7.9, shared folders 7.8, labels as categories 8.5 |
| REQ-IMP-14 localisation | 7.2, 8.5, 8.6 |
| REQ-IMP-15 keyboard and accessibility | 11; non-drag alternatives 6.8, 7.7 |
| REQ-IMP-16 narrow screens | 3.3; phone 3.4 (R1.0 required) |
| REQ-CONN-03 several accounts | 7.1 (one root per account, R2) |
| REQ-ARCH-03 one API, protocol-agnostic client | 3.6 (capability flags) |

## 3. Screen map and regions

### 3.1 Regions

```
+-----------------------------------------------------------------------------------+
| H  brand | [scope v] search ................ [filters] |    settings help account |
+----+------------------------------------------------------------------------------+
| R  | T  [=] Home  View  Help                                                      |
|    +------------------------------------------------------------------------------+
| M  | C  New mail v | Delete Archive Junk v Move to v | Reply ... | Read ... | ... |
| C  +----------------+-----------------------------+-------------------------------+
|    | F              | L  Inbox *   [Sel][Flt][Srt] | P  subject card               |
|    |  Favorites     |  Today                      |    message card (collapsed)   |
|    |  account root  |   row                       |    message card (expanded)    |
|    |   Inbox     12 |   row                       |     header, actions           |
|    |   Drafts     3 |  Yesterday                  |     info bars, invitation     |
|    |   ...          |   row                       |     attachment well           |
|    |   Shared with  |   ...                       |     body frame                |
|    |   me           |                             |     Reply, Reply all, Forward |
|    |  quota line    |  S  status line, toasts     |    [tabs of open drafts]      |
+----+----------------+-----------------------------+-------------------------------+
```

| Id | Region | Landmark and accessible name | Specified in | Reference |
|---|---|---|---|---|
| H | Header | `banner`; contains `search` | 4; frame in `ui-01` | R11 2.1 |
| R | Module rail | `navigation` "Modules" | 5; frame in `ui-01` | R11 2.1 |
| T | Tab row | `tablist` | 6.1 | R11 2.2 |
| C | Command bar | `toolbar` inside the tab panel | 6 | R11 2.2 |
| F | Folder pane | `region` "Folder pane", holds a `tree` | 7 | R11 2.3 |
| L | Message list | `region` "Message list" | 8 | R11 2.4 |
| P | Reading pane | `main` | 9 | R11 2.5 |
| S | Status and toast area | `status` (polite live region) | 10 | R11 2.4 |

The order of the regions for keyboard cycling is in 11.2. The agenda pane of `ui-05` section 13 (R1.2 should, D-77) opens at the trailing edge beside P from a button in the header; nothing in this document depends on it.

Each of F, L and P sits in its own error boundary (`architecture/11-client-architecture.md` 12.1), so a rendering fault in one pane leaves the others usable.

### 3.2 Layout modes

The reading-pane position is a per-user setting (D-36) with three values:

| Value | Layout | Opening a message |
|---|---|---|
| `right` (default) | F, L, P side by side | shows it in P |
| `bottom` | F beside a column with L above P | shows it in P |
| `hidden` | F beside L | replaces L by the reading view ("full view") with a Back button until closed |

The folder pane is shown or hidden by the hamburger in the tab row (`view.toggleFolderPane`). Hidden means removed, not reduced to an icon strip. Splitter positions, the folder pane state and the reading-pane position are stored in the settings document (14.2). Splitter behaviour, minimum widths and keyboard resizing are defined in `ui-01` 8.5. The reference also offers "pop-out only"; cowlook does not (section 13).

### 3.3 Width classes

Breakpoints, pane arrangement and collapse rules are defined in `ui-01` 8.6, the phone shell in `ui-01` 8.7. Mail adds:

| Width | Mail behaviour | Release, tier |
|---|---|---|
| 1024 px and wider | three regions as in 3.2; where the minimum widths do not fit, position `right` behaves like `hidden` | R1.0 must |
| 768 to 1023 px | folder pane as an overlay drawer opened by the hamburger; list and reading pane side by side | R1.0 must |
| 640 to 767 px | folder drawer; list or message, never both; the message has a Back button | R1.0 must |
| below 640 px | the phone layout below | R1.0 required (D-120) |

### 3.4 Phone layout (R1.0 required)

For reading and answering mail from 360 px on. It reuses the components of the wide layouts; only the arrangement and the surfaces of the commands differ. The shell part is in `ui-01` 8.7.

| Screen | Content | Top row | Bottom |
|---|---|---|---|
| Folders | drawer over the list with favourites and folder tree | account, close | |
| List | one column; rows are multi-row with 44 px at least, avatar, one preview line, no hover actions | drawer button, folder name, search, filter and sort in one menu | round "New mail" button |
| Message | one conversation, newest on top; the body fills the width and scrolls sideways if it is wider | Back, Archive, Delete, More (all other commands) | Reply, Reply all, Forward |
| Compose | full screen; From, To, Cc and Bcc behind one button, subject, text, attachments | Close, Attach, Send | formatting row: bold, italic, list, link |
| Selection | started by a long press on a row; tapping adds rows | count, Clear, Archive, Delete, Move to, More | |

**Today** the screens exist and use the header and bars of the wide layout. They have no routes, no long press and no command row of their own, and density still changes the rows.

1. One screen is visible at a time. Each has its own route (11, 4.4), so the browser's Back button goes from message to list and closes the drawer.
2. There are no splitters, no reading-pane positions and no density: the stored values of the user are ignored, not changed. Conversations, theme, sort and filter apply as set.
3. Dragging, hover and shortcuts are not offered. "Move to" opens the folder picker full screen; dialogs are full screen too.
4. The draft is saved when the page is hidden, because phones discard background tabs.
5. Not on the phone in R1: settings beyond theme and signature choice, rules, calendar, folder administration except "Empty folder". The settings dialog says so and works in its narrow form.

Accepted when, at 360 × 640 px with touch: a message can be found, read, answered from a typed address and archived without horizontal scrolling of the page; no target is smaller than 44 px; the keyboard on the screen never covers the line being typed (G12, on a real phone).

### 3.5 Components

**Today** the components are `MailPage`, `FolderPane`, `SearchBox`, `CommandBar`, `MessageList`, `MessageItem`, `ReadingPane`, `MessageCard`, `MessageFrame`, `PictureViewer`, `TextViewer`, `MessageDetails`, `SearchForm`, `ViewMenu`, `ConversationLine`, `MailNotices` and `MessagePage` (one message by its address) in `Cowlook.Client`.

Generic components (`CommandBar`, `CommandMenu`, `SandboxedFrame`, `PaneSplitter`, `ToastHost`) come from `Cowlook.UI`; the main mail components are `FolderTree`, `MessageList` and `ReadingPane` in `Cowlook.UI.Mail`. Their contracts are in `architecture/11-client-architecture.md` 7.4. This document adds, in `Cowlook.UI.Mail`:

| Component | Role |
|---|---|
| `MailModule` | hosts F, L, P and wires them to the stores |
| `MailSearchBox` | header search box with scope and refiners |
| `FolderPicker` | the dialog used by Move to, Copy to, folder move and Add favorite; it reuses `FolderTree` |
| `BulkSelectionPane`, `InfoBarStack`, `AttachmentWell` | parts of the reading pane; the invitation card is `InvitationCard` of `ui-05` |

All of them are cowlook-owned and styled with Fluent tokens; rows of F and L are plain HTML (D-32).

### 3.6 Back-end facts the UI relies on

The UI never looks at protocol details. It consumes folder roles, counts, flags and capability flags from the unified API. The table records which back-end behaviour stands behind each UI rule. The mailcow column was read from source and verified there, not captured on a live system (G5).

| UI concern | mailcow (R1) | Consequence in the UI | Other back-end types |
|---|---|---|---|
| Special folders | `INBOX`, `Drafts`, `Sent`, `Trash`, `Junk` and `Archive` always exist; many more folders can carry the same special-use attribute; the server resolves exactly one folder per role (D-15) | the UI trusts the role on the folder, never the name; a missing role hides its commands | generic IMAP (R2): any role can be missing; Graph (R3): well-known folders |
| Counts | total and unread per folder | 7.3 | same |
| Message state | read, flagged, answered and draft are system flags; forwarded is a keyword | markers in 8.5 | Graph: three-state follow-up flag; answered and forwarded not exposed (R09, unverified) |
| Pin | an IMAP keyword, which every own folder accepts | pins follow the message to other programs that show keywords | Graph: kept by cowlook (R3); categories are after R1 |
| Junk | a move into the folder literally named `Junk` trains the spam filter; a move out to any folder except `Trash` trains ham; training runs inside the move and is slow for many messages; flags do nothing | Junk and Not junk are moves; many of them show progress (10.3) | generic IMAP: move only; Graph: report action |
| Ageing | Deleted Items and Junk Email are never emptied by the server | Empty folder is offered on both (7.6) | varies |
| Preview text | provided by the server | rows never fetch bodies | Graph: 255 characters |
| Conversations | built by cowlook from message references across the folders of one account | 8.7 | Graph: server conversation id |
| Body search | delegated to the back end; the full-text index is optional: upgraded installations may run without it, and then every search scans the bodies (D-23). With an index, Junk, Deleted Items and folders with much new mail are indexed only at the first search. No match inside words | body hits arrive later, sometimes much later; the search is shown as running and can be reported unavailable (4.5, 4.7) | Graph: at most 1,000 hits |
| Shared mailboxes | folders of other mailboxes appear under `Shared/<owner>/` with per-folder rights; read state is shared between all users of such a folder | 7.8 | by capability flag |
| Quota | can be absent | 7.9 | optional |

Account flags consulted by the mail module (`architecture/05-unified-api.md` 5.2): `mail.categories` and `mail.pin` (`server`, `local`, `none`), `mail.flagStates`, `mail.archive`, `mail.reportJunk`, `mail.expungeSelected`, `mail.sharedFolders`, `mail.bodySearch`, `mail.quota`, `mail.rawMessage`, `rules.supported`, `senderLists.blocked` and `calendar.supported`. Folders carry `rights`.

## 4. Header and search

### 4.1 Header content

Left to right: product mark and name (configurable, section 19), the search box, the agenda button (`ui-05` section 13, R1.2 should), help (**today** the guide, below), settings (`app.openSettings`) and the account menu. The account menu shows the principal's name and address, the accounts with their status (read-only; the entry opens the accounts page of `ui-04`), a link to the mailbox settings of the mailcow UI when the account has one (`links.settings`), Keyboard shortcuts, and Sign out (`app.signOut`). The notification bell is later. App launcher and assistant entries are omitted.

**The guide (today).** `guide.open`, in the menu of the account on a phone, opens the guide for users in a window as large as the settings: its chapters at the left, a search above them, and below the keyboard shortcuts, the operator's own help if `Ui:HelpUrl` names one, and the version. It begins with the chapter about the part of the application that is open. The search shows every paragraph with all the words. The path to a setting is a link that opens that page of the settings; where the operator does not offer the page it is plain text. The text is `../guides/user.md` and `../guides/user.de.md`, built into the client, so it always fits the version; a test keeps both languages parallel and every named setting real.

### 4.2 Search box

**Today** the box searches when somebody pauses, and at once with Enter. The pause is two and a half times as long as they take from letter to letter, between 0.35 and 1 second. Until then neither list nor server hear of a letter, and nothing that arrives changes a text that is being typed (`SearchDraft`; also in calendar, tasks and people): drawing the hits takes longer than the next letter. Empty, it offers the last six searches of this tab and four conditions few people know (with attachments, unread, flagged, the last seven days); with a word in it, up to four people, whose choice searches for their mail. Up, Down and Enter
choose, Esc closes the list and then empties the field. The history is kept in the memory of the tab only and never sent or stored, because a search can say more than a message. The choice between all folders and this one stands under the list header while there is text in the field.

Anatomy, left to right: Exit-search button (only while results are shown), scope button with the current scope as label, text input with placeholder "Search", Clear button (only with text), Refine button (after R1). The box is one tab stop for the input; the buttons follow in tab order.

Focus by `search.focus` (section 11). While the input has focus and is empty, a suggestion list shows up to five recent searches and, after two typed characters, up to five people from the suggestion index of D-26 (after R1). Choosing a person inserts `from:"address"`. Recent searches can be cleared from the list.

### 4.3 Scopes

| Scope | Searches | Release, tier |
|---|---|---|
| Current folder | exactly the folder shown | R1.0 must |
| Current folder and subfolders | the folder and everything below it | after R1 |
| All folders | every folder of the current account except Junk Email and Deleted Items | R1.0 must |
| All accounts | "All folders" over every account of the principal | R2 must |

Default scope: All folders when the current folder is the Inbox, otherwise Current folder (**today** always All folders). For an account whose body search runs without an index the default is always Current folder (`architecture/04-providers-and-mail-sync.md` section 11). Junk Email and Deleted Items are searched only with scope Current folder. Proposed (not in the decision log); the reference default is unverified.

### 4.4 Query text and refiners

R1.0: free text. It matches subject, participants, preview text and attachment names in the cached metadata and the message text on the back end (D-23).

**Today** a word may stand anywhere, also inside of another one; names of attachments are found only by the mail server. The client already understands conditions in English and German
(`SearchParser`): `from:`, `to:`, `subject:`, `file:` (a part of the name of an attachment), `category:`, `has:attachment`, `has:invitation`, `is:unread`, `is:read`, `is:flagged`, `is:pinned`, `is:important`, `after:`, `before:`, `larger:`, and
quotation marks for values with spaces. Every condition must hold; there is no `AND`, `OR`, `NOT`. A button at the end of the box opens a form below it (`SearchForm`): From, To, Subject, words, from this day, before this day, size
(1, 5, 10 or 25 MB), attachments, unread, flagged, Search and Clear. It begins with what stands in the box and writes there what somebody could have typed, so the box stays the truth; conditions without a field are kept.
Days are those of the person. `after:` and `before:` also take days that move along: `today`, `yesterday`, `7d`, `2w` and `1y` ago (`heute`, `gestern`, `7t`, `2w`, `1j`); the form leaves them as they are unless somebody chooses another day. `to:me` (`an:mich`) finds what the filter "To me" finds.

after R1: operators in the text and the Refine panel. The text is sent as typed; the server parses it. Supported operators follow the reference vocabulary (R11 2.1) where cowlook has the data: `from:`, `to:`, `cc:`, `subject:`, `hasattachment:yes`, `read:no`, `category:`, `received:` with a date or a range, quotation marks for phrases, upper-case `AND`, `OR`, `NOT`. Unknown operators are treated as text. The Refine panel is a popover below the box with From, To, Subject, Keywords, date from and to, Has attachments, Unread only, Flagged only, and Search and Clear buttons; its fields are sent as structured refiners in addition to the text.

**Today** the words of a search are marked in sender, subject and preview, whatever part of a message they are meant for, and without regard to case and accents, as the server finds them. The client splits the plain text for it; no markup from the server is inserted (D-45). Words of one letter are not marked. The text of an open message has no marks.

**Today** a search in a folder that has others below it can include those: "Subfolders too" beside the choice of the folder. A search folder remembers it.

**Search folders** (**today**). "Save as search folder" beside the choice of the folder keeps the search under a name: its text, what was chosen in the filter, and whether it looks everywhere or in one folder. It then stands in a section of its own above the folders (7.1), up to 30 of them, and a click runs the search again. The box shows its text, so everybody sees what it does and can change it for once. Its menu has Rename, "Use the current search", Move up, Move down and Delete, which removes no message. If its folder is gone, all folders are searched. These searches are kept in the settings of the person, unlike the history, because they have asked for it.
The number beside such a search says how many unread messages it finds. The server counts all of them in one request (`messages/count`), at most every two seconds while mail is changing. It does not ask the mail server for that, so words that stand only in the text of a message do not count. A search for read messages has no number.

### 4.5 Search sequence

**Today** the first stage follows the typing. When somebody stops, the client asks once more and the mail server looks into the messages; a line beside the scope says so until
the answer is there. The list keeps its place while the further hits join it. "Stop" beside that line ends it. If the server could not search, the line says that the hits come from subject, people and first lines, with "Try again". There is no pill.

1. The user submits with Enter or by choosing a suggestion. An empty query does nothing.
2. The client remembers the current list context: folder, filter, sort, scroll anchor, selection.
3. The client starts a search with text, scope and refiners and switches the message list to results mode with skeleton rows.
4. Stage one, cached metadata: hits are shown with their count. While any account still searches message text, the list header shows "Searching message text..." with a spinner and a Stop button. Stop ends the wait: hits found so far stay and later ones are not added. The list, its commands and the reading pane are usable meanwhile. On a mail server without a full-text index this stage is slow (D-23); after ten seconds the line adds "This can take a while on this mail server."
5. Stage two, body search by the back end: further hits arrive per account and are merged by date. If the user has scrolled or holds a selection, they wait behind a pill "n more results" at the top of the list and merge on click; otherwise they merge directly.
6. Completion: the progress line disappears. If a back end reaches the server's time limit, its account counts as failed (4.7) and the hits found so far stay. If the server capped the result, a final row says "Only the first n results are shown. Refine the search."
7. Exit by Esc in the box, the Exit-search button or selecting a folder. Exit restores the context of step 2, except when a folder was selected.

### 4.6 Results presentation

Results use the message list with these differences: the header title is "Results" followed by a scope chip and the count; conversations are not grouped; every row shows the name of its folder as neutral text after the date; sort is by date only, newest or oldest first; the filter menu acts as a refiner; `folder.markAllRead` is disabled. Date groups, selection, hover actions, context menu, commands and the reading pane work as in a folder. The folder pane keeps the previous folder marked as selected.

### 4.7 States

| State | Presentation |
|---|---|
| Searching, no hits yet | skeleton rows |
| No hits | own illustration, "No results", hint to widen the scope with a button that switches to All folders |
| Body search unavailable or failed for an account | warning line under the list header: "Message text could not be searched in <account>. Results may be incomplete." with Retry and, in scope All folders, "Search only in <folder>" |
| Metadata search failed | error state with the problem title and Retry |
| Cache still filling (coverage incomplete, D-17) | final row: "Older messages are still being synchronised. Results may be incomplete." |

## 5. Module rail

**Today** the bar has Mail, Calendar, People and Tasks (`ui-01` 8.3).

The rail shows Mail and Calendar. Entries for services cowlook does not have are omitted. Its look is defined in `ui-01` 8.3.

- Mail carries no count badge; the unread count is in the folder pane and the window title (10.2).
- `nav.mail` and `nav.calendar` switch modules. Arrow keys move inside the rail; the rail is one tab stop.
- Switching away and back restores the mail module as it was: current folder or search, scroll position, selection, open message, open drafts. This state lives in the stores of `Cowlook.Client.Core`, not in components.
- The event stream stays connected in every module, so counts and toasts keep working.

## 6. Command bar

### 6.1 Tabs

**Today** there are no tabs. The bar has the hamburger, New mail and, for the ticked rows or the open one, Delete, Archive, Junk, Move to, Read, Flag, Pin, Categorize, Quick steps, Snooze, Sweep and Undo. Whatever the person has taken out (`ui-04`, 12.9) is behind "More actions". The settings
of the View tab are in one menu at the end of the bar, "View": reading pane, density, lines of preview, "Look for new mail now" (F9) and the way to the settings. Conversations and the order are in a menu of the list. The sections up to 6.8 describe the target.

The tab row holds the hamburger and the tabs Home, View and Help. Compose adds no tabs and does not change this bar: its toolbar is part of the compose surface (`ui-03` 8.2). While focus is in a compose surface, the item commands of the Home tab still act on the selection in the list. A File tab is not built: its commands are reachable elsewhere (section 13). The classic multi-row ribbon, the customise dialog and key tips are later (D-43, Q9).

### 6.2 Bar behaviour

- One row. Commands are grouped; groups are separated by dividers and each group has an accessible name.
- Control kinds: button, toggle button, menu button, split button (primary action plus menu), and one primary split button (New mail).
- Every command shows icon and label when space permits; the tooltip always gives label and shortcut of the active scheme.
- Disabled commands stay visible and focusable (`aria-disabled`), so the bar does not reflow when the selection changes. Hidden is used only when a capability flag says the account can never do it.
- The bar is one tab stop with a roving focus: Left and Right move, Home and End jump, Alt+Down opens a menu or the menu part of a split button, Esc closes it, Up moves to the tab row and Down from the tab row into the bar.
- A command that waits for the server (Sync, actions on many messages) shows a busy indicator on its button and cannot be started twice.

### 6.3 Overflow

The last element of the bar is the overflow button "More commands" (icon More Horizontal). Rules:

1. Each command has a placement (`bar` or `overflow`) and an overflow rank. Rank 0 never leaves the bar. Higher ranks leave earlier.
2. When the bar does not fit, labels are removed group by group from the trailing group to the leading group. New mail keeps its label.
3. If it still does not fit, commands with placement `bar` move into the overflow menu in descending rank until it fits. A group that has lost all commands disappears with its divider.
4. When space grows, the steps reverse: commands return in ascending rank, then labels return from the leading group.
5. The overflow menu lists commands with placement `overflow` and the moved ones, under their group names, in bar order, with the same enabled state.
6. Measuring runs in a small JavaScript module with a resize observer. It recalculates at most once per animation frame and calls .NET only when the set of moved commands changes.

### 6.4 Command context and state

Every surface asks the command registry for the state of a command in the current context. The registry record, the context and the dispatcher are defined in `architecture/11-client-architecture.md` section 6. This document supplies the content of the mail surfaces: per item the group, the control kind, the placement (`bar`, `overflow` or none), the overflow rank and the condition for "enabled". A command that a capability flag rules out is hidden; one that does not fit the selection is disabled with a reason.

Terms used in the "enabled when" columns:

| Term | Meaning |
|---|---|
| selection | at least one message or conversation is selected, or a message is open in full view |
| one message | exactly one message, or one conversation (the command then acts on its newest message in the current folder) |
| may delete, may flag, may mark read | the folder has the right `deleteMessages`, `setFlags`, `setSeen` (shared folders can be read-only) |
| drafts and Outbox | respond, junk and archive commands are disabled for drafts. Rows of the Outbox have only the commands of `ui-03` 12.6. Delete on a draft discards it (`ui-03` 11.6) and is disabled while a send holds the draft |

With no selection all item commands are disabled, as in the reference.

### 6.5 Home tab, R1 inventory

Bar order is the row order. Rank is the overflow rank; "ovf" means placement `overflow`.

| Command id | Label | Icon | Control | Group | Rank | Enabled when | Tier |
|---|---|---|---|---|---|---|---|
| `mail.new` | New mail | Mail | primary split; menu: Mail, Event (R1.2, `ui-05`) | New | 0 | always | must |
| `mail.delete` | Delete | Delete | button | Delete | 1 | selection and may delete; in Deleted Items it runs `mail.deletePermanently` | must |
| `mail.archive` | Archive | Archive | button | Delete | 3 | selection, may delete, account flag `archive`, current folder is not Archive, Drafts or Outbox | must |
| `mail.junk` | Junk, in Junk Email: Not junk | Mail Prohibited, Mail Inbox Checkmark | split; menu: Mark as junk, Not junk, Block sender (after R1) | Delete | 9 | selection, may delete, account flag `reportJunk`, not in Sent Items, Drafts or Outbox | must |
| `mail.moveTo` | Move to | Folder Arrow Right | menu (6.8) | Delete | 7 | selection and may delete | must |
| `mail.reply` | Reply | Arrow Reply | button | Respond | 2 | one message, not a draft | must |
| `mail.replyAll` | Reply all | Arrow Reply All | button | Respond | 4 | one message, not a draft | must |
| `mail.forward` | Forward | Arrow Forward | split; menu: Forward, Forward as attachment (after R1) | Respond | 5 | one message, not a draft | must |
| `mail.toggleRead` | Mark as read or Mark as unread | Mail Read, Mail Unread | button; label "Mark as read" when any selected item is unread | Tags | 6 | selection and may mark read | must |
| `mail.categorize` | Categorize | Tag | menu: categories with check marks, Clear categories, Manage categories | Tags | 11 | selection, account flag `categories` is not `none` | after R1 |
| `mail.toggleFlag` | Flag or Unflag | Flag | toggle | Tags | 8 | selection and may flag | must |
| `mail.togglePin` | Pin or Unpin | Pin, Pin Off | toggle | Tags | 10 | selection, not in Outbox | must |
| `folder.markAllRead` | Mark all as read | Mail All Read | button | More | 12 | a folder is shown and has unread messages | must |
| `mail.print` | Print | Print | button | More | ovf | one message | must |
| `mail.undo` | Undo | Arrow Undo | button | More | ovf | the undo stack is not empty (10.3) | must |
| `mail.rules` | Rules | Mail Settings | menu: Create rule from message, Manage rules | More | ovf | server rules available; Create rule needs one message | R1.1 must |

Handlers of `mail.new`, `mail.reply`, `mail.replyAll` and `mail.forward` open compose as defined in `ui-03` sections 3 and 13. `mail.createRule` opens the rule editor of `ui-04` with the sender of the message as first condition. Manage rules opens the rules page. Commands of the reference that are not built are listed in section 12.

### 6.6 View tab and Help tab

Every View command writes the settings document at once (optimistic, no Save button). `ui-04` section 7 binds each command to its key and to the settings page that edits the same value.

| Command id | Label | Icon | Control and content | Tier |
|---|---|---|---|---|
| `view.openSettings` | View settings | Settings | button; opens the settings dialog on the message-list page | must |
| `view.conversations` | Conversations | Mail Multiple | menu; radio: Group messages by conversation, Show messages individually; radio (after R1): Newest on top, Newest on bottom in the reading pane | must |
| `view.preview` | Message preview | Text Description | menu; radio: Off, 1 line, 2 lines | must |
| `view.zoom` | Zoom | Zoom In | flyout: minus, percentage, plus, Reset; 50 to 200 %; disabled until a message is shown | after R1 |
| `view.sync` | Sync | Arrow Sync | button; asks the server to synchronise all accounts of the principal now | must |
| `view.layout` | Layout | Layout Column Two | menu; Reading pane: Right, Bottom, Hide | must |
| `view.folderPane` | Folder pane | Panel Left | menu; check: Show folder pane, Show Favorites; radio (after R1): Sort folders A to Z, Custom order | must |
| `view.density` | Density | Text Density | menu; radio: Roomy, Cozy, Compact | must |
| `view.lightReadingPane` | Light reading pane | Weather Sunny | toggle; only present in the dark theme | must |

Help tab: `help.guide` (Help, icon Question Circle, opens the configured documentation address, hidden when none is configured, must), `help.shortcuts` (Keyboard shortcuts, icon Keyboard), `help.about` (About, icon Info: product name, version and build, third-party notices, the statement that the product is not affiliated with Microsoft; must).

### 6.7 Commands that are not on the bar

| Command id | Surfaces | Enabled when | Tier |
|---|---|---|---|
| `mail.deletePermanently` | keyboard, More actions, context menu in Deleted Items | selection and may delete; always asks for confirmation. **Today** Shift+Delete does it everywhere, and Delete does it in Deleted Items and Junk Email; both ask | must |
| `mail.notJunk`, `mail.blockSender` | Junk menu, context menu, More actions | in Junk Email; server rules available | must, after R1 (**today** built, 8.15) |
| `mail.copyTo` | Move to menu, context menu | selection | after R1 (**today** built) |
| `mail.forwardAsAttachment` | Forward menu, context menu | selection | after R1 (**today** built in the context menu and in More actions; of a conversation the message in the list goes along, 50 messages at most) |
| `mail.createRule` | Rules menu, context menu, More actions | one message, server rules available | R1.1 must |
| `mail.viewDetails`, `mail.viewSource`, `mail.download` | More actions, context menu | one message | must |
| `mail.openInNewWindow` | More actions, context menu, double-click, keyboard | one message | after R1 (**today** built, without a key) |
| `mail.showPlainText` | More actions | one message that has an HTML body | after R1 (**today** built) |
| `mail.createTask`, `mail.createEvent` | More actions | one message | **today** built, 9.4 |
| `mail.rsvpAccept`, `mail.rsvpTentative`, `mail.rsvpDecline` | invitation card | `ui-05` 10.3 | R1.2 must |
| `mail.continueDraft` | draft card in the reading pane, draft row, Enter | a draft that no send holds | must |
| `reading.toggleOriginalColors` | card toolbar, More actions | dark theme, light reading pane off | must |
| `reading.showRemoteContent`, `reading.allowSender` | info bar | 9.5 | must |
| `search.stop` | search progress line | a body search is running | must |
| `reading.next`, `reading.previous`, `reading.close` | full view bar, keyboard | a message is open | must |
| `list.toggleSelectMode`, `list.selectAll`, `list.clearSelection` | list header, bulk pane, keyboard | list not empty | must |
| `list.setFilter`, `list.setSort` | list header menus | always | must |
| `list.toggleConversation` | chevron, keyboard | conversation row | must |
| `folder.create`, `folder.createSub`, `folder.rename`, `folder.delete`, `folder.empty`, `folder.toggleFavorite`, `folder.favoriteUp`, `folder.favoriteDown` | folder context menus, keyboard, list header star | 7.5 | must |
| `folder.move` | folder context menu | 7.5 | must |
| `folder.orderUp`, `folder.orderDown`, `folder.orderByName` | folder context menu | 7.2, 7.5 | **today** built |
| `search.focus`, `search.exit` | keyboard, search box | always; while results are shown | must |
| `nav.mail`, `nav.calendar`, `nav.nextRegion`, `nav.previousRegion`, `view.toggleFolderPane` | rail, keyboard, hamburger | always | must |
| `nav.focusFolderPane` | keyboard | always | after R1 |
| `app.openSettings`, `app.signOut` | header | always | must |

### 6.8 Move to menu and folder picker

The Move to menu contains, top to bottom: a search input that filters all folders of the account while typing (matches show their path as secondary text); up to five recent move targets (after R1) followed by Inbox, Archive and Deleted Items; "New folder", which turns into an inline name box with Save, creates a top-level folder and moves the selection there (after R1); "Move to a different folder...", which opens the folder picker; "Copy to folder..." (after R1).

**Today** the menu begins with "Find a folder…", which opens the folder picker, and ends with "New folder…" and "Copy to…". "New folder…" asks for a name, makes a folder at the top level and moves the selection there. In between stand all folders as a tree if there are at most 15, otherwise up to five folders something was moved to last (they follow the person, `viewState.mail.moveTargets`) and Inbox, Archive and Trash. The folder picker has no button for a new folder.

The commands stay while the list is read again, for example because new mail arrives: a menu that is open does not close, and what is ticked keeps its commands.

The folder picker is a modal dialog with a search input, the folder tree of the account including "Shared with me", a New folder button, and OK and Cancel. It is fully keyboard operable. It is the non-drag alternative required by D-44 for moving messages (7.7), for moving folders and for adding favourites. Folders without the needed right are shown disabled.

## 7. Folder pane

Reference: R11 2.3.

### 7.1 Structure

**Today** favourites, search folders (4.4), the tree and "Shared with me" exist, without account root; the quota line is there if the mail server names a limit. Closed branches and favourites follow the person. The rows are not virtual and have the roles of buttons,
not of a tree. A new or renamed folder is named in a small dialog; a folder is moved with a dialog or by dragging it onto another one; a lost connection is not shown here.

Top to bottom:

**Today** whoever has added a mailbox (`ui-04`, 12.3) sees one heading for each account with its address, a chevron and a plus for a new folder. All start open, the own one first; a closed one takes one line and shows the unread messages of its inbox.
If a server refuses the password, "Enter the password again" stands below the heading and leads to the settings. Whoever has one mailbox sees no heading. The title above the list names the account, results of a search too if it is another one, and favourites with the same name carry the address.
Messages move between accounts like between folders: by dragging, with the key and in the dialog, which has a heading with the address above the folders of each mailbox. The short menu offers the folders of the same mailbox only. Each message is brought over by itself, so a long selection shows its progress, and "Undo" is not offered (05, 5.6). Drafts change the mailbox with their sender only, and folders stay in their mailbox.

1. **Favorites** section with a collapsible header. Entries are links to folders (R1). **Today** categories follow them, with their colour and their number of unread messages, and then people. A category shows its messages in all folders but Junk and Trash, like the search `category:` (4.4) under its name. It becomes a favourite with the star beside it in the settings, or beside its filter above the list. Its name and colour are always those of the category; whoever deletes the category removes the favourite. At most 30 folders, 30 categories and 50 people. New users get Inbox, Sent Items and Deleted Items, as in the reference (**today** none). With several accounts (R2) an entry whose name is ambiguous gets the account label in parentheses.
2. **One root per account** (D-03). The header shows the account label (the mailbox address by default), a chevron and a status indicator (7.9). R1 has one account per principal (D-12); the root is still shown and starts expanded. In R2 the primary account starts expanded and the others collapsed.
3. Inside an account: standard folders in fixed order (7.2), then the user's folders, then "Shared with me" when the account sees shared mailboxes (7.8), then the quota line (7.9).

An "Add account" link is not built: accounts come from configuration (REQ-AUTH-03); account linking arrives with R2 in `ui-04` (D-12). **Today** "All inboxes" stands above everything else for whoever has several mailboxes: one list of the messages in all inboxes, each row with the address of its mailbox, and the number of unread ones together. It shows single messages and no conversations. The own inbox counts as the open folder, so a new message leaves from there.

The tree is rendered from a flattened list of the visible nodes through `Virtualize`, as plain HTML rows with tree roles, so that mailboxes with thousands of folders stay cheap (D-31, D-73).

### 7.2 Standard folders

The resolved role decides order, display name and icon. Display names are localised and do not depend on the server name. A folder that carries a special-use attribute but is not the resolved folder of that role is shown as an ordinary folder with its server name.

| Order | Role | English | German | Icon | Count shown | Server folder on mailcow (R04, unverified live) |
|---|---|---|---|---|---|---|
| 1 | inbox | Inbox | Posteingang | Mail Inbox | unread | `INBOX` |
| 2 | drafts | Drafts | Entwürfe | Drafts | total | `Drafts` |
| 3 | sent | Sent Items | Gesendete Elemente | Send | unread | `Sent` |
| 4 | trash | Deleted Items | Gelöschte Elemente | Delete | unread | `Trash` |
| 5 | junk | Junk Email | Junk-E-Mail | Folder Prohibited | total | `Junk` |
| 6 | archive | Archive | Archiv | Archive | unread | `Archive` |
| 7 | outbox (virtual) | Outbox | Postausgang | Mail Arrow Up | total | none; backed by the outbox (D-108) |
| then | none | server name | server name | Folder | unread | any |
| last | shared root | Shared with me | Für mich freigegeben | Folder Person | none | `Shared/` |

- The Outbox node is shown only while the account has sends that are not finished: waiting, scheduled, failed or undecided. Selecting it shows them in the message list; rows, states and actions are defined in `ui-03` 12.6. The count is in the danger colour while an item needs a decision. When the last item is gone and the Outbox is the current folder, the Inbox is selected.
- User folders are sorted A to Z by display name with the user's culture, ignoring case (must). **The order by hand (today)** has no switch. "Move up" and "Move down" in the menu of a folder, or dragging it to the line between two others (7.7), gives all own folders of the same parent a position. Folders that come later follow them A to Z. "Sort A to Z" takes the positions of that level away again and can be chosen only where there are some. The position is a property of the folder, kept in cowlook because no mail server knows one, and follows it to every browser. A new name keeps it, another parent does not. Folders with a role stay in front, those of others at the end, and neither can be moved. Every list of folders in cowlook uses this order.
- Folders can have children at any level, including the Inbox (mailcow files tagged mail into subfolders of the Inbox, R04 2.3).
- A folder that cannot hold messages is shown as a container: muted label, no count, not selectable, not a drop target.

### 7.3 Rows and counts

Row, left to right: indentation by level, chevron when the folder has children, icon, name, trailing slot. The trailing slot shows the count; on hover or focus it shows a More button that opens the context menu. Whether the reference hides the count while the button is visible is unverified.

- The count is the number of unread messages, except for Drafts, Junk Email and Outbox, which show the total, as in the reference. Zero shows nothing. Counts are message counts in every conversation mode.
- Unread counts use the brand colour and semibold weight; totals use the neutral secondary colour and regular weight.
- Tooltip and first line of the context menu: "<name> - N items (M unread)". When the display name differs from the server name, the tooltip adds the server path.
- Selected row: selected-row fill, rounded corners, semibold name, filled icon. Long names end in an ellipsis.
- Counts change optimistically with the user's own actions and are corrected by the confirmed values (D-18).
- Indentation stops growing after six levels; deeper folders keep the indentation of level six.

### 7.4 Expanding, selecting and keyboard

- Clicking the chevron expands or collapses and never selects. Clicking the row selects and never expands.
- Selecting a folder loads it into the message list and makes it the folder context of all commands.
- Expansion state of sections, account roots and folders is stored per user (14.2) and restored at start. Folder ids are durable (D-61), so favourites, order and expansion survive a purge of the cache.
- Keyboard (tree pattern of the ARIA authoring practices): Up and Down move focus; Right expands or moves to the first child; Left collapses or moves to the parent; Home and End; typing letters jumps to the next folder whose name starts with them; Enter selects the focused folder and keeps focus in the tree; Tab moves to the message list; F2 renames; Delete runs `folder.delete`; Shift+F10 or the menu key opens the context menu.
- Selection does not follow focus, so moving through the tree with arrow keys does not load every folder.

### 7.5 Context menus

| Target | Items, in order | Rules |
|---|---|---|
| Folder | "N items (M unread)" (not interactive); Create new subfolder; Rename; Move; Delete folder; Empty folder; Mark all as read; Add to Favorites or Remove from Favorites; Move up, Move down, Sort A to Z (own folders, 7.2) | Rename, Move and Delete are disabled on standard folders and where rights are missing. Create is disabled where the server does not allow children. Empty needs a total above zero. Mark all as read needs unread messages. |
| Favorite | "N items (M unread)"; Mark all as read; Remove from Favorites; Move up; Move down | Move up and Move down reorder the favourites and are the non-drag alternative (must). |
| Favourite category, **today** | Remove from Favorites; Manage categories; Move up; Move down | |
| Favorites header | Add favorite (opens the folder picker); Hide Favorites | |
| Account header | Create new folder; Sync now; Account information (opens `ui-04`) | |
| Shared with me, owner nodes | none | |

**Today** the menu also has "Share…" for every own folder that holds messages (7.8). Folder colours, folder count mode, and opening a folder in a new window are later.

### 7.6 Create, rename, delete, empty

**Create and rename, inline.**

1. Create inserts a text box at the position of the new child and expands the parent. Rename replaces the label by a text box holding the current name, selected.
2. Enter commits. Esc cancels. Leaving the box commits when the name is not empty and has changed; otherwise it cancels.
3. The client trims the name and rejects, with an inline message under the box, an empty name, control characters, the hierarchy separator of the account and a name that a sibling already has.
4. On commit the row shows the new name with a spinner in the trailing slot until the server confirmed it.
5. On success the tree is sorted again and the folder keeps focus. On failure the box reopens with the typed text and the problem title under it.

**Delete folder.**

1. A confirmation dialog names the folder, the number of messages and subfolders, and the rules and identities that use it.
2. The folder moves below Deleted Items, as in the reference, and can be moved back. An Undo toast is offered (10.3).
3. A folder that is already below Deleted Items, or whose Deleted Items folder accepts no subfolders (right `createChild`), gets a second, stronger confirmation and is deleted permanently.

**Empty folder.** After confirmation, Deleted Items and Junk Email are emptied permanently, including the subfolders of Deleted Items. Any other folder is emptied by moving its messages to Deleted Items. It shows a progress toast (10.3).

**Mark all as read** marks every message of the folder as read. Undo is after R1.

**Today** "Export all messages" in the menu of a folder gives one ZIP file with a file for each message, named by its time and subject and dated like it. It is written while it is sent, so a large folder takes its time and needs no room on the server; if it breaks off, the browser says that the download failed. Messages somebody deletes meanwhile are left out. Messages the mail server does not hand out are left out as well, and the text file "Left out.txt" in the ZIP names them; a connection that breaks is tried again twice. Names have 100 characters at most. Folders below it are not in it. A person saves one folder at a time. While another one runs, or as long as cowlook has not read all messages of the folder, a dialog says so and offers to try again.

**Today** "Import messages…" in the same menu, or files dropped on the page, bring messages into a folder: `.eml` files, a ZIP file with such files, or a mailbox in the mbox format, each up to 50 MB. The kind is seen from the content. A message whose Message-ID is in the folder already is not added again, so a file that was interrupted can be sent once more. Messages arrive as read, with the day they were written, because no file says for certain when they had arrived. Nothing can be imported into Drafts and Snoozed.

### 7.7 Drag and drop, and the alternatives

| Gesture | Effect | Tier | Alternative without dragging |
|---|---|---|---|
| Drag one or more selected messages onto a folder or favourite | move | must | `mail.moveTo` (6.8) |
| Same with Ctrl held | copy (reference unverified) | after R1 | `mail.copyTo` |
| Hover over a collapsed parent while dragging (delay: `ui-01` 11.7) | expands it | must | not needed |
| Drag a folder onto another folder | make it a subfolder | must | `folder.move` |
| Drag a folder between siblings: a line shows the place as soon as the folder moves | reorder | **today** built | `folder.orderUp`, `folder.orderDown` |
| Drag a folder onto Favorites; drag inside Favorites | add; reorder | **today** built | `folder.favourite`; `folder.favourite.up`, `folder.favourite.down`, the same for `mail.category` and `mail.person` |
| Drag one or more selected messages onto a favourite category | give them the category | **today** built | `mail.categorize` |

**Today, inside the favourites:** while a folder is dragged that is no favourite yet, a field "Add to favourites" stands at the top of the pane, also when the folders are scrolled, and adds it at the end. On a favourite folder it gets the place of that one; it is not moved into it, which only the tree does. Folders with a role, for example the inbox, and shared ones can be dragged as well, but only there.
A line shows where a favourite lands. Folders, categories and people stay among their own kind, each in its own order. Every change of place is announced in the status.

Rules: valid targets highlight; the source folder, containers, shared roots and folders without insert right show the not-allowed cursor and no highlight. The drag image is a chip with the number of messages. A row that is dragged without being selected becomes the only selection first. Dragging is not offered on touch devices in R1 and not for a selection of kind "all in query" (8.8). Dropping runs the same command handler as the alternative, including Undo.

### 7.8 Shared mailboxes

**Today** folders of other mailboxes stand under "Shared with me", below a node with the address of the owner. A folder is read from the moment somebody opens it, and from then on with the others (04, 8.2). They cannot be renamed, moved, emptied or deleted.
The rights of each folder are known (`canMarkRead`, `canFlag`, `canInsert`, `canDelete`). Commands that are not allowed are disabled in the command bar; tried in another way, for example with a key, they are not sent, and the status says that the person who shares the folder has not allowed that.

**Sharing (WP-506).** "Share…" in the menu of a folder opens `FolderShareDialog`. Every change is made at once, as in SOGo.
The controls stay usable while a change is saved, so that whoever uses the keyboard keeps their place. Changes run one after another, and each is made to what the one before has left. When a person was taken off the list, the focus goes to the heading "Who has access". Escape closes the dialog at any time.

| Part | Content |
|---|---|
| What to share | this folder; with all below it, if there are any; the whole mailbox: all folders there are now. A new folder below a shared one inherits its rights from Dovecot; a new one at the top does not |
| With | one or more people, with the suggestions of the compose form. An address nobody has at this mail server is refused; the calendar server of mailcow knows that |
| What they may do | Read (see, read, mark as read); Read, file and delete; Everything, sharing too. "Something else" stands for any other combination and stays as it is until somebody chooses |
| Each right | the eleven rights of RFC 4314, one check box each |
| Who has access | people, groups set by the administrator, everybody. mailcow forbids "everybody" for mail unless its operator allows it, so it is only listed and never offered |
| Write to them | opens a message with a text that says where the folder is. Nothing is sent by itself |

A colleague sees a new folder within five minutes, or at once after a manual refresh (04, 8.2).

R1 shows mailboxes that are reachable through the server's shared namespace (D-12) as "Shared with me", then one node per owner (label: owner address, icon Person), then the owner's folders the user may see.

- Inside an owner node the folder `INBOX` is shown as "Inbox" with the inbox icon. All other folders show their server names with the Folder icon.
- The per-folder rights enable or disable commands: mark as read needs `setSeen`, flag `setFlags`, delete and move away `deleteMessages`, drop and copy into `insert`. Pinning needs `setKeywords`, and the other users of the folder see the pin.
- Delete, Archive and Junk in a shared folder move the message to the signed-in account's own Deleted Items, Archive or Junk Email, as the reference does by default. Proposed; moves across namespaces are unverified on mailcow (G5).
- Read state in a shared folder is shared with its other users. The mark-as-read setting applies unchanged; the user guide says so.
- Shared folders can be favourites. They never count towards the window title.
- Adding a shared mailbox by hand is not needed: the server lists what is shared.

### 7.9 States

| State | Presentation |
|---|---|
| First load | eight skeleton rows |
| Load failed | problem title and Retry in the pane |
| Account synchronising for the first time | spinner at the account header; tooltip "Synchronising. Older messages are still loading." |
| `connection.state` is `attentionRequired` | warning icon at the header and a row for the `action` the server names: sign in again (R2, R3), or "Contact the administrator" |
| `connection.state` is `unavailable` | row under the header: "The mail server cannot be reached. Retrying." |
| Folder operation pending | spinner in the trailing slot of the row |
| Folder operation failed | the tree returns to its previous state; error toast with the problem title |
| Favorites empty | one muted row: "Add folders from their menu." |
| Quota (**today** built; a click opens the page for storage, `ui-04` 12.5; asked for again at most every ten minutes) | last row of the account: a thin bar and "4.2 GB of 10 GB used"; warning colour from 80 %, danger colour from 95 % (the levels at which mailcow sends warnings, R04); absent when the account reports no quota |

## 8. Message list

Reference: R11 2.4. The list is one component on `Virtualize` over a flattened sequence of group headers and rows (D-33).

### 8.1 Header controls

Left: the folder name and a star that toggles `folder.toggleFavorite`. Right: Select (icon Multiselect LTR), Filter (icon Filter), Sort (icon Arrow Sort, with the label "By date" and so on when there is room). When a filter other than All is active, a chip with the filter name and a clear button appears under the header. In select mode the leading slot of the header holds a tri-state check box for `list.selectAll`. The single-row template adds a column header row From, Subject, Received whose cells sort on click (after R1). The pivot between two inboxes of the reference is omitted. "Jump to" is later.

### 8.2 Filter and sort

| Filter | Shows | Tier |
|---|---|---|
| All | everything | must |
| Unread | unread messages; with conversations, those with an unread message in the folder | must |
| Flagged | flagged messages | must |
| To me | an address of the account or of one of the user's fixed identities is in To | must |
| Has attachments | messages with at least one attachment that is not inline | must |
| Has invitations | messages with a calendar invitation | after R1 (built) |
| Category | one category, chosen from a submenu | after R1 |

The filter is not stored: selecting another folder resets it to All. A row that stops matching because of the user's own action (reading a message while Unread is active) stays visible until the list is loaded again.

| Sort key | Orders | Tier |
|---|---|---|
| Date (default) | Newest on top (default), Oldest on top | must |
| From (To in Sent Items and Drafts) | A to Z, Z to A | must |
| Subject | A to Z, Z to A | must |
| Size | Largest on top, Smallest on top | must |
| Importance, Category | high first; by name | after R1 |

**Today** importance is a sort key too. The other keys keep the conversations if they are on. The sort is forgotten when another folder opens, and unread, flagged and to me have buttons under the
header.

Pinned messages stand in a group of their own at the top. Date groups, conversation grouping and the pinned group exist only with the Date key. Other keys give a flat list of single messages (section 13). The sort is remembered per folder for the session (must) and stored per folder when it differs from the default (after R1).

### 8.3 Row templates

Multi-row template, sender first, one preview line. `#` is the unread bar, `AV` the leading element.

```
|#| AV  Sender names (3)                 [att][flag][pin]    <- on hover: [read][flag][pin][delete]
|#|     Subject                                 Tue 14:05
|#|     Preview text, one line ...
|#|     [Category] [Category]                               (only when present)
```

Single-row template (after R1), used when the list is wide enough and the rows setting allows it:

```
|#|[ ]| > | Sender names      [att][flag] | Subject - preview ...   [Category] | Tue 14:05 |
```

| Element | Rule |
|---|---|
| Leading element | per setting: initials avatar (default), check box, or none. Avatars show initials on a persona colour derived from the address; photos are later. In select mode every row shows a check box. On hover the avatar turns into a check box. |
| First line | per setting: sender names first (default) or subject first; the other one becomes the second line |
| Preview | 0, 1 or 2 lines per setting (default 1) |
| Unread | brand bar at the leading edge; sender semibold; subject and time in the brand colour, semibold |
| Selected, focused | selected-row fill; the focus ring is drawn separately and is visible on keyboard focus only |
| Conversation | chevron at the leading edge when the conversation has more than one message; number of its messages in the folder in parentheses after the names |
| Sent Items, Drafts, Outbox | "To:" and recipient names instead of the sender |
| Draft | "[Draft]" in the danger colour before the names |
| Category chips | one line under the preview in the multi-row template, after the subject in the single-row template; overflow as "+N" |
| Attachment chips | **Today** in the roomy density: file icon and name of the first two attachments, in front of the preview; in the others only those that contain a word of the search. The paper clip names all of them (ten at most) |

### 8.4 Density and text size

**Today** compact is a layout of its own, because the owner wants it so (2026-12-28): every message has one line, "sender, subject, beginning of the text, date", at any width of the list. The settings for the order of sender and subject and for the lines of preview have no effect there, and the settings page says so. A row is 33 px high. Below 640 px, where one line would show neither sender nor subject properly, the rows keep their two lines.

Density is a per-user setting with the values Roomy, Cozy (default) and Compact (REQ-UI-04 names it). It changes the vertical padding of rows and nothing else, except that attachment chips exist only in Roomy. Text size Small, Medium, Large is after R1. Values and resulting row heights are in `ui-01` section 6. All rows of one template with the same settings have the same base height; a chip line adds one line.

### 8.5 Markers and text rules

| Marker | Rendering | Data | Tier |
|---|---|---|---|
| Pin | filled Pin icon in the brand colour; the row sits in the Pinned group | pinned state | must |
| Flag | filled Flag icon in the flag red | flagged state | must |
| Importance | Important icon in the danger colour for high; Arrow Down, neutral, for low | importance | after R1 |
| Invitation | Calendar LTR icon | has invitation | must |
| Attachment | Attach icon | has attachments | must |
| Replied, forwarded | Arrow Reply, Arrow Forward, neutral | answered flag, forwarded keyword | must |
| Category | chip with the category colour as tint and its name | categories | after R1 |
| Draft with a send operation | the marker text of `ui-03` 12.3 ("Scheduled ...", "Not sent", "Check sending" and so on) with its icon, in place of "[Draft]" | send operation of the draft | must |

State icons sit at the trailing end of the first line in the order of the table from the trailing edge inwards. Categories are per-account labels with name and colour (D-66). Labels a user defined in SOGo use the same IMAP keywords, but SOGo keeps their names and colours in its preferences, which only the in-stack variant can import (D-25). In R1 keywords are left untouched and not shown.

Text rules:

- Names: display name, or the address when there is none. A conversation shows the distinct senders of its messages in the folder, newest first, separated by semicolons.
- Subject: "(No subject)" in the muted colour when empty.
- Date, in the display time zone and the user's culture (D-41): today shows the time; the previous six days show weekday and time; earlier dates of the current year show day and month; older dates show the short date with year. The tooltip shows full date, time and zone. Proposed; the reference rule is unverified.
- Sender, subject and preview are always rendered as text. No message-derived markup enters the application DOM (D-45).

### 8.6 Date groups

**Today** a click on a header, or Left and Right on it, closes and opens its group. Closed groups stay closed in every folder until the tab is closed.

Group headers are rows with a chevron and a label. Clicking a header or pressing Left or Right on it collapses or expands the group. The collapsed state lasts for the session; the state of the Pinned group is stored. A message belongs to the first group that matches, from the top; empty groups are not shown; with Oldest on top the order is reversed. Groups are computed by the server for the whole result (8.12) in the user's display time zone and with the user's first day of the week. At local midnight the client loads the groups again.

| Key | Label | Contains |
|---|---|---|
| `pinned` | Pinned | pinned items |
| `today` | Today | received today |
| `yesterday` | Yesterday | received on the previous day |
| `thisWeek` | This week | earlier days of the current week |
| `lastWeek` | Last week | the previous week |
| `thisMonth` | Earlier this month | earlier days of the current month |
| `lastMonth` | Last month | the previous calendar month |
| `month:yyyy-MM` | month name; month name and year for earlier years | one group per earlier month |

The reference buckets were seen only in part (R11 2.4); this set is cowlook's definition.

### 8.7 Conversations

| Mode | Release, tier |
|---|---|
| Group messages by conversation (default) | R1.0 must |
| Show messages individually | R1.0 must |
| Group by branches within conversations | later |

Both R1 modes must exist because screen-reader users are advised to work without grouping (R11 2.9).

- A conversation is the set of messages of one thread in one account across its folders, without Junk Email. Messages in Deleted Items belong to it unless the user switched them off (`ui-04`, after R1). In a folder, the conversation row stands for the thread's messages that are in this folder ("members in the folder"). It is positioned by its newest member in the folder.
- The row shows the names of the senders, the base subject, date and preview of the newest member in the folder, and the number of its messages **in this folder**. It is unread when a member in the folder is unread; it shows the flag, attachment and category markers of any member.
- **Today** the number in front of the subject, or Right on the row, opens the conversation in the list: one line for each message with sender, beginning of the text and date, those of other folders with the name of the folder. A click opens that message; Delete on the line deletes it alone. The lines have no check box. An open conversation is read again when something in it changes. The reading pane shows all messages, too.
- Expanding (chevron or Right) inserts one child row per message of the whole conversation, newest first, so there can be more child rows than the count says. Messages from other folders carry the folder name as neutral text. Child rows show sender, preview and date on one or two lines. Collapse with Left.
- Commands on a conversation row act on the members in the folder only. The user's own replies in Sent Items are shown for context and are not moved or deleted. Reply acts on the newest member in the folder. This is cowlook's rule; the reference behaviour is unverified.
- A child row is an ordinary message row for selection and commands.

### 8.8 Selection model

The list distinguishes the focused row (keyboard position), the selection and the open item (shown in the reading pane).

**Today** a click opens a row without selecting it; check box, Space, Ctrl and Shift select. Up and Down open the next message while one is open. The box in the header and Ctrl+A inside of the list select everything the list
stands for, loaded or not; rows can be taken out again. Such an action goes to the server as the query of the list with the exceptions and the time of the choice, so mail that comes later is left alone (05, 5.5). Moving and deleting ask first with the number,
the status line counts along, and there is no undo. Copying and putting off are not offered for it.

```csharp
public abstract record ListSelection
{
    public sealed record None : ListSelection;
    public sealed record Explicit(ImmutableList<ItemRef> Items, ItemRef Anchor) : ListSelection;
    public sealed record AllInQuery(QueryDescriptor Query, ImmutableHashSet<ItemRef> Except, int Total) : ListSelection;
}
public readonly record struct ItemRef(ItemKind Kind, Guid Id);   // Message or Conversation
```

| Input | Effect |
|---|---|
| Click on a row | selects only this row and opens it |
| Ctrl+click, click on the check box, Space | adds or removes the row; does not open it |
| Shift+click, Shift+Up, Shift+Down | selects the range from the anchor |
| Up, Down, Home, End, Page Up, Page Down | move focus and select only the focused row; the row opens after 150 ms without further key presses |
| Ctrl+Up, Ctrl+Down | move focus without changing the selection |
| Enter | opens the focused row; in full view mode shows the reading view |
| Ctrl+A, header check box | selects everything the current query returns (`AllInQuery`), not only loaded rows; removing single rows fills `Except` |
| Esc | clears a multiple selection |
| Right click or menu key on a row outside the selection | selects only that row, then opens the context menu |
| Right click inside a multiple selection | opens the context menu for the selection |

With two or more selected items the reading pane shows the bulk-selection pane (8.10). The selection survives live updates, because ids are stable (D-24). It is cleared when the folder, the filter, the sort or the search changes. Double-click or Shift+Enter opens the message in a new window (after R1). A row in Drafts opens in a compose surface (`ui-03` 3.1) instead of the reading view; a draft that a send holds opens there read-only with the actions of `ui-03` 12.3.

A command on an `AllInQuery` selection is executed by the server on the query with its exceptions (`architecture/05-unified-api.md` 3.9 rule 6); it offers no Undo. Delete, move, archive and junk on more than 50 items ask for confirmation with the exact number (proposed threshold).

### 8.9 Hover actions

On hover and while a row has keyboard focus, four icon buttons replace the state icons: Mark as read or unread, Flag, Pin, Delete (**today** Archive in place of Pin, and the person can choose others: `ui-04`, 12.9). Set flag and pin show in their filled form. The buttons are rendered from the command registry and act on the row, not on the selection. They are not tab stops; keyboard users reach the same commands by shortcut, context menu or command bar. 

**Today** a finger or a pen can also push a row to the side: to the left it is deleted, to the right archived, and both sides can have another command or none (`ui-04`, 12.9). The row follows the finger, and beside it stand the colour, the icon and the name of what will happen; they become strong once the row has gone far enough (35 % of its width, at most 140 px), and then it happens on letting go. Before that the row goes back. It is the same command as the button on the row, so it concerns this row alone, **Undo** takes it back, and what would be gone for good is asked first; whoever says no gets the row back.

- The direction is decided after 10 px. If it is more up or down than to the side, the browser scrolls (`touch-action: pan-y pinch-zoom`) and the row stays. A second finger ends it.
- The first 24 px at both sides of the screen belong to the browser, which goes back a page there. A tap opens, a long press opens the menu, and the mouse drags a row to a folder as before. A pen that holds still first drags too.
- The script works alone while the finger moves. .NET hears only of the end.
- With less movement wanted the row still follows the finger, but it jumps to its place instead of gliding.
- The messages of an open conversation cannot be pushed. Every command is also in the menus, so nobody needs the gesture.

### 8.10 Bulk-selection pane

Content of the reading pane while two or more items are selected: "N messages selected" or "N conversations selected" with the exact number; buttons Delete, Archive, Move to, Mark as read, Mark as unread, Flag, Junk with the enabled state of their commands; a link "Clear selection"; and, for an `Explicit` selection in a folder that holds more, a link "Select all N in this folder" that switches to `AllInQuery`. The pane uses the own illustration for multiple selection from `ui-01`.

### 8.11 Context menu

Rendered from the command registry, in this order, with separators between the blocks:

1. Reply, Reply all, Forward
2. Delete, Archive, Move (submenu: recent targets, "Move to a different folder..."), Copy to folder (after R1), Categorize (after R1), Mark as read or unread, Flag or Unflag, Pin or Unpin
3. Junk (submenu: Mark as junk or Not junk, Block sender), Rules (submenu: Create rule, Manage rules; R1.1)
4. View (submenu: Open in new window, Message details, View source), Print, Download

Commands that need one message are disabled for a multiple selection. The menu of a draft contains Continue editing, Delete, Copy to folder (after R1) and Pin. **Today** "Always move messages of this sender" and "Ignore conversation" (8.15) stand above "Create a rule". Reporting to a vendor, recall, policies, translation and "find related" are not built (section 12). Responding to an invitation from the menu is later.

### 8.12 The list and the windowed query

The list never holds a whole folder. It asks for windows with `POST messages/query` (`architecture/05-unified-api.md` 3.7) and builds the flattened sequence from the group table in the answer.

1. The query names a folder or a search, the filter, the sort with pinned messages first, conversation mode, date groups, the display zone, and a window by position or around a message. `total` counts rows: conversations when they are grouped, messages otherwise.
2. The group table describes the whole result, not the window: key, position of the first row, number of rows (D-74). With it the client knows the length of the flattened sequence, and headers have stable positions, before any row is loaded.
3. Windows around a message (`anchorId`) restore a scroll position, open the message behind a toast and keep the place after a change. The answer contains the position of the window, which `Virtualize` needs because it scrolls to an index, not to an id.
4. Positions are valid only within one `queryState`. When a window arrives with a new one, the client drops its position map, not its summaries, and asks again around the first visible row.
5. `coverage` tells how far back the cache is complete (D-17).
6. A row needs only the summary projection; for a conversation row it carries the thread aggregate of the folder in addition (counts, sender names, merged markers, newest member), all for this folder.
7. Pages have 100 rows. How many are kept in memory is in `architecture/11-client-architecture.md` 5.2 and 5.4.

The rows of the flattened sequence are the types `GroupRow`, `ItemRow`, `ChildRow` and `StatusRow` of `architecture/11-client-architecture.md` 5.4. A `StatusRow` carries the coverage notice, the cap of a search or the notice about drafts without a copy; a page that is not loaded yet is drawn as placeholder rows.

The length of the sequence is the sum over the groups of one header plus, when the group is expanded, its rows and the child rows of expanded conversations. Collapsing a group or a conversation is client state and needs no request. Children of a conversation are loaded when it is first expanded.

### 8.13 Live updates and optimistic changes

1. The event stream says that messages changed and in which folders (D-107).
   **Today** the list is read again, and the first visible row stays where it was when mail arrives above it (11, 5.4). A button "1 new message" stands at the top of the list as long as something came above that nobody has scrolled to; it leads there and gives the first row the focus. It counts lines that are younger than the youngest one when somebody last saw the top, only in lists by date with the newest first, and not in a search. There is no highlight.
2. If the current folder or search is concerned, the client asks for its window again around the first visible row and replaces the group table, the window and the summaries. Other folders are read when they are opened; their counts follow at once.
3. If the list is at its top and no menu, drag or inline edit is active, new rows appear in place with a short highlight that respects the reduced-motion preference.
4. Otherwise the viewport keeps its rows in place by anchoring, and a pill "New messages" with the count appears at the top of the list; clicking it scrolls to the top. Anchoring in `Virtualize` is unverified in a browser (R13 2.5); G13 settles it.
5. Rows removed elsewhere disappear. If the open message was moved or deleted elsewhere, the reading pane keeps it and shows an info bar "This message is no longer in <folder>".
6. The user's own actions are applied at once: rows leave or change state, counts change, the reading pane advances. The confirmed result replaces the guess, and a moved row stays hidden until the list was asked again (11, 5.5). On failure the rows return to their positions with a highlight and an error toast (10.3).

### 8.14 States

| State | Presentation |
|---|---|
| First window loading | skeleton rows in the current template |
| Window loading while scrolling | placeholder rows of the nominal height |
| Empty folder | own illustration and "This folder is empty" |
| Nothing matches the filter | "No messages match this filter" and a button "Clear filter" |
| Cache incomplete (D-17) | last row: "Older messages are still being synchronised" with a spinner; reaching it raises the priority of that range on the server |
| Loading failed | banner at the top of the list with the problem title and Retry; rows already shown stay |
| Drafts folder, drafts without a current copy in the mailbox | notice row at the top: "N drafts are saved in cowlook only", which lists them and opens the chosen one (`ui-03` 11.3) |
| Event stream disconnected | the info bar of the shell (`ui-01` 8.8); the list stays usable from loaded data |
| Manual sync running (after R1) | status line "Synchronising", then "Up to date" for two seconds |

Proposed targets for G13 (unverified): a folder with 50,000 messages opens its first window like any other folder; a selection change is rendered within 50 ms and a window is filled within 200 ms after the response on a mid-range laptop.

### 8.15 Categories, snooze, sweep, block (WP-220)

These were planned for later or not at all and are built.

| Function | What the user does | What happens |
|---|---|---|
| **Category** | Menu "Categorize", also for several rows; the chip in the open message has a button to take it off; the chip filter in the list header | A keyword at the mail server. Colours and names belong to the person and are edited in the settings, 50 at most. The first five are those of SOGo and Thunderbird, so labels from there appear by themselves. Whoever deletes a category keeps the keyword at the messages |
| **Snooze** | Menu with later today, this evening, tomorrow, the weekend, Monday, or a time of one's own, at most a year ahead | The message goes to the folder "Snoozed" and comes back at the top of its old folder, unread and with its marks, also in other programs (`architecture/04-providers-and-mail-sync.md` 10.7). Taking it out of the folder by hand ends the snooze |
| **Sweep** | Menu for one message: move everything of this sender in this folder to Deleted Items; all but the newest; or what is older than ten days. Asks first | Exactly this address, in this folder only, at most 20,000 messages. It is no rule and does nothing for later mail |
| **Sweep from now on** | The same menu: keep only the newest, or delete after ten days, now and from now on | The server does it at once and then once a day, also while nobody is signed in (`CleanUpWorker`). Flagged and pinned messages stay. Settings > Mail > Clean-up lists it and ends it |
| **Clean up a folder** | Settings > Mail > Clean-up: a folder and an age between 7 days and two years | The same once a day for everything in the folder. In the trash and the junk folder messages go for good, flagged ones too, and the time counts since they came into the folder (`SAVEDATE`, RFC 8514), so that an old message somebody has just deleted is not gone the next day. A server that does not note that cannot be told to clean these two |
| **Subscriptions** | Settings > Mail > Subscriptions: everybody who sends newsletters, with number, unread ones and the date of the newest; Unsubscribe, Delete all, Block | Unsubscribing goes the way the newest message names: one click, a message, or the page of the sender. Known are messages that were read into the cache since cowlook asks for the header |
| **Ignore conversation** | Menu of a message or of a row; asks first. In the trash the same entry of the open message is ticked and takes it back | All messages of the conversation go to Deleted Items, except those in Sent Items and Drafts. A rule "Ignored conversations" at the top of the list sends every later answer there as well, also while nobody has cowlook open. It knows the answers by the ids in `References` and `In-Reply-To`. Taking it back moves the conversation to the Inbox. The rule holds 500 ids; the oldest are given up first |
| **Always move** | "Always move messages of this sender" in the menu Move to and in the menu of a message; asks for the folder | One rule for each folder grows by the address, and each address stands in one of them only. What this sender has in the folder of the message moves at once |
| **Block sender** | Menu of a message; asks first | One rule "Blocked senders" at the top of the list grows by the address and sends their mail to Junk Email; the open message goes there at once. If another program's filter is active, the rules page opens instead and says what is in the way |

| **Quick steps** | A menu in the command bar and in the menu of a message; Ctrl+Shift+1 to 9 for the first nine; made under Settings > Mail > Quick steps (`ui-04`, 12.7) | Several actions under one name, done one after the other for the ticked or the open messages, and taken back together with one "Undo". Not for a whole list. A step whose folder or category is gone, or that is not allowed in this folder, does nothing |

The rules of the last three are known by what they do, not by their name. Whoever changes more than the name or the addresses makes a rule of their own of it, and the next time a new one is made. If another program's filter is active, the rules page opens and nothing moves.

## 9. Reading pane

Reference: R11 2.5.

### 9.1 Positions and opening rules

- Positions: 3.2. In full view a bar above the message offers Back (`reading.close`, also Esc), Previous and Next.
- **Today** there is no empty pane: while no message is open, the pane is hidden and the list has the whole width, in every density (wish of the owner, 2026-12-28). The first click on a message opens the pane beside the list, the cross in it or Esc closes both again. While several messages are selected the pane stays as it is. The next paragraph is the older plan.
- Nothing is opened at start. The empty pane shows the own illustration and "Select a message to read". Opening the first message at start is after R1, as a setting. While a compose session is open in the pane, it stays there until the user selects another item (`ui-03` 3.2).
- **Today** both are settings: a message counts as read when it is opened (default), after four seconds, or never; and after a deletion the next one, the one before or none opens.
- After the open message is moved or deleted, the pane opens the next item (default), the previous item or nothing, per setting (`ui-04`). Next means the row below in the current order.
- Mark as read follows the setting of `ui-04`, with the documented values of the reference: when the selection changes (default), after a delay of 0 to 30 seconds (5), or never. It applies to the messages shown expanded. A message the user marked as unread by hand is not marked as read again until it is opened anew.

### 9.2 Conversation stack

1. A subject card: the subject in semibold on its own card.
2. One card per message of the conversation, newest on top (default) or newest on bottom per setting (**today** `mail.reading.order`). Without conversation grouping, or with the setting "show only the selected message" (after R1), there is exactly one card.
3. On opening, the selected message is expanded. For a conversation row that is the newest member in the folder; unread members are expanded too, at most ten. All other cards are collapsed.
4. A collapsed card is one row: avatar, sender, one line of preview, date; unread ones with a semibold sender. Click or Enter expands it and loads its body. The layout of collapsed cards in the reference is unverified.
5. Cards of messages from other folders show the folder name as a neutral chip. A draft in the conversation shows a draft card: "[Draft]" or the marker of its send operation (8.5), recipients, the first line and the buttons Continue editing, which opens the inline reply surface (`ui-03` 3.1), and Discard. Its body is not rendered in the card.
6. (**Today** on top of every expanded card instead, 9.4.) Under the last expanded card: outlined buttons Reply, Reply all (when the message has more than one recipient) and Forward.
7. An open inline reply stands above the card of the message it answers (`ui-03` 3.1). The lower edge of the pane is reserved for the tabs of open drafts (`ui-03` 3.2, after R1).

### 9.3 Message header

```
(AV) Sender Name <address> [External]                 [sun] [reply] [reply all] [forward] | [...]
     To: Ada, Bo, Cy +3 v                                              Wed 23 Dec 2026 16:31
```

- Avatar with initials on a persona colour; photos are later.
- The sender address is always shown beside the display name (R15 2.3). Control characters that change text direction are removed by the server.
- The recipient line shows names on one line with "+N". Expanding shows To, Cc, Bcc (own sent mail), Reply-To when it differs from the sender, the full date, and "Delivered to" with the receiving address when it is not the mailbox address (after R1).
- The timestamp shows weekday, date and time in the display zone; the tooltip adds the zone.
- The "External" tag marks senders outside the account's own domains. The server decides; the operator can switch the tag off (section 19). It arrives with the body (9.5).
- Clicking the sender opens a menu: New mail to this address, Copy address, Search mail from this sender, Block sender (after R1).
  **Today** a click on the sender or on a recipient opens a small card with the picture, the name and the address: write a message, show everything this person has written, and open or add the contact. Blocking is in the menu of the message; there is no command to copy the address.

### 9.4 Actions and the More actions menu

**Today** Reply, Reply all and Forward stand between the sender and the text, where they are seen without scrolling (owner, 2027-01-01); on a phone as icons. The menu beside them has read or unread, delete, create task, create event, block sender, create rule, open in new window, print, show as text, show on white (the switch of 9.8, for mail without colours of its own), source and save.

- **Create task** makes a task from the subject. Its notes name sender, date and subject and hold the address `mail/message/{id}`, which finds the message as long as it is in the mailbox.
- **Create event** opens the form of the calendar with subject, text (4,000 characters at most) and the people of the message, without the person themselves, 50 at most. Nobody is invited before the form is saved, and only where the calendar can invite (`ui-05`, 8.2).
- **Open in new window** shows the message alone at `mail/message/{id}`; answering works there. A double click on a row does the same.

The message toolbar of a card contains, from the leading side: the canvas switch (dark theme only, 9.8), Reply, Reply all, Forward, a divider and More actions. It is one tab stop with arrow-key movement. Reactions and add-in entries are omitted.

More actions, in order: Reply, Reply all, Forward, Forward as attachment (after R1); Delete, Archive, Move to, Mark as unread, Flag or Unflag, Pin or Unpin, Categorize (after R1); Junk or Not junk, Block sender (after R1); Create rule (after R1); Print; View with Message details, View source, Open in new window (after R1), Show as plain text (after R1); Download; Show on white or Show on dark (dark theme). All entries come from the command registry and act on the card's message.

### 9.5 Info bars

**Today** Junk Email also has a link to mailcow's page for the spam filter, and one to its quarantine (13 of `ui-04`) or to cowlook's own page for it (12.6 there). There are bars for suspicious links, a forged sender, blocked pictures, signed or encrypted messages, a message shown as text, and for newsletters: "Unsubscribe" sends one request where the sender supports that (10, 7.3), opens a mail to
the list, or leads to a page of the sender. The bar for blocked pictures is also shown in Junk, where another one says so. Two more warn when
replies go to another domain, and when the name of the sender contains another address. "External" stands beside an address outside of the domains the person can send from (10, 4.6).

Info bars are stacked between the header and the attachment well, in the order of the table. They are drawn by the application, never inside the body frame, because the body can imitate them. Wording is cowlook's own. Rules and data come from `architecture/10-security.md` 4.

The authentication verdict, the sender indicators and the state of remote content exist only after a message was opened for the first time, because synchronisation does not read these headers (D-45; `architecture/06-data-model-and-storage.md` 4.5). They arrive with the rendered body (`meta`), at every opening. The bars that depend on them, marked * in the table, therefore appear together with the body and never after it; until then neither the body nor a judgement about the sender is shown. The message list shows no such judgement.

| Bar | Shown when | Kind | Text and actions | Tier |
|---|---|---|---|---|
| Unverified sender * | the back end's own authentication result says the message failed DMARC | warning | "The sender of this message could not be verified." Details opens Message details | must |
| Sender name mismatch * | the display name contains an address that differs from the sender address | warning | "The sender name shows a different address than the real sender <address>." | after R1 |
| Junk notice | the message is in Junk Email | warning | "This message is in Junk Email. Remote content stays blocked." Not junk; Enable links (after R1), where links are switched off in junk mail | must |
| Suspicious links * | the server marked links whose text and target differ or whose host imitates another | warning | "This message contains links that do not lead where they claim to." Details lists them with their real host | must |
| Remote content blocked * | the body has remote content and it is not shown | info | "Remote content was blocked to protect your privacy." Show blocked content; Always show from <address> | must |
| Remote content shown * | remote content is shown | info, quiet | "Remote content is shown. n trackers were blocked." | after R1 |
| Encrypted or signed | the structure says so | info | **today** see 9.11 | after R1 |
| Reply address | Reply-To differs from the sender | info | "Replies go to <address>." | must |
| Message state | answered, forwarded, importance | info | **today** "You replied to this message on <date>." and "You forwarded this message on <date>.", with a link that opens what was sent; the importance is after R1 | after R1 |
| No longer here | 8.13 step 5 | info | "This message is no longer in <folder>." | must |

**Today** the line about an answer comes from the marks `\Answered` and `$Forwarded`. The server looks for what was sent in the folder for sent messages of the same account: a message whose last reference is this one, whatever its subject is now. A prefix such as "FW:" makes it a forwarded one. Without a copy there, for example after an answer from a phone that stores none, the line has neither a date nor a link.

Rules for remote content (D-46):

1. A message opens with remote content blocked unless the sender's address is on the user's allow-list and the message is not in Junk Email. The result of the authentication checks plays no part (D-112): the proxy hides the reader, so a forged sender learns no more than the time of opening.
2. "Show blocked content" shows it for this message in this view only. The client obtains a permission for one showing from the server; the body is not loaded again and nothing is stored. The images are loaded through the server's proxy; the browser never contacts the sender's hosts.
3. "Always show from <address>" adds an allow-list entry and then acts like step 2. It is not offered in Junk Email. Whole domains are after R1.
4. Images of one pixel and hidden images are removed on the server and never shown.
5. If the operator has switched the proxy off, the bar has no actions and reads "Remote content is blocked by your administrator."
6. The allow-list is managed in `ui-04`.

Banners about the whole mailbox are in 10.4.

### 9.6 Invitation card

A message with a calendar invitation shows the invitation card under the info bars and above the attachment well (D-27, REQ-IMP-09). It arrives with R1.2; until then the invitation is an ordinary message with an attachment and the marker of 8.5. Content, situations, actions and the response flow are defined in `ui-05` 10.2 and 10.3; the outcome on SOGo depends on G4. The mail module adds:

**Today** the context menu of a message with an invitation has Accept, Tentative and Decline as well (`ui-05` 10.3).

1. The calendar part is read only when the message is opened (D-111). A reply to the user's own meeting or a cancellation takes effect at that moment; the card then says what was changed.
2. The card keeps its place while its details load (skeleton).
3. Nothing is shown as answered that the server did not confirm (D-18).
4. In Junk Email, Deleted Items, Drafts and Sent Items the card has no response buttons.
5. After a response the message stays where it is. Deleting the invitation after the response, as a setting, is later.

### 9.7 Attachment well

The well sits directly under the info bars and above the body. **Today** a click on a picture opens it in a viewer with the other pictures of the message; a text file (10, 6) opens in a viewer with its first MiB; every other file is downloaded. Pictures show a small image in the card. Programs, scripts and everything else that a double click starts (the list is in 10, 6) ask before the download and name the sender's address; so does "Download all" if one of them is among the files.

- One card per attachment that is not shown inline: file-type icon from the catalogue (generic glyphs, no product icons), name with an ellipsis in the middle so the extension stays visible, size.
- Card menu: Preview (raster images in a dialog, plain text up to 1 MB rendered as text by the application) and Download. Clicking the card previews when possible and downloads otherwise. PDF files are downloaded in R1; a viewer in a new tab is unverified (`architecture/10-security.md` section 6). Executable and script types ask before the download.
- With two or more attachments a summary line "N attachments (total size)" and "Download all", which downloads one archive built by the server.
- More than two rows of cards collapse behind "Show all N attachments" (after R1).
- Downloads and previews are plain browser requests to server addresses with a download disposition (D-45); attachment bytes never pass through WebAssembly memory (D-31).
- **Today** a click on a PDF (`.pdf`) opens it in the viewer of the browser, in a new tab; "Save" stands below it. The server looks into the file first: what does not begin like a PDF is saved instead. Tried in Chromium and Firefox; a browser without a viewer saves it.
- **Today** a click on a card with contacts shows them first: name, organisation, addresses, numbers, birthday and notes of the first 50, as text without links, because anybody can write such a file.
- **Today** a card with contacts (`.vcf`) or events (`.ics`) has a button below it: "Add to contacts…" or "Add to calendar…". It opens the dialog for importing with this file (`ui-05`, 3.6; `ui-06`, 3.6), and only there the bytes pass through the application. An invitation has its own card instead (9.6).
- **Today** an attached message opens above the message: subject, sender, recipients, date, its files, and the text in the same protected frame. One in it opens in the same way, and closing it leads back. A file that ends in `.eml` counts as a message, because many programs, cowlook too, attach them like that. Nobody has checked the header of such a message, so no sender in it is trusted and pictures from the Internet need a click every time. It cannot be answered; it can be saved. Saving to cloud storage, opening in a desktop application and dragging a card to the desktop are not built.

**Today** the files in a `winmail.dat`, the container in which Outlook sends attachments to people it takes for users of Exchange, stand in its place, also messages that are attached in it. A container that holds nothing but the text of the message, that is broken or larger than 40 MB is shown as the file it is.

### 9.8 Body host and original colours

Sequence for showing a message:

1. The reading pane receives the message id. The card renders its header at once from the summary the list already holds.
2. The card requests the detail projection: full recipients and attachment list; for an invitation also the card data.
3. The `frame` module of `SandboxedFrame` (`architecture/11-client-architecture.md` 8.2) receives the id and the display options, fetches the rendered body as JSON and assigns it to the sandboxed frame. .NET code sees the metadata only; the body enters neither WebAssembly memory nor the application's own DOM (D-59, D-45).
4. The metadata of the body delivers the facts the bars of 9.5 need. Bars and body are shown together.
5. The module gives the frame the height of its content, so the reading pane scrolls as a whole and the frame has no scroll bar of its own. Content wider than the card scrolls horizontally inside the card. Unverified per browser (G12); the fallback is a fixed height with inner scrolling.
6. The mark-as-read rule of 9.1 runs.

Changing the display (original colours, showing remote content, zoom) sets attributes on the frame and does not fetch again. Links open in a new tab. Links that address mail open compose in cowlook (after R1; `ui-03` 13.4), and links the server marks as suspicious ask for confirmation first (after R1); both need the parent page to handle clicks in a frame without script, which is unverified (G12). Suspicious links are listed in their info bar in every case. Plain-text messages go through the same host.

**Today** the body comes as an ordinary answer through .NET, and showing pictures or the plain text asks for it again (05, 5.5). Suspicious links are named in a bar, and lead to a page that asks first (`/leave`): it says what is wrong, what the message shows and where the link really leads, and "Open the link anyway" goes on. It needs no script in the frame, works in every browser, and shows only links cowlook has sealed itself. The switch exists in the menu of the message. The stored setting is `appearance.lightReadingPane`, a checkbox under Settings, Appearance; it is shown in every theme and works in the dark one.

Dark mode (D-113):

- A message **without colours of its own** (most mail between people) is shown on the dark canvas. Every other message is a **light card** inside the dark interface: white canvas, original colours. The server decides which (`meta.darkMode`).
- Each expanded card has a switch in its toolbar that changes the canvas: a sun icon "Show on white" or a moon icon "Show on dark". It changes only the background and the default text colour, never the sender's colours. The state belongs to the card, is not stored and is gone when the message is opened again.
- `appearance.lightReadingPane` (stored setting) shows all bodies on white while the application stays dark; the switch is then hidden. Headers and cards keep the theme.
- After R1.0: adapting the sender's colours on the server (`architecture/10-security.md` section 5), so that coloured mail can be dark too.
- In the light theme there is no toggle.

### 9.9 Print, details, source, download

| Function | Behaviour |
|---|---|
| Print (`mail.print`, also Ctrl+P while a message is open) | Prints one message through a second, hidden frame (`architecture/10-security.md` 3.10): a header block (subject, sender, recipients, date, attachment names) added by the application, then the body at full height, always on white, with remote content as currently shown. The browser's print dialog opens when the body has loaded. Unverified in the target browsers (G12); the fallback is a print style sheet for the application page. |
| Message details (`mail.viewDetails`; **today** `mail.message.details` in the menu of the message, without the size) | Dialog with three parts: summary (sender, Reply-To, recipients, date, message id, folder, size), authentication (SPF, DKIM and DMARC as the back end reported them, or "no data"; known because the message is open), and the internet headers as selectable monospace text with a Copy button. Headers are text, never markup. |
| View source (`mail.viewSource`) | Opens the raw message as plain text in a new tab, served by the server with a text type; large messages are cut with a link to download. |
| Download (`mail.download`) | Saves the message as an `.eml` file through a server address with download disposition. |
| Open in new window (after R1; **today** built, 9.4) | Opens the message in its own tab or window with a compact command bar and without folder pane and list. |
| Zoom (after R1) | 50 to 200 % for body frames; stored per user. |

### 9.10 States

| State | Presentation |
|---|---|
| Nothing selected | **today** the pane is hidden (9.1); planned: own illustration, "Select a message to read" |
| Body loading longer than 400 ms | skeleton lines in the card; the header is already there. **Today** a bar runs below the buttons after 0.15 s and "Loading message…" stands above the preview after 0.4 s, also while a message is fetched again with its pictures |
| Body failed | problem title in the card with Retry, "Show as plain text" and Download |
| Body too large to render | notice "This message is too large to display" with "Show as plain text" and Download |
| Detail failed | header from the summary stays; error line with Retry |
| Message gone (deleted on the server) | "This message no longer exists" and the pane follows the after-delete setting |
| Several items selected | bulk-selection pane (8.10) |

Keyboard in the pane: Tab moves through subject, card headers, toolbar, info-bar actions, attachment list, body frame and reply buttons. Enter on a card header expands or collapses. Home, End, Page Up and Page Down scroll the pane. Esc returns to the row in the list; in an open compose surface it follows `ui-03` 11.6 instead.

### 9.11 Signed and encrypted messages (WP-221)

**Today** S/MIME and OpenPGP are read, OpenPGP also in the old form in which everything is in the text. Keys are managed under Settings > Mail > Signing and encryption (`ui-04` 6.2).

| State | What the message says |
|---|---|
| Encrypted, key locked | A field for the passphrase in the message. The technical parts are not listed as files |
| Encrypted, opened | That it was encrypted, and whether its subject was hidden as well. The real one then stands as the heading, in the list and in an answer, until the key is locked. In the database it stays `[...]`, so searching and sorting do not know it |
| Encrypted, no key fits | So, with the way to the settings. The encrypted file can still be saved |
| Encrypted, damaged or not protected against changes | It is not shown, because the text could have been put together by somebody else |
| Signature: confirmed | Unchanged, the key names the address of the sender, and an authority the server trusts or the person vouches for it |
| Signature: unconfirmed | Unchanged, but nobody vouches that the key is genuine |
| Signature: other address, altered, unknown key, ended, unreadable | A warning each in its own words |

1. Only what protects the message as a whole counts. An encrypted part beside readable text stays closed, because the two together could give the secret one away.
2. A message that came encrypted never loads pictures from the Internet, not even after a click or from a trusted sender.
3. The decrypted text stays in the memory of the server for one request. It gets neither into the cache of messages nor into the preview or the search, and the browser keeps no picture of it.
4. An answer to a message that was opened quotes it and is encrypted as well (`ui-03` 10.5). As long as the key is locked, the answer quotes nothing, and forwarding attaches the message as it came.
5. Whether a certificate was withdrawn is not asked, because the question would tell the authority who reads what.

6. A message can bring the key of its sender along: as the certificate of its signature, as a file, or in the header `Autocrypt`. The message then offers to add it. Only a key for the address of the sender counts, and it is not confirmed by that.
7. A message that is attached to another one opens in the same way.
8. If a signed message has another subject outside than the one that was signed, the signed one is shown.
9. The list shows no paperclip for signatures and for encrypted messages. Whether there is a file in one cannot be seen from outside.

Not built: key servers that hold the keys of everybody.

### 9.12 Reading aloud (**today**)

"Read aloud" in the menu of a message reads who it is from, the subject and the text, without quoted lines and with only the host of web addresses. A bar above the text has Pause and Stop; leaving the message stops it. The voice is one of the device (`localService` of the browser's speech interface) for German or English, whichever the small words of the text speak for. Voices that send the text to their maker are not used; a device without one of its own is told so.

## 10. Notifications and feedback

### 10.1 New mail

- A new message appears in list and counts without user action (8.13).
- An in-application toast for a message newly delivered to the Inbox while the application is open. It shows sender, subject and one line of preview with the actions Mark as read and Delete; a click opens the message. Life time and stacking follow `ui-01` 11.4; more than three are summarised as "N new messages". Only messages the server marks as new mail (`newMailIds`) raise a toast, so none appears for mail that arrives through the first synchronisation, back-fill or a move; none is shown either when the message is visible at the top of the current list.
- Both notifications can be switched off in `ui-04` 6.1.
- after R1: a browser notification with the same content while the tab is hidden, after the user switched it on in `ui-04` and granted the browser permission. **Today** both are built. The toast (`MailNotices`) stays for ten seconds in which somebody could read it: the time stands still for the pointer, the focus and a hidden tab. A click opens the message in its folder. Whoever looks at the beginning of the inbox gets none.
- **While no tab is open (today).** Under Settings, Notifications, "While cowlook is closed", somebody lets this browser be told about new mail and due reminders (Web Push; `architecture/10-security.md`, 7.4). A click opens the message, in a tab that is there or in a new one (`/mail?open=<id>`). More than three messages at once are one notice. "Show sender and subject" can be switched off for a locked screen. The switches "Show a notice when new mail arrives" and "Show reminders in a window" count here as well. It ends with the session, comes back after the next sign-in in the same browser, and is not offered on a computer somebody has called shared. "Send an example" shows whether the device lets notices through.
- **An application of its own (today).** A browser can install cowlook (`manifest.webmanifest`): it has an icon with the number of unread messages, a window without the browser around it, entries for a new message, the calendar and the tasks, and is among the goals when another application shares a text or a page. On an iPhone notices need that. Nothing works offline.
- **Today** "Play a sound for new mail and reminders" is off at the beginning and plays once when it is switched on. The two notes are made in the browser and are not the reference's. A notification pane is later.

### 10.2 Window title

**Today** it is "(N) <product name>", and the icon of the tab has a dot while something is unread.

The title is "(N) <folder> - <product name>". N is the number of unread messages in the Inbox of the primary account (R2: the sum over all accounts) and is left out when zero. <folder> is the current folder or "Search". The title follows count changes within two seconds. A badge on the browser tab icon is later.

### 10.3 Operation toasts and undo

**Today** there are none: Undo is a button in the command bar and Ctrl+Z, for the last action, and an action on a whole list counts along in the status line, without Stop.

Operation toasts appear at the bottom of the message list: text, Undo, Dismiss. Look, place and life time are defined in `ui-01` 11.4.

| Operation | Text | Undo |
|---|---|---|
| Delete | "Moved to Deleted Items" | moves back |
| Archive | "Moved to Archive" | moves back |
| Move | "Moved to <folder>" | moves back |
| Junk, Not junk | "Moved to Junk Email", "Moved to Inbox" | moves back |
| Delete folder | "Folder moved to Deleted Items" | moves back |
| Mark all as read | "Marked as read" | restores unread (**today**, for an hour; `undo-mark-all-read` in `architecture/05-unified-api.md` 5.4) |
| Permanent delete, Empty folder | no toast; confirmation before the operation | not possible |

- Undo is a real button in the tab order, and `mail.undo` (also Ctrl+Z outside text fields) undoes the newest undoable operation of the session even after its toast has gone. The undo stack holds ten operations for ten minutes (`architecture/11-client-architecture.md` 5.2, 12.3).
- Undo is the inverse action. A moved message keeps its id (D-24), so it returns as the same item. On mailcow, undoing a junk move trains the filter in the other direction (3.6).
- Failure: the optimistic change is rolled back and an error toast shows the problem title and, where the problem is retryable, Retry.
- An action on many messages runs in several requests (D-108). A progress toast shows "Moving 1,240 messages... 35 %" with Stop and ends with the result. Leaving the page asks first, because the rest would not be done; what was moved stays moved.
- The "Sending" toast with Undo is defined in `ui-03` 10.4 and uses the same place. While its interval runs it is an entry of the same undo stack.

### 10.4 Mailbox banners

**Today** built, with "Turn off", which keeps the texts for the next time. What a rule sends on is named as "A rule forwards some of your mail to …". The cross hides the banner about forwarding until the next session. Planned as after R1: a banner above the message list of the Inbox while automatic replies are on ("Automatic replies are on." Turn off, Settings) or mail is forwarded, by the forwarding setting or by a rule ("Your mail is forwarded to <address>." Settings). Forwarding is a known way to keep access to a taken-over mailbox (R15 2.1), so this banner cannot be dismissed for good; it returns with every session.

**Today** there are the two banners that are musts, above the list of the Inbox. They use what the server knows of the filters without asking the mail server, so they cost nothing at the start; changes arrive over the event stream.

R1.1 must: when cowlook finds at sign-in that another program has activated its own filter script, a banner says "Your rules are not running, because another program activated its own filter script." with Open rules, which leads to the take-over of `ui-04` 8.9 (D-22, D-72). A second banner appears when both cowlook's automatic reply and one in the older script are switched on (`two-replies`, for example after somebody set an out-of-office on a phone): "Two automatic replies are switched on; new mail is not sorted or answered until one is off." with a link to Automatic replies.

## 11. Keyboard

### 11.1 Rules

1. Everything can be done with the keyboard (D-44). The core keys of 11.2 always work. Accelerators (11.3) depend on the scheme chosen in `ui-04`: `web` (default), `outlook`, or `off`. The scheme ids are code identifiers; the labels shown to users are defined in `ui-04` and do not use a foreign product name as a brand.
2. Shortcuts are rendered from the command registry (D-37); the overlay `help.shortcuts` lists them from the same source.
3. Accelerators without Ctrl or Alt fire only when focus is not in an editable element, not inside a compose surface (in none of its controls, so that a stray key never answers another message) and no dialog or menu is open.
4. Combinations with Ctrl+Alt are ignored when the browser reports the AltGraph modifier. On German keyboards AltGr produces characters such as @ and is reported as Ctrl+Alt.
5. Keys the browser reserves cannot be taken (new window, new tab, close tab, tab switching by number). The tables use replacements. Which other combinations each browser lets a page handle is unverified.
6. Region cycling uses Ctrl+F6 and Ctrl+Shift+F6 in every scheme; in the `outlook` scheme plain F6 works too where the browser delivers it (`ui-01` 12.2).
7. Inside a compose surface the keys of `ui-03` section 14 apply. A compose surface is part of the reading-pane region.

### 11.2 Core keys (independent of the scheme)

| Key | Effect |
|---|---|
| Ctrl+F6, Ctrl+Shift+F6 | next or previous region in the order of `ui-01` 12.1: header with search, rail, folder pane, tab row and command bar, message list, reading pane, toasts while one is shown; each region returns to its last focused element |
| Tab, Shift+Tab | next or previous tab stop |
| Arrow keys, Home, End, Page Up, Page Down | move inside the focused widget (6.2, 7.4, 8.8, 9.10) |
| Enter, Space | activate; in the list as in 8.8 |
| Right, Left | expand or collapse a tree node, a date group or a conversation |
| Shift+F10, menu key | context menu |
| Alt+Down | open a menu button or the menu of a split button |
| Esc | one layer per key press, the innermost first: tooltip; menu; inline edit; dialog; compose surface (closes it and keeps the draft, `ui-03` 11.6); search, when focus is in the search box; in full view, back to the list; otherwise from the reading pane to the list, or in the list clear a multiple selection |
| Delete, Shift+Delete | `mail.delete`, `mail.deletePermanently`; in the tree `folder.delete`; inside a compose surface the key belongs to the focused field |
| Ctrl+A | select all in the list |
| F2 | rename the focused folder |
| F9 | `view.sync` |
| Ctrl+Z | `mail.undo` outside text fields |
| Ctrl+P | `mail.print` while a message is open |

### 11.3 Accelerator schemes

The `web` column follows the "Outlook on the web" table and the `outlook` column the "new Outlook" table of Microsoft's shortcut article as saved by R11 on 2026-12-26. "cowlook" marks keys that are not in that article.

**Today** one scheme works: N, R, A or Shift+R (reply all), F, E, Q, U, Insert, Delete, Shift+Delete, Up, Down, Left, Right, Space, Esc, `/`, `?`, Ctrl+A in the list, Ctrl+Z, F6 and Shift+F6 (also with Ctrl) and F9. The first Down opens the first message when
none is open. Every region gives the focus back to where it was. The settings switch the single keys off; combinations, arrows, Delete and function keys stay. F2 renames the folder with the focus. Ctrl+P does nothing of its own yet. The keys of the calendar, the to-do list and people are in their specifications.

| Action | Command | `web` (default) | `outlook` |
|---|---|---|---|
| New message | `mail.new` | N | N (the article's Ctrl+N is reserved by browsers) |
| Reply | `mail.reply` | R, Ctrl+R | Ctrl+R |
| Reply all | `mail.replyAll` | Shift+R, Ctrl+Shift+R | Ctrl+Shift+R |
| Forward | `mail.forward` | Shift+F, Ctrl+Shift+F | Ctrl+F |
| Archive | `mail.archive` | E | Backspace |
| Mark as read | `mail.toggleRead` | Q, Ctrl+Q | Ctrl+Q |
| Mark as unread | `mail.toggleRead` | U, Ctrl+U | Ctrl+U |
| Flag or unflag | `mail.toggleFlag` | Insert | Insert |
| Move to folder | `mail.moveTo` | V (cowlook) | Ctrl+Shift+V (cowlook) |
| Open in new window | `mail.openInNewWindow` | Shift+Enter | Shift+Enter |
| Next, previous message | `reading.next`, `reading.previous` | Ctrl+. and Ctrl+, (cowlook) | Ctrl+. and Ctrl+, |
| Search | `search.focus` | Alt+Q, / (cowlook) | Ctrl+E, / (cowlook) |
| Go to the folder pane | `nav.focusFolderPane` | Ctrl+Y (cowlook) | Ctrl+Y |
| Mail, Calendar | `nav.mail`, `nav.calendar` | Ctrl+Alt+1, Ctrl+Alt+2 | Ctrl+Alt+1, Ctrl+Alt+2 (the article's Ctrl+1 and Ctrl+2 are reserved by browsers) |
| Shortcut list | `help.shortcuts` | ? | ? |
| Send | `ui-03` | Ctrl+Enter | Ctrl+Enter |

Next and previous message are matched on the physical period and comma keys, with or without Shift. Ctrl+F for Forward in the `outlook` scheme replaces the browser's find function while focus is in the mail module; the article lists it, and users who choose that scheme get it. Chords, quick-step keys and schemes of other mail products are not built.

### 11.4 Roles

| Part | Pattern |
|---|---|
| Folder pane | `tree` with `treeitem`, `aria-level`, `aria-expanded`, `aria-selected`, `aria-setsize` and `aria-posinset` (the tree is windowed); the accessible name of a row includes its count |
| Message list | proposed: `treegrid` with one row per group header, conversation and message, using `aria-level`, `aria-expanded`, `aria-selected`, `aria-multiselectable`, `aria-rowcount` and `aria-rowindex`. It expresses groups and conversations as expandable rows in a windowed list. R11 names `listbox` or `grid`. The choice is confirmed with NVDA and Narrator in G13; the fallback is `listbox` with group headers as separators. The accessible name of a row is: unread state, sender, subject, date, preview, markers. |
| Reading pane | subject as heading; each message an `article`; toolbar with an accessible name; the body frame has a title |
| Toasts, status line | `status` live region, polite |

WCAG 2.2 AA is the target for these components (D-44).

## 12. Tier table

This table is the binding selection for the mail module (D-43). "R11" is the tier proposed in R11 2.10; "new" marks elements R11 did not list. Compose and settings rows of R11 are decided in `ui-03` and `ui-04`.

| Element | R11 | Release | Tier | Note |
|---|---|---|---|---|
| Header: name, search box, settings, help, account menu | must | R1.0 | must | 4.1 |
| App launcher, vendor services, assistant in rail or header | omit | - | omit | |
| Module rail: Mail, Calendar | must | R1.0 | must | 5 |
| Module rail: People | later | after R1 | later | Q6 |
| Agenda pane beside mail | later | R1.2 | should | D-77; `ui-05` section 13 |
| Notification bell and pane | later | after R1 | later | |
| Tab row and single-row command bar (Home, View, Help) | must | R1.0 | must | 6; no File tab |
| Classic ribbon, customise dialog, key tips | later | after R1 | later | Q9 |
| "Classic style" skin | omit | - | omit | |
| Splitters with stored positions, hamburger | must | R1.0 | must | 3.2 |
| Layout from 640 px (tablet) | - | R1.0 | must | 3.3, D-44 |
| Layout below 640 px (phone) | must | R1.0 | must | 3.3, D-120 |
| Search: box, scopes Current folder and All folders, results | must | R1.0 | must | 4 |
| Search scope All accounts | must | R2 | must | needs several accounts |
| Search scope with subfolders | new | **today** | later | 4.4 |
| Search suggestions (history, people) | after R1 | after R1 | later | 4.2 |
| Search operators and Refine panel, hit highlighting (**today** built, 4.4) | after R1 | after R1 | later | 4.4 |
| Search tab in the bar; result tabs for files, events, people; relevance block | later | after R1 | later | |
| Favorites: add, remove, reorder by menu | must | R1.0 | must | 7.1, 7.5 |
| Favorites: reorder by drag (**today** built); account suffix | must | after R1, R2 | later, must | 7.7; suffix needs several accounts |
| Account roots with stored expansion state | must | R1.0 | must | one account in R1 |
| Several accounts stacked in the folder pane | must | R2 | must | D-03, D-12 |
| Merged "all accounts" inbox | after R1 | **today** | later | 7.1; D-03: not a requirement |
| Standard folder mapping, localised names, icons | must | R1.0 | must | 7.2 |
| Counts, tooltip with both numbers | must | R1.0 | must | 7.3 |
| Folder context menu: subfolder, rename, delete, empty, mark all read, favourite | must | R1.0 | must | 7.5, 7.6 |
| Folder order A to Z | after R1 | R1.0 | must | the default order must exist |
| Folder move, custom order | after R1 | R1.0, **today** built | must, later | 7.2, 7.5, 7.7 |
| Folder colours, folder count mode | later | **today** colours, 7.5 | later | nine colours, "Colour…" in the menu of a folder |
| Inline folder creation and rename | must | R1.0 | must | 7.6 |
| Drag messages to folders, with Move to as alternative | must | R1.0 | must | 7.7, D-44 |
| Drag folders | after R1 | after R1 | later | 7.7 |
| Shared mailboxes under "Shared with me": show and work in them | after R1 | R1.0 | must | D-12; 7.8 |
| Sharing and permission dialogs, adding a shared mailbox by hand | - | after R1 | later | |
| Search folders | later | **today** | later | 4.4 |
| Groups, public folders, online archive, retention policies | omit | - | omit | |
| "Add account" link | omit | - | omit | linking UI comes with R2 in `ui-04` |
| Outbox node and view | new | R1.0 | must | 7.2; content in `ui-03` 12.6 |
| Account status rows | new | R1.0 | must | 7.9 |
| Quota line | new | **today** | later | 7.9; SOGo parity |
| Multi-row message row with unread styling | must | R1.0 | must | 8.3 |
| Single-row template for wide lists | after R1 | after R1 | later | 8.3 |
| Leading element: initials avatar, check box, none | must | R1.0 | must | photos later |
| Preview 0, 1, 2 lines; sender or subject first | must | R1.0 | must | 8.3 |
| Density | after R1 | R1.0 | must | REQ-UI-04 names density |
| Text size | after R1 | **today** for messages: normal, 115, 130 and 150 percent under Settings, Appearance | later | 8.4 |
| Date groups, collapsible | must | R1.0 | must | 8.6 |
| Conversation grouping with expansion; individual mode | must | R1.0 | must | 8.7 |
| Group by branches | later | after R1 | later | |
| Two-tab inbox with automatic sorting | omit | - | omit | needs a classifier |
| Filters All, Unread, Flagged, To me, Has attachments | must | R1.0 | must | 8.2 |
| Filter Has invitations; filter by category (**today** built) | after R1 | after R1 | later | 8.2 |
| Filter Mentions me; assistant priority filter | after R1 | - | omit | mentions are written (`ui-03`, 8.2), but nothing in a message of another program marks one |
| Sort by date, from, subject, size | must | R1.0 | must | 8.2 |
| Sort by importance (**today** built), category; stored sort per folder (**today** built, for 100 folders) | - | after R1 | later | 8.2 |
| Sort by type; groups for sorts other than date (**today** built for sender, size and importance) | - | after R1 | later | By sender the list begins with A, by size and importance with the most |
| Hover actions (fixed set) | must | R1.0 | must | 8.9 |
| Choice of hover actions | later | **today** | later | `ui-04`, 12.9 |
| Multiple selection, select all, select everything in the folder | must | R1.0 | must | 8.8, 8.10 |
| Flag (two states) | must | R1.0 | must | |
| Flag with due dates or "complete" | - | **today** with a task | after R1 | IMAP has no dates, so "Follow up" on a message flags it and creates a task that is due and reminds at the chosen time (`ui-06`); Graph has three states |
| Pin, pinned group | after R1 | R1.0 | must | D-75 |
| Categories: chips, assign, filter (**today** built, 8.15) | after R1 | after R1 | later | D-75; management in `ui-04` |
| Categories as favourites (**today** built, 7.1) | after R1 | after R1 | later | |
| Importance and replied or forwarded markers | new | after R1, R1.0 | later, must | 8.5 |
| Invitation marker in the list | new | R1.0 | must | 8.5 |
| Responding to invitations from list or context menu | - | after R1 | later | |
| Snooze, sweep, ignore conversation, always move (**today** built, 8.15) | later | after R1 | later | |
| Archive | must | R1.0 | must | |
| Junk, Not junk | must | R1.0 | must | moves; 3.6 |
| Block sender (**today** built, 8.15) | after R1 | after R1 | later | lists in `ui-04` |
| Reporting to a vendor | omit | - | omit | |
| Message context menu | must | R1.0 | must | 8.11 |
| Undo toast for delete, move, archive, junk | must | R1.0 | must | 10.3 |
| Bulk operation progress | new | R1.0 | must | 10.3 |
| Windowed list, skeleton, empty state, coverage notice | must | R1.0 | must | 8.12, 8.14 |
| Swipe gestures | **today** on the rows of the list, 8.9 | | | |
| Jump to | later | after R1 | later | |
| Conditional formatting | later | **today** | later | `ui-04`, 12.8 |
| Quick steps | later | **today** | later | 8.15 |
| Reading pane right, bottom, off with full view | must | R1.0 | must | 3.2, 9.1 |
| "Pop-out only" position | - | - | omit | |
| Subject card and conversation stack | must | R1.0 | must | 9.2 |
| Message header with recipient expansion | must | R1.0 | must | 9.3 |
| Message toolbar and More actions | must | R1.0 | must | 9.4 |
| Attachment cards, download, download all | must | R1.0 | must | 9.7 |
| Attachment preview (image, text) | after R1 | R1.0 | must | 9.7 |
| PDF viewer in a new tab | - | **today** | later | 9.7 |
| Remote-content bar with "always show" | must | R1.0 | must | 9.5, D-46 |
| Unverified-sender bar | new | R1.0 | must | 9.5 |
| External tag, reply address | new | R1.0 | must | 9.3, 9.5 |
| Name mismatch, state lines, tracker count | new | after R1 | later | 9.5 |
| Suspicious-links bar | new | R1.0 | must | 9.5 |
| Confirmation when a suspicious link is clicked | new | **today** | later | 9.8 |
| Invitation card with responses | must | R1.2 | must | 9.6, D-77, G4 |
| Original-colours toggle, light reading pane | must | R1.0 | must | 9.8 |
| Print of one message | must | R1.0 | must | 9.9, G12 |
| Message details, source, download | must | R1.0 | must | 9.9 |
| Open in a new window; zoom | after R1 | after R1 | later | 9.9 |
| Tabs of open drafts | after R1 | after R1 | later | `ui-03` 3.2 |
| Draft card in a conversation, send markers on drafts | new | R1.0 | must | 8.5, 9.2 |
| Reactions, translation, reading aid, add-ins, sharing to chat | omit | - | omit | |
| Recall, sensitivity labels, policies | omit | - | omit | |
| Encrypted or signed notice | new | after R1 | **today** built | 9.11 |
| Checking signatures and decrypting, S/MIME and OpenPGP | later | after R1 | **today** built | 9.11 |
| Signing and encrypting while writing | later | after R1 | **today** built | `ui-03` 10.5 |
| Read receipts | later | after R1 | **today** built | D-77; `ui-03` 10.2 |
| Live arrival of new mail in list and counts | new | R1.0 | must | 8.13 |
| Unread count in the window title | new | R1.0 | must | 10.2 |
| New-mail toast | after R1 | R1.0 | must | 10.1 |
| Browser notification, also while no tab is open; installing as an application | after R1 | **today** | later | 10.1 |
| Notification sound, tab icon badge | - | **today** | later | Two notes the browser makes itself, off until somebody switches them on; for reminders too |
| Automatic-reply and forwarding banners | new | after R1 | later | 10.4 |
| Banner "Your rules are not running" | new | R1.1 | must | 10.4, D-72 |
| Core keyboard operation | new | R1.0 | must | 11.2 |
| Accelerator schemes and shortcut list | after R1 | R1.0 | must | 11.3 |

## 13. Deliberate deviations from the reference

| # | Deviation | Reason |
|---|---|---|
| 1 | Own name, logo, illustrations, wording and system font stack | D-43 |
| 2 | No File tab; Print and Download are in More actions and the overflow, Settings in the header. Compose has its toolbar inside its own surface instead of tabs in the command bar | fewer surfaces; `ui-03` section 17 |
| 3 | The Report group is a Junk split button; nothing is reported to a vendor | junk handling is the back end's (3.6) |
| 4 | No two-tab inbox, no assistant filter, no "Mentions me" | no classifier, no mark for mentions |
| 5 | "Has files" is called "Has attachments" | own wording |
| 6 | Sorts other than date give a flat list without groups, conversations and pins; no sort by type | scope |
| 7 | Date groups and row dates follow cowlook's own rules (8.5, 8.6) | reference rules not verified |
| 8 | Density changes spacing only; the leading element is a separate setting in every density | two independent settings; the reference text ties sender images to Roomy |
| 9 | Select all selects the whole query, with confirmation for large actions | well defined for a windowed list |
| 10 | Conversation commands act on the members in the current folder only | predictable; reference unverified |
| 11 | In the folder tree, selection does not follow keyboard focus | avoids loading every folder |
| 12 | Outbox appears only when it has content; a quota line closes the account section | D-18; SOGo parity |
| 13 | Unverified-sender bar, external tag and tracker count | R15 |
| 14 | Remote content always passes the server | D-46, D-112 |
| 15 | Reading-pane positions are right, bottom and hidden | "pop-out only" not built |
| 16 | Shared mailboxes come from the server's shared namespace; no "add shared mailbox", no "add account" | D-12, REQ-AUTH-03 |
| 17 | The flag has two states in R1 | IMAP flag |
| 18 | Attachments: no cloud storage, no opening in desktop applications, limited preview | no such services |
| 19 | Print covers one message, not the whole conversation | frame isolation (D-45) |
| 20 | Coloured mail stays a light card in the dark theme; the light reading pane lightens the body canvas only | D-113 |
| 21 | Default shortcut scheme uses single keys; reserved combinations are replaced; `/`, `V`, Ctrl+Y added | browser limits |
| 22 | Message list exposed as `treegrid` | groups and conversations in a windowed list |
| 23 | Search "All folders" leaves out Junk Email and Deleted Items | less noise; mailcow's index does not cover them in advance |

## 14. Data needs per region

### 14.1 Matrix

Need ids refer to sections 17 (A), 18 (S) and 19 (C).

| Region | Reads | Writes | Refreshed by |
|---|---|---|---|
| Header, search | principal and accounts (A1); search with staged results and per-account status, suggestions (A12) | recent searches (S4) | search progress |
| Command bar | capability flags (A1), folder rights (A2), selection and open message from the stores, undo stack | settings document (A14) for View commands; sync request (A13) | selection, folder and theme changes |
| Folder pane | folders with role, counts, rights, order (A2); account status and quota (A18); unfinished sends (A11); favourites, expansion (A14) | folder operations and order (A2); favourites, expansion (A14) | state tokens for folders, accounts, operations, settings |
| Message list | windowed query with group table and coverage (A3, A4); conversation members (A5) | batch message operations (A10); operation status (A11) | state tokens for messages, drafts and operations; local midnight |
| Reading pane | detail (A6); rendered body with its facts (A7); attachments, raw message, headers (A9); invitation (A16) | flags and moves (A10); trusted senders (A8); invitation response (A16) | state tokens for messages and calendar |
| Notifications | new mail (A13); Inbox unread count (A2); facts for banners (A18); operation status (A11) | undo as inverse operation (A10) | event stream |

### 14.2 View state in the settings document

`ui-04` sections 5.2, 5.3 and 5.6 own the keys, values and defaults of everything the mail module stores: `layout.*`, `mail.list.*`, `mail.conversation.*`, `mail.readingPane.*`, `mail.markAsRead.*`, `mail.folderPane.*`, `viewState.mail.*`, `notifications.mail.*`, `appearance.lightReadingPane` and `accessibility.shortcutScheme`. In addition:

- Not in the document: the position of a folder in the order by hand, which belongs to the folder (7.2); the filter, the selection and the scroll position, which last for the session.
- Until the single-row template ships, `mail.list.rowLayout` has no effect and rows are multi-row.
- New users get Inbox, Sent Items and Deleted Items as favourites.

## 15. Visual comparison checklist

Procedure: place cowlook beside the reference image at 100 % zoom, at window widths 1920, 1366 and 1024 px, in the light and the dark theme. For every item the reviewer answers four questions: same regions, same order, same proportions within 10 %, same interaction. A "no" is either fixed or added to section 13. The images are reference material under `/home/vscode/cowlook/research/ui-refs/mail/` and are not copied into the product or its documentation. Items marked "capture" have no saved image and need the capture session on a live account that R11 section 4 asks for.

| # | Check | Reference image |
|---|---|---|
| V1 | Overall proportions: header, tab row, command bar as a rounded bar with shadow, rail, three panes | `thirdparty/ablebits-new-outlook-ribbon.png`, `thirdparty/ablebits-shared-folder.png` |
| V2 | Home bar: order, primary button, split buttons, disabled look without selection, overflow button | same |
| V3 | View tab commands and the Layout menu | `monarch-viewtab.png`, `thirdparty/ablebits-move-reading-pane-new-outlook.png` |
| V4 | Folder row: chevron, icon, name, count; selected row; account header; More button on hover | `folder-more-options.png`, `outlook-menu-folderitems.png` |
| V5 | Folder tooltip and first line of the context menu | `outlook-hover-folderitems.png`, `outlook-menu-folderitems.png` |
| V6 | Favorites section | `add-favorite.png`, `outlook-faves-pin-435.png` |
| V7 | Inline folder creation | `newoutlook-createfolder.png`, `outlookweb-createfolder.png` |
| V8 | Multi-row message row: unread bar, weights and colours, time, pin | `monarch-pin-emails.png`, `outlook-on-the-web-inbox-filter.png` |
| V9 | Row options: leading element, preview lines, first line | `new-outlook-message-list-format.png` |
| V10 | Hover actions | `outlookcom-hover-email-options.jpg`, `outlookcom-hover-pin-email-option.jpg` |
| V11 | Filter menu | `outlook-on-the-web-inbox-filter.png`, `filter-by.png` |
| V12 | Single-row template with column header and date groups | `thirdparty/ablebits-new-outlook-ribbon.png` |
| V13 | Move to menu | `outlook-on-the-web-inbox-move.png`, `new-outlook-folderpane-move.png` |
| V14 | Category chips and Categorize menu | `monarch-categories.png`, `outlook-colorcats-new-400px.png` |
| V15 | Empty reading pane (own illustration in the same place) | `thirdparty/ablebits-shared-folder.png` |
| V16 | Reading pane at the bottom: subject card, message card, toolbar, reply buttons | `thirdparty/ablebits-move-reading-pane-new-outlook.png` |
| V17 | Attachment card and its menu | `new-outlook-mail-openattachment.png`, `download-attachment-new-outlook.png` |
| V18 | Message toolbar and More actions | `screenshot-of-the-more-actions-button-001.png` |
| V19 | Dark header with the original-colours toggle | `outlookcom-turnonthelights.png` |
| V20 | Undo toast | `outlook-web-archived-pop-up-message.png` |
| V21 | "Shared with me" in the folder pane | `thirdparty/ablebits-shared-folder.png`, `new-outlook-addsharedmailbox.png` |
| V22 | Collapsed conversation cards, info bars, invitation card, search results, whole mail screen in the dark theme | capture |

## 16. Acceptance criteria

Structure and commands

1. Ctrl+F6 moves focus through header, rail, folder pane, command bar, message list and reading pane in this order, Ctrl+Shift+F6 in reverse, and each region returns to its last focused element.
2. With nothing selected, every item command of the Home tab is disabled and `mail.new`, the View commands and, in a folder with unread mail, `folder.markAllRead` are enabled.
3. Narrowing the window from 1920 to 1024 px removes labels and then moves commands into the overflow menu in the rank order of 6.5; New mail never moves; widening restores the bar. Every command is reachable at every width.
4. A component test enumerates the registry and proves that command bar, overflow menu, context menu, hover actions, More actions and shortcut invoke the same handler for the same command id.
5. In R1.0 no surface shows a category, rules or block-sender entry (**overtaken**: all three are built). A pin survives a purge of the cache.

Folder pane

6. Standard folders appear in the order of 7.2 with the English and German names of that table, whatever their server names; a second folder with the trash attribute appears as an ordinary folder.
7. Drafts and Junk Email show totals, other folders unread counts, zero shows nothing, and tooltip and context menu show "N items (M unread)".
8. Clicking a chevron never changes the selected folder; clicking a row never changes expansion; expansion state survives sign-out and sign-in on another browser.
9. Inline creation: Enter creates, Esc cancels, a duplicate sibling name shows the inline message and keeps the box, a server refusal shows the problem title and keeps the typed text.
10. Deleting a user folder moves it below Deleted Items after one confirmation and offers Undo; deleting it there needs a second confirmation and is permanent.
11. Three selected messages can be moved to a folder by drag and, with the same result, by keyboard only through Move to; a folder without insert right accepts neither.
12. In a shared folder with read-only rights, delete, move and flag commands are disabled on every surface and messages can be opened.
13. A mailbox with 2,000 folders renders only the visible rows of the tree.

Message list

14. Opening a folder with 50,000 messages requests pages of 100 rows; the page never holds more summaries than the bounds of `architecture/11-client-architecture.md` 5.2; the document contains only visible rows plus overscan.
15. For a fixture mailbox the group headers match 8.6 in the zones Europe/Berlin and America/New_York, with Monday and with Sunday as first day of the week, and change correctly at local midnight.
16. A thread with two messages in the Inbox and one in Sent Items shows one row with the count 2 in the Inbox and three child rows when expanded; Delete moves exactly the two Inbox messages.
17. Click, Ctrl+click, Shift+click, Space, Ctrl+A and Esc behave as in 8.8; with two or more items the bulk-selection pane shows the exact number.
18. Select all followed by Delete in a folder with 5,000 messages asks for confirmation with the number and shows progress. Stopping half-way leaves every message in exactly one of the two folders.
19. When the server rejects an optimistic delete, the rows are back at their positions within one second after the response and an error toast names the reason.
20. Within ten seconds after delete, move, archive or junk of selected messages, Undo by button or Ctrl+Z restores the same message ids in the original folder.
21. A message delivered to the open folder appears within two seconds after the event; when the list is scrolled, the viewport does not move and the "New messages" pill appears.
22. Unread rows that are read while the Unread filter is active stay visible until the folder is loaded again.

Reading pane

23. Selecting a message shows its header at once from list data. The body appears only inside the sandboxed frame: an automated check finds no message markup outside it, and the mail components contain no raw-markup rendering.
24. For a message with remote images, no browser request goes to another host before or after "Show blocked content"; all image requests go to the application's own origin.
25. "Always show from" is absent in Junk Email; an allowed address's next message opens with content shown.
26. The unverified-sender bar appears for a fixture that fails DMARC, not for one that passes, and not when there is no result. When such a message is opened for the first time, bar and body become visible in the same frame.
27. In the dark theme a message without colours is dark and a coloured one is a light card; the switch works without a network request and is reset when the message is opened again; with the light reading pane on, no toggle is shown.
28. (R1.2) Accept on an invitation shows the answered state only after the server confirmed; a failure restores the buttons and shows the reason; in Junk Email the card has no actions.
29. Download saves one attachment, "Download all" one archive; inline images are not listed as attachments.
30. Print produces one message with its header block in original colours in the target browsers (after G12). Message details shows headers as text; View source opens plain text.

Notifications and keyboard

31. The window title shows the unread count of the Inbox and follows changes within two seconds.
32. Every binding of the default scheme in 11.3 triggers its command when focus is outside editable elements and none triggers inside them; typing @ with AltGr on a German layout triggers nothing.
33. No toast appears for messages that arrive through the first synchronisation.

Quality

34. An automated accessibility scan of the mail screen reports no WCAG 2.2 AA violation in cowlook-owned components in both themes, and every drag gesture of 7.7 has a working alternative.
35. Every label of the mail module exists in English and German.
36. Search shows metadata hits before body hits, stays usable while a body search without an index runs, reports an account whose body search failed, and Exit restores folder, scroll position and selection.
37. A send that is scheduled, waiting, failed or undecided appears in the Outbox and, where its draft has a row, as a marker on it; the node disappears with the last such send.
38. With focus on any control of a compose surface, no single-key accelerator of the default scheme fires; Esc closes the surface, keeps the draft and returns focus to the list.
39. Screenshots of the items in section 15 match the approved baselines at the three widths in both themes.

## 17. Needs from the API

Every need is served by `architecture/05-unified-api.md`; the numbers are used in its section 11.

| Id | Need | Served by |
|---|---|---|
| A1 | First paint: principal, accounts with flags and status, folders, settings, first window | `bootstrap` |
| A2 | Folders with role, namespace, counts, rights, order; create, rename, move, delete, empty, mark all read; use of a folder by rules and identities | `folders` |
| A3, A4 | Windowed query with filters, sorts, conversation mode, pinned first, group table, window around a message, coverage; summary and conversation rows | `messages/query` |
| A5 | Members of a conversation with their folders | `threads/{threadId}` |
| A6 | Message detail | `messages/{messageId}` |
| A7 | Rendered body in one rendition for both colour modes and both remote-content states, with authentication verdict, sender indicators, link warnings, remote-content facts | `messages/{messageId}/body` |
| A8 | Remote content: show once; list, add and remove trusted senders | `actions/allow-remote-once`, `trusted-senders` |
| A9 | Attachments one by one and as an archive, preview, raw message, headers | `parts`, `attachments/archive`, `raw`, `headers` |
| A10 | Batch operations on ids, conversations in a folder, or a query with exceptions | `messages/batch` |
| A11 | Unfinished and failed sends | `outbox` |
| A12 | Search with stages, status per account, cap, suggestions | `search` |
| A13 | What changed, new mail marked, "synchronise now" | `stream`, `states`, `accounts/{accountId}/actions/sync` |
| A14 | Settings document | `settings` |
| A16 | Invitation card, response, removal of a cancelled event | `messages/{messageId}/invitation` |
| A18 | Quota; automatic replies, forwarding targets and state of the rules for banners | account `quota`, `mailFlow` |
| A19 | Problem codes the UI tells apart | problem catalogue, section 3.10 |

## 18. Needs from storage

Provided by `architecture/06-data-model-and-storage.md`: summary fields per message (4.5), conversations, date groups and counts (8.3), settings and trusted senders (4.10), the verdict of the mail server from the first opening on (4.5), folder rights and quota (4.4, 4.1), the outbox (4.8). Search results are kept in memory.

## 19. Configuration needs

Provided by `architecture/12-configuration-and-operations.md`, whose section 10 refers to these numbers.

| Id | Need | Key |
|---|---|---|
| C1, C2 | Product name; address of the user guide | `Ui:ProductName`, `Ui:HelpUrl` |
| C3 | Link to the mailcow UI in the account menu | derived from `BackEnds:{id}:WebUrl` |
| C4 | Trusted authentication results, own domains, External tag | none; constants, own domains come from mailcow |
| C5 | Remote content | `RemoteContent:Enabled` |
| C6 | Largest rendered body | none; constants |
| C7 | Defaults for new users | none in R1 |
| C8 | Quota levels 80 % and 95 % | constants |
| C9 | Folder of each role on generic IMAP servers | `Imap:FolderPaths` |

## 20. Open issues and conflicts

| # | Issue | Depends on | Resolution used here |
|---|---|---|---|
| 1 | Frame height, click handling, shortcuts and printing with a script-less frame are unverified in the target browsers. | G12 | Fallbacks in 9.8 and 9.9. |
| 2 | Reference details not verified on a live account: collapsed cards, date groups, row date format, dark pixels, defaults of density and search scope. | capture session (section 15) | cowlook's own rules, each marked. |
| 3 | Which key combinations browsers leave to a page. | G12 | Replacements in 11.1 and 11.3. |
| 4 | Moves from a shared folder into the user's own folders cross namespaces; unverified on mailcow. | G5 | 7.8. |
| 5 | Keeping the viewport in place during live updates is unverified in a browser. | G13 | 8.13. |
| 6 | `treegrid` or `listbox` for the message list. | screen-reader test in G13 | 11.4. |
| 7 | How slow a body search without a full-text index is on a large mailbox. | G8 | Progress line with Stop; default scope Current folder (4.3, 4.5). |

Proposed here and not in the decision log: default search scope (4.3), conversation commands act on the members in the current folder (8.7), "Select all" covers the whole query with a confirmation above 50 items (8.8), deletes in a shared mailbox go to the user's own Deleted Items (7.8), single-key shortcuts as default scheme (11.3).

Owner questions that touch this document are Q9, Q10 and Q13 in `../plan/06-open-questions.md`.
