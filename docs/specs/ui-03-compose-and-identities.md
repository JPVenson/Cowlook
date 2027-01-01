# UI-03 Compose and identities

> cowlook | specification | 2026-12-28 | status: draft v2, R1 as in section K of the decision log; compose is built

### State of the implementation, 2026-12-28

Writing, answering, forwarding, drafts, files, typed senders, undo and the outbox work. A paragraph that begins with **Today** says how the build differs from the section
around it. Built beyond it: templates (8.7) and tables (8.3), a name, signatures and a Sent folder for patterns of addresses (5.4, `ui-04` 9). Receipts are in 10.2.

This document specifies how a user writes and sends mail in cowlook: the compose surfaces, the header fields, the From field that makes identities and wildcard sending usable (REQ-ID-01, REQ-ID-02), recipients, the editor, attachments, drafts and the states of a send.

Owned elsewhere: sender grants, identities and the send pipeline (`architecture/07-identities-and-sending.md`, below "07"); the draft's copy in the mailbox (`architecture/04-providers-and-mail-sync.md`, "04"); the suggestion index (`architecture/09-calendar-and-contacts.md`, "09"); stores, the command registry, the editor engine interface and script modules (`architecture/11-client-architecture.md`, "11"); the sanitiser (`architecture/10-security.md`, "10"); endpoints, tables and keys ("05", "06", "12"); message list and reading pane (`specs/ui-02-mail.md`); settings pages (`specs/ui-04-settings-rules-and-view.md`).

Conventions: what belongs to R1 is decided by `plan/00-r1-core.md`. Without another label an element is *must* in R1.0. An element marked *should* is built after R1 unless that document names it. The Outlook reference is research report 11 (R11), section 2.6; deliberate deviations are in section 17. "Unverified" marks behaviour that was never executed; where a spike settles it, the spike is named. Quoted strings are English reference wording; all strings live in RESX resources (D-41).

**Deliveries.**

| Delivery | Contains |
|---|---|
| **M1, plain compose** (D-101, WP-117) | One surface (full pane) with From as in section 5, To, Cc, Bcc, subject and a plain-text body. New mail, reply and reply all. Typed From address with sender check, the Name beside it, Send, Sent copy, all states of 12.3 to 12.5. The draft is stored when the user sends or closes. Not yet: identities other than the automatic ones, signatures, formatting, attachments, forward, autosave, undo send |
| **R1.0** (M2; WP-208 to WP-212) | Everything in this document that has no other label |
| **after R1** | Separate compose windows (3.3), schedule send (10.3; built already), and what is marked *should* or later |
| **R2, R3** | Several accounts in one From list (R2); rewritten senders (R3) |

## 1. Requirements covered

| Requirement | Where in this document |
|---|---|
| REQ-ID-01 sending from several identities | 5, 8.7, 13.3 |
| REQ-ID-02 wildcard identities; typing another address in the compose window simply works | 5 |
| REQ-IMP-01 compose, reply, forward, drafts, attachments, sending | 3, 4, 8 to 13 |
| REQ-IMP-07 recipient auto-complete | 6.2 |
| REQ-UI-01, REQ-UI-05 look and feel, dark mode | 3, 4, 8.8, 17 |
| REQ-IMP-04 safe HTML: editor output and quoted original | 8.3, 8.6, 8.9 |
| REQ-IMP-06 server-side settings consumed by compose | 5.2, 5.6, 10.4, 20 |
| REQ-IMP-15, REQ-IMP-16 keyboard, accessibility, narrow screens | 14, 15, 3.1 |
| REQ-ARCH-02 the browser holds no credential and builds no sender header | 5.1, 12.2 |
| REQ-ARCH-03, REQ-CONN-03 capability flags; several accounts (R2) | 2.2, 5.3, 5.8 |
| REQ-IMP-11 SOGo parity | 17 |

## 2. Terms and feature gates

### 2.1 Terms

| Term | Meaning |
|---|---|
| compose session | One message being written in one browser window. It has a draft id minted by the client (D-24) and lives in `ComposeStore` (11) until it is sent, closed or discarded. |
| draft | The server-side object behind a compose session (section 11). |
| compose surface | Where a session is rendered: inline reply or full pane (section 3). |
| remembered address | An address that was typed as sender and used for an accepted send; it is offered again (5.5). |
| quote block | The quoted original of a reply or forward, kept outside the editor (D-34; 8.6). |
| send operation | The operation (D-18) that Send creates, identified by an operation id minted by the client. |

### 2.2 Capability flags and limits that compose obeys

The UI hides what an account cannot do (D-14). Spelling: 05 sections 5.1 and 5.2; meaning: 04 section 4 and 07 section 11.

| Flag or limit | Effect in compose |
|---|---|
| `send.freeFormFrom` | The From field accepts a typed address (5). On mailcow set unless the operator switched it off |
| `mail.internationalAddresses` | When clear, a recipient or sender with a non-ASCII local part is invalid. Clear on mailcow (read from configuration, unverified) |
| `send.undoSend`, `send.sendLater` | The undo interval (10.4); "Schedule send…" (10.3, off in R1) |
| `contacts.directorySearch` | The "Search directory" row (6.2) |
| Feature `quoteEditing` | "Edit quoted text" (8.6) |
| `send.maxMessageBytes`, `send.maxRecipients`, `send.maxAttachmentBytes`, `maxUploadBytes`, `maxAttachmentsPerDraft`, `maxBodyBytes`, `maxUndoSeconds` | Checked in the client before the server checks them again (6.5, 9.2, 10) |

## 3. Compose surfaces

### 3.1 The surfaces

| Surface | Used for | Placement | Tier |
|---|---|---|---|
| Inline reply | Reply, reply all or forward started while the message is shown in the reading pane; "Continue editing" on a draft card of the conversation (`ui-02` 9.2) | A card at the top of the reading pane, above the message it answers; the conversation stays visible and scrollable below. As high as its content, at least 200 px of body area and at most the height of the reading pane | must |
| Full pane | A new message; a draft opened from the Drafts folder; a reply or forward when the reading pane is hidden | Fills the reading-pane region, or the whole area right of the folder pane when the reading pane is hidden. Client route `mail/{folderId}/draft/{draftId}` | must (M1) |
| Separate window | A session moved out with the pop-out button | A browser window on the route `mail/compose/{draftId}` that shows only the form | after R1 (built) |
| Phone | Widths below 640 px (`ui-01` 8.7) | Full screen; the toolbar is one row with overflow; Cc and Bcc sit behind a "more fields" control, From stays visible | should (D-120, WP-214) |

### 3.2 Rules common to all surfaces

**Today** the form is `ComposeForm`. Parked sessions stand as tabs below the reading pane, without a limit of ten. A message answered in the reading pane gets the form above it.

1. All surfaces render the same form (section 4) inside `ComposeHost`. They differ only in their host.
2. A window holds up to ten open sessions. One is active, the others are parked. A tab strip at the lower edge of the reading pane (should) shows one tab per open session, titled with the subject or "(No subject)". Without the strip a parked session is reopened from the Drafts folder.
3. Parking: when the user selects another message, folder or module, the active session is saved (11.2) and hidden. Its editor is disposed and the body is loaded again on return, which loses the undo history. Should: the most recently parked session keeps its editor.
4. Starting a reply or forward for a message that already has an open session of the same kind in this window activates that session.
5. Opening a compose session stores nothing. The draft is first stored at the first modification (11.2). **Today** the server makes a draft when the form opens; it is invisible until something changes, and goes when the form closes or after a day.
6. Tabs and windows do not coordinate (D-90), and a draft has **no lock against a second tab**. The same draft can be open twice. A window without unsaved changes follows the newer version, one with unsaved changes gets the conflict bar of 11.5.
7. Closing a surface never deletes the draft (11.6).

### 3.3 Moving a session to a separate window (after R1)

**Today** built as `ComposePage`. The button stands beside Close, from 1024 px on. An empty window is opened first and led to the draft once it is saved, so a slow server does not cost the permission of the click. Three things keep the session in place: a browser that opens no window (a message bar says so), an address that is none, and a draft that cannot be saved; the empty window closes again. While files are uploaded the button is off. The window has no bars, notices or reminders, and its title is the subject. If the browser does not let it close itself, because somebody has opened the address by hand, it goes on with the mail. The window the draft comes from tells about sending as if it had sent the message itself.

The pop-out button saves the draft and opens a window on the stand-alone compose route inside the same user activation, so that pop-up blockers accept it (unverified, G12). If saving fails or the browser returns no window, the session stays in place under a message bar with the reason. The window is a second application instance that loads the draft from the server; closing it closes the session as in 11.6; after Send it closes itself, and the undo toast appears in the main window.

## 4. Form layout and header fields

```
+-----------------------------------------------------------------------+
| undo redo | size B I U colour | lists indent | attach picture link ... |  1 compose toolbar
| [ Send ]                                                       [bin]   |  2 action row
| (notice area: message bars)                                            |
| From  [ support@example.com                         v ] [ Name      ]  |  3 From row
|       (one line about the sender, when there is something to say)      |
| To    [chip] [chip] [input ...................................] Cc Bcc |  4
| Cc    [chip] [input ...]                                               |  5
| Bcc   [input ...]                                                      |  6
| Add a subject                                    Draft saved at 08:25  |  7
| [attachment card] [attachment card]                                    |  8
| body, then signature                                                   |  9
| [...] quote block                                                      | 10
+-----------------------------------------------------------------------+
```

| Row | Shown | Tier |
|---|---|---|
| 1 compose toolbar (8.2); 2 action row with Send at the left and Discard at the right | always | must |
| Notice area for save conflicts, send errors and other message bars | when needed | must |
| 3 From row | by 5.2; on mailcow always | must |
| 4 To, with "Cc" and "Bcc" toggles; 7 subject with the draft status text (11.4); 9 body with signature | always | must |
| 5, 6 Cc, Bcc | when toggled on, when filled, or when the user's "always show Bcc" setting is on | must |
| 8 attachment strip (9) | when the draft has attachments | must |
| 10 quote block (8.6) | replies and forwards | must |

**Today** the order is: Send with its menu for later, Attach, Discard, More, saved state and Close; notices; From, To, Cc, Bcc, subject; files; the editor with its toolbar, which ends with
signature and quote as ordinary text.

Rules:

1. The order is fixed. Rows 1 to 8 do not scroll; rows 9 and 10 scroll together.
2. Initial focus: To for a new message and for a forward; the body for a reply or reply all; the body for a reopened draft that has recipients, otherwise To. The form decides this when it opens. To has the focus before the editor has loaded, and an editor that arrives late takes the focus from no other field of the form.
3. Send is disabled while the draft has no recipient, while the sender is refused (5.7), and while the client is offline or the session has ended. The reason is in the button's description and tooltip.
4. **Today** To, Cc and Bcc are buttons that open `PeopleDialog`: a search over all address books or one of them, people and distribution lists with a check box each, and "Add" with their number. What is ticked stays while somebody looks for the next one. Of a contact the preferred address is taken, a list is replaced by its members, and whoever is in the message already is left out.
5. The subject is a single-line input of at most 255 characters; line breaks in pasted text are removed. The tab title and window title follow it.

## 5. The From field

SOGo's compose window accepts only addresses from a fixed list; a mailcow permission for a whole domain never reaches that list (read from SOGo's source, D-21). In cowlook the user types the address into the From field, the mail server is asked at once, and the answer is there before the message is sent. Nothing has to be prepared.

1. New mail. The From row shows the user's own address.
2. Click on it, type `sales`, press Enter. The field shows `sales@example.com`; beside it the name recipients will see, which can be changed.
3. "Checking…" disappears after a second or two: the mail server accepts the address. The user has gone on writing meanwhile.
4. Send. The recipient sees `sales@example.com` with that name.
5. In the next message the address is in the list under "Recently used", with the name.

**Today** the first time an address is used its name is that of the default sender and can be changed beside it.

Three promises hold in every state:

- **The message is sent from the address the row shows, or not at all.**
- **The answer comes before sending.** Where the mail server could not be asked, the row says so.
- **A refusal costs nothing.** Nothing was sent, the draft is complete, and the row offers the next step.

### 5.1 What the field works on

The client holds the identities, the listed permissions and the remembered addresses of the account (07 section 3). None of them is needed for a typed address: the server asks the mail server (07 sections 5 and 6.2). The browser never supplies a header; the server builds From and the envelope sender (D-19). A draft stores the address, the name and, if one applies, the identity.

```csharp
// Cowlook.Client.Core: the sender of a compose session as the form sees it
public sealed record SenderView(
    Guid? IdentityId, string Address, string DisplayName,
    SenderState State,                 // Editing, Checking, Confirmed, Unverified, Denied, Rewritten (R3)
    IReadOnlyList<string> Warnings,    // codes of the sender check (05 section 5.3)
    string? SelectionReason);          // why a reply starts with this sender (07 section 7)
```

### 5.2 When the row is shown

- **Where addresses can be typed (on mailcow always), the From row is always visible.** The user's setting "Show the From field" (default on) hides it.
- **Today** the row cannot be hidden.
- Hidden, it still appears by itself when the sender is not the default identity or its state is anything but confirmed: nobody sends from another or an unverified address without seeing it. "Show From" in the toolbar's options shows it for the current message.
- Where nothing can be typed, it is shown when there is more than one identity to choose from.

### 5.3 The field and its list

A combo box: clicking the text, F2, or simply typing starts editing (5.4); the arrow at its right end, or Alt+Down, opens the list. Without `send.freeFormFrom` it is a drop-down button with the same list and no typing.

**Today** the list has no groups and no entries 1, 4 and 5: it shows up to eight known addresses, stored ones first, then those mailcow lists. Remembered ones are not marked here; the settings list them.

| # | Group | Content |
|---|---|---|
| 1 | "Suggested for this reply" | addresses the server returned with a reply or forward (5.6) |
| 2 | Identities | the default first, marked "Default"; then the other visible, usable fixed identities in the user's order |
| 3 | "Recently used" | up to five remembered addresses (5.5) |
| 4 | | "Other address…": starts editing with an empty field; Outlook users look for it here |
| 5 | | "Manage identities…" (`ui-04`) |

Rows show name and address; a check mark marks the current sender, an information icon an address that is "not verified". Wildcard identities are not listed, because a pattern is no address; they supply name, reply-to and signature to the addresses typed under them. In R2 the groups repeat per account under the account's name.

### 5.4 Typing another address

While the user types, a list of at most eight rows opens. **One row is always highlighted, and Enter, Tab, or leaving the field takes exactly that row:**

| Typed so far | Highlighted |
|---|---|
| a local part, for example `sales` | an identity or remembered address whose part before the @ is **exactly** `sales`; if there is none, `sales@` the mailbox's own domain |
| the start of a domain, for example `sales@sh` | the first matching completion, for example `sales@shop.example.com` |
| a complete address | exactly that address |
| text that cannot be an address, for example `Anna S` | the first identity or remembered address whose name matches |

- Below it, reachable with Down or the pointer: the text at the other known domains (07 section 6.4), then identities and remembered addresses that merely resemble the text. `sales-2025@example.com` is therefore offered for `sales`, but never taken by Enter. Completions with a plus sign are not offered (D-83); such addresses can be typed.
- The mailbox's own domain is always offered. Whether another domain works is the mail server's decision, not the list's. A hint under the field says "Type any address. The mail server checks whether you may use it."
- Esc returns to the previous sender. Enter also moves the focus on, to To or, if that is filled, to the body. Pressing Send takes the highlighted row first.
- If nothing can be highlighted, the text stays with the line "Enter a complete e-mail address, for example sales@example.com." and the link "Use <previous address>".

**Name.** Beside a typed or remembered address stands the input "Name" (must). It starts with the name last used with this address, else that of the wildcard identity covering it, else that of the default identity, so the user sees that `sales@example.com` would go out as "Anna Schmidt" and can change it. It may be empty. It is stored with the draft and, after the send, with the address. An identity has its name from the settings.

**Check.** The address of an identity selects that identity. For any other address the client asks once per commit (`POST senders/actions/check`), never per keystroke.

**Today** Send does not wait for a running check: the message goes out, and the mail server decides. The warning is shown for domains that are not hosted at the mail server, because only their mail is signed there; it never holds a message back. An address that is covered by a pattern the person has given a name, a signature or a folder gets
them, the longest pattern first. What was remembered for one address never hides what belongs to its pattern.

| State | The line under the field | Send | Next step offered |
|---|---|---|---|
| checking | "Checking…" | waits for the answer and then goes out by itself, if the address is accepted without a warning or cannot be verified; it can be cancelled | |
| confirmed | none | sends | |
| confirmed, with a warning | "Mail from <domain> is not signed by this server and may be rejected by recipients." | sends | |
| unverified: the server could not be asked, or gave no answer within 20 seconds | "Not verified. The mail server decides when you send. If it refuses, nothing is sent." | sends | "Check again" |
| denied | 5.7 | disabled | 5.7 |

### 5.5 Remembered addresses

An address is remembered, with its name, when a send from it was accepted (07 section 6.5); checks and failed sends remember nothing. The list shows the five most recently used; all are offered while typing. Choosing one asks the server like a typed address, which usually answers from its stored verdict. A remove button and the Delete key forget one. "Save as identity…" (should) gives it a signature and a place among the identities. Because the server stores them, they follow the user between browsers.

### 5.6 Default and automatic choice

| Situation | Sender |
|---|---|
| New message, also from a `mailto:` link | The default identity of the account (07 section 6.6); in R2 of the account whose folder is shown |
| Draft reopened | The stored sender; a typed address is checked again |
| Reply, reply all, forward | Chosen by the server (07 section 7): the address of an own sent message, then the address the message was delivered to, then To and Cc, then the default |

**A message that arrived at an address without an identity**, for example through a catch-all, is answered from that address if the mail server accepts it (D-106). The row shows the address with "Checking…" as soon as the reply opens, and then says in one line what happened:

| Result | Sender | Line |
|---|---|---|
| accepted | `shop@example.com` | "Replying from the address this message was sent to." |
| refused | the default, or an identity named in To or Cc | "This message was sent to shop@example.com. The mail server does not let you send from it." |
| could not be checked | the same | "This message was sent to shop@example.com, which could not be checked." with the link "Use it anyway" |

- The first line also appears when the address is an identity other than the default. The lines disappear when the user changes the sender.
- If the user has chosen a sender before the answer arrives, the answer is ignored. If the user has pressed Send, the message goes out only if the address was accepted; otherwise the form stays open, because the sender has changed.
- With the setting `mail.compose.alwaysUseDefaultIdentity` replies start with the default.

### 5.7 When an address is refused

| Moment | What the user sees | Offered |
|---|---|---|
| The check refuses | "The mail server does not let you send from <address>. Your administrator assigns this permission." | "Use <default address>", "Choose another", "Check again" |
| The address has a plus sign | "This mail server does not accept <address> with a plus sign." | "Use <address without the tag>", "Use <default address>" |
| The mail server does not check senders at all (`sender-enforcement-unavailable`, 07 section 5.7) | "This mail server does not check senders, so only your listed addresses can be used. Your administrator can allow others." | "Use <default address>", "Choose another" |
| Typing was switched off after the draft was written | "Only the addresses in the list can be used." | "Choose another" |
| The mail server refuses at submission, after an unverified address or a changed permission | A notification "Not sent: the mail server refused the sender address <address>." The draft is complete, marked "Not sent" (12.3), and opens with the first row of this table | "Open draft" |
| R3: the provider replaced the sender | A notification "<subject> was sent from <actual address> instead of <chosen address>." | |

**Today** the rows offer "Use <default address>" and "Check again", and for a plus sign the address without the tag. The pause of 30 seconds is missing. "Check again" asks the mail server each time.

The reason stands under the field, not in a dialog; the server's text is available under "Details". The user can go on writing in the meantime, and the draft is saved with the refused address. "Check again" asks the mail server anew, for a permission granted meanwhile, and is disabled for 30 seconds after each use. Whether the check predicts the real answer for every kind of permission is unverified (G6); if it does not for some kind, the address counts as unverified and the real send decides.

### 5.8 What changing the sender changes

- Signature: by the rules of 8.7. Reply-to and Sent folder: taken from the identity by the server at send; the field's tooltip says "Replies go to <address>" when there is a reply-to (should). Recipients are not recomputed.
- **Today** built as in the next line. A new message begins in the account of the folder on the screen, one with attached messages in theirs. A typed address belongs to the account the message is in. Files that are still parts of a message of the other account are copied, and the mark of the original is set in its own account after sending.
- Account (R2): an identity belongs to one account and fixes the transport. Choosing one of another account moves the draft to that account at the next save. Attachments and the quote block stay; the replied or forwarded mark is still set in the original's account.

## 6. Recipients

`RecipientPicker` in `Cowlook.UI` (D-32, 11) also serves the attendee field of `ui-05` and the address conditions of the rules editor. The library's autocomplete is not used, because it has no free-text commit and no multi-address paste (R13).

### 6.1 Fields and chips

- A field holds chips followed by one text input. It wraps and grows to four lines, then scrolls. Losing focus collapses more than two lines to the first line plus "+N" (should).
- A chip shows the display name, or the address when no name is known; its title shows `Name <address>`. It has a remove button. States: normal, focused, selected, invalid.
- Enter, F2 or a double-click turns a chip back into text. This is must: it is how an invalid chip is repaired.
- Chip menu (right click, Shift+F10 or a tap on the chip): Edit, Remove, Copy address, Move to To, Move to Cc, Move to Bcc. The move commands are must; they replace dragging chips (D-44).
- An address already present in the draft is not added again, and a status message reports "n duplicates skipped".

### 6.2 Suggestions and their ranking

- **Today** up to eight rows come from the contacts, the directory included, then from people the user wrote to, then from senders of received mail (09, 13.4). The last two can be removed. Up to three distribution lists stand above them with the names of their members. Choosing one adds everybody who has an address and is not there yet; the list itself leaves no trace in the message.
- Source: the suggestion index (09 section 13.4), fed by address books, the directory, addresses the user sent to and correspondents. The client asks from the first character, debounced by 120 ms, cancels stale requests and shows at most five rows: initials avatar, name with the matching part emphasised, address.
- Ranking is done by the server: quality of the match, then how often and how recently the user wrote to the address, then the source. The client only removes addresses already in the draft.
- Results of a directory that has to be searched on the server arrive later. They are appended below under "Directory" and never move a visible row. A footer row "Search directory" starts that search explicitly and shows up to 20 results. SOGo's own directory search probably fails with mailcow's data (read from source, G4).
- The first row is highlighted, except when the typed text is a complete address that differs from it. Then Enter commits the typed text.
- Contact lists (should) are inserted as separate chips, so that the user sees whom the message goes to. Rows from sent mail or correspondents can be removed (should).
- If the query fails, the list stays closed and typed addresses still work.

### 6.3 Keyboard in a field

| Key | Effect |
|---|---|
| Down, Up | Open the list; move the highlight |
| Enter | Accept the highlighted row; without a highlight, commit the typed text |
| Tab | The same, then move to the next field |
| comma, semicolon | Commit the typed text. Inside double quotes they are literal |
| Space | Commits only when the text is a complete bare address |
| Esc | Close the list; otherwise handled by the surface (11.6) |
| Backspace in an empty input; Delete or Backspace on a chip | Remove the last chip; remove that chip. Announced |
| Left, Right in an empty input; with Shift; Ctrl+A | Move over the chips; extend the selection; select all chips of the field |
| Ctrl+C, Ctrl+X on selected chips; Ctrl+V | Copy or cut as `Name <address>; ` text; paste and parse (6.4) |
| Focus leaves the field | Commit the typed text |

### 6.4 Typing or pasting several addresses

Parsing is a pure function in `Cowlook.Client.Core` (`RecipientParser`) with a fixture suite; the server validates again on save and send.

- **Splitting:** first at semicolons, line breaks and tabs; then at commas outside double quotes; then at spaces between bare addresses. A piece without an address is joined to the following piece as part of its name when that piece has the form `name <address>`; this keeps `Last, First <a@b.org>` together.
- **Accepted forms:** `a@b.org`, `<a@b.org>`, `Name <a@b.org>`, `"Last, First" <a@b.org>`, `a@b.org (Name)`, `mailto:a@b.org?…` (parameters are ignored).
- **Result:** each valid item becomes a chip, each remaining fragment an invalid chip, so that nothing disappears silently. At most 500 items per paste.

Example: pasting `a@x.org; "Miller, Bob" <bob@y.org>, carol@z.org` gives three chips, the second named "Miller, Bob". Pasting `foo; a@x.org` gives one invalid and one valid chip.

### 6.5 Validation

- Syntax by the address form of 07 section 3.2, with a domain of at least two labels. Internationalised domain names are accepted and shown in Unicode. A non-ASCII local part is invalid without `mail.internationalAddresses`: "This mail server cannot send to addresses with special characters before the @."
- An invalid chip has an error outline and an icon, and its description names the reason. Pressing Send with one does not send: focus moves to it, and a message bar says "Correct or remove the marked addresses."
- More recipients than the limit: a message bar names it; Send does not send. What the mail server says about a recipient at submission: 12.4.

### 6.6 Cc and Bcc

"Cc" and "Bcc" at the right end of the To row are toggles that show and focus their row. A row that contains chips cannot be hidden. Reply all fills Cc and shows the row; the setting "always show Bcc" shows Bcc in every session. Bcc recipients are part of the draft and of the Sent copy and are never transmitted to other recipients (07 section 9.1).

## 7. Subject

Rule 5 of section 4; replies and forwards: 13.4. Sending with an empty subject asks "Send this message without a subject?" with "Send" and "Cancel" (should).

## 8. The editor

**Today** the editor is cowlook's own on the editing commands of the browser, in a frame with a document of its own (11, 9.1). G11 was not run. The text is a member of the draft that .NET
holds and saves; a few megabytes with every autosave were not measured. The toolbar has undo, redo, bold, italic, underline, strikethrough, lists, indents, alignment, quote paragraph, horizontal line,
clear formatting, size, font, text colour, highlight, link, table, picture and signature, and shows the text as HTML (8.10). Ctrl+Enter, Ctrl+S, Ctrl+K, Ctrl+Shift+V and Alt+F10 work, and Esc closes.

### 8.1 Engine and interface

The editing engine is RoosterJS, with Squire as fallback (D-34, Provisional, G11). The interface `IEditorEngine`, the component `ComposeEditor`, the script modules and the vendoring rules are defined in 11 sections 8.3 and 9.1.

- The body never becomes a .NET string (D-31): the engine's module loads and saves the draft body itself, and .NET receives version, size and the ids of the inline images.
- The engine bundle is loaded on first use and prefetched when the application is idle. Whether it runs under the content security policy of D-49 is unverified (G12).
- Compose needs these engine commands and signals: insert an inline image by its cowlook URL; apply, replace or remove the signature block and report which case of 8.7 applied; insert the quoted original inside the quote marker; switch the format; report files pasted or dropped on the body; report the set of inline images the body references.
- If the engine cannot be loaded, the session falls back to plain text (8.5) with the message bar "The formatting tools could not be loaded. You are writing in plain text." and the action "Try again".

### 8.2 Toolbar inventory for R1

The toolbar is a `CommandBar` (11) without tabs inside the compose surface: one row with a "…" overflow that keeps the group headings. Every entry is a command of the registry (D-37) in the scope `compose`; format commands are named `compose.format.<name>`. The shortcuts of the Font and Paragraph groups are those of the RoosterJS 9.64 type declarations, unverified in a browser (G11).

| Group | Must | Should | Later |
|---|---|---|---|
| History | Undo, Redo (Ctrl+Z, Ctrl+Y) | | |
| Font | Font size, 8 to 36 pt (Ctrl+Shift+. and Ctrl+Shift+,); Bold, Italic, Underline (Ctrl+B, I, U); text colour with "Automatic"; Clear formatting (Ctrl+Space) | Font family (three generic stacks), strikethrough, highlight colour | Subscript, superscript, change case, format painter |
| Paragraph | Bulleted and numbered list (Ctrl+., Ctrl+/); decrease and increase indent (Alt+Shift+Left, Right in lists) | Align left, centre, right; quote paragraph | Headings, justify, text direction, line spacing |
| Insert | Attach file (`compose.attachFile`); picture in the text (`compose.insertPicture`); link (`compose.insertLink`, Ctrl+K); signature menu with "No signature" (`compose.insertSignature`) | | Table, horizontal line, emoji, code |
| Options | Show From, Cc, Bcc; HTML (`compose.html`, 8.10, today); plain text (`compose.plainText`); save draft (`compose.saveDraft`, Ctrl+S) | Importance high, low; light or dark writing area | Receipts (10.2) |

Further commands: `compose.send`, `compose.scheduleSend` (after R1), `compose.discard`, `compose.close`, `compose.editQuote`, `compose.removeQuote`.

- Tables in pasted or quoted content are kept. **Today** a table can also be inserted (`compose.insertTable`, seven sizes from 2 × 2). Tab goes to the next cell, Shift+Tab back, and Tab in the last cell makes a new row. In the quote Tab keeps its usual meaning. While the caret is in a table the button is called "Change table": a row above or below, a column to the left or to the right, and the row, the column or the table away. Joined cells of a pasted table grow and shrink with it. Each change is one step for undo. Tables in the quote are the layout of the original and are left alone.
- The link form has "Text" and "Address". Accepted schemes are `http`, `https`, `mailto` and `tel` (R15); a bare host name gets `https://`.
- The default font is a user setting (should). Without it the body uses the sans-serif stack at 12 pt and sets no text colour, so that the recipient's client decides. Font stacks name no font that cowlook ships. The text palette is one fixed list of light-mode colours with localised names.
- Omitted: drawing, polls, dictation, assistant features, cloud files.
- **Mentions (today).** An `@` at the beginning of a word and at least one more sign suggest the same people as the fields for addresses, up to three words long. Arrows choose, Enter or Tab takes, Escape closes. The person stands in the text as `@Name` with a link to their address and is added to To, unless they get the message already. A distribution list adds everybody in it and stands there without a link. In plain text it is only the name.
- **Letters (today).** `mail.compose.font` and `mail.compose.fontSize` say in which letters new messages and answers begin. They are in the first line of the draft, and the editor keeps them in the lines that follow. Without a choice nothing is set, and the program of the recipient decides.

### 8.3 Paste rules

| Clipboard content | Result | Tier |
|---|---|---|
| HTML (Ctrl+V) | Cleaned by the engine (RoosterJS; weaker with Squire; G11), then reduced to what the sanitiser keeps. Style blocks, `id`, `class`, scripts, forms and event attributes are dropped | must |
| Ctrl+Shift+V; anything in plain-text mode | Text only | must |
| Image data (a screenshot) | Uploaded and inserted as an inline image at the caret (8.4) | must |
| HTML with `data:` images of an allowed raster type | Each image becomes an inline image | should |
| HTML with remote images | Replaced by their alternative text (**today** every pasted image in HTML, without a bar); a message bar says "n pictures could not be pasted. Add them as files." The policy allows images only from cowlook itself (D-49), and the server does not fetch them | must |
| Files | Added as attachments. Which browsers expose copied files is unverified | should |
| HTML larger than 1 MiB | Refused with the offer "Paste as text" | must |

Pasted markup is only ever inserted through the engine; no compose component handles raw markup strings.

### 8.4 Inline images

- Sources: "Picture in the text", paste, dropping an image on the body (should). Allowed types: PNG, JPEG, GIF and WebP, confirmed by the server from the file's bytes; others, SVG included, can only be attached.
- The file is uploaded like an attachment (9.3) and flagged inline. The editor shows it from a cowlook URL; at send the server turns it into an inline part (07 section 8.11) and leaves out images the body no longer references. An image deleted from the text stays in the draft until then, so that Undo can bring it back.
- **Today** a picture that is clicked, or chosen with Shift and an arrow, has a line around it and a corner to drag. "Change picture" appears in the toolbar with 160, 320 and 640 pixels, its own size, "Describe the picture" for its alternative text, and "Remove the picture". Each change is one step back. Only the width is set, because the height then follows in every program. A picture wider than 640 pixels gets that width when it is inserted (08, row 213).
- Resizing changes the displayed size only (image handles: G11). A picture wider than the writing area is inserted at its width. "Alternative text…" in the context menu is should.

### 8.5 Plain-text mode

**Today** it is built. The form keeps the same editor with a mark (`isPlainText` of the draft): it shows a font of fixed width, has no tools for formatting, and pastes text. The server turns whatever arrives into one block for each line and back (`IPlainTextConverter`), so a
draft survives any number of saves unchanged. The message leaves with `text/plain` alone. Pictures of the person become files, those of a quoted message are left out. The signature is part of the text, so it does not follow another sender. Both directions are in the menu of
the form (`compose.plainText`). The default format is a setting (`ui-04`, 5.4).

- A draft has one format. New messages, replies and forwards start in the user's default format (`ui-04`).
- HTML to plain text asks first: "Switching to plain text removes formatting, tables and pictures in the text. Pictures are kept as attachments." Plain text to HTML needs no question.
- The client never inserts line breaks for wrapping. The signature is inserted in its text form after a line containing `-- `. The quote block stays a block below the input.

### 8.6 The quoted original

**Today** it is: the quote stands in the text from the start, as in Outlook, so that answers between the lines work (`plan/08-autonomous-decisions.md`, row 16). The server cleans it before with the stricter profile, and its pictures become attachments of the answer. The lines above it are in the language and time zone of the browser. The rest of this section is the older design.

The quoted original is not loaded into the editor unless the user asks for it (D-34, D-76): an engine that normalises markup would damage foreign content, and foreign markup outside the sandboxed frame is a risk of its own.

| Quote state | Meaning | Body sent |
|---|---|---|
| attached (start state) | A non-editable element below body and signature | The server appends the attribution header and the sanitised original at send, with the original's inline images |
| inlined | The user chose "Edit quoted text"; the quote is ordinary editor content | Only what is in the editor |
| removed | The user chose "Remove quoted text" | Nothing is appended |

- Collapsed, the block is one row: a "…" button ("Show quoted text"), "Original message from <sender>, <date>", and a menu with "Edit quoted text" and "Remove quoted text". Expanded, it shows the attribution header and a preview in the same sandboxed frame as the reading pane (D-45).
- The attribution header is generated by the server: a rule, then From, Sent, To, Cc and Subject in the user's language and display zone.
- "Edit quoted text" is must; it is absent where the operator has switched quote editing off (D-76). The engine loads a stricter rendition from the server (profile `EditorQuote`, 10, 3.11) and inserts it below the signature inside an element with the class `cowlook-quote`. A message bar says "The quoted message is now part of your text. Its formatting may be simplified." How well the engine preserves it is unverified (G11). "Restore quoted text" (should) goes back to attached.
- In plain-text mode (**today** built) the text form of the quote is appended, each line prefixed with `> `.

### 8.7 Signatures

Signatures are named entries in a library per account; an identity refers to one for new messages and one for replies and forwards, with account defaults behind them (07 section 6.7). The server returns the id with the seed and with the sender check. It never appends a signature while sending.

- **Today** a sender names its two signatures, leaves them to the account, or has none (`ui-04` 10). A signature somebody has edited stays when the sender changes, and a bar says so and offers the one of the new sender.
- **Today** a signature or a template can have pictures. They are stored once for the person, and every message that shows one gets a copy of its own as an inline part, so it stays whatever happens to the signature. A message without formatting leaves them out. A template made from a message takes its pictures along.
- **Today** there are templates as well: texts stored in the same library with a mark, inserted at the cursor from a menu of the form, which can also store the text being written as a new one and leads to the page that lists them (`ui-04`, 12.10). They have no fields to fill in and no subject.
- The signature is inserted inside an element with the class `cowlook-signature`, after one empty paragraph, in a reply or forward above the quote block. The Signature menu replaces or removes it.
- When the sender changes:

| Situation | Result |
|---|---|
| The block is unchanged since it was inserted | Replaced by the signature resolved for the new sender, or removed if there is none |
| The user edited the block | Left alone. A message bar says "The signature was edited and has not been replaced." with "Use the signature of <sender>" |
| No block, because the previous sender had none | The new signature is inserted at the standard position |
| No block, because the user deleted it | Nothing is inserted |

"Unchanged" is decided by the editor module, which keeps a hash of the block it inserted; for a reopened draft it compares the block with the account's signatures.

### 8.8 Dark mode

Colours created for dark display are never sent (D-34; 11 section 9.1). The engine works on light values and maps them for display only (read in the type declarations, G11). In the dark theme the writing area is dark if G11 confirms that the saved body is identical to the one saved from the light theme; otherwise, and with Squire, it stays light inside dark chrome. The toolbar toggle and the user's light-reading-pane setting switch the area for the session. The sanitiser removes custom properties and `var()`, so a mapped colour that slipped through would be dropped, not sent.

### 8.9 What leaves the editor

HTML mode: an HTML fragment without document wrapper, in UTF-8. Plain-text mode: text. Every save passes the sanitising layer of D-45 on the server, without the display steps for remote content and dark mode; the stored result is what is sent. If sanitising removed anything beyond normalisation, a message bar says "Some formatting cannot be sent and was removed." with "Show what will be sent" (should). For content produced by the R1 toolbar this must never occur.

**Today** the names of what was removed are shown where somebody can put it in: in HTML (8.10). A text that cannot be cleaned at all, because it has more than 2 MB or is nested more than 256 deep, is refused with `text-refused` and says so above the message; what was stored before stays. An answer to such a message quotes its words without their formatting.

### 8.10 Writing HTML (today)

"Edit as HTML" (`compose.html`, `</>` in the toolbar) shows the text of a message, a signature or a template in a field for HTML and is pressed until somebody goes back. The buttons for formatting rest meanwhile; pictures, templates and signatures go into the HTML where the caret is. There is no such button in plain text.

- **Going there.** Blocks are on lines of their own and indented. Only white space that nobody sees is added, so going there and back changes nothing. Whoever changes nothing keeps the text as it was.
- **Going back.** The server cleans the HTML (`POST texts/actions/clean`) and the editor shows the answer, so what is on the screen is what leaves. Without an answer the HTML stays, with a line that says why.
- **What is left out** is named below the text, with at most twelve names such as `<script>` or `onclick`: a moment after somebody stops typing, and again after going back.
- **Rules of `<style>` blocks** are written into the elements they mean, as a browser would decide it, because many mail programs ignore the blocks. Rules for `@media` and for states such as `:hover` have no place there and are left out. Nothing of it reaches the quoted original.
- **Pictures from the Internet** are shown, also in signatures. They come through cowlook's proxy, and the browser never asks their server. In the quoted original they stay away.
- A message is saved while it is HTML, and comes back as HTML from its tab. In a new window or in another browser it is shown as text.

## 9. Attachments

### 9.1 Adding

| Way | Tier |
|---|---|
| "Attach file": the browser's file picker, several files at once | must |
| Dropping files on the compose surface; an overlay shows the zones "Attach" (header rows) and "Insert in the text" (body, images only) | must (inline zone: should) |
| Forward: the attachments of the original are attached by reference, without download and upload. The server fetches them from the mailbox when the message is sent (07 section 8.5). Their cards say "From the original message" | must |
| "Forward as attachment" (**today** built: the messages are files with the name of their subject and `.eml`, byte for byte as they came, and count as forwarded once the new message has left); pasting files | should |
| A reminder for a forgotten attachment: the text speaks of one and none is there, in English or German | later (built) |
| Dragging messages from the list | later (**today** built: while a message of the list is dragged, "Drop here to attach" lies over the form; "Attach to the message being written" in the menu of a message does the same. Everything chosen goes along, each message once) |

Attachment cards sit above the body: file-type icon, name with ellipsis, size, remove button. The strip wraps to three rows, then scrolls. A reply does not carry the attachments of the original; inline images in the quote are kept.

### 9.2 Limits

- The server announces the limits (2.2). On mailcow the message limit is expected to be 104,857,600 bytes (read from configuration, unverified). One upload is bounded by `Hosting:MaxUploadSize` and by the reverse proxy, which must not allow less.
- **Today** the mail server names its limit in the greeting (`SIZE`); cowlook asks once an hour and tells the form with the senders (`maxMessageBytes`). Files that cannot fit are not uploaded, and a notice says how much room is left. The server repeats the check when the message is sent, which matters for forwarded files. The estimate counts the files exactly and the text as short as it can be, so nothing is refused that would have left. Without an answer of the mail server only the limit for one file holds. A draft holds at most as many files as the server announces, and uploads are refused while its disk is almost full.
- Before uploading, the client estimates the encoded size as the server does (07 section 8.3). A file that takes the message over the limit is refused before any upload: "<name> (<size>) is too large. This mail server accepts messages of up to <limit> in total; you can still add about <rest>."
- Folders cannot be attached. An empty file is accepted. The mail server has the last word (12.4).

### 9.3 Upload and progress

1. Upload starts when a file is added, not at send. Two uploads run in parallel; the rest queue.
2. The `transfer` module (11) sends the file from the browser directly to the server, one file per request, and reports progress. The bytes never enter .NET (D-31).
3. Card states: queued; uploading, with progress bar and the remove button acting as cancel; attached; failed, with the reason and "Try again" and "Remove". No progress for 60 s counts as failed.
4. The card shows the name, size and media type the server returned.
5. Send while uploads run: Send waits for them and shows the overall progress with "Cancel" (should). The must-tier fallback is a disabled Send with the reason.

### 9.4 Removal

The remove button, or Delete or Backspace on a focused card, removes the attachment without a question. A toast "Attachment removed" with "Undo" is should. Uploaded files belong to the draft and are deleted with it.

### 9.5 Large files

A file must fit into one request in R1; after a network failure "Try again" starts from the beginning. Uploads continue while the session is parked. Reloading or closing the page during an upload triggers the browser's leave warning (11.6).

## 10. Message options and timed sending

| Feature | Tier |
|---|---|
| Undo send | must |
| Importance high or low: two toggles that exclude each other, stored in the draft; the server writes the header | should |
| Schedule send | after R1 (built, 10.3) |
| Receipts | **today** built, 10.2 |
| Signing and encryption | **today** built, 10.5 |
| Reply-to for a single message | later (**today** built: "Send answers to another address" in "More actions" shows a field "Reply to" for up to ten addresses. It takes the place of the reply address of the sender, and is kept when a draft is continued in another program) |

### 10.1 Importance

As in the table above (07 section 9.1).

### 10.2 Receipts

**Asking for one.** "Ask for a read receipt" in the menu of the compose form; a sign beside the subject shows it. It is part of the draft and becomes `Disposition-Notification-To` with the address of the sender (RFC 8098). Many programs ignore it.

**Answering.** A message that asks shows a bar with the name of the sender, "Send receipt" and "Do not send". Settings, Reading decides what happens (`mail.reading.receipts`): ask every time (the default), send one without asking, or never and without a question. Rules that hold with every setting:

1. One answer for each message. It sets the keyword `$MDNSent` at the mail server, "Do not send" as well, so no other program asks again (RFC 3503).
2. Only the sender gets one without a question. If the request names another address, the bar says so and asks, also with "without asking".
3. Messages in Sent, Drafts and Junk, one's own, and requests with more than one address never ask.
4. The receipt says that the message was opened, in the language of the settings, and nothing about the content, the program or the computer. It leaves from the address the message was written to. It is not kept in Sent and does not appear in the Outbox. If the mail server refuses it, the bar comes back with a note.

Delivery receipts are not built: they would come from the mail servers on the way, and few still send them.

### 10.3 Schedule send (after R1)

**Today** it exists, because the app password now outlives an ordinary sign-out (D-124). A menu beside Send offers this evening, tomorrow morning, Monday morning and a time of one's own, at most a year ahead. The message waits in
the Outbox, where it can be stopped; the draft is then editable again, sent at once with "Send now", or given another time with "Change time". Without a sign-in for 31 days the access ends and the message goes back to the drafts.

A scheduled message needs a credential when it is due, long after the user has left, and R1 keeps none for that (07 section 8.4). The flag `send.sendLater` is off, and "Schedule send…" appears nowhere.

**Full design (after R1, if needed),** where the operator permits work while signed out: Send becomes a split button with "Schedule send…". A dialog offers "Tomorrow morning", "Monday morning" and "Custom time" in the user's display zone. The message is listed in the Outbox as "Scheduled <time>" with "Send now", "Change time", "Edit" and "Cancel send"; its draft is read-only meanwhile. There is no reduced form that works only while the user stays signed in.

### 10.4 Undo send

1. The interval is the user's setting, 0 to 30 seconds, default 5 (Q41). The server holds the delay. The message is sent after it even if the browser is closed or the user signs out (D-105).
2. The surface closes when the server has accepted the operation, and a toast "Sending…" with "Undo" appears at the bottom of the message list. It stays for the interval, at least 5 seconds, and shows the remaining time.
3. "Undo" cancels the operation, and the draft reopens with its content intact. If submission has begun, the toast says "The message was already sent."
4. With interval 0 the toast has no Undo. In both cases it ends with "Sent" for 2 seconds, or turns into a notification of 12.3.
5. The toast follows `ui-01` 11.4: it is reachable by region cycling, and its Undo is an entry of the undo stack, so Ctrl+Z outside text fields triggers it while it is the latest entry.

### 10.5 Signing and encrypting (WP-221)

**Today** the toolbar of the form has "Encrypt" and "Sign" for whoever has a key of their own, and wherever one of the two is on. A setting signs new messages from the start; the answer to a message that came encrypted is encrypted from the start. A line below the toolbar says what will happen, for whom a key is missing, and whose key nobody vouches for. "Ask their mail servers" looks in the key directory of each domain (Web Key Directory).

1. S/MIME or OpenPGP is chosen by itself: the one for which every recipient and the sender have a key, S/MIME if both would do.
2. Nothing leaves with less protection than was asked for. While a key is missing, Send is off, and the server refuses it as well. If the key is locked, the form asks for the passphrase and then sends.
3. The message is built, signed and encrypted when Send is pressed, because only this session has the key. The outbox sends exactly this file. If it is lost, the draft comes back and nothing is sent in its place.
4. An encrypted message names the key of everybody who can open it, so everybody in Bcc gets a copy of their own that names only their key and that of the sender. The message itself leaves first; the copies follow, and undoing takes them back as well. If one of them is refused, a notice names that person, and there is no draft to return to, because the message has left. 20 hidden recipients are the most, because each copy carries all files.
5. The subject is encrypted as well, and everybody else sees `[...]` (RFC 9788, with the mark `protected-headers` that older programs look for). A setting turns that off (`mail.compose.hidesSubject`, on), and then the form says that everybody can read the subject. With S/MIME the subject also stands above the text, because Outlook and phones mostly do not know a protected header; cowlook and others leave that line out. Subject, sender and recipients are in the signature too, so nobody can change them unnoticed. Not the date, which is written anew when a message leaves at another time than planned.
6. The copy in Drafts is encrypted for the writer alone, the one in Sent for the writer and the recipients. Until it is sent, the text lies encrypted with the key ring of the server in the database; files that were attached lie as they are in the data directory.
7. Turning encryption off for an answer asks first, because it can quote what came encrypted.
8. An OpenPGP message carries the public key of its sender along (header `Autocrypt`), so that the answer can be encrypted.

9. The outbox shows `[...]` for a message with a hidden subject, because it lies readable in the database.

Not built: one key for several addresses of a person.

## 11. Drafts

### 11.1 The compose model

The draft resource is defined in 05 section 5.8. **Today** it is one document that is saved as a whole. For compose it consists of: a client-minted id and the account; the sender (address, name, optional identity, `senderVerdict`); recipients, subject and importance; the format; the source message and the kind of answer; the quote state (8.6); the attachments; the version (`etag`), the precondition of every save; the state of the copy in the mailbox (`mailboxCopy`, 11.3); and `lockedByOperationId` while a send owns the draft. The version changes with the content only, not with the copy or the lock. The body is a separate resource that only the editor module touches.

### 11.2 Autosave

1. A session starts pristine. Nothing is stored until the first modification by the user; that save creates the draft under its client-minted id. A new message or a reply that is closed untouched leaves nothing behind.
2. After a modification the client saves 3 seconds after the last change, and at the latest 30 seconds after the first unsaved change.
3. It saves at once when the session is parked, closed or sent, on Ctrl+S, and when the page becomes hidden or is left. The last one uses a keep-alive request and is best effort (unverified, G12).
4. One save per draft is in flight at a time. Header fields are saved by the typed API client, the body by the editor module. Every save carries the version as precondition and returns the new one. A failed save is repeated with the same content; that is safe, because a save that did arrive has changed the version, and the client then compares (11.5).
5. The client keeps no copy of draft content in browser storage. If the browser crashes, only what was typed since the last save is lost.

### 11.3 When a draft reaches the mailbox

**Today** the copy follows 30 seconds after the last change and when the form closes, not when a session is parked. Deleting it in the Drafts folder with cowlook deletes the draft. If the copy fails, it is tried again, and the Drafts folder shows how many drafts are in cowlook only, with
a way to open each of them. The status text of the form does not say so. The copy names the hidden recipients, so nobody loses them who goes on writing with another program.

**A draft of another program.** Opening it from the Drafts folder makes a draft of cowlook with its files kept on the server; the first copy takes the place of the original. If nothing was changed the original stays, **also when somebody presses "Discard"**: cowlook does not delete
what it has not changed. It can be deleted in the list.

Autosaves go to cowlook's store only. The server writes the draft to the Drafts folder of the mailbox, replacing the previous copy (04 section 10.4): when it has not changed for 2 minutes; at the latest 10 minutes after the last copy while changes continue; at once on Close, on parking and on "Save draft"; and at once when a send of the draft waits, fails or becomes undecided and no current copy exists. A pristine draft is never copied. Discarding and completing a send remove the copy.

- **Opening the copy opens the draft.** The copy carries the draft's id, so a row of the Drafts folder leads to the open draft with its attachments and quote, also in another browser (04 section 10.4).
- If the copy fails, for example because the mailbox is full, the draft stays safe in cowlook's store and the status text says "Saved in cowlook, but not in the mailbox: <reason>". The Drafts folder then has a notice row at the top, "N drafts are saved in cowlook only", which lists them and opens the chosen one (must: a draft must never be out of reach).
- A message that another mail program stored in the Drafts folder is imported when it is opened: its body is loaded as an editor-safe rendition (8.6) with the message bar "This draft was written in another mail program. Its formatting may be simplified." (must: such drafts exist at the cut-over from SOGo). The message in the mailbox is replaced only after the user changed the draft. Where the operator has switched quote editing off, it opens in its plain-text form.

### 11.4 Feedback

The status text at the right end of the subject row:

| State | Text |
|---|---|
| a save takes longer than 1 s | "Saving…" |
| saved | "Draft saved at <time>" |
| a save failed and is retried (after 2, 4, 8 … at most 60 s) | "Not saved. Trying again…" in the warning colour |
| offline | "Not saved. No connection." |
| conflict | "Not saved." plus the message bar of 11.5 |

Routine saves are not announced to assistive technology; failures and conflicts are.

### 11.5 Conflicts

A conflict exists when an open draft has unsaved changes and a save is refused because its version is stale (`state-mismatch`): the draft is open in another tab or window, or another mail program changed it in the Drafts folder. Autosave pauses and nothing is merged silently. Without unsaved changes the newer version is loaded when the event stream reports a change, and a status message says so.

**Today** a changed draft offers "Keep mine" and "Take the other"; one that was deleted or sent elsewhere only says that it is gone. Being sent is part of the version: once somebody has pressed Send, no save of another tab and no second Send changes anything (07, 8.3).

| Situation | Message bar | Actions |
|---|---|---|
| Changed elsewhere | "This draft was changed in another window or mail program." | "Keep my version" (saves over the other one), "Load the other version" (drops local changes), "Save mine as a new draft" |
| Deleted elsewhere | "This draft was deleted elsewhere." | "Save as a new draft", "Close" |
| Sent elsewhere | "This message has already been sent." The form becomes read-only | "Close" |

When the session ends, the shell's overlay (11 section 12.4) covers the application and keeps the compose session while the user signs in again in another tab; saves resume afterwards. Text that was never saved is lost if the overlay gives up after its grace period.

### 11.6 Close and discard

| Action | Trigger | Effect |
|---|---|---|
| Close (`compose.close`) | Esc when no list, menu or dialog is open; closing the session's tab | The draft is saved and the surface closes. A pristine session vanishes. A toast "Draft saved" with "Reopen" is should. If the save fails, a dialog offers "Try again", "Close and lose the changes" and "Cancel" |
| Discard (`compose.discard`) | The bin button | A pristine session closes at once. Otherwise a dialog asks "Discard this draft?" (must). Discard deletes the draft, its uploads and its copy in the mailbox. A toast "Draft discarded" with "Undo" is should |
| Leave the page | Reload, closing the browser tab, navigation away | The browser's leave warning is armed while a session has unsaved changes, running uploads or a send the server has not yet acknowledged |

Esc closes and never deletes. It acts on one layer per press: first an open list, menu or dialog, then the toolbar (back to the text), then the surface. On close, focus returns to the message list row or to the element that opened the surface.

## 12. Sending

### 12.1 Checks in the client

In this order; the first failure stops the send and moves focus to the cause:

1. The From row holds one committed address, and its check is finished and not denied (5.4).
2. There is at least one recipient, no invalid chip, and the recipient limit is kept (6.5).
3. The size estimate is within the limit (9.2).
4. Uploads have finished, or Send waits for them (9.3).
5. An empty subject is confirmed (section 7, should).

The server repeats every check before it queues the message (07 section 8.3).

### 12.2 Hand-over

1. The client waits for a running sender check, saves the draft and holds its version.
2. It asks the server to send the draft at that version. **Today** the draft itself makes a repeated request harmless (07, 8.3), so there is no operation id. The request contains no header and no sender text; the server builds the message from the stored draft (D-19).
3. The Send button shows progress and the form is read-only until the server has accepted the operation. Only then does the surface close.
4. If the server refuses in its checks, nothing is queued; the form stays open and shows the problem at its field (12.4). After the correction Send uses a new operation id.
5. If the request gets no answer, the form stays open with "The message could not be handed to the server." and "Try again", which repeats the request **with the same operation id** and therefore cannot create a second message. After 10 seconds without an answer the user can "Cancel"; the client then reads the operation by its id to learn whether it exists.
6. An operation that ended as failed or cancelled is never revived: sending the draft again is a new operation (07 section 8.3).

### 12.3 What the user sees while the operation runs

**Today** the states have toasts, which stay in new tabs while a decision is open, and rows in the Outbox; drafts carry no marker in the list.

States and stages are defined in 05 section 5.9 and 07 section 8.2. While an operation is not finished it is listed in the Outbox (12.6), and its draft carries a marker in place of "[Draft]" (`ui-02` 8.5, 9.2). A send that goes wrong is therefore found after the toast is gone and in the next session.

| State | Marker | Other feedback |
|---|---|---|
| `scheduled` (undo interval) | "Sending" | toast of 10.4 |
| `queued`; `running` until the server accepts | "Sending" | toast "Sending…" without Undo |
| `waiting`, retry after a temporary failure | "Waiting to send" | after the first failed attempt the toast says "Not sent yet. cowlook keeps trying."; the opened draft offers "Cancel send" |
| `waiting`, login refused | "Waiting for the mail server" | none while it is tried again; "Cancel send" is possible |
| `failed`, access withdrawn at mailcow (D-122) | "Not sent" | at the next sign-in: "<subject> was not sent, because your access was changed in mailcow. It is in Drafts." |
| `running` after acceptance, `done` | the draft disappears; the copy appears in the Sent folder; the original gets its replied or forwarded mark | toast "Sent" |
| `done` with the warning `sent-copy-not-saved` | none; the message is sent | notification "The message was sent, but no copy could be stored in <folder>: <reason>." with "Try again" and "Download copy" while the server keeps the message. The message is never sent again for this reason |
| `failed` | "Not sent", danger colour | a notification that stays until dismissed: "Not sent: <reason>" with "Open draft". The draft is editable again and shows the reason and the server's text in a message bar |
| `unknown` | "Check sending", warning colour | a notification that stays, with "Review" (12.5) |
| `canceled` | an ordinary draft | |

Opening a draft that an operation holds shows it read-only under a message bar with the state and the actions the state allows. Unfinished, undecided and failed sends are part of the start-up data, so their markers and notifications return in the next session.

**Signing out with unsent messages (D-105).** cowlook goes on trying without a session for at most 24 hours after the message was due, and says so before signing out (must): "1 message has not left yet. cowlook keeps trying to send it for up to 24 hours. If that fails, you find it in Drafts." with "Sign out" and "Stay". Messages inside their undo interval do not cause the question. **Today** the question comes at "Sign out" for messages that are being repeated, and at "Sign out everywhere" also for those that were put off.

**After 24 hours** the state is `failed`: "Not sent: the mail server could not be reached within 24 hours." The draft is in Drafts with everything in it, and Send starts anew.

### 12.4 Errors

The codes are those of 05 section 3.10, the mapping of server replies is in 07 section 10. "Not queued" means that the form is still open.

| Cause | Code | Result | Message | Where the user fixes it |
|---|---|---|---|---|
| Sender refused | `sender-not-granted`, `sender-denied`, `sender-invalid`, `sender-enforcement-unavailable` | not queued, or failed | 5.7 | From field |
| One or more recipients refused at submission | `recipient-refused` | failed; nothing was sent to anyone | "The mail server refused: <address> (<server text>). The message was not sent to anybody." with **"Send without <address>"** and "Open draft" | the refused chips are marked invalid |
| Too many recipients | `too-many-recipients` | not queued, or failed | the limit and the actual number | recipient fields |
| Message or attachment too large | `message-too-large`, `payload-too-large` | not queued, or failed | "The message is larger than the mail server accepts (<limit>)." | attachment strip |
| A forwarded file no longer exists in the mailbox | `attachment-unavailable` | failed | "<name> is no longer in the original message. Remove it or attach it from your computer." | attachment strip, the card is marked |
| Refused for its content (spam or virus check) | `message-refused` | failed | "The mail server refused the message: <server text>." | body, attachments |
| Sending limit of the mail server or of cowlook | `rate-limited`, `queue-full` | retried, or not queued | "The mail server limits how much you can send. The message is sent later." or "Too many messages in a short time. Try again in a moment." | wait |
| Mail server unreachable or busy | `provider-unreachable`, `provider-busy` | retried, after 24 hours failed | "The mail server cannot be reached. cowlook keeps trying." | wait, or "Cancel send" |
| cowlook's access to the mail server ended | `account-needs-auth`, `account-unavailable` | waiting, after 24 hours failed | "cowlook has no access to the mail server at the moment. Sign in again to send this message." | sign in again |
| The draft changed after Send was pressed | `state-mismatch`, `draft-locked` | not queued | "The draft changed in another window. Check it and send again." | 11.5 |
| A field is invalid for the server | `validation-failed` | not queued | the field's message | the named field |

Messages that the mail server accepts and a later hop refuses come back as non-delivery mail in the Inbox.

### 12.5 The unknown outcome

If the connection is lost after the transfer of the message data began, nobody can tell whether the mail server accepted the message, and it is never repeated automatically (D-18; 07 section 8.9). The "Review" dialog says: "The connection to the mail server was lost while this message was being transferred. cowlook cannot tell whether it was sent." with subject, recipients and time, and offers:

- "Send again" (`sendAgain`): "Recipients may receive the message twice." The same bytes with the same Message-ID, so that receivers which remove duplicates can do so.
- "Mark as sent" (`treatAsSent`): the copy is stored in the Sent folder; nothing is submitted.
- "Keep as draft" (`returnToDraft`): the draft becomes editable.

If synchronisation sees a message with that Message-ID in the account, the server settles the question itself and the notification changes to "The message was sent." On mailcow this happens only when the user was a recipient, or when another program or cowlook itself has stored the copy (**today** built: the decision is recorded as `arrived`). The state persists over sessions until it is resolved.

### 12.6 The Outbox

**Today** it is a small dialog behind an entry at the end of the folder pane that appears while something waits. It offers "Cancel send", "Send now" and "Change time" for what waits, "Open draft" for what failed, the three answers of 12.5 for an unknown fate, and "Store again" where the message went out and its copy for the Sent folder was lost. A sent message can be
looked at. What needs somebody stays seven days.

The Outbox is a virtual folder (`ui-02` 7.2). It answers one question in one place: what has not left yet?

- Content: every send operation of the account in the states `queued`, `running`, `waiting`, `failed` and `unknown`, newest first. Messages inside their undo interval are left out, so that the node does not flash with every send.
- Row, in the row template of the message list: recipients, subject, the marker of 12.3 in place of the date group, and the time of the last change. No preview, no date groups, no conversations. Selecting a row shows the draft, read-only or editable according to its state, with the message bar.

| State | Actions on the row, in the context menu and in the message bar |
|---|---|
| `waiting`; `queued`, `running` while the operation is `isCancellable` | Cancel send |
| `failed` | Open draft, Discard |
| `unknown` | Review |

- The client reads one list, `GET outbox`: unfinished sends, and failed ones until their draft is changed, sent again or discarded, at the longest **seven days** (05 section 5.9). The draft itself stays.
- R1.2: invitation mail that cowlook itself sends (scheduling mode `client`, `ui-05`) has no draft. Its rows open the event instead.

## 13. Reply, reply all and forward

### 13.1 The seed

The client opens the surface at once, with skeleton placeholders in the header rows, and asks the server for a seed for the message and the kind (`drafts/actions/seed`, 05 section 5.8). It contains the proposed sender with its reason, `addressToCheck` (5.6), the From suggestions, the signature id, To and Cc, the subject, the description of the quote block, the attachments carried over and the format. The seed does not wait for a sender check. It is not stored as a draft before the first modification. If the request fails, a message bar offers "Try again".

### 13.2 Recipients

Own addresses are: the mailbox address, the addresses of all usable fixed identities of the account, the remembered addresses, the address the message was delivered to, and the address chosen as sender. The reply target is the Reply-To of the original if present, otherwise its From. Addresses are compared by the match key of 07 section 3.2; an address with a plus tag counts as own when its base address does. The first display name found is kept.

| Kind | To | Cc |
|---|---|---|
| Reply | the reply target | empty |
| Reply to a message the user sent | the original To | empty |
| Reply all | the reply target, then the original To without own addresses | the original Cc without own addresses and without addresses already in To |
| Reply all to a message the user sent | the original To | the original Cc |
| Forward | empty | empty |

If removing own addresses would leave To empty, the original From is used, and failing that the removal is skipped. The Bcc of an own sent message is never carried over. A reply to the posting address of a mailing list is later. Keeping the To recipients on the To line mirrors Outlook as remembered (unverified).

### 13.3 Identity

The sender is chosen by 5.6. For a message in a shared mailbox (visible through the shared namespace, D-94) the delivery address is the shared mailbox's address; it is chosen if the user may send from it, and the Sent copy goes to that identity's Sent folder (07 section 6.7).

### 13.4 Subject, body and attachments

- Subject: "RE: " before the original subject for replies and "FW: " for forwards, in every interface language. No prefix is added when the subject already starts with one of the same kind, also a localised one such as "AW:" or "WG:".
- Body: one empty paragraph with the caret, then the signature for replies, then the quote block. cowlook writes above the quote (Q44).
- Threading headers are set by the server. The replied or forwarded mark on the original is set after the mail server accepted the message.
- A `mailto:` link in a message opens a new message with the recipients, subject and text of the link; it never sends by itself. **Today** the server writes such a link as `mail/compose/new?link=…`, so no script is needed in the frame of the message, and it opens the form in a window of its own (3.3). The tooltip shows the link as the sender wrote it. Cc and Bcc of the link are filled in too and can be seen; a file it names is ignored, because it would come from the computer of the reader.
- "Open mail links here" on the page Compose and reply asks the browser to open every `mailto:` link in the same way (`registerProtocolHandler`). The browser asks the person and does not tell cowlook the answer. Safari cannot do it, and there the section is missing.

**Today** "Edit as new" in the menu of a message opens the same message as a new one: its recipients, also hidden ones, its subject without a prefix, its text without a frame, its files and its importance. It answers nothing, leaves from an own address and gets no signature, because the text has one already. A message that came encrypted is encrypted again.

## 14. Keyboard

The shortcuts that open compose are in `ui-02` 11.3. Inside compose all schemes, also "off", use the same keys, bound in the scope `compose` and allowed in text (11 section 6.4):

| Key | Effect |
|---|---|
| Ctrl+Enter | Send |
| Ctrl+S | Save the draft now |
| Esc | Close an open list, menu or dialog; otherwise close the surface and keep the draft (11.6) |
| Tab, Shift+Tab | Toolbar (one stop), Send, Discard, From, Name, To, Cc, Bcc, Subject, attachment strip (one stop), body |
| Tab in the body | Handled by the editor: indents a list item, otherwise inserts a tab stop |
| Alt+F10 | From the body to the toolbar; Esc returns to the caret |
| Left, Right, Home, End in the toolbar and in the attachment strip | Move between the items (roving tab stop) |
| Alt+Down; F2 on the From field | Open the From list; start typing an address |
| Delete on an attachment card | Remove it |

Single-letter shortcuts of the `web` scheme do not fire while focus is anywhere inside a compose surface. The surface lies inside the reading-pane region of the shell's region cycle (`ui-01` 12.1). Everything that could be dragged has a keyboard path (D-44). A user can write and send a message with an attachment and a typed sender address without a pointing device.

## 15. Accessibility

Target: WCAG 2.2 AA (D-44). 11 section 14 provides the mechanisms; this table adds the widget details.

| Part | Roles and names | Behaviour |
|---|---|---|
| Surface | a labelled region: "New message", "Reply: <subject>" | focus moves in on open (section 4, rule 2) and back to the invoking element on close |
| From field | a combo box with a list popup; its name contains the current sender and its state, for example "From: Anna Schmidt, support@example.com, not verified". The Name input is labelled "Name shown to recipients" | the line under the field is its description and a status region; a refusal is announced assertively |
| Recipient field | a combo box with a list box popup; chips are list items with a remove button each; invalid chips are marked invalid and described | additions, removals and skipped duplicates are announced, for example "Bob Miller added to To, 3 recipients" |
| Toolbar | a toolbar with labelled groups; toggles expose their pressed state | one tab stop; the overflow is a menu |
| Editor | a multi-line text box named "Message body" | formatting changes are announced where the engine supports it (unverified, G11) |
| Quote preview | a frame with a title | not in the tab order while collapsed |
| Attachment strip | a list; each card is named with file name, size and state | completion and failure are announced once per file |
| Draft status, toasts, notifications | status regions; actions reachable by keyboard | life time: `ui-01` 11.4; the undo toast: 10.4 |

No information by colour alone; the focus ring of `ui-01`; own rules for forced colours on chips, cards and the drop overlay; 44 px targets for remove buttons on coarse pointers; reduced motion honoured.

## 16. Loading, empty and failure states

| Situation | Behaviour |
|---|---|
| The seed of a reply or forward, or a draft, is loading | skeleton placeholders; on failure "The draft could not be loaded." with "Try again" |
| The account has no usable identity | cannot happen on mailcow: the mailbox's own address always exists. Elsewhere: "No sender address is available for this account." Send is disabled |
| The engine cannot be loaded | plain-text fallback (8.1) |
| An upload or a save fails; a conflict; an ended session | 9.3, 11.4, 11.5 |
| Offline | typing continues, autosave retries, Send is disabled, the leave warning protects the draft |
| A send fails or its outcome is unknown | 12.3 to 12.5 |

## 17. Deviations from the Outlook reference

| Outlook (R11 2.2, 2.6) | cowlook | Reason |
|---|---|---|
| Compose commands appear as tabs of the application ribbon while a draft has focus | One toolbar row inside the compose surface | One self-contained form for all surfaces and for phones |
| From is hidden until switched on, sits in the Send row, and another address is reached through "Other email address…" only | From is a visible row of its own and can be typed into; the mail server is asked on commit, and Send waits for the answer | The owner's requirement for REQ-ID-02 (D-21, D-106) |
| A typed address is remembered when used | Remembered, with its name, only after an accepted send; stored on the server | No clutter from mistyped addresses |
| The quoted original is editable content | An opaque block until the user chooses to edit it | D-34 |
| Schedule send | After R1 | 10.3 |
| Esc on a new message, discard dialog (unverified in R11) | Esc closes and keeps the draft; only the bin button deletes, after a question | Safe by default |
| Paste options (keep source, merge, text only) | One rich paste and Ctrl+Shift+V | R1 scope |
| Remote pictures in pasted content | Dropped with a notice | D-49 |
| Default font of a named product family | Generic sans-serif stack | D-43 |
| Dragging recipients between fields | Move commands on chips | D-44 |

SOGo parity (REQ-IMP-11): identities are kept, and an address no longer has to be set up as an identity before it can be used; signatures and editing the quoted text are kept; the placement options for reply text and signature are dropped; receipts, signing, encrypting and templates are later.

## 18. Components and client state

| Project (D-54) | Element |
|---|---|
| `Cowlook.UI` (11) | `ComposeEditor` with the engines behind `IEditorEngine`; `RecipientPicker`; `CommandBar`; the `transfer` and editor script modules; the vendored engine bundle |
| `Cowlook.UI.Mail` | `ComposeHost` with `ComposeForm`, `FromField`, `AttachmentStrip`, `QuoteBlock`, `DraftTabStrip`, `SendReviewDialog` |
| `Cowlook.Client.Core` | `ComposeStore` and `ComposeActions` (11); the form's view model with `SenderView`; `SenderCompletion` (the table of 5.4) and `DraftSaveScheduler` (11.2) as pure classes; `RecipientParser`; address syntax check; `OperationStore` and `IdentityStore` as inputs. No Razor; unit-tested without a browser (D-37) |
| `Cowlook.Contracts` | the draft, seed, sender-check and outbox types of 05; problem codes; capability flags |

## 19. Acceptance criteria

Sender (M1: 1 to 8; M2: 9 to 11):

1. On mailcow a new message shows the From row with the default identity. With the setting switched off the row is hidden, and it appears by itself as soon as the sender is not the default identity or not confirmed.
2. With a permission for `example.com`, typing `sales` and Enter in the From field sets `sales@example.com` without any identity having been created; exactly one sender check is requested. The message arrives with that address and the name shown beside it (requirements section 8, criterion 5).
3. With the remembered address `sales-2025@example.com`, typing `sales` and Enter still gives `sales@example.com`. With the identity `sales@shop.example.com` it gives that identity.
4. A changed name beside a typed address reaches the recipient, is stored with the draft, and is proposed when the address is used again.
5. A permission that no list shows works as well: an address of a domain outside the server is typed and sent from (G6).
6. An address without permission is refused by the check, not by the client. The line under the field names the reason, "Use <default address>" makes the message sendable with one click, and recipients, subject, body and attachments are unchanged, also after closing and reopening the draft.
7. Pressing Ctrl+Enter directly after typing an address sends nothing before the check has answered. No message ever leaves from an address other than the one shown.
8. A send whose sender the mail server refuses sends nothing, keeps the draft with the marker "Not sent" and an entry in the Outbox, and offers the choices of 5.7 when the draft is opened.
9. A reply to a message delivered through a catch-all starts with that address, if the server accepts it, and says so. If the server refuses, the reply starts with the default identity and one line names the reason; pressing Send during the check does not send from the default. A reply to a message delivered to an identity uses that identity.
10. After an accepted send from a typed address, the address and its name are offered under "Recently used" in another browser. After a denied send they are not.
11. Changing the sender replaces an untouched signature and leaves an edited one, with the message bar of 8.7.

Recipients:

12. The two paste examples of 6.4 produce the chips described there.
13. With a complete typed address that differs from the first suggestion, Enter commits the typed address.
14. Send is disabled without recipients, and pressing Send with an invalid chip sends nothing and focuses that chip.
15. Reply all to a message from A to the user and B with Cc C produces To: A, B and Cc: C. Reply all to a message the user sent to B with Cc C produces To: B and Cc: C.
16. When the mail server refuses one of three recipients, nobody receives the message, the refused address is named, and "Send without <address>" sends it to the other two.

Editor and attachments:

17. Every must command of 8.2 works by pointer and by keyboard, and the toolbar toggles reflect the caret position.
18. A reply sent without "Edit quoted text" contains the server's sanitised original; the editor module never received the original's markup. With quote editing switched off the command does not exist and the server refuses the rendition for the editor.
19. The body saved in the dark theme equals the body saved in the light theme for the same input. For content produced with the R1 toolbar and for the paste corpus of G11, the server's sanitiser reports no removal.
20. A 50 MB attachment uploads with visible progress while the interface stays responsive, and the .NET HTTP client never carries an attachment or a draft body. A file above the announced limit is refused before any upload request.

Drafts and sending:

21. A session closed without modification leaves no draft. A modified session is saved within 3 seconds after the last change; within 2 minutes without further change the draft is visible to another mail program. Opening that copy in a second browser opens the same draft, not a new one.
22. With one draft open in two windows, neither is locked; the window without unsaved changes shows the newer version, a stale save shows the conflict bar, and no content is overwritten without the user's choice.
23. A message with an attachment and a typed sender address can be written and sent with the keyboard alone, and a screen reader announces the sender state, added recipients and the result of the send.
24. Repeating the hand-over request with the same operation id results in one message. Sending again after a failure works from the same draft.
25. "Undo" inside the interval sends nothing and reopens the draft with identical content. Closing the browser or signing out inside the interval still sends the message.
26. Signing out while a message waits shows the warning of 12.3. The message leaves without a session when the mail server returns within 24 hours and the password was not changed meanwhile; otherwise it is in Drafts, marked "Not sent" with the reason, at the next sign-in.
27. When the connection is cut after the message data began, the operation becomes `unknown`, nothing is resent automatically, the draft shows "Check sending" in the next session, and each of the three decisions ends in the described state.
28. When the Sent folder cannot be written, the user is told that the message was sent, and no second submission happens.
29. When the mailbox is full, a saved draft can still be found and opened from the Drafts folder in a new session.
30. A failed send is still in the Outbox six days later in a new session.
31. Esc closes a compose surface and never deletes a draft; the bin button asks before deleting a modified draft.
32. No sender header, credential or token is present in any request that the compose client makes (REQ-ARCH-02).

## 20. Needs from the API

The numbers are used in section 11 of 05.

| # | Need | Served by |
|---|---|---|
| 1 | Start-up data: flags, limits, identities, permissions, remembered addresses, unfinished and recently failed sends | `bootstrap` |
| 2, 3, 4 | Identities and signatures; sender check; remembered addresses with name | `identities`, `signatures`, `senders/actions/check`, `remembered-senders` |
| 5, 6 | Draft with version, sender name, mailbox copy on request, discard with undo; body transfer by a script | `drafts` |
| 7, 8 | Seed with `addressToCheck`, also for a foreign draft; quoted original for the frame and for the editor | `drafts/actions/seed`, `quote` |
| 9 | Upload, delete and display of files; parts of messages by reference | `blobs`, `images/blobs`, attachment entries of a draft |
| 10, 11 | Send; read, cancel, resolve, retry the copy, download the message; failed sends of the last seven days | `outbox` |
| 12, 13 | Settings `mail.compose.*`; events for drafts, identities and outbox (D-107) | `settings`, event stream |
| 14 | Suggestions, directory search, suppression | `recipients` |
| 15 | Problem codes with refused recipients, missing files, limits, retry time, server text | 05 section 3.10 |

## 21. Needs from storage

For `architecture/06-data-model-and-storage.md`, whose section 14 refers to these numbers: 1 drafts and uploaded files as durable data (D-62); 2 the model of 11.1, with the link to the copy in the mailbox; 3 files of drafts and sends exempt from eviction; 4 discarded drafts recoverable for the undo period; 5 signatures with pictures; 6 and 7 nothing beyond 07 and 09.

## 22. Configuration needs

For `architecture/12-configuration-and-operations.md`, whose section 10 refers to these numbers: 1 `Hosting:MaxUploadSize`; 2 to 4 constants (body size, timing of the mailbox copy, restoring a discarded draft); 5 none in R1. Compose further depends on `Identities:AllowFreeFormFrom` and `Identities:WhenServerDoesNotEnforce`.

## 23. Open issues

| # | Issue | Depends on | Resolution used here |
|---|---|---|---|
| 1 | Whether the check predicts the real answer for every kind of permission, and the texts of refusals. | G6 | An untrusted answer counts as unverified; the real send decides and nothing is lost. |
| 2 | Engine behaviour: office paste, image handles, dark export, marker blocks, round trip of quoted text. | G11 | Fallbacks: Squire, light writing area, opaque quote. |
| 3 | Browser behaviour: save on leaving the page, pasted files, editor under the security policy. | G12 | Marked unverified where used. |
| 4 | Quoted foreign markup in the editor has no frame around it. | D-76; 10, 3.11 | Accepted for R1 with the stricter rendition and the operator switch. |
