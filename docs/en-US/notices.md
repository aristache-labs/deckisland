# Notices

When a notification arrives, the notch, capsule or indicator grows out of its place and shows the application's icon, title and summary; hover for about a quarter of a second or click to see the details, and a few seconds later it returns to its shape. Everything is processed on this PC, without any cloud service; with a [mailbox](mail.md) connected, only the mailbox's own server is contacted.

Notices come from four sources: the notifications Windows apps send, the `brim` command line, [coding agents](agents.md) and [mailboxes](mail.md). Notices of the agents and the mailboxes are set up on their own pages under Settings › Notices; this page covers the notices page, how notices look and sound, and the command line.

## Turning them on

Notices have two switches, both on by default; notices are received while either is on, and no longer once both are off:

- Settings › Collapsed view › Show new notices: arriving notices show on the notch, the capsule or the indicator.
- Settings › Expanded view › Show Notifications: the open panel shows the notices page.

The two switches are independent: with only the notices page on, notices do not interrupt you and only go to the page; with only "Show new notices" on, notices show as usual and there is no notices page. "Show new notices" belongs to a profile: when screens use different profiles (Settings › Displays and profiles), each screen shows notices by its own profile's switch.

Settings › Notices › General has these sections:

- **Windows notifications**: whether Windows lets DeckIsland read notifications (see "Windows notifications" below).
- **Collapsed view › Notices**: the notch and the capsule can show the "Notices" part, with the unread notices and the agents' sessions. Turn it on, or drag it among the other parts, under Settings › Collapsed view › Content. Unread notices show as the icons of the apps they came from (at most 5, the newest at the right) with the total after them; clicking opens the notices page. "Show app icons" off shows a bell instead; "Show agent sessions" off shows only the unread notices; "Stack as one group" puts the sessions' and the apps' icons in one group (by default two groups, the agents first). "No hover expand during a notice" (only with hover-to-open): while a notice shows, hovering does not open the panel, so the "Open" button on the notch or capsule can be clicked. The indicator bar shows no notices.
- **Flash** and **Stay**: how the two levels look (see "Notice levels").
- **Sounds**, **Quiet times** and **Notice history**.

## The notices page

The open panel's notices page (a bell icon, with a red dot while there are notices you have not seen) shows the selected notice at the left, under "Latest" for the newest one, and the list of notices kept, newest first, at the right. Unread notices in the list have a dot.

- A notice can be opened in its application ("Open app"), copied, answered with its buttons, or deleted. A click on the icon or the title opens the source application, and where DeckIsland has recorded how, the conversation the notice belongs to. "Remind later" on a reminder puts it off for the time set under Settings › Weather & Plan › Events and to-dos.
- "All / Apps / Agents / Mail" filters the list by source: Agents are the notices of [agent](agents.md) hooks, Mail is the new mail of your [mailboxes](mail.md) and notices recognized as mail, and everything else is Apps. "Agents" shows only while agent hooks are installed or an agent notice is kept, "Mail" only while a mailbox is added or a mail notice is kept. "Unread" shows only unread notices, together with the source filter.
- Agent notices are listed by session: one row per session, its state in color (yellow while it waits for you, blue while it works, green when done, grey while idle). Select a session to answer an approval or question, or to see its prompt, its turns and its last reply.
- The magnifier searches titles, text, app names and context lines, ignoring case; every word separated by spaces must appear. A hidden verification code is never found.
- "Read all" marks the listed notices as read. "Pause for 1 h" holds notices back (they only go to the page) and becomes "Resume" while paused. "Sync Windows notifications" reads Windows' notification center again, to list what it already holds.
- A notice that names a time can be added to [Events and to-dos](planner.md) with its "Add event" or "Add to to-dos" button (Settings › Weather & Plan › Events and to-dos › Find event times in notices).

Notices take the [panel theme](themes.md): the surface, gradient, rim, shadow or glow and text colors of the notch, capsule, indicator and open panel.

## Notice levels

Each notice shows on the island at one level. The levels are fixed:

| Level | What shows |
|---|---|
| 0 · Silent | Only the notices page; nothing on the island |
| Subtle | Brief notices from DeckIsland itself (track changes, clipboard, quota and device batteries), plug-ins and `-l plain`. Its motion (None / Rebound) and display time can be set under Settings › Notices › General; with Rebound on, the notch or capsule pinches slightly and springs to the notice's width. The indicator still lights up once. |
| Flash | Used by apps' notices. Settings › Notices › General lets you choose Motion (None / Liquid / Rebound) and toggle Glow independently (Rebound combines cleanly with Glow), alongside display time and sound. On the indicator the glow is its breathing bloom. |
| Stay | Used by calls, ringing alarms, event reminders and approvals waiting for you. Supports None or Liquid motion with Glow and sound until handled or the longest stay ends, playing again about every 3 seconds. The glow can be set to another color. |

With an app's "Island" switch off on the "Apps" page, its notices only go to the notice history and do not show on the island.

How Subtle, Flash and Stay notices look is set under Settings › Notices › General: Subtle's motion (None or Rebound) and display time, Flash's motion (None, Liquid or Rebound), Glow switch, glow color, display time (0.5 seconds or 1 to 10 seconds, 3 by default) and sound, and Stay's motion (None or Liquid), Glow, longest stay (10 seconds to 3 minutes, 1 minute by default) and sound. "Send a sample" beside each section sends a sample notice. The app's icon always shows left of the words, or the sender's picture when a message has one.

With animations off or in high contrast, notices show their text without motion.

A notice that stays ends when you click it, rest the pointer on it so the notices page opens, or open the panel; when its source no longer has it (cleared from Windows' notification center, closed by its sender); or when its longest stay is over. It then stays on the notices page.

### Sounds

Flash and Stay can each have a sound. Flash's plays once as the notice shows; Stay's loops until the notice ends. The built-in sounds are made by DeckIsland as they play. Choose "Import a file…" in the list to use your own (WAV, MP3, M4A, AAC, FLAC or WMA, up to 50 MB); the file is copied into `sounds` in the data folder (`flash` or `stay`), "Open folder" opens it, and deleting a file there removes it. The volume is set in the Sounds section; 0 mutes them all. No sound plays during focus, presentations, the lock screen or a pause.

### Quiet times

- **Pause notices** (or "Pause for 1 h" on the notices page): for an hour notices only go to the notices page.
- **Quiet during focus and presentations**: no notice pops up during a Windows focus session or presentation mode; afterwards one summary says how many arrived. Windows' separate "Do not disturb" switch has no public interface and is not detected; use the pause instead.
- Nothing shows while the session is locked or switched, or while the panels are hidden by a full-screen rule.

## Windows notifications

DeckIsland reads the current user's notifications in Windows' notification center: the source application, its icon, the time and the text. Messages inside applications are not read, and the notification center is not cleared or changed. When Windows has not yet decided whether DeckIsland may read notifications, the page shows "Allow access"; a refusal can be changed in Windows Settings › Privacy & security › Notifications.

- **Package identity**: Windows only lets a program with a package identity read notifications. DeckIsland's installer does not provide one yet: run `scripts\notifications\register.ps1` (see its header; it needs the Windows SDK and an elevated PowerShell, and creates and trusts a self-signed certificate on this PC), then restart DeckIsland. Until then the page says "No package identity".
- **Event log mode and polling**: DeckIsland follows Windows' push notification log for new notifications where it can, and otherwise checks for new ones at short intervals; the settings page shows which is in use.
- **Windows' own banners**: Windows keeps showing its banner for each app alongside DeckIsland's copy. To see a notification only on the island, turn off "Show notification banners" for the app in Windows Settings › System › Notifications and keep its notifications on. The [Apps page](#apps-page) has the same switch per app.
- Notices from Edge web apps, browser site notifications and desktop programs without a Start menu shortcut are named after the app or site where Windows gives enough to tell. Notices that are voice or video calls get the call mark and show at once like an alarm.
- Emoji are drawn monochrome and some joined sequences may show as a box; this is a platform limit.

WSL desktop notifications and notices from WSL distributions are not available yet; WSL support is planned.

## Apps page

Settings › Notices › Apps starts with the Windows notification access (the "Allow access" and "Open Windows settings" buttons, and "Receiving Windows notifications" once it works).

**Other apps.** The notifications every Windows app sends are received and shown as Settings › Notices › General sets, with no setup. To set one app apart, click **Add app** and choose it from the apps that sent notices lately (with when and the words of the last one), from the running programs, or browse for an executable. A program chosen that way may send its notices under another name, in which case its row does nothing. A listed app has these columns:

- **Island**: off keeps its notices off the island, but in the notices list.
- **Receive**: off drops its notices; DeckIsland does not show them anywhere. Windows' own notifications are not affected.
- **System banner**: the same switch as the app's "Show notification banners" in Windows Settings, shown as it is now. Switching it writes `ShowBanner` under `HKCU\Software\Microsoft\Windows\CurrentVersion\Notifications\Settings\<app id>` at once and it stays after DeckIsland exits; nothing is restarted. The notice still goes to Windows' notification center, where DeckIsland reads it. Its note under the name says when the switch could not be changed or the app's notifications are off in Windows. DeckIsland does not set it back when the app is removed from the list.
- The arrow opens the app's own notice style: General style, or Custom (a copy of the General page's looks, set for this app only, with each kind of its notices).
- The cross removes the app from the list and back to the defaults.

**Command line and programs.** "Copy command line path" copies where `brim.exe` is, and "Manage sources" lists the sources that have sent through `brim` (`-s` or `BRIM_SOURCE`), latest first, to set each apart with the same Island and Receive switches and its own style. A source is listed only once it has sent a notice. The switch "Let the command line list and remove all notices" lets `brim notify list` and `remove` reach every notice, not just the ones the command line sent; any program on this PC can use it. Where DeckIsland's folder is not in PATH, a row offers to add it for the current user.

Restore defaults on the page removes the added apps and sources and turns the switch off; Windows' own banner switches stay as they are.

## The brim command

`brim` is DeckIsland's command line; on Windows it is `brim.exe` in DeckIsland's folder. It starts for each call, hands the message to the running DeckIsland and exits; while DeckIsland is not running it exits with code 3 and does not start it. Setup adds the folder to PATH; the portable copy does not, so call `brim.exe` by its full path there. `DeckIsland.Notify.exe` is the same program under its earlier name and reads its commands the old way.

```text
# Show a notice
brim notify send "Build finished" "All tests passed"
# Name the source and the level (silent, plain, flash, persistent, or 0 to 3)
brim notify send "Deployed" -s deploy-script -l flash
# The same -k key updates the same notice (a task's progress)
brim notify send "Deploying" -k deploy --progress 40
# Keep it until it is handled, then close it
brim notify send "Waiting for approval" -k deploy -l persistent
brim notify close deploy
# Buttons, and wait for the choice: prints allow or deny
brim notify send "Run this command?" "dotnet test" -s "Claude Code" -k perm --action allow=Allow --action deny=Deny --timeout 5m
# Copy and open buttons are DeckIsland's to answer; nothing waits
brim notify send "GitHub code" "482913" --copy "Copy=482913" --open "Open page=https://github.com/login"
# A plain notice in the music part's place only, kept off the list
brim notify send "Switched to headphones" -l plain --slot music --no-history
# Run a command, then show its result (exit code and time)
brim run -- dotnet test
# Timers, stopwatches and events
brim timer start 25m "Focus"
brim stopwatch start "Build" -k build
brim event add "Weekly" --at 15:00 --remind 10m --ends 16:00
# Check that DeckIsland receives notices
brim status
```

Options of `brim notify send` (the `BRIM_SOURCE` environment variable names the source for a whole script or hook; `brim` when not given):

| Option | What it does |
|---|---|
| `-b/--body TEXT` | The body; it may also be the second argument |
| `-s/--source NAME` | The source's name |
| `--context TEXT` | A second line beside the source: a project, a branch, a session |
| `-l/--level LEVEL` | `silent`, `plain`, `flash`, `persistent`, or `0` to `3`; level 2 when not given |
| `-c/--category KIND` | `message`, `task`, `success`, `warning`, `error`, `info` |
| `--glow "#RRGGBB"` | The backlight of a notice that stays |
| `--slot PLACE` | Where a plain notice shows: `island` (the whole island), `usage`, `music`, `monitor`, `clock`, `transfer`, `devices`. Without such a part, or on the indicator, the notice takes the whole island |
| `--align SIDE` | `left`, `center`, `right`: where the words sit |
| `-i/--icon PATH`, `--image PATH` | A local icon file (`none` for no icon), or a picture in the icon's place |
| `-k/--key KEY` | The same key updates the same notice; `brim notify close KEY` closes it (from the same source) |
| `--id ID` | Shown once however often it is retried |
| `--progress N` | A task's progress, 0 to 100 |
| `--action KEY=LABEL` | A button; `brim` waits and prints the key of the one chosen |
| `--copy LABEL=TEXT` | A button that copies the text |
| `--open LABEL=TARGET` | A button that opens a web address, a local file or folder, or `app:<application id>` |
| `--wait` | Wait until the notice is handled, closed or runs out of time |
| `--timeout DURATION` | How long a notice that stays stays at most, and how long to wait; 3 minutes by default, 30 at most |
| `--no-history` | Only show it on the island; do not list it among the recent notices |
| `--json FILE` | Read the whole message as JSON from a file, or from standard input with `-` |

Buttons: at most 4; the island shows at most 2, the notices page all of them. DeckIsland runs no command: when the target of `--open` is a file that would run, it is only selected in File Explorer. When DeckIsland recognizes a verification code or can open the source application, it adds "Copy code" and "Open" itself. A command that waits ends first with Ctrl+C: the notice is closed too.

Exit codes: 0 delivered (with `--wait`, a button was chosen and its key is on standard output); 1 usage error; 2 refused by DeckIsland; 3 DeckIsland is not running or did not answer; 4 closed or deleted without a choice; 5 ran out of time. `brim run` exits with the program's own code. A hook should fall back to its usual flow on exit code 3 rather than wait.

### Listing and removing notices

```text
brim notify list                      # the notices on the notices page, each with an id
brim notify list --json -s deploy-script
brim notify close --notice ID         # ends on the island, stays on the page
brim notify remove deploy -s deploy-script
brim notify remove --notice ID        # takes it off the page, as deleting it there does
```

By default `list`, `close` and `remove` reach only the notices sent by `brim` and other programs, not those of Windows apps. By key, the source must be the one the notice was sent with; by id, the source does not matter. Removing a notice whose sender is waiting ends that command with exit code 4. Hidden verification codes stay hidden in the listing.

### Time notices

Alarms, countdowns, stopwatches and event reminders show by kind. Windows Clock's alarms and finished timers, and the reminder notifications of Outlook, Teams, Microsoft To Do and calendar apps, are recognized by their application and text; the sorting is heuristic and what is not recognized shows as an ordinary notice. Alarms, ended countdowns and event reminders show at the Stay level. Times are `15:30`, `YYYY-MM-DD 15:30` (Windows' time zone) or ISO 8601 with an offset; durations are `90s`, `25m`, `1h30m`, `2d`.

## Verification codes

With Settings › Notices › Mailboxes › Recognize verification codes on (the default), DeckIsland recognizes a code in a notice's title and body on this PC (a keyword with digits or a short letter-and-digit code nearby; order numbers, amounts, phone numbers, dates and links do not count) and offers a "Copy code" button on the island and the notices page. Recognition goes nowhere online and into no log; the clipboard is written only when the button is clicked, marked so that Windows keeps it out of the clipboard history and cloud sync. "Hide verification codes" (off by default) hides the code with dots on the island and the page, and the code can then only be copied with the button.

## History and privacy

- Notice history is kept for 24 hours by default, at most 500, encrypted with Windows' per-user data protection (DPAPI) in `%LOCALAPPDATA%\DeckIsland\notices\notices.dat`. Settings › Notices › General › Keep for can be set to Until exit (memory only), 1 hour, 1 day, 3 days, 7 days or 30 days, and "Clear notice history" empties the list at any time.
- The folder is neither read nor written when it is a link, belongs to another account or lets other accounts change its files; the settings say why, and "Make it mine only" fixes the last. A damaged file offers to be cleared.
- Deleting or clearing removes DeckIsland's own records only and tells no source.
- Raw notification content, attachments and pictures are never saved. Icons come only from Windows or local files; nothing is downloaded.
- The diagnostic log `notices.log` holds only error types and codes, never titles or bodies.
- The `brim` channel accepts only the current user on this PC (a named pipe that refuses network access). A notice's content is only ever shown as text: it is never run and its links are never opened.
