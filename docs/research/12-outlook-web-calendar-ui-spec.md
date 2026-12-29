# 12 - Outlook web calendar UI anatomy and custom Blazor scheduler specification

> cowlook research report | 2026-12-26 | status: draft, not yet cross-verified

**How to read the evidence.** Keys in square brackets resolve in section 6. Statements are tagged with their basis:
`(doc)` Microsoft documentation text, `(shot)` an official Microsoft screenshot stored under `/home/vscode/cowlook/research/ui-refs/calendar/`, `(sampled)` pixel values sampled from such a screenshot, `(rel)` official release notes, `(src)` cloned source code, `(mem)` the author's recollection of the product, **UNVERIFIED** against a live account, `(design)` a cowlook design proposal and not an Outlook fact.
No live outlook.com session was available in this phase, so pixel metrics are either sampled from (partly down-scaled) screenshots or proposals.

## 1. Executive summary

- **There is no scheduler to reuse.** Fluent UI Blazor v5 ships only `FluentCalendar`, `FluentDatePicker` and `FluentTimePicker` (`fluentui-blazor/src/Core/Components/DateTime/`), no scheduler directory exists. Radzen's MIT scheduler renders one DOM element with handlers per time slot, uses HTML5 drag and drop and plain `DateTime` (`radzen-blazor/Radzen.Blazor/Rendering/WeekView.razor:63`, `DropableViewBase.cs:40-52`). cowlook needs a custom scheduler; it is the largest single UI work item of the calendar module.
- **The Outlook surface is conceptually small and well documented at feature level:** Day (1 to 7 days), Work week, Week, Month; overlay versus Split view; time scale 60/30/15/10/6/5 minutes; Filter; Saved views; Print [M1][M2][M3] (shot).
- **The interaction model changed in 2025-2026** and the support articles lag behind: the quick-compose pop-up was replaced by inline creation (2025-09), inline title editing followed (2026-02), Ctrl+drag copies (2026-07), cut/copy/paste of events (2025-10), arrow-key month grid with Shift+arrow multi-day selection (2026-01) [L1][L2]. The month-view "selected day" agenda pane was removed in 2025-11 with strong user push-back [Q2]. cowlook must decide which generation to copy (recommendation in section 3).
- **Visual encodings are verified for the common cases:** left status bar (solid = busy, white = free, hatched = tentative), dashed outline for tentative or unanswered items, lock for private, circular arrows for recurring, `[Draft]` prefix, `[In-person]` suffix, inline Join button [M20][M17][M21][M23] (shot). Out of office and working elsewhere are only documented for classic Outlook.
- **Colours are derivable.** The 15 standard calendar colours sampled from Microsoft's screenshot match Fluent global colours one to one (burgundy, red, orange, yellow, brown, seafoam, green, teal, cyan, blue, navy, purple, lilac, magenta, platinum), plus one custom colour. A chip is: background = base mixed with about 76 % white, 5 px bar = base, text = base at about 56 % luminance (sampled). Fluent's token source gives the dark-mode counterpart (background `shade30`, text `tint40`, bar `tint30`) [F1].
- **CalDAV cannot carry everything Outlook shows.** Show-as has two states in iCalendar (`TRANSP`); SOGo only models opaque or transparent (`sogo/SOPE/NGCards/iCalEvent.m:166-172`), keeps alarm snooze state in its own database column `c_nextalarm` (`sogo/SoObjects/Appointments/SOGoCalendarComponent.m:1505-1524`) and dispatches only iTIP `REQUEST`, `REPLY`, `CANCEL` (`SOGoAppointmentFolder.m:2478-2482`). The cowlook server therefore needs its own per-user calendar metadata store (colours, order, visibility, category colours, reminder state, view settings).
- **Microsoft Graph covers nearly all of it natively** (`showAs`, `sensitivity`, reminders with snooze and dismiss, `getSchedule`, `proposedNewTime`, cancel with comment, master categories), with one notable limit: calendar `hexColor` is read-only [G1][G2][G8][G10][G11].
- **Layout algorithm is settled prior art:** greedy column packing per collision cluster, equal columns per cluster, expansion to the right until the first collider, minimum-height floor that also extends the collision span. FullCalendar (MIT) documents it cleanly (`fullcalendar/packages/preact/src/timegrid/seg-placement-adapter.ts:214-360`). Wino-Mail has a C# version but is GPL-3.0: read, do not copy.
- **Blazor constraints are explicit in Microsoft's own guidance:** avoid thousands of component instances, do not bind high-frequency pointer events to .NET, avoid fine-grained interop [B1][B2]. Gestures belong in one JS module per surface with a single commit call.
- **The grid is a wall-clock grid in the display time zone.** DST days, all-day (floating) events, secondary time-zone gutters and Windows versus IANA zone names need explicit rules (section 2.11).
- **Accessibility is a hard requirement, not polish:** WCAG 2.2 SC 2.5.7 demands a non-drag alternative for every move and resize [W1]; Outlook's keyboard model is documented and can be adopted [A1][A2][A4].
- **Proposed v1 cut:** must = four views, many calendars from many accounts in overlay, inline create, move, resize, peek, full form with recurrence, reminders, RSVP, dark mode. Should = Split view, scheduling assistant, categories, secondary time zone, print, search. Later = propose new time on CalDAV, saved views, sharing UI. Omit = weather, charms, work location, Copilot, Bookings, Teams-specific features.

## 2. Findings

### 2.1 Module layout

Microsoft names four regions: "Horizontal navigation bar at the top", "Ribbon tabs below the navigation bar", "Navigation pane on the left", "Current calendar" [A2] (doc). Region cycling order on the web (Ctrl+F6): New event button, date picker, calendar list, view switcher, calendar view options, calendar view [A2] (doc). Microsoft's own vocabulary for the main area is "calendar surface", for the click pop-up "peek view", for slot creation "quick view" [T1] (doc).

| Region | Contents | Evidence |
|---|---|---|
| App header (shared with Mail) | Search box with scope chip "Selected calendars" and a filter button; right side My Day, notifications, settings, help | `outl-webcalendarsearch.png`, `new-outlook-my-day-calendar-tab.png` (shot) |
| Ribbon, classic layout | Tabs Home, View, Help; a hamburger left of the tabs collapses the left pane. Home: group New (split button **New event**), group Arrange (**Day** with drop-down, **Work week**, **Week**, **Month**, **Split view**); Share; Print; Add calendar | `new-outlook-calendar-changeview.png` (shot); "on the Home tab, select Print" [M32]; "Home > Add calendar > Add from directory" [M38]; Share on the toolbar [M31] (doc) |
| Ribbon, View tab | Day, Work week, Week, Month, **Saved views**, **Split view**, **Time scale**, **Filter**, **Calendar settings** | `new-outlook-calendar-timescale.png`, `newoutlook-calendar-hidedeclinedevents.png` (shot) |
| Ribbon, simplified layout | One row of toggle buttons: Day (drop-down), Work week, Week, Month, Split view | `toggle-calendar-split-view.png` (shot) |
| Filter menu | All, Appointments, Meetings (submenu), Categories (submenu), Show as (submenu), Recurrence (submenu), Privacy (submenu), Hide declined events | `newoutlook-calendar-hidedeclinedevents.png` (shot), [M18] |
| Surface header | **Today** button, previous and next chevrons, range title with a drop-down chevron ("September 12 - 18, 2024") | `scheduling-in-person-events-screenshot-two-jpg.jpg`, `new-outlook-worklocation-calendar.png` (shot) |
| Left pane | New event (in the older toolbar layout), date picker, Add calendar, calendar list | "The navigation pane contains the New event button at the top, and a date selector and a calendar list below it" [A2] (doc) |
| Right pane | My Day (section 2.7) | [M24] |

The **Day** drop-down selects the number of days; a three-day view has its own shortcut (Alt+3) [A1] (doc). The menu labels (1 to 7 days) are (mem), UNVERIFIED. New event is a split button; since 2026-03 its menu also lists meeting templates [L1] (rel).

**Mini-month ("date picker", "Date Navigator").** Month title with a drop-down, weekday initials, six week rows, today as a filled accent circle (`new-outlook-my-day-calendar-tab.png`, shot). "Shading indicates the period you're currently viewing, and darker shading marks the current date" [M34] (doc, legacy text, same behaviour today per mem). Week numbers can be shown in the navigator and in Month view and are off by default [M9] (doc). Clicking a date navigates the surface to the period containing it; clicking the title opens a month and year picker (mem).

**Calendar list.**
- Groups with a collapse chevron. Work accounts start with "Calendars, Other calendars, and People's calendars" [M4]; Outlook.com starts with one group "My calendars" [M5] (doc). Groups created by the user can be renamed and deleted; calendars can be moved between groups ("Move to") [M4]. Account names in the pane are customisable since 2026-06 and calendars can be sorted alphabetically from the context menu since 2026-04 [L1] (rel).
- Row: circular colour check box (filled circle with a white tick when shown, outlined circle when hidden), name, a "…" button on hover; long groups end with a "Show all" link (`outlookcom-preview-renamecalendar.png`, `outlook-web-calendar-color-selection.png`, shot). Clearing the tick only hides the calendar [M4] (doc).
- Context menu, own calendar: Show this only, Sharing and permissions, Rename, Remove, Color (submenu), Charm (submenu), Move up, Move down, Move to (submenu) (both screenshots above). Foreign calendar: show only this one, remove, change colour, move [M4] (doc). Drag and drop reorders calendars and groups [M5] (doc).
- Colour submenu: "Automatic", 15 swatches in two rows, "Custom" (section 2.6).

**Add calendar dialog** (`outlook-web-calendar-edit-calendar.png`, shot; [M25][M26][M27][M28] doc). Left navigation: Recommended, Edit my calendars, Create blank calendar, Subscribe from web, Upload from file, Holidays, Birthdays, Add from directory or Add a person's calendar (work accounts), Add personal calendars, plus consumer content (TeamSnap, Sports, TV).

| Flow | Fields and behaviour |
|---|---|
| Create blank calendar | Name, colour, charm, "Add to" group, Save [M25][M38] |
| Edit my calendars | Calendar drop-down, name, colour swatches with "Customize", charm grid, "Share this calendar", Save, Discard, Remove calendar (shot) |
| Subscribe from web | URL, then Import. "This can sometimes take more than 24 hours"; refresh "approximately every 3 hours" (Outlook.com) or "every 6 hours" (work) [M26] |
| Upload from file | Browse for an .ics file, choose the target calendar, Import; a one-time snapshot that never refreshes [M26] |
| Holidays | Pick countries (filterable list); the calendar is added to My calendars [M25][M27] |
| Birthdays | "Turn on the birthday calendar" per account; entries come from contacts, adding a birthday creates a contact [M28] |

### 2.2 Time-grid views (Day, multi-day, Work week, Week)

| Element | Specification | Evidence |
|---|---|---|
| Columns | Day = 1 to 7 consecutive days; Work week = the configured work days; Week = 7 days from the configured first day | [M1][M6] (doc) |
| Time scale | 60, 30, 15, 10, 6, 5 minutes. Menu text: "60 minutes - Least space for details" … "5 minutes - Most space for details". Smaller interval means taller hours | [M2] (doc), `new-outlook-calendar-timescale.png` (shot) |
| Time gutter | One label per hour in the configured time format ("9 AM"); the label of the current hour is accent-coloured and bold | week screenshots (shot) |
| Extra time zones | One additional gutter column per added zone, each headed by its label ("Seattle", "PST"). Settings: Add time zone, Label, "Show in calendar", Move up, Move down, Remove. "The second time zone is visible only when you view the calendar in day or week view" | [M8] (doc), (shot) |
| Grid lines | Solid line per hour, lighter line per sub-slot | (shot) |
| Working hours | "Nonworking hours appear in a darker color than the rest of your calendar" | [M6] (doc); `#FFFFFF` versus `#FAFAFA` (sampled) |
| Day header | Weekday abbreviation over the day number; today's number sits in a filled accent circle; optional weather and work-location icons on the right | (shot) |
| All-day lane | Between header and grid; the gutter cell shows the time-zone label. Bars span day columns, one text line "Title Location Organizer", trailing icons (recurrence, attachment). New all-day events "automatically show as free" | (shot), [M13] (doc) |
| Now indicator | Accent dot at the left edge of today's column, 2 px accent line across today's column, thin dashed accent line from the gutter across the preceding day columns | `new-outlook-worklocation-calendar.png` (shot); line about `#1A73C0` (sampled, scaled image) |
| Overlaps | Side-by-side columns inside the day, equal widths within one collision cluster, later start further right | (shot); algorithm in 2.11 |
| Initial scroll | Not documented. (mem): the start of the working day is near the top | UNVERIFIED |
| Past days | In two official mock-ups the weekday before "today" is shaded like the weekend, while time before "now" inside today is white | (sampled); meaning ambiguous, needs a live check |
| Navigation step | "In Day view, move to the previous day. In Week and Work Week views, move to the previous week. In Month view, move to the previous month"; Today returns to the range containing today and keeps the view | [A1] (doc); Today (mem) |

**Proposed metrics** (design, to be calibrated in the measurement spike). In both official week mock-ups the hour pitch at the 30-minute scale is about 5.5 % of the image width, which suggests roughly 70 to 90 px per hour on a desktop window.

| Metric | Proposal |
|---|---|
| Hour height by time scale | 60: 48 px; 30: 80 px; 15: 128 px; 10: 168 px; 6: 240 px; 5: 264 px |
| Time gutter | 56 px per zone |
| Day header, all-day lane | 56 px; 26 px per lane, at most 4 lanes before an overflow link |
| Minimum card height | 20 px (one text line) |
| Card | 4 px status bar, 4 px radius, 4 px by 8 px padding, 12 px semibold title, 12 px regular secondary lines |
| Left pane | 240 px, collapsible |

**Event card anatomy** (week screenshots, shot and sampled; radius and gap are estimates from down-scaled images). Rounded rectangle (about 4 px radius) with a 1 px gap in the surface colour to neighbours; a status bar on the left edge; tinted background; line 1 title in semibold, optionally preceded by a charm or meeting icon; line 2 location; line 3 organizer (meetings only); status icons right-aligned at the bottom (recurrence, in-person, attachment). The meeting that is about to start carries an inline **Join** button. Sampled colours on the default blue: background about `#B2D8F4`, bar about `#077DD7`; tentative or free variant background about `#D5EAF9`; a category-coloured card: background `#EEAED6`, bar `#E60790`.

| Duration at 30-minute scale | Content | Basis |
|---|---|---|
| 30 minutes | One line: title, icons right-aligned | (shot) |
| 60 minutes | Title, location, organizer | (shot) |
| Longer | Same three lines, top-aligned, no wrapping beyond the available lines | (shot) |
| Shorter than one slot | Minimum-height one-line chip | (mem), UNVERIFIED; cowlook rule in 2.11 |

**State encodings.**

| State | Encoding | Evidence |
|---|---|---|
| Busy | Solid, darker left bar | "A white edge indicates free, and a darker color indicates busy" [M20] (doc), (shot) |
| Free | White (hollow, outlined) left bar | [M20] (doc); all-day bars in (shot) |
| Tentative | Diagonally hatched left bar; in the screenshots also a dashed outline and a lighter fill. Whether the dashed outline follows show-as or "not yet answered" cannot be separated from the evidence | (shot) |
| Out of office | Classic: "items set to Out of office appear with a purple color" [M20] (doc). Web: purple bar (mem) | partly UNVERIFIED |
| Working elsewhere | Dotted pattern bar (mem, classic) | UNVERIFIED |
| Private | "a lock symbol appears on the event" | [M17] (doc) |
| Recurring | Circular-arrows icon bottom right | (shot) |
| Exception of a series | Struck-through recurrence icon (mem, classic) | UNVERIFIED |
| Category | The card takes the category colour; several categories are shown since 2026-07 | `new-outlook-calendar-assign-category.png` (shot), [L1] (rel) |
| Online meeting | "Microsoft Teams Meeting" as location line, Join button when imminent | (shot) |
| In-person | "[In-person]" title suffix and a dedicated icon | [M23] (doc), (shot) |
| Draft meeting | "It will show on your calendar as [Draft] along with the title" | [M21] (doc), `image-2-v-3.png` (shot) |
| Declined | Hidden unless "Show declined events on your calendar" is on; then shown and "your time will be shown as free"; Filter can hide them again | [M18] (doc) |
| Cancelled by organizer | "Canceled:" title prefix with a remove action (mem) | UNVERIFIED |
| Reminder set | No icon on the card in the web UI (mem) | UNVERIFIED |
| Past events | No dimming of cards (mem) | UNVERIFIED |

### 2.3 Month view

| Element | Specification | Evidence |
|---|---|---|
| Grid | Weekday header, 4 to 6 week rows, adjacent-month days filled in, first day per setting | (mem) for details; view itself [M1] |
| Week numbers | "On the left margin of the calendar, you'll see numerals representing the week numbers"; rule selectable: first day of the year, first four-day week, first full week | [M9][M6] (doc) |
| Chips | One line, 24 px high, 5 px bar, tinted background (sampled from the colour-picker preview). Timed events show start time and title; all-day and multi-day items are bars across cells that continue on the next week row | chip (sampled); content (mem) |
| Overflow | "+2 more", "+4 more": "The number displayed is dynamically determined by the space available in each calendar cell"; clicking it displays the remaining events of that day; no setting shows all | [Q3] (community Q&A answer, 2026-08) |
| Selected-day pane | The right-hand agenda for the selected day (documented for legacy OWA in [M34]) was removed in 2025-11 in favour of My Day; many users ask for it back | [Q2] |
| Keyboard | "Use arrow keys to navigate around the calendar month view surface. Use Shift + Arrow to select multiple days and create multi-day events" | [L1] 2026-01-09 (rel) |
| Split view | Not available: "You can view the Day, Week, or Work week views in either merged or split view" | [M4][M5] (doc) |
| Weekend toggle | No documented option in the current web UI; one commenter in [Q2] says the choice "has been taken away" | weak evidence |

### 2.4 Interactions

| Gesture | Behaviour | Evidence |
|---|---|---|
| Click an empty slot, then type or press Enter | Inline creation: title and time only, saved into the default calendar; other properties require reopening the event. How the inline editor looks is (mem) | "Calendar: Replace quick compose pop-up with inline appointment creation" [L2] 2025-09-26 (rel); "you can drag to select a time block and hit enter or start typing to create the event" [Q1] |
| Drag across empty slots | Selects a time range that feeds the same creation path | [Q1] |
| Older quick compose | Pop-up with title, date, start "to" end, All day, Repeat, location with suggestions, attendees, reminder, free-time suggestions, calendar picker, Save or Send, "More options" / "More details" | [M11][M12] (doc) |
| Double-click an empty slot | Opens the full form | legacy [M34] (doc); current (mem) |
| N (web), Ctrl+N (new Outlook) | New event in the full form | [A1] (doc) |
| Click an event | Peek card | "left-clicking on the event" [T1]; "event callout" [M34] (doc) |
| Double-click or Enter on an event | Full form (owner) or read-only event view (attendee) | [M13][A4] (doc) |
| Inline title edit | "Edit appointment titles inline on the calendar surface (in week view grid and for all-day events)"; the trigger gesture is not documented | [L1] 2026-02-20 (rel) |
| Drag an event | Move in time and across days (mem); "You can now copy calendar events by holding Ctrl while dragging them" | [L1] 2026-07-17 (rel); snap increment UNVERIFIED |
| Drag the top or bottom edge | Resize; handles are drawn as round dots on the selected item | `owa-schedulinggrid.png` (shot) |
| Ctrl+C, Ctrl+X, Ctrl+V | "Copy, cut, and paste events to different times" | [L2] 2025-10-03 (rel) |
| Drop an .ics file on the surface | Import preview | [L1] 2026-07-17 (rel) |
| Drag a task from My Day | Creates an event | [M24] (doc) |
| Move between calendars | Through the calendar picker in the form, not by dragging in overlay | [M4] (doc) |
| Edit a meeting you do not own | Not possible; classic warns that the organizer is not notified when you move it | [M13] (doc) |

**Event context menu** (`new-outlook-calendar-assign-category.png`, `outlook-calendar-edit-send-to-only-new.png`, shot): Join Teams meeting, Chat with participants, Edit (for a series: This event, This and all following events, All events in the series), Cancel (same scopes), Reply, Charm, Send to OneNote, Show as, Categorize (search box, recent categories, New category, All categories, Clear all categories, Manage categories), Private, Duplicate event, Delete. Right-clicking an empty slot offers "New event" [Q1].

**Keyboard** [A1] (doc; the article is internally inconsistent in places, for example Ctrl+Alt+2 versus Ctrl+Shift+2 for "go to calendar").

| Action | Outlook on the web | New Outlook |
|---|---|---|
| Day, Work week, Week, Month | Shift+Alt+1, 2, 3, 4 | Ctrl+Alt+1 (Day), Ctrl+Alt+2 (Work week; the article lists the same keys for Week), Ctrl+Alt+4 (Month); three-day view Alt+3 |
| Next and previous period | Shift+Right, Shift+Left | Ctrl+Alt+Right, Ctrl+Alt+Left |
| Today | Alt+Shift+Y | Alt+Shift+Y or Home |
| New item, open, delete | N, Enter, Delete | Ctrl+N, Enter, Delete |
| Next and previous event or area | Tab, Shift+Tab | Tab, Shift+Tab |
| Next region | Ctrl+F6, Ctrl+Shift+F6 | F6, Ctrl+Shift+Tab |
| In the form | Ctrl+S save, Ctrl+Enter or Alt+S send | same |

Classic Outlook additionally documents a slot-selection model that the web grid lacks and that is a good template for cowlook's non-drag path: Up and Down select the previous or next block of time, Shift+Up and Shift+Down extend the selection, Home and End jump to the start and end of the work day, Page Up and Page Down scroll by a page [A1] (doc).

**Peek card** (composed from [M11][M12][M34][T1] and the event-view screenshots; layout details (mem)).
- Header: title on a strip in the calendar colour; icon buttons for edit, delete or cancel, open the full view, close.
- Facts: date and time range, recurrence summary with "View series", location, Join button and Chat for online meetings, "<organizer> invited you".
- Owner actions: Edit; Cancel for a meeting ("Add a message if you want, and select Send") or Delete for an appointment ("In the Delete event window, select Delete again") [M12] (doc).
- Attendee actions: Yes, No, Follow, propose new time, "…" (older labels: "Tentative, Respond with note, Respond without email, or Propose new time" [M33]); "Email organizer" check box with an optional message (`hrsvp-yes-menu-button.png`, shot).
- Quick properties in the read-only event view toolbar: RSVP, Show as, Reminder, Categorize (`hrsvp-tracking-pane.png`, shot).

### 2.5 Event form, scheduling assistant, series prompts, responses

The screenshots predate the release note "We have updated the layout of calendar event forms" ([L1] 2026-02-13), so the arrangement below is the documented one, not necessarily today's.

| Area | Controls | Evidence |
|---|---|---|
| Tabs | **Event**, **Scheduling Assistant** | `outlook-draft-calendar.png` (shot) |
| Toolbar | Delete; Teams meeting; Response options; Show as ("Busy"); Reminder ("15 minutes before"); Categorize; Private; Attach; Scheduling poll; Apps; overflow | `in-person-time-suggestions.jpg`, `new-outlook-calendar-copyattendees.png` (shot); [M17] |
| Primary action | **Save** for an appointment, **Send** once attendees exist; Send is a split button with "Save as draft" ("The drop-down will only appear when at least one participant is added") | [M11][M21] (doc), (shot) |
| Calendar picker | Colour dot plus "Calendar (account address)" drop-down next to the primary action; this is also how an event moves to another calendar | [M4] (doc), `use-the-calendar-drop-down-list-at-the-top-of-the-new-event-screen.png` (shot) |
| Title | "Add a title"; a charm icon is assigned automatically from the wording | [A3] (doc), (shot) |
| Attendees | "Invite attendees" with people chips; "Optional" reveals the optional line; suggestions "based on the people you've met with or emailed recently" | [M10] (doc), (shot) |
| Suggested times | Cards such as "Tue, 9/14 10:30 AM – 12:00 PM, Available: Everyone", with a Preferences link (work accounts) | (shot) |
| When | Start date picker, start time combo box, end date, end time, **All day** toggle, **Time Zones** link, recurrence drop-down ("Does not repeat" / "Don't repeat"). Arrow keys change time "by half an hour" | (shot), [A3][M20] (doc) |
| Location | "Search for a room or location" with suggestions and "Browse more rooms"; In-person event toggle; Teams meeting toggle | [M11][M23] (doc), (shot) |
| Body | Rich text editor ("Add a description or attach documents"), attachments, signature insertion since 2026-05 | [A3] (doc), [L1] (rel) |
| Side strip | Day view of the chosen date next to the form: own events in grey, "Attendee's busy information appears in red on top of your calendar events", the edited event in green with two round drag handles and the text "Everyone is available" | [M29] (doc), `owa-schedulinggrid.png`, `in-person-time-suggestions.jpg` (shot) |

**Field values.**
- Show as: "Free, Working Elsewhere, Tentative, Busy, or Out of Office" [M13] (doc). Graph adds `unknown` [G2].
- Response options: request responses, allow forwarding, hide the attendee list [M11][M15][M20] (doc); the organizer can also disable new time proposals [M14] (Graph `allowNewTimeProposals`, default true [G2]).
- Reminder: default 15 minutes, "Don't remind me" turns it off, a series and a single occurrence can differ ("View series" first) [M11][M16] (doc). The full option list is (mem): at time of event, 5, 15, 30 minutes, 1, 2, 12 hours, 1 day, 1 week.
- Defaults: "Shorten duration for all events" with "End events early" or start late, "Less than one hour: 5 minutes", "One hour or longer: 10 minutes" [M22] (doc), `outlook-endearly02-weboptions.jpg` (shot); "Add online meeting to all meetings" [M6]; legacy "Default meeting length in minutes" [M6].

**Recurrence editor.** Documented: "Select Recurring, and in the Repeat window choose the recurrence interval you want for the event. Select Save" [M10]. The data model behind it is exact [G4][G5] (doc):

| Pattern type | Parameters | Example from the Graph documentation |
|---|---|---|
| daily | interval | every 3 days |
| weekly | interval, daysOfWeek, firstDayOfWeek | Monday and Tuesday of every other week |
| absoluteMonthly | interval, dayOfMonth | quarterly on the 15th |
| relativeMonthly | interval, daysOfWeek, index (first, second, third, fourth, last) | second Thursday or Friday every three months |
| absoluteYearly | interval, month, dayOfMonth | 15th of March every 3 years |
| relativeYearly | interval, month, daysOfWeek, index | second Thursday or Friday of every November every 3 years |

Range types: `endDate`, `noEnd`, `numbered` [G5]. The web dialog (mem, UNVERIFIED): start date; "Repeat every [n] [day, week, month, year]"; weekday toggle circles for weekly; a choice between "On day 26" and "On the fourth Saturday" for monthly and yearly; "Until [date]" with "Remove end date"; a summary sentence ("Occurs every Saturday until …"); no "after N occurrences" field.

**Scheduling Assistant** ([M29][M10] doc; `6601672-image-4.png` shot).
- Left column: toggle "Hide times outside of m…" (label truncated in the screenshot), collapsible groups Required attendees, Optional attendees, Rooms, each with an add link; attendee rows with avatar, name, remove button.
- Right: date heading, horizontal hour axis, one row per attendee with busy blocks in the Outlook style (solid bar = busy, hatched bar = tentative), non-working time shaded.
- The chosen time is a green translucent band across all rows with a round handle; it can be dragged and resized: "select a date and time directly on the grid, and resize the selection on the grid to change duration".
- "you can add attendees and a room, and change the date and time of the event, but you can't change the event title"; Done returns to the form; the invitation can also be sent from this tab.

**Series versus occurrence.** Opening, editing, cancelling or deleting a recurring item asks for the scope: "This event", "This and all following events", "All events in the series" [M12] (doc), also as a submenu in the context menu (shot). New Outlook wording: "Edit the one event in the series", "Edit series", "Edit this and all following events" [M13]. The read-only view offers "View Series" and "Show all instances" (`hrsvp-tracking-pane.png`, shot).

**Cancel, delete, update.**
- Organizer of a meeting: Cancel, optional message, Send [M11][M12].
- Appointment: Delete, then confirm in a "Delete event" window [M12].
- Attendee deleting a meeting: decline flow with "include a message", "without a message" or "not sent a response at all" (legacy wording [M34]).
- After changing only the attendee list: dialog "Send update" with "Only added/removed attendees" (primary) and "All attendees" [M13] (doc), `outlook-calendar-edit-send-to-only-new-or-all.png` (shot).

**Responding (RSVP).**

| Entry point | Behaviour | Evidence |
|---|---|---|
| Invitation in the reading pane | Card with title, time and "1 conflict" link, location, "<name> invited you", tabs Messages and Meeting details, Join, Chat, "Email organizer" check box, optional message, buttons **Yes** (split), **No**, **Follow**, propose new time, "…" | `new-outlook-followmeeting.png`, `hrsvp-yes-menu-button.png` (shot) |
| Message list | RSVP button without opening the message; context-menu responses since 2026-09 | [M33] (doc), [L1] (rel) |
| Calendar | Peek card and the RSVP control in the event view toolbar | (shot) |
| Tracking (organizer and attendees) | Pane "Tracking": organizer with sent time, attendees grouped "Yes: 3", "Didn't respond: 1", each with "Required" or "Optional"; menu: Search attendees, Sort A to Z, Sort Z to A, Copy attendee names, Copy all tracking information, Download as CSV | `hrsvp-tracking-pane.png`, `new-outlook-calendar-copyattendees.png` (shot) |
| Settings | Delete the invitation after responding (2025-03), decline automatically when busy (2025-08), keep declined events on the calendar | [L1] (rel), [M18] (doc) |

**Propose new time** [M14] (doc): Propose new time, then "I might attend" or "No, I won't attend", pick another slot, Done, optional message, Send. "You can't propose a new time for a recurring meeting." "This feature is only available for work or school accounts … IMAP or POP accounts from another provider are not supported." The organizer sees the proposal previewed on the invitation card ([L1] 2026-12-04).

Other verbs: Forward a meeting, with the organizer being notified [M15]; Duplicate event [M20]; Follow [M39].

### 2.6 Several calendars from several accounts

- **Overlay (merged) is the default**: "The calendar events appear overlayed on the default calendar with their assigned color" [M3]. **Split view** puts the selected calendars side by side for Day, Work week and Week; "In split view, you might have to scroll horizontally to see all of them" [M4] (doc).
- **Colour is the only calendar identity in overlay** ("The color of each calendar lets you know what items belong to which calendar" [M4]). A category overrides the calendar colour on the card (shot).
- **Default calendar for new events**: the picker in the form; inline creation always uses the default calendar, which users criticise [Q1]. Graph exposes `isDefaultCalendar` [G1].
- **Read-only calendars**: Graph `canEdit` [G1]; "ICS calendars are read-only" [M31]. Secondary calendars do not count for availability: "Only events on your primary calendar impact your availability" [M38].
- **Grouping**: one group per account, user-defined groups, per-account names customisable [M4][L1].

**Standard calendar colours.** Sampled from `outlook-web-calendar-color-selection.png` (sampled); each lands within 3 units per channel of a Fluent global colour [F1]. Light and dark columns apply Fluent's own alias mapping (light: background `tint40`, text `shade30`, bar `primary`; dark: background `shade30`, text `tint40`, bar `tint30`), which is a (design) proposal, not a measured Outlook dark value.

| # | Sampled | Fluent global | Primary | Light background | Light text | Dark background | Dark text | Dark bar |
|---|---|---|---|---|---|---|---|---|
| 1 | `#A4252B` | burgundy | `#a4262c` | `#e4afb2` | `#5c1519` | `#5c1519` | `#e4afb2` | `#c86c70` |
| 2 | `#D13437` | red | `#d13438` | `#f1bbbc` | `#751d1f` | `#751d1f` | `#f1bbbc` | `#e37d80` |
| 3 | `#F86309` | orange | `#f7630c` | `#fdcfb4` | `#8a3707` | `#8a3707` | `#fdcfb4` | `#faa06b` |
| 4 | `#FEE300` | yellow | `#fde300` | `#fef7b2` | `#817400` | `#817400` | `#fef7b2` | `#feee66` |
| 5 | `#8E562D` | brown | `#8e562e` | `#ddc3b0` | `#50301a` | `#50301a` | `#ddc3b0` | `#bb8f6f` |
| 6 | `#00CC6A` | seafoam | `#00cc6a` | `#a8f0cd` | `#00723b` | `#00723b` | `#a8f0cd` | `#5ae0a0` |
| 7 | `#0F7C0F` | green | `#107c10` | `#9fd89f` | `#094509` | `#094509` | `#9fd89f` | `#54b054` |
| 8 | `#008387` | teal | `#038387` | `#9bd9db` | `#02494c` | `#02494c` | `#9bd9db` | `#4cb4b7` |
| 9 | `#0099BC` | cyan | `#0099bc` | `#a4deeb` | `#005669` | `#005669` | `#a4deeb` | `#56bfd7` |
| 10 | `#0078D4` | blue | `#0078d4` | `#a9d3f2` | `#004377` | `#004377` | `#a9d3f2` | `#5caae5` |
| 11 | `#0026B4` | navy | `#0027b4` | `#a3b2e8` | `#001665` | `#001665` | `#a3b2e8` | `#546fd2` |
| 12 | `#5C2E91` | purple | `#5c2e91` | `#c6b1de` | `#341a51` | `#341a51` | `#c6b1de` | `#9470bd` |
| 13 | `#B145C2` | lilac | `#b146c2` | `#e6bfed` | `#63276d` | `#63276d` | `#e6bfed` | `#cf87da` |
| 14 | `#BF0077` | magenta | `#bf0077` | `#eca5d1` | `#6b0043` | `#6b0043` | `#eca5d1` | `#d957a8` |
| 15 | `#69797E` | platinum | `#69797e` | `#cdd6d8` | `#3b4447` | `#3b4447` | `#cdd6d8` | `#a0adb2` |

- Menu order is as listed (row one: 1 to 8, row two: 9 to 15), preceded by "Automatic" and followed by "Custom". "Only one custom color is allowed at a time"; the picker has a saturation square, a hue slider, Hex and Red, Green, Blue fields and a live sample chip [M7] (doc), `outlook-web-calendar-custom-color-picker.png` (shot).
- **Measured chip recipe** on that sample chip, base `#0063CC`: bar `#0063CC` 5 px wide, background `#C2DAF3` (base mixed with about 76 % white), text `#003772` (base scaled to about 56 %, the same ratio as Fluent `shade30`), height 24 px (sampled). Outlook's light background is therefore a little lighter than Fluent `tint40`.
- Burgundy, orange and cyan exist only as Fluent *global* ramps; Fluent lists them under `unusedSharedColorNames`, so there is no `--colorPalette…` alias token for them and cowlook needs its own token table [F1] (src).
- Graph's `calendarColor` enum has only `auto, lightBlue, lightGreen, lightOrange, lightGray, lightYellow, lightTeal, lightPink, lightBrown, lightRed, maxColor`; the real colour is in `hexColor`, documented as "Read-only" [G1] (doc).

**Category colours.** Graph and Office.js name 25 presets: Red, Orange, Brown, Yellow, Green, Teal, Olive, Blue, Purple, Cranberry, Steel, DarkSteel, Gray, DarkGray, Black, DarkRed, DarkOrange, DarkBrown, DarkYellow, DarkGreen, DarkTeal, DarkOlive, DarkBlue, DarkPurple, DarkCranberry (`preset0` to `preset24`), plus None; "the actual color is dependent on the Outlook client" [G3][O1] (doc). Microsoft publishes no hex values. Four cards sampled from `new-outlook-calendar-assign-category.png` again sit on Fluent ramps: bar `#669225` (lime shade10), `#7B0451` (plum primary), `#06BAC5` (lightTeal primary), `#EBA506` (marigold primary), with backgrounds close to the respective `tint40` (sampled). A third-party table for the classic desktop client exists [X1]. New Outlook applies categories to IMAP accounts too (2025-08) and has a "None" colour (2025-03) [L1] (rel). The support article still says "The IMAP email account type does not support categories" [M19], so for IMAP they are a client-side construct.

### 2.7 Reminders, My Day, search

**Reminders window** ([M16] doc; `set-reminders-in-outlook-screenshot-eight.png` shot). Title "Reminders". One row per due item: type icon (event, online meeting, task), title, start time, location, relative time on the right ("1 min ago", "6 days"), a snooze button with the menu **5 minutes, 10 minutes, 15 minutes, 30 minutes, 1 hour, 2 hours**, a dismiss button; online meetings can be joined from the row. Footer: settings gear and **Dismiss all**.

Settings under General > Notifications > Calendar (`new-outlook-calendarnotifications.png`, shot): on or off; notification style **Reminder** ("Reminders pop-up at the center of your screen and will only disappear once you close them"), **Desktop** or **None**; "Automatically dismiss reminders for past events"; "Play sound"; custom sounds since 2025-07 [L1]. Limitation worth copying into cowlook's documentation: "Notifications only appear when Outlook for the web is open in your browser" [M16].

**My Day pane** ([M24] doc; `new-outlook-my-day-calendar-tab.png`, `my-day-to-do-calendar-switch-view.png` shot). Opened from the header from any module. Tabs Calendar and To Do; month title with a drop-down; mini-month; a "…" menu with "Switch views" (Agenda, Day) and "Calendars" (a colour circle per calendar); selecting an event shows details with Back and "View full event in new window"; "New event"; one-click join for online meetings.

**Search** ([M30] doc; [L1] 2026-12-17 rel). The header search box searches "all calendars you've currently selected"; filters adjust time range and calendars; results are a list, a click opens the item in a reading pane. Fields searched: Subject, Location, Body, Attachments, Organizer, Attendees. Results show the location on its own line and a summary with highlighted terms.

### 2.8 Settings

| Page | Setting | Evidence | cowlook tier |
|---|---|---|---|
| Calendar > View | Show the first day of the week as | [M6][M7] | must |
| | Show work week as (days) | [M6] | must |
| | Working hours (legacy: one start and end time) | [M6][M37] | must |
| | Show week numbers; start the first week of the year on the first day, the first four-day week or the first full week | [M6][M9] | should |
| | Time zones: "Display my calendar in time zone", Label, "When I travel across time zones, ask me if I want to update my time zone", Add time zone | [M8] | must (primary), should (additional) |
| | Date format, time format | [M7] | must |
| | Time scale (now on the ribbon; legacy "Show hours in" 15 or 30 minutes) | [M2][M6] | must |
| Calendar > Work hours and location | Hours and place per weekday (work accounts) | [M37] | later (hours per day), omit (location) |
| Calendar > Events and invitations | Default reminder; shorten events; add online meeting to all meetings; delete updated invitations and responses; delete forward notifications; delete invitation after responding; decline when busy; show declined events | [M6][M16][M18][M22][L1] | must (reminder), should (shorten, declined), later (rest) |
| Calendar > Weather | Show, scale, up to five locations | [M6] | omit |
| Calendar > Events from email | Add detected events automatically | [M6] | omit |
| Calendar > Shared calendars | Share a calendar (view when busy, titles and locations, all details, edit, delegate); publish as HTML or ICS link | [M6][M31] | later |
| General > Notifications | Calendar reminders: style, auto-dismiss, sound | [M16] | must |
| General > Appearance | Theme, dark mode | [M7][M35] | must |
| Accounts > Categories | Create, rename, recolour, delete, favourite | [M19] | should |

### 2.9 Dark mode, responsive layout, accessibility, printing

**Dark mode.** Microsoft documents only the switch (Settings > General > Appearance) and the reading-pane "turn on the lights" button [M35] (doc); nothing calendar-specific. The role-to-token assignment below is a (design) proposal; the values are Fluent's alias tokens [F1] (src):

| Role | Light | Dark | Fluent token |
|---|---|---|---|
| Surface, working hours | `#ffffff` | `#292929` | colorNeutralBackground1 |
| Non-working hours | `#fafafa` | `#1f1f1f` | colorNeutralBackground2 |
| Hour line | `#e0e0e0` | `#525252` | colorNeutralStroke2 |
| Sub-slot line | `#f0f0f0` | `#3d3d3d` | colorNeutralStroke3 |
| Primary text, secondary text | `#242424`, `#616161` | `#ffffff`, `#adadad` | colorNeutralForeground1, 3 |
| Event background, text, bar | tint40, shade30, primary | shade30, tint40, tint30 | colorPalette…Background2, Foreground2, BorderActive |

The light value `#fafafa` equals the sampled non-working shade, which supports the mapping. Patterns (hatching for tentative, dashes) must be drawn with the bar colour of the active theme.

**Responsive.** Outlook mobile offers "Agenda, Day, 3-Day, or Month view"; "To see the 7-Day view option, turn your device to landscape mode" [M36] (doc). The web app has no documented phone layout. Proposal (design): 1024 px and wider = full layout; 640 to 1023 px = left pane becomes an overlay drawer, Week falls back to three days; below 640 px = Agenda by default, Day, 3-Day and a compact Month, a floating New event button, long-press to create or move.

**Accessibility expectations.**
- Outlook's model: region cycling; "press the Tab key or Shift+Tab to browse the events for the time period displayed. As you move, you'll hear the 'Event title' followed by the hours, date, event location, and organizer"; Enter opens; on load the screen reader announces the current date, the number of events and the number of selected calendars [A2][A3][A4] (doc).
- WCAG 2.2 AA items that shape the design: SC 2.5.7 "All functionality that uses a dragging movement for operation can be achieved by a single pointer without dragging" [W1]; SC 2.5.8 targets "at least 24 by 24 CSS pixels" [W2]; colour must not be the only carrier of show-as or calendar identity, hence patterns, icons and text in the accessible name.
- Consequences (design): every event is focusable and announces title, time range, calendar name, show-as, recurrence and response state; a keyboard slot-selection mode following the classic Outlook keys; "Move" and "Change duration" commands in the context menu that open a small time dialog; month and mini-month as ARIA grids; a polite live region for navigation; support for `prefers-reduced-motion` and `forced-colors`.

**Printing** [M32] (doc). Home > Print opens a preview dialog: "under Calendar, select the calendar you want to print", "Under View, select the calendar layout you want, such as Work week or Month", "Select a time range and whether you want a mini-month or a detailed agenda. (Each selection you make is immediately reflected in the preview image.)", then the system print dialog or PDF.

### 2.10 Feasibility per back end and v1 tier

Legend: **Y** native; **P** partial or server-dependent; **L** needs a cowlook-side store or computation; **N** not available; **C** purely client-side, independent of the back end. "CalDAV" means a generic RFC 4791 / RFC 6638 server; SOGo specifics are named. Graph statements come from [G1] to [G11]; rows marked ° are from memory of the API or the standards and should be confirmed by topics 08 and 09. Tiers: must, should, later, omit.

| # | Capability | CalDAV | Graph | Tier | Note |
|---|---|---|---|---|---|
| 1 | Day, Work week, Week, Month | C | C | must | Range query with expanded occurrences on the unified API |
| 2 | Multi-day view (2 to 7 days) | C | C | should | |
| 3 | Time scale | C | C | must (60, 30, 15), should (10, 6, 5) | |
| 4 | Today, previous, next, range title with picker | C | C | must | |
| 5 | Mini-month with range highlight | C | C | must | Week numbers: should |
| 6 | Working-hours shading | L | Y (`workingHours` [G6]) | must | RFC 7953 availability [RFC7953] exists on paper; treat as local setting |
| 7 | Additional time-zone gutters | C | C | should | |
| 8 | Now indicator | C | C | must | |
| 9 | Overlay of many calendars and accounts | C | C | must | |
| 10 | Split view | C | C | should | |
| 11 | Filter menu | C | C | should | Needs show-as, category, recurrence, privacy fields in the DTO |
| 12 | Saved views | L | L | later | |
| 13 | Calendar list, groups per account, show and hide | Y | Y | must | Visibility and order are cowlook state (L) |
| 14 | Calendar colour | P (DAV colour property; SOGo exposes one as `#RRGGBBAA` through `davCalendarColor`, `SOGoAppointmentFolder.m:2080-2112`, presumably Apple's `calendar-color`°) | P (`color` enum writable, `hexColor` read-only) | must | Store per user in cowlook, write through where possible |
| 15 | Create, rename, delete calendar | P (MKCALENDAR, PROPPATCH, DELETE)° | Y° | should | |
| 16 | Subscribe to an ICS URL | L (server-side fetcher, own account type) | L° | should | Read-only; refresh interval configurable |
| 17 | Import an .ics file | Y (one PUT per event)° | Y° | should | |
| 18 | Holiday calendars | L (curated ICS feeds) | L | later | |
| 19 | Birthday calendar | L (derived from CardDAV `BDAY`) | Y° | later | |
| 20 | Sharing, permissions, publishing | P (WebDAV ACL, server-specific)° | Y° | later | |
| 21 | Read-only calendars | Y (`current-user-privilege-set`)° | Y (`canEdit`) | must | |
| 22 | Default calendar for new events | L | Y (`isDefaultCalendar`) | must | One cross-account default plus "last used" |
| 23 | Show as busy or free | Y (`TRANSP`) | Y | must | |
| 24 | Show as tentative, out of office, working elsewhere | P (non-standard `X-MICROSOFT-CDO-BUSYSTATUS`°; SOGo knows only opaque or transparent) | Y | should | Display when present; offer editing only where the calendar supports it |
| 25 | Private | Y (`CLASS`) | Y (`sensitivity`) | must | |
| 26 | Recurrence, exceptions | Y (`RRULE`, `EXDATE`, `RECURRENCE-ID`) | Y | must | |
| 27 | Categories with colours | P (`CATEGORIES` carries names; colours L; RFC 7986 `COLOR` takes a CSS3 colour *name* [RFC7986]) | Y (master categories) | should | |
| 28 | Join link for online meetings | P (RFC 7986 `CONFERENCE` [RFC7986], `URL`, link detection in the body) | Y (`onlineMeeting`) | should | Creating Teams meetings: omit in v1 |
| 29 | Cancelled, declined, draft states | Y (`STATUS`, `PARTSTAT`); draft L | Y (`isCancelled`, `responseStatus`, `isDraft`) | must (cancelled), should (declined), later (draft) | |
| 30 | Attachments | P (`ATTACH`)° | Y° | should (show, download), later (add) | |
| 31 | Inline create, move, resize | Y (PUT with `If-Match`) | Y (PATCH) | must | Optimistic UI, roll back on conflict |
| 32 | Copy by Ctrl+drag, cut, copy, paste, duplicate | Y | Y | should | |
| 33 | Move between calendars of one account | P° | P° | later | Across accounts: copy then delete, later |
| 34 | Peek card, context menus | C | C | must | |
| 35 | Keyboard model and non-drag alternatives | C | C | must | WCAG 2.5.7 |
| 36 | Form: title, time, all day, location, body | Y | Y | must | HTML body on CalDAV via `X-ALT-DESC`°; plain text is the safe baseline |
| 37 | Time zone per event | Y (`TZID`) | Y (Windows zone names) | must | Normalise to IANA on the server |
| 38 | Recurrence editor, six patterns, three range types | Y (RRULE is a superset) | Y | must | Unsupported RRULE parts: show read-only, preserve on save |
| 39 | Edit scope: this event, whole series | Y | Y | must | |
| 40 | Edit scope: this and all following | L (split the series)° | L (split the series)° | should | |
| 41 | Attendees, required and optional, suggestions | Y (`ATTENDEE`, `ROLE`) | Y | must | Suggestions from contacts and recent recipients |
| 42 | Send invitations, updates, cancellations with a message | P (server-side scheduling, RFC 6638 [RFC6638]; SOGo advertises `calendar-schedule` and `calendar-auto-schedule`, `SOGoObject.m:1239-1248`; otherwise cowlook-sent iMIP mail) | Y (`cancel` with comment [G9]) | must | Decide per server who sends the mail, to avoid duplicates |
| 43 | Response options | P (`RSVP` parameter; the rest has no standard)° | Y | should (request responses), later (rest) | |
| 44 | Reminder per event | Y (`VALARM`) | Y (one reminder: `isReminderOn`, `reminderMinutesBeforeStart`) | must | |
| 45 | Reminder window with snooze and dismiss | L (SOGo keeps snooze in `c_nextalarm`; optional write-back per RFC 9074 `ACKNOWLEDGED` and snooze alarms [RFC9074]) | Y (`reminderView`, snooze, dismiss [G10][G11]) | must | Server-side reminder feed plus push to open clients |
| 46 | Notifications while the app is closed | L (Web Push) | L | later | |
| 47 | Accept, tentative, decline with message, from calendar and from mail | P (iTIP `REPLY` by mail or server-side scheduling) | Y [G8] | must | Mail side: parse the `text/calendar` part |
| 48 | Propose new time | L (iTIP `COUNTER` [RFC5546]; SOGo dispatches only REQUEST, REPLY, CANCEL) | Y (`proposedNewTime` [G8]) | later | Outlook itself excludes IMAP accounts [M14] |
| 49 | Forward meeting, Follow, in-person RSVP | N or L | P | omit (Follow, in-person), later (forward) | |
| 50 | Scheduling assistant grid | P (free-busy request to the scheduling outbox [RFC6638]; same-server users only) | Y (`getSchedule` [G7]) | should | External attendees show "no information" |
| 51 | Suggested times | L (computed from free/busy) | Y° | later | |
| 52 | Rooms, work location, Places | N | Y° | omit | |
| 53 | My Day agenda in Mail | C | C | must (agenda), should (day view) | To Do tab depends on task scope |
| 54 | Calendar search | L (index over the server cache) | Y° | should | |
| 55 | Print | C | C | should | |
| 56 | Weather, charms, Copilot, Bookings, scheduling poll, meeting templates | N | P | omit | |

### 2.11 Engineering notes for a custom Blazor WebAssembly scheduler

**Component decomposition** (design).

| Layer | Parts |
|---|---|
| Pure libraries, no UI, unit-testable | `Layout` (time-grid packing, all-day and month lanes, overflow), `GridTime` (wall-clock mapping, DST, snapping, week numbers), `RecurrenceText` (localised summary sentences), colour ramp generator |
| State | `CalendarViewState` (range, view, day count, time scale, display zones, visible calendars, split flag); `EventWindowCache` keyed by calendar and date window with stale-while-revalidate; reminder queue |
| Shell | `CalendarModule`, `CalendarCommandBar`, `CalendarLeftPane` (`MiniMonth`, `CalendarList`, `AddCalendarDialog`), `MyDayPane` |
| Surfaces | `TimeGridView` (`TimeGutter` per zone, `DayHeaderRow`, `AllDayLane`, scroll body with one `DayColumn` per day, `NowIndicator`), `MonthView` (`MonthWeekRow`, `DayOverflowPopover`), `AgendaView`, `SplitView` (N time grids sharing gutter and scroll) |
| Overlays | `EventPeek`, `InlineEventEditor`, `SeriesScopeDialog`, `SendUpdateDialog`, `CancelDialog`, `ReminderWindow` |
| Form | `EventForm` with `AttendeePicker`, `DateTimeRangePicker`, `TimeZonePicker`, `RecurrenceEditor`, `ReminderPicker`, `ShowAsPicker`, `CategoryPicker`, `SchedulingAssistant`, side day strip |
| JS modules | `timegrid-gestures.js`, `month-gestures.js`, `autoscroll.js`; no build step is required because no Node.js is present |

`FluentCalendar` can back the mini-month (`SelectMode`, `SelectedDates`, `SelectDatesHover`, `DaysTemplate` in `fluentui-blazor/src/Core/Components/DateTime/FluentCalendar.razor.cs:117-156`, `Culture` in `FluentCalendarBase.cs:45`), but it takes the first day of the week from the culture (`CalendarExtended.cs:187`) and has no week-number column, so either a cloned `CultureInfo` plus a wrapper or a small custom mini-month is needed.

**Overlap layout for one day column.** Reference implementations: FullCalendar (`seg-placement-adapter.ts:51-87` for the minimum-height floor, `:252-360` for positioning, `seg-placement/kernel.ts:257-312` for level construction), react-big-calendar (`src/utils/layout-algorithms/no-overlap.js:15-113`), Radzen (`Rendering/DaySlotEvents.razor:84-106`, one column count per day, hence needlessly narrow cards), Wino-Mail (`TimedCalendarLayout.cs:243-298`, GPL-3.0).

```
input : segments of one day, clipped to [dayStart, dayEnd), as wall-clock minutes
1 visualEnd = max(end, start + minHeightPx / pxPerMinute)       // floor also widens the collision span
2 sort by start asc, visualEnd desc, then calendar order, then id   // deterministic
3 sweep into clusters: a segment joins the open cluster while start < cluster.maxEnd
4 per cluster, greedy columns: first column whose last visualEnd <= start, else a new column
5 n = columns of the cluster; left = col / n
6 width = (first column to the right that holds a collider - col) / n   // expand until the first collider
7 optional cap: more than maxColumns -> fold the tail into one "+k" chip over the hull
output: left, width as fractions; top, height in px
```

Rules to add (design): reserve a right gutter of about 8 px so that an empty strip stays clickable (Radzen reserves 10 %); 1 px gap between cards; mirror in RTL; cap at 6 columns on desktop and 3 on phones. Cost is O(n log n) plus the collider scan, negligible for realistic day sizes.

**All-day lane and month rows.** Lane packing over the visible row: sort by start date ascending and span descending, first-fit lane, a bar keeps its lane on every day it covers, clip at row boundaries with continuation markers. Timed events of 24 hours or more move to the lane (Wino does the same, `TimedCalendarLayout.cs:112-114`; Outlook (mem)). Visible lanes in Month = cell height divided by the 24 px chip height minus one line for "+N more"; the count per day is the number of hidden items covering that day. The time-grid all-day lane grows to a maximum and then shows its own overflow link.

**Pointer gestures through JS interop.** Microsoft's guidance: "onmousemove and onscroll can fire tens or hundreds of times per second … consider the use of JS interop to register a callback that fires less frequently" and "Avoid excessively fine-grained calls" [B1][B2].
- One delegated `pointerdown` listener per surface; `setPointerCapture`; a 4 px threshold separates click from drag; long-press (about 500 ms) starts a drag on touch.
- Hit test via `data-event-id` and `data-edge` attributes, else empty grid. Time = (y + scrollTop) / pxPerMinute, snapped; day = column rectangle under x.
- During the gesture the module moves a ghost and the selection rectangle with CSS transforms, auto-scrolls near the edges, handles Escape. No .NET call per move.
- On `pointerup` one call: `Commit(kind, eventId, newStart, newEnd, dayIndex, copy)`. .NET applies the change optimistically, calls the API with the ETag or change key and rolls back with a toast on conflict.
- Blazor must not re-render the dragged column mid-gesture: gate `ShouldRender` on a "gesture active" flag.
- Snap (design): the time-scale interval, at most 30 minutes; Alt disables snapping. Outlook's real increment is UNVERIFIED.

**Rendering and virtualisation.**
- No element per slot. Grid lines are a CSS repeating gradient on the column; shading for non-working time is two absolutely positioned blocks per column. At a 5-minute scale Radzen's approach would create 288 × 7 slot elements with handlers; the gradient approach keeps a week under roughly 3,000 DOM nodes at any scale.
- One component per day column that renders its cards inline, keyed by instance id; not one component per card with many parameters ("Avoid thousands of component instances"; a `TableCell` rendered 4,000 times costs "around 15 ms" per parameter [B1]).
- The time grid needs no virtualisation: all 24 hours are laid out, only days in range are rendered. `Virtualize` fits Agenda, search results and long calendar lists; it "measures actual item heights" in .NET 11 but still requires "a single vertical stack" [B3]. Horizontal windowing for Split view with many calendars is a later optimisation.

**Time zones and DST.**
1. Store instants in UTC plus the original zone id; all-day events are dates without a zone and are never shifted.
2. The surface is a wall-clock grid of the primary display zone with 24 rows on every day. On the spring-forward day the skipped hour stays empty and an event across it looks longer than its real duration; on the fall-back day the repeated hour is drawn once and events from both passes overlap. FullCalendar positions the same way, by wall-clock time since the start of the day (`timegrid/components/util.ts:66-89`); an elapsed-time grid with 23 or 25 rows is the alternative and breaks row alignment across the week.
3. Day boundaries are local midnights converted to instants; never add 24 hours.
4. Creating in a skipped local time shifts forward; in an ambiguous time take the earlier offset; say so in the form.
5. A series recurs in the wall-clock time of its own zone; expansion happens on the server with time-zone data; the client receives instances with a stable key (series id plus original start).
6. Secondary gutters label each primary hour line with the other zone's wall time, including 30 and 45 minute offsets.
7. Graph returns Windows zone names (`originalStartTimeZone`, including `tzone://Microsoft/Custom` [G2]); map to IANA on the server.
8. Blazor WebAssembly keeps time-zone data unless `<InvariantTimezone>true</InvariantTimezone>` is set [B4]; that property must stay off, or the server must deliver local wall times and offset transitions with each range response.
9. Week numbers: Outlook's three rules [M6] map to .NET `CalendarWeekRule.FirstDay`, `FirstFourDayWeek`, `FirstFullWeek`.
10. "When I travel across time zones, ask me" [M8]: compare the browser zone with the stored display zone at start-up.

**Performance targets** (design, to be validated by the spike in section 4).

| Scenario | Target |
|---|---|
| Layout of a week with 150 events | under 5 ms |
| First paint of a week from warm cache | under 100 ms after navigation |
| Stress: 1,000 instances in range (Split view, five calendars) | layout under 30 ms, render under 300 ms |
| Month with 500 instances | under 150 ms |
| Drag and resize | 60 frames per second, at most two interop calls per gesture |
| DOM nodes, week view, any time scale | under 3,000 |

**Testing approach.**
- Pure libraries: xUnit with property-based tests (no two cards of one column overlap in time; left + width never exceeds 1; output independent of input order); golden files for layouts.
- Time fixtures: Europe/Berlin and America/New_York transitions, Australia/Lord_Howe (30-minute DST), Asia/Kathmandu (+05:45), Pacific/Apia (skipped day in 2011), all-day events viewed from far zones, a series across both transitions.
- Components: bUnit for markup, ARIA names and keyboard handlers.
- End to end: Playwright for mouse and touch gestures, visual regression in light and dark at each time scale, an axe-core scan, PDF snapshot of the print route, performance marks checked against the table above.
- Protocol: Testcontainers with a CalDAV server for ETag conflicts, scheduling and free/busy; recorded Graph responses for the Graph provider.

## 3. Implications and recommendations for cowlook

**R1. Build the scheduler, do not wrap one.**

| Option | For | Against |
|---|---|---|
| A. Custom Blazor components plus small JS gesture modules | Full control of Outlook fidelity, dark mode, accessibility, time-zone rules; no Node.js needed | Largest effort; needs the spike below |
| B. Wrap FullCalendar (MIT) through interop | Fast first result, mature gestures | The open repository has only daygrid, timegrid, list and multimonth views (`packages/preact/src/`), so Split view per calendar needs the separate premium product (from memory) or custom code; second state model in JS; Fluent theming and Outlook details still custom |
| C. Radzen or a commercial Blazor scheduler | Least code | Per-slot DOM, HTML5 drag and drop, `DateTime` semantics, look differs |

Recommendation: A. Port the algorithmic ideas from FullCalendar's MIT-licensed kernel; treat Wino-Mail (GPL-3.0) as reading material only.

**R2. Copy the 2026 interaction generation, and keep two things Outlook dropped.** Inline creation (select, type, Enter) is the current behaviour and is fast. Because users complain that it cannot set calendar, privacy or attendees [Q1], let Tab or a "More options" affordance expand the inline editor into a compact quick form (the pre-2025 quick compose). Offer the selected-day agenda pane in Month view as an option; its removal is the most disliked recent change [Q2].

**R3. Own a per-user calendar metadata store on the server.** Colour, order, visibility and group of each calendar, the cross-account default calendar, category list and colours for non-Graph accounts, reminder state per instance, view settings, working hours, time zones. Write through to the back end only where it has a home (DAV `calendar-color`, Graph `color` when the choice maps to its enum, Graph master categories).

**R4. Adopt the Fluent-derived colour system.** Fifteen standard colours plus custom; light and dark values from the table in 2.6; custom colours via the same ratios (`color-mix()` in CSS). Keep hatching and dashes theme-aware. Use Fluent System Icons instead of copying Outlook artwork.

**R5. Put capability flags on every calendar in the unified API.** `canEdit`, `supportsShowAsExtended`, `supportsCategories`, `supportsScheduling`, `supportsFreeBusy`, `supportsAttachments`, `supportsProposeNewTime`. The UI hides or disables per calendar instead of per account type.

**R6. Expand recurrences and deliver reminders on the server.** The client asks for a date window and gets instances; a reminder feed (next due items) is pushed to open clients. This keeps iCalendar parsing and time-zone rule evaluation out of the WebAssembly download.

**R7. Design for keyboard and touch from the start.** The slot-selection keyboard mode and the "Move" and "Change duration" commands are also the phone interaction and the WCAG 2.5.7 answer; adding them later means rewriting the gesture layer.

**R8. Pin the reference.** Outlook ships calendar changes almost weekly [L1]. Freeze "Outlook on the web as of 2026-12" as the target and record deliberate deviations (R2, omitted features) in the design system documentation.

**Challenge to the working interpretation.** "One or many calendars from the connected mail servers" presumes that a mail server implies a calendar server. Plain IMAP accounts have none; the configuration file needs an optional CalDAV (and CardDAV) endpoint per server, and in mailcow that endpoint is SOGo today. If SOGo is removed, the calendar module has no back end unless a DAV server remains or cowlook stores calendars itself. This decision gates most "P" and "L" cells in 2.10.

## 4. Risks, unknowns, and what needs an empirical spike

| Item | Why it matters | Proposed spike or mitigation |
|---|---|---|
| No live inspection of outlook.com in this phase | Hour heights per time scale, fonts, paddings, peek layout, month chip content, the Repeat dialog, snap increments, initial scroll, out-of-office and working-elsewhere patterns, past-day shading are from scaled screenshots or memory | Half-day measurement session on a real account with browser developer tools, light and dark; record tokens and screenshots under `ui-refs/calendar/` |
| Moving target | Support articles already contradict the product (quick compose) | R8 |
| Rendering cost in WebAssembly | Week view with hundreds of cards, drag latency, interpreter versus AOT | Prototype: static week with 1,000 synthetic events, JS gestures, measure against 2.11 |
| Gesture and render races | Blazor replacing DOM under an active drag | Covered by the prototype; "gesture active" render gate |
| DST and all-day semantics across providers | Off-by-one-day and off-by-one-hour bugs are the classic calendar defects | Fixture suite from 2.11 before any UI work |
| CalDAV heterogeneity | Scheduling, free/busy, colour property and attachments differ per server; SOGo lacks counter proposals and extended show-as | Capability probing per calendar (R5); integration tests against the chosen server |
| Duplicate invitation mails | Both the DAV server and cowlook may send iMIP | Per-server switch "server sends scheduling mail"; test with SOGo |
| Reminders with the tab closed | Outlook on the web has the same limit [M16] | Accept for v1; Web Push later |
| Look-and-feel replication | Trade dress and branding questions when copying a commercial product closely | Product-owner decision (section 5); own icons, names and colours where they are not Fluent |
| Accessibility of a custom grid | Screen-reader verbosity, focus order across 2D surfaces | Early test with NVDA and Narrator on the prototype |
| Licence hygiene | Wino-Mail is GPL-3.0 | No code reuse; FullCalendar, react-big-calendar, tui.calendar, Radzen are MIT |

## 5. Open questions for the product owner

1. **Fidelity target:** pixel-close to today's outlook.com, or "recognisably Outlook, built from Fluent 2", with deliberate improvements such as the quick form and the month agenda pane (R2)?
2. **Meetings in v1:** must users of mailcow accounts send invitations and answer them (accept, tentative, decline) in v1? Is "propose new time" required at all outside Microsoft accounts?
3. **Calendar back end in the baseline:** after SOGo's UI is replaced, must existing calendars stay reachable for phones and desktop clients over CalDAV, and which component serves them?
4. **Tasks:** SOGo has task lists and Outlook's My Day has a To Do tab. Are tasks in scope, and if so in which release?
5. **Phone layout:** is a phone-optimised calendar (agenda first) part of v1 or is tablet and desktop enough?
6. **Sharing among users:** are shared calendars, delegation and published links needed in v1, or is "show the calendars the server already exposes to me" sufficient?
7. **Reminders outside the open tab:** acceptable to match Outlook on the web (open tab only), or is push notification a requirement?
8. **Omissions:** confirm that weather, charms, work location, rooms, Copilot, Bookings and Teams meeting creation are out of scope.

## 6. Source index

All web sources were accessed on 2026-12-26. Text extracts of every page are cached under `/home/vscode/cowlook/tmp/ui-calendar/txt/` for cross-verification.

**Microsoft Support** (prefix `https://support.microsoft.com/en-us/outlook/`)

| Key | Path |
|---|---|
| M1 | `calendar/change-how-you-view-your-outlook-calendar` |
| M2 | `calendar/change-the-calendar-time-scale-in-outlook` |
| M3 | `calendar/view-multiple-calendars-at-the-same-time-in-outlook` |
| M4 | `working-with-multiple-calendars-in-outlook-on-the-web` |
| M5 | `working-with-multiple-calendars-in-outlook-com` |
| M6 | `calendar-settings-in-outlook-on-the-web` |
| M7 | `personalize-your-calendar-experience` |
| M8 | `getstarted/manage-time-zone-settings-in-outlook` |
| M9 | `calendar/turn-on-or-off-week-numbers-in-month-view-and-the-date-navigator-for-outlook` |
| M10 | `calendar/schedule-a-meeting-or-event-in-outlook` |
| M11 | `create-modify-or-delete-a-meeting-request-or-appointment-in-outlook-on-the-web` |
| M12 | `create-modify-or-delete-a-meeting-request-or-appointment-in-outlook-com` |
| M13 | `calendar/change-an-appointment-meeting-or-event-in-outlook` |
| M14 | `calendar/propose-a-new-meeting-time-in-outlook` |
| M15 | `calendar/forward-a-meeting-in-outlook` |
| M16 | `calendar/add-or-delete-notifications-or-reminders-in-outlook` |
| M17 | `calendar/make-an-appointment-or-meeting-private` |
| M18 | `calendar/show-a-declined-meeting-on-my-calendar-in-outlook` |
| M19 | `calendar/assign-a-color-category-to-a-calendar-event-in-outlook` |
| M20 | `calendar/add-your-out-of-office-event-to-the-outlook-calendar-of-others` |
| M21 | `calendar/save-a-meeting-invite-as-a-draft-in-outlook` |
| M22 | `calendar/end-meetings-early-or-start-late` |
| M23 | `calendar/schedule-in-person-events-in-outlook` |
| M24 | `calendar/use-my-day-with-to-do-in-outlook` |
| M25 | `add-a-calendar-in-outlook-com-or-outlook-on-the-web` |
| M26 | `import-or-subscribe-to-a-calendar-in-outlook-com-or-outlook-on-the-web` |
| M27 | `calendar/add-holidays-to-your-calendar-in-outlook` |
| M28 | `calendar/add-a-birthday-calendar-and-reminder-in-outlook` |
| M29 | `using-the-scheduling-assistant-in-outlook-on-the-web` |
| M30 | `search-your-calendar-in-outlook-com` |
| M31 | `share-your-calendar-in-outlook-on-the-web` |
| M32 | `getstarted/print-messages-calendars-or-other-outlook-items` |
| M33 | `rsvp-instantly-in-outlook-on-the-web` |
| M34 | `calendar-in-outlook-web-app` (legacy Outlook Web App) |
| M35 | `dark-mode-in-outlook-com-and-outlook-on-the-web` |
| M36 | `outlook-for-ios-and-android-quick-start` |
| M37 | `notifications-and-settings/set-your-work-hours-and-location-in-outlook` |
| M38 | `calendar/create-additional-calendars`, `calendar/delete-a-calendar-in-outlook` |
| M39 | `calendar/follow-a-meeting-in-outlook` |

**Microsoft accessibility articles** (prefix `https://support.microsoft.com/en-us/accessibility/outlook/`): A1 `keyboard-shortcuts-for-outlook`; A2 `use-a-screen-reader-to-explore-and-navigate-outlook-calendar`; A3 `use-a-screen-reader-to-schedule-appointments-or-meetings-in-outlook`; A4 `basic-tasks-using-a-screen-reader-with-the-calendar-in-outlook`; A5 `use-a-screen-reader-to-read-and-reply-to-a-meeting-request-in-outlook`.

**Microsoft Learn** (prefix `https://learn.microsoft.com/en-us/`)

| Key | Path |
|---|---|
| L1 | `officeupdates/release-notes-outlook-new` |
| L2 | `officeupdates/release-notes-outlook-new-targeted` |
| G1, G2, G3 | `graph/api/resources/calendar`, `…/event`, `…/outlookcategory` (v1.0) |
| G4, G5, G6 | `graph/api/resources/recurrencepattern`, `…/recurrencerange`, `…/workinghours` |
| G7, G8, G9 | `graph/api/calendar-getschedule`, `graph/api/event-tentativelyaccept`, `graph/api/event-cancel` |
| G10, G11 | `graph/api/user-reminderview`, `graph/api/event-snoozereminder` |
| O1 | `javascript/api/outlook/office.mailboxenums.categorycolor` |
| B1, B2 | `aspnet/core/blazor/performance/rendering`, `…/performance/javascript-interoperability` (view aspnetcore-11.0) |
| B3, B4 | `aspnet/core/blazor/components/virtualization`, `aspnet/core/blazor/globalization-localization` (view aspnetcore-11.0) |
| Q1 | `answers/questions/5753634/outlook-calendar-click-and-drag-to-create-a-new-ev` (community) |
| Q2 | `answers/questions/5622153/how-to-add-back-the-daily-task-list-side-view-pane` (community) |
| Q3 | `answers/questions/5987319/how-can-i-view-all-the-entries-in-the-day-in-the-m` (community) |

**Other web sources**

| Key | Source |
|---|---|
| T1 | `https://techcommunity.microsoft.com/blog/microsoftteamsblog/the-new-calendar-in-microsoft-teams-now-generally-available/4373598` |
| F1 | `https://raw.githubusercontent.com/microsoft/fluentui/master/packages/tokens/src/` files `global/colors.ts`, `alias/lightColorPalette.ts`, `alias/darkColorPalette.ts`, `alias/lightColor.ts`, `alias/darkColor.ts`, `sharedColorNames.ts` (copies in `/home/vscode/cowlook/tmp/ui-calendar/fluent-tokens/`) |
| W1, W2 | `https://www.w3.org/WAI/WCAG22/Understanding/dragging-movements.html`, `…/target-size-minimum.html` |
| RFC7986, RFC9074, RFC5546, RFC6638, RFC7953 | `https://www.rfc-editor.org/rfc/rfc<number>.txt`: RFC 7986 (COLOR, CONFERENCE), RFC 9074 (alarm acknowledgement and snooze), RFC 5546 (iTIP, COUNTER), RFC 6638 (CalDAV scheduling), RFC 7953 (availability); copies in `/home/vscode/cowlook/tmp/ui-calendar/rfc/` |
| X1 | `https://www.slipstick.com/outlook/outlook-categories-and-color-categories/` (third party, classic desktop category colours) |

**Official screenshots** stored in `/home/vscode/cowlook/research/ui-refs/calendar/` (33 files, each downloaded from `https://support.microsoft.com/en-us/outlook/media/<file name>`). Pixel sampling and zoomed crops were produced with the helper scripts in `/home/vscode/cowlook/tmp/ui-calendar/scripts/` (`pngpx.py`, `pngcrop.py`).

**Cloned sources** under `/home/vscode/cowlook/research/`

| Repository @ commit | Files used |
|---|---|
| fullcalendar @ d61a2e1 (MIT, sparse clone) | `packages/preact/src/timegrid/seg-placement-adapter.ts`, `packages/preact/src/timegrid/components/util.ts`, `packages/preact/src/seg-placement/kernel.ts` |
| react-big-calendar @ 183783a (MIT, sparse) | `src/utils/layout-algorithms/no-overlap.js` |
| tui.calendar @ b53e765 (MIT, sparse) | `apps/calendar/src/controller/column.ts` |
| radzen-blazor @ 9ef6aad (MIT, sparse) | `Radzen.Blazor/Rendering/DaySlotEvents.razor`, `WeekView.razor`, `Appointment.razor`, `DropableViewBase.cs` |
| Wino-Mail @ da19d39 (GPL-3.0) | `src/Wino.Mail.WinUI/Controls/Calendar/TimedCalendarLayout.cs` |
| fluentui-blazor @ feb48a6 | `src/Core/Components/DateTime/`, `src/Core/Components/Theme/Styles/StylesVariables.cs` |
| sogo @ 9e2adee | `SOPE/NGCards/iCalEvent.m`, `SoObjects/Appointments/SOGoCalendarComponent.m`, `SoObjects/Appointments/SOGoAppointmentFolder.m`, `SoObjects/SOGo/SOGoObject.m`, `ActiveSync/iCalEvent+ActiveSync.m` |

