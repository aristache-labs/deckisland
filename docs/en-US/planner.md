# Events and to-dos

The Events and to-dos page keeps your own events, to-dos and one note a day, on this PC. It reminds you of events on the island, can show the next event, the open to-dos or today's note when the island is collapsed, and can add an event or a to-do from a notice. The page is switched on under Settings › Expanded view › Show Events and to-dos; its settings are under Settings › Weather & Plan › Events and to-dos.

## The page

- **Month**: in a wide panel the month grid is at the left and the selected day at the right; in a narrower panel a week strip stands in for the grid, and in the narrowest only the day shows, with previous and next day buttons. "Today" goes back to today. The week starts on Monday or Sunday (Settings › Weather & Plan › Events and to-dos › Week starts on).
- **Tabs**: Events, To-dos and Note switch what the selected day shows. The Note tab has a dot when the day has a note.

### Events

- Events of the day are listed with their times, or drawn as blocks on a day timeline; the two buttons (List, Blocks) at the head switch between them. An event can last several days; an all-day event covers its days.
- "Add event" opens the form: title, start and end (date and time), "All day", Repeat, Reminder and an optional line of detail. Choose an event to edit it or delete it.
- **Repeat**: none, daily, weekdays (Monday to Friday), weekly, monthly or yearly. Weekly repeats on the first day's weekday, monthly on its day of the month (a series from the 31st skips months without one) and yearly on its month and day. Deleting a repeating event asks whether to delete only this one, this one and the later ones, or all of them.
- **Reminder**: how long before the start DeckIsland reminds you: at the start, 5, 10, 15 or 30 minutes, 1 hour or 1 day before, or a custom number of minutes, hours or days. For an all-day event it is a time of day: by default 09:00 on the day itself, or at 09:00 one or more days before. The defaults for new events are set in the settings ("A new event reminds", "A new all-day event reminds", and "A new event lasts": 15 minutes to 2 hours, 1 hour by default). Without a reminder an event only shows.
- A reminder shows on the island as a notice that stays, with "Remind later" (put off by 5, 10, 15 or 30 minutes, set under "Remind again after"). An event reminder missed while DeckIsland was not running, or the PC was asleep, is shown as missed once and not repeated.

### To-dos

- Type in "Add to-do" and press Enter; the scope beside the box says whether it belongs to this day ("This day") or to no day ("Anytime").
- Each to-do has a check box, a clock button to give it a time (it then becomes an event), a flag button to set or clear a due date, and a delete button.
- **Unfinished to-dos of earlier days**: "Ask, then move" shows "Move to today" at the top of today's to-dos; "Move to today" moves them by itself.
- **Ticked to-dos**: "Stay in place", "Move to the end" or "Hide".

### Note

One free-text note a day. A day without text has no note.

## Add event from notices

With Settings › Weather & Plan › Events and to-dos › Find event times in notices on (the default), a notice that names a time, in the notices page or on the island, offers "Add event" or "Add to to-dos". Nothing is added until you click; the notice also remembers where the item came from (the application and sender), shown on the item. "Undo" takes it off again and "View in the planner" jumps to it. With the setting off, notices are not scanned, and you can still fill the form in by hand.

## Calendars

Read-only calendars added under Settings › Connections › Calendar (ICS links) show in the same list, with the calendar's color on the left bar and its name under the title. Events with a meeting link have a "Join" button. They are not editable here and are not stored in your planner file; edit them in their own calendar, and remove the link in Settings › Connections to remove them. The Connections page also sets whether DeckIsland notices before such events start.

## On the collapsed island

Turn on and place "Events and to-dos" under Settings › Collapsed view › Content (notch and capsule). Under Settings › Weather & Plan › Events and to-dos › On the island:

- **Shows**: "Auto" shows one thing at a time (an event that is under way or starts within an hour, then today's note, then unfinished to-dos, then later events of today; what has nothing to show is skipped). "All" shows every kind that is on together.
- **Events**: today's next event ("Time and title" or "Time only"); while it is under way, how long is left. Not shown when today has no more events.
- **To-dos**: the number unfinished, or the first one's words. Not shown when all are done or there are none.
- **Note**: the start of today's note. Not shown when there is none.

A preview shows what the choices look like.

## Data

- Events, to-dos and notes are kept in `agenda.json` in `%LOCALAPPDATA%\DeckIsland`: plain UTF-8 JSON, not encrypted, since it is personal data meant to last. Times are local clock times to the minute, with no time zone: 14:00 is 14:00 wherever the PC is. The file is not part of the configuration backup. "Open folder" opens it.
- A file that cannot be understood is moved aside as `agenda.broken-<time>.json` and a new one starts; when it cannot be read or saved for now, the page says so and tries again.
- **Export…** writes everything to a JSON file you choose; **Import…** merges a file into what you have and never deletes existing events or to-dos. The result says how many events, to-dos and notes were taken, or "Nothing new".
- **Moving from the old pages**: the first time the planner starts, the old Reminders, To-dos, Note and local events are brought in once: each local event becomes an event of the default length; each reminder an event that reminds at its time (daily, weekdays and weekly repeats are kept); the to-dos become to-dos of today and the note becomes today's note. It is not repeated afterwards.
