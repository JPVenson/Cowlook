# UI-05 Calendar module

> cowlook | specification | 2026-12-28 | status: draft v2, reduced to the scope of R1; built with a grid of cowlook's own

### State of the implementation, 2026-12-28

The five views, creating and changing by pointer, keys and form, series, meetings, invitations in mail and reminders work. A paragraph that begins with **Today** says how the build differs from
the section around it. Tried in Chromium, Firefox and WebKit against Radicale, and in a browser against SOGo with two people of the test server. G10 was not run, nothing was measured on the reference devices, and nobody has tried a screen reader.

Not built: the link "Manage calendars in SOGo" (3.6).
Built beyond R1.2: new calendars, renaming and deleting them, week numbers, conflicts in the card of an invitation, use on phones.

This document specifies the appearance and behaviour of the calendar module, delivery **R1.2**. What R1 contains is fixed in `../plan/00-r1-core.md`. The grid itself is drawn by a wrapped open-source engine (D-110); section 2.5 says which rules of this document the engine must meet and which are target values it may miss. Everything around the grid is cowlook's own. The Outlook reference is described in `../research/12-outlook-web-calendar-ui-spec.md` (R12). Server-side behaviour belongs to `../architecture/09-calendar-and-contacts.md`, referred to as 09; the other architecture documents are cited by number in the same way.

No metric in this document was measured on a live reference. Pixel values are proposals until the capture session (WP-010); section 21 collects them. Behaviour that depends on a gating spike names the spike (G4, G10, G12).

## 1. Requirements covered

| Requirement | Where in this document |
|---|---|
| REQ-CAL-01 calendar module in the style of Outlook, beside mail | 3 to 10; agenda pane: 13 |
| REQ-CAL-02 one or many calendars from the connected back ends | 3.5, 11, 17 |
| REQ-IMP-08 calendar editing, recurrence, reminders | 7, 8, 9, 12 |
| REQ-IMP-09 invitations in mail and calendar (D-77) | 10 |
| REQ-UI-01, REQ-UI-05 look and feel, dark mode | 2.3, 2.5, 5, 6, 11.1, 14 |
| REQ-IMP-06, REQ-IMP-14 settings on the server, localisation | 4.2, 8.4 |
| REQ-IMP-11 parity with SOGo | 20 |
| REQ-IMP-15, REQ-IMP-16 keyboard, accessibility, narrow screens | 7.5, 16; 15 |
| REQ-ARCH-03 the client does not know the protocol | 17 |

## 2. Scope, releases and conventions

### 2.1 Scope

In scope is everything the user sees and does in the calendar module, plus three calendar-owned components hosted outside it: the invitation card in the mail reading pane (10.3), the reminders window (12) and the agenda pane (13).

Owned elsewhere: shell regions, design tokens and the command bar container (`ui-01-design-system.md`); the reading pane (`ui-02-mail.md`); the recipient picker (`ui-03-compose-and-identities.md`); the settings pages (`ui-04-settings-rules-and-view.md`); endpoints (05), tables (06), configuration keys (12); stores, routes and the command registry (11).

### 2.2 Labels

**R1.2** is required for the calendar delivery. *should* is built in R1.2 if everything required works. **after R1**, R2, R3 and *later* are not built and not prepared. R1 has one account per principal and SOGo as calendar back end.

### 2.3 Reference and deliberate deviations

The reference is the calendar of Outlook on the web as of December 2026 with the simplified command bar (D-43, R12). cowlook deviates in these points.

| # | Deviation | Reason |
|---|---|---|
| V1 | Agenda is a fifth entry in the view switcher. | It is the linear path for screen readers and later the phone default (D-120). |
| V2 | Selecting a time range opens a small form at once; the reference lets the user type into the grid. | A wrapped engine offers no text field inside the grid; the reference removed its quick form in 2025 and users miss it (R12 section 3). |
| V4 | A series can end after a number of occurrences. | Both back-end families carry it. |
| V5 | A "Change time" dialog and a keyboard move mode exist. | D-44 and WCAG 2.2 SC 2.5.7 require for every drag a path that works with single clicks. |
| V6 | The dashed outline means "response pending"; the hatched bar means "tentative". | The reference couples them in a way the evidence cannot separate (R12 section 2.2). |
| V7 | Hollow and hatched status bars are drawn with the text colour; events are at least 24 px high. | Non-text contrast and target size (16.6). |
| V8 | Own wording: Accept, Tentative, Decline, "Agenda pane", "Reminders". No Follow, charms, weather, work location, room finder or online-meeting provider features. | D-43. |
| V9 | One default calendar, chosen by the user. | R12 section 2.10 row 22. |
| V11 | The event form is an overlay panel inside the module; there is no pop-out window. | The component library advises against a dialog opened from a dialog (R13 section 2.2). |
| V12 | Calendar groups are accounts; there are no user-defined groups. | D-03. |
| V13 | Cancelled events show a struck-through title. | The reference rendering is unverified. |
| V14 | A narrow surface shows fewer day columns instead of scrolling sideways. | Simpler than two scroll directions. |
| V15 | An unanswered invitation is not placed in the calendar as tentative; it stays in mail until the user answers or adds it. | cowlook writes nothing to a calendar without a decision of the user (09, 10.3). Invitations from colleagues whom SOGo knows are in the calendar at once, because SOGo puts them there. |

### 2.4 Code placement

**Today** the components are in `Cowlook.Client/Components/Calendars`, the page is `CalendarPage`, and what needs no browser is in `Cowlook.Client.Core/Services/Calendars`: `CalendarService`, `DayLayout`, `LaneLayout`, `EventEdit`, `EventMove`, `RecurrenceText`, `Swatch`, `CalendarAddress`.

| What | Project (D-54) |
|---|---|
| Razor components and script modules of this document, the engine wrapper `EngineSurface` | `Cowlook.UI.Calendar` |
| Stores, view models, the pure library for grid time, and `Swatch` for calendar colours (`ui-01`, section 4.3) | `Cowlook.Client.Core` |
| The recurrence sentence, `RecurrenceText`, shared with the server (D-63) | `Cowlook.Text` |
| Data types, capability flags | `Cowlook.Contracts` |

The pure libraries have no Razor and no browser dependency. Their fixture suite is written before any calendar component.

### 2.5 What a wrapped engine must meet (D-110)

**Today** no engine is wrapped (`../plan/08-autonomous-decisions.md`, row 25). The table is still the list of what the grid has to do.

G10 shows the same week and month in EventCalendar, in FullCalendar standard and in a small prototype of an own surface, and fills in this table for each. An engine that meets every line of the first column is acceptable; the own surface is built only if it is clearly better. Sections 5 and 6 describe the target; where a rule is not named here as binding, the engine's behaviour is accepted.

| Subject | Binding | May differ |
|---|---|---|
| Views | Day with 1 to 7 days, work week, week, month; any first day of the week; the range the model names (4.1). The agenda is cowlook's own component | |
| Time | 24-hour wall-clock grid of the display zone. The engine gets local date and time without a zone and does no zone arithmetic; the clock-change days look as in 5.6. "Now" and "today" come from cowlook, not from the browser's clock | how a skipped or repeated hour is drawn |
| All-day events | in a lane of their own, never shifted by a zone; bars across days with a mark where they are cut | number of lanes before "+N", height, expansion of the lane |
| Overlap | events that overlap in time never cover each other's title; no event is lost without a "+N" that counts it | widening into free columns, highest number of columns |
| Scale | 60, 30 and 15 minutes (5.2); snapping to the step of the scale | exact heights |
| Colour | every colour comes from the CSS variables of `ui-01`; light and dark switch without a new start of the engine; working hours are shaded | gradients or borders for grid lines |
| Encodings | every R1.2 row of 5.9, drawn through a content template or class names cowlook supplies | thickness and pattern details |
| Card content | title, time or location by height, icons (5.8) | thresholds, alignment, number of lines |
| Month | bars and chips; "+N more" that reports the day; row height from the available space | the rule by which items are hidden |
| Pointer | select a range, move, resize at the end; one report at the end of the gesture; Escape cancels; an event with `canEdit` false does not move; the new position is taken back when cowlook says so | resizing at the start, fine step with Alt, look of the ghost, scrolling at the edge |
| Keyboard and names | every event can be focused in time order, carries the accessible name of 16.5, and reports Enter, Space, Delete, M and Shift+F10 | a cursor for empty slots (16.3) |
| Texts | no visible string of the engine's own; date labels come from cowlook | |
| Technology | MIT licence; a prebuilt bundle in one exact version, at most 0.25 MiB compressed, delivered by cowlook; runs under the content security policy of 10 without inline script or `eval` | |
| Speed | section 19 on the reference devices | |

## 3. Module layout

### 3.1 Regions

```
+--------------------------------------------------------------------------------------+
| shell header: search, settings, account                                (ui-01)       |
+----+---------------------------------------------------------------------------------+
|rail| pane toggle | Home | View | Help                                   (ui-01)       |
|    | [New event] [Day v][Work week][Week][Month][Agenda]                    [...]    |
|    +-------------------------+-------------------------------------------------------+
|    | <  December 2026  >     | [Today] [<] [>]  14 - 20 December 2026 v               |
|    |  M  T  W  T  F  S  S    +------+---------+---------+---------+---------+--------+
|    |  month navigator        | zone | Mon 14  | Tue 15  | Wed 16  |  ...             |
|    |                         +------+---------+---------+---------+---------+--------+
|    | v ana@example.org       |      | all-day lane                                   |
|    |   (x) Calendar          +------+---------+---------+---------+---------+--------+
|    |   (x) Team (Ben Roe)    | 08:00|         |         |         |                  |
|    |   ( ) Holidays          | 09:00| [card]  |         | [card]  |                  |
|    |                         | 10:00|         | [card]  |         |                  |
|    | Manage in SOGo          |      | time grid, scrolls vertically                  |
+----+-------------------------+------+------------------------------------------------+
```

| Region | Size | Notes |
|---|---|---|
| Left pane | 240 px | Collapsible with the shell pane toggle (`viewState.calendar.leftPaneVisible`). Resizing is after R1. |
| Month navigator | 7 columns, cells at least 28 px | 3.4 |
| Calendar list | rows 32 px | 3.5 |
| Surface header | 48 px | 3.3 |
| Surface | remaining space | Engine: time grid (5) or month (6). Own component: agenda (4.3). |

### 3.2 Command bar

**Today** there are no tabs. The bar has the pane toggle, New event, the five views (a menu on narrow screens) and one menu with synchronise now, one to seven days, the time scale, week numbers and declined events. Reminders are a button at the edge of the window (12); the settings are in the dialog of the shell.

The command bar is rendered from the command registry (D-37).

| Command id | Label | Control | Tab | Enabled when | From |
|---|---|---|---|---|---|
| `calendar.event.new` | New event | Primary button | Home | A writable calendar exists | R1.2 |
| `calendar.view.day` | Day, or "N days" | Toggle with menu "1 day" to "7 days" | Home, View | Always | R1.2 |
| `calendar.view.workWeek`, `calendar.view.week`, `calendar.view.month`, `calendar.view.agenda` | Work week, Week, Month, Agenda | Toggles | Home, View | Always | R1.2 |
| `calendar.view.timeScale` | Time scale | Menu (5.2) | View | Time-grid views | R1.2 |
| `calendar.reminders.show` | Reminders | Button with count | View | Always | R1.2 |
| `calendar.sync` | Synchronise now | Button | View | Always | R1.2 |
| `calendar.settings.open` | Calendar settings | Button, opens the settings dialog (`ui-04`) | View | Always | R1.2 |
| `calendar.calendar.add` | Add calendar (3.6) | | | | **today** built |
| `calendar.source.change`, `calendar.source.remove` | Change address or sign-in, Remove (3.6) | | | | **today** built |
| `calendar.filter` | Filter | | | | **today** built (4.4) |
| `calendar.view.dayPane` | Day pane | | | | after R1 |
| `calendar.print` | Print… | | | | **today** built (4.5), in the menu of the options |
| `calendar.view.split` | Split view | | | | **today** built (4.1), beside the views |

Exactly one view toggle is pressed. Commands that act on an event are listed in 7.7; they appear in context menus and the peek card, not in the bar.

### 3.3 Surface header

From left to right: **Today** button, previous and next icon buttons, the range title as a button with a chevron.

1. Today sets the anchor date to today in the display zone, keeps the view and scrolls a time grid so that the current time is visible.
2. Previous and next move by the step of the view (4.1).
3. The range title opens a popover with the month navigator (3.4). Choosing a date there sets the anchor date.
4. A 2 px indeterminate progress bar under the header shows that a window is being loaded. Message bars for errors and notices appear between header and surface.

### 3.4 Month navigator

`MonthNavigator` is a cowlook-owned component (D-73): the library's `FluentCalendar` makes each day a tab stop, cannot open days of the adjacent months and derives "today" from the browser clock. `FluentDatePicker` stays in use for date fields in forms.

| Aspect | Specification |
|---|---|
| Structure | Title button with month and year, previous and next month buttons, one row of weekday initials, six week rows. The first day of the week comes from the user setting. |
| Today | Filled circle in `colorBrandBackground` with `colorNeutralForegroundOnBrand` text, computed in the display zone. |
| Visible range | Days shown on the surface have a `colorBrandBackground2` band; adjacent-month days use `colorNeutralForeground3`. |
| Click on a day | Sets the anchor date and keeps the view. Days of adjacent months work the same way and page the navigator. |
| Title button | Switches to a grid of twelve months with a year stepper; choosing a month returns to days. |
| Paging | Paging the navigator does not move the surface. Moving the surface pages the navigator to the anchor's month. |
| Keyboard | One tab stop. Arrow keys move by day and week, Page Up and Page Down by month, Home and End to the ends of the week, Enter or Space selects. |
| Semantics | `role="grid"` named with month and year, `gridcell` per day, `aria-selected` on days in the visible range, `aria-current="date"` on today. |

Hover preview and week numbers are after R1. The navigator needs no server data and never shows a loading state.

### 3.5 Calendar list

**Today** the menu of a calendar has: show only this, make default, its reminders on or off, "Others see when I am busy here" where the server lets the owner choose that (02, 6), move up and down, rename, delete (not for the default one, and only where the person may manage it) and the fifteen colours. There is no "Automatic" and no choice of a custom colour, but one another program set is shown. A plus in the header creates a calendar. Whoever has added a mailbox with calendars (`ui-04`, 12.3) sees the address of each mailbox above its calendars, the own one first; "Move up" and "Move down" stay inside a mailbox, "Add calendar" asks for the mailbox, and wherever a calendar is chosen, one of an added mailbox has the address in brackets. Whoever has one mailbox sees no address.

**Order.** One group, headed by the account's address: own calendars first, the back end's default calendar on top, then calendars shared with the user. The user changes the order with Move up and Move down. Order, visibility and colour are per-user calendar metadata held by cowlook (09, 11.3).

**Row.** Height 32 px. From the start: a 16 px colour circle (filled with a check mark when shown, outlined when hidden), the name with ellipsis, for a shared calendar the owner's name in caption style, a Warning icon when the last synchronisation failed, and a "More" button that appears on hover and focus and is always visible on touch devices. The whole row is one control with `role="checkbox"`; a click or Space toggles visibility. The accessible name is "name, owner, read-only" with absent parts left out.

| Entry of the "More" menu | Applies to | From |
|---|---|---|
| Show only this | all | R1.2 |
| Colour: Automatic, 15 swatches in the order of 11.1 | all | R1.2 |
| Move up, Move down | all | R1.2 |
| Set as default calendar (`calendar.defaultCalendarId`) | writable calendars | R1.2 |
| Custom colour, Rename, Details, Delete calendar, Remove from list, Refresh now | | after R1 |
| Export | "Save as a file": an `.ics` file with the events and tasks; a ZIP file with both if some entries cannot be read | **today** built |
| Sharing and permissions | 11.8 | **today** built |

**States.** While the calendar list is unknown the pane shows three skeleton rows. An account without calendars shows "No calendars". When the back end cannot be reached the group shows a Warning icon and the text "Not connected"; its calendars remain listed and their cached events remain visible but cannot be edited.

### 3.6 Add calendar

**Today** the plus at the head of the calendar list opens one dialog, "Add calendar", with four choices. The fields below them belong to the choice.

| Choice | Fields | Result |
|---|---|---|
| New calendar | name | An empty calendar at the own server. Missing if that server creates none |
| From the web | address, name (optional) | A read-only calendar. Without a name it gets the one it calls itself, else the host |
| From another calendar server | address, user name, password | Every calendar of that user, with the host in small letters behind the name. Events and tasks can be written |
| From a file | one or more `.ics` files up to 10 MB each, one of the calendars that can be written | The events of the files, copied into that calendar. The dialog counts along and says at the end how many were imported, were there already or could not be stored, and names the files that could not be read |

**Dropping files.** Files can be dropped anywhere on the page. While they are held over it a frame says so; a calendar in the list is marked and becomes the target. The same dialog opens, without the choice of a kind, with the files and the calendar filled in and the focus on "Import": nothing is stored before that click, because there is no undo. The open dialog takes further files. Dropping is an addition; everything works with the field for files (D-44).

- The dialog stays open until the server has read what was entered ("Checking…"), and says below the fields what is wrong. The text names the usual mistake: the address of the page instead of the file, an account password where an app password is needed. The focus goes to the field that has to change.
- A calendar whose source fails keeps its events and gets a red mark in the list. The mark says since when it is out of date and why. A source without any calendar stands below the list, so that it can be removed.
- The menu of such a calendar has two more entries: "Change address" or "Change sign-in" (the same dialog without the choice; the old address or password is never shown), and "Remove" or "Remove this server" with a question. Removing changes nothing where the calendars come from. "Delete calendar" is missing there.
- Name, colour, order and visibility are changed as for every calendar and stay in cowlook. Reminders are off for a calendar from the web and on for those of a server.
- Nobody can be invited from there, and an invitation from the mail is never stored there. A meeting in such a calendar can be read but not answered, and not moved to another server.

**Birthdays and holidays.** Two more choices of the dialog need no address. "Holidays" asks for a country or a state; the one the time zone suggests is chosen at the beginning. "Birthdays" collects everybody in the address books whose birthday is known, with the year of birth behind the name, and follows changes within a minute; it is offered only once. cowlook writes both itself, one year back and three ahead, as whole days on which nobody is busy (rows 167 and 171 of `../plan/08-autonomous-decisions.md`). They are read-only. Reminders are off, as for every calendar from the web; switched on, a birthday reminds at nine in the morning.

The calendar of a colleague is in 11.8.

## 4. Views and navigation

### 4.1 Views

| View | Shown range | Step of previous and next |
|---|---|---|
| Day | N consecutive days starting at the anchor date, N from 1 to 7 | N days |
| Work week | The configured work days of the week that contains the anchor date | 1 week |
| Week | 7 days starting on the configured first day of week | 1 week |
| Month | The whole weeks that cover the anchor's month, 4 to 6 rows | 1 month |
| Agenda | A list grouped by day, from the anchor date forward | 1 week |

All five are R1.2.

**Today** "Split view" gives each visible calendar a time grid of its own, side by side, in Day, Work week and Week. Each has the name of its calendar in the colour of it above its days; the hours scroll together, and the lanes for whole days are equally high, so that the same hour is at the same height. A day is at least 72 pixels wide, and if there is no room for all calendars the whole scrolls sideways. The button is there from two visible calendars on and not on phones; the choice follows the person (`viewState.calendar.isSplit`).

- A click or a drag in the hours of a calendar makes the event there. If it is read-only the event goes to the default calendar.
- An event that is dropped in another calendar goes there, at the time it was dropped at; with the control key it stays and a copy is made there. A series goes as a whole after a question and keeps its times. A meeting with attendees does not go to a calendar of another mailbox (09, 9.4a). The end of an event stays in its own calendar.
- "+N" opens the events of that calendar only.

### 4.2 Navigation, persistence and formats

**Today** the display zone is always that of the browser. Times are written with 12 or 24 hours as `general.timeFormat` says. The addresses are in 11, section 4.4.

1. The view state consists of view, day count, anchor date, time scale and the set of visible calendars. View and day count are stored under `viewState.calendar`, the time scale as `calendar.timeScaleMinutes` (`ui-04`, 5.5 and 5.6), and visibility with each calendar (`isVisible`); all follow the user between browsers. The anchor date is not stored; the module opens on today.
2. The route of the module carries view and anchor date, so that reload, back and forward restore the view. The event form adds the event to the route (8.1). Route shapes are defined in 11.
3. Range titles are built from resource format strings per language: one day "Monday, 14 December 2026"; a range inside one month "14 - 20 December 2026"; across months "28 December 2026 - 3 January 2027"; month "December 2026".
4. Time labels follow the time format of the user settings (12 or 24 hours). Dates follow the UI language (D-41).
5. Settings read by this module: first day of week, work days, working hours, display time zone, default reminder, default calendar, show declined events, reminder style. Keys: `ui-04`, sections 5.2 and 5.5.

### 4.3 Agenda view

**Today** the list is not virtual: a button at its end reads later weeks. The rows are ordinary events with the same panel, keys and menu.

The agenda is a `Virtualize` list (D-31) over one flattened sequence of day rows and event rows. It is a cowlook component, not a view of the engine.

| Element | Specification |
|---|---|
| Range | Starts at the anchor date. The first request covers four weeks; the next four weeks are requested when the end of the list comes within one screen. |
| Day row | 32 px, sticky. "Today, Monday 14 December", "Tomorrow, ..." or the date. Today is always listed, with "No events" when empty; other empty days are skipped. |
| Event row | 48 px. Time column of 72 px (start over end, or "All day"), 4 px status bar with the encodings of 5.9, title with icons, second line location and calendar name. An event that covers several days appears on each day with "day 2 of 3". |
| Interaction | Click opens the peek card, Enter opens the event, the context menu is the one of 7.7. There is no drag. |
| States | Loading: six skeleton rows. Empty: "Nothing is scheduled in the next four weeks" and a New event button. Failure: message bar with Retry; rows already loaded stay. |

### 4.4 Filter and search (after R1)

**The filter (today).** A menu in the command bar with groups of which each has one choice: all events, those without other people, meetings, or invitations without an answer; busy and free, or only one of them; single events and series, or only one of them; and one of the categories the events on the screen have, if they have any. What does not fit is left out of every view and of the panel for a full day. A bar above the days says how many events are hidden and has "Show everything". The filter stays while somebody goes to mail and back and ends with the session, because a calendar that hides something next week without a reason in sight is dangerous. It does not touch the search, the agenda beside mail, reminders or conflicts.

**The search (today).** The field in the head, or `/`, looks in every calendar with events, also in hidden ones and those of colleagues, for events that contain all words in the title, the place, the description, the categories or the names and addresses of the people. Case, accents and umlauts do not matter, and parts of words count.

The hits take the place of the days: first **Coming up**, the nearest in front, then **Earlier**, the latest in front, a hundred at most. A series is one hit, with its next occurrence or, if it is over, the last one; an occurrence with another title is found by that title. A hit works like an event in the calendar: click for the panel, double click for the form, right click for the menu. A click on its date shows that day. Escape, the cross or a click on a view or a day ends the search.

Series are searched in the period that is stored: from a year ago to two years ahead (09, 8.4). A series that ended before is not found, single events always are.

### 4.5 Printing

**Today** "Print…" in the menu of the options opens a dialog with a preview. Its button hands the sheets to the print dialog of the browser. The calendars are those that are visible, with the same filter.

| Choice | Proposal |
|---|---|
| View: day, work week, week, month or list | the view on the screen |
| First and last day. Each day, week or month they touch gets a sheet of its own, 31 at most and 12 months at most; a list takes as many sheets as it needs | the days on the screen. Another view or another first day moves the last one along |
| Hours from and to, for day and weeks | the working hours of the settings in full hours, wider if an event begins before or ends after them |
| Portrait or landscape (`@page`) | portrait for a day and the list, otherwise landscape |
| Print places, in colour | both on |

- Every sheet has a head with the range, the name of the person and the calendars, which also says so if a filter is on. It fits on A4 and on Letter, so nobody has to say which paper there is.
- Days and weeks have their whole days on top and below them the hours as lines. Events stand where `DayLayout` and `LaneLayout` put them on the screen. A title wraps and ends with an ellipsis where its card ends. As on the screen every day has 24 hours by wall clock, also when the clocks change.
- A month gives a week with many events more room than an empty one.
- What lies outside of the chosen hours, or had no room, is named below the days: nothing disappears without a word.
- A list names each day with events, below it the time and the title, then the place, the organiser of a meeting and, if more than one calendar is shown, its name.
- Private events have their lock. What was cancelled or declined is struck out. The line at the side is whole, dashed or dotted for busy, tentative and free.
- Lines and frames are borders, because browsers leave out backgrounds. Only in colour the sheet asks for backgrounds (`print-color-adjust: exact`). Without colour, and in the dark theme, everything is black on white.

The choices are not kept. Not built: calendars side by side on paper as in the split view.


## 5. Time grid

Reference: R12 section 2.2. The values are the target for the engine's configuration and style sheet; 2.5 says which are binding.

### 5.1 Anatomy and metrics

All values are unmeasured proposals (section 21).

| Element | Value | Specification |
|---|---|---|
| Time gutter | 56 px | One label per hour, aligned to the end, centred on its hour line, 12/16, `colorNeutralForeground3`. |
| Day header | 56 px | Weekday abbreviation (12/16) above the day number (20/28). Today: the number sits in a 28 px circle in `colorBrandBackground`, the weekday uses `colorBrandForeground1`. |
| All-day lane | rows of 26 px | A 24 px bar plus a 2 px gap (5.5). |
| Hour height | 48 to 128 px | Depends on the time scale (5.2). |
| Day column | at least 88 px | Section 15 says what happens below that. |
| Lines | 1 px | Hour line `colorNeutralStroke2`, sub-slot line `colorNeutralStroke3`, column separator `colorNeutralStroke2`. |
| Card | at least 24 px high | 4 px status bar, 4 px radius, 1 px gap to neighbours, text 12/16 (5.8). |

The header row and the all-day lane are fixed; the grid body scrolls vertically and shows all 24 hours. When a time-grid view is first shown the body scrolls to one hour before the start of the working hours, or to the current time if today is visible and the current time would be outside the viewport. Previous and next keep the scroll position.

### 5.2 Time scale

| Scale | Hour height | Snap step | From |
|---|---|---|---|
| 60 minutes | 48 px | 30 minutes | R1.2 |
| 30 minutes (default) | 80 px | 30 minutes | R1.2 |
| 15 minutes | 128 px | 15 minutes | R1.2 |
| 10, 6, 5 minutes | 168, 240, 288 px | the scale | **today** |

**Today** another scale scrolls to the beginning of work again, because the same place would show other hours. The thin lines stand at every step of the scale, for 60 minutes at the half hour.

### 5.3 Working hours

Work days and working hours come from the settings. A column has the background `colorNeutralBackground2`; inside a work day one block from start to end of the working hours has `colorNeutralBackground1`. Days that are not work days are shaded as a whole.

**Today** each work day can have hours of its own (`calendar.hoursByDay`). They count for the shade, for the hour the grid begins with, for new events without a time, and for the time the form proposes when everybody is free.

**Second time zone (today).** With `calendar.secondTimeZone` the hours of another place stand to the left of the others, with the names of both places above. They are those of the first day that is shown, so in the week in which one of the clocks changes the other days can be an hour off. Events stay in the display zone.

### 5.4 Current-time line

Shown when today is in the range: a 2 px line in `colorBrandStroke1` across today's column with a dot on its start edge. Its position is the minute of the day in the display zone. It moves every full minute and when the page becomes visible again. The line is decorative for assistive technology (`aria-hidden`).

### 5.5 All-day lane

1. The lane holds all-day events and timed events of 24 hours or more. Bars span the day columns they cover; a bar that starts before or ends after the range is marked as cut.
2. A bar has one text line: title in weight 600, then the location in weight 400. A timed event shows its start time before the title.
3. With more events than fit, a "+N" per day counts the hidden ones; it opens the day overflow popover (6.3).
4. A click on a free part of the lane selects that day for an all-day event; dragging selects several days. A new all-day event shows as free by default (R12 section 2.2).

### 5.6 Mapping time to the grid

**Today** the server sends every time also as wall clock of the display zone, and the grid draws only that. So the browser converts nothing, and rules 2, 3 and 6 are kept by the server.

`GridTime` in `Cowlook.Client.Core` owns these rules; no component does date arithmetic of its own, and the engine receives wall-clock values only.

1. The grid is a wall-clock grid of the display zone with 24 hour rows on every day.
2. UTC and zoned times are converted to the display zone. Floating times are placed at their local value. All-day events are dates; they are never shifted and never leave the all-day lane (D-26).
3. Day boundaries are local midnights converted to instants. The library never adds 24 hours to reach the next day.
4. On the day the clock is set forward, the skipped hour stays empty; on the day it is set back, the repeated hour is drawn once and events from both passes can overlap.
5. A timed event that crosses midnight is shown on both days.
6. A move or creation that lands in a skipped local time is shifted forward to the first valid minute; an ambiguous local time takes the earlier offset.
7. "Today" and the current time are derived from the current instant in the display zone, not from the browser's zone.

The client converts with the time-zone data of the WebAssembly runtime (D-41). That it agrees with the server's data for the fixture zones (Europe/Berlin, America/New_York, Australia/Lord_Howe, Asia/Kathmandu, Pacific/Apia) is unverified; the fixture suite must run once in a browser as part of G10.

### 5.7 Overlap

Binding for every surface: two events that overlap in time stand side by side; no event disappears without a "+N" that counts it; the result does not depend on the order in which events arrive.

**Own surface only (prototype of G10).** The layout is the common one of R12 section 2.11: order the segments of a day by start ascending and end descending; walk the list and open a new cluster when a segment starts after the latest end of the open one; inside a cluster put each segment into the first column whose last segment has ended; give all columns of the cluster the same width and let a segment extend over following columns that are free during its time; above 6 columns replace the rest by a "+k" chip. The minimum height of 24 px counts as duration.

### 5.8 Event card

The card's content is a template of cowlook inside the engine's event element.

| Card height | Content |
|---|---|
| below 40 px | Title in weight 600; the location follows in weight 400 if there is room; icons at the end of the line |
| 40 px and more | Title; location in a second line; with enough height the organiser's name for meetings |

Icons are 16 px Fluent System Icons at the end of the last line, dropped from the end of this list when space is short: Lock Closed (private), Arrow Repeat All or Arrow Repeat All Off (series, changed occurrence). An empty title is shown as "(No title)". The `title` attribute carries title, time range and location; the accessible name is defined in 16.5.

Each card carries `data-cl-swatch` with the key of the calendar's colour and reads only the role variables of `ui-01`, section 4.1: `--cl-swatch-bg`, `--cl-swatch-bg-subtle`, `--cl-swatch-fg` and `--cl-swatch-accent` (11.1).

### 5.9 Visual encodings

| State | Condition | Encoding | From |
|---|---|---|---|
| Busy | show-as busy | Solid status bar in `--cl-swatch-accent`; fill `--cl-swatch-bg` | R1.2 |
| Free | show-as free | Hollow bar: surface colour with a 1 px outline in `--cl-swatch-fg`; fill `--cl-swatch-bg-subtle` | R1.2 |
| Tentative | show-as tentative, or show-as busy while the own response is pending or tentative | Bar hatched at 45 degrees with 2 px stripes in `--cl-swatch-fg`; fill `--cl-swatch-bg-subtle` | R1.2 |
| Response pending | own response is none or tentative | In addition a 1 px dashed outline in `--cl-swatch-fg` around the card (V6) | R1.2 |
| Private | `classification` is private or confidential | Lock Closed icon. If the back end withholds the details (`isDetailsWithheld`), the title is the localised show-as word | R1.2 |
| Series; changed occurrence | occurrence of a series; one that differs from it | Arrow Repeat All icon; Arrow Repeat All Off icon | R1.2 |
| Cancelled | status cancelled | Title prefixed "Cancelled:" and struck through; hollow bar; fill `--cl-swatch-bg-subtle` (V13) | R1.2 |
| Declined | own response declined | Hidden. With `calendar.showDeclined` it is drawn like a cancelled event without the prefix | R1.2 |
| Selected; focused | pointer selection; keyboard focus | 1 px solid outline in `--cl-swatch-fg`; focus ring of `ui-01` | R1.2 |
| Dragged | during a gesture | The original stays, faded; a ghost follows the pointer and shows the new time range | R1.2 |
| Saving | a write has been pending for more than one second | 12 px spinner in the icon position; `aria-busy` | R1.2 |
| Out of office, working elsewhere | show-as of foreign events | Shown as busy; own encodings with the values themselves | R3 |
| Category | the first category has a colour | The card takes the category's colour | after R1 |

Past events look like others. A reminder has no mark on the card; the peek card shows it. Show-as is never carried by colour alone: the bar pattern, the peek card text and the accessible name repeat it.

## 6. Month view

Reference: R12 section 2.3.

### 6.1 Grid

1. A 32 px header row shows the weekday abbreviations, starting with the configured first day of week. The week rows share the remaining height equally, at least 104 px each; if they do not fit, the surface scrolls.
2. A cell shows the day number at the top. Today's number sits in a 24 px circle in `colorBrandBackground`. Days of adjacent months use `colorNeutralForeground3`.
3. A click on a cell selects the day; dragging selects several days. A click on the day number opens the Day view.

### 6.2 Chips and bars

Every item is 24 px high with a 2 px gap. All-day events and events that cover more than one day are bars like those of the all-day lane; they continue on the next week row. A timed event inside one day is a chip with the same status bar, fill and text colour: start time in weight 400, title in weight 600.

### 6.3 Overflow

If a day has more items than fit, it shows the link "+N more". The link opens `DayOverflowPopover`, a cowlook component anchored to the cell: a heading with the date, all items of that day as rows with time and title, and an "Open day" link to the Day view. A row opens the peek card. Escape closes the popover and returns focus to the link.

### 6.4 Interactions in month view

| Action | Result |
|---|---|
| Select one or several days | The quick form with an all-day event over these days (7.3) |
| Double-click a cell | Full form with an all-day event on that day |
| Drag an item to another day | Moves it by whole days and keeps the time of day |
| Change the time of day or the number of days | "Change time" (7.5); dragging the end of a bar is after R1 |

A day pane beside the month grid is after R1.

## 7. Interactions

Reference: R12 section 2.4.

### 7.1 Gesture map

**Today** as in the table.

| Gesture | Target | Result | From |
|---|---|---|---|
| Click, tap or drag | Empty slots of one day; days in the all-day lane or month | Selects the range and opens the quick form (7.3) | R1.2 |
| Double-click | Empty slot or month cell | Full form with that time | R1.2 |
| Click or tap | Event | Selects it and opens the peek card | R1.2 |
| Double-click or Enter | Event | Opens the form or the read view | R1.2 |
| Drag the body; drag the bottom edge | Event | Moves it; changes its end (7.4) | R1.2 |
| Right-click, long press, Shift+F10 | Event, slot | Context menu (7.7) | R1.2 |
| Ctrl (or Cmd) while dropping | Event | Leaves it where it is and puts a copy there | **today** built |
| F2 | Event | Asks for another title in a small dialog | **today** built |
| Long press, then drag | Event | Lifts it and moves it; its handles change start and end | **today** built |
| Long press, then drag | Empty slots | Selects a range that can be drawn longer, and opens the quick form | **today** built |

**Copying (today).** "Duplicate" in the context menu opens the form with a new event that is like this one, at the same time; nothing exists until it is saved. It is the path without dragging (D-44). A copy has the title, place, notes, times with their zone, show-as, one reminder and "Private". Of a series the one occurrence is copied and does not repeat. It goes to the same calendar, or to the default one if that cannot be written. The attendees come along only for the organiser. A dropped copy is stored at once; with attendees it waits in the form, because saving it invites them.

**A finger (today).** It scrolls and taps as everywhere. If it rests for 400 ms, it takes what is under it and the page no longer scrolls; the device vibrates briefly if it can.

- An event is lifted: it gets a frame, and can be dragged as with the mouse, also to another day or, in the split view, into another calendar. In the month and in the all-day lane it moves by whole days.
- If the finger leaves without having moved, the event stays lifted and its menu opens (7.7). In the hours the event now has a round handle at its start and at its end, each of which can be dragged without waiting. A tap beside it or Escape puts it down.
- An empty slot is selected at once, and the selection grows with the finger.
- Near the upper or lower edge the hours scroll by themselves. A second finger or Escape cancels.
- An event that cannot be changed is not lifted. What follows the gesture is the same as with the mouse, including the questions for a series and for a meeting.

The paths of 7.5 stay the guaranteed ones.

### 7.2 The engine wrapper

**Today** `CalendarSurface.razor.js` does the gestures of the own grid: a listener for the whole surface, a shadow that follows the pointer, snapping to the step of the scale, scrolling at the edge, and one call into .NET at the end.

`EngineSurface` and one script module, `calendar-engine.js`, translate between the contract of 18.2 and the engine. No other file knows the engine.

1. **In.** The module gives the engine events with local start and end, a content template, class names and `canEdit`. A new model replaces the events that changed; view, scroll position and focus stay.
2. **Out.** A gesture ends in one call into .NET with a `GestureCommit`. There is no call while the pointer moves.
3. The engine never keeps a change of its own: after a gesture it shows the pending state of the model, and when the model takes the change back the event returns.
4. Texts, date labels, "today" and the current time are set by cowlook.
5. The adapter adds what the engine lacks: `data-cl-swatch`, accessible names, key handling on focused events, the current-time line if the engine reads the browser's clock.

An own surface, if G10 prefers one, implements the same contract; its gestures run in a JavaScript module with one delegated listener, ghost and selection moved by CSS transforms, and the same single call at the end.

### 7.3 Creating events

1. **Quick form.** Selecting a range opens `QuickEventForm`, a popover anchored to the selection, with the focus in the title. Fields: title; date, start, end, All day; calendar (writable calendars, with colour dot); location. Buttons: Save, "More options" (opens the full form with the entered values), Close. Enter in the title saves. Escape, or a click elsewhere while the title is empty, closes it without a prompt; with a title, a click elsewhere asks "Discard changes?".
2. A click on an empty slot says when the event begins; it is as long as `calendar.defaultDurationMinutes` says. Dragging over several slots says both.
3. A saved event gets the title, the selected time, the chosen calendar (default: 11.4), show-as Busy (Free for all-day) and the default reminder.
4. `calendar.event.new` opens the full form. The time is the next half hour when today is shown, otherwise the start of the working hours of the anchor day. The duration is that of the setting.
   **Breaks (today).** With `calendar.shorten` a new event ends some minutes early or begins some minutes late, less for one of less than an hour than for a longer one. The marked time and the form show the result, so nobody is surprised, and the times can be changed as always. Events that exist, whole days, and events too short for a break stay as they are.
5. The client mints the id of a new event (D-24), so the card is shown at once and the write follows 7.8.

### 7.4 Moving and resizing

1. An occurrence can be moved or resized when its `canEdit` value is true: the calendar is writable and the user is the organiser or the event has no attendees. Otherwise the card does not lift, and the peek card states the reason.
2. In a time grid the start snaps to the step of the scale (5.2) and the duration is kept; horizontal movement changes the day. Resizing snaps the end; the minimum duration is one step.
3. In the all-day lane and the month view a drag moves by whole days. A drop between the all-day lane and the grid is refused (converting is after R1).
4. Escape, or a drop outside the surface, cancels.
5. Occurrence of a series: after the drop the scope prompt of 9.1 appears. If the day changed, "All events in the series" is disabled with the hint that the day of a whole series is changed in the form.
6. Meeting organised by the user: after the drop and the scope prompt, a confirmation states that the attendees are notified and that their answers are reset, with "Send update" and Cancel. Cancel puts the event back. For a meeting that is over, the confirmation is left out, because nobody is notified (09, 10.5).
7. The write follows 7.8.

### 7.5 Paths without dragging (D-44)

| Drag gesture | Single pointer without drag | Keyboard |
|---|---|---|
| Select a time range | New event, then the times in the form | `N`, then the times in the form |
| Move an event in time or to another day; resize it; change the span of an all-day event | Context menu or peek card, "Change time" | Move mode, or "Change time" |
| Reorder calendars | Move up, Move down | The same menu entries |

**"Change time" dialog** (`ChangeTimeDialog`, command `calendar.event.changeTime`). Fields: start date, start time, end date, end time, All day. It shows the calendar and the time zone and has Save and Cancel. It issues the same change as a drag and therefore runs the same scope and notification prompts.

**Move mode** (command `calendar.event.moveMode`, key M). With an event focused, M starts it and a live region announces the keys. Up and Down move by one step, Left and Right by one day (in month view Up and Down move by one week); Shift with Up or Down moves the end by one step, in the all-day lane and month view Shift with Left or Right changes the span by one day. Each step changes the occurrence in the model only, so the surface just draws it again, and announces the new range. Enter commits with the same `GestureCommit` as a pointer gesture; Escape restores the event.

### 7.6 Peek card

**Today** it is a sheet at the bottom below 640 px.

`EventPeek` is a popover anchored to the event, 340 px wide, placed on the side with more room. Only one is open at a time.

| Part | Content |
|---|---|
| Header | Title (16/22, weight 600) on a strip in `--cl-swatch-bg`; icon buttons Edit and Delete or Cancel for the owner, Open, Close. For a series, Edit is a menu with the scopes of 9.1. |
| When | Date and time range in the display zone; for a series the recurrence sentence (8.4) and "View series". If the event's own zone differs, a second line shows the time in that zone. |
| Where | Location as text. A web address is a link that opens in a new tab with `rel="noopener noreferrer"`. |
| Calendar | Colour dot, calendar name. |
| People | "<organiser> invited you", or for the organiser the number of attendees per response. |
| Properties | Show-as, Private and reminder as text. |
| Description | The first three lines of the plain text. |
| Actions | Attendee: Accept, Tentative, Decline (10.2). Owner: Edit, Change time, Delete or Cancel. Read-only calendar: none, with the text "Read-only calendar". |

The card opens at once from the data of the occurrence. People, reminder and description are loaded on demand and shown as two skeleton lines meanwhile; if loading fails the card shows "Details could not be loaded" with Retry. The card is a non-modal `role="dialog"` named by the title. Focus moves into it when it opens, Tab stays inside, and Escape or a click outside closes it and returns focus to the event.

### 7.7 Context menus

**Today** only events have a context menu; the browser's own appears on an empty slot.

| Entry | Shown when | From |
|---|---|---|
| Open | always | R1.2 |
| Edit; for a series the submenu "This event", "All events in the series" and (*should*) "This and all following events" | `canEdit` | R1.2 |
| Accept, Tentative, Decline | `canRespond` | R1.2 |
| Change time; Move with keyboard | `canEdit` | R1.2 |
| Delete, "Cancel meeting" or Remove (9.3) | by role | R1.2 |
| Rename…, Show as free or Show as busy, Private, Duplicate | `canEdit`; Duplicate always | **today** built |
| Cut, Copy, Paste, Categorize, Join | | after R1 |

**Changes without the form (today).** Rename, "Show as" and "Private" change this one thing and nothing else, so what another program has changed meanwhile stays. For a series they ask which occurrences are meant. Another title of a meeting asks first, because the server tells everybody; the other two concern nobody else.

An empty slot offers "New event" and "New all-day event".

### 7.8 Writes, optimism and failures

Calendar edits are confirmed writes with an optimistic client; the mechanism is that of 11, section 5.5. No operation id is involved (D-107).

```mermaid
sequenceDiagram
    participant E as surface
    participant S as calendar store (.NET)
    participant A as cowlook server
    E->>S: GestureCommit, one call at pointer up
    S->>S: scope and notification prompts when needed
    S->>S: register the pending change, new model for the surface
    S->>A: change with If-Match and returnWindow
    A-->>S: confirmed event and its occurrences in the window
    S->>S: replace the pending change by the confirmed data
    A--)S: event stream: change of type event, this calendar
    S->>A: events/query for the visible window (11, 5.6)
```

1. The store registers the change as pending, marks the occurrence and gives the surface a new model.
2. It sends the request of 05, section 5.15, with the version the change was based on. The field names, one example per recurrence pattern and the rules for `exceptions` are defined there.
3. On success the confirmed event and its occurrences replace the pending ones, because the back end may alter what was written (D-25). The `change` event that follows asks the visible window once more and needs no special handling.
4. When no answer comes, the client sends the same request again, at most three times within 30 seconds. A repeated create answers `already-exists`, a repeated change `state-mismatch` with an object that already shows the change, a repeated deletion `not-found`; all three count as success.
5. On failure the store removes the pending change and reacts by problem type:

| Problem (code in 05, 3.10) | Reaction |
|---|---|
| The event changed elsewhere and the same fields are concerned: `state-mismatch`, `conflict` | Take the current event from the answer; toast "This event was changed elsewhere" with "Apply my change again". In the form: a message bar with "Apply my changes" and "Discard my changes". Changes to other fields are merged by the server without a prompt (09, 9.4). **Today** the client compares as well: SOGo makes new versions of a meeting by itself, for example when somebody answers, so a 412 leads to a question only if somebody has changed the same thing; otherwise the change is sent again with the new version. Two quick changes of one event follow each other. |
| `not-found` | Remove the event; toast "This event no longer exists". |
| `permission-denied`, `unsupported-by-account` | Toast with the reason. If the server refused an attendee (blocked invitations, an occupied room), its text appears at the attendee field. |
| `exceptions-affected` | The question of 8.4, rule 6. |
| `validation-failed`, `recurrence-unsupported`, `organizer-not-allowed` | Message at the field in a form, otherwise a toast. |
| `provider-unreachable`, `provider-busy`, `not-confirmed` | Toast "The change could not be saved" with Retry. |

6. A pending occurrence cannot be dragged. After one second it shows the Saving encoding (5.9). Failure toasts stay until dismissed.

## 8. Event form

Reference: R12 section 2.5. The arrangement of the reference changed in 2026 and was not captured; the layout below is cowlook's.

### 8.1 Host and layout

**Today** a new event can also begin from a message, with its subject, text and people (`ui-02`, 9.4).

`EventForm` is an overlay panel that covers the left pane and the surface of the calendar module; shell header and rail stay (V11). It has its own route, so an event can be linked and the browser's Back closes the form after the check of 8.7.

- Toolbar row: the primary button (8.7), the calendar picker, then for existing events Delete or "Cancel meeting", then Show as, Reminder, Private, and Close at the end.
- Content column of at most 720 px with the fields of 8.2 in the order listed.
- A new event opens with the focus in the title.

### 8.2 Fields

**Today** the calendar of an existing event can be changed as long as the whole series is edited; that is a move at the server and sends no cancellation (09, 5.4). The zones are a plain list of names. The attendee field is hidden where the calendar cannot invite, and people taken from a message are then left out.

| Field | Control | Default for a new event | Rules |
|---|---|---|---|
| Calendar | Drop-down with colour dot and name; writable calendars only | Default calendar (11.4) | Can be chosen for new events; read-only for existing ones, because moving between calendars is later. When the calendar changes, the capability flags are evaluated again; values the new calendar cannot carry are reset and a message bar lists them. |
| Title | Text, 255 characters, placeholder "Add a title" | empty | May stay empty. |
| Attendees | Recipient picker of `ui-03` with chips; "Optional" reveals a second line | empty | Shown when the calendar can invite (17). The user's own address is not added. |
| Organiser | Text | The mailbox's address | On SOGo there is no choice: neither an alias nor a wildcard address can organise a meeting (D-26; 09, 10.7). A note says so when the user's default sender in mail is another address. |
| Start, End | `FluentDatePicker` and `TimeField` each | 7.3 | 8.3 |
| All day | Switch | off | 8.3 |
| Time zone | "Time zone" link reveals `TimeZonePicker` | Display zone | 8.3; one zone for start and end |
| Repeat | Button that shows the recurrence sentence and opens `RecurrenceEditor` in place | "Does not repeat" | 8.4 |
| Location | Text, 255 characters | empty | Plain text. |
| Reminder | Drop-down | The default reminder setting (15 minutes); none for all-day events | 8.6 |
| Show as | Drop-down | Busy; Free for all-day events | Free and Busy; further values by capability (17). |
| Private | Toggle button with Lock Closed | off | |
| Description | Multi-line plain text | empty | An HTML description of another program is replaced when the text is edited; a note says so. |

**What belongs to an event (today, `EventExtras`).** Below the place stand:

1. **Online meeting.** "Add an online meeting" makes an address with a name nobody can guess (20 signs), for services that need no account to open a room, such as Jitsi Meet. The pattern with `{id}` comes from the operator (`Ui:MeetingUrl`) or from the person (Settings, Calendar, "Online meetings"); without either the command is missing. The address becomes the place too if there is none, because many programs show nothing else. It is stored as `CONFERENCE` (RFC 7986); "Join online" is on the card and in the reminder.
2. **Categories.** Those of the person for messages (`ui-02`, 8.15), by their names, because calendars know nothing else. A name nobody has given a colour is grey. They are dots on the event and labels on its card.
3. **Links and files.** "Add a link" takes an address of the web with a name. A file another program has put inside of an event can be saved, but not added or removed here. Links and online meetings are missing where the server cannot keep them (`canLink`), as in calendars of Outlook.com.

After R1: several reminders, rich-text description, "Request responses", a side strip with the day's other events. Omitted: room finder.

### 8.3 Time rules

**Today** the date is the field of the browser and the time is `TimeInput`, as in rule 1; Up and Down open the list and move in it instead of changing the value. "14h", "9.30 Uhr" and "2 p.m." are understood as well. With a 12-hour clock a time without a half of the day keeps the half from before, so "3" stays in the afternoon. What is no time is said below the field, and the
time from before stays. Escape closes the list first and the form at the second press. In the night of rule 6 a time that does not exist is replaced in the field by the one that is meant, and an end that would then come before its start moves along; dragging and a changed time zone follow the same rule.

1. `TimeField` is a combo box. It accepts typed times ("9", "930", "9:30", "14", "2pm", according to the culture) and offers a list in steps of 30 minutes. Up and Down change the value by 30 minutes. The list of the end field shows the resulting duration beside each time.
2. Changing the start moves the end by the same amount. An end that is not after the start shows "The end must be after the start" at the field and disables the primary button. For all-day events the end date may equal the start date.
3. All day switched on: time fields and time zone are hidden and the dates stay; show-as becomes Free and the reminder "None" unless the user had changed them. Switched off: the previous times return, or else the start of the working hours with 30 minutes.
4. The end date of an all-day event is inclusive in the form and exclusive in the data model (D-26). The view model converts.
5. `TimeZonePicker` is a searchable list of zone names with their current offsets, headed by the display zone, the event's zone and the browser's zone. An existing floating event shows "No time zone"; saving it on SOGo gives it the display zone, because SOGo would otherwise store it as UTC and move it (09, 5.4), and a note under the field says so. New floating events cannot be created.
6. When the entered local time does not exist or exists twice in the chosen zone, a note under the field states which time will be used (5.6 rule 6).

### 8.4 Recurrence editor

Controls: "Repeat every [n] [day, week, month, year]" with n from 1 to 999, one pattern line, the end condition and the recurrence sentence. Each row is one `pattern.type` of 05, section 5.15, which holds an example request and the stored rule for each.

| Pattern | `pattern.type` | Pattern line | Default taken from the start date |
|---|---|---|---|
| Daily | `daily` | none | |
| Weekly | `weekly` | Seven weekday toggles, ordered from the first day of week | The start date's weekday. Its toggle cannot be switched off, because the start must be the first occurrence. |
| Monthly on a day | `monthlyOnDay` | "On day 26" | Day of the month. |
| Monthly on a weekday | `monthlyOnWeekday` | "On the fourth Saturday": first, second, third, fourth or last, and a weekday | Position and weekday; "last" is offered as well when the date lies in the last seven days of its month. |
| Yearly on a date | `yearlyOnDate` | "On 26 December" | Month and day. |
| Yearly on a weekday | `yearlyOnWeekday` | "On the fourth Saturday of December" | Month, position and weekday. |

End conditions: "Never", "On <date>" (inclusive), "After <n> occurrences" with n from 1 to 999 (V4).

1. The six patterns and three end conditions are the set that both back-end families can carry (09, 8.6).
2. `RecurrenceText` in `Cowlook.Text` produces the localised sentence, for example "Every 2 weeks on Monday and Wednesday until 30 June 2027". The editor, the Repeat button, the peek card and the invitation card show it.
3. Changing the start date updates those defaults of the pattern line that the user has not changed.
4. A rule the editor cannot express (several rules, lists of positions, frequencies below a day, explicit date lists) is shown as "Custom recurrence" with the text supplied by the server (`recurrence.summary`) and the choices Keep and Replace. All other fields stay editable; saving with Keep leaves the rule untouched (D-26).
5. The editor is available for a single event and for the scope "All events in the series". For one occurrence the field reads "Occurrence of a series" with an "Edit series" link.
6. If a series has changed or removed occurrences and the edit changes its start or rule, the server refuses the first attempt with their number (`exceptions-affected`). The dialog then offers "Move them too" when only the time of day changed (`shift`), and "Reset them" (`drop`), and repeats the request with the choice (09, 8.7).
7. Setting a series to "Does not repeat" asks for confirmation.

### 8.5 Attendees and tracking

1. For an existing meeting each chip shows the attendee's response as an icon with a text alternative: Checkmark Circle (accepted), Question Circle (tentative), Dismiss Circle (declined), none (no response).
2. `AttendeeTracking` lists the organiser and then the attendees in the groups "Accepted", "Tentative", "Declined" and "No response" with counts; each row shows name, address and Required or Optional. It is part of the read view and of the organiser's form.
3. Answers of people outside the server appear after the organiser has opened their reply in mail (09, 10.3). The list says so in one line.

### 8.5a Sending somebody else (**today**)

Whoever is invited finds "Send somebody else…" on the card of the event and in its menu, if the calendar server tells the organiser and the other person, which SOGo does. A dialog asks for one person, with the suggestions of every address field. In the event the own line says `DELEGATED` and names the person, and a new line with `DELEGATED-FROM` invites them in the same role (RFC 5546, 3.2.2.3); in a series for one occurrence or for all. The event stays in the calendar as "delegated". Another answer afterwards takes the person out again, and sending a second person replaces the first.

### 8.6 Reminders

**Today** the offsets are those of rules 1 and 2. A reminder of another program is kept and counted under the field. In an own calendar at SOGo there is a second field for a reminder by e-mail with the same choice. SOGo sends the mail to the person, also while nobody has cowlook open; mailcow lets it look every minute. Its text is the title, the place and the description of the event. It goes to nobody else, and other calendar servers do not have the field, because most of them send nothing.

1. Options for timed events: None, At start, 5, 10, 15 and 30 minutes, 1, 2 and 12 hours, 1 day, 1 week before; the default reminder setting has the same values (`ui-04`, 5.5).
2. Options for all-day events: None, on the day at 09:00, 1 day, 2 days or 1 week before at 09:00.
3. An existing reminder with another offset, several reminders and e-mail reminders created by other programs are listed as text and kept. SOGo sends the e-mail reminders.
4. Delivery of reminders is specified in section 12.

### 8.7 Saving and closing

| Situation | Primary button |
|---|---|
| No attendees, or a meeting that is over | Save |
| New meeting with attendees | Send |
| Existing meeting changed by its organiser | Send update |

1. Under the button of a meeting one line says: "The server notifies the attendees when time, place, title or participants change". The form never claims that an invitation was sent, because SOGo does not report failures (09, 10.1).
2. The button is disabled while a field is invalid, while nothing has changed in an existing event and while a write is running (it then shows a spinner).
3. On success the panel closes and the surface shows the event; if the event lies outside the visible range the anchor date moves to it.
4. On failure the panel stays open with all input and shows the message of 7.8 in a message bar at its top.
5. Closing with unsaved changes asks "Discard changes?" with Discard and "Keep editing". There is no autosave and no draft.

### 8.8 Read view

**Today** it also names attachments without opening them. Reminder, show-as and Private of a foreign meeting can be changed through the API but not here.

Events the user cannot edit, because the calendar is read-only or the user is an attendee, open the same panel in read mode: title, time, location, description and `AttendeeTracking`. For a meeting the toolbar holds the response buttons (10.2). Changing reminder, show-as or Private in the own copy of a meeting is after R1. For a series, "View series" switches between the occurrence and the series. Descriptions are plain text with recognised web addresses as links; the HTML form of a description is after R1 and will be shown in the sandboxed frame of the reading pane (D-45). Markup from an event is never inserted into the application's own DOM.

### 8.9 Scheduling assistant (**today** busy times, the rest after R1)

**Busy times.** As soon as somebody is invited, and the calendar server can tell, the form shows a line for each person with their busy times on the day of the event, the own one first (`BusyTimesPanel`). The lines cover the working hours and the event, whole days cover 24 hours. Busy is a hatched field, the event a frame, which turns red where somebody is busy; a text says the same for screen readers. Below it says who is busy at this time, or that nobody is, "as far as is known" if somebody belongs to another mail server.
If somebody is busy, a link proposes the next time within the person's working hours and working days at which everybody known is free, not in the past and at most three weeks ahead, and takes it with one click. For a series only the first event counts. Whole-day events get no proposal.

### 8.9a Rooms and equipment (**today**)

"Rooms and equipment" in the form lists what the mail server lets people book (02, 5.8), each with "free" or "taken" at the time of the event, and is there only if there is something. What is ticked appears as a chip in front, with "taken at this time" if the time changes to one where it is not free, and has a line among the busy times, so the proposed time suits the room as well. The first room becomes the place, unless one is typed. Nothing is booked before the event is saved. If the server refuses, the form stays open and says why. For a series the list is about the first date, and a note says that the server looks at all of them. An event with a room and without people is saved, not sent.

## 9. Series, occurrences, delete and cancel

### 9.1 Scope prompt

`SeriesScopeDialog` has the title "This event is part of a series" and the choices "This event" (preselected), "This and all following events" (*should*) and "All events in the series", with OK and Cancel.

- It is shown when the user presses Enter or double-clicks an occurrence that can be edited, after a drag or keyboard move or resize, on Delete, and when responding from an occurrence (then with the first and third choice only).
- It is not shown for the peek card or the read view, and not when the scope was already chosen from a menu (7.6, 7.7).
- For the first occurrence of a series, "This and all following events" is carried out as "All events in the series".

### 9.2 Effect of each scope

| Scope | Edit | Delete |
|---|---|---|
| This event | Creates or updates a changed occurrence. All fields except Repeat and Calendar can be edited. | Removes this occurrence from the series. |
| This and all following events | The series ends before this occurrence and a new series starts with the edited values. The Repeat editor is available. | The series ends before this occurrence. |
| All events in the series | Edits the series. The form shows the dates of the first occurrence; a changed time of day applies to every occurrence. | Deletes the series. |

How the server represents these edits, and the API request of each, is in 09, section 8.7. cowlook has to split the series itself for the middle scope, which is why it is only *should*. For a meeting only the organiser has it.

### 9.3 Delete, cancel, remove

| Situation | Command | Flow |
|---|---|---|
| Appointment (no attendees) | Delete | Confirmation "Delete this event?" with Delete and Cancel. |
| Meeting, the user is the organiser | Cancel meeting | `CancelMeetingDialog` states that the server notifies the attendees, with "Cancel meeting" and "Keep meeting". For a series the scope prompt comes first. It is the same request as deleting. |
| Meeting, the user is an attendee | Decline | The same as the Decline response (10.2). A declined meeting can then be removed from the calendar without a second reply. |
| Cancelled meeting that is still in the calendar | Remove | Deleted. SOGo tells the organiser "declined" once more (09, 10.4); the confirmation mentions it. |
| Read-only calendar | none | |

The Delete key runs the command that applies. Delete and cancel cannot be undone.

### 9.4 Updates to attendees

The back end decides who hears of a change. SOGo mails an update to everybody when time, recurrence, title or location changed, an invitation or a cancellation to added or removed attendees, and nothing for other changes (09, 10.1). The form says so in one line instead of asking.

## 10. Invitations

### 10.1 What the user can do

Each calendar reports two scheduling modes (D-27) and the flag `schedulingMessage`; the table in 09, 3.3, is the rule for the controls. The UI reads these values and never derives them from the back-end type. In R1 both modes are `server`: SOGo sends every mail, in its own wording, from the mailbox address. Therefore there is no personal message with an invitation, a cancellation or an answer, no choice who hears of a change, no way to answer without telling the organiser, and no report of a failed mail. Controls the user cannot use are hidden, not disabled. In return, changes made later on a phone reach the attendees as well.

Later: with mode `client` (R2) these controls appear for the direction concerned, a failed mail shows "Send again" on the event, and `SendUpdateDialog` asks whether all or only added and removed attendees are told. Microsoft Graph (R3) takes a message with an answer and with a cancellation. In mode `none` the attendee field is hidden and a note says that the organiser is not informed.

### 10.2 Responding in the calendar

1. The response controls appear in the peek card, in the toolbar of the read view and in the context menu when the occurrence's `canRespond` value is true.
2. They are the buttons Accept, Tentative and Decline; the current answer is shown pressed. A click answers at once, and the organiser is told by the server.
3. From an occurrence of a series the scope prompt offers "This event" and "All events in the series".
4. The answer is applied optimistically: Accept removes the dashed outline, Decline hides the event unless declined events are shown. The write follows 7.8.
5. **"Suggest another time…"** stands beside the answers in the card in mail, in the peek card and in the read view, for a meeting that is not over and has an organiser who can be written to; not for a single date of a series whose other dates are unknown. The dialog is that of "Change time". "Write to the organiser" opens an ordinary message to the organiser with both times in its text; a line above the text says that it carries the suggestion. Nothing is sent and the own answer stays as it is until the message is sent by hand.
6. **Today** "Forward" on the card and in the menu of an event begins a message with its title, time and place, and the event as a file. In the file there is nothing about the people, the owner's reminders and categories, or how private it is. Whoever gets it adds it with one click (`ui-02`, 9.7), but does not become an attendee; only the organiser can invite. Delegating an invitation is later. Following a meeting is omitted.

### 10.3 Invitation card in mail

**Today** the context menu of the message list has Accept, Tentative and Decline for one message with an invitation. The menu opens at once, so what the card would say is read only after the click. If the invitation is not answered yet, the answer goes out as from the card, and a line below the list says so with the title and the time. If there is more to know (out of date, changed since an answer, answered differently, a foreign organiser, not invited, or an error), nothing is answered and the message opens with its card.

**Today** the component is `InvitationPanel`. It also names up to five other events at that time, or says that there are none. An invitation that names the reader as its organiser has no buttons, and a published event is added without its people (09, 10.3). If the organiser was not informed, a button offers to write to them. The answer that was given is marked. "Remove from calendar" asks first and says that SOGo tells the organiser "declined" if the meeting had been accepted.

With `calendar.deletesInvitations` an answer that the calendar server passes on moves the message to the trash. If the organiser has to be written to, it stays.

`InvitationCard` is shown by the reading pane above the message body when the message carries an invitation. The list knows this from the message structure; the card's content is read only when the user opens the message (D-111). `ui-02`, section 9.6, owns the placement; this section owns the content. The data is the invitation card of 05, section 5.5; its `actions` list decides which buttons appear.

The card shows a calendar icon, the title, date and time in the display zone with the recurrence sentence, the location, the organiser line, a state line and the actions.

| Message | State line | Actions |
|---|---|---|
| Invitation, current | "Not answered", or "You accepted" and the like | Accept, Tentative, Decline; "Show in calendar" when the event is stored |
| Update of a stored event | "Updated" and what changed; if the time changed, "The time has changed, please answer again" | the same; if the time did not change, also "Update calendar" |
| Invitation replaced by a newer version | "This invitation is out of date" | "Show in calendar" |
| Cancellation from the organiser | "<organiser> cancelled this meeting" | "Remove from calendar" while the event exists |
| Response to a meeting the user organises | "<attendee> accepted", "declined" or "tentatively accepted" | "Show in calendar" |
| Cancellation or response from somebody who does not take part | Warning "The sender does not take part in this meeting" | none |
| Counter-proposal for a meeting the user organises | "<attendee> suggests another time" with the suggested time as the time of the card, and "Now: <time>"; "This is the time of the meeting" once it was taken over | "Take this time" (moves the meeting; the server tells everybody), "Show in calendar" |
| Counter-proposal from somebody who does not take part | as for a response | none |
| Any other method | Details only | none |
| The user is not on the attendee list | "You are not an attendee of this meeting" | "Add to calendar" |
| The invited address is one the calendar server does not know for the user, for example a catch-all address | after the answer: "Saved in your calendar. The organiser was not informed." | as for an invitation, plus "Write to organiser" (opens compose) |
| Account without a calendar | Details only | |

1. **Taking effect.** Reading the card changes nothing. When it carries `applyOnOpen`, which is the case for a current response of an attendee and a current cancellation of the organiser, the client calls `apply` by itself and the state line adds "Your calendar was updated". Opening the message again, or in two tabs, has no further effect. An invitation or update never changes the calendar without a click.
2. The answer is written to a calendar of the account; the server finds or creates the event (09, 10.4). In Junk, Trash, Drafts and Sent the card shows the details without actions.
3. "Show in calendar" opens the calendar module on the date of the event with its peek card open.
4. While details load, the card shows a skeleton. If the invitation cannot be parsed it reads "This invitation could not be read"; the attachment remains available. While an answer is written the buttons are disabled and show a spinner. A failure shows a message bar on the card with Retry.
5. A line about conflicting events is after R1, response buttons in the message list are later.

## 11. Calendars and colours

### 11.1 Colour palette

Calendar colours are the fifteen keys of the swatch palette; a colour another program set that matches none of them is shown as a custom colour. `ui-01`, section 4, owns the keys, the values for both themes, the contrast checks and the derivation of a custom colour (`Swatch`); no value is repeated here. The swatch menu shows the fifteen keys in the order of that table, eight in the first row, with the accent as swatch colour and `--cl-swatch-stroke` as outline. A picker for custom colours is after R1.

A palette colour is the attribute `data-cl-swatch` on the card. A custom colour is written as inline custom properties on the module root, one slot per calendar; the content security policy allows inline styles (D-49).

### 11.2 Which colour a calendar gets

1. The user's choice, kept in cowlook's per-user calendar metadata. It is written through to SOGo, so phones and other programs show it as well (09, 11.3).
2. Otherwise the colour the back end reports; `Swatch.TryMatch` turns a value close to a palette colour into its key, any other value is the base of a custom colour.
3. Otherwise "Automatic": the first unused key in the order of `ui-01`, section 4.2. The result is stored when it is first assigned, so it does not change when calendars come and go.

### 11.3 Overlay

- All visible calendars share one surface (D-03), unless somebody splits it (4.1). A calendar is identified by its colour, by the calendar line of the peek card and by the accessible name of each event.
- Events at the same time are ordered by the order of the calendar list.
- The client requests occurrences only for visible calendars. Switching a calendar on shows what is cached and refreshes it (18.3).

### 11.4 Default calendar

New events start with the default calendar: first the calendar the user set as default (`calendar.defaultCalendarId`), if it still exists and can be edited; otherwise the default calendar of the back end; otherwise the first writable calendar in list order. Without a writable calendar the creating commands are disabled with the tooltip "No calendar can be edited".

### 11.5 Read-only calendars

Events of a calendar that cannot be edited cannot be dragged, resized or deleted and open in the read view. The peek card states "Read-only calendar". The calendar is missing from calendar pickers and cannot become the default. If the back end withholds details, the title is the show-as word and the other fields are empty.

### 11.6 Calendars of colleagues

**Today** adding, leaving and sharing are built as 11.8 describes, not only what was subscribed to in SOGo.

1. Calendars of colleagues and group calendars that the user already subscribed to in SOGo appear in the list without any action, with the address of the owner below the name.
2. In a calendar of a colleague the user can create and change appointments if the colleague allowed it, but cannot invite anybody: the attendee field is hidden, because SOGo would send the invitation under the colleague's address and mailcow would refuse it (09, 10.7).

### 11.7 Web calendars: a notice

**Today** as described, wherever mailcow stands behind cowlook.

Web calendars that a user added in SOGo appear as ordinary calendars, but SOGo refreshes them only while its own calendar is open, and cowlook cannot tell them apart (09, 12). When a user opens the calendar module for the first time, a message bar above the surface therefore reads:

> "Have you subscribed to calendars from the web in SOGo, for example holidays? They are shown here as SOGo last loaded them. They are refreshed only when you open SOGo's calendar."

with the buttons **Open SOGo's calendar** and **Got it**. Either one stores `viewState.calendar.webCalendarNoticeSeen`, and the bar does not come back. The same text stands in the user guide. Subscriptions fetched by cowlook itself are after R1 (D-114).

### 11.8 Sharing (WP-506)

A calendar is a to-do list as well (`ui-06`), so everything here applies to both; what the to-do module does differently is in `ui-06`, 2.8. It needs a calendar server with the requests of SOGo (09, 5.7). Elsewhere the commands are missing.

**Sharing one's own.** "Share…" in the menu of a calendar or list opens `CalendarShareDialog`. Changes are made at once, in the way of the folder dialog (`ui-02`, 7.8).

| Choice | Entries | Private and confidential entries | Add, delete |
|---|---|---|---|
| Nothing | hidden | hidden | no |
| See when something is | only the time | only the time | no |
| See everything (the choice at the beginning) | everything | only the time | no |
| See and change everything | change | only the time | yes |
| Change everything, private entries too | change | change | yes |

"Each right" shows the level of each of the three kinds of entries, "answer invitations" included, and the two check boxes. **Everybody else** is always in the list, because the server has a default for them: mailcow lets everybody of the same domain see normal entries and the times of the others. It cannot be removed, only changed.

**Adding one of a colleague.** In the calendar it is a way in "Add calendar", in the to-do module an entry of the plus menu. After the address of the colleague the calendars this person may see are listed, each with "Add". The link in the message of "Write to them" (`/calendar?share=<address>`, `/tasks?share=<address>`) opens the same with the address filled in.

**Leaving.** "Remove from my list" takes a calendar of a colleague away after a question. Nothing in it changes.

Whoever loses access to a calendar gets a message from SOGo. When somebody gets access, nobody is told unless the owner writes: cowlook does not use the request that would make SOGo send its own message, whose links lead to SOGo.

### 11.9 Publishing (today)

"Publish…" in the menu of one's own calendar opens `PublishDialog`. It is there only if the operator allows it (`canPublish`). A radio group says what others see: only when the person is busy (the choice at the beginning), titles and times, or everything but the people. Of private events nobody sees more than the time, whatever is chosen. "Publish" makes an address; "Copy address", "New address" and "Stop publishing" follow, and when a program was there last. The last two make the old address useless at once. A published calendar has a chain in the list, so that nobody forgets it. The address ends in `.ics` and works in every program that subscribes to calendars, cowlook too (3.6).

## 12. Reminders window

**Today** it also has the reminders of tasks; a click opens the event or the task. It shows twenty at most and says how many more there are. Snooze offers 5, 10, 15 and 30 minutes, 1 and 2 hours and one day. When it is closed, a small button with the number stays at the edge of the window. There is no settings button; the page for
notifications switches the window off (`general.reminderWindow`), and the reminders of single calendars can be turned off (3.5). Events in hidden calendars do not remind.

SOGo raises no pop-up reminders for other clients, so cowlook does. The server computes the reminders that are due (09, 11.1); the client shows them while a cowlook tab is open. The reference has the same limit (R12 section 2.7; Q22). SOGo's e-mail reminders arrive without cowlook.

`ReminderWindow` is a floating, non-modal panel of 360 px at the bottom end of the application, available in every module. Each row shows an icon, title, start time, location, a relative time ("in 10 minutes", "now", "5 minutes ago"), a Snooze menu button (5, 10, 15 or 30 minutes, 1 or 2 hours) and a Dismiss button. The footer has a settings button, which opens the notification settings of `ui-04`, and "Dismiss all". A click on a row opens the calendar on that event with its peek card.

1. The client loads the reminder list at start and whenever the event stream says that reminders changed. A timer fires at the next trigger time.
2. When a reminder becomes due the window opens without taking the focus, and a polite live region announces title and start time.
3. The setting `notifications.calendar.style` switches the window off. **Today** due reminders also reach a browser without a tab, if somebody wants that (`ui-02`, 10.1); every reminder comes there once, and the window shows it as soon as cowlook is opened. Sound is later.
4. Snooze and dismiss are stored on the server, so they apply in every tab and browser and survive a reload. Phones keep their own state. For Graph accounts they map to the back end's own actions (R3).
5. Closing the window does not dismiss anything. The number of due reminders is shown on the Calendar item of the rail and on `calendar.reminders.show`, which opens the window again.
6. The window is a non-modal `role="dialog"` named "Reminders". It is part of the region cycle while open; Escape closes it.
7. If the reminder list cannot be loaded no window opens; the command shows a warning and retries when used. An empty window reads "No reminders".

## 13. Agenda pane in mail (*should*)

**Today** built. The button with the calendar in the header is there in mail from 768 px on. From 1,366 px on the pane has a place of its own and is open again the next time; with less room it lies over the reading pane and is closed again after a reload. Its keys stay in it: Delete means the event and not the open
message. What needs a form (new, open, edit) goes to the calendar, and the button Back of the browser returns to mail.

`AgendaPane` is a 320 px pane in the shell's aside region beside mail (D-77, Q20). A header button opens it. It shows the heading "Agenda", a Close button, the rows of the agenda view (4.3) for today and the following six days from the visible calendars, and a "New event" button that opens the event form; Back returns to mail. A row opens the peek card. While the pane is open the server checks the calendars at the fast interval (18.3). States: skeleton rows while loading; "No events in the next seven days"; a message bar with Retry on failure.

## 14. Dark mode and forced colours

1. The module uses design tokens and the swatch roles of `ui-01` only; it contains no colour value (D-36). The engine's own CSS variables are mapped to these tokens in one style sheet, and no theme of the engine is loaded.
2. Roles and tokens: surface and working hours `colorNeutralBackground1`, non-working time `colorNeutralBackground2`, hour line `colorNeutralStroke2`, sub-slot line `colorNeutralStroke3`, text `colorNeutralForeground1` and `colorNeutralForeground3`, current-time line `colorBrandStroke1`, selection `colorBrandBackground2` (R12 section 2.9).
3. In the dark theme the luminance contrast between a card fill and the surface is low for dark hues (1.0:1 for purple, computed). A card is then recognised by hue, bar and text. Whether that is enough is judged on the mock-ups and in G10; the fallback is a 1 px inner border in `--cl-swatch-accent`.
4. Forced colours: under `@media (forced-colors: active)` cards get a `Canvas` fill and a 1 px `CanvasText` border, lines and patterns use system colours with `forced-color-adjust: none`, the selection uses `Highlight` (unverified in the target browsers, G12).
5. Visual regression tests cover both themes (D-42).

## 15. Responsive layout

**Today** the pane is a drawer below 1024 px as in the table, and the calendar also works on phones, with fewer day columns as described below, panels as sheets and the form over the whole window. The view the person used last is shown there too, not the agenda.

The module reacts to the measured width of its surface, because panes change the available width.

| Viewport width | Layout | From |
|---|---|---|
| 1024 px and more | Rail, left pane, surface | R1.2 |
| 640 to 1023 px | The left pane is an overlay drawer opened by the pane toggle. The surface takes the full width | R1.2 |
| below 640 px | The calendar button opens SOGo's calendar. Later: one pane with Agenda as default view, Day, 3 days and Month, sheets instead of popovers, a full-screen form | after R1 (D-120) |

**Column clamp (V14).** A time-grid view shows `min(requested days, floor((surface width - gutter width) / 88))` day columns. If fewer columns fit than the view asks for, it shows that many days starting at the anchor date; the range title names the real range and previous and next step by the shown number.

**Touch.** Every target is at least 24 by 24 px. The "More" button of a calendar row is always visible. **Today** a long press lifts an event, and its handles are 40 by 36 px (7.1).

## 16. Keyboard model and accessibility

Reference: R12 sections 2.4 and 2.9. Target: WCAG 2.2 AA (D-44).

### 16.1 Regions

The shell's region cycle (`ui-01`, section 12.1) visits header, module rail, calendar pane, command bar and surface. Inside the module the pane has two stops, month navigator and calendar list, and the surface region has the surface header and the surface; the reminders window follows. Each region remembers its last focused element.

### 16.2 Shortcuts

**Today** all of them work. They cannot be switched off.

The command registry holds the keys (D-37); single-key shortcuts can be switched off (`ui-04`).

| Action | Keys |
|---|---|
| Day, Work week, Week, Month, Agenda | Shift+Alt+1 to 5 |
| Previous, next period | Shift+Left, Shift+Right |
| Today | Shift+Alt+Y |
| New event | N |
| Open, peek, context menu (on an event) | Enter, Space, Shift+F10 |
| Delete or cancel; move mode | Delete; M |
| Save, send (in the form) | Ctrl+S, Ctrl+Enter |
| Close or cancel | Escape |

### 16.3 Keyboard model of the surface

1. Tab and Shift+Tab move through the events of the visible range in time order, all-day events first within a day, and then leave the surface. This is the reference's model. "+N more" links are part of the order.
2. The keys of 16.2 act on the focused event. After the peek card or a dialog closes, the focus returns to the event; after a move it stays on the moved event.
3. A new event is created with N; the form takes date and time as text, so no empty slot has to be reached by keyboard. A cursor for empty slots, moved with the arrow keys, is after R1.
4. Agenda view: Up and Down move between rows, Enter opens, Space opens the peek card.

### 16.4 Roles

| Part | Role and properties |
|---|---|
| Time grid and month grid | the engine's structure, with a name that states the range. Whether screen readers handle it is checked in G10; the agenda view is the recommended path for screen-reader users and is offered in a hidden link before the grid. |
| Event card, bar, chip | `role="button"` with the name of 16.5 and `aria-haspopup="dialog"`. |
| Agenda view | `role="list"`; day rows are headings of level 3; events are `listitem`. |
| Calendar list | `group` named by its header; rows are `checkbox`. |
| Peek card, quick form, reminders window | Non-modal `dialog`. |
| Announcements | One polite live region. After navigation: "Week of 14 to 20 December 2026, 23 events, 4 calendars shown". Also results of gestures and failures. |

### 16.5 Accessible name of an event

The parts appear in this fixed order and empty parts are left out: title; date; start to end, or "all day"; location; "calendar <name>"; show-as; "repeats" or "changed occurrence"; "private"; the user's response; "cancelled"; "organised by <name>".

### 16.6 Further criteria

- SC 2.5.7 dragging: section 7.5. SC 2.5.8 target size: cards, bars and chips are at least 24 px high (V7).
- SC 1.4.1 use of colour: show-as and calendar are repeated as pattern, icon or text.
- SC 1.4.11 non-text contrast: hollow and hatched bars use the text colour, which has at least 4.5:1 against the fill. The solid bar of some hues stays below 3:1 against its fill (yellow 1.2:1, computed), as in the reference; solid is therefore the default state, and every other state adds an outline or pattern.
- `prefers-reduced-motion`: view changes and popovers do not animate, the engine's animations included.
- Tests: bUnit asserts names and key handling of cowlook's components; Playwright runs an axe-core scan per view; a manual pass with NVDA and Narrator belongs to G10.

## 17. Capability-driven behaviour

The UI obeys capability flags per calendar (D-14) and never branches on the back-end type (REQ-ARCH-03). A field or command that a calendar can never carry is hidden. A command that is unavailable for the moment is disabled with a reason. The flags are defined in 09, section 3.3, and travel in `capabilities`, `limits` and `scheduling` of a calendar (05, section 5.14). The SOGo column is read from source (G4).

| Capability (flag) | UI effect | SOGo, R1.2 | Generic CalDAV, R2 | Graph, R3 |
|---|---|---|---|---|
| Events can be edited (`writeEvents`; `canEdit` per occurrence) | Drag, edit, delete; calendar in pickers | From the DAV privileges | The same | From the back end |
| Scheduling (`scheduling`, `schedulingMessage`) | 10.1 | `server` for both, no message | By mode | `server` for both; message with an answer or a cancellation |
| Can invite (`attendees`) | Attendees field | Own calendars; not in calendars of colleagues | Per server | Yes |
| Organiser (`organizerAddresses` of the account) | Organiser field | The mailbox's default identity only | Addresses the server reports | Account address |
| Show-as values (`showAsExtended`) | Show as | Free, Busy. Tentative is displayed, others show as busy | The same | Free, Tentative, Busy, Out of office, Working elsewhere |
| Private (`classification`) | Private | Yes; confidential is preserved | Yes | Yes |
| Recurrence rules (`freeFormRecurrence`) | 8.4 | Any rule is displayed and kept; the editor offers six patterns | The same | Six patterns |
| Floating times (`floatingTimes`) | 8.3 | Not kept: SOGo stores UTC, so cowlook saves the display zone | Kept | Do not exist |
| Reminder state (`serverReminderState`) | Snooze, dismiss | Kept by cowlook | Kept by cowlook | Kept by the back end |
| `limits.maxReminders`, `categories`, `freeBusyLookup`, `attachments`, `htmlDescription`, `manageCalendar`, `sharing`, `proposeNewTime`; `createCalendars`, `openShared` of the account | the functions marked after R1 or later | after R1 | after R1 | R3 |

An unknown show-as value is treated as Busy.

## 18. Structure, states and data flow

### 18.1 Components and libraries

**Today** see 2.4. The names below are those of the target.

| Layer | Parts |
|---|---|
| Pure libraries | `GridTime` (5.6, snapping, month matrix) and `Swatch` in `Cowlook.Client.Core`; `RecurrenceText` in `Cowlook.Text` |
| Stores (11, section 5) | `CalendarStore` (calendars with metadata and capability flags), `EventWindowCache` (18.3), `ReminderStore`; the view state of 4.2; writes through `CalendarActions` |
| Shell of the module | `CalendarModule`, `MonthNavigator`, `CalendarList`, `SurfaceHeader` |
| Surfaces | `EngineSurface` with `calendar-engine.js` for day, work week, week and month; `AgendaView`; `DayOverflowPopover` |
| Overlays | `EventPeek`, `QuickEventForm`, `ChangeTimeDialog`, `SeriesScopeDialog`, `CancelMeetingDialog` |
| Form | `EventForm` with `TimeField`, `TimeZonePicker`, `RecurrenceEditor`, `AttendeeTracking` |
| Hosted outside the module | `InvitationCard`, `ReminderWindow`, `AgendaPane`; they live in `Cowlook.UI.Calendar` and are placed through slots of `Cowlook.UI` (D-63) |

### 18.2 Surface contract

**Today** the surface takes days, items, preferences and the selection as parameters and reports through `SurfaceActions` (peek, open, menu, keys, open day, "+N"), `Selected` and `Moved`.

The engine sits behind this contract, which this section owns; how a surface is hosted is in 11, section 9.2. Nothing above the contract knows which engine draws the grid.

```csharp
public sealed record SurfaceModel(
    CalendarViewKind View, DateOnly RangeStart, int DayCount,
    int TimeScaleMinutes, DayOfWeek FirstDayOfWeek, WorkingHours WorkingHours,
    DateOnly Today, int NowMinute,                 // in the display zone; the surface never reads a clock
    IReadOnlyList<SurfaceCalendar> Calendars,      // id, swatch key or custom slot, order
    IReadOnlyList<SurfaceOccurrence> Occurrences,  // wall clock of the display zone, texts, encodings, canEdit
    SlotRange? Selection);

public interface ICalendarSurfaceEvents
{
    Task RangeSelected(SlotRange range, ElementBounds anchor);
    Task GestureCommitted(GestureCommit commit);                 // move, resize
    Task OccurrenceActivated(string occurrenceKey, Activation kind, ElementBounds anchor); // peek, open, menu, delete, move mode
    Task DayActivated(DateOnly day, DayActivation kind, ElementBounds anchor);             // "+N more", open day
}

public sealed record GestureCommit(
    GestureKind Kind, string OccurrenceKey,
    DateOnly StartDate, int StartMinute,   // wall clock in the display zone, already snapped
    DateOnly EndDate, int EndMinute, bool AllDay);
```

In this contract `OccurrenceKey` is the event id joined with the occurrence key of 05, because the latter is unique only inside one series.

### 18.3 Windows and refresh

**Today** `CalendarService` keeps the events of up to eight months and asks for the next and previous ones 300 ms after a navigation. There is no `watch`: the server looks once a minute as long as somebody is here (09, 9.1).

The refresh loop is that of 11, section 5.6; events and types are defined in 05, section 6.

1. `EventWindowCache` requests occurrences per month (`events/query`), padded to whole weeks, for the visible calendars. It keeps six windows, or 10,000 occurrences, in least-recently-used order and requests the next and previous period 300 ms after a navigation has settled.
2. The visible window is registered as an open query of type `event` with its calendars. A `change` event of that type that names one of them, or none, makes the client ask the window again; the other cached windows with that calendar are marked stale and are asked again when they are shown.
3. After a reconnect the first `state` event is compared with the tokens held; if the token for `event` differs, the visible window is asked again. If the stream cannot be kept open, `GET states` every 30 seconds does the same. No time spans and no changed objects travel on the stream.
4. Types `calendar` and `reminder` refresh the calendar list and the reminder list.
5. While a calendar view or the agenda pane is visible the client calls `calendars/actions/watch` for the visible calendars and repeats it before the announced time runs out. The server then checks them every 90 seconds, otherwise every 10 minutes (D-25). When the browser tab is hidden the calls stop; when it becomes visible again the first call causes an immediate check. A change made on a phone therefore appears within about 90 seconds in an open calendar.
6. `calendar.sync` calls the account's `sync` action.

### 18.4 States of the module

| State | What the user sees |
|---|---|
| First load | The navigator and the empty grid appear at once; the calendar list shows skeleton rows; a progress bar runs under the surface header until the first window has arrived. There is no full-surface spinner. |
| Engine not loaded yet, or its script fails | The empty grid area with the progress bar; on failure a message bar with Retry and a button that opens the agenda view, which needs no engine. |
| First synchronisation of an account | The group header shows "Synchronising"; events appear as windows are refreshed. |
| Window loading after navigation | Cached occurrences if any, otherwise the empty grid, plus the progress bar. |
| Window failed | Cached occurrences stay with a message bar "Could not refresh" and Retry; without a cache the bar reads "Events could not be loaded". |
| All calendars hidden | The empty grid and a message bar "No calendar is selected". |
| Account not connected | 3.5; its events remain visible and cannot be edited. |

## 19. Performance targets

These are the pass criteria of G10 on the reference devices of `../plan/03-spikes.md`, engine wrapper included. They are design targets; none has been measured there.

**Today**, on the development machine, inside the page, windows already loaded, median: week with 150 events 209 ms, with 1,000 events 674 ms; month 202 ms and 1,349 ms. The first two lines are missed.

| Scenario | Target |
|---|---|
| Week with 150 occurrences painted from a cached window after navigation | under 150 ms |
| Stress: 1,000 occurrences in range, week or month | under 500 ms |
| Drag and resize | no visible stutter; one interop call per gesture |
| Peek card after a click | under 50 ms from cached data |
| Showing or hiding a calendar | under 100 ms, without a request when cached |
| Engine script, first use | at most 0.25 MiB compressed; loaded when the module is first opened |

## 20. Decided scope table

This table is the scope of the calendar module. The SOGo parity table in 02, section 6, follows it.

| Area | R1.2 | after R1 | R2, R3 | later | omit |
|---|---|---|---|---|---|
| Views | Day with 1 to 7 days, Work week, Week, Month, Agenda; Today, previous, next, range title | Filter, calendar search and print (built), split view (built), month day pane, week numbers | | | |
| Time grid | Time scale 60, 30, 15; working hours; current-time line; all-day lane; overlap | Time scale 10, 6, 5, one more time zone and working hours per day (**today** built); slot cursor | | | Weather, work location |
| Left pane | Month navigator; calendar list with show, hide, colour, order, default | Custom colour, rename, details, stored width, dragging | Several account groups (R2) | Export | User-defined groups, charms |
| Add calendar | Link to SOGo | Blank calendar, subscribe from web, upload from file, from a person | | Holidays, birthdays (**today** built) | |
| Creating and editing | Quick form, full form, move, resize, "Change time", move mode, peek card, context menus, delete | Copy, duplicate and rename (built), undo, drag between all-day lane and grid | | Move between calendars | |
| Event properties | Title, time, all day, time zone, location, plain description, one reminder, Free and Busy, Private | Several reminders, categories, attachments (show), HTML description, online-meeting link | Show-as editing of all values (R3) | Adding attachments, creating e-mail reminders | Creating provider meetings, room finder |
| Recurrence | Six patterns, three end conditions, "This event" and "All events in the series", custom rules kept; *should:* "This and all following events" | | | | |
| Meetings | Attendees; invitations, updates and cancellations sent by the server (G4); Accept, Tentative, Decline in calendar and mail; replies and cancellations applied when opened; tracking | Scheduling assistant, conflicts in the invitation card, response options | Messages and choice of recipients, choice of organiser (R2) | Delegate, forward, draft meetings (proposing a new time is built) | Follow, in-person responses |
| Calendars | Every calendar the back end lists, including shared ones already subscribed to; overlay; read-only calendars; notice about web calendars | Subscribed web calendars; opening a colleague's calendar; create and delete calendars | Generic CalDAV calendars (R2), Graph calendars (R3) | Managing shares | |
| Reminders | Window with snooze and dismiss | Desktop notifications, automatic dismissal | Back-end reminder state for Graph (R3) | Sound, notifications while no tab is open | |
| Outside the module | Invitation card in mail; *should:* agenda pane | | | Response buttons in the message list | Task tab |
| Platform | Dark mode, keyboard, desktop and tablet width | Phone layout | | Right-to-left check | |

## 21. Items to measure on a live reference

The capture session (WP-010) settles these values. Until then they are proposals.

1. Hour height at each time scale; gutter width; height of day header and all-day rows; left pane width.
2. Card radius, padding, font sizes and weights; width of the status bar; content of a 30-minute card.
3. Colours of cards in dark mode; whether dark cards have a border.
4. Patterns for tentative; whether the dashed outline follows show-as or the response.
5. Rendering of cancelled, declined and past events; shading of past days and of weekends in month view.
6. Slot selected by a single click at each scale; snap increments of move and resize.
7. Initial scroll position of a time grid; step of an N-day view.
8. Month view: chip content, height, when "+N more" appears, look of the overflow popover.
9. Layout of the peek card and of the current event form; the recurrence dialog.
10. The reminder options offered; the default reminder of all-day events.

## 22. Acceptance criteria (R1.2)

"Unit" and "component" run without a browser, "browser" is the end-to-end suite with recorded calendar data, "rig" the mailcow test server.

| # | Criterion | Tested in |
|---|---|---|
| 1 | The five views render for any anchor date; previous, next and Today behave as in 4.1 and 3.3; view, day count, time scale and visible calendars are restored in another browser after sign-in. | browser |
| 2 | Every line in the first column of 2.5 is met by the chosen engine; the result is recorded in `../plan/03-spikes.md` and repeated as a test with every update of the engine. | browser |
| 3 | The month navigator is one tab stop, starts weeks on the configured day, marks today in the display zone and accepts clicks on days of adjacent months. | component |
| 4 | Fixtures pass for Europe/Berlin on 2027-03-28 and 2027-10-31 and for America/New_York on 2027-03-14 and 2027-11-07: 24 hour rows, the skipped hour empty, the repeated hour drawn once. An all-day event on 24 December is shown on 24 December with the display zone set to Pacific/Apia and to America/Los_Angeles, whatever the zone of the browser. | unit, browser |
| 5 | Selecting a slot, typing a title and pressing Enter creates an event in the default calendar at that time; Escape creates nothing. | browser |
| 6 | Move, resize and calendar reordering can each be completed with single clicks alone and with the keyboard alone (D-44). | browser |
| 7 | When the server answers a move with a version conflict, the event returns to its previous position and a toast is announced. When the answer to a move is lost and the request repeated, the event ends at the new position without a message. | browser |
| 8 | Events of a read-only calendar cannot be dragged and offer no edit or delete command. | component |
| 9 | Moving an occurrence of a series asks for the scope; with a changed day, "All events in the series" is disabled. | component |
| 10 | The recurrence editor produces the request of 05, section 5.15, for each of the six patterns with each of the three end conditions, and `RecurrenceText` renders them in English and German. Saving a changed title on an event whose rule the editor cannot express leaves the rule unchanged. | unit, component |
| 11 | A calendar without the flag `showAsExtended` offers exactly Free and Busy. With both scheduling modes `server` no form, dialog or card offers a message, a choice of recipients or "Do not notify", and none claims that an invitation was sent. | component |
| 12 | A list with invitation mail shows the marker without a request for any invitation. Opening the message shows the card; accepting writes the answer to the calendar, updates the state line and removes the dashed outline. An outdated invitation offers no response buttons. | browser, rig |
| 13 | Opening a reply from an attendee or a cancellation from the organiser updates the calendar without a click and says so; the same message from another sender shows the warning and changes nothing; an update of a meeting changes nothing until a button is chosen. | browser, rig |
| 14 | On a SOGo calendar the organiser is shown as text with the mailbox's address. In a calendar of a colleague there is no attendee field. | rig |
| 15 | Hiding a calendar removes its events within 100 ms without a request; "Show only this" leaves exactly one calendar visible. | browser |
| 16 | The style sheets of the module, the engine mapping included, contain no colour literal, and switching the theme changes every part of the grid without reloading the engine. | build check, browser |
| 17 | The notice about web calendars appears at the first start of the module and never again after either button, also in another browser. | browser |
| 18 | A snooze in one tab removes the reminder in a second tab within 5 seconds and it returns at the snoozed time in both. | browser |
| 19 | An event created on a phone appears in an open week view within 110 seconds without user action, also when the stream was interrupted meanwhile; with the calendar closed and mail open the client sends no `watch` call unless the agenda pane is open. | rig |
| 20 | An axe-core scan of each view in both themes reports no violation of the AA rule set. Every event exposes the accessible name of 16.5. | browser |
| 21 | Visual regression images exist for each view in both themes, and the owner has approved them beside the mock-ups of WP-010. | browser |
| 22 | The targets of section 19 are met on the reference devices. | browser |

## 23. Needs from the API

| # | Need | Contract in 05 | From |
|---|---|---|---|
| 1 | Calendars with capabilities, status and per-user metadata; changing the metadata | `calendars` (`GET`), `calendars/{calendarId}` (`PATCH`) | R1.2 |
| 2 | Occurrences of a window: the row carries every field a card and the peek card need at once | `events/query` | R1.2 |
| 3 | Event detail with description, tracking, recurrence, reminders | `events/{eventId}`, `…/occurrences/{occurrenceKey}` | R1.2 |
| 4 | Event write model, scopes, `exceptions`, `returnWindow` | 5.15: `PUT`, `PATCH`, `DELETE`, `actions/respond` | R1.2 |
| 5 | Problem codes of 7.8 | 3.10 | R1.2 |
| 6 | Reminders | 5.16 | R1.2 |
| 7 | Invitation card with `applyOnOpen` | `messages/{messageId}/invitation` with `actions/respond` and `actions/apply` | R1.2 |
| 8 | Stream events `state` and `change` for `calendar`, `event`, `reminder`; `GET states` | 6 | R1.2 |
| 9 | Calendar in view; synchronise now | `calendars/actions/watch`; `accounts/{accountId}/actions/sync` | R1.2 |
| 10 | Address of SOGo's calendar | `links` of the account, 5.2 | R1.0 |
| 11 | Creating calendars, subscriptions, import, colleagues' calendars, free/busy, event search, cancelling with a message | 5.14, 5.15 | after R1 |

## 24. Needs from storage

Per-user calendar metadata and reminder state (durable, keyed by the durable calendar id, D-61); the occurrence window with every field of the row; the default calendar, view state and settings in the settings document. Tables: 06, 4.10, 4.12 and 4.13.

## 25. Configuration needs

One switch for the module, `Features:Calendar` (**today** refused as not built). Intervals and sizes are constants (D-115). When the module is switched off, and until R1.2, the calendar button opens SOGo's calendar.

## 26. Open issues

| # | Issue | Relates to | Resolution used here |
|---|---|---|---|
| 1 | Which of the two engines, and which rules of 2.5 it misses | G10 | Both are plausible: EventCalendar is smaller and offers side-by-side calendars later, but its next major version is in preparation; FullCalendar is the larger project, and its side-by-side view is a paid product (R13). |
| 2 | Whether an engine takes "today", the current time and event times without a zone from outside | G10 | Binding in 2.5; the adapter draws the current-time line if needed. |
| 3 | Several values of R12 were changed: minimum card height 24 px instead of 20, column clamp instead of a three-day fallback on tablets. | R12 sections 2.2, 2.9 | Reasons in V7 and section 15. |

**Unverified**: everything SOGo does with invitations and shared calendars (G4); screen-reader behaviour of the engine's grid and the performance targets (G10); forced colours and time-zone data in the browser (G10, G12).
