# Agents

With hooks installed in the agents (AI coding tools) on this PC, DeckIsland can:

- Show each session's state on the collapsed notch or capsule: working, waiting for approval, waiting for an answer, done.
- Send a notice when a turn finishes, and a notice that stays on the island when a tool needs approval or asks a question.
- Let you allow or deny an action, or answer the tool's question (pick options, or type your own answer), right on the island or the notices page.

Everything stays on this PC: the hooks hand the session state to DeckIsland over a local named pipe, never over the network. The hooks of Claude Code, CodeAgent and Qoder name the file the session is recorded in; DeckIsland reads only what is added to it, on this PC, to learn that you refused an action or stopped the turn in the tool.

## Turning tools on

1. Open Settings › Notices › Agents.
2. Choose "Find installed tools". DeckIsland looks for each tool's settings folder and program and lists the tools it finds under "Tools on this PC".
3. Turn on the switch at the right of a tool's row, or use "Turn all on" and "Turn all off" for every tool found. Turning a tool on adds DeckIsland's hooks to the tool's settings file; turning it off removes them.
4. Some tools need a step or two done in the tool afterwards: the status then says "One more step" or "Two more steps", and a click on it shows the steps. Once the tool's first session arrives, the status says "Connected".

The table's "Approvals" and "Questions" columns say what the island can do: "On the island" means that both the island and the tool can answer, and the first answer counts; "Notice only" means that the island only tells you and you answer in the tool; "No notice" means that the tool does not report it. An item that can be changed to "Island only" is described under "Approvals and questions" below.

Apps that share one settings file count as one tool. For example, the Claude Code CLI, the Claude desktop app and the IDE extensions all read `%USERPROFILE%\.claude\settings.json`, so installing once covers them all.

Installing changes the tool's user settings file:

- Only DeckIsland's own entries are added; their command is `brim.exe hook ...` in DeckIsland's folder (if `brim.exe` is missing from the folder, the page says so and hooks cannot be installed; reinstall DeckIsland). The file's other settings and hooks stay as they are.
- Before the first change, a copy is kept beside the file as `<file name>.deckisland-backup`.
- Removing deletes only the entries DeckIsland added.
- A file that is not valid JSON is left as it is, and the settings page says so.
- After DeckIsland moves to another folder, the tool's status says "Needs update"; choose "Update the hooks".

## Supported tools

| Tool | Settings file | What the island can do |
|---|---|---|
| Claude Code (CLI, desktop app, IDE extensions) | `%USERPROFILE%\.claude\settings.json` (or `CLAUDE_CONFIG_DIR`) | State, finished notices, approvals (allow, deny, and what Claude Code offers beyond, such as always allow), answering questions |
| Codex (CLI, desktop app) | `%USERPROFILE%\.codex\hooks.json` (or `CODEX_HOME`) | State, finished notices, approvals (allow, deny; needs its switch); a reminder for a plan-mode question |
| Antigravity (desktop app, IDE, CLI) | `%USERPROFILE%\.gemini\config\hooks.json` | State, finished notices; a reminder for a question |
| Cursor (editor, CLI) | `%USERPROFILE%\.cursor\hooks.json` | State, finished notices |
| CodeAgent CLI | `%USERPROFILE%\.cac\settings.json` (or `CODEAGENT3_CONFIG_DIR`) | State, finished notices, approvals, answering questions (needs its switch) |
| Qoder (CLI, desktop app, IDE) | `%USERPROFILE%\.qoder\settings.json` (or `QODER_CONFIG_DIR`) | State, finished notices, approvals (the IDE needs its switch), answering questions (the desktop app needs its switch; a reminder in the IDE) |
| Qoder CN (CLI, desktop app, IDE) | `%USERPROFILE%\.qoder-cn\settings.json` (or `QODERCN_CONFIG_DIR`) | As Qoder |
| WorkBuddy | `%USERPROFILE%\.workbuddy\settings.json` | State, finished notices, approvals (allow, deny; needs its switch) |
| WorkBuddy AI | `%USERPROFILE%\.workbuddy-ai\settings.json` | State, finished notices, approvals (allow, deny; needs its switch); a reminder for a question |
| ZCode (its own agent) | `%USERPROFILE%\.zcode\cli\config.json` | State, finished notices, approvals, answering questions (needs its switch) |
| OpenCode (CLI, desktop app) | Plugin `%USERPROFILE%\.config\opencode\plugins\deckisland.js` | State, finished notices, approvals (once, always, reject); answering questions in 1.x, a reminder for a question in 2.x |
| MiMo Code (CLI) | Plugin `%USERPROFILE%\.config\mimocode\plugins\deckisland.js` | State, finished notices, approvals, answering questions |
| Command Code (CLI, desktop app) | Mod `%USERPROFILE%\.commandcode\mods\deckisland.ts` | State, finished notices, approvals (allow, deny), answering questions (both need their switch) |
| Kimi Code (desktop app, CLI) | `%USERPROFILE%\.kimi-code\config.toml` (or `KIMI_CODE_HOME`) | State, finished notices; a reminder when it waits for approval or an answer |
| TRAE (with TRAE SOLO) | `%USERPROFILE%\.trae\hooks.json` | State, finished notices; a reminder when it waits for approval or an answer |
| TRAE CN (with TRAE SOLO CN) | `%USERPROFILE%\.trae-cn\hooks.json` | State, finished notices; a reminder when it waits for approval or an answer |

"Needs its switch" is explained under "Approvals and questions" below.

Notes:

- **Claude Code** asks a question through its approval hook, as it asks for an approval: Claude Code's own prompt shows as usual, the island can answer too, and the first answer counts.
- **Codex** runs only hooks you have reviewed. After installing, enter `/hooks` in Codex (in the desktop app, Settings › Hooks) and trust DeckIsland's hooks before they run. Changed hooks (after "Update the hooks", for example) need another review. "Allow similar commands" in Codex's prompt cannot be chosen by a hook; with "Island only" on, choose "Handle in Codex" on the island and pick it in Codex.
- **Antigravity**'s desktop app, IDE and CLI read one hooks file, so they count as one tool. Its hooks have no approval event, so approvals stay in Antigravity; for a question the island shows a reminder, which closes once you answered in Antigravity.
- **Cursor** hooks have no approval event of their own, so Cursor's approvals stay in Cursor. Cursor also runs the hooks in Claude Code's settings file by default; DeckIsland shows a Cursor session only from Cursor's own hooks, so install the hooks of the Cursor row to see its sessions.
- **CodeAgent, Qoder and Qoder CN** use Claude Code's hook format. The **Qoder IDE and Qoder CN IDE** wait for the hook to return before they show their own approval card or question, so their approvals are only a reminder by default (answered on the island once "Island only" is on), and their questions are a reminder only. The IDE ends its session after every turn, and the island keeps the session as idle.
- **WorkBuddy and WorkBuddy AI**'s hooks cannot add an "always allow" rule or answer a question, so the island offers Allow and Deny, and questions stay in the app. By default both run commands without asking for approval, and then no approval shows on the island.
- **OpenCode** has no command hooks. DeckIsland writes the plugin `deckisland.js` into its plugin folder, which OpenCode loads when it starts; removing deletes the file. Restart OpenCode after installing. OpenCode's own prompt and the island's buttons work at the same time and the first answer counts. The same file serves OpenCode 2.x and 1.x from 1.18.29, but a 2.x plugin cannot answer a question: the island shows a reminder instead.
- **MiMo Code** is built on OpenCode 1.x and is connected with the same plugin. The Xiaomi MiMo desktop app loads no user plugins, so only sessions of the MiMo Code CLI show.
- **Command Code**'s command hooks have no approval event, so DeckIsland writes a mod, `deckisland.ts`, which the CLI and the desktop app load in new sessions; removing deletes the file. By default the island only tells of its approvals and questions; with "Island only" they wait on the island first. A prompt Command Code forces for safety is always confirmed in Command Code.
- **Kimi Code**'s hooks are `[[hooks]]` tables at the end of `config.toml`; restart Kimi Code after installing. Its hooks decide nothing: the island shows a reminder that stays, and closes it once you answered in Kimi Code.
- **TRAE and TRAE CN** each have a `hooks.json` of their own and are installed separately. After installing, turn on the configured global hooks in TRAE's Settings › Hooks, and change how hook commands run from the sandbox to running locally: in the sandbox the hooks do not run, and nothing says so. A hook cannot answer TRAE's own prompt, so the island shows a reminder. When you stop a turn in TRAE no hook runs: the session keeps showing as working, and is dropped after 30 minutes without a message.
- **ZCode**'s settings-file hooks are off by default. Installing turns on `enabled` in that file's `hooks`; removing takes it out again only when no other hooks are left there. The built-in agents you can pick in ZCode, such as Claude Code and Codex, use settings of their own and are not affected.
- Antigravity and Kimi Code run a hook as a command line. Where DeckIsland's folder has a space in its path, its short path is written, which these tools run correctly. Codex runs a hook through PowerShell; a path with a space is written as `& 'C:\Program Files\DeckIsland\brim.exe' hook codex`.

DeepSeek Harness (no command hooks) and QwenWork (its hooks cannot answer an approval) are not supported, and looking for tools does not list them.

## Approvals and questions

When a tool asks for approval or asks a question, a notice that stays appears on the island, and the session shows as waiting on the collapsed row. Where you answer depends on whether the tool shows its own prompt while its hook waits.

### The tool and the island both answer

This covers the approvals of Claude Code, CodeAgent, the Qoder and Qoder CN desktop apps and CLIs, ZCode, OpenCode and MiMo Code, and the questions of Claude Code, the Qoder and Qoder CN CLIs and MiMo Code. The tool's own prompt shows as usual, the island can answer too, and the first answer counts:

1. Hover over or click the island to open the notices page. An approval shows the command to run or the file to change, with "Allow" and "Deny". Where the tool offers other ways to allow, the island shows a button for each, with its scope (such as "Always allow ... (this project)"), and applies only the one you choose. A question shows each question with its options, and a box for your own answer.
2. Once you answer on the island, the tool goes on at once.
3. Answered in the tool first, the notice on the island closes by itself. For most tools that is when the action has run, you send a new prompt or the turn ends; when you refuse or stop in Claude Code, CodeAgent or Qoder, DeckIsland learns it from the session's record and closes the notice within seconds.

### The tool shows no prompt while the island waits

This covers the approvals of Codex, WorkBuddy, WorkBuddy AI and the Qoder IDEs, the approvals and questions of Command Code, and the questions of CodeAgent, the Qoder desktop apps and ZCode. These tools wait for the hook to return before they show their own prompt.

- By default the island only tells, without buttons; the tool shows its own prompt as usual, and the reminder closes once you answered there.
- With the tool's "Approvals" or "Questions" item changed from "Notice only" to "Island only" in the table of Settings › Notices › Agents, you answer on the island instead, and the tool shows no prompt of its own meanwhile. The tool asks as it always does when the notice leaves the island (a flashing notice's time is over, or a staying notice's longest stay is over; to leave time to answer, set the moment to stay), when the moment is set to "None" in the notice styles, when you close the notice or choose "Handle in <tool>" or "Answer in <tool>", or when DeckIsland is not running.

### Reminders only

The approvals and questions of Kimi Code, TRAE and TRAE CN, and the questions of Antigravity, OpenCode 2.x, Codex (plan mode), the Qoder IDEs and WorkBuddy AI, cannot be decided by a hook: the island shows a reminder that stays, and closes it once you answered in the tool.

## Notice styles

"Notice styles" in Settings › Notices › Agents decides how each moment shows on the island. A style holds four moments: a new prompt ("New prompt", with the prompt; a session's first prompt is titled "Session started"), a finished turn, a tool needing approval and a tool asking a question. For each you choose:

- None: nothing shows on the island. The notice still goes to the notices page.
- Text only: the island shows the icon and the words for a few seconds, without an effect or a sound.
- General · Flash or General · Stay: as Flash or Stay is set in Settings › Notices › General.
- Its own · Flash or Its own · Stay: its own time, effect, glow color and sound.

In the "Default" style a new prompt shows as text only, and a finished turn, an approval and a question flash with the effect "Glow + liquid" and sounds of their own, so that they are told apart from apps' notices: a finished turn with a green glow, an approval with an amber glow, a question with a blue glow. Each tool uses one style, and a tool that was just turned on uses "Default". To make one tool differ, choose "New style", then "Add a tool" beside "Tools using this style"; when a style is deleted, its tools use "Default" again. The play button at the right of each moment sends an example notice. "Restore defaults" at the top right of the page puts "Default" back, deletes the styles you made and puts every "Island only" item back to "Notice only"; tools that are on stay on.

## Collapsed row

The notch and the capsule's "Notices" part shows the agents' sessions too by default: a round icon for each active session (the tool's own icon, or its first letter when its desktop app is not installed), at most 5 icons in all, the session that most needs you at the right. Each icon's ring shows its session's state: blue while it works; yellow, with a small shake, while it waits for an approval or an answer; green with a tick once done. The words after them say how long the only working session has run, or how many work or wait. Clicking it opens the notices page. Switch "Notices" off or move it under Settings › Collapsed view › Content; the "Show agent sessions" and "Stack as one group" switches are under Settings › Notices › General. A finished session shows for 10 minutes; a working session that sends nothing for 30 minutes counts as ended.

## Connecting other tools

Tools that are not listed can be connected too. In the "Other tools" section of the settings page, choose "How to connect" and pick one of the two ways below: once you have entered the tool's name, the window gives the settings or commands ready to copy, and says "connected" when the tool's first session arrives.

### Tools whose hooks work like Claude Code's

If the tool's hooks receive JSON on standard input with `hook_event_name` and `session_id`, and use Claude Code's event names (`SessionStart`, `UserPromptSubmit`, `PostToolUse`, `Stop`, `PermissionRequest`, `PreToolUse` and so on), use this as its hook command:

```
"C:\Program Files\DeckIsland\brim.exe" hook claude --name "Tool name"
```

`--name` is the name DeckIsland shows; `--id` sets an id of its own, made from the name when not given. Approvals (`PermissionRequest`) and questions (`AskUserQuestion` in `PreToolUse`) wait for an answer, so give those hooks a timeout of 30 minutes or more; the other events can run in the background. Whether the tool accepts what the hook returns depends on the tool.

### Any other tool: report the state from a script

From the tool's hooks, plugins or your own scripts, run:

```
brim agent report --tool "Tool name" --session SESSION_ID --state working --project PROJECT
```

`--state` takes `started`, `working`, `approval` (waiting for approval), `question` (waiting for an answer), `done` (the turn finished), `idle` (waiting for the next prompt) or `ended` (the session ended; it leaves the collapsed row). Optional: `--title` for the current task, `--message` for the last reply.

To approve on the island, send a notice with buttons that waits for the result, and go on by the key it prints:

```
brim notify send "Wants to run a command" -b "npm test" -s "Tool name" --action allow=Allow --action deny=Deny --timeout 5m
```

With exit code 0, standard output holds the key of the chosen button; with 4 (closed) or 5 (timed out), go back to the tool's own flow. See `brim --help` for every option and [Notices](notices.md#the-brim-command).
