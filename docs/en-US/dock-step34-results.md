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

| Check | Verdict | Evidence or remaining work |
|---|---|---|
| 4.1 Idle CPU | Not measured | Whole-app captures are available. Collect paired Dock-off and Dock-on runs. |
| 4.2 Memory | Not measured | Private bytes were recorded. Measure Dock overhead and long-run growth. |
| 4.3 GPU | Not measured | GPU collection worked in the smoke run. Compare matched Dock configurations and workloads. |
| 4.4 Startup | Not measured | Capture window readiness and work-area milestones for both configurations. |
| 4.5 Advanced glass | Not measured | Capture the glass modes under matched static, motion and hidden workloads. |
| 4.6 Multi-monitor | Not measured | Run the mixed-DPI and physical hotplug scenarios. |
| 4.7 Inactive widgets | Not measured | Source review identified and fixed the Status polling gate. Measure removal and re-add in the live app, then compare visible and hidden states for each producer. |
| 4.8 Native resources | Not measured | Source review covered AppBar, timer and taskband ownership and fixed stale Explorer progress publication. Measure resource counts before and after the lifecycle loops. |
| 4.9 Activation and deactivation | Not measured | Run the repeated Dock toggle and restoration checks. |
| 4.10 Sleep and wake | Not measured | Run the sleep and wake cycles with the Dock active. |
| 4.11 Lock and unlock | Not measured | Run the lock and unlock cycles with the Dock active. |
| 4.12 Explorer restart | Not measured | Verify Explorer recovery, taskbar state and AppBar registration. |
| 4.13 Crash recovery | Not measured | Exercise the live watchdog and stale-state scenarios. |
| 4.14 Install and uninstall restoration | Not measured | The isolated updater harness checks update and uninstall mechanics. Dock taskbar restoration still needs its own live test. |
