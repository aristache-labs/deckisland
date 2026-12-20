# Step 34 Dock performance and reliability plan

This plan expands the 14 checks in [the Dock migration plan](dock-crest-migration-plan.md). The goal is to quantify the cost of enabling the Dock, reduce verified waste, and show that the Windows taskbar recovers reliably. Use the [parity checklist](dock-crest-parity.md) to track shell behavior. This is a proposed execution plan. The budgets and implementation still require review.

## 0. Rules (non-negotiable)

- Never commit, push or release. Leave the working tree uncommitted. Check `git status` first and keep every unrelated change.
- Do not stop the user's running DeckIsland, restart Explorer, sleep, lock or sign out the user's session without asking in chat first. Measurements and destructive tests run **in a dedicated local Windows test account** (preferred) or a VM. Only the scenarios marked *main session allowed* may run in the user's own session, and only after the user says yes.
- Build to a side folder while DeckIsland runs: `dotnet build src/DeckIsland/DeckIsland.csproj -c Release -o <scratch>\build34`. Measure **Release** builds only.
- Keep the Dock light on CPU, battery and RAM: that is the point of this step. A fix that trades user-visible behaviour for speed needs the user's approval.
- DeckIsland is Apache-2.0, Crest is GPL-3.0: compare behaviour and numbers, never copy code.
- Work on one item at a time. After each item: report numbers, what passed, what failed, what was not measured, and wait for the user before fixing anything the user already validated.
- Stop processes and servers started for the run. Check for an existing WPR session before recording. Stop your own trace after collecting evidence and cancel it if the run aborts.
- Do not put personal data in reports (user name, file paths under the user's profile, window titles of the user's apps, API keys shown in Settings).

## 1. What already exists (reuse it, do not rewrite it)

| Tool | Use |
|---|---|
| `scripts/Measure-DeckIsland.ps1` | Per-second CSV of the DeckIsland process: CPU, working set, private bytes, threads, handles, GDI and USER objects, I/O, optional GPU (`-Gpu`). Labels phases through `-MarkerFile`. |
| `scripts/Invoke-DeckIslandPerformance.ps1` | Dedicated-account harness for Dock-off fixtures. Use `Configure` for fixture setup, `Startup` for Dock-off startup, and `AppOff` only for an optional DeckIsland-free control. Use the collector directly for Dock-on scenarios. |
| WPR / WPA | Use ETW traces to attribute CPU, scheduling and GPU activity. Verify available WPR profiles locally and check whether WPA is installed before relying on it. |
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
| A | DeckIsland running with Dock off | Windows taskbar | — (baseline) |
| B | On | Crest default: Floating, Island, Dot, Glass off | Default items |
| C | On | Docked, Theme | Representative: AI usage, System load, Weather, Now Playing, clock, tray, status |
| D | On | As C, Glass on (Glass FPS 10 and 30) | As C |
| E | On | As C, Liquid Glass + | As C |

Match each Dock-on run to an A run with the same monitor layout, power mode, Island settings, input and background workload. Run A again after the group to catch drift. Record the display and refresh rate used for each glass run. If a VM cannot reproduce physical sleep, hotplug or GPU composition, use its results only for the scenarios it supports.

### Collector procedure

1. Build the Release binary to the scratch folder and record its commit and working-tree state. Use the same binary for A–E. Apply one fixture at a time through Settings and record the actual bar count, clock seconds, glass mode, FPS and auto-hide state.
2. Select the PID of the DeckIsland UI process in the test session. Record each run under its own output directory. Set `$runDir` to that directory, `$dockAppPid` to the selected PID and `$scenario` to a label such as `idle-C-r1`.

   ```powershell
   .\scripts\Measure-DeckIsland.ps1 -OutputDirectory $runDir -TargetProcessId $dockAppPid -Scenario $scenario -DurationSeconds 1200 -IntervalSeconds 1
   ```

3. Keep the 5 min settle time outside the capture. Use the same warm-up for each paired run. Add `-Gpu` to both halves of a GPU comparison. Use `-MarkerFile` for timed interactions and compute idle statistics only from the idle phase.
4. Inspect the CSV and metadata after each run. Record valid sample count and elapsed time. Treat missing CPU/GPU data as unavailable, discard intervals spanning unexpected input or process changes, and rerun if the capture has a gap that changes the verdict. Investigate observer overhead if collection itself changes the result.
5. Convert `app_cpu_core` from core fraction to percent of one logical core by multiplying by 100. Report absolute median, p95 and max for each run. Calculate Dock overhead by subtracting the matched A statistic from the corresponding Dock-on statistic. Report max and spike counts separately. Repeat any result near a budget or outside it with two matched runs. Keep and explain outliers.
6. Record private bytes in MiB and retain working set as context. For long runs compare medians of the first and last five minutes and inspect the intervening trend. For DWM or Explorer work report their measured process totals separately and compare against A under the same playback or interaction workload.

## 3. Set budgets after the baseline

The first round is for measurement. Run the matched A/B/C captures in Section 7 and collect baseline data for startup, glass and multiple monitors before setting budgets for those scenarios. Record repeat-to-repeat variation and missing counters. Use the table below as a starting point for proposing thresholds once the measurements are available.

Review the proposed thresholds with the user and record the agreed values and the baseline runs they came from. Until then, report performance results as measured with the verdict pending. Apply the functional recovery checks as written. Once thresholds are agreed, keep them fixed for before-and-after comparisons.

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

If an agreed budget is missed, collect a trace and report the evidence before changing code (Section 5).

## 4. Work items (one per Step 34 box)

Each item lists: method → procedure → evidence → pass.

### 4.1 Measure idle CPU usage
- Method: use the collector procedure for A, B and C first. Collect D and E during the glass work in 4.5.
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
- Pass: B/C near the paired baseline at idle. For D/E record the steady-state capture cadence and GPU use on a still desktop, then check the CPU budget under motion. Expect a low-rate probe on a still desktop if that is how the glass implementation detects changes. Record missing GPU counters as unavailable.

### 4.4 Measure startup overhead
- Method: use `Invoke-DeckIslandPerformance.ps1 -Action Startup` for A. For C use a scratch observer with the same clock and window readiness checks. Count only live Dock windows owned by the launched PID. Capture first launch after sign-in separately from 10 warm launches per configuration.
- Procedure: record process start, main window responsive, first and last expected Dock bar visible, and work areas settled. Record Explorer PID before and after each run. Separate runs where startup changed Explorer's auto-hide state from the ordinary warm series. Save timeouts as failures with their last observed milestone.
- Pass: section 3. Report Explorer restarts against the current trigger (original auto-hide off with a secondary taskbar present). A warm launch with auto-hide already enabled should leave the Explorer PID unchanged.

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
- Procedure: trace each producer through the Dock and Island callers. With only one widget changed, compare absent, visible and hidden states. Record the polling interval and any other active consumer. For long polling intervals, observe at least two expected refresh windows or confirm teardown with lifetime evidence.
- Pass: removal ends Dock-owned polling, subscriptions and redraws. A hidden bar stops drawing, while shared producers may continue serving other consumers. Check re-add and reveal for fresh values and duplicate subscriptions.

### 4.8 Verify native resource cleanup
- Method: handles, GDI, USER, threads from the collector; WinEvent hooks, AppBar registrations (`SHAppBarMessage`), tray host, timers.
- Procedure: open/close every panel 20 times; open/close Settings 10 times; add/remove each widget once; change the Dock look 20 times (each change rebuilds the bar). Compare counts before/after, after a 2 min settle.
- Pass: end − start ≤ 2 % and no linear growth; any growth → find the owner (handle type via `handle.exe` if available, or code review of `Dispose`/`Unhook`).

### 4.9 Test repeated activation and deactivation
- Procedure: toggle Settings → Dock off/on 50 times (UI Automation, 3 s apart; script it, do not click by hand). After each cycle check: bar windows count, Windows taskbar visible when off / hidden when on, auto-hide flag (`ABM_GETSTATE`) equals the user's original when off, `dock-taskbar-state.json` absent when off, work areas correct.
- Pass: 50/50 correct and handles/GDI/USER/private bytes stable. Record Explorer PID changes per cycle. Restoring auto-hide to off can make a later activation eligible for another Explorer restart when a secondary taskbar is present.

### 4.10 Test sleep and wake (*main session allowed with approval*)
- Procedure: use the Windows Sleep action. Run 10 cycles of 1–2 min sleep, covering plugged-in and battery modes on a laptop. Unplug the second monitor during one cycle. Record separately if the environment cannot enter the intended sleep state.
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
2. Check `wpr -profiles` and select the CPU or GPU profile supported by the test machine. Start one trace, mark the workload, capture roughly 60 s, then save it with `wpr -stop <scratch>\trace.etl`. Keep one paired baseline trace if OS or compositor work dominates.
3. In WPA: CPU Usage (Sampled) → DeckIsland.exe → stacks; Generic Events for timers; GPU Utilization; DWM frames.
4. Name the cause in one sentence with evidence (stack, timer interval, allocation site).
5. Propose the smallest fix; ask the user if behaviour changes; implement; re-measure the same scenario; report before/after.

## 6. Deliverables

- [Step 34 results](dock-step34-results.md) records the environment, measurements, verdict for each check, before-and-after results, and remaining gaps.
- Raw CSVs and traces in `artifacts/perf/step34/<date>/` (ignored by git; say where they are).
- Update `dock-crest-migration-plan.md` Step 34: replace "Skipped at the user's request" with a status line, tick boxes only for items that passed with evidence, add a short note per box.
- Update `dock-cursor-handoff.md` State and "Still to do".
- Final message to the user: what passed, what failed, what was not run and why, what needs their decision. Then wait for validation.

## 7. Order of work

1. **Prepare the fixture.** Record the environment, verify counter availability, build Release and run one short A/C capture. Proceed after both captures identify the expected process and contain usable data.
2. **Measure the default and representative Dock.** Run A/B/C for CPU, memory and GPU (4.1–4.3). Extend C and its matched baseline to an hour. Record absolute values and deltas before investigating a miss.
3. **Isolate background work and leaks.** Compare one widget or lifecycle scenario at a time (4.7–4.8). If a change is justified, trace the owner, apply the smallest fix, rerun the failing pair and retest a representative configuration. Run the focused regression suite with `dotnet run --project tests/DeckIsland.Tests/DeckIsland.Tests.csproj -c Release -- --dock-replacement` after a Dock code change.
4. **Measure startup.** Compare A/C milestones and separate Explorer restart runs (4.4). Keep process and window readiness timestamps with the verdict.
5. **Add glass and then a second monitor.** Complete D/E on one monitor first (4.3, 4.5), then run mixed-DPI C/D (4.6). Compare two-bar overhead against a two-monitor A before comparing it with one-bar overhead. Verify hidden and revealed glass in the same trace.
6. **Exercise recovery on a disposable fixture.** Run activation, Explorer restart and crash cases (4.9, 4.12, 4.13). Stop the scenario if both taskbars become unusable. Restore and record the original taskbar and work-area state before continuing. Run sleep and lock checks (4.10–4.11) on hardware that supports them and record unsupported cases explicitly.
7. **Check installation lifecycle.** Use a disposable fixture with a recoverable snapshot or equivalent reset. Check fresh install, upgrade and all uninstall cases (4.14), including taskbar state after the app is gone.
8. **Close the checkpoint.** Link evidence to each of the 14 checks. A pass requires the applicable performance budget and behavior check. Keep failed or unmeasured checks open with the reason and the evidence needed to close them.
