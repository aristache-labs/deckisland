# Cursor prompt: continue the DeckIsland Dock migration

Copy everything under the line into Cursor.

---

You are continuing a migration in `C:\Personal\deckisland` (C#/WPF, branch `dev`): replacing DeckIsland's Dock with a native implementation that matches the taskbar of Crest (`C:\Personal\crest`, GitHub `andrealo20/crest`, local baseline 1.4.4). The new Dock is built and is the only Dock now. Your job is to finish the remaining review and fix work.

## Read first
- `docs/en-US/dock-crest-migration-plan.md`: the 35-step roadmap and the status of each step.
- `docs/en-US/dock-crest-parity.md`: the Crest feature inventory, per-step notes, and the differences already found and accepted.
- `AGENTS.md`: for any Agent Speed change, follow the upstream design spec (`C:\Personal\agent-speed\spec\DESIGN.md`).

## Rules
- Work on one thing at a time. Report what works, what is incomplete, and what needs manual testing; wait for the user's validation.
- Never commit, push, or release. Leave the working tree uncommitted.
- DeckIsland is Apache-2.0. Crest is GPL-3.0: look at its behaviour, never copy its code, assets or shaders. Write independent implementations.
- Keep DeckIsland branding (for example the "D" menu button).
- Do not stop the user's running DeckIsland without asking first. Building to the default output fails while it runs; build to another folder with `-o` to check that code compiles, then ask before stopping and rebuilding.
- Keep the Dock light on CPU, battery and RAM. The user cares about this.
- Preserve unrelated changes; check `git status` first.

## State
- Steps 1-32 are validated by the user (Step 30 is GitHub only, Step 31 is Exchange rate only; the other widgets of those steps were dropped at the user's request).
- Step 33 (visual parity review) is NOT validated. All six review items (context menus, settings sections, appearance modes, animations, overflow, accessibility and localization) were compared in code and their fixes are recorded in `dock-crest-parity.md`, "Step 33: Parity review fixes". Also done: the four bar shapes, every widget face, the clock, Weather and Quick Settings panels, live glass, the preview crash fix, panels taking the bar's colour, Crest's springs for magnify, auto-hide, panels, genie and reorder, and the panel switch animation.
- Step 34 (performance and reliability) was skipped at the user's request.
- Step 35 (remove the legacy Dock) is implemented and awaiting validation.
- Everything above is committed on `dev`.

## Still to do (Step 33)
1. Compare on screen, side by side with Crest: settings sections, appearance modes, animations, overflow and fitting. They were compared in code only.
2. Walk the bar and its panels with a screen reader; check long Chinese labels on a narrow bar.
3. Widgets: keyboard labels, contrast, long translations and stable widths while values refresh.
4. Fix or record what those checks find, then ask the user to sign off Step 33.

Known differences accepted for now, which can be revisited:
- Quick Settings draws volume and brightness as a track with a thumb, where Crest draws filled pills with the value beside them; Crest's toggles say "On"/"Off", DeckIsland's do not.
- Screen Time uses a stopwatch icon and "4 h 45 min" (Crest: hourglass, "3h 05m"); Top apps uses a list icon (Crest: window icon).
- Tool buttons open the island on that page, not a panel anchored over the bar (Step 32); only 13 of Crest's 30 tools have an island page.
- Frames per second does nothing (the bar runs at 30 fps); the plain Glass veil is fixed rather than worked out from the theme; where Liquid Glass + cannot run, DeckIsland draws plain Glass where Crest hides the Glass row.
- Weather's "High and low" version goes beyond Crest.

Other open items: Step 35 left the old Dock's Core rules in place (Import reads them) and has no release notes file; the Windows and media test suites were not run after Step 35.

## How to check things
- Build: `dotnet build src/DeckIsland/DeckIsland.csproj -c Release` (Release is much smoother than Debug).
- Dock tests: `dotnet run --project tests/DeckIsland.Tests/DeckIsland.Tests.csproj -c Release -- --dock-replacement` (456 should pass). Full suite: the same without the flag.
- The live bar is excluded from screen capture while Glass is on, so screenshots can miss it. To inspect it, read its accessibility tree with UI Automation (window name "DeckIsland Dock"), and open panels with a real mouse click (UI Automation's Invoke does not trigger the bar's click handling).
- To compare with Crest, run its browser demo: copy `C:\Personal\crest` to a temp folder without `node_modules`, run `npm ci --ignore-scripts`, start `vite` on a free port, and open `taskbar.html` (the bar and its panels) and `settings.html` (set `demoBarOffered` in `src/features/taskbar/store.ts` to true to show the Taskbar settings) with Playwright (`playwright-core`, Edge). Stop the servers you start.
- Faces: render DeckIsland's with `DockReplacementBar.SampleFace(id, variant)` in a small WPF harness; the version cards in Settings -> Dock -> Widgets use the same code.
- Emergency: Ctrl+Alt+Shift+Q restores the Windows taskbar. DeckIsland's crash log is `%LOCALAPPDATA%\DeckIsland\crash.log`.

## Code pointers
- Bar: `src/DeckIsland/Dock/DockReplacementBar*.cs` (one partial per widget family); window: `DockReplacementWindow*.cs`; panels: `DockBarPanel.cs`, `DockReplacementPanels`; glass: `DockReplacementSurface.cs`, `GlassCapture.cs`.
- Rules (pure, testable): `src/DeckIsland.Core/Dock/DockReplacement*.cs`, tests in `tests/DeckIsland.Tests/DockReplacement*Tests.cs`, registered in `tests/DeckIsland.Tests/Program.cs`.
- Settings pages: `src/DeckIsland/SettingsDock*.cs`; widget versions: `DockReplacementWidgetGallery.cs`.
- Some files use LF and others CRLF: edit with care, because exact-text replacements can silently miss.

Start with item 1 (context menus), tell the user what differs, fix what is small and safe, and ask before changing anything the user already validated.
