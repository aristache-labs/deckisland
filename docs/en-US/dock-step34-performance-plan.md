# Step 34 execution plan: Dock performance and reliability

This plan is for an agent (Codex) carrying out Step 34 of `dock-crest-migration-plan.md`. It turns the 14 Step 34 boxes into repeatable measurements and tests, each with evidence, pass criteria and a report. Read it whole before starting.

## 0. Rules (non-negotiable)

- Never commit, push or release. Leave the working tree uncommitted. Check `git status` first and keep every unrelated change.
- Do not stop the user's running DeckIsland, restart Explorer, sleep, lock or sign out the user's session without asking in chat first. Measurements and destructive tests run **in a dedicated local Windows test account** (preferred) or a VM. Only the scenarios marked *main session allowed* may run in the user's own session, and only after the user says yes.
- Build to a side folder while DeckIsland runs: `dotnet build src/DeckIsland/DeckIsland.csproj -c Release -o <scratch>\build34`. Measure **Release** builds only.
- Keep the Dock light on CPU, battery and RAM: that is the point of this step. A fix that trades user-visible behaviour for speed needs the user's approval.
- DeckIsland is Apache-2.0, Crest is GPL-3.0: compare behaviour and numbers, never copy code.
- Work on one item at a time. After each item: report numbers, what passed, what failed, what was not measured, and wait for the user before fixing anything the user already validated.
- Stop every process, trace session and server you start. Leave no WPR session running (`wpr -cancel`).
- Do not put personal data in reports (user name, file paths under the user's profile, window titles of the user's apps, API keys shown in Settings).

## 1. What already exists (reuse it, do not rewrite it)

| Tool | Use |
|---|---|
| `scripts/Measure-DeckIsland.ps1` | Per-second CSV of the DeckIsland process: CPU, working set, private bytes, threads, handles, GDI and USER objects, I/O, optional GPU (`-Gpu`). Labels phases through `-MarkerFile`. |
| `scripts/Invoke-DeckIslandPerformance.ps1` | Harness for a dedicated test account: `Configure`, `Startup`, `AppOff`, `Idle`, `Interaction`, `Settings` actions, Saver/Balanced/Smooth modes. Refuses to run outside a dedicated account with a fresh profile. |
| `wpr.exe` / WPA (built in) | ETW traces: CPU sampling, context switches, GPU, DWM, for root cause when a number is over budget. |
| `typeperf` (built in) | `\GPU Engine(pid_<PID>*)\Utilization Percentage`, `\GPU Process Memory(pid_<PID>*)\*` for GPU when `-Gpu` is not enough. |
| `--dock-watchdog <pid>` | The watchdog process that restores Windows' taskbar when DeckIsland dies. |
| `%LOCALAPPDATA%\DeckIsland\dock-taskbar-state.json` | Present while the Dock has changed Windows' taskbar: `Original` auto-hide flags, `Complete`, `Pid`. Gone after a clean restore. |
| `installer/DeckIsland.iss` | Inno Setup installer; `EnsureAppClosed` waits for DeckIsland to close before install and uninstall. |

Optional tools (ask the user before installing anything): `dotnet-counters` / `dotnet-trace` (GC heap, allocation rate, gen 2 count), PresentMon (frame times of the glass).

## 2. Test environment and record

Before any measurement, write a record into the results file (section 6):

- Windows edition and build (`winver`), power plan, plugged in or on battery, CPU and GPU model, RAM.
- Monitors: count, resolution, scale (example: main 1920×1200 at 125 %, second 1920×1080 at 100 %), refresh rates.
- DeckIsland commit (`git rev-parse --short HEAD`) plus "with uncommitted changes" if any, build configuration.
- Dock settings used (from `dock-replacement.json`, without personal values such as GitHub user names).
- Background noise: close other apps in the test account; disable Windows Update downloads for the run window if allowed; wait 5 min after sign-in before idle runs.

Configurations to measure (the matrix):

| ID | Dock | Look | Items |
|---|---|---|---|
| A | Off (Settings → Dock off) | Windows taskbar | — (baseline) |
| B | On | Crest default: Floating, Island, Dot, Glass off | Default items |
| C | On | Docked, Theme | Representative: AI usage, System load, Weather, Now Playing, clock, tray, status |
| D | On | As C, Glass on (Glass FPS 10 and 30) | As C |
| E | On | As C, Liquid Glass + | As C |

Run each on one monitor and on two monitors where the item says *multi-monitor*. The number that matters is the **Dock's cost = configuration − A**.

## 3. Budgets (proposed; confirm with the user before judging)

| Metric | Budget for the Dock's cost, Release, idle, plugged in |
|---|---|
| Idle CPU, B and C | median ≤ 0.3 % of one core, p95 ≤ 1 %, no periodic spike above 5 % |
| Idle CPU, D (Glass 10 fps), desktop still | median ≤ 1 % of one core |
| Idle CPU, D/E, video playing behind the bar | report; ≤ 5 % of one core at 30 fps |
| Private memory added by the Dock | ≤ 60 MB for C; growth over 60 min idle ≤ 2 MB (no upward slope) |
| GPU, B/C idle | ≈ 0 % (no continuous redraw); D/E report utilisation and dedicated memory |
| Wake-ups when idle | no timer firing more often than once a second with nothing changing |
| Startup | Dock bars visible ≤ 1.5 s after the main window is up (warm start), excluding the one-time Explorer restart |
| Handles, GDI, USER objects | flat after 50 activation cycles (end − start ≤ 2 % and no linear slope) |

If a budget is missed, stop and report with a trace (section 5) before changing code.

## 4. Work items (one per Step 34 box)

Each item lists: method → procedure → evidence → pass.

### 4.1 Measure idle CPU usage
- Method: `Measure-DeckIsland.ps1 -DurationSeconds 1200 -IntervalSeconds 1 -Scenario idle-<ID>` for A, B, C, D, E (Invoke harness `-Action Idle` in the test account).
- Procedure: sign in, wait 5 min, no input during the run (the script records input idle time; discard runs with input). Do one run with the clock showing seconds and one without.
- Evidence: CSVs under `artifacts/perf/step34/<date>/` (git-ignored), summary table: median, p95, max, spike count.
- Pass: section 3. If over: WPR `-start CPU -start GeneralProfile`, 60 s, open in WPA, CPU Usage (Sampled) by stack for DeckIsland.exe; name the hot functions and the timers that wake.

### 4.2 Measure memory consumption
- Method: same runs; working set, private bytes. Plus a 60 min run of C for slope. With `dotnet-counters` (if approved): GC heap size, gen 2 collections, allocation rate.
- Procedure: compare A vs C at 5 min and 60 min; open every panel once, close them, wait 5 min, read again (memory returned?).
- Pass: section 3; allocation rate at idle near 0 (report bytes/s).

### 4.3 Measure GPU usage
- Method: `-Gpu` on the collector, or `typeperf` GPU Engine counters filtered on the DeckIsland PID; PresentMon if approved.
- Procedure: B, C idle; D at 10 and 30 fps with a still desktop and with a video playing behind the bar; E the same; a panel opening and closing 20 times.
- Pass: B/C ~0 % at idle; D/E within budget; no GPU work while nothing changes behind a glass bar (the bar should drop to about 4 looks a second when still).

### 4.4 Measure startup overhead
- Method: `Invoke-DeckIslandPerformance.ps1 -Action Startup` (cold: after sign-in; warm: second launch), 10 runs each, A vs C.
- Procedure: time from process start to the first bar window visible (find the `DeckIsland Dock` window by title with a poll every 50 ms), and to work areas settled. Record separately the first start that restarts Explorer (auto-hide was off) and later starts.
- Pass: section 3; the Explorer restart happens at most once per start and never on a start where auto-hide was already on.

### 4.5 Measure advanced glass rendering
- Method: configurations D (Glass, Refraction/Frost/Rim at defaults and at maximum) and E (Liquid Glass +), Glass FPS 10/30. Measure CPU of DeckIsland.exe and of dwm.exe, GPU, and frame pacing (PresentMon or WPR `-start GPU`).
- Procedure: still desktop 5 min; scrolling a browser behind the bar 2 min; full-screen video 2 min; moving a window across the bar.
- Evidence: table per case; note where Liquid Glass + is unavailable and plain Glass is drawn.
- Pass: budgets in section 3; capture stops while the bar is hidden (auto-hide) or a full-screen app covers it (verify CPU drops).

### 4.6 Verify multi-monitor performance (*multi-monitor*)
- Procedure: repeat 4.1 and 4.5 for C and D with two monitors at different scales; then hotplug: unplug and replug the second monitor 10 times (or change its resolution / scale 10 times via Settings) while measuring.
- Pass: cost roughly ×2 at most for two bars; after each hotplug the right number of bars exists (`DeckIsland Dock` windows = monitors), work areas correct, no handle/GDI growth across the 10 cycles.

### 4.7 Verify inactive-widget resource usage
- Method: for each data widget (System load/CPU-RAM readings, Network, GPU, Weather, Now Playing, AI usage, GitHub, Exchange rate, Downloads, Screen time), measure idle CPU and wake-ups with the widget **removed** from the bar vs **on** the bar, and with the bar hidden (auto-hide) vs shown.
- Procedure: grep the code for the widget's poller (timers, `DispatcherTimer`, sensor readers) and confirm it starts only when the widget is on a bar and stops when removed; verify by measurement (CPU and handle counts return to the "removed" level within 30 s).
- Pass: a removed widget costs nothing; a hidden bar does not redraw (readings may still be read if the island needs them — report which).

### 4.8 Verify native resource cleanup
- Method: handles, GDI, USER, threads from the collector; WinEvent hooks, AppBar registrations (`SHAppBarMessage`), tray host, timers.
- Procedure: open/close every panel 20 times; open/close Settings 10 times; add/remove each widget once; change the Dock look 20 times (each change rebuilds the bar). Compare counts before/after, after a 2 min settle.
- Pass: end − start ≤ 2 % and no linear growth; any growth → find the owner (handle type via `handle.exe` if available, or code review of `Dispose`/`Unhook`).

### 4.9 Test repeated activation and deactivation
- Procedure: toggle Settings → Dock off/on 50 times (UI Automation, 3 s apart; script it, do not click by hand). After each cycle check: bar windows count, Windows taskbar visible when off / hidden when on, auto-hide flag (`ABM_GETSTATE`) equals the user's original when off, `dock-taskbar-state.json` absent when off, work areas correct.
- Pass: 50/50 correct; handles/GDI/USER/private bytes flat (4.8 criteria); Explorer restarted at most on the first activation.

### 4.10 Test sleep and wake (*main session allowed with approval*)
- Procedure: `rundll32.exe powrprof.dll,SetSuspendState 0,1,0` (or user presses sleep), 10 cycles of 1–2 min sleep, on battery and plugged in if a laptop; once with a monitor unplugged during sleep.
- Check after each wake: bars present and placed, clock correct within 2 s, readings resume, no CPU burst lasting > 10 s, taskbar still hidden, auto-hide still on.
- Pass: 10/10.

### 4.11 Test lock and unlock (*main session allowed with approval*)
- Procedure: `rundll32 user32.dll,LockWorkStation`, unlock, 20 cycles; once with Win+L while a panel is open; once with a remote desktop connect/disconnect if available.
- Pass: as 4.10; panels closed or restored sensibly; no duplicate bars.

### 4.12 Test Explorer restart
- Procedure (test account): (a) clean exit (Shell_TrayWnd `WM_USER+436`) and start `explorer.exe`; (b) `taskkill /f /im explorer.exe` and let Windows restart it; (c) Explorer crash simulation = (b) during a panel animation. 10 cycles each.
- Check: tray icons come back on the bar (TaskbarCreated), bars re-register their AppBar strips, work areas = bars' strips only, Windows' taskbars hidden, the second screen's strip not reserved, auto-hide flag still set.
- Note: Explorer saves auto-hide only on a clean exit; a killed Explorer comes back with auto-hide off (found 2026-12-17). Verify the Dock recovers in case (b) or record it as a known limitation with the user.
- Pass: 30/30 or a recorded, user-approved limitation.

### 4.13 Test crash recovery
- Procedure: (a) `Stop-Process -Force` DeckIsland → the watchdog must restore Windows' taskbar and the original auto-hide within 5 s and delete the state file; (b) kill both DeckIsland and its watchdog → next DeckIsland start must restore first (Apply calls Restore on a leftover state file), then apply; (c) unhandled exception path (if a test hook exists; otherwise code review of `AppDomain.UnhandledException` → `DockTaskbar.Restore`); (d) sign out with DeckIsland running → sign in → Windows taskbar state sane before and after DeckIsland starts.
- Pass: every case leaves a usable Windows taskbar with the user's original auto-hide; never a hidden taskbar with no Dock.

### 4.14 Test installation, upgrade and uninstall restoration
- Procedure (test account or VM): build the installer per `scripts/Prepare-Release.ps1` / `installer/DeckIsland.iss` into a scratch folder (do not publish). (a) Fresh install, enable the Dock, confirm bars; (b) upgrade from the previous release in `releases/` with the Dock running (installer must wait for/close the app; after upgrade the Dock comes back); (c) uninstall with the Dock running and with it stopped; (d) uninstall after a crash left a state file.
- Check after uninstall: Windows taskbar visible on every screen, auto-hide equals the original, no `--dock-watchdog` process left, no AppBar strips left (work areas = Windows' taskbar only), user data folder handled as the installer documents.
- Pass: all four; anything else is a blocker.

## 5. Diagnosing an over-budget result

1. Reproduce with the smallest configuration that shows it.
2. Record a WPR trace: `wpr -start GeneralProfile -start CPU -filemode` (add `-start GPU` for glass), 60 s, `wpr -stop <scratch>\trace.etl`.
3. In WPA: CPU Usage (Sampled) → DeckIsland.exe → stacks; Generic Events for timers; GPU Utilization; DWM frames.
4. Name the cause in one sentence with evidence (stack, timer interval, allocation site).
5. Propose the smallest fix; ask the user if behaviour changes; implement; re-measure the same scenario; report before/after.

## 6. Deliverables

- `docs/en-US/dock-step34-results.md`: environment record, the matrix results (tables, no raw dumps), each item's verdict (Pass / Fail / Not measured + why), fixes made with before/after numbers, known limitations awaiting the user's acceptance.
- Raw CSVs and traces in `artifacts/perf/step34/<date>/` (ignored by git; say where they are).
- Update `dock-crest-migration-plan.md` Step 34: replace "Skipped at the user's request" with a status line, tick boxes only for items that passed with evidence, add a short note per box.
- Update `dock-cursor-handoff.md` State and "Still to do".
- Final message to the user: what passed, what failed, what was not run and why, what needs their decision. Then wait for validation.

## 7. Order of work

1. Environment record and baseline A (4.1 A only).
2. 4.1 → 4.2 → 4.3 for B and C (cheap, no risk).
3. 4.7 and 4.8 (code review plus measurement; likely to find real waste).
4. 4.4 startup.
5. 4.5 glass, then 4.6 multi-monitor.
6. Reliability, test account only: 4.9 → 4.12 → 4.13.
7. 4.10 and 4.11 (ask before touching the user's session).
8. 4.14 installer (VM or test account).
9. Results document, plan update, report.
