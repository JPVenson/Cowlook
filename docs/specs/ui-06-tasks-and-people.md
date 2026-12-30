# UI-06 To-do list and people

> cowlook | specification | 2026-12-28 | status: written from the code (WP-412); for review by the owner

Two modules beside mail and calendar. Neither was part of the first plan: tasks were for later, contacts for SOGo (Q6). They stand on the calendar provider and are described here as they are. What was decided without the owner is in `../plan/08-autonomous-decisions.md`, rows 26 and 27.

Owned elsewhere: endpoints and fields (`../architecture/05-unified-api.md`, 5.14, 5.17 and 5.21), tables (06), how objects are read and written at the server (`../architecture/09-calendar-and-contacts.md`), shell, menus, keys that work everywhere
(`ui-01-design-system.md`), reminders window (`ui-05-calendar.md`, 12), recipient suggestions (`ui-03-compose-and-identities.md`, 6.2). The visual reference is Microsoft To Do and the People page of Outlook on the web as commonly known; neither was captured or measured.

## 1. Requirements covered

| Requirement | Where |
|---|---|
| REQ-UI-01, REQ-UI-05 look and feel, dark mode | 2.1, 3.1; tokens of `ui-01` |
| REQ-IMP-07 contacts | 3 |
| REQ-IMP-08 reminders, also of tasks | 2.5 |
| REQ-IMP-11 parity with SOGo: tasks, address books, lists of addresses | 2, 3 |
| REQ-IMP-15, REQ-IMP-16 keyboard, narrow screens | 2.7, 3.5 |
| REQ-ARCH-03 the client does not know the protocol | a list is a calendar that holds tasks; the client sees flags only |

## 2. To-do list (`/tasks`)

### 2.1 Layout

Three columns: places, tasks, and at the end the details of the open task or the suggestions. Below 1100 px the details lie over the tasks, below 1024 px the places are a drawer, below 768 px one column is shown at a time.
The search field of the shell looks for words in titles and notes of all lists.

### 2.2 Places

| Place | Shows | A task added here gets |
|---|---|---|
| My Day | what was put into it today; it empties itself at midnight, also in a tab that stays open | the mark for today |
| Important | tasks with high importance | high importance |
| Planned | tasks with a due date, under the headings overdue, today, tomorrow, this week and later as long as it is sorted by date | today as due date |
| Assigned to me | tasks somebody else has asked the person to do | nothing can be added here |
| Flagged messages | messages with a flag in all folders but Junk and Trash | see 2.6 |
| Tasks | all lists together | nothing |
| each list | its tasks | the list |

Each place shows the number of its open tasks. A list has a menu: rename, use for new tasks, delete (asks, and takes everything in it), and one of the fifteen colours of `ui-01`, 4.2. A plus creates a list where the server allows it.
On SOGo every calendar takes tasks, so every calendar is a list too.

### 2.3 Tasks

1. **Adding** is one line above the tasks: title, and with it list, due date, reminder and repetition from menus. Enter adds and keeps the focus. A task goes to the open list, in a view to the list for new tasks.
2. **A row** has the circle to tick it off, the title, one line of facts (My Day, list, steps done, due date, repetition, reminder, notes, who assigned it, low importance), a menu and a star for high importance.
3. **Ticked** tasks go under a heading "Completed" that is closed at first. Ticking there opens a task again. A repeating task stays one row: ticking makes the next occurrence appear, and the one that is done is a row of its own.
4. **Deleting** asks first, because there is no undo. A repeating task goes as a whole, also what is done.
5. **Order**: by hand, due date, importance, title or creation, each also reversed but the first. The choice is kept for each place until the tab closes. By hand a task is dragged, moved with Alt+Up and Alt+Down or with the menu; onto a list in the first column it is dragged to move it there.
   Arranging needs all open tasks of the place on the screen, at most 500. It is one request, also the first time, when every task gets a number; it succeeds as a whole or changes nothing.
6. **Many tasks**: 200 rows are read, "Show more" reads the rest.

### 2.4 Details

Title; steps with their own circles; My Day; reminder; due date; repetition; list; importance; notes; who assigned it, when it was created or done; delete. Every change is stored when the field is left.

- **Steps** are kept as the last lines of the notes (`- [ ] title`, `- [x] title`), so every other program shows them.
- **Due date**: today, tomorrow, next week or a day from a calendar. It is a day without a time; a time another program set is shown and kept.
- **Repetition**: daily, on weekdays, weekly, monthly, yearly or the editor of the calendar. The due date moves to the first day of the pattern. Another date or pattern drops what was completed before; the page does not warn about that.
- My Day and the order by hand exist only in cowlook. No calendar server has a place for them.

### 2.5 Reminders

A reminder is later today, tomorrow or next week at 9:00, or a time of one's own. For a single task it is a fixed time, for a repeating one the distance from its due date, so that every occurrence reminds. It appears in the
reminders window of every module; a click opens `tasks?task=<id>`, which shows the list and the details, or says that the task is gone.

### 2.6 Tasks and mail

- **From a message**: the menu of a message makes a task (`ui-02-mail.md`, 9.4). It goes to the list for new tasks, whatever is open.
- **Flagged messages**: the title opens the message in mail, the circle takes the flag off. What was taken off stays in sight under "Done" until the page is left, so that a slip can be taken back. These are messages and no tasks: they have no due date, no steps and no My Day.

### 2.7 Suggestions, keys

"Suggestions" on My Day offers what is overdue, what is due today and what was written down in the last seven days, ten of each at most, each with a button that puts it into My Day.

| Key | Effect |
|---|---|
| `N` | the line for a new task |
| `/` | the search field |
| Up, Down | from row to row; the list is one tab stop |
| Alt+Up, Alt+Down | moves the task |
| Delete | deletes the task |
| Esc | closes the details or the suggestions |

### 2.8 Sharing a list (WP-506)

A list is a calendar, so the rights, the dialog and "Write to them" are those of `ui-05`, 11.8. What is different in this module:

1. **Two ways to the dialog**: "Share…" in the menu of the list, and the button "Share" beside the title of an open list. Below 768 px the button is only an icon.
2. **Two choices** instead of four: "See the tasks" (the choice at the beginning) and "See and change the tasks", which includes ticking off, adding and deleting. When somebody is busy says nothing about a task, and cowlook has no private tasks. What somebody else has set stands there under its own name, and "Each right" shows every single right.
3. **Who can see it** stands below the title of an own list: "Shared with …" with two names and the number of the others, "Everybody at this mail server can see this list." or "Only you can see this list." It follows the dialog when that is closed. If the server does not answer, nothing stands there.
   mailcow gives everybody the right to read every new calendar, and so every new list. The line is there because nobody would notice otherwise; the entry "Everybody else" of the dialog changes it.
   "At this mail server" was tried with two people of one domain. The configuration of mailcow calls its domains isolated, so people of another domain are probably left out; that was not tried (unverified), and the text rather says too much than too little.
4. **A list of a colleague** says from whom it is, and "you can only read it" if so. Then there is no line for new tasks, and nothing can be ticked off.
5. **What others change** arrives with the next comparison, at most a minute later while the page is open. New rights arrive in the same way.
6. **Elsewhere**: a calendar server that lets nobody share leaves "Share… (this calendar server cannot)" in the menu, greyed out. There is no button and no line then.

## 3. People (`/people`)

### 3.1 Layout and address books

Address books, list and card side by side; below 1024 px the books are a drawer, below 768 px one column at a time. "All people" shows every book. A plus creates a book. The menu of a book renames, shares (3.6) and deletes it; deleting asks first and says how many people are in it. **"Use for new contacts"** makes it the place for contacts that are made in "All people" or from a message; the choice is kept in cowlook. The book that has it cannot be deleted until another one gets it. If it disappears at the server, the first book of the mailbox takes over. The own book has no "Delete", and the directory has no menu.
The directory of the organisation is an address book that can only be read.

### 3.2 List

Sorted by family name. A jump list at the edge has every initial that occurs. Search looks for all words in names, addresses, numbers, organisation, notes and postal addresses, without regard to case and accents. The list is virtual, because a directory can have thousands
of people.

### 3.3 Card

Name, position, addresses, numbers, postal addresses, websites, birthday, organisation, notes, and for a distribution list its members. An address opens a new message, a number the telephone of the device, a website a new tab. "Write" writes to the preferred address, for a list to all members.
Edit and delete are missing for people who cannot be changed.

**Favourites.** "Add to favourites" on the card gives somebody a star, also in a book that can only be read. A favourite is an address with a name (`mail.folders.people`, 50 at most), so it is the same person in every book, and nobody else sees it. "Favourites" below "All people" lists the contacts with these addresses. Above the mail folders each favourite is an entry that shows everything the person has sent; its menu writes to them, moves the entry and takes the star away.

**Duplicates.** The arrow beside "New contact" has "Find duplicates". It compares everybody in the books that can be changed and shows groups who have an address or the whole name (at least two words) in common, 100 at most. Whoever is somebody else is unticked, or the whole group is "Not the same", which is not remembered. "Merge" keeps the first one, which has the most in it, adds addresses, numbers, postal addresses, websites and notes the others have, fills in name, organisation, position, birthday and picture where they are missing, and then deletes the others. Nicknames, categories and fields cowlook does not know are not taken over from them. A distribution list that named one of them names somebody with the same address of the same book afterwards; if there is nobody, it gets a new contact.

**Pictures.** Whoever has a picture in an address book is shown with it wherever their address appears: in the message list, above a message, on the card of a person and among the suggestions. Everybody else has initials.

### 3.4 Form

Name with further parts on demand; any number of e-mail addresses and numbers with kind and use; postal addresses; websites; birthday with or without the year; organisation, department, position; notes; for a new person the address book.

1. At least a name, a company or an address is needed.
2. The display name is made from the name and follows it, unless somebody has typed one.
3. Parts the form does not show, such as a post box or a label of another program, are sent back as they came.
4. A picture can be chosen, replaced and removed. The browser cuts a square out of it, a little above the middle where the face of a portrait is, and makes it 256 points wide, so that no phone has to carry megabytes. Nothing of the original file is stored, neither its name nor where it was taken. A picture can also be dropped on the form.
5. A website is typed with or without `https://`. Only `http` and `https` are taken; what another program has stored, such as an `ftp` address, stays as it came and is a link only if it is a web page.
6. Leaving the page with changes asks first, also when the tab is closed.

**A distribution list** is made with the arrow beside "New contact" and has a form of its own: a name, the members and notes. The field for the members is the one of a message, with its suggestions; another list adds everybody in it. Whoever is not in the address book of the list yet is added to it as a contact, because SOGo drops members without one, and a list on another server names nobody else either. Deleting a list leaves its people alone.

**Another address book.** "Move to" on the card offers the other address books somebody can write to, with the address of the mailbox behind those of added ones. The card goes on showing the contact. A distribution list has no such button.

### 3.5 Keys

`N` new person, `/` search, Delete, Esc back to the list.

### 3.6 Sharing an address book (WP-506)

It needs a server with the requests of SOGo (09, 5.7). Elsewhere these commands are missing.

**Sharing one's own.** "Share…" in the menu of a book opens `BookShareDialog`. It works like the ones of folders (`ui-02`, 7.8) and calendars (`ui-05`, 11.8): changes are made at once, "Write to them" prepares a message with a link.

| Choice | See | Change, add, delete |
|---|---|---|
| Nothing | no | no |
| See everybody in it (the choice at the beginning) | yes | no |
| See and change everything | yes | yes |

"Each right" has a check box for each of the four. **Everybody else** is always in the list and has nothing until the owner chooses.

**Adding one of a colleague.** The plus is a menu here: "New address book" and "Address book of a colleague". The link in the message (`/people?share=<address>`) opens the second with the address filled in. A shared book stands in the list with the address of its owner, its people are found in "All people" and suggested in a message like one's own.

**Files.** "Save as a file" in the menu of a book gives a `.vcf` file with everybody in it, "Import contacts" in the plus menu takes one. Phones and mail programs write it in the versions 2.1, 3.0 and 4.0, and all three are read. The dialog says how many were added, were there already, or could not be stored. Whoever has the same UID in that book stays as they are, so the same file can be sent once more after an interruption. Several files can be chosen at once, and files can be dropped anywhere on the page or on an address book, as in the calendar (`ui-05`, 3.6). A file may have 10 MB and 10,000 contacts. **CSV** files are read as Outlook, Outlook.com, Gmail and Thunderbird write them, with German or English headings, commas, semicolons or tabs. What a column means is known by its heading; nicknames, labels, pictures and columns nobody knows are left out. A date such as 4/5/1980 is read the American way unless another one in the file can only be the other way round. The UID is made from the row, so the same file brings nobody twice, but somebody whose row has changed comes as somebody new; **Find duplicates** helps then.

**Leaving.** "Remove from my list" takes it away after a question. Nothing in it changes. Whoever loses access gets a message from SOGo, as with a calendar.

## 4. Writes, failures and conflicts

1. Every change shows at once and is taken back if it fails. A message at the top says why.
2. What somebody types is stored against the version they saw. If something else of the same task or person was changed meanwhile, both stay. Only if it was the same field, cowlook asks: keep mine, or take the other.
3. Changes to one task are sent one after the other. If the server says that it was too much at once, the client waits and goes on.
4. While a list is read from the calendar server for the first time the page says so.

## 5. What is missing or known to be weak

| Subject | State |
|---|---|
| Ticking a task off in a list of 200 | takes about half a second; the cause is not known |
| Dragging by touch | does not work; the menu has "Move up" and "Move down" |
| Sharing a list | built, 2.8. A list is a calendar, so its events are shared as well |
| Assigning a task, files at a task | not built. Q6 asked for none of them |
| Lists of Microsoft To Do | built for added mailboxes of Outlook.com, without "My Day" of Microsoft (`../architecture/13-microsoft-graph-provider.md`, 0) |
| Tried with | Radicale in three browsers, light and dark, English and German; the rules of WCAG 2.2 AA a program can check are met. Lists and sharing also with SOGo and two people, in Chromium only. Not with a screen reader, real phones, or data of real people |

## 6. Acceptance criteria

1. A task made on a phone appears within two minutes, and one made here appears there with its steps in the notes.
2. Ticking a repeating task shows the next occurrence; ticking the same one twice changes nothing.
3. A task added in a view stays visible in this view.
4. Two browsers that change different fields of a task both keep their change; for the same field the second one is asked.
5. My Day is empty after midnight without a reload.
6. Everything that can be dragged can also be done with the keyboard and with single clicks.
7. A person changed here keeps every property cowlook does not know.
8. No name, address or note of somebody else is ever shown (`../architecture/06-data-model-and-storage.md`, 10).
