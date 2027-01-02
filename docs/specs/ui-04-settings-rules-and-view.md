# UI specification 04: settings, rules, view settings, identities and appearance

> cowlook | specification | 2026-12-28 | status: draft v2, reduced to the scope of R1; the dialog with ten pages is built

### State of the implementation, 2026-12-28

| Category | Pages today |
|---|---|
| Accounts | account with sign-out, also everywhere; storage; automatic replies; quarantine; temporary addresses; mail from an old mailbox; DMARC reports |
| General | appearance with accent colour, notifications, language and time format |
| Mail | list, reading with allowed senders, categories, compose with signatures, templates and senders, rules, forwarding |
| Calendar | one page: week, work days and hours, time scale, default reminder, week numbers, declined events |

A paragraph that begins with **Today** says how the build differs from the section around it. Missing: a scheme for the keys.

This document specifies the settings dialog of cowlook and every page in it. It owns the keys, values and defaults of the per-user settings document. What R1 contains is fixed in `../plan/00-r1-core.md`; items marked "after R1", R2 or R3 are not built and not prepared. Statements about Outlook refer to the research (R11 §2.7 for settings, R07 §2.1 for rules, R12 §2.8 for calendar settings); none was checked on a live account.

## 1. Requirements covered

| Requirement | Where in this document |
|---|---|
| REQ-UI-03 rules: view, create, edit, order, enable, disable, delete | 8 |
| REQ-UI-04 viewing settings | 5.3, 6.2, 7 |
| REQ-UI-05 dark mode | 5.2, 6.1 |
| REQ-ID-01, REQ-ID-02 identities, wildcard identities | 9, 10 |
| REQ-IMP-06 per-user settings stored on the server | 5 |
| REQ-IMP-10 automatic replies and forwarding | 11 |
| REQ-IMP-11 parity with SOGo (preferences part) | 5.8, 8.9, 11.1 |
| REQ-IMP-04 remote content, the user's side of the policy | 12.2 |
| REQ-IMP-14, REQ-IMP-15, REQ-IMP-16 localisation, accessibility, narrow screens | 2, 6.1; 15; 3.7 |
| REQ-AUTH-03 no user interface for server configuration | 12.3 |
| REQ-CAL-01, REQ-CAL-02 (calendar settings only) | 5.5, 6.3 |

## 2. Scope and conventions

1. **Placement (D-54).** Dialog and page components live in `Cowlook.UI.Settings`. View models, the settings store and the settings registry live in `Cowlook.Client.Core` and are testable without a browser (D-37). The sentence generator for rules lives in `Cowlook.Text` (D-63). Generic controls live in `Cowlook.UI`. Data types, defaults and validation rules of the settings document live in `Cowlook.Contracts`, so that server and client apply the same rules. The dialog is composed from Fluent UI Blazor primitives behind `Cowlook.UI` wrappers.
2. **Owned elsewhere.** Tokens and shell regions: `ui-01-design-system.md`. The View tab and the effect of each view setting on the mail screen: `ui-02-mail.md`. The From field and signature insertion: `ui-03-compose-and-identities.md`. Calendar behaviour: `ui-05-calendar.md`. Rule model, script and take-over: `../architecture/08-rules-and-mailbox-settings.md`. Sender grants, identities and the probe: `../architecture/07-identities-and-sending.md`. "ui-02", "05" and the like below mean these documents.
3. **Release labels.** R1.0 (mail), R1.1 (rules) and R1.2 (calendar) are the deliveries of D-100. Everything labelled with one of them is required for it unless it says *should*. "after R1" and *later* are directions without a delivery.
4. **Capability flags (D-14).** A page, section or menu entry tied to a capability flag is not rendered when the flag is false for the account.
5. **Labels.** English labels in this document are the default RESX strings; every string also ships in German (D-41). Product strings contain no Microsoft names (D-43).
6. **Interaction classes.** Every page belongs to one class.
   - *Class A, staged page*: edits change a working copy; Save and Discard appear when it differs from the stored state (3.5).
   - *Class B, list page*: row actions are written at once with an optimistic update; item editors opened from the list are staged like class A.
   - *Class C, read-only page*: information and links.
7. **Metrics.** Pixel sizes are proposals taken from R11 (about ±10 %). `ui-01` holds the binding values.

## 3. The settings dialog

### 3.1 Structure

A modal dialog titled "Settings" with three columns (reference for the columns: R11 §2.7; the modal window is cowlook's own choice, D-43).

```
+--------------------------------------------------------------------------------+
| Settings                                                                   [x] |
+------------------+-------------------+-----------------------------------------+
| [Search settings]| Message list      | Rules                                   |
|                  | Reading           | anna@example.org                        |
|  Accounts        | Compose           | --------------------------------------- |
|  General         | Rules           < | (page content, scrolls)                 |
| >Mail            | Forwarding        |                                         |
|  Calendar        |                   |                                         |
|                  |                   |-----------------------------------------|
| mailcow settings |                   | Unsaved changes        [Save] [Discard] |
+------------------+-------------------+-----------------------------------------+
   column 1: 220 px    column 2: 200 px    column 3: rest, at least 480 px
```

| Part | Specification |
|---|---|
| Size | width `min(1120px, 100vw - 64px)`, height `min(760px, 100vh - 64px)` |
| Column 1 | search box (3.4); categories Accounts, General, Mail and, from R1.2, Calendar; with a mailcow account, a link "mailcow settings" at the bottom (section 13) |
| Column 2 | pages of the selected category (section 4) |
| Column 3 | page title, scrolling content, footer with Save and Discard (3.5) |
| Surface | columns 1 and 2 `colorNeutralBackground3`, column 3 `colorNeutralBackground1`; active item semibold with a 3 px `colorBrandBackground` bar on the inline-start edge; dialog radius 8 px, shadow 64, scrim `colorBackgroundOverlay` |
| Components | hosted through `IDialogService`; `FluentSwitch`, `FluentRadioGroup`, `FluentCheckbox`, `FluentSelect`, `FluentTextInput`, `FluentNumberInput`, `FluentDatePicker` inside `FluentField`; `FluentMessageBar` for page messages; `FluentSkeleton` while loading. `FluentAutocomplete` is not used (documented accessibility gap, D-44); address inputs reuse the recipient picker of `ui-03`. |
| Nested dialogs | none. Item editors (rule, identity, signature) replace the list inside column 3 as a sub-page with a back arrow. Confirmations are inline strips inside the dialog. |
| Fault isolation | each page renders inside an error boundary; a failing page shows an error state and leaves navigation usable |

**Today** the dialog is plain HTML in three columns; the pages are components in `Cowlook.Client/Components/Settings`.

The dialog traps focus; a click on the scrim does not close it; Esc closes the topmost transient element and otherwise requests closing, subject to the guard of 3.5; shortcuts of the command registry are suspended while the dialog is open.

### 3.2 Entry points and settings addresses

A *settings address* is the tuple (page id, optional item id, optional setting key; from R2 also an account id). Every entry point opens the dialog at an address.

| Entry point | Address | From |
|---|---|---|
| Header gear | the page last visited in this browser session, else `accounts.overview` | R1.0 |
| Mail: View > View settings | `mail.messageList` | R1.0 |
| Reading pane: remote-content bar > Manage allowed senders | `general.privacy` | R1.0 |
| Compose: From menu > Manage identities; signature menu > Manage signatures | `accounts.identities`, `accounts.signatures` | R1.0 |
| Shortcut overlay > Change shortcuts | `general.accessibility` | R1.0 |
| Settings search result | page and setting of the result | R1.0 |
| Mail: Rules > Manage rules; Rules > Create rule | `mail.rules`, for the second with a new, pre-filled rule (8.4) | R1.1 |
| Mail banner "Your rules are not running" (8.9) | `mail.rules` | R1.1 |
| Mail banners "Automatic replies are on", "Your mail is forwarded" | `accounts.autoReply`, `mail.forwarding` | after R1 |
| Calendar: View > Calendar settings; reminder window > Settings | `calendar.view`, `general.notifications` | R1.2 |

**Today** the dialog has no address. It opens from the gear, from the account menu, and with a new rule from a message.

`../architecture/11-client-architecture.md` owns the route `settings/{category}/{page}`. The browser's Back closes the dialog.

### 3.3 Navigation

Selecting a category shows its pages and opens the page last visited in that category during the session, else its first page. Arrow keys move inside a list; Enter or Space opens the focused item. Activation is manual so that arrow keys never trigger the guard of 3.5.

**Today** the pages about compose and reply, storage, rules, automatic replies and forwarding begin with a list box "Account" as soon as there are several. Storage and compose begin with the account on the screen, rules with the own one; only accounts whose server knows rules are offered there.

R1 has one account per principal (D-12), so no page has an account selector; pages of the scope *account* show the address as text. From R2 they start with a drop-down of the accounts that have the capability, preselected with the account of the settings address, else the one selected in the folder pane.

### 3.4 Search

The search box filters a client-side index built from the **settings registry**, which holds one definition per page and setting. The registry also drives the order of controls on a page and the quick toggles of section 7.

```csharp
// Cowlook.Client.Core, sketch
public sealed record SettingDefinition(
    string Id,                      // "mail.readingPane.position", or a page id
    string PageId,                  // "mail.readingPane"
    SettingScope Scope,             // Principal or Account
    string LabelKey,                // RESX key
    string? KeywordsKey,            // RESX key with search synonyms
    Release Release, Tier Tier,
    Func<SettingsContext, bool>? IsAvailable);   // capability flags, deployment facts
```

- **Matching.** Case- and diacritic-insensitive; every query word must match the beginning of a word in the label or the keywords of the current UI language. Ranking: page title, setting label, keyword. At most 12 results.
- **Presentation.** While the query is not empty, the result list replaces the category list. A result shows label and location ("Mail > Reading"). Enter or a click opens the page, scrolls the setting into view and marks it for 2 s.
- **Availability.** Definitions whose `IsAvailable` returns false are not indexed. With a mailcow account the index also contains the links of section 13, for example "password".
- **No match.** "No settings match" followed by the query. Esc empties the query and restores the categories.

### 3.5 Save and discard

Class A pages follow this sequence.

**Today** it holds for automatic replies, forwarding and the rule editor; the strip for unsaved changes offers Discard and Keep editing, not Save. All other settings are written when they are chosen.

1. Opening the page takes a snapshot of the stored state. Controls edit a working copy in the page view model.
2. When working copy and snapshot differ, the footer shows the text "Unsaved changes", **Save** (primary) and **Discard**, and announces the state once.
3. Save validates on the client (section 14). If there are errors, nothing is sent and focus moves to the first invalid control.
4. The client sends only what changed. For pages on the settings document this is a partial update without a version check: keys the user did not touch keep the server's value, and for the same key the later write wins. For resource pages it is the write of that resource with its version. A lost answer is repeated without harm (D-107).
5. On success the store takes the server's answer, side effects run (theme service, the reload offer after a language change), the snapshot is renewed, the footer returns to idle and a polite live region says "Settings saved".
6. On failure the working copy is kept and errors appear as described in section 14.
7. Discard restores the snapshot.

- **Preview.** `appearance.theme` is applied to the page as soon as a choice is made and reverted by Discard; it is persisted only by Save. No other setting previews.
- **Unsaved-changes guard.** Leaving a page with unsaved changes replaces the footer by a strip "This page has unsaved changes" with **Save**, **Discard** and **Keep editing**; focus moves to the strip and Esc means Keep editing.
- **Change arriving while a page is open.** When the event stream says that settings changed, the client reads them again (D-107); untouched controls update in place and edited controls keep the working value.

### 3.6 Loading, empty and failure states

| State | Behaviour |
|---|---|
| Dialog opens | at once; the settings document is in the store since start-up |
| Page needs server data (rules, automatic replies, forwarding) | skeleton in column 3; navigation stays usable; items already in a store are shown with `aria-busy` until the fresh read returns |
| Empty list | a text that names the object and the primary action, for example "No rules yet" with "Add new rule" |
| Read fails | page-level message with the problem title and Retry; if the server holds a stored copy, that copy is shown read-only |
| Save in progress | Save shows a spinner; the page's controls are disabled |
| Session ended | handled by the application shell (`../architecture/11-client-architecture.md`); staged edits survive while the user signs in again in another tab |

### 3.7 Narrow widths

| Width | Layout | From |
|---|---|---|
| 1024 px and wider | three columns | R1.0 |
| 640 to 1023 px | two columns: the categories become a drop-down above the page list (200 px), the page beside it | R1.0 |
| below 640 px | full-screen sheet with drill-down, back arrow, Save and Discard in a bottom bar, 44 px targets | after R1 (D-120 covers reading and answering only) |

## 4. The settings tree

### 4.1 Pages cowlook builds

Order and names follow Outlook's tree of late 2026 (R11 §2.7) where a counterpart exists.

**R1.0: eleven pages**

| Page id | Label | Scope | Class | Section |
|---|---|---|---|---|
| `accounts.overview` | Your account | principal | C | 12.3 |
| `accounts.identities` | Identities | account | B | 9 |
| `accounts.signatures` | Signatures | account | B | 10 |
| `general.languageTime` | Language and time | principal | A | 6.1 |
| `general.appearance` | Appearance | principal | A | 6.1 |
| `general.notifications` | Notifications | principal | A | 6.1 |
| `general.accessibility` | Keyboard shortcuts | principal | A | 6.1 |
| `general.privacy` | Remote images | principal | B | 12.2 |
| `mail.messageList` | Message list | principal | A | 6.2 |
| `mail.readingPane` | Reading | principal | A | 6.2 |
| `mail.compose` | Compose | principal | A | 6.2 |

"About" (product name, version, third-party licence notices, the statement that cowlook is not affiliated with Microsoft, help link) is a link at the bottom of column 1, not a page of the tree. **Today** version and statement stand below the chapters of the guide (`ui-02-mail.md`, 4.1).

**R1.1 adds three pages, R1.2 two**

| Page id | Label | Scope | Class | Capability gate | From | Section |
|---|---|---|---|---|---|---|
| `mail.rules` | Rules | account | B | `rules.supported` | R1.1 | 8 |
| `accounts.autoReply` | Automatic replies | account | A | `autoReply.supported` | R1.1 | 11.1 |
| `mail.forwarding` | Forwarding | account | A | `forwarding.supported` | R1.1 | 11.2 |
| `calendar.view` | View | principal | A | `calendar.supported` | R1.2 | 6.3 |
| `calendar.events` | Events and invitations | principal | A | `calendar.supported` | R1.2 | 6.3 |

**After R1:** `accounts.categories` (12.4), `mail.junk` (12.1), `mail.folderPane` (order of folders; 6.2).

### 4.2 Outlook pages not built

| Outlook page (R11 §2.7, R12 §2.8) | Decision |
|---|---|
| Accounts: add or remove an account | omit in R1 (REQ-AUTH-03); linking arrives with R2 on `accounts.overview` (D-12) |
| Accounts: Mobile devices | omit |
| Accounts: Storage | **today** built, 12.5 |
| Files, Premium, Copilot, Groups, Retention policies, Smart suggestions, Quick Parts, Offline, Links, Start up, Focused Inbox | omit |
| General: Search; Mail: Sweep, Attachments | later |
| Mail: Customize actions | **today** built, 12.9 |
| Mail: Templates | **today** built, 12.10 |
| Mail: Conditional formatting | **today** built, 12.8 |
| Mail: Quick steps | **today** built, 12.7 |
| Mail: Search folders | **today** built without a page of its own: made from a search and changed in the list of folders (`ui-02`, 4.4) |
| Mail: S/MIME | **today** built as "Signing and encryption", with OpenPGP (6.2) |
| Calendar: Work hours per weekday, Shared calendars | later, after R1 |
| Calendar: Weather, Events from email, work location | omit |
| People | later, with a People module (Q6) |

### 4.3 Deliberate deviations from Outlook

| # | Deviation | Reason |
|---|---|---|
| 1 | `accounts.identities` exists; Outlook has no such page | REQ-ID-01, REQ-ID-02, D-21 |
| 2 | `accounts.overview` is read-only | REQ-AUTH-03 |
| 3 | "Mark as read" is part of the page Reading; allowed senders of remote images have a page of their own | fewer pages; D-112 |
| 4 | Reading pane positions are right, bottom and hidden | pop-out windows are after R1 |
| 5 | Rules can match any condition, and the previous filter script appears as one block with a switch | SOGo parity; D-109 |
| 6 | Automatic replies have a subject and a reply interval | Sieve vacation semantics (08, 11.1) |
| 7 | Forwarding accepts several addresses | parity with SOGo (R05 §2.2) |
| 8 | Appearance offers light, dark and system only | D-36, D-43 |
| 9 | Shortcuts are on or off | Q43 |
| 10 | Links to the mailcow UI | settings that live in mailcow (section 13) |
| 11 | Save and Discard sit in a page footer; settings open in a modal dialog | Outlook's exact behaviour is unverified; cowlook defines its own |

## 5. The per-user settings document

### 5.1 Rules of the document

1. There is one document per principal (D-36). It is durable data (D-08) and is delivered with the start-up data and again when the event stream says it changed.
2. Two layers decide the effective value of a key: the shipped default (this section, compiled into `Cowlook.Contracts`) and the explicit user value. The server stores only explicit user values, so a changed default reaches every user who never chose. A deployment default as a third layer is after R1 (D-115).
3. The API returns the effective document (`values`) and the list of keys the user chose (`explicitKeys`).
4. Updates are partial and follow merge-patch semantics: objects merge member by member, arrays are replaced as a whole, and `null` removes the explicit value so that the default applies again. The answer contains the new effective document.
5. Validation on the server is authoritative. Unknown keys and values out of range are rejected per key and nothing is changed.
6. `schemaVersion` is 1. Adding keys keeps the version. Renaming or removing a key needs a server-side migration.
   **Today** the server knows 41 keys (`SettingsCatalog`); the tables below name them where they differ.
7. The document is limited to 64 KiB; arrays and maps have the caps given in the tables.
8. There is no per-account section. Settings that belong to an account are resources (5.7). Ids of folders and calendars in the document are durable (D-61); an id that no longer exists is ignored and dropped at the next write.
9. The document contains no secrets and no mail content. A key that is not yet built (after R1) is unknown to the server.
10. Three things are per browser and not in the document: the theme service's local copy used as flash guard (6.1), the notification permission, and the settings page last visited.

```csharp
// Cowlook.Contracts, sketch; the envelope is defined in architecture/05-unified-api.md, 5.13
public sealed record UserSettings(
    int SchemaVersion,
    GeneralSettings General, AppearanceSettings Appearance,
    NotificationSettings Notifications, AccessibilitySettings Accessibility,
    LayoutSettings Layout, MailSettings Mail, CalendarSettings Calendar,
    ViewState ViewState);
```

Example of a partial update that switches to dark mode, a compact list with two preview lines and a reading pane at the bottom:

```json
{ "appearance": { "theme": "dark" },
  "mail": { "list": { "density": "compact", "previewLines": 2 },
            "readingPane": { "position": "bottom" } } }
```

### 5.2 General, appearance, notifications, accessibility

**Today** exist `general.language`, `general.timeFormat` with the values `auto`, `24h` and `12h`, `appearance.theme`, `appearance.accent` (`blue`, `teal`, `green`, `purple`, `red`, `orange`, `graphite`; not in this table, `ui-01` 3.1) and `general.desktopNotifications` (bool, `false`),
which is the target's `notifications.mail.desktop`; and `general.dateFormat` (`auto`, `iso`, `dmyDots`, `dmySlashes`, `mdySlashes`; for dates in figures), `general.timeZone` (`auto` for the zone of the browser, or an IANA id), `general.shortcuts`,
`general.mailNotices` and `general.reminderWindow` (each bool, `true`; the targets `notifications.mail.inApp` and `notifications.calendar.style` for the last two).

| Key | Type and values | Default | Page | From |
|---|---|---|---|---|
| `general.language` | string: `auto`, `en`, `de` | `auto`: the browser's language, else `Ui:DefaultCulture` | Language and time | R1.0 |
| `general.dateFormat` | enum: `auto`, `iso`, `dmyDots`, `dmySlashes`, `mdySlashes` | `auto`: by language | Language and time | R1.0 |
| `general.timeFormat` | enum: `auto`, `h24`, `h12` | `auto` | Language and time | R1.0 |
| `general.timeZone` | string: IANA zone id | written once from the browser's zone at the first start; else `UTC` | Language and time | R1.0 |
| `appearance.theme` | enum: `light`, `dark`, `system` | `system` | Appearance | R1.0 |
| `appearance.lightReadingPane` | bool | `false` | Appearance; View tab | R1.0 |
| `notifications.mail.inApp` | bool | `true` | Notifications | R1.0 |
| `accessibility.shortcutScheme` | enum: `web`, `off`; after R1 `outlook` (Ctrl-key shortcuts) | `web` | Keyboard shortcuts | R1.0 |
| `notifications.calendar.style` | enum: `inApp`, `none`; after R1 `desktop` | `inApp` | Notifications | R1.2 |
| `notifications.mail.desktop`, `notifications.calendar.autoDismissPast`, `accessibility.extendTimeouts` | bool | `false` | Notifications; Accessibility | after R1 |
| `general.timeZoneChangePrompt` | bool | `true` | Language and time | after R1 |

### 5.3 Layout and mail view (REQ-UI-04)

**Today** exist `mail.list.density`, `leadingElement`, `previewLines`, `senderFirst`, `rowLayout` (without effect), `mail.list.conversations` (bool, `true`; the target's `mail.conversation.mode`),
`mail.readingPane.position`, `mail.reading.markAsRead` (`immediately`, `delayed`: four seconds, `never`; the target's `mail.markAsRead.*`), `mail.reading.afterRemoval` (`next`, `previous`, `list`), `mail.layout.folderWidth`, `listWidth` and `listHeight` (pixels, 0 for
cowlook's choice; the target's `layout.*`), `mail.folders.favourites` (at most 30 folder ids, in order; the target's `viewState.mail.favorites`) `mail.folders.collapsed` (at most 500; the opposite of
`viewState.mail.expandedFolderIds`) and `mail.folders.searches` (at most 30 of `{ id, name, search, folderId }`, `ui-02` 4.4). `mail.actions.row`, `mail.actions.bar` and `mail.actions.message` are lists of names, `mail.actions.swipeLeft` and `mail.actions.swipeRight` one name each (12.9). `mail.quickSteps` has at most 20 of `{ id, name, actions }` (12.7), `mail.list.highlights` at most 30 of `{ id, color, from, subject, isOnlyToMe, isImportant }` (12.8). The names have to be settled before the first release.
`viewState.mail.expandedFolderIds`) and `mail.folders.searches` (at most 30 of `{ id, name, search, folderId }`, `ui-02` 4.4). `mail.folders.categories` has the keywords of the favourite categories (at most 30, in order; `ui-02` 7.1). `mail.actions.row`, `mail.actions.bar` and `mail.actions.message` are lists of names (12.9). `mail.quickSteps` has at most 20 of `{ id, name, actions }` (12.7), `mail.list.highlights` at most 30 of `{ id, color, from, subject, isOnlyToMe, isImportant }` (12.8). The names have to be settled before the first release.

| Key | Type and values | Default | Page or control | From |
|---|---|---|---|---|
| `layout.folderPane.visible` | bool | `true` | View tab, hamburger | R1.0 |
| `layout.folderPane.width` | int, 160 to 480 px | 220 | splitter | R1.0 |
| `layout.messageList.width` | int, 280 px or more | 360 | splitter | R1.0 |
| `layout.readingPane.bottomPercent` | int, 20 to 80 | 50 | splitter | R1.0 |
| `mail.list.density` | enum: `roomy`, `cozy`, `compact` | `cozy` | Message list; View tab | R1.0 |
| `mail.list.leadingElement` | enum: `senderImage`, `checkbox`, `none` | `senderImage` | Message list | R1.0 |
| `mail.list.previewLines` | int: -1, 0, 1, 2. -1 puts the preview behind the second line of the row instead of below it (*Proposed*, from the preview build) | 1 | Message list; View tab | R1.0 |
| `mail.list.senderFirst` | bool | `true` | Message list | R1.0 |
| `mail.conversation.mode` | enum: `conversations`, `messages` | `conversations` | Message list; View tab | R1.0 |
| `mail.readingPane.position` | enum: `right`, `bottom`, `hidden` | `right` | Reading; View tab | R1.0 |
| `mail.readingPane.afterMoveOrDelete` | enum: `next`, `previous`, `list` | `next` | Reading | R1.0 |
| `mail.markAsRead.mode` | enum: `onSelectionChange`, `afterDelay`, `never` | `onSelectionChange` | Reading | R1.0 |
| `mail.markAsRead.delaySeconds` | int, 0 to 30 | 5 | Reading | R1.0 |
| `mail.folderPane.showFavorites` | bool | `true` | View tab | R1.0 |
| `mail.list.textSize`, `mail.list.rowLayout` | enums: `small`, `medium`, `large`; `multiRow`, `auto` | `medium`; `auto` | Message list | after R1 |
| `mail.conversation.readingPaneContent`, `mail.conversation.newestOnTop`, `mail.conversation.showDeleted` | enum `all`, `selected`; bool; bool | `all`, `true`, `true` | Message list | after R1 |
| `mail.readingPane.onStart`, `mail.readingPane.zoomPercent`, `mail.readingPane.preferPlainText`, `mail.readingPane.neverLoadRemoteContent` | enum `none`, `first`; int 50 to 200; bool; bool | `none`, 100, `false`, `false` | Reading | after R1 |
| `mail.folderPane.folderOrder` | enum: `alphabetical`, `custom` | `alphabetical` | Folder pane | after R1 |
| `mail.folderPane.showAllAccounts` | bool | `false` | Folder pane | R2 |

Until a key marked "after R1" exists, the module behaves as its default says. The defaults for reading-pane position, behaviour after move or delete, mark-as-read mode and delay, preview text, sender first, conversation order and deleted items are those Microsoft documents for Outlook on the web (R11 §3.4); the others are cowlook's own (D-36). The shell clamps stored pane sizes to the current window and does not write the clamped value back.

### 5.4 Compose

**Today** exist `mail.compose.alwaysShowBcc`, `mail.compose.undoSeconds` (0 to 30, default 5; the target's `undoSendSeconds`) `mail.compose.remindOfAttachments` (bool, `true`) and `mail.compose.defaultFormat` (`html`, `plainText`).

| Key | Type and values | Default | Page | From |
|---|---|---|---|---|
| `mail.compose.showFrom` | bool | `true` (D-106) | Compose | R1.0 |
| `mail.compose.alwaysShowBcc` | bool | `false` | Compose | R1.0 |
| `mail.compose.defaultFormat` | enum: `html`, `plainText` | `html` | Compose | R1.0 |
| `mail.compose.undoSendSeconds` | int: 0, 5, 10, 20, 30 | 5 (Q41) | Compose | R1.0 |
| `mail.compose.alwaysUseDefaultIdentity` | bool | `false` | Identities (9.3) | R1.0 |
| `mail.compose.font.family`, `mail.compose.font.sizePt`, `mail.compose.font.color` | id from the font list of `ui-03`; int 8 to 36; `#rrggbb` or null for automatic | `sans`, 12, null | Compose | after R1 |
| `mail.compose.replyAllDefault`, `mail.compose.openIn` | bool; enum `inline`, `window` | `true`, `inline` | Compose | after R1 |
| `mail.compose.defaultAccountId` | string, or null for the primary account | null | Your account | R2 |
| `mail.reading.receipts` (planned as `mail.handling.readReceiptResponse`) | enum: `ask`, `always`, `never` | `ask` | Reading | **today** built |
| `mail.reading.order` | enum: `newestFirst`, `oldestFirst` | `newestFirst` | Reading | **today** built |
| `mail.reading.emptiesTrash` | bool | `false` | Clean-up | **today** built: signing out empties the trash of every own mailbox and waits 20 seconds at most |
| `mail.compose.signatures` | at most 50 entries: `accountId`, `forNew`, `forReply` (ids of signatures, or nothing for none) | empty: no account has one (section 10) | Compose | **today** built |
| `mail.compose.font` | enum: empty, `sans`, `serif`, `mono` | empty: what the recipient's program uses | Compose | **today** built |
| `mail.compose.fontSize` | int: 0, 9, 10, 11, 12, 14, 16, 18 (points) | 0: as above | Compose | **today** built |
| `mail.compose.defaultReply` | `reply` \| `replyAll` | `reply`: which answer stands first on a message and has the key R | Compose | **today** built |

On mailcow the From row is always visible. With `showFrom` off it is hidden and appears by itself where ui-03, section 5, says so.

### 5.5 Calendar (R1.2)

**Today** all of R1.2 exist under these names but `calendar.defaultCalendarId`, which is a mark of the calendar (`../architecture/09-calendar-and-contacts.md` 11.3), and `calendar.showWeekNumbers` exists too. No reminder is -1.

| Key | Type and values | Default | Page | From |
|---|---|---|---|---|
| `calendar.firstDayOfWeek` | enum: `auto`, `monday` to `sunday` | `auto`: by language region | View | R1.2 |
| `calendar.workDays` | array of weekday names, at least one | Monday to Friday | View | R1.2 |
| `calendar.workingHours.start`, `calendar.workingHours.end` | string `HH:mm`, wall clock in the display zone, end after start | `08:00`, `17:00` | View | R1.2 |
| `calendar.hoursByDay` | list of day, start and end, one for each day at most; end after start | empty: the usual hours every day | View | **today** built |
| `calendar.secondTimeZone` | IANA id, or an empty text | empty | View | **today** built |
| `calendar.defaultDurationMinutes` | `15` \| `30` \| `45` \| `60` \| `90` \| `120` | `30` | Events | **today** built |
| `calendar.shorten` | `none` \| `endEarly` \| `startLate` | `none` | Events | **today** built |
| `calendar.shortenShort`, `calendar.shortenLong` | minutes: `5`, `8`, `10`, `15` for events of less than an hour; `5`, `10`, `15`, `20`, `30` for longer ones | `5`, `10` | Events | **today** built |
| `calendar.deletesInvitations` | bool | `false`: an invitation in the mail goes to the trash once it is answered and the organiser knows | Events | **today** built |
| `calendar.timeScaleMinutes` | int: 60, 30, 15, 10, 6, 5 | 30 | View; calendar View tab | R1.2 |
| `calendar.meetingUrl` | address, at most 500 signs; `{id}` becomes a new name each time | empty: what the operator offers | Calendar | **today** built |
| `appearance.messageZoom` | int: 100, 115, 130, 150 | 100 | Appearance | **today** built |
| `general.noticeSound` | bool | `false` | Notifications | **today** built |
| `general.startPage` | `mail` \| `calendar` \| `people` \| `tasks` | `mail`: what the bare address of cowlook opens; every other address leads where it says | Appearance | **today** built |
| `general.keyScheme` | `outlook` \| `gmail` | `outlook`: whose single keys the mail page knows | Keyboard | **today** built |
| `general.peopleOrder` | `lastName` \| `firstName` | `lastName`: which name lists of contacts and their letters go by; chosen in the head of the list | – | **today** built |
| `mail.folders.colours` | list of folder and colour, at most 200 | empty | menu of a folder | **today** built |
| `mail.folders.people` | list of address and name, at most 50 | empty | card of a contact; menu of the entry in the folders | **today** built |
| `viewState.mail.orders` | list of folder, order and direction, at most 100 | empty | the sort menu | **today** built |
| `calendar.defaultReminderMinutes` | int or null for none: 0, 5, 10, 15, 30, 60, 120, 720, 1440, 10080 | 15 | Events and invitations | R1.2 |
| `calendar.defaultCalendarId` | string, or null for the default calendar of the primary account | null | Events and invitations | R1.2 |
| `calendar.showDeclined` | bool | `false` | Events and invitations | R1.2 |
| `calendar.showWeekNumbers`, `calendar.firstWeekOfYear`, `calendar.timeZoneLabel`, `calendar.additionalTimeZones` | bool; enum; string; array of at most 2 | `false`, `auto`, empty, empty | View | after R1 |
| `calendar.defaultDurationMinutes`, `calendar.shortenEvents` | int 15 to 480; object `{ mode, shortMinutes, longMinutes }` | 30; off | Events and invitations | after R1 |

The reminder default of 15 minutes is documented by Microsoft (R12 §2.5). Working hours of 08:00 to 17:00 and the 30-minute scale are assumed Outlook defaults (unverified).

### 5.6 Roaming view state without a settings page

**Today** `viewState.calendar.view`, `viewState.calendar.dayCount`, `viewState.calendar.isSplit` (bool, `false`; `ui-05` 4.1), `viewState.calendar.webCalendarNoticeSeen`, `viewState.mail.moveTargets` (up to five folder ids, 6.8 of `ui-02`) and `viewState.mail.showsAgenda` (bool, `false`; the agenda beside mail) exist. Whether the pane of the calendar is open is forgotten with the tab.

These keys are written by the modules, not by settings pages, over the same update path. Their meaning is owned by `ui-02` (14.2) and `ui-05` (4.2).

| Key | Type and values | Default | From |
|---|---|---|---|
| `viewState.mail.collapsedSections` | array of section ids | empty | R1.0 |
| `viewState.mail.expandedFolderIds` | array of folder ids, at most 500 | empty | R1.0 |
| `viewState.mail.favorites` | ordered array of `{ kind, id }`, at most 100 | the default favourites of the back end's profile | R1.0 |
| `viewState.mail.pinnedCollapsed` | bool | `false` | R1.0 |
| `viewState.calendar.view` | enum: `day`, `workWeek`, `week`, `month`, `agenda` | `week` | R1.2 |
| `viewState.calendar.dayCount` | int, 1 to 7 | 1 | R1.2 |
| `viewState.calendar.leftPaneVisible` | bool | `true` | R1.2 |
| `viewState.calendar.webCalendarNoticeSeen` | bool | `false` | R1.2 (`ui-05`, 11.7) |
| `viewState.mail.sortByFolder`, `viewState.mail.recentMoveTargets`, `viewState.calendar.leftPaneWidth`, `viewState.calendar.dayPaneVisible`, `viewState.calendar.lastUsedCalendarId` | map; map; int; bool; string | | after R1 |

Message-list filters and the per-message switch of D-113 are session state and are not stored. Which calendars are visible belongs to the calendar (5.7).

### 5.7 What is not in the document

| Data | Scope | Section |
|---|---|---|
| Identities, the default flag, signature references, remembered sender addresses | account | 9 |
| Signatures. **Today** the account's default signatures are in the document (`mail.compose.signatures`) | account (D-66) | 10 |
| Rules, the switch of the previous script, automatic reply, forwarding | account | 8, 11 |
| Allowed senders of remote images | principal | 12.2 |
| Colour, order and visibility of calendars; custom order of folders | calendar, folder | `ui-05`, `ui-02` |

### 5.8 Initial values

A new principal starts with the defaults above. The active filter script keeps running (8.9). **Today** signatures and filters made in SOGo are taken over when somebody asks for it (8.9a).

## 6. Page notes

The tables of section 5 define the controls. This section adds only what they do not express.

### 6.1 General

**Today** another language applies at once, without a reload, because both catalogues are in the client. The page has the language, the form of dates and times and the time zone. Another zone loads the page anew, because everything on the screen was worked out in the old one. The page for the keyboard shows every key and has the switch for single keys.

**Language and time.** The language select lists "Use the browser's language" and the shipped languages. Saving another language shows the strip "Reload to apply the new language" with **Reload now** and **Later**, because the server sets the culture at start. The date and time format controls show today's date and the current time as examples. The time-zone picker is a cowlook component that searches by city, zone id and offset and shows the current time in the chosen zone.

**Appearance.** Three choice cards: Light, Dark, Use system setting (reference: R11 §2.7). How the stored theme is applied at start-up, on Save and after a change in another session is specified in `../architecture/11-client-architecture.md` and `ui-01`. The switch "Show all messages on a light background in dark mode" (`appearance.lightReadingPane`) is disabled with an explanation unless the effective theme is dark. Without it, messages without colours of their own are dark and all others appear as a light card (D-113). Forced-colours and reduced-motion preferences are taken from the system.

**Today** the page has three switches: the notice of new mail inside of cowlook, the window of reminders, and notifications of the browser, which ask for the browser's permission. The last come only while the tab is not in front, three at a time.

**Notifications.** R1.0: one switch, "Show a message when new mail arrives" (`notifications.mail.inApp`); content and timing: `ui-02`. R1.2: a radio group for calendar reminders, "in the reminder window" or "none". The page states that notifications appear only while cowlook is open in a tab (Q22). Desktop notifications, which need the browser's permission, are after R1.

**Keyboard shortcuts.** One switch, "Single-key shortcuts" (`web` or `off`), and a link to the shortcut overlay, which is generated from the command registry (D-37). Keys with Ctrl, Alt or function keys and the keys inside lists and grids work in both positions.

### 6.2 Mail

**Message list.** Two sections: "Layout" (density, leading element, preview lines, sender or subject first) as choice cards with schematic pictures drawn for cowlook, and "Conversations" (grouped or single messages).

**Reading.** Position as three choice cards (right, bottom, hidden; hidden opens a message in place of the list); what happens after moving or deleting; "Mark as read" with four radio options: when I select another message (`onSelectionChange`), as soon as I open it (`afterDelay` with 0 seconds), after N seconds (`afterDelay` with 1 to 30), never.

**Compose.** "Fields" (show From, always show Bcc), "Format" (HTML or plain text) and "Undo send" (Off, 5, 10, 20, 30 seconds). The page says that a message leaves after the interval even if the browser is closed (D-105).

**Folder pane (after R1).** Order of the user's folders ("A to Z" or "My order"); R2 adds "Show all accounts in one view".

**Clean-up and Subscriptions (today, `ui-02` 8.15).** Two pages. "Clean-up": what the server clears away once a day, each entry with folder, sender, kind, last time and number of messages, and Delete; below it a form with a folder and an age. "Subscriptions": the senders of newsletters of one mailbox. Whoever has several mailboxes chooses one on both pages.

**Signing and encryption (today, `ui-02` 9.11).** Two lists. "Your keys": name, addresses, kind, algorithm, issuer, end and fingerprint; Lock or Unlock…, Save as a file… (asks for the passphrase once more), Delete with a question. "Add a key from a file…" takes `.p12` files and exported OpenPGP keys and asks for the password of the file and for a passphrase of at least 8 characters, twice. "Make an OpenPGP key…" makes one for three years. "Save public key" writes the half that anybody may have. "Sign new messages and answers" (`mail.compose.signByDefault`, off) and "Hide the subject of encrypted messages" (`mail.compose.hidesSubject`, on) appear with the first own key. "Let everybody find this key by …" puts the public half of an OpenPGP key into the key directory of the server (`architecture/10-security.md`, 7.5); it is there only if the operator has switched the directory on and the key names a mailbox of the person. "Keys of other people": the same without the secret half, a tick for "I have compared the fingerprint", and "Look for a key by address…", which asks the domain of the address. An unlocked key stays open for this session until signing out or until it was not used for an hour.

### 6.3 Calendar (R1.2)

**View.** First day of the week; work-week days as seven toggle buttons; working hours as two time inputs that accept typed values in 15-minute steps; time scale; the display time zone (the same key as on Language and time). Working hours are a cowlook setting and are not written to SOGo.

**Events and invitations.** Default reminder; default calendar for new events (a select over all calendars the principal can edit); show declined events.

## 7. Quick toggles on the View tab

**Today** there is no View tab but a menu "View" at the end of the command bar of mail, with the reading pane, the density, the preview and synchronise now. Conversations are switched in the menu for the order of the list, light and dark in the account menu, the options of the calendar in a menu of its command bar, everything else in the dialog.

The View tab is composed in `ui-02` (calendar: `ui-05`). This table binds each of its setting commands to a key and to the settings page that shows the same value.

| View tab control | Key | Settings page | From |
|---|---|---|---|
| Messages > Conversations: grouped or individual messages | `mail.conversation.mode` | Message list | R1.0 |
| Messages > Message preview: off, 1 line, 2 lines | `mail.list.previewLines` | Message list | R1.0 |
| Density: roomy, cozy, compact | `mail.list.density` | Message list | R1.0 |
| Layout > Reading pane: right, bottom, hide | `mail.readingPane.position` | Reading | R1.0 |
| Layout > Reading pane > Resize; dragging a splitter | `layout.*` sizes | none | R1.0 |
| Folder pane: show or hide (also the hamburger); Show Favorites | `layout.folderPane.visible`; `mail.folderPane.showFavorites` | none | R1.0 |
| Light reading pane (enabled in dark mode only) | `appearance.lightReadingPane` | Appearance | R1.0 |
| View settings | opens `mail.messageList` | | R1.0 |
| Calendar: Day, Work week, Week, Month, Agenda | `viewState.calendar.view`, `viewState.calendar.dayCount` | none | R1.2 |
| Calendar: Time scale; Calendar settings | `calendar.timeScaleMinutes`; opens `calendar.view` | Calendar > View | R1.2 |
| Newest on top; sort folders; zoom; all accounts | the keys marked so in 5.3 | | after R1, R2 |

1. A quick toggle and its settings page read and write the same key in the same store.
2. A quick toggle applies at once and is persisted without Save. The client collects changes for 500 ms, sends one partial update and flushes pending changes when the page is hidden. Splitter sizes are persisted when the drag ends.
3. If persisting fails, the value stays in effect for the session, a toast says that view settings could not be saved, and the client retries with back-off. A later answer from the server replaces only keys the user did not change locally.
4. Changes made in another session arrive through the event stream and apply live.

## 8. Rules (R1.1)

Page `mail.rules`, class B, per account (REQ-UI-03, D-109). Outlook reference: R07 §2.1 and R11 §2.7. The rule model, the script and the take-over are owned by 08.

**Today** the page and the editor work as described here, with the differences marked below. Checked by hand in Chromium in both themes and at phone width, in Firefox and WebKit in parts; an accessibility scan is missing.

### 8.1 Page states

| State (08, 2.2) | What the page shows |
|---|---|
| Loading | skeleton rows; stored rules with `aria-busy` until the fresh read returns |
| `empty`, or `managed` without rules | "No rules yet", a sentence on what rules do, **Add new rule**. The first save, here or on a page of section 11, creates and activates the script |
| `managed` | the list of 8.2 and, if there is one, the previous filters (8.8) |
| `foreignActive` | the explanation of 8.9 with the text of the active script |
| `managedInactive` | cowlook's rules, read-only, under a bar that they are not active (8.9) |
| `modifiedExternally` | the text of the script under the bar "Another program has changed cowlook's filter script", with **Restore cowlook's rules** (8.10) |
| `unavailable` | the last known list, read-only, with a warning bar and Retry |
| Access denied (`permission-denied`) | "Rules are not available for this mailbox" with a hint for the administrator |

### 8.2 The rule list

Above the list: one sentence ("Rules run on incoming mail in the order shown, from top to bottom"), the link button **Add new rule**, and an overflow menu. While automatic replies or forwarding are on, a chip for each is shown above the list and links to its page, because both run before the rules (08, 6.2). With a mailcow account a note says that the administrator can define further filters in mailcow that cowlook cannot show.

Each rule is one row.

| Element | Behaviour |
|---|---|
| Switch | turns the rule on or off; written at once |
| Name and generated sentence (8.3) | name semibold, sentence below, wrapping |
| Badge | "Needs attention" with the text of the warning (missing folder, target not allowed) |
| Move up, Move down | one position per press; disabled at the ends. Dragging is after R1 |
| Edit | opens the editor (8.4) |
| Duplicate (**today**, not in the first design) | adds a copy below that is switched off |
| Delete | inline confirmation that names the rule |

- Below 640 px of column width the buttons collapse into a "More actions" menu.
- Row actions are optimistic. Every write replaces the rule set as a whole under a version check (D-71). The client sends writes one after another; actions made while a write is in flight are queued, and queued moves collapse into the final order. On failure the list returns to the server's state and the error is shown (8.10, 8.11).
- New rules are appended at the end of the list. **Add new rule** is disabled at the maximum of the capability flags, with an explanation. Above 100 rules the list is virtualised.
- The overflow menu holds "Return to the previous version" (one step; the current version becomes the previous one) and "Stop managing rules here" (8.9).

### 8.3 The generated sentence

Every rule shows a sentence generated on the client from the model. The generator is a pure function in `Cowlook.Text` (D-63; **today** `RuleText` in `Cowlook.Client`) with fixtures in English and German.

- Structure: condition clause, optional exception clause, action clause, optional stop clause.
- Each condition type and each action type has one complete clause as a RESX resource with placeholders. Clauses are never assembled word by word.
- Values are quoted. Several values in one condition are joined with the localised "or"; conditions with "and" (all must match) or "or" (any may match); actions with commas and a final "and".
- Folder ids are resolved to current folder names; a missing folder reads "a folder that no longer exists".
- **Today** more than six values of a condition become the first five and "35 more". The rule for ignored conversations (`ui-02`, 8.15), whose values are ids nobody can read, says "If the message belongs to a conversation you ignore".
- The sentence is also the accessible description of the row.

| Rule | Sentence (English) |
|---|---|
| from news@example.org; subject includes "[list]" or "digest"; except has attachment; mark as read, move to Newsletters; stop | If the message is from news@example.org and the subject includes "[list]" or "digest", unless it has an attachment: mark it as read, move it to "Newsletters" and stop processing more rules. |
| all messages; copy to Archive | For every message: copy it to "Archive". |

### 8.4 The rule editor

The editor is a sub-page of column 3 with a back arrow, the title "New rule" or "Edit rule", and Save and Discard in the footer. It follows Outlook's numbered steps.

| Step | Content | Rules |
|---|---|---|
| 1 Name | text input | required; 1 to 255 characters; no line breaks |
| 2 Conditions | one or more rows: type (grouped menu), value editor, remove; link "Add another condition" | at least one. "Apply to all messages" is exclusive: it removes the other rows and disables adding |
| Match mode | radio: all conditions must match, or any condition may match | shown with two or more conditions and the flag `rules.matchAny`; default all |
| 3 Actions | one or more rows: type (grouped menu), value editor, remove; link "Add another action" | at least one. The server orders the actions (08, 3.4) and returns the result |
| Exceptions | link "Add an exception"; rows like conditions | any matching exception cancels the rule |
| Stop processing more rules | check box, on by default | an info tip explains the effect, also on the previous filters (8.8) |

| Value | Editor |
|---|---|
| addresses | a field for several addresses with the suggestions of ui-03, section 6; a distribution list adds its members; typed addresses are accepted. The page for forwarding has the same field |
| words | multi-value text input; Enter adds a phrase; at most 100 values |
| header | text input for the header name, then words |
| size | number and unit (KB, MB) |
| folder | drop-down tree of the account's folders with a search field (**today** the list of the browser with indented names) |

Client validation mirrors 08, 3.4 and 13.2: name present; every row complete; addresses syntactically valid; size greater than zero; at most one of "Move to", "Delete" and "Mark as junk"; no redirect to an address of the account itself; limits taken from the capability flags.

Saving: client validation; if the rule newly redirects to an address outside the account's own domains, an inline confirmation states the consequence; then the client sends the rule set with its version. New rules receive their id from the server. Success returns to the list with the saved rule in focus. Failures are shown as in 8.10 and 8.11; the editor keeps the working copy.

**Create rule from a message.** Rules > Create rule in the mail module (**today** the menu of a message and the context menu of a row) opens the editor with the condition From (the sender), the action Move to (folder still to be chosen), the name "Messages from *sender name*" and "stop processing" on. In the states other than `empty` and `managed` it opens the Rules page instead.

### 8.5 Conditions: selection for the editor

Groups and labels follow the Outlook list (R07 §2.1). Ids, parameters and semantics are those of 08, 3.2. An entry is shown only when the account's flag `rules.conditions` lists it. "must" means built in R1.1.

| Group | Entry | Id | Value | R1.1 | Notes |
|---|---|---|---|---|---|
| People | From | `from` | addresses | must | |
| People | To | `to` | addresses | must | matches To and Cc |
| My name is | I'm on the To line; on the Cc line; on the To or Cc line; not on the To line; I'm the only recipient | `recipientIsMe` | scope | must | the server knows the account's addresses (08, 6.4) |
| Subject | Subject includes; Subject or body includes | `subject`, `subjectOrBody` | words | must | |
| Keywords | Message body includes; Sender address includes; Recipient address includes | `body`, `senderAddress`, `recipientAddress` | words | must | |
| Keywords | Message header includes | `header` | header name, words | must | the name is required on Sieve |
| Message includes | Has attachment | `hasAttachment` | none | must | an info tip when the capability says `heuristic` |
| Message size | At least; At most | `size` | number, unit | must | |
| All messages | Apply to all messages | `all` | none | must | |
| Marked with; Message includes; Received | Importance; Sensitivity; Type; Flag; Before; After | `importance`, `sensitivity`, `messageType`, `flag`, `received` | select or date | after R1 | |
| Category | Category | `category` | categories | R3 | Graph only |

### 8.6 Actions: selection for the editor

Ids and semantics: 08, 3.3. An entry is shown only when the flag `rules.actions` lists it.

| Group | Entry | Id | Value | R1.1 | Notes |
|---|---|---|---|---|---|
| Organize | Move to; Copy to | `moveToFolder`, `copyToFolder` | folder | must | |
| Organize | Delete | `delete` | none | must | moves to the Trash folder |
| Mark message | Mark as read; Flag | `markAsRead`, `flag` | none | must | |
| Mark message | Categorize | `categorize` | one category | **today** | from the list of the person (12.4); several actions for several. One that is not in the list is shown with its keyword, and the page says under the rule that it is still set but not shown by cowlook |
| Mark message | Mark as junk | `markAsJunk` | none | must | moves to the Junk folder; the spam filter does not learn from it |
| Route | Redirect to | `redirectTo` | addresses | must | limits and allowed domains from the capability; audited. An info tip says that the message is passed on unchanged and stays in the mailbox |
| Organize | Permanently delete; Pin to top | `permanentDelete`, `pin` | none | after R1 | |
| Mark message | Clear flag; Clear categories; Mark with importance | `clearFlag`, `clearCategories`, `markImportance` | | after R1 | |
| Route, Other | Reject with a message; Add keyword; Keep in the Inbox | `reject`, `addKeyword`, `keep` | | after R1 (Q39) | |
| Route | Forward to; Forward as attachment | `forwardTo`, `forwardAsAttachmentTo` | addresses | R3 | Graph only: Sieve cannot compose a new message |
| | Complete flag; Desktop alert, sound | | | omit | no equivalent on the server |

### 8.7 Unsupported entries

The type menus contain only entries the account supports. A rule that contains an entry the account no longer supports, for example after a change of the server, carries the badge "Needs attention"; in the editor that row is read-only, and Save stays disabled until it is removed. A rule with `state.editable` false (R3) carries the badge "Read-only".

### 8.8 The previous filters

If another program's script was active when cowlook took over, it keeps running after cowlook's rules (08, 6.5). It appears as one block below the rule list.

- Title "Filters from *script name*", a switch **Keep running** and the sentence "These filters were made with another program. They run after the rules above, for every message no rule has stopped."
- Expanding the block shows the script's text in a read-only monospace box with a copy button, rendered as plain text. The text is read from the server each time, so changes made in SOGo appear.
- If the script contains an automatic reply or a redirect (08, 10.2), a line says so and links to the page concerned.
- Switching off asks for confirmation: "Filters, automatic reply and forwarding of this script stop working. The script stays on the server." With SOGo it adds: "This includes an out-of-office message set on a phone." Switching on again is possible at any time, unless both would send automatic replies (11.1).
- If the script is missing on the server, the block says so; it runs again if SOGo writes it again.

There is no editor for script text. **Today** the block of SOGo's filters has the button **Turn SOGo's filters into rules…** (8.9a); filters of other programs are not converted (D-109).

### 8.9 Taking over, inactive rules, going back

cowlook activates its own script only after the user confirmed, or when no script was active (D-72, Q18).

**State `foreignActive`.** The page shows the bar "This mailbox already has filters made with another program (script *name*). They keep running. To add rules here, cowlook has to become the active filter program." with the button **Set up rules here**, and below it the text of the script. Nothing is written before the user confirms. The pages of section 11 show the same bar.

**Set up rules here** opens a sub-page:

1. What happens: "Your existing filters keep running, after the rules you make here. Messages that one of your new rules stops do not reach them. Messages marked as spam no longer reach them."
2. The choice **Keep running my existing filters** (preselected) or **Switch them off**.
3. On a mailcow account: "An out-of-office message set in SOGo or on a phone works as long as the existing filters keep running." If the active script is not SOGo's, instead: "An out-of-office message set in SOGo or on a phone has no effect." (Q37; G7 confirms the first sentence before it is shown to anybody)
4. **Set up** and **Cancel**. On success the page changes to `managed`, and the rule or setting the user had begun is still there. On failure nothing is activated and the error is shown as in 8.11. If the script changed after it was shown, it is loaded again.

**State `managedInactive`.** Another program activated its own script or switched all scripts off; SOGo can do so when a user saves filters there and confirms SOGo's prompt (02, 5.2). The bar reads "Another program has taken over the filters of this mailbox. Your cowlook rules are kept but are not active." with **Activate again**. If the script that is active now is not the one already listed under 8.8, the sub-page above appears first. The server detects this at sign-in, before every write and periodically, so the mail module shows its banner "Your rules are not running" (ui-02, 10.4) without the page being open.

**Going back.** "Stop managing rules here" in the overflow menu makes the former script the active one again after a confirmation (08, 10.3). cowlook's rules are kept and can be activated again. The entry is shown only while a former script exists.

### 8.9a Taking over from SOGo (**today**)

One dialog for filters, automatic reply, forwarding and signatures. It opens with **Turn SOGo's filters into rules…** on the Rules page, in the states `foreignActive` and `managedInactive` if the active script is SOGo's, and in the block of 8.8, and with **Take over from SOGo…** on the page Compose and reply, which is there for every mailcow account. What is converted and how is in 08, 10.5; where it comes from in 02, 5.3a.

1. **It first shows what becomes of everything**, and changes nothing. Each filter has its name and the sentence of its rule, as in the list of rules. Below are the differences, for example "SOGo threw these messages away at once. Here they go to Deleted Items." A label becomes the category with the same keyword; if there is none, the dialog shows the keyword and says so. What cannot be taken over is marked with the reason and the text it is about. "Switched off" and "Already taken over" stand behind the name.
2. One box takes all filters, reply and forwarding over and switches SOGo's off, because half of them would leave two programs at work. If something cannot come along, a line says how many entries end with it. Signatures are chosen one by one, all of them at first.
3. **Without SOGo's settings** there are only the filters of the script. Below them the dialog explains how to bring the settings: a link to SOGo's page, and a field for the saved file or the copied text. It says that the text can hold passwords and that the browser leaves them out, and it empties the field at once.
4. **Take over** ends with a list of what was added, and that SOGo's filters are off. If the filters have changed in the meantime, the dialog shows them anew with a sentence, and nothing was done.
5. Escape and **Cancel** close it, except while it takes over. At 360 pixels it takes the whole height and scrolls.

### 8.10 When the rules changed elsewhere

Every write is checked against the version of the rule set the client last saw (D-71). A refused write carries the fresh rule set (**today** its version; the client then reads the set).

| Situation | Behaviour |
|---|---|
| The rule set differs at opening, or the event stream says it changed while the list is shown | silent reload that keeps the scroll position and the focus; no message unless an editor is open |
| A row action is refused as a conflict | if the fresh set already shows the wanted state, nothing is said. Else the list is replaced and a bar says "The rules were changed elsewhere. The list is up to date; your last change was not applied." |
| An editor save is refused, and the edited rule is unchanged on the server or is new | the editor stays open; bar "Other rules changed while you were editing" with **Save now**, which retries against the new version |
| An editor save is refused, and the edited rule itself was changed or deleted elsewhere | bar with **Save my version** and **Discard** |
| Another program changed the text of cowlook's script (`modifiedExternally`) | the text is shown read-only. **Restore cowlook's rules** writes cowlook's last version again after a confirmation that the changes of the other program are lost; that text can still be copied. Until then the pages of section 11 are read-only as well |
| Another script became active, or cowlook's was switched off | 8.9 |

### 8.11 Server validation errors

| Problem code (05, 3.10) | Display |
|---|---|
| `validation-failed`, with item and field pointer | field message in the editor row; for row actions a bar that names the rule. A target folder that no longer exists is such an entry ("This folder no longer exists") |
| `unsupported-by-account` | the entries are marked as in 8.7 |
| `rules-script-rejected`, with item, line and the server's text | bar "The mail server did not accept the rules" with the server's text verbatim in a plain-text box marked `translate="no"`. If a rule can be named, it is linked. The active script is unchanged |
| `policy-violation` | message at the address field with the allowed domains |
| `limit-exceeded`, `over-quota` | bar with the limit that was exceeded |
| `state-mismatch`, `rules-foreign-script` | 8.10, 8.9 |
| `provider-unreachable`, `permission-denied` | 8.1 |

Text that comes from a server is never interpreted as markup (D-45).

### 8.12 Run now (after R1)

**Today** "Run on existing mail…" in the menu of a rule opens a panel below it (`RuleRunPanel`): a folder, the inbox at first; how many of its messages the rule applies to; "Run", then the progress with "Stop", then what was done. It says when the rule would do nothing there, when a folder is still being read, and that existing mail is never sent on (08, section 12). Shared folders and the trash are not offered. There is no undo.

## 9. Identities

**Today** senders and signatures are parts of the page for compose. It lists the mailbox and the addresses the person added, each with name, one reply address, the two signatures and "Use as default". A new address is checked by the mail server
before it is stored; without an answer it is stored. The list "Addresses the mail server lists for you" holds the grants of 9.1; an entry, also a pattern such as `*@example.org`, gets a name, a reply address,
signatures and a Sent folder of its own there, and can be hidden from the From field. A question comes before one is deleted. The last clear answer of the mail server is kept with each sender (9.4). Addresses that were typed and used stand in a list of their own, where each can be kept as a sender or removed.

Page `accounts.identities`, class B, per account, R1.0 (REQ-ID-01, REQ-ID-02, D-21). Model and validation: 07. The page customises and reviews; it is not a precondition for sending: identities for the exact addresses the server lists exist without user set-up, and any other address can be typed in the From field of the compose window, where the mail server decides.

### 9.1 Page layout

**Section "Addresses you may send from"**: the sender grants known to the server, read-only.

| Column | Content |
|---|---|
| Address or pattern | an exact address; "Any address at example.org" for a whole-domain grant; "Any address" for an any-address grant |
| Source | Mailbox, Alias, Shared alias, Alias domain, Granted by the administrator, Catch-all |
| Action | **Add identity** on exact grants that are hidden by default and on whole-domain and any-address grants |

- Under a whole-domain or any-address grant a note says: "You can type any address this covers in the From field when you write a message. Add a wildcard identity only if such messages need their own name, reply-to, signature or Sent folder."
- A note says: "This server does not list all your sender permissions. Type any address in the From field, or add it below; the mail server decides whether you may use it."

**Section "Identities"**: a list with the default identity first.

- Row: display name; address or pattern; the badges Default, Wildcard and Hidden; the verification state (9.4); signature names; reply-to.
- Row actions: set as default (radio button), Edit, Delete. Changing the order is after R1.
- **Add identity** is shown when the flag `send.userDefinedIdentities` is set.
- Identities the server created from exact grants have a locked address and can be hidden, not deleted. The identity of the mailbox's own address cannot be hidden while it is the default.
- Delete asks for inline confirmation. Deleting the default identity makes the mailbox's own address the default.

After R1: a section "Recently used addresses" with the remembered addresses of 07, 6.5 (in R1 they are managed in the From list of the compose window), a button that refreshes the grants, and a list of further addresses of the mailbox for rules and automatic replies (08, 6.4).

### 9.2 The identity editor

A sub-page with Save and Discard.

| Field | Specification |
|---|---|
| Display name | text, at most 128 characters, no line breaks, no `<` or `>`; default: the display name of the mailbox; read-only when `send.displayNameLocked` is set |
| Address | read-only for identities from exact grants. For a new identity: an address input that completes the domains of known whole-domain grants and accepts any other address for checking |
| Wildcard identity | the check box "Applies to every address of this pattern", shown when the flag `send.wildcardIdentities` is set. The address field then holds the pattern, `*@example.org` or `*`, and the concrete address is chosen in the compose window |
| Reply-to | none to five addresses |
| Signature for new messages; signature for replies and forwards | two selects (D-66): "Account default" (initial value) or a signature of the account (section 10) |
| Sent folder | folder picker in the account; default: the account's Sent folder (D-19) |
| Show in the From list | switch, on by default; aliases the administrator hid for SOGo start switched off |
| Default | check box "Use for new messages"; disabled for wildcard identities, which have no concrete address |

Notes in the editor: for a wildcard identity from R1.2 on, "Wildcard identities cannot be used as meeting organiser" (D-21); for a domain the server does not host, "Mail from this domain may be rejected by recipients"; for an address with a plus sign, "The mail server may refuse addresses with a plus sign" (D-83).

Saving:

1. The client checks only the syntax. It never refuses an address because no known grant covers it.
2. The server validates (07, 6.1); for an address or pattern no known grant covers, it asks the mail server through the SMTP dry run of D-21.
3. The answer decides:

| Answer of the mail server | Result |
|---|---|
| accepted | saved as "Verified" |
| refused | nothing is saved; the field shows the error of 9.5 |
| no clear answer (unreachable, or the checks are used up) | saved as "Not verified", with the note "The mail server could not be asked. It will be asked again when you first use this address." The identity can be chosen in the compose window at once |

### 9.3 Default identity and reply behaviour

- There is exactly one default identity per account; a wildcard, hidden or denied identity cannot be it (07, 6.6). Changing it is written at once.
- The section "When I reply" has two options bound to `mail.compose.alwaysUseDefaultIdentity`: "Reply from the address the message was sent to" (default; 07, section 7) and "Always reply from my default identity".
- A footer line states that messages sent from an address other than the mailbox's own are recorded in the server's audit log (D-21, D-53).

### 9.4 Verification state

**Today** a sender that works has no mark. "not verified" and "not permitted" stand beside its name, with "Ask the mail server" and its answer. What mailcow lists is confirmed without a question; otherwise the last clear answer counts, from adding it, from a check in a message or from sending. A sender that was refused is not offered in messages any more, but can still be typed.

| State (07, section 11) | Label and icon | Meaning | Actions |
|---|---|---|---|
| `confirmed` | "Verified", check mark | the listing, a check or a real send confirmed it | none |
| `unknown` | "Not verified", question mark | saved without a clear answer of the mail server; it is checked again at the first use | Check now |
| `denied`, or no longer covered by a grant | "Not permitted", error | the server refused at a check or at a send, or the grant is gone | Check again, Delete |
| `rewritten` (R3) | "Sender is replaced", warning | the server sends with a different address | Details |

A denied identity stays in the list, is not offered in the compose window (ui-03) and shows the mail server's reply text when there is one. For a wildcard identity the state is that of the pattern.

### 9.5 Errors

| Case | Where and what |
|---|---|
| Refused by the mail server while saving | field: "The mail server does not permit you to send from this address." with the server's reply under "Details"; nothing is saved |
| Address already used by an identity of the account; invalid reply-to | field |
| No clear answer while saving | no error: saved as "Not verified" (9.2) |
| "Check now" not possible | bar with the wait time or Retry; the state does not change |

## 10. Signatures

**Today** the library, the editor and the choice for each sender exist; there is no limit of their number. Below the library two selects name the signatures of the account, for new messages and for replies and forwards. They count for every address without a choice of its own, and at a sender the first choice is "Account default" with what that is right now, then "No signature", then the library. The question before a signature is deleted names the senders who lose it, and says so if it is the one of the account. Templates stand in the same library with a mark (`ui-03`, 8.7) and have a page of their own (12.10). Both can have pictures, from a file, pasted or dropped: PNG, JPEG, GIF or WebP with at most 512 KB each, because they leave with every message (08, row 212). They can be written as HTML (`ui-03`, 8.10).

Page `accounts.signatures`, per account (D-66), class B with a staged editor, R1.0 (REQ-IMP-06).

- Each account has a library of signatures. Two selects at the top, "For new messages" and "For replies and forwards", name the account's defaults (or None); they apply to every identity that names no signature of its own (9.2; 07, 6.7).
- List row: name, the first line as plain text, "Used by" with "Account default" and identity names, Edit, Delete. Above the list: **Add signature**.
- Editor: name (1 to 64 characters, unique in the account) and the body in the compose editor component with a reduced tool bar: bold, italic, underline, font, size, colour, link, list; *should:* inline image. A plain-text version for plain-text messages is derived automatically. The editor works in light colours only (D-34). Its behaviour depends on G11.
- Stored HTML passes the same sanitiser as incoming mail (D-34). Outside the editor, signature markup is shown only as plain text or inside the sandboxed frame (D-45).
- Limits: 32 KiB of HTML per signature after sanitising, 20 signatures per account, 100 KiB per inline image.
- Deleting a signature that is in use asks for confirmation and names the identities that lose it.

## 11. Automatic replies and forwarding (R1.1)

Both pages are per account and class A (D-77). On Sieve accounts they write parts of the script that also holds the rules; fields and limits are specified in 08, section 11.

### 11.1 Automatic replies

Page `accounts.autoReply`. Reference: R11 §2.7.

| Field | Control | Rules |
|---|---|---|
| Automatic replies on | switch | off by default |
| Send replies only during a period | check box with start and end, each a date and a time in the display zone; one of the two may stay empty | end after start, and in the future when switching on; needs the flag `autoReply.schedule` |
| Message | **today** the editor of messages, or multi-line plain text | required when on; at most 64 KiB, and as much for its HTML. "With formatting" above it switches between the two, for both texts at once. A reply stored as plain text stays that; a first one begins with the format chosen for new messages. Pictures are not possible, and the page says so when somebody adds one |
| Subject | optional text, at most 255 characters | empty means the mail server's default, "Auto: " and the original subject |
| Reply to each sender at most every N days | select: 1, 2, 3, 5, 7, 14, 30 | default 7 |
| Senders outside my organisation | radio: the same message, a different message (second text field), no reply | needs the flag `autoReply.externalMessage`; "my organisation" is the domains of the account's own addresses. "Contacts only" exists only on Graph (R3) |

- A status line derived by the server reads Off, Scheduled from a date, Active until a date, or Ended on a date. After the period has ended the line offers **Turn off**.
- **Today** "Also put this time into my calendar" creates an event "Out of office" with the period in the default calendar and shows the time as out of office. It is offered for the own mailbox with both a start and an end, is done once with that save, and the event does not follow later changes of the reply.
- One sentence explains who gets a reply: people who wrote to one of the user's addresses in To or Cc, never mailing lists or automatic messages.
- **Two automatic replies.** If the previous filters are switched on and contain an automatic reply, saving with the switch on is refused (08, 10.4). The page then says "Your previous filters also contain an automatic reply. Only one can be active." with **Switch off the previous filters and turn this reply on** and **Cancel**. One write does both.
- While cowlook's reply is on, the page says: "Do not also set an out-of-office message in SOGo or on a phone. The mail server then sends neither, and your rules stop working." If the server finds that this has happened (warning `two-replies`), this page and the Rules page show it with the choice which of the two to keep, and the mail module shows a banner that leads here.
- While cowlook's reply is off and the previous filters contain one, the page says "Your previous filters contain an automatic reply. It is changed in the program that made it." with a link to 8.8.

### 11.2 Forwarding

Page `mail.forwarding`. Reference: R11 §2.7.

| Field | Control | Rules |
|---|---|---|
| Enable forwarding | switch | off by default (Q19) |
| Forward my mail to | address input, up to `forwarding.maxAddresses` | valid syntax; not an address of the account itself; within `forwarding.allowedDomains` when the operator restricts them |
| Keep a copy of forwarded messages | check box, on by default | when off, the page states that forwarded messages leave the mailbox and reach neither the rules nor the previous filters; automatic replies are still sent (08, 11.2; G7) |

- Saving a forward to an address outside the account's domains asks for inline confirmation. The server writes the change to the audit log (D-53).
- If a policy forbids the target, the server's answer is shown at the field together with the allowed domains.
- The page states that messages the mail server marked as spam are not forwarded (G7).
- If the previous filters are switched on and contain a redirect, a notice says that both apply, with a link to 8.8.
- On Graph accounts the page is not shown; forwarding exists there only as a rule (08, 11.4).

### 11.3 Shared behaviour

- Automatic replies and forwarding each have a version of their own, so a changed rule does not invalidate an open form. A save refused because the same settings changed shows the bar "These settings were changed elsewhere" with **Load current** and **Overwrite**.
- In the states `foreignActive`, `managedInactive`, `modifiedExternally` and `unavailable` the pages are read-only and show the bar of 8.1 or 8.9. Script errors are shown as in 8.11.

## 12. Junk email, remote images, accounts, categories

### 12.1 Blocked and safe senders (after R1)

**Today** "Block sender" on a message exists. It is no list of its own but one rule that grows (`ui-02`, 8.15), so it is seen, changed and switched off on the page for rules.

Not in R1 (D-114, Q40). The Junk command of the mail module and a link in "Your account" lead to mailcow's spam filter page with its own allow and deny lists (section 13). Later a page `mail.junk` with two lists follows the design in 08, 11.3.

### 12.2 Remote images and allowed senders

Page `general.privacy`, class B, per principal, R1.0 (D-46, D-112). **Today** the list is a part of the page for reading. An address can be typed in, each entry can be removed, and from two on all of them after a question. There is no undo.

- A text explains the policy: images and other remote content are blocked until the user allows them for a message or a sender; they are loaded through the server, so that the sender learns neither address nor browser of the reader.
- The list "Senders whose images are always shown" holds addresses added by the action "Always show images from this address" in the reading pane (ui-02) or typed here. It applies to the exact From address, without a condition on authentication results. Each entry is removed at once, with an undo toast; "Remove all" asks for confirmation. The list is windowed above 100 entries and capped at `limits.maxTrustedSenders` (1,000). If the operator switched remote content off (feature `remoteContent`), the page says so instead.
- There is no option "always load remote content" (Q13). Whole domains and a switch "Never load" are after R1.

### 12.3 Your account

Page `accounts.overview`, class C, R1.0.

A card with the mailbox address; the display name of the back end; connection state and progress of the first synchronisation; a quota bar when the server reports a quota; shared mailboxes visible through the shared namespace; the links of section 13. No control adds, edits or removes a server or an account (REQ-AUTH-03, D-12).

**Other mailboxes** (**today**, WP-504). Shown if the operator offers a server (12, 4.5a) or a mailbox was added before. Each added mailbox has a line with its address, the name of the server or what is wrong, "Password…" and "Remove", which asks first and says what is deleted here and that the mailbox itself stays. "Add a mailbox" opens a form with server (a list box if there are several), a line that says whether calendars, task lists and contacts come along or mail only, address, password and a user name for servers that want another one. The form says that the password is stored encrypted on this server and recommends an app password. The password is tried before it is stored; every refusal says what to do.

**Where you are signed in** (**today**, WP-106). One line for every browser with a running session, this one first and marked "This browser": browser and system in plain words ("Firefox on Windows", or "Unknown browser"), since when, last used, and "Shared computer" if that was ticked. No address is shown (10, 11.4). Every other line has "Sign out", which works at once and without a question, because signing in again undoes it. A line below says that it is done, and gets the focus.

**Sign out everywhere.** A button that ends all cowlook sessions of the mailbox, with inline confirmation (**today** it asks when messages are waiting, with their number: what is due within a day still leaves, the others go back to the drafts). If messages are still waiting to be sent, the confirmation names their number and says that they are sent all the same (D-105). A text says when else sessions end: after 7 days without use, after 30 days at the latest, when the mailbox password is changed in mailcow, and when cowlook's app password is switched off or deleted there (D-99, D-103, D-104); in the last two cases a waiting message goes to Drafts (D-122).

R2 adds linking and unlinking accounts and the default account for new messages. "Synchronise again" is an operator command.

### 12.4 Categories (after R1)

**Today** the page `categories` under Mail lists the person's categories, each with a colour (any) and a name; it adds, renames, recolours and deletes them. The order cannot be changed. Labels of messages stay when a category is deleted, and a rule that sets it goes on (8.6).
**Today** the page `categories` under Mail lists the person's categories, each with a colour (any) and a name; it adds, renames, recolours and deletes them, and a star puts one among the favourites above the folders (`ui-02`, 7.1). The order cannot be changed. Labels of messages stay when a category is deleted.

Not in R1 (D-114). Keywords that other programs set stay untouched. Later a page `accounts.categories` manages names and the 15 colours of D-36.

### 12.5 Storage

The page `storage` under Accounts shows how much of the mailbox is used, as the mail server counts it, with its limit if there is one, and a warning from nine tenths on. Below stand the own folders by size; Deleted Items and Junk Email can be emptied there, which asks first.
The sizes of folders come from the messages cowlook has read, so while the first synchronisation runs they are too small. Folders of other people are left out.

### 12.6 Quarantine

**Today** the page `quarantine` under Accounts shows what the spam filter has held back (`../architecture/02-mailcow-integration.md`, 5.5). It is there only if the operator offers it; then it replaces the links of section 13 to mailcow's own page, and the button in Junk Email opens it.

Each message has its subject, sender, time and reason ("Refused as spam", "A copy is in Junk as well", "Contains a virus"). A click opens it below as text, without pictures and without links that can be clicked; attachments are named only. "Deliver" asks first, because the spam filter learns from it, and is off for a message with a virus. "Delete" removes it at once, "Delete all" asks. The page is for the mailbox of the sign-in, not for added ones.

### 12.6a Temporary addresses

**Today** the page `temporaryAddresses` under Accounts lists the addresses mailcow has made up for the own mailbox (`../architecture/02-mailcow-integration.md`, 5.6), if the operator offers them. Each has what it is for and its end; "Copy address", "New end" (a day, a week, 30 days, a year, or until it is deleted, counted from now) and "Delete", which asks, because the same address never comes back. A form below makes another one.

### 12.6b Spam filter

**Today** the page `protection` under Mail changes what the mail server does before a message arrives (`../architecture/02-mailcow-integration.md`, 5.7), if the operator offers it. Every choice takes effect at once.

- **How strict**: more lenient, as usual, stricter; below stand the points from which a message goes to Junk and from which it is not taken. Numbers from mailcow's own page appear as a fourth choice that can be left but not chosen.
- **Senders**: an address or a domain is always let through or always refused. The list has both, with "Remove"; entries of the administrator have none. A note says that senders can be forged, and that refused mail never arrives, not even in Junk, unlike "Block sender".
- **Messages held back**: how often mailcow writes about them, and about which.
- **Encrypted connections**: for sending and for arriving mail.

"Always let sender through" in the menu of a message puts its sender on the list after a question, and brings a message out of Junk.

### 12.6c Mail from an old mailbox

**Today** the page `mailFetch` under Accounts has mail fetched from a mailbox somewhere else (`../architecture/02-mailcow-integration.md`, 5.9). It is there as soon as the mail server has said that there is something to fetch from. Each entry has the user name, the server, how often, and in words what became of it the last time; "Pause", "Password…", "Remove", which asks and says that everything stays. The form asks for the server, user name, password, into which folders (those of the same names, or one with the name of the server), how old the mail may be, and how often. A note speaks of app passwords, of the hours the first time can take, and of who keeps the password.

### 12.6d DMARC reports

**Today** the page `dmarc` is the last one under Accounts (`../architecture/08-rules-and-mailbox-settings.md`, 12a). Everybody has it, for each of their mailboxes.

- **Before**: what it is for, a field for the address with `dmarc@<own domain>` in it, what happens to a message whose report was read, and "Read the reports". The page then says that the server is looking and shows the numbers by itself.
- **After**: address, number of reports, time of the last look, "Change…" and "Switch off…", which asks and says that the numbers are forgotten and the messages stay.
- **One row of choices** above everything they change: the period (7, 30, 90 or 365 days) and, if there are several, the domain. The former numbers stay, pale, until the next ones are there.
- **Warnings**, the most urgent first, each with a sign, a headline and what to do. Problem, warning and hint differ in sign and edge, and a screen reader hears the word.
- **Four numbers**: messages, passed in per cent, failed, junk or refused. Only all of it is 100 % and only nothing is 0 %.
- **A chart**: one column for a day, or a week in a long period, passed below and failed on top. Blue and orange can be told apart with every kind of colour blindness and do not follow the accent colour. The mouse or the left and right arrow keys show the numbers of a column. Below it the same as a table.
- **Who has sent**: server, what it is, messages, passed, DKIM, SPF, junk or refused; ten, then "Show all".
- **The latest reports**, closed at first. A forged one says so.
- **DNS entry**: whether it is right, what is there now, what should be there and where, with "Copy the entry".

### 12.7 Quick steps

**Today** the page `quickSteps` under Mail lists the quick steps with what each of them does, the key of the first nine, Move up, Move down, Edit and Delete, which asks. The editor has a name (50 characters) and up to eight actions: mark as read or unread, flag or take the flag off, pin or unpin, categorize, copy to a folder, move to a folder, archive, delete, mark as junk. Only one of them can take the message out of its folder; it is stored as the last one, and the editor says so. Answering and forwarding are no actions.

A folder or category that does not exist any more is shown as "?" with a warning, and the step is switched off in the menus until somebody corrects it.

### 12.8 Conditional formatting

**Today** the page `highlights` under Mail gives messages a colour in the list: a pale background, and sender and subject in the same colour, readable in both themes. A condition is a part of the sender's name or address, a part of the subject, "sent only to me" and "marked as important"; everything that is filled in has to be true. Of several that fit, the first in the list counts, so they can be moved up and down. There are eight colours. A row that is open keeps the background of the selection.

The browser decides it from what the list shows anyway, so nothing is asked of the server and nothing is changed at the message. Another program does not see the colours. For a colour that other programs see there are categories.

### 12.9 Customise actions

**Today** the page `actions` under Mail says which commands stand at three places, each with a check box for every command it can have:

| Place | Commands | Without a choice |
|---|---|---|
| On a row of the list, under the pointer or with the focus | read or unread, flag, pin, move, archive, delete | read or unread, flag, archive, delete |
| Command bar | delete, archive, junk, move, read or unread, flag, pin, categorise, quick steps, snooze, sweep | all |
| On an open message, beside Reply, Reply all and Forward | read or unread, delete, forward as attachment, create a task, create an event, open in a window, print | none |

Below them two lists say what a finger does that pushes a row to the left or to the right (`ui-02`): archive, delete, read or unread, flag, pin, move, which asks for the folder, or nothing. Without a choice the left deletes and the right archives.

The order is fixed. Nothing gets lost: what is not in the command bar is behind "More actions" at its end, and a menu chosen there opens in the bar and stays as long as the same message is chosen. The commands on a message are also in its menu. The messages of an open conversation have the same commands as a row, without "Move". One button brings back the usual choice. Outlook has a fourth place, the toolbar of the form, which is not built.

### 12.10 Templates

**Today** the page `templates` under Mail lists the texts of `ui-03`, 8.7, of all mailboxes and edits them with the editor of the form. The menu "Templates" of the form leads there. A new text belongs to the own mailbox and can be used in messages of every mailbox. Signatures have the same editor on the page "Compose and reply". Deleting one of the two asks first, and leaving a page with unsaved changes does as well.

## 13. Links out to the mailcow UI

Some settings of a mailcow mailbox live in mailcow's own interface, and cowlook links to them instead of rebuilding them.

| Setting in mailcow | Link name (05, 5.2) | Target, relative to the mailcow UI | Linked from | From |
|---|---|---|---|---|
| Start page with everything else | `settings` | `/user` | column 1 of the dialog; Your account | R1.0 |
| Password, two-factor authentication, passkeys | `security` | `/user#tab-user-auth` | Your account; search | R1.0 |
| App passwords for phones and other mail programs | `appPasswords` | `/user#AppPasswds` | Your account | R1.0 |
| Spam filter thresholds, allow and deny lists | `spamFilter` | `/user#Spamfilter` | Your account; Junk menu of `ui-02` | R1.0 |
| Quarantine | `quarantine` | `/quarantine` | Your account | R1.0 |
| Aliases and sender permissions; temporary aliases; import jobs; Pushover; device profiles | `aliases`, `temporaryAliases`, `importJobs`, `pushNotifications`, `deviceProfiles` | `/user` with the tab's fragment | the pages concerned | after R1 |
| SOGo's web interface for what cowlook does not have yet (rule 5) | `legacyWebmail` | a long SOGo address (02, 4.4) | Calendar button until R1.2; Your account | R1.0 |

**Today** built, without the links that are after R1: on the page of the account, in the folder Junk Email (spam filter, quarantine) and in the notice of `ui-05`, 11.7, which adds `legacyCalendar`, the calendar of SOGo. The fragments of the tabs were compared with the files of the release on the test server. Without mailcow there are no links. The warning
of rule 5 is missing.

1. The server builds the absolute addresses from the back end's `WebUrl` and delivers them with the account; the paths are constants of the mailcow profile. The client shows a link only if it was delivered.
2. Links open in a new tab with `rel="noopener"`, show the open-in-new-window icon and have the accessible suffix "opens in a new tab". They lead to another host name, and mailcow asks for a sign-in when its own session has ended.
3. The paths and the selection of a tab by URL fragment were read from mailcow's source (commit 2dbcac6) and not executed (G1). The tabs depend on the user's mailcow permissions, which cowlook cannot read; if a tab is missing, the user stays on mailcow's settings page.
4. The text beside the link to app passwords names the entry cowlook created (D-10) and says that switching it off or deleting it signs the user out of cowlook everywhere.
5. SOGo's filter pages cannot be switched off without editing a file that mailcow tracks (D-05). From R1.1 on, while cowlook's rules are active, the link to SOGo therefore carries a warning before its first use in a session: "If SOGo asks whether it should handle everything, answer no. It would switch your cowlook rules off." What cowlook does if it happens anyway is in 8.9.

## 14. Validation and error patterns

| Pattern | Rule |
|---|---|
| When | on leaving a field and on Save; not while typing |
| Where | the message below the control through `FluentField`, with `aria-invalid` and `aria-describedby`. Save moves focus to the first invalid control. With more than one error a summary bar at the top of the page links to each |
| Field errors from the server | problem details (D-28) with entries per field are mapped to controls by key or field pointer; entries that cannot be mapped go to the bar |
| Page-level errors | `FluentMessageBar` at the top of column 3 with title, detail and, when the error is marked retryable, Retry; a "Details" disclosure shows the trace id |
| Text from a back end | replies of the mail server (script check, SMTP probe) are shown verbatim as plain text under the heading "Message from the mail server" |
| Optimistic actions | on failure the row returns to the server's state and a toast names the action that failed |
| Conflicts | settings document: none, the later write of a key wins (3.5). Rules: 8.10. Automatic replies, forwarding: 11.3. Signatures: the item is reloaded and the editor keeps the working copy with **Overwrite** and **Load current** |
| Unreachable back end | stored values read-only and a warning bar; staged edits are kept |
| Throttling | bar with the wait time from the answer |
| Destructive actions | inline confirmation that names the object; an undo toast where the action can be reversed |
| Lifetime of messages | error bars stay until dismissed or resolved; success is a footer text, not a toast |

Common input rules: addresses are checked syntactically on the client and normalised by the server (case, internationalised domains); names reject line breaks and control characters; every limit named in this document is enforced by the server and mirrored by the client.

## 15. Accessibility

The target is WCAG 2.2 AA with full keyboard operation (D-44).

| Part | Requirement |
|---|---|
| Dialog | `role="dialog"` with `aria-modal="true"`, labelled by the title; focus trap; focus returns to the opener on close. Initial focus is the search box, or the page heading when the dialog opens at an address |
| Tab order | search, categories, pages, page content, footer (R11 §2.9) |
| Navigation lists | each a labelled `nav` with a list of buttons and a roving tab index. Up, Down, Home and End move; Enter or Space activates; the active item has `aria-current="page"` |
| Search | `role="search"`; the input is a combobox that controls a listbox of results; the number of results is announced |
| Page | the title is a heading and sections are headings one level below. Every control has a visible label. Radio groups and choice cards are `radiogroup`s labelled by their question; pictures on choice cards are decorative |
| Save and Discard | the footer is a labelled region; "Unsaved changes" and "Settings saved" are announced politely |
| Rule list | a list in which each rule is a group named by the rule name and described by its sentence. The switch has `role="switch"` and a name that contains the rule name. Buttons are named with the rule, for example "Move Newsletters up". After a move, focus stays on the pressed button and the new position is announced ("Newsletters is now rule 2 of 7"); if that button became disabled, focus moves to the opposite one |
| Reordering | up and down buttons; dragging, after R1, is an addition (WCAG 2.5.7) |
| Editors | adding a row moves focus to its first control; removing a row moves focus to the previous row or to the add link; rows are groups named "Condition 2 of 3" |
| Status | verification states and the result of a take-over are announced; nothing is conveyed by colour alone |
| Visual | text contrast 4.5:1; focus ring 2 px in `colorStrokeFocus2`; targets at least 24 by 24 CSS px; forced-colours rules for cards, switches and badges; no motion when reduced motion is requested |
| Timing | error bars do not time out; undo toasts stay at least 5 s |
| Tests | bUnit tests assert roles, names and keyboard handling per component; the end-to-end suite runs an automated accessibility scan on every page in light, dark and forced-colours mode (D-42) |

## 16. Acceptance criteria

"Browser" is the end-to-end suite against the light stack, "component" bUnit, "rig" the mailcow test server.

**R1.0: dialog and settings document**

| # | Criterion | Tested in |
|---|---|---|
| 1 | The dialog opens from every R1.0 entry point of 3.2 at the page named there. Esc and the close button close it and return focus to the opener. | browser |
| 2 | With the keyboard alone a user reaches the search box, both navigation lists, every control of every page, Save and Discard. Focus never leaves the dialog while it is open. | browser |
| 3 | Typing "dark" in the search lists the theme setting, and Enter opens `general.appearance` with the setting marked. A page hidden by a capability flag never appears in results. | component |
| 4 | Changing a control on a class A page shows Save and Discard. Discard restores the stored values. Leaving while dirty shows the guard and loses nothing unless Discard is chosen. A failed save keeps every staged value. | component |
| 5 | With two browsers signed in as the same principal, a setting saved in one, including the theme, is in effect in the other within 5 seconds without a reload. | browser |
| 6 | A new principal receives every key with the default of section 5, and the server holds no explicit value for a key the user never changed, apart from `general.timeZone`. An update with an unknown key or a value out of range is rejected for that key and changes nothing. | server test |
| 7 | In a browser never used before, the stored theme is in effect after sign-in. In system mode the application follows a change of the operating-system setting without a reload (REQ-UI-05). | browser |
| 8 | Each R1.0 key of 5.3 changes the mail screen as `ui-02` specifies once it is saved, and each quick toggle of section 7 changes the key named there: the settings page shows the new value, and it survives a reload and appears in another browser. | browser |
| 9 | A language change takes effect after the offered reload. Every string of every settings page exists in English and German. | browser, build check |

**R1.0: identities, signatures, accounts**

| # | Criterion | Tested in |
|---|---|---|
| 10 | The table of sender grants shows every grant the server reports and offers no way to edit one. | component |
| 11 | A user with a whole-domain permission creates a fixed identity inside the domain and a wildcard identity, also when the permission is missing from the list. An address the mail server refuses is not saved. | rig |
| 12 | While the submission port is blocked, an identity is saved as "Not verified" and can be chosen in the compose window. When the port is open again, its first use there asks the mail server and turns the state into "Verified" or "Not permitted". | browser |
| 13 | Each account has exactly one default identity at any time; a wildcard identity cannot become the default. | server test |
| 14 | The signatures an identity names, else the account's defaults, are the ones the compose window inserts for new messages and for replies. A signature containing a script element or an event-handler attribute is stored without it. | browser |
| 15 | With the default setting a new message on mailcow shows the From row; with "Show From" switched off it does not, as long as the sender is the default identity. | browser |
| 16 | Allowed senders can be listed, added and removed; after removal the sender's images are blocked again. | browser |
| 17 | "Sign out everywhere" ends the session of a second browser within one minute; a message waiting in the outbox is still sent. | rig |
| 18 | `accounts.overview` offers no way to add, edit or remove a server (REQ-AUTH-03). Every R1.0 link of section 13 opens the named place in a new tab. | rig |
| 19 | The automated accessibility scan reports no violation of WCAG 2.2 A or AA rules on any settings page in light, dark and forced-colours mode. At widths of 1024 px and 768 px every page is usable without horizontal scrolling. | browser |

**R1.1: rules, automatic replies, forwarding**

| # | Criterion | Tested in |
|---|---|---|
| 20 | A rule can be created with each condition and action marked "must" in 8.5 and 8.6 and read back unchanged; entries without capability are absent from the menus. | browser |
| 21 | Moving a rule with the buttons, switching it off and on, and deleting it each change what happens to the next delivered message, and survive a reload. | browser |
| 22 | The generated sentences for the fixture rules equal the expected strings in English and German. | unit |
| 23 | A mailbox with an active SOGo script shows its text, and nothing is written before the user confirms. After confirmation with the preselected choice the old filters still work; the switch of 8.8 turns them off and on. | rig |
| 24 | If SOGo becomes active again, the Rules page and the mail module say so, and nothing is activated without the user. "Stop managing rules here" makes the former script active again. | rig |
| 25 | If another client changes the rules between load and save, the save is refused, the list shows the new state, and the edited rule is still in the editor. If another client changes the script's text, the page shows it and Restore brings cowlook's rules back. | browser |
| 26 | A script the mail server rejects produces the server's text; the active script is unchanged. | component |
| 27 | Automatic replies with a period are sent only inside the period and at most once per sender and interval. Turning them on beside previous filters with an automatic reply leads to the choice of 11.1, and afterwards exactly one reply is sent. | rig |
| 28 | Forwarding with "keep a copy" delivers to both places; without it, rules do not run and automatic replies are still sent. A forward to a domain the policy forbids is refused at the field. | rig |
| 29 | While forwarding or automatic replies are on, the Rules page shows the chip. Saving a rule does not make an open automatic-reply form stale. | browser |

**R1.2: calendar settings**

| # | Criterion | Tested in |
|---|---|---|
| 30 | Each R1.2 key of 5.5 changes the calendar as `ui-05` specifies once it is saved; the time scale and the view chosen in the module appear in another browser. | browser |

## 17. Needs from the API

| # | Need | 05 | From |
|---|---|---|---|
| 1 | Settings document: effective values, explicitly set keys, partial update with `null` as reset, errors per key | 5.13 | R1.0 |
| 2 | Client configuration: features, limits, build id, help link; link targets of section 13 | 5.1, 5.2 | R1.0 |
| 3 | Account with connection and synchronisation state, quota, capability flags and the banner facts `mailFlow` | 5.2 | R1.0 |
| 4 | Sender grants; identities, saved as unverified when the check gives no clear answer; sender check as "Check now" | 5.3 | R1.0 |
| 5 | Signatures per account with the two account defaults | 5.3 | R1.0 |
| 6 | Allowed senders: list, add, remove one or all | 5.5 | R1.0 |
| 7 | Sign out everywhere with the number of waiting messages | 5.1 | R1.0 |
| 8 | Rule set with the switch of the previous script: read, replace as a whole; text of the scripts; take-over, release, restore. To tell whether the edited rule itself changed (8.10), the client compares with the fresh set in the refused answer | 5.11 | R1.1 |
| 9 | Automatic replies and forwarding, each with its own version; a member that switches the previous script off in the same write | 5.12 | R1.1 |
| 10 | Pickers: folders, calendars the principal can edit, recipient suggestions | 5.4, 5.14, 5.17 | R1.0 to R1.2 |
| 11 | Rule runs, sender lists, categories, remembered addresses on the page, additional addresses | | after R1 |

## 18. Needs from storage

1. Durable (D-08, D-62): the settings document, stored sparsely; identities; signatures with their images; allowed senders; one previous version of the filter script.
2. Rebuildable: the sender grants; the rule set, automatic replies and forwarding (the script on the server is the source of truth, D-22).
3. Uniqueness: one default identity per account; signature names per account; allowed senders per principal.
4. The purge of an account's cache (D-50) must not remove the durable rows of item 1.

## 19. Configuration needs

Keys used here: `WebUrl`, `Identities:AllowFreeFormFrom` and `Rules:AllowedRedirectDomains` per back end; `Features:Rules`, `Features:Calendar`, `RemoteContent:Enabled`, `Ui:DefaultCulture`, `Ui:ProductName`, `Ui:HelpUrl`. All limits named in this document are constants. Deployment defaults for user settings are after R1 (D-115).

## 20. Open issues

| # | Issue | Depends on | Used here |
|---|---|---|---|
| 1 | Running the previous script after cowlook's; two automatic replies | G7 | Texts of 8.8, 8.9 and 11.1 follow 08. |
| 2 | Link targets, tab selection and the long SOGo address were read from source only | G1 | Fallback `/user`. |
| 3 | Predictive value of the sender check | G6 | The states of 9.4 do not depend on the mechanism. |
| 4 | Unverified facts about Outlook: the page that holds "Mark as read", settings search, Save for the theme, default time scale | WP-010 | cowlook's own choices. |
