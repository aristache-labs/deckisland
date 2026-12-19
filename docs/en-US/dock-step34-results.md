# Step 34 Dock performance and reliability results

Step 34 is open. The collector, managed profiling and synthetic benchmarks ran on the local Windows PC. Paired Dock-off and Dock-on measurements are still needed before setting performance thresholds. See the [execution plan](dock-step34-performance-plan.md).

## Environment and live observations

- Windows 11 Pro build 26300, Intel Core Ultra 5 225U (14 logical processors), Intel graphics and .NET SDK 10.0.405. The installed DeckIsland 1.11.0 supplied the live measurements. The Release regression run uses workspace commit `370eb0cd` with local changes.
- The installed app ran with its own settings on the active desktop. Monitor layout, scaling and power mode were not controlled for these captures. CPU figures are percentages of one logical core for the whole application.

| Capture | Samples | Median CPU | p95 CPU | Private memory |
|---|---:|---:|---:|---:|
| 60-second collector smoke test with GPU collection | 55 | 20.0% | 83.9% | 380 MiB at end |
| Five-minute idle capture without GPU collection | 300 | 9.5% | 61.0% | 349.3 MiB to 348.6 MiB |

During the five-minute run, input idle time increased throughout and CPU spikes appeared in every minute. A 45-second managed trace showed recurring Agent Speed transcript discovery and quota fingerprinting. Windows Performance Recorder rejected both CPU profiles with `0xc5585011`, so native CPU stacks are unavailable. The raw captures and managed trace are under `artifacts/perf/step34/` in Git-ignored run directories.

## Synthetic performance experiments

Each quota timing is for 100 fingerprint queries. The inputs are synthetic and the results measure individual routines.

| Experiment | Result |
|---|---|
| Look up the left-side quota observation once per group | The prototype improved median times from 7.77 to 6.24 ms and 4.20 to 3.85 ms. An alternating comparison of the two compiled Release assemblies was effectively tied on one layout and about 11% faster on the other. Retained. |
| Skip the earlier-observation fallback after a comparable pair at or before the query time has been found | Median times improved from 6.08 to 5.17 ms and 4.10 to 3.27 ms. All 200 query decisions matched the preceding implementation. Retained. |
| Group candidate pairs by window name | The lookup slowed both layouts. The array variant improved one layout and slowed the other. Dropped. |
| Increase the Windows directory enumeration buffer | Live scan time was about 27 ms with either buffer at 20,000 transcripts. The larger buffer took about 63 ms at 40,000, compared with about 52 ms initially. Allocations were similar. Reverted. |
| Skip creating paths below the live scan's cutoff | Forty thousand transcripts in newest-first order yielded about 50% fewer allocations and a 13% faster median. Oldest-first and mixed order showed no improvement. Dropped. |

Benchmark CSVs are in `.artifacts/step34-transcript-benchmark/`, `.artifacts/step34-quota-benchmark/` and `.artifacts/step34-quota-release-pair/`. The installed app did not run the updated quota code during the live captures.

## Release regression

The Release solution build succeeded with six warnings and no errors. Both isolated updater harnesses passed rollback and update checks. The installer harness also passed both uninstall data-retention options. These harnesses run and restart their own test executables. The installed DeckIsland app stayed running.

| Suite | Result |
|---|---|
| Core | 7,117 passed on retry. The first run stopped at the Antigravity hook-removal assertion. |
| Windows native | 540 passed on retry. The first run passed 539 and failed the device start-stop handle cleanup assertion. |
| Media | 91 passed |
| Modules | 706 passed, including visibility and timer suspend. The optional external SDK package fixture was unavailable. |
| Agent Speed port | 673 passed |
| Traffic Helper | 164 passed |
| Statusline Helper | 15 passed, including all NativeAOT executable checks |

Logs are under `.artifacts/step34-release-regression/`.

## Inactive widget source review

- Hardware readouts register demand when their controls load and release it on unload. The app combines Dock demand with its other consumers. Weather and media also have shared consumers, so their providers can remain active after a Dock widget is removed.
- The Status poller previously read network, sound and battery every two seconds for any live bar. It now stops that polling and unsubscribes from Windows network-change notifications when Status is removed from all zones. Re-adding Status starts the poller and requests a fresh reading.
- After this change, the Release app built successfully and all 481 focused Dock checks passed, including Status removal and re-add in a different zone.
- Auto-hide hides the native bar window without unloading its controls. A hidden bar therefore needs a separate measurement from a bar with widgets removed. The tray's Explorer progress probe also has its own one-second cycle when the tray is active.

## Native cleanup source review

- The Dock removes its AppBar registration before the window closes and stops the auto-hide and glass timers. ManagedShell keeps one taskband service until app exit because constructing a second instance registers the same dependency properties again.
- Disabling the Dock or removing its Tray item now invalidates outstanding Explorer progress reads. A result from before shutdown cannot restore progress state after it has been cleared, even if the tray has already been re-enabled. Live handle counts and the in-flight Explorer scenario are still unverified.
- A deterministic regression test exercises the same progress state used by the Dock. It delivers an old result after Tray has stopped, publishes a fresh result for the new lifetime, and then verifies that another old result cannot overwrite it.

## Migration checklist status

### Live follow-up on build `8c3c5b0f`

The running Release build reported product version `1.11.0+8c3c5b0f3489b2bcfeb5d35a5bd372beb5fd560b`. The app and its watchdog kept the same process IDs and start times throughout. I removed and re-added Status and Tray through Dock → Items, restored the original item order, and closed settings.

- **Status polling passed.** The status indicators disappeared on removal and returned with current readings after re-add. Managed traces contained 30 Status-related stack openings in the initial 30-second trace, zero in 20 seconds with Status removed, and 20 in 20 seconds after restoration. Stack openings are profiler events, so the counts do not represent individual polls.
- **Tray removal and re-add passed as a live smoke check.** The notification-area control disappeared and returned. No in-flight Explorer progress read was captured during the transition. The deterministic regression checks still provide the evidence for rejecting stale results.

| Running configuration | Samples | Median CPU | p95 CPU |
|---|---:|---:|---:|
| Original layout, Settings closed | 60 | 6.29% | 50.07% |
| Status removed, Settings open | 30 | 14.19% | 66.30% |
| Status restored, Settings open | 30 | 29.70% | 99.57% |

CPU figures are percentages of one logical core for the whole process. The two Settings-open captures differed by 15.51 percentage points at the median, but short runs with uncontrolled background work cannot attribute that difference to Status. A comparable pre-fix run and a Tray-off CPU capture were unavailable. The fixed build's whole-app CPU savings remain unquantified. Raw samples and traces are under `artifacts/perf/step34/live-8c3c5b0f/`.

### Active Explorer copy follow-up

On the same running Release build, Explorer copied a disposable folder of 30,000 files. Tray was removed between the 6% and 8% progress observations and re-added by 24%. The original item order was restored while the copy was at 32%. All 30,000 files reached the destination, and the Explorer progress mark cleared after completion. The live test exercised Tray removal and re-add during a real copy. It did not establish the completion order of individual UI Automation reads, which is covered by the deterministic regression test.

### Longer Status CPU comparison

I ran three 120-second whole-process captures at one-second intervals after the copy finished. The same DeckIsland process and Dock Items settings page were used throughout. Tray was present in all three runs. The Tray overflow was visible when inspected after the first Status-on run and was closed for the off and repeat-on pair. GPU sampling was disabled.

| Status | Samples | Median CPU | Mean CPU | p95 CPU | Input idle counter drops |
|---|---:|---:|---:|---:|---:|
| On, first run | 120 | 10.94% | 26.50% | 103.53% | 10 |
| Off | 120 | 6.27% | 12.43% | 46.82% | 3 |
| On, repeat | 120 | 4.72% | 13.57% | 56.01% | 3 |

CPU is expressed as a percentage of one logical core. In the closer off/on comparison, restoring Status increased the mean by 1.14 percentage points and lowered the median by 1.55 points. The input idle counter dropped in both captures, and the two Status-on runs differed more than the off/on pair. These runs do not establish an isolated polling CPU cost. Raw samples are under `artifacts/perf/step34/live-8c3c5b0f/matched-*/`. The app and watchdog kept their original start times, and the original Dock layout was verified after the test.

### Status comparison with no recorded input

I repeated the comparison on the same running Release build with the Dock Items page open and Tray enabled. Each capture used a 10-second settle period, then 120 seconds of collection at one-second intervals with GPU sampling off. The input idle counter advanced continuously in both captures.

| Status | Samples | Median CPU | Mean CPU | p95 CPU |
|---|---:|---:|---:|---:|
| On | 120 | 4.69% | 12.15% | 50.06% |
| Off | 120 | 6.16% | 13.73% | 61.77% |

CPU is expressed as a percentage of one logical core. Mean whole-process CPU was 1.58 percentage points higher with Status off in this pair. Together with the preceding comparison, where the mean moved in the opposite direction, this does not establish a repeatable CPU saving from removing Status. The managed traces above remain the evidence that polling stops and resumes. Raw samples are under `artifacts/perf/step34/live-8c3c5b0f/untouched-on/` and `untouched-off/`. The original item order was restored, and the app and watchdog kept their start times.

### Tray and Status handle checks

I removed and re-added Tray and Status three times on the same running Release build. Desktop automation timed out during the first two cycles. I reconnected, verified the current item state, and completed restoration. For the comparable checkpoints below, both items were present and Dock Items settings stayed open. The warm baseline was collected after the first cycle.

| Both widgets present | Process handles | GDI objects | USER objects |
|---|---:|---:|---:|
| Warm baseline after cycle 1 | 1,756–1,761 | 154 | 94 |
| After cycle 2 | 1,760–1,768 | 154 | 94–95 |
| After cycle 3 | 1,756–1,758 | 156 | 95 |
| Original order restored | 1,753–1,764 | 156 | 95–96 |

Process handles returned to the warm baseline range after the third cycle. GDI ended two objects higher, and USER ended one to two higher. This short run showed no accumulating process-handle trend. It cannot establish whether the small GUI object increases persist or grow over a longer run. Samples are under `artifacts/perf/step34/live-8c3c5b0f/handle-checkpoints/`. I restored the original item order and closed Settings. DeckIsland and its watchdog kept their start times.

### Three additional Tray and Status cycles

I ran three more remove-and-re-add cycles in the same DeckIsland process. A desktop automation timeout interrupted the first cycle, and Settings was reopened before the final cycle could finish. Each count below was taken with both widgets present and Dock Items open.

| Both widgets present | Process handles | GDI objects | USER objects |
|---|---:|---:|---:|
| Before the additional cycles | 1,784–1,798 | 152 | 96–97 |
| After additional cycle 1 | 1,766–1,778 | 154 | 93–94 |
| After additional cycle 2 | 1,777–1,786 | 154 | 94–95 |
| After additional cycle 3 and restoration of the original order | 1,788–1,806 | 156 | 95–96 |

GDI rose by four objects within this batch, finishing at 156, the same count seen at the end of the earlier batch. USER counts finished within the earlier final range. Process handles fluctuated, and the final range overlapped the starting range. The six cycles did not show continued growth across batches. A longer uninterrupted test is still needed to establish a plateau. Samples are under `artifacts/perf/step34/live-8c3c5b0f/handle-extension/`. The original layout was restored, Settings was closed, and DeckIsland and its watchdog kept their start times.

### Uninterrupted 12-cycle Tray and Status run

I used UI Automation to remove both widgets, verify their absence in Dock Items, re-add them, and verify the original order after every cycle. All 12 cycles completed without an automation interruption. Dock Items stayed open for a 15-sample baseline, five samples after each cycle, and 15 samples after a two-minute settle. Sampling was once per second with GPU collection off.

| Both widgets present | Samples | Process handles | GDI objects | USER objects | Threads | Private memory |
|---|---:|---:|---:|---:|---:|---:|
| Baseline | 15 | 1,808–1,819 | 172 | 100–101 | 76 | 518–523 MiB |
| After cycles 1–12, combined range | 60 | 1,789–1,830 | 172 | 99–102 | 74–78 | 531–574 MiB |
| After two-minute settle | 15 | 1,799–1,818 | 166 | 100 | 76–77 | 561–572 MiB |

Process handles and USER objects finished within or below their baseline ranges. GDI stayed at 172 during all 12 cycles and ended six objects below baseline. Private memory remained elevated after settling. These are whole-process readings, and the run had no matched no-cycle control to establish how much of the increase was attributable to the widget changes.

All 14 captures completed on build `8c3c5b0f`. DeckIsland (PID 6660) and its watchdog (PID 20040) kept their original start times. I restored the original Dock item order and returned Settings to the Widgets page that was open at the start. Raw captures are under `artifacts/perf/step34/live-8c3c5b0f/handle-long-20261219-023521/`.

### Checkpoint verdicts

| Check | Verdict | Evidence or remaining work |
|---|---|---|
| 4.1 Idle CPU | Not measured | Whole-app captures are available. Collect paired Dock-off and Dock-on runs. |
| 4.2 Memory | Not measured | Private bytes were recorded. Measure Dock overhead and long-run growth. |
| 4.3 GPU | Not measured | GPU collection worked in the smoke run. Compare matched Dock configurations and workloads. |
| 4.4 Startup | Not measured | Capture window readiness and work-area milestones for both configurations. |
| 4.5 Advanced glass | Not measured | Capture the glass modes under matched static, motion and hidden workloads. |
| 4.6 Multi-monitor | Not measured | Run the mixed-DPI and physical hotplug scenarios. |
| 4.7 Inactive widgets | Partial | Confirmed live that Status polling disappears from traces on removal and returns on re-add. Other producers and hidden states still need measurement. |
| 4.8 Native resources | Partial | Tray removal and re-add succeeded during an active Explorer copy. A further 12 uninterrupted Tray and Status cycles showed no accumulating handle or GUI-object count. Private memory remained elevated after settling. Other native lifecycle checks and a matched memory control remain open. |
| 4.9 Activation and deactivation | Not measured | Run the repeated Dock toggle and restoration checks. |
| 4.10 Sleep and wake | Not measured | Run the sleep and wake cycles with the Dock active. |
| 4.11 Lock and unlock | Not measured | Run the lock and unlock cycles with the Dock active. |
| 4.12 Explorer restart | Not measured | Verify Explorer recovery, taskbar state and AppBar registration. |
| 4.13 Crash recovery | Not measured | Exercise the live watchdog and stale-state scenarios. |
| 4.14 Install and uninstall restoration | Not measured | The isolated updater harness checks update and uninstall mechanics. Dock taskbar restoration still needs its own live test. |
