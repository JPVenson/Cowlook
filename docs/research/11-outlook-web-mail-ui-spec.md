# 11 - Outlook web Mail UI anatomy: shell, Mail module, compose and Settings (look-and-feel target)

> cowlook research report | 2026-12-26 | status: draft, not yet cross-verified

Evidence keys in square brackets (for example [K], [RN], [M7]) resolve in section 6. Evidence grades used throughout:
**P** = Microsoft text read today, **S** = seen or measured in an official Microsoft screenshot, **T** = third-party walkthrough or screenshot, **MEM** = memory only (UNVERIFIED), **D** = design proposal for cowlook (not an Outlook fact).
Pixel sizes are measured on screenshots with a small PNG reader; treat them as +/-10 %.
Reading guide: sections 1, 3, 4 and 5 are the decision summary (about 1,600 words); section 2 is the rebuild-level specification the brief asks for and is long on purpose.

## 1. Executive summary

- **Target vintage.** "Outlook on the web", outlook.com and "new Outlook for Windows" are one web client; settings made in one show up in the other [GS]. The UI changed three times in 24 months (2024/25 settings tree, late-2026 settings tree, optional "classic Outlook style" from Oct 2026 [RN][AD]). cowlook must freeze one reference: recommended is the **late-2026 default (non-classic) style with the simplified ribbon**.
- **Shell.** Header with search (48 px), tab row (File, Home, View, Help), one-row ribbon (40 px toolbar), left app rail (48 px), folder pane (about 200 px), message list (about 350 px), reading pane (rest). F6 cycles ribbon tabs, rail, navigation pane, message list [SR1].
- **Fluent 2 is the real design basis.** Release notes speak of "Fluent V9" updates [RN], and colours measured in screenshots equal token values: #0F6CBD (brand 80), #CFE4FA (brand 150, selected rows), #F5F5F5 pane backgrounds, #242424 / #424242 / #616161 text, #D1D1D1 / #E0E0E0 strokes. Tokens and icons are MIT licensed [F1][IC].
- **From selector = identities.** Outlook hides From by default, shows it via Options > Show From or "Always show From", lists accounts and aliases, and offers "Other email address..." for a typed address that is then remembered; replies preselect the mailbox that received the mail [O1][O7][PS]. This is exactly the hook for cowlook's wildcard "send as any" identities.
- **Outlook switches features off for third-party and IMAP accounts** (rules, blocked senders, automatic replies, schedule send, read receipts) [M12][M33][M22][M18][M19]. cowlook has to build them server-side (Sieve, scheduler, MDN), which is where it can be better than Outlook for a mailcow user.
- **Message list** has four layout switches (rows, leading element, preview lines, sender or subject first), three densities and three text sizes [L1][L2][M32]. Measured: single-line row 32 px, three-line item about 72 px, folder row 28 px.
- **Settings** is a three-column modal (categories with search | pages | page with Save and Discard). The quick-settings flyout is legacy; quick toggles moved to the View tab [GS][SR1].
- **Ribbon.** Only the simplified ribbon is needed for v1: grouped one-row toolbar, split buttons, "..." overflow with group headers, commands disabled without a selection; compose adds Message, Insert, Format text, Options tabs.
- **Keyboard.** Two Microsoft schemes are documented: "Outlook" (Ctrl+N, Ctrl+R, Ctrl+Shift+R, Ctrl+F, Ctrl+Enter, Ctrl+Q/U) and "Outlook.com / web" (N, R, Shift+R, Shift+F, E, Q, U, Alt+Q). Users pick one in Settings > General > Accessibility [K].
- **Accessibility target**: landmark regions plus F6 cycle, APG tree for folders, listbox (or grid) for messages, toolbar for the ribbon, modal dialog for settings [APG].
- **Branding.** Layout, behaviour and Fluent 2 are open; the Outlook name, logos, product icons, Segoe UI font files, Microsoft illustrations, theme images and sounds are not. Microsoft lists "trade dress" and "fonts" among its brand assets [TM], so a pixel-identical clone is a legal risk the product owner must accept or soften.
- **Scope.** Of 107 UI elements assessed (section 2.10): 53 must, 24 should, 18 later, 12 omit.

## 2. Findings

### 2.1 Global shell

**Regions** (S/T measurements from full-window screenshots at 100 % scale [AB1][AB2]):

| Region | Place | Measured | cowlook proposal (D) |
|---|---|---|---|
| Header ("title banner") | top, full width | 48 px | 48 px |
| Tab row | under header, right of rail | 32-36 px | 32 px |
| Ribbon, simplified | under tabs; white rounded bar with shadow | 40 px bar in a 48 px row | 40 / 48 px |
| Ribbon, classic | same place, groups with captions | 92 px | later |
| App rail | left edge | 48 px icons only; about 68 px with labels | 48 px |
| Folder pane | right of rail | 200-205 px, resizable | default 220, min 160, max 480 |
| Message list | middle | about 348 px (reading pane right) | default 360, min 280 |
| Reading pane | right or bottom | rest | min 360 |
| List header / column header | top of message list | 40 px / 30 px | 40 / 32 px |
| Item tab strip | bottom of reading pane (open item, drafts); active tab brand 160 | 32 px | 32 px |
| Sync status line | bottom of message list while syncing [M25] | one text line | same |

**Header, left to right.** Web: app launcher, product name, search box, then "Chat, OneNote feed, and My Day", notifications, settings, account [SR1, web tab] (P). New Outlook 2026: name, search, My Day, notifications, settings; secondary actions sit in an overflow menu that also holds Sync (Oct 2026), Tips moved to the Help tab (Jan 2025), an account manager was added (Jun 2026) [RN] (P). For cowlook: logo/name, search, notifications (later), settings gear, help, account menu (identity summary, sign out).

**Search box.**
- Focus: Ctrl+E (new Outlook) [SR2] or Alt+Q (web scheme) [K]; Esc cancels a search [K]; an "Exit search" button returns to the folder [SR2].
- On focus it lists suggested searches from history (clock icon) and recent people [O3]; suggestions can be filtered by tabs "All, Mail, Files, Events, or People" [SR2].
- Scope drop-down inside the box (All folders, Current folder; wording varies by build) [OK] (T). Scope can be a folder or subfolder (Feb 2026) and spans several mailboxes (Dec 2026) [RN].
- A filter button at the right end opens advanced search [O3]; fields reported: From, To, Subject, Keywords, Date, Read status, Attachments [OK] (T). Since Dec 2025 a contextual Search ribbon tab offers scope and refiners [RN].
- Syntax: `from:`, `to:`, `cc:`, `subject:`, `hasattachment:yes`, `received:`, `read:no`, `category:`, `messagesize:`, upper-case AND / OR / NOT, quotes for phrases; prefix matching; "only the first 1,000 search results are returned" [O3].
- Results replace the message list; a "Top results" block comes first [FC].

**App rail.** Mail, Calendar, (Copilot), People, (Groups), To Do, other apps, More apps [SR1] (P). Selected module: brand bar at the left edge and filled icon (S). Arrow keys move within the rail [SR1]. Shortcuts Ctrl+1 / Ctrl+2 / Ctrl+4 (Outlook scheme) or Ctrl+Alt+1 / 2 / 4 (web) [K]. cowlook: Mail, Calendar, People (later), Settings shortcut at the bottom.

**Splitters and collapse.** The hamburger in the tab row shows or hides the navigation pane [SR1][M28]. Both pane borders can be dragged; "Resize" (View > Folder pane, View > Layout > Reading pane) draws a thick border as a drag aid [AB2] (T). Outlook persists the width (`NavigationBarWidth`) and pane state (`MailFolderPaneExpanded`) per mailbox [PS].

**Responsive rules.** Verified: the list can "Switch based on screen size" to one row per message "when the window is wide enough" [L2]; reading pane modes are Right, Bottom, Fill screen, Popout only [L2]; swipe actions exist in the message list [FC]. Outlook's exact breakpoints are **not found**. Proposal using Fluent size classes [F2] (D):

| Width | Layout |
|---|---|
| >= 1366 | rail + folder pane + list + reading pane right |
| 1024-1365 | same; folder pane starts collapsed below 1200 |
| 640-1023 | folder pane as overlay drawer; list and reading pane share the width or reading pane fills the screen |
| < 640 | single column stack (folders, list, message), rail becomes a bottom bar, ribbon collapses to "..." plus primary action, 44 px touch targets [F2] |

### 2.2 Ribbon

**Tabs.** Hamburger, File, Home, View, Help (S, 2026 screenshot in [M2]). While a draft has focus the row adds Message, Insert, Format text, Draw, Options (T [AB2]; "File tab in the ribbon while composing" Nov 2025 [RN]). File is a menu: Settings ("File > Settings" [M8]), save, print and other message actions [RN].

**Simplified versus classic.** "You can make the ribbon larger (the classic experience) or smaller (the simplified experience) using the dropdown arrow on the right side of the bar. If you want to personalize the commands you see in the simplified ribbon, select Customize." [GS] Simplified is the default: one row, labels shown "as space permits", the rest in a "..." menu whose entries are grouped under their group names [AB1] (T). The customise dialog has groups (Move & delete, Report, Respond, Tracking, Tags, Undo, Print, Find), a button checklist, and label modes Always / Never / As space permits [AB1].

**Home tab inventory** (classic group names; S from [GS][O2] screenshots, T from [AB1]):

| Group | Commands (control) | Enabled when |
|---|---|---|
| New | New mail (primary split button; menu "New > Mail" [M1], other item types) | always |
| Delete | Delete (split), Archive, Ignore, Block (menu) | selection |
| Report | Report (menu; entries MEM: phishing, junk) | selection |
| Respond | Reply, Reply all, Forward (split), Meeting | one message |
| Move | Sweep, Move to (menu: folder search box, up to five suggested folders [RN], inline "Create new folder", "Move to a different folder..."), Rules (menu: Create rule, Manage rules) | selection |
| Quick steps | gallery plus menu (Create new quick step, Manage quick steps) [M30] | selection |
| Tags | Read / Unread, Categorize (menu), Flag / Unflag (menu), Pin / Unpin, Snooze (menu), Policy (menu) | selection |
| Tracking, Print, Undo, Find | Mark all as read, Print, Undo, Discover groups | varies |

Simplified default order (T [AB1]): New mail | Delete, Archive, Report, Sweep, Move to | Reply, Reply all, Forward | Read/Unread, Categorize, Flag, Pin | Quick steps | "...".

**View tab inventory** (S from [M2][M3][M6][GS] screenshots, T from [AB2]):

| Command | Content |
|---|---|
| View settings | opens the Settings dialog |
| Messages (menu) | Conversations (list grouping, reading pane order), Message preview |
| Collapse conversation | 2026 |
| Zoom | flyout "125 %  -  +  Reset"; range 50-200 % [M32] |
| Sync | F9; status text under the list [M25] |
| Layout (menu) | Ribbon > Classic or Simplified; Reading pane > Show on the right, Show on the bottom, Hide, Resize; My day |
| Folder pane (menu) | All accounts > Show, Hide; Folder list; Favorites > Show, Hide, Pin, Unpin; Sort folders > Order folders A to Z, Custom folder order; Resize |
| Density (menu) | Roomy, Cozy, Compact [L1] |
| Immersive reader | omit |
| Light Reading Pane | toggle, dark mode only [M8] |

**Help tab.** Help, Tips, Support, Feedback [GS][RN]. cowlook: Help, Keyboard shortcuts ("?" [K]), About.

**Compose tabs.**
- Message: Undo, Paste, Format painter, font and size boxes (S), basic formatting, Attach file and Signature ("In the Insert group on the Message tab" [M14][M20]), message options launcher [M19], light/dark background toggle [M8].
- Insert: Attach file, Pictures [M20], Signature [M14], Templates, Quick Parts [RN]; Link, Table, Emoji (MEM).
- Format text: the full formatting set (2.6).
- Draw: omit.
- Options: Show From [O1], Show Bcc ("Options > Show fields" [M17]), Request a Delivery Receipt, Request a Read Receipt [M19], Save draft [M24], "Send Replies To" [RN]; importance and plain text switch (MEM).

**Behaviour.** Split buttons open with Alt+Down [K]. With nothing selected, message commands are greyed (T [AB1]); Zoom is greyed until a message is shown [M32]; Send is disabled without recipients (Oct 2026 [RN]). Keyboard: F6 to "Ribbon tabs", Left/Right across tabs, Tab into the commands, Left/Right inside, Up/Down between tab row and commands (Feb 2025 [RN]); Alt shows key tips (can be switched off, Jun 2025 [RN]), for example Alt, H then S, P = Sweep; R, L = Rules; U = Flag; Y = Pin; S, Z = Snooze [SR3].

### 2.3 Folder pane

**Order of sections.** Favorites "at the top of the folder pane" [M3]; an optional All Accounts node (unified view; S, its place relative to Favorites not verified); one section per account (header = e-mail address; the primary account is expanded, others collapsed [AB4]); an "Add account" link at the bottom [GS].

**Standard folders** (S, 2026 screenshots in [M7][M26]): Inbox, Drafts, Sent Items, Snoozed, Deleted Items, Junk Email, Archive, Notes, then (T) Conversation History, Outbox, RSS Feeds, user folders, and always last "Search, Shared with me, and In-place archive folders" [M6]. Other builds show Inbox, Junk Email, Drafts, Sent Items, Deleted Items, Archive, Outbox [AB1] (T), so the order is not stable; cowlook must pick one (proposal: the first).

**Counts.** "most folders ... display the number of unread messages after the name"; "Drafts, Notes, and Junk folders each display the total number of messages" [M7]. Hover tooltip "Inbox - 120 items (5 unread)"; the context menu starts with the same line [M7]. A "Change folder count" submenu exists since 2026 (S [M26]). Unread counts are brand-blue semibold, totals grey regular (S [GS]).

**Tree behaviour.** Chevron before the icon; Left/Right collapse and expand; typing a letter jumps to a folder; Ctrl+Y opens "Go to folder" [K][RN]. Selected row: brand 150 fill, rounded, semibold, filled icon (S). Row height 28 px (S).

**Context menus** (S unless noted):

| Target | Items |
|---|---|
| Folder | "N items (M unread)"; Create new subfolder; Rename; Change color > (Automatic + 15 swatches) [M26]; Change folder count >; Move; Delete folder; Empty folder; Mark all as read; Add to / Remove from Favorites; Move up / Move down [M6]; Open in new window (T). Rename, Move, Delete are disabled on system folders. |
| Account header | Add account; Manage account; Create new folder; Add shared folder or mailbox; Assign policy >; Sharing and permissions [M4] |
| Favorites header | Add favorite; Pin favorites; Hide favorites [M3] |
| All Accounts | "3 accounts"; Hide all accounts; Add account; Manage account; Add file; Show Favorites [M2] |

**Drag and drop.** Messages onto folders, hovering a collapsed parent opens it [M5]; folders to reorder or re-parent when "Custom folder order" is on [M6]; folders into Favorites and reordering there [M3]; items onto a favourite category to categorise (Oct 2026 [RN]).

**Inline creation.** "Create new folder" inserts a text box in the tree: "Enter a name for the new folder, then press Enter" [M4]. The Move to menu has the same inline box with Save (S [O2]).

**Favorites.** Shortcuts to mail folders, custom folders, shared folders, people, categories, search folders [M3]; defaults Inbox, Sent Items, Deleted Items [O6]. With several accounts entries read "Inbox (address)" [AB4] (T). The section can be hidden or pinned (stays while the tree scrolls; resizable since Sep 2026 [RN]).

**More accounts and shared mailboxes.** Each account is its own collapsible root [AB1][AB4]. A shared mailbox is "a subfolder under Shared with me" that expands "to show the standard email folders" [O7], or it is added as a full account [O7]. The unified "All Accounts" node (Dec 2026 [RN]) lists Inbox, Drafts, Outbox, Archive, Sent Items, Snoozed, Deleted Items, Junk Email, sorts by date only, and Microsoft warns "check the From account" before sending from it [M2].

**Icons** (names verified in the Fluent System Icons index [IC]): Inbox = Mail Inbox, Drafts = Drafts, Sent = Send, Snoozed = Clock, Deleted = Delete, Junk = Folder Prohibited, Archive = Archive, Notes = Note, user folder = Folder, Search folders = Folder Search, category = Tag (tinted), Add account = Person Add.

### 2.4 Message list

**Header.** Folder name plus a star that toggles the favourite (S [M11]); the Focused | Other pivot only when Focused Inbox is on ("Focused and Other tabs display at the top of your mailbox" [M9]), Other carries a count badge (S [M34]); right-aligned icon buttons Select, Filter, Sort (label "By Date" when wide) (S, T); "Jump to" since Aug 2025 [RN].

**Filter and sort.** Filter menu: All, High Priority, Unread, Flagged, To me, Has files, Mentions me, Has calendar invites (S [O2]). Sort by date, category, sender, size, importance, subject, type; order "Newest on top" or oldest [M11][RN].

**Item anatomy, multi-row layout** (S from [GS][O2][M29] screenshots):

| Line | Left | Right |
|---|---|---|
| 1 | leading element: 32 px avatar, or checkbox, or nothing [L2]; sender name (for drafts a red "[Draft]" (T)) | state icons: replied or forwarded arrow, paper clip, importance, flag, pin, mention; on hover the quick actions |
| 2 | subject | date or time |
| 3 (0-2 lines) | preview text [L2] | |
| extra | category chips; in Roomy an attachment chip with file icon and name [L1] | |

- Unread: 3 px brand bar on the left edge, sender bold, subject and time in brand colour and semibold (S).
- Selected: brand 150 fill; focus and selection are visually distinct states (Jan 2026 [RN]).
- Conversation rows have an expander chevron at the far left (S).
- Hover quick actions: up to four out of Delete, Archive, Flag, Pin, Move to a folder, Mark as read or unread [SL][R365] (T); default set seen: read/unread, flag, pin, delete (S [O4]). The avatar turns into a checkbox on hover (S [O2]).
- Options: "Sender name first" or "Subject first" [L2]; text size Small, Medium, Large [M32]; density Roomy (images, attachment previews, preview text), Cozy, Compact [L1].

**Single-row layout (wide list).** Column headers From | Subject | Received (sortable); 32 px rows; subject and preview share a cell; quick actions sit in the sender column (Nov 2025); a fourth column appears when sorting by another field (Aug 2026) [RN] (T [AB1]).

**Group headers.** Default style, as seen: Today, Last week, Last month, then month names such as May, April (T [AB1][AB2]); further buckets (Yesterday, This week) are MEM. Classic style: Yesterday, weekday names, Last Week, Two Weeks Ago, Last Month [AD]. Headers collapse [FC] and show a hover button for group actions (Feb 2026 [RN]). Pinned messages form a first group whose expanded state is remembered (Nov 2026 [RN]); pinning needs date sort [O4].

**Conversations.** Three modes: "Group messages by conversation", "Group messages by branches within conversations", "Do not group messages" [M10]. The chevron expands child rows (sender, preview, date); newest is on top in the list and that cannot be changed [AB5] (T).

**Multi-select.** Ctrl+click and Shift+click [M5]; Shift+Up/Down [K]; the Select button turns on check boxes with a select-all box in the header; the reading pane then shows the selection count and a "Select everything in this folder" link [WS] (T, wording unverified). Ribbon and context menu act on the selection.

**States.** Empty: "Nothing in folder" with an illustration and "Looks empty over here." (T [AB1]). Sync: "A status message appears at the bottom of the message list" [M25]. Toasts: dark bar "Archived | Undo | x" [M13]; "Sending... | Undo" at the bottom of the list [M34].

**Context menu** (T [AB3], S [GS]): Reply, Reply all, Forward | Delete, Archive, Move >, Copy to folder >, Categorize >, Mark as read or unread, Flag, Pin, Snooze > (Later today, Tomorrow, This weekend, Next week, Choose a date), Ignore | Report >, Block >, Rules > (Create rule, Manage rules), Find related >, View >, Save as, Advanced actions >. Invitations add RSVP entries (Sep 2026 [RN]).

**Touch.** "Swipe in the message list" is listed as available [FC]; the configurable actions are not documented (not found).

### 2.5 Reading pane

**Position and flow.** Setting values in 2026: "Right, Bottom, Fill screen, or Popout only" [L2] (2025 builds: On the right, At the bottom, Hide [AB2]). After move or delete: "Open the next item, Open the previous item, or Return to the message list" [L2] (default next [PS]). On start: open the first message or "Let me select which message to read first" [AB2] (T). Empty state text: "Select an item to read" (S [M16]).

**Structure** (T [AB2], S [M21]):
1. Subject card: subject in semibold on its own white card.
2. One card per message. For a conversation the pane shows either all messages of the selected conversation or only the selected message [L2][SR2], ordered newest on top (default `ChronologicalNewestOnTop` [PS]) or newest on bottom [AB5]; deleted items can be hidden [L2]. Collapsed cards show sender, a snippet and the date; a click expands them (MEM for the exact collapsed layout).
3. At the end of the open message: outlined buttons Reply, (Reply all), Forward.
4. Bottom tab strip: the item being read and every open draft as tabs ("(No subject)" with a pencil icon and a close button) (T [AB2], S [M16]).

**Message header.** 40 px avatar (photo or initials on a persona colour); sender name and address; "To:" line (long lists cut with "+N" and opened by a chevron is the classic Outlook pattern [M17]; new Outlook detail MEM); right aligned timestamp such as "Wed 7/16/2025 4:31 PM"; a "Message actions toolbar" [SR2] with React (omit), Reply, Reply all, Forward, a divider, Apps (omit) and More actions "..." (T [AB2], S [M21]).

**More actions menu** (P where cited; the rest T or MEM, to be confirmed in the capture spike): Reply, Reply all, Forward, Other reply actions > (for example Reply all by meeting) [WS]; Delete; Mark as unread; Flag; Report >; Block >; Print > Print [M24]; View > (Open in new window, View message details = internet headers [O5], Translate, Show in immersive reader [WS]); Save as or Download (.eml) [M24]; Advanced actions > (Recall message [SR2], Create rule, Assign policy).

**Attachments.** Shown "directly under the message header or subject" [M21] as cards: file type icon, name (ellipsis), size ("108 KB"), a chevron menu with Preview, Open in app, Save to OneDrive, Copy, Download; "Download all" for several files; a card can be dragged to the desktop [M21]. The list marks such messages with a paper clip [M21].

**Info bars** (Fluent MessageBar pattern, D):

| Bar | Evidence | Note |
|---|---|---|
| External content blocked, with "Show blocked content" and "Trust sender" | T (Microsoft Q&A, [WS]); setting under General > Privacy and data [O11]; junk mail external content setting Dec 2026 [RN] | wording varies by build; topic 15 owns the policy |
| Meeting invitation card with RSVP, proposed-time preview and conflict highlights | P [RN] (Oct-Dec 2026) | details in topic 12 |
| Forwarding is active; automatic replies are on | P [RN] (Nov 2026), [M22] | account level banners |
| "You replied / forwarded on <date>", flagged, low or high importance | MEM, UNVERIFIED | keep as should |

**Light / dark per message.** "When dark mode is turned on, the reading pane has a dark background"; a sun button ("Turn on the lights") at the top of the reading pane, or under More, shows the original formatting on white; the moon button switches back [M8]. View > Light Reading Pane keeps reading pane and compose light while the chrome stays dark [M8] (Feb 2025 [RN]).

**Other.** Print from Home > Print or More actions > Print [O10][M24]; find in message with Ctrl+F (Aug 2025 [RN]); zoom 50-200 % [M32]; open in a new window with Shift+Enter [K] or double-click [M24]; mark-as-read behaviour Delayed (0-30 s, default 5), OnSelectionChange (default) or Never [PS].

### 2.6 Compose

**Inline or pop-out.** Setting "Write inline" or "Pop-out to a new window" [PI2] (`EmailComposeMode` Inline or SeparateForm [PS]). Inline drafts occupy the reading pane; a pop-out button sits top right [M20]; each draft gets a tab in the bottom strip (T).

**Form layout** (S [M16][M18], T [AB2]; Dec 2026: "places Send and Discard at the top and keeps the subject and recipients fully visible" [RN]):

| Row | Content |
|---|---|
| 1 | Send split button (primary; menu Send, Schedule send); From drop-down when shown; right: zoom, Discard (bin), pop-out |
| 2 | "To" button + recipient well; right: "Cc" and "Bcc" toggles |
| 3 | Cc / Bcc rows when toggled |
| 4 | "Add a subject" field; right: "Draft saved at 8:25 AM" |
| 5 | attachment cards ("Attachments always appear above the body" [M20]) |
| 6 | body, placeholder "Type / to insert files and more" |

**From selector (critical for identities)** (all P):
- Visibility: with several accounts "From:<accountname> appears at the top of the new message" [M1]; otherwise "select Options > Show From" [O1]; "Always show From" setting, default off [PS][PI2].
- Content: "Select the down-arrow next to From and choose which email address you want to use"; the list holds connected accounts and aliases [O1].
- Free entry: "If you don't see all your accounts or aliases, select Other email address... and start typing the email address or name you want to send from." [O1] "From now on ... the address will be available in your From drop down list." [O7]
- Honesty note in the product itself: "You may not have permission to send from all the addresses you see in the list." [O1]
- Replies: "In the From field ... you should see the name of your shared mailbox. If you don't, choose the From dropdown" [O7], so the receiving address is preselected.
- Default: `SendAddressDefault` "specifies the default From email address"; users "can override the default From address when they create an email message" [PS].
- Sent copy: "Any sent emails will appear in your Sent Items folder regardless of the address sent from." [O1]
- Signatures are stored per account and can default separately for new mail and for replies/forwards [M14].

**Recipients.** Typing shows a suggestion list of "up to five matching names or addresses" [M16]: avatar, name, address, and a "Search Directory" footer (S). The To / Cc / Bcc buttons open an "Add recipients" dialog with a contact list, "+" per row and Save [M1][M16]. Accepted recipients become persona chips with a remove "x" (S, same people picker in the rule editor [M12]). Bcc is a link at the right of the To row; "Always show Bcc" exists as a setting [M17][PS].

**Formatting inventory.** Microsoft's MIT-licensed web editor roosterjs exposes exactly this command set [R]: bold, italic, underline, strikethrough, subscript, superscript; font name and size (and step up/down); text and highlight colour; bullets and numbering with list styles and start number; indent and outdent; alignment; text direction; heading level; block quote; code; line spacing and paragraph margin; change case; clear format; insert, edit and remove link; image insert, resize, alt text, wrap, border; table insert, rows, columns, cell shade, borders; horizontal line. Format painter and Paste appear in the Message tab (S [GS]). Default format Html or PlainText, default font Calibri size 12 pt [PS]. Paste options: keep source, merge, text only [PI2]; pasted Markdown keeps its formatting (Sep 2026 [RN]). That roosterjs is the editor inside Outlook on the web is MEM (UNVERIFIED).

**Attachments.** Attach file > Browse this computer (cloud sources: omit) [M20]; dropping files shows a "Drop files here" overlay; dragging messages from the list attaches them ("Drop messages here") [M20]; inline pictures via Insert > Pictures with corner resize handles [M20]; forgotten attachment warning (`CheckForForgottenAttachments`, default on [PS], English text only [M20]); "If you reply to a message that has an attachment, the attachment won't be included" [M20]. Pasting an image from the clipboard is common practice but not found in the sources (UNVERIFIED).

**Send options.**
- Schedule send: Send menu > "Schedule send" opens a dialog with two suggestions ("Tomorrow morning Thu 8:00 AM", "Sunday morning Sun 8:00 AM"), "Custom time", Send / Cancel; the message waits in Drafts and is cancelled with "Cancel send" [M18]. "This feature is not available for IMAP or POP accounts" [M18].
- Undo send: Mail > Compose > Undo send, 0-10 s, raised to 30 s in Jan 2026 [M34][RN]; a "Sending... Undo" toast appears at the bottom of the message list [M34].
- Receipts: Options tab > Tracking > delivery and read receipt check boxes [M19]; reply policy `DoNotAutomaticallySend`, `AlwaysSend`, `NeverSend` [PS] under Mail > Message handling [M19]. Not offered for IMAP accounts [M19].
- Importance High / Normal / Low [WS] (older Outlook on the web text; current placement UNVERIFIED).
- Reply-to override: "Send Replies To header" (Aug 2025 [RN]).

**Drafts.** "A draft is saved every 30 seconds" to Drafts; manual Options > Save draft [M24]; the form shows "Draft saved at <time>" (S); the list shows a red "[Draft]" marker (T). Discard is the bin button; Esc closes a new message [K]. A confirmation dialog on discard is MEM (UNVERIFIED).

**Reply, reply all, forward.** Opened inline above the original in the reading pane [WS]; default action is configurable (`IsReplyAllTheDefaultResponse`, default true [PS]; "Reply or Reply all" section [PI2]). Quoting layout (divider, header block From / Sent / To / Subject, original collapsed behind "...") is MEM (UNVERIFIED) and needs the screenshot spike in section 4.

### 2.7 Settings

**Entry points.** Gear in the header, View > View settings, File > Settings [M8][L2]. The classic quick-settings pane ("Search Outlook settings ... View all Outlook settings" [SR1, web tab]) is no longer the route in new Outlook, where the gear opens the window on the "Accounts tab" [SR1]; "You can also make quick updates to certain settings by clicking on the View tab" [GS].

**Dialog anatomy** (S [L2][M2][O8], T [AB2][PI1]): modal window, title "Settings"; column 1 (about 220 px, grey #F5F5F5): "Search settings" box and categories with icons, the active one bold with a brand bar; column 2 (about 200 px): pages of the category, same active style; column 3 (white): page title, sections with headings, controls; Save and Discard appear when the page is dirty; per-account pages start with an account selector ("These settings apply to"). Esc closes [SR2].

**Tree** (2026 names; 2025 names in brackets):

| Category | Pages | Evidence |
|---|---|---|
| Accounts | Email accounts (Manage, Add account, Set as primary, Remove), Automatic replies, Signatures, Categories, Mobile devices, Storage | T [AB4], P [M22][M14][M15] |
| Files (Data files) | PST import, export | P [RN]; omit |
| General | Language and time, Appearance, Notifications, Accessibility, Privacy and data, Search, Offline, Links, Start up, About Outlook | S [O8], T [PI1] |
| Mail | Message List, Reading Pane, Folder pane (together formerly "Layout"), Compose (formerly "Compose and reply"), Templates, Quick Parts, Smart suggestions, Attachments, Rules, Conditional formatting, Sweep, Junk email, Quick steps, Customize actions, Message handling, Forwarding, Retention policies, S/MIME, Groups, Search folders | S [M2][L2], T [AB2][AB3], P [M27] |
| Calendar, People | see topics 12 and 08 | |
| Premium, Copilot | omit | S |

**Verified page content:**

| Page | Options |
|---|---|
| Mail > Message List | Focused Inbox: account selector, "Sort messages into Focused and Other" [L2]. Text size and spacing: Small, Medium, Large [M32]. Layout: rows "Multiple rows" or "Switch based on screen size"; "Sender images", "Checkboxes", "Name only"; preview "Off", "1 Line", "2 Lines"; "Sender name first" or "Subject first" [L2] |
| Mail > Reading Pane | position; after move or delete; on start; Message organization (list grouping, reading pane content, deleted items) [L2][M10]; order newest on top or bottom [AB5] |
| Mail > Folder pane | "Sort folders A to Z" or "Use custom order"; "See emails from all your accounts in one place" [M2] |
| Mail > Compose | Message format per account (Always show Bcc, Always show From, HTML or plain text, font, size, style, colour); Cut, copy and paste; Pop-out settings; Reply or Reply all; Link preview; Undo send slider [PI2][M31][M34] |
| Mail > Rules | "Add new rule"; per rule: toggle, name, generated sentence, Run now, up, down, edit, delete [M12]; search box and bulk enable, disable, delete (Oct, Dec 2026 [RN]). Editor: 1 name, 2 "Add a condition" (+ another), 3 "Add an action" (+ another; groups Organize, Mark message, Route [AB3]), "Add an exception", "Stop processing more rules" (default on), "Run this rule now" [M12][AB3] |
| Mail > Sweep | page exists (T [AB2]); its content (list of saved sweep rules) is MEM; Sweep rules "run once per day" [O2] |
| Mail > Junk email | Blocked senders and domains, Safe senders and domains, external content option [M33][RN] |
| Mail > Customize actions | message surface buttons, compose toolbar, list quick actions (max four) [SL][R365] (T) |
| Mail > Message handling | Message options ("Empty my deleted items folder" [O6]), Read receipts [M19], Mark as read [WS] |
| Mail > Forwarding | Enable forwarding, address, "Keep a copy of forwarded messages" [M23] |
| Mail > Conditional formatting, Quick steps, Search folders | list + editor pages with the same row pattern as Rules [M29][M30][M27] |
| Accounts > Automatic replies | toggle, time period, message editor, "Send replies only to contacts" [M22] |
| Accounts > Signatures | account selector, named signatures, rich editor, defaults for new messages and for replies/forwards [M14] |
| Accounts > Categories | list with edit; create dialog with name, favourite star and 25 colour swatches [M15] (S) |
| General > Appearance | Dark mode: Light, Dark, Use system settings; Modern themes (Image, Color); Themes > Classic; "Enable classic Outlook style" [M8][PI1][AD] |
| General > Notifications | per area (Mail, Calendar, Documents) toggle; notification style Desktop or None; taskbar badge; only favourite people; sound Default, Custom, None with Test [O8] (S) |
| General > Accessibility | keyboard shortcut scheme: Outlook.com, Yahoo Mail, Gmail, Outlook, or off [K]; key tips switch [RN]; prefer accessible content [PS] |
| General > Language and time | language, date and time formats, time zone [O9] |

### 2.8 Visual language

**Tokens.** Use the Fluent 2 web themes unchanged (`webLightTheme`, `webDarkTheme` = `createLightTheme(brandWeb)` / `createDarkTheme(brandWeb)` [F1]). Fluent UI Blazor v5 wraps `@fluentui/web-components` ^3.3.0 [FB], so the same token names are the natural CSS variable set (naming to be confirmed by topic 13).

Brand ramp `brandWeb` [F1]: 10 #061724, 20 #082338, 30 #0A2E4A, 40 #0C3B5E, 50 #0E4775, 60 #0F548C, 70 #115EA3, **80 #0F6CBD**, 90 #2886DE, 100 #479EF5, 110 #62ABF5, 120 #77B7F7, 130 #96C6FA, 140 #B4D6FA, 150 #CFE4FA, 160 #EBF3FC.

| Token | Light | Dark | Use in cowlook |
|---|---|---|---|
| colorNeutralForeground1 / 2 / 3 / 4 | #242424 / #424242 / #616161 / #707070 | #FFFFFF / #D6D6D6 / #ADADAD / #999999 | primary text / secondary / preview and meta / placeholder |
| colorNeutralForegroundDisabled | #BDBDBD | #5C5C5C | disabled commands |
| colorBrandForeground1 / Link | #0F6CBD / #115EA3 | #479EF5 / #479EF5 | unread subject, counts, links |
| colorNeutralBackground1 (hover, selected) | #FFFFFF (#F5F5F5, #EBEBEB) | #292929 (#3D3D3D, #383838) | message list, cards, ribbon bar, dialogs |
| colorNeutralBackground2 | #FAFAFA | #1F1F1F | menus on grey, group headers |
| colorNeutralBackground3 (hover) | #F5F5F5 (#EBEBEB) | #141414 (#292929) | folder pane, settings side columns, reading pane backdrop |
| colorNeutralBackground4 | #F0F0F0 | #0A0A0A | header and rail backdrop |
| colorBrandBackground (hover, pressed) | #0F6CBD (#115EA3, #0C3B5E) | #115EA3 (#0F6CBD, #0C3B5E) | primary buttons, unread bar, toggles |
| colorBrandBackground2 / 2Hover | #EBF3FC / #CFE4FA | #082338 / #0C3B5E | active draft tab / selected row (measured #CFE4FA in light) |
| colorNeutralBackgroundInverted | #292929 | #FFFFFF | toasts |
| colorNeutralStroke1 / 2 / 3 | #D1D1D1 / #E0E0E0 / #F0F0F0 | #666666 / #525252 / #3D3D3D | input borders / dividers / subtle row lines |
| colorNeutralStrokeAccessible | #616161 | #ADADAD | check boxes, radio outlines |
| colorStrokeFocus1 / 2 | #FFFFFF / #000000 | #000000 / #FFFFFF | focus ring inner / outer |
| colorBackgroundOverlay | rgba(0,0,0,0.4) | rgba(0,0,0,0.5) | modal scrim |

Status colours map to shared palettes: danger = cranberry #C50F1F, warning = orange #F7630C, success = green #107C10 (tint60 backgrounds #FDF3F4, #FFF9F5, #F1FAF1) [F1]. Flag red = palette red #D13438 [F1]. Persona and category colours come from the same shared palette (about 50 hues with tint40 backgrounds and shade30 text) [F1].

**Observation.** Late-2026 settings screenshots use #3955C0 for primary buttons and toggles instead of #0F6CBD (S [M27][M29]); no source explains it (not found). Keep the brand ramp a 16-step variable so an accent can be swapped.

**Typography** [F1][F3]: sizes 10/14, 12/16, 14/20, 16/22, 20/28, 24/32, 28/36, 32/40 px; weights 400, 500, 600, 700. Fluent's stack is `'Segoe UI', 'Segoe UI Web (West European)', -apple-system, BlinkMacSystemFont, Roboto, 'Helvetica Neue', sans-serif`. Segoe UI is offered only as "Exclusively included with Microsoft products and services where applicable" [SEG], so cowlook must not ship it. Proposed stack (D): `"Segoe UI Variable Text", "Segoe UI", system-ui, -apple-system, BlinkMacSystemFont, "Helvetica Neue", "Noto Sans", "Liberation Sans", Roboto, Arial, sans-serif`; optional bundled fallback Selawik ("an open source replacement for Segoe UI", SIL OFL 1.1 [SEL]). Mapping (D): folder and list text Body 1 (14/20); unread sender Body 1 Strong (600); time, counts, meta Caption 1 (12/16); list header and subject card Subtitle 2 (16/22, 600); settings page title Title 3 (24/32); message body uses the mail's own fonts.

**Icons.** Fluent System Icons, MIT, 2,977 regular glyph names, sizes 12, 16, 20, 24, 28, 32, 48 [IC]. Regular style for commands; filled for "selected states" and small glyphs [F4]: active rail module, selected folder, set flag and pin. Sizes (D): 20 px in ribbon, lists, menus; 24 px in rail and header; 16 px for inline state marks; 12 px only as information [F4].

**Spacing, shape, elevation, focus, motion** [F1][F2][F5]:
- 4 px grid; steps 2, 4, 6, 8, 10, 12, 16, 20, 24, 32.
- Radii: 2 (small), 4 (medium: buttons, inputs, rows), 6 (large), 8 (x-large: cards, menus, dialogs), circular for avatars and chips.
- Shadows: `shadowN = 0 0 2px ambient, 0 N/2 px N px key` for N = 2, 4, 8, 16; 28 and 64 use an 8 px ambient blur; ambient/key alpha 0.12/0.14 light, 0.24/0.28 dark. Use 4 for the ribbon bar and cards, 16 for menus and flyouts, 64 for dialogs (D).
- Focus ring: 2 px solid `colorStrokeFocus2`, radius 4 px, on keyboard focus only [F5].
- Motion: durations 50, 100, 150, 200, 250, 300, 400, 500 ms; curves decelerate-mid `cubic-bezier(0,0,0,1)` for entering, accelerate-mid `cubic-bezier(1,0,1,1)` for leaving, easy-ease `cubic-bezier(0.33,0,0.67,1)` for moves. Menus 150 ms, panes 200-250 ms; honour `prefers-reduced-motion` (D).

**Dark mode by region** (tokens above, D; Outlook's own dark pixels were not measured):

| Region | Dark value |
|---|---|
| Header, rail | #0A0A0A to #141414 |
| Folder pane, settings side columns, reading backdrop | #141414 |
| Message list, cards, ribbon bar, menus, dialogs | #292929; hover #3D3D3D |
| Selected row | brand 40 #0C3B5E (check contrast in a spike) |
| Unread accents, links | #479EF5 |
| Dividers | #525252 / #3D3D3D |
| Mail body | re-coloured to dark by default, with the per-message sun/moon switch and a global "light reading pane" option [M8]; technique belongs to topic 15 |
| Compose body | follows the reading pane rule; toggle in the Message toolbar [M8] |

### 2.9 Keyboard shortcuts and accessibility

**Shortcut table** [K] unless noted. "Outlook" = new Outlook tab of the Microsoft article; "Web" = Outlook on the web / Outlook.com tab.

| Action | Outlook scheme | Web scheme |
|---|---|---|
| New message | Ctrl+N | N |
| Reply / Reply all | Ctrl+R / Ctrl+Shift+R | R / Shift+R (Ctrl variants also work) |
| Forward | Ctrl+F | Shift+F or Ctrl+Shift+F |
| Send | Ctrl+Enter | Ctrl+Enter |
| Delete / delete permanently | Delete / Shift+Delete | same |
| Archive | Backspace [SR3] | E |
| Mark read / unread | Ctrl+Q / Ctrl+U | Q / U (Ctrl variants also work) |
| Flag or mark complete | Insert | Insert |
| Open in new window | Shift+Enter | Shift+Enter |
| Next / previous message | Ctrl+> / Ctrl+< | not listed |
| Extend selection | Shift+Down / Shift+Up | same |
| First message | Home or Ctrl+Home | same |
| Search | Ctrl+E [SR2] | Alt+Q |
| Cancel search, close new message | Esc | Esc |
| Go to folder pane / Go to folder | Ctrl+Y | not listed |
| Collapse / expand tree section | Left / Right | same |
| Jump to folder by name | any letter or digit | not listed |
| Mail / Calendar / People | Ctrl+1 / Ctrl+2 / Ctrl+4 | Ctrl+Alt+1 / 2 / 4 |
| Cycle regions | F6 / Shift+F6 [SR1] | Ctrl+F6 / Ctrl+Shift+F6 [SR1] |
| Ribbon | Alt (key tips) | Alt+. then Alt+H, Alt+V |
| Open split button | Alt+Down | Alt+Down |
| Context menu | not listed (Shift+F10 is the platform convention) | Shift+F10 |
| Shortcut list | ? | Shift+? |
| Sync | F9 [M25] | F9 |
| Quick steps | Ctrl+Shift+1 ... 9 [M30] | same |
| Reading pane | Home, End, Page Up, Page Down | same (Ctrl+Home / Ctrl+End too) |
| Editor | Ctrl+B, Ctrl+I, Ctrl+U, Ctrl+K (link), Ctrl+Z, Ctrl+Y | same |

Notes: (1) the web scheme exists because a browser tab cannot reliably own Ctrl+N, Ctrl+R, Ctrl+1 or F6 (D, inference from the two tables); cowlook runs in a browser, so the web scheme should be the default. (2) Microsoft's sources conflict on Ctrl+F: "Forward" in [K], "find text in the reading pane" in [RN] (Aug 2025).

**Roles and behaviours** (APG patterns [APG]; Outlook's own announcements from [SR1][SR2]):

| Part | Roles | Behaviour to implement |
|---|---|---|
| Page | landmarks `banner` (header with `search`), `navigation` (rail; NVDA reads "Left rail appbar navigation landmark" [SR1]), `region` "Navigation pane", `region` "Message list", `main` (reading pane) | F6 / Ctrl+F6 moves between regions; each region remembers its last focused child |
| Ribbon | `tablist` / `tab` / `tabpanel`; each panel a `toolbar` with labelled `group`s ("Move and delete group" [SR1]) | one tab stop; arrows move, Home / End; roving tabindex; split button = button + menu button; menus `menu`, `menuitem`, `menuitemcheckbox`, `menuitemradio`; disabled commands stay discoverable |
| Folder pane | `tree`, `treeitem`, `group`; `aria-expanded`, `aria-selected`, `aria-level` | Up / Down move, Right opens or enters, Left closes or goes to parent, Home / End, type-ahead, Enter opens, F2 renames (D); accessible name includes the unread count |
| Message list | `listbox` with `option` and `aria-multiselectable` (multi-row), `grid` (single-row columns); `aria-setsize` / `aria-posinset` because the list is virtualised | Up / Down, Shift for ranges, Ctrl+A, Space toggles, Enter opens, Delete deletes; name = unread state, sender, subject, time, preview, flags; group headers are named groups with collapse |
| Reading pane | subject as heading; each message an `article`; "Message actions toolbar" [SR2]; mail body in a titled sandboxed frame | Tab enters the toolbar, arrows inside; Esc returns to the list |
| Splitters | focusable `separator` with `aria-valuenow`, `aria-valuemin`, `aria-valuemax`, `aria-controls` | arrows resize, Enter collapses or restores, Home / End |
| Dialogs | `dialog` + `aria-modal`, labelled by the title | focus trap, Esc closes, focus returns to the opener; Settings: search box, then category list, then page list, then page [SR2] |
| Recipient wells | `combobox` with `listbox` popup; chips as removable list items | Down opens suggestions, Enter accepts, Backspace removes the last chip |
| Toasts, sync, new mail | `status` live region (polite) | Undo must be reachable by keyboard and not vanish in under 5 s (D) |

Baseline (D): WCAG 2.2 AA; text contrast 4.5:1, large text 3:1 [F3]; visible 2 px focus ring [F5]; touch targets 44 x 44 px [F2]; `forced-colors` and `prefers-reduced-motion` support. Microsoft itself recommends screen reader users to turn the reading pane off and conversations off [SR1], so both switches must exist.

### 2.10 Scoping table

| UI element | v1 | Notes |
|---|---|---|
| Header: name, search box, settings, help, account menu | must | own name and logo |
| App launcher, Microsoft 365 apps, Copilot, To Do, Groups in the rail | omit | Microsoft services |
| App rail: Mail, Calendar | must | |
| App rail: People | later | topic 08 |
| My Day pane | later | agenda peek, topic 12 |
| Notification bell and pane | later | |
| Tab row and simplified ribbon (Home, View, Help) | must | command registry |
| Classic ribbon, ribbon customise dialog, key tips | later | |
| "Classic Outlook style" skin | omit | |
| Resizable splitters with stored widths, hamburger collapse | must | |
| Responsive layout below 640 px | should | |
| Search: box, scope (folder, account, all accounts), results list | must | server search |
| Search: suggestions (history, people) | should | |
| Search: advanced filter form and `from:` style syntax | should | |
| Search ribbon tab; Files, Events, People result tabs | later | |
| Favorites (add, remove, reorder, account suffix) | must | |
| Per-account sections with stored collapse state | must | |
| Unified "All accounts" inbox | should | "aggregate" is in the owner's request |
| Standard folder mapping, names and icons | must | IMAP special-use, topic 06 |
| Unread and total counts, tooltip with both | must | |
| Folder context menu (subfolder, rename, delete, empty, mark all read, favourite) | must | |
| Folder move, custom order, A to Z | should | |
| Folder colours, folder count mode | later | |
| Inline folder creation | must | |
| Drag messages to folders | must | |
| Drag folders to reorder or re-parent | should | |
| Shared folders and mailboxes ("Shared with me") | should | IMAP ACL, topic 04 |
| Search folders | later | |
| Groups, public folders, online archive, retention policies | omit | Exchange only |
| "Add account" UI | omit | accounts come from config files; show them read-only |
| Multi-row message item with unread styling | must | |
| Single-row column layout for wide lists | should | |
| Leading element: initials avatar, checkbox, none | must | photos later |
| Preview text 0 / 1 / 2 lines; sender or subject first | must | |
| Density and text size | should | |
| Date group headers, collapsible | must | |
| Conversation grouping with expand | must | threading server-side, topic 06 |
| Group by branches | later | |
| Focused / Other inbox | omit | needs a classifier |
| Filter menu (All, Unread, Flagged, To me, Has files) | must | |
| Filters Mentions me, Has calendar invites | should | |
| Sort menu | must | |
| Hover quick actions | must | configurable later |
| Multi-select, select all, select everything in folder | must | |
| Flag | must | IMAP \Flagged |
| Pin | should | IMAP keyword |
| Categories (chips, filter, favourites, settings) | should | IMAP keywords, SOGo labels |
| Snooze, Ignore conversation | later | server jobs |
| Sweep | later | Sieve plus bulk move |
| Archive | must | |
| Junk / not junk | must | move plus learning, topic 04 |
| Block sender, safe senders | should | topic 04 / 07 |
| Report phishing to Microsoft | omit | |
| Message context menu | must | |
| Undo toast for delete, move, archive | must | |
| Virtualised list, loading skeleton, empty state | must | own illustration |
| Swipe gestures, Jump to | later | |
| Conditional formatting, Quick steps | later | |
| Reading pane right, bottom, hidden / full | must | |
| Subject card and conversation card stack | must | |
| Message header (persona, recipient expand, time) | must | |
| Message action toolbar and More actions menu | must | |
| Attachment cards, download, download all | must | |
| Attachment preview (image, PDF, text) | should | |
| External content bar with trust sender | must | topic 15 |
| Meeting invitation card with RSVP | must | topic 12 |
| Per-message light / dark switch, light reading pane option | must | |
| Print | must | |
| View message details (headers), view source, download .eml | must | |
| Open message in a new window | should | |
| Zoom | should | |
| Item and draft tab strip | should | |
| Reactions, Translate, Immersive reader, add-ins, Share to Teams | omit | |
| Recall, sensitivity labels, policies | omit | |
| S/MIME, encryption | later | |
| Inline compose | must | |
| Pop-out compose window | should | |
| From selector: identities, "Other address", default, reply preselect | must | topic 03 |
| Recipient wells: chips, suggestions, Cc / Bcc toggles | must | |
| "Add recipients" address book dialog | later | |
| Rich text editor (basic set) and plain text mode | must | JS editor, topic 13 |
| Tables, format painter, styles | later | |
| Attachments: picker, drag and drop, inline images, paste image | must | |
| Attach message by drag, forgotten attachment warning | later | |
| Cloud attachment links | omit | |
| Signatures per identity | must | |
| Importance, read and delivery receipt request | should | |
| Schedule send | should | server outbox |
| Undo send | should | server or client delay |
| Draft autosave with "Draft saved at", discard confirmation | must | |
| Reply, reply all, forward with quoting | must | |
| Templates | later | |
| Quick Parts, mentions, Loop, polls, Editor, dictation, Copilot | omit | |
| Settings dialog, three columns, search | must | |
| General > Appearance (Light / Dark / System, accent) | must | |
| Theme images and Microsoft themes | omit | |
| General > Language and time | must | RESX |
| General > Notifications (browser notifications, sound) | should | |
| General > Accessibility (shortcut scheme) and "?" overlay | should | |
| Accounts: read-only account list, identities, signatures | must | |
| Accounts > Automatic replies | must | Sieve vacation |
| Mail > Message list, Reading pane, Folder pane | must | view settings |
| Mail > Compose | must | |
| Mail > Rules | must | Sieve, topic 07 |
| Mail > Junk email, Forwarding, Message handling | should | |
| Mail > Customize actions | later | |
| Premium, Copilot, Files (PST), Groups, Mobile devices, Storage | omit | |

### 2.11 Branding guardrails

**Do not copy** (Microsoft defines its protected "Brand Assets" as "logos, icons, designs, trade dress, fonts, names of Microsoft software, products, services, sounds, emojis" [TM]):

| Item | Rule |
|---|---|
| Names | "Don't use Microsoft's Brand Assets in the name of your business, product, service, app, domain name" [TM]. No "Outlook", "Microsoft 365", "Copilot", "Focused Inbox" branding. Compatibility statements are allowed: "Our software is compatible with ... Microsoft Outlook" [TM] |
| Logos and product icons | "Microsoft's logos, designs, and icons can never be used as your app icon" [TM]; Fluent's own rule: "Never change the color of product launch icons" [F4]; they are not part of the MIT icon set |
| Fonts | no Segoe UI files or web font links [SEG] |
| Illustrations and images | empty-state art ("Nothing in folder"), theme photos, "Drop files here" artwork, onboarding art |
| Sounds and emoji | notification sounds, Fluent emoji (separate licence, not needed) |
| Marketing text | Microsoft help texts and tips verbatim |
| Affiliation | "Don't imply an affiliation, endorsement, sponsorship, or approval" [TM]; add a trademark footnote where Outlook is mentioned |

**Open to use:** the Fluent 2 design system as published (tokens, type ramp, spacing, shapes, elevation, motion) and `@fluentui/tokens` (MIT) [F1]; Fluent System Icons (MIT: "System icons are open-source under the MIT License" [F4][IC]); Fluent UI Blazor and Fluent web components (MIT); roosterjs (MIT) [R]; Selawik (OFL) [SEL]; generic mail client layout and behaviour; generic labels (Inbox, Drafts, Sent Items, Reply, Forward).

**Grey zone:** "trade dress" is on Microsoft's list, and the owner asks to "replicate the look and feel of outlook.com". A product built from Fluent 2 with Outlook's information architecture but its own name, logo, accent colour, illustrations and wording is the defensible reading; a pixel-identical clone is not. This is an engineering assessment, not legal advice.

## 3. Implications and recommendations for cowlook

1. **Fidelity level.** Options: (a) pixel clone of today's outlook.com; (b) Fluent 2 client with Outlook's regions, commands, labels and behaviours but own brand layer; (c) loose inspiration. (a) maximises familiarity but chases monthly UI changes and raises the trade dress question; (c) misses the request. **Recommend (b)**, reference vintage December 2026, default (non-classic) style.
2. **One command registry.** Define every command once (id, label key, icon, group, enabled predicate, handler, shortcuts per scheme). Render it into the ribbon, the "..." overflow, context menus, hover quick actions, the More actions menu and the "?" overlay. This is how Outlook stays consistent across those surfaces and it makes "Customize actions" a data change later.
3. **Simplified ribbon only in v1.** One toolbar row with groups, labels "as space permits", split buttons, overflow with group headers. The classic ribbon costs a second layout engine for little value.
4. **Roaming view settings.** Store per-user view settings on the server and expose them in the unified API. `Set-MailboxMessageConfiguration` [PS] is a ready schema: reading pane position, after-move behaviour, mark-as-read mode and delay, preview text, sender-on-top, conversation order, hide deleted, reply-all default, always show From / Bcc, default From, default format and font, undo-send interval, density, dark mode, pane width.
5. **Message list as one virtualised component** with two templates (multi-row, single-row), server-side threading and grouping keys, fixed row heights per density (32 / 52 / 72 px class) so virtualisation stays cheap in WebAssembly.
6. **From selector design** (maps Outlook behaviour to cowlook identities):
   - show From whenever the user has more than one sendable address or any wildcard right; otherwise hide it behind Options > Show From and "Always show From";
   - list: default identity per account, explicit aliases, recently used wildcard addresses; last entry "Other email address...";
   - "Other email address..." is an editable combo: free local part, domain picker limited to domains the server reports as allowed; validate against the server before send and show Outlook's hint ("You may not have permission ...") as inline error when refused;
   - remember accepted addresses per user; let the user remove them in Accounts > Identities;
   - replies and forwards preselect the identity that matches the address the message was delivered to (To, Cc, then the delivery headers mailcow adds; exact header names are for topics 03 and 04), falling back to the account default;
   - signature and Sent folder follow the chosen identity's account; display name editable per identity.
7. **Server-side parity features.** Rules, automatic replies, forwarding, block lists (Sieve or mailcow policy), schedule send and undo send (server outbox with delay), read receipts (MDN), pin and categories (IMAP keywords), snooze and sweep (jobs). Outlook does not offer these for IMAP accounts, so they are a selling point; phase them as in 2.10.
8. **Settings tree for cowlook v1.** Accounts (Accounts overview, Identities, Signatures, Automatic replies, Categories) | General (Language and time, Appearance, Notifications, Accessibility, Privacy and external content, About) | Mail (Message list, Reading pane, Folder pane, Compose, Rules, Junk email, Forwarding, Message handling) | Calendar (topic 12). Use the 2026 page names.
9. **Theming.** Ship `webLightTheme` and `webDarkTheme` values as CSS variables with Fluent token names plus a small semantic layer (`--cl-selected-row`, `--cl-unread-accent`, `--cl-pane-bg`); Light / Dark / System; brand ramp replaceable through configuration for white-labelling inside mailcow.
10. **Keyboard.** Default to the web scheme (single letters), offer the Outlook scheme, never trap browser-reserved keys; show "?" overlay generated from the command registry.
11. **Fonts and art.** System font stack, optional Selawik; commission or draw three own illustrations (empty folder, nothing selected, drop zone).

## 4. Risks, unknowns, and what needs an empirical spike

| Risk or unknown | Severity | Spike or mitigation |
|---|---|---|
| Trade dress and trademark exposure of an Outlook lookalike | high | owner decision on fidelity level (section 5); own brand layer; legal check before public release |
| Moving target: Outlook ships UI changes monthly [RN]; three generations since 2024 | medium | freeze the December 2026 reference; keep page and command names in resources |
| Details not verifiable without a live account: collapsed conversation cards, reply quoting block, info bar wording, discard dialog, swipe actions, exact breakpoints, dark mode pixel values, the #3955C0 accent | medium | half-day capture session on a real outlook.com mailbox: about 40 screenshots in light and dark at 1920, 1280 and 480 px, plus computed styles of 20 elements; store under research/ui-refs |
| Blazor WebAssembly cost of a virtualised, multi-select, drag-enabled list with rich rows and global shortcuts | high | prototype 50,000 synthetic messages, measure scroll and selection latency, decide how much lives in JS interop (topics 13, 14) |
| Rich text editor needs JavaScript; no Node.js in the dev container | medium | spike with a prebuilt roosterjs bundle or another MIT editor via JS interop; check paste, inline images, dark mode, signatures |
| Component gaps in Fluent UI Blazor v5 (ribbon overflow, tree with drag and inline edit, splitter, people picker) | medium | topic 13 inventory; budget custom components |
| Browser steals shortcuts (Ctrl+N, Ctrl+R, F6, Ctrl+1) | low | web scheme default; document differences |
| Dark rendering of arbitrary HTML mail | medium | topic 15; per-message switch as escape hatch |
| Accessibility of a virtualised listbox and of an iframe mail body | medium | screen reader test (NVDA, Narrator) in the list prototype |
| Unified inbox across accounts changes sort, search and From defaults [M2] | medium | define API semantics early (topic 10) |

## 5. Open questions for the product owner

1. **Fidelity and brand:** is "Fluent 2 client with Outlook's layout and behaviour, own name, logo, accent and illustrations" acceptable, or is a pixel-level clone expected (with the legal exposure that implies)?
2. **Reference style:** default 2026 new-Outlook look with the simplified ribbon, or also the classic ribbon / "classic Outlook style"?
3. **v1 feature cut:** agree that Focused Inbox is omitted and Snooze, Sweep, Quick steps, Conditional formatting, Search folders come later (2.10)?
4. **Wildcard identities:** may users type any local part for allowed domains at send time ("Other email address..."), should such addresses be remembered, and may the display name differ per identity?
5. **Keyboard default:** single-letter web scheme as default with the Ctrl-based Outlook scheme optional?
6. **Phones:** is a phone-width layout part of v1 or is tablet and desktop enough?
7. **Languages:** which UI languages must v1 ship (drives RESX work and label research)?

## 6. Source index

All URLs accessed 2026-12-26. Local copies of pages and scripts: `/home/vscode/cowlook/tmp/ui-mail/`; screenshots: `/home/vscode/cowlook/research/ui-refs/mail/` (official) and `.../mail/thirdparty/`.

**Microsoft support and Learn (primary)**
- [K] Keyboard shortcuts for Outlook - https://support.microsoft.com/en-us/accessibility/outlook/keyboard-shortcuts-for-outlook
- [SR1] Use a screen reader to explore and navigate Outlook Mail - https://support.microsoft.com/en-us/accessibility/outlook/use-a-screen-reader-to-explore-and-navigate-outlook-mail
- [SR2] Basic tasks using a screen reader with email in Outlook - https://support.microsoft.com/en-us/accessibility/outlook/basic-tasks-using-a-screen-reader-with-email-in-outlook
- [SR3] Use a screen reader to organize your inbox in new Outlook - https://support.microsoft.com/en-au/accessibility/outlook/use-a-screen-reader-to-organize-your-inbox-in-new-outlook
- [GS] Getting started with the new Outlook for Windows - https://support.microsoft.com/en-us/outlook/getstarted/getting-started-with-the-new-outlook-for-windows
- [FC] Feature comparison between new Outlook and classic Outlook - https://support.microsoft.com/en-us/outlook/getstarted/feature-comparison-between-new-outlook-and-classic-outlook
- [RN] Release notes for Outlook for Windows (new), last updated 2026-12-17 - https://learn.microsoft.com/en-us/officeupdates/release-notes-outlook-new
- [PS] Set-MailboxMessageConfiguration - https://learn.microsoft.com/en-us/powershell/module/exchangepowershell/set-mailboxmessageconfiguration?view=exchange-ps
- [L1] Change the look of your mailbox in Outlook.com and Outlook on the web - https://support.microsoft.com/en-us/outlook/change-the-look-of-your-mailbox-in-outlook-com-and-outlook-on-the-web
- [O1] Send email from a different address in Outlook.com - https://support.microsoft.com/en-us/outlook/send-email-from-a-different-address-in-outlook-com
- [O2] Organize your inbox with Archive, Sweep, and other tools - https://support.microsoft.com/en-us/outlook/organize-your-inbox-with-archive-sweep-and-other-tools-in-outlook-on-the-web
- [O3] How to search in Outlook - https://support.microsoft.com/en-us/outlook/getstarted/how-to-search-in-outlook
- [O4] Flag emails for follow up or pin a message in Outlook.com - https://support.microsoft.com/en-us/outlook/flag-or-pin-a-message-in-outlook-com
- [O5] View internet message headers in Outlook - https://support.microsoft.com/en-us/outlook/view-internet-message-headers-in-outlook
- [O6] Working with message folders in Outlook on the web - https://support.microsoft.com/en-us/outlook/working-with-message-folders-in-outlook-on-the-web
- [O7] Open and use a shared mailbox in Outlook - https://support.microsoft.com/en-us/outlook/sharing/open-and-use-a-shared-mailbox-in-outlook
- [O8] Turn new message alert pop-up on or off - https://support.microsoft.com/en-us/outlook/getstarted/turn-new-message-alert-pop-up-on-or-off-in-outlook
- [O9] Manage language settings - https://support.microsoft.com/en-us/outlook/getstarted/manage-language-settings-in-outlook
- [O10] Print messages, calendars, or other Outlook items - https://support.microsoft.com/en-us/outlook/getstarted/print-messages-calendars-or-other-outlook-items
- [O11] External image protection in Outlook.com (search result summary only, page not fetched) - https://support.microsoft.com/en-us/office/external-image-protection-in-outlook-com-43c0c17e-8fd1-41c6-93fe-ffe54638e82b
- Mail articles, base `https://support.microsoft.com/en-us/outlook/mail/` + slug:
  [L2] change-how-the-message-list-is-displayed-in-outlook | [M1] create-an-email-message-in-outlook | [M2] all-accounts-view-in-new-outlook-for-windows | [M3] use-favorites-in-outlook | [M4] create-a-folder-or-subfolder-in-outlook | [M5] move-or-copy-an-item-to-another-folder-in-outlook | [M6] change-the-order-of-folders-in-the-folder-pane-in-outlook | [M7] display-the-total-number-of-messages-in-a-folder-in-outlook | [M8] dark-mode-in-outlook | [M9] focused-inbox-for-outlook | [M10] view-email-messages-by-conversation-in-outlook | [M11] sort-email-messages-in-outlook | [M12] manage-email-messages-by-using-rules-in-outlook | [M13] archive-in-outlook-for-windows | [M14] how-to-add-and-change-an-email-signature-in-outlook | [M15] create-and-assign-color-categories-in-outlook | [M16] manage-suggested-recipients-in-the-to-cc-and-bcc-fields-in-outlook | [M17] show-hide-and-view-the-bcc-blind-carbon-copy-field-in-outlook-for-windows | [M18] delay-or-schedule-sending-email-messages-in-outlook | [M19] add-and-request-read-receipts-and-delivery-notifications-in-outlook | [M20] add-pictures-or-attach-files-to-emails-in-outlook | [M21] open-save-and-edit-attachments-received-in-outlook | [M22] how-to-set-up-out-of-office-automatic-replies-in-outlook | [M23] turn-automatic-forwarding-on-or-off-in-outlook | [M24] save-an-outlook-message-as-a-eml-file-a-pdf-file-or-as-a-draft | [M25] sync-to-manually-check-for-new-mail-and-to-send-messages-in-outlook | [M26] change-folder-colors | [M27] use-search-folders-to-find-messages-or-other-outlook-items | [M28] recover-and-restore-deleted-items-in-outlook | [M29] use-conditional-formatting-rules-to-change-incoming-messages-in-outlook | [M30] automate-common-or-repetitive-tasks-with-quick-steps-in-outlook | [M31] change-the-default-font-or-text-color-for-email-messages-in-outlook | [M32] change-the-font-or-font-size-in-the-message-list | [M33] block-or-unblock-senders-in-outlook | [M34] how-to-recall-an-email-in-outlook-requirements-limitations-steps (undo send)
- [SEG] Segoe UI font family - https://learn.microsoft.com/en-us/typography/font-list/segoe-ui
- [TM] Microsoft Trademark and Brand Guidelines - https://www.microsoft.com/en-us/legal/intellectualproperty/trademarks

**Fluent and other open sources**
- [F1] microsoft/fluentui@61586e4 (2026-12-17), `packages/tokens/src/`: `global/brandColors.ts` (brandWeb), `global/colors.ts` (grey ramp, shared palettes), `alias/lightColor.ts`, `alias/darkColor.ts`, `alias/lightColorPalette.ts`, `statusColorMapping.ts`, `global/fonts.ts`, `global/borderRadius.ts`, `global/spacings.ts`, `global/durations.ts`, `global/curves.ts`, `utils/shadows.ts`, `themes/web/lightTheme.ts`, `themes/web/darkTheme.ts`; `packages/tokens/package.json` (license MIT)
- [F2] Fluent 2 layout - https://fluent2.microsoft.design/layout
- [F3] Fluent 2 typography - https://fluent2.microsoft.design/typography
- [F4] Fluent 2 iconography - https://fluent2.microsoft.design/iconography
- [F5] microsoft/fluentui@61586e4 `packages/react-components/react-tabster/src/focus/createFocusOutlineStyle.ts` (2 px outline, colorStrokeFocus2, borderRadiusMedium)
- [IC] microsoft/fluentui-system-icons (main, 2026-12-26) `icons_regular.md` (2,977 regular icons), `LICENSE` (MIT)
- [R] microsoft/roosterjs@ea539d9 (2026-12-23) `packages/roosterjs-content-model-api/lib/index.ts`, `LICENSE` (MIT)
- [SEL] microsoft/Selawik `README.md`, `LICENSE.txt` (SIL OFL 1.1)
- [FB] fluentui-blazor@feb48a6 `src/Core.Scripts/package.json` (dependency `@fluentui/web-components` ^3.3.0)
- [APG] W3C ARIA Authoring Practices Guide: https://www.w3.org/WAI/ARIA/apg/patterns/treeview/ , /toolbar/ , /windowsplitter/ (fetched); /listbox/ , /grid/ , /tabs/ , /dialog-modal/ , /menubar/ , /combobox/ (cited from memory of the same guide)

**Third-party walkthroughs (secondary)**
- [AB1] Ablebits, New Outlook ribbon (updated 2026-02-12) - https://www.ablebits.com/office-addins-blog/new-outlook-ribbon/
- [AB2] Ablebits, Outlook Reading pane (updated 2025-07-29) - https://www.ablebits.com/office-addins-blog/outlook-reading-pane-change-show-hide/
- [AB3] Ablebits, Rules in new Outlook (2024-04-10) - https://www.ablebits.com/office-addins-blog/create-rules-new-outlook/
- [AB4] Ablebits, Accounts in new Outlook (2024-06-05) - https://www.ablebits.com/office-addins-blog/new-outlook-account-create-manage-delete/
- [AB5] Ablebits, Outlook conversation view - https://www.ablebits.com/office-addins-blog/outlook-conversation-view/
- [PI1] Pureinfotech, Change new Outlook app theme (updated 2026-11-10) - https://pureinfotech.com/change-new-outlook-app-theme-windows-11/
- [PI2] Pureinfotech, Compose and reply settings (2024-12-18) - https://pureinfotech.com/change-compose-reply-settings-outlook-windows/
- [AD] Admin365.Blog, Classic Outlook style comes to new Outlook (2026-10-03) - https://admin365.blog/2026/10/03/classic-outlook-style-comes-to-new-outlook-what-it-changes-what-it-does-not-and-admin-impact/
- [SL] Slipstick, Buttons in the new message notifications (2025-10-27) - https://www.slipstick.com/outlook/buttons-message-notifications/
- [R365] Robert365, Customize quick actions in Outlook on the web - https://robert365.com/article/disable-or-customize-quick-actions-in-outlook-on-the-web
- [OK] Oklahoma State University KB, How to search in Outlook - https://services.okstate.edu/TDClient/840/Portal/KB/Article/20597/Microsoft-Outlook-Email-How-to-Search-in-Outlook
- [WS] Web search result summaries only (pages not opened): Microsoft Q&A threads on blocked images and on "Select everything"; older "Mail in Outlook Web App" support page; SUNY Poly Outlook on the web training page.

**Screenshots inspected** (not copied into the docs folder): 59 official images from `support.microsoft.com/en-us/outlook/media/` (for example `monarch-ribbon.png`, `monarch-viewtab.png`, `new-outlook-all-accounts-*.png`, `change-folder-colors/folder-color-options.png`, `outlook-on-the-web-inbox-filter.png`, `new-outlook-message-list-format.png`, `email-settings-focused-updated.png`, `schedule-send-*.png`, `customize-notification-sound.png`, `new-outlook-conditional-formatting-*.png`) and 17 third-party images from Ablebits and Pureinfotech.
