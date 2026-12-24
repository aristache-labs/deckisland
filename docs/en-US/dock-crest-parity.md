# Crest taskbar parity checklist

See the [migration plan](dock-crest-migration-plan.md) for the current roadmap, validation status and agreed scope.

**Baseline** — Local Crest 1.4.4 at `C:\Personal\crest`. The source directory has no Git metadata. DeckIsland was inspected at `58adcc68` on `dev`. Use the recorded source and executable behavior for acceptance. The migration uses C#/WPF and DeckIsland branding. Crest source and bundled assets serve as references for independent implementation.

| Baseline file in Crest | SHA-256 |
| --- | --- |
| `package-lock.json` | `01807b80b1a14abae523ecd60fa25637ddfe2ca28bbeed30939f9263921604a9` |
| `src/features/taskbar/model.ts` | `b295c7a5b8b3296e96139b908362c5a22b4ffd4ebe781f34703d32df983d8467` |
| `src/features/taskbar/window/TaskbarWindow.tsx` | `3e3b8f32bdb844c7203248b4e5f5937eb3469f809ca9188869118369f86f96eb` |
| `src-tauri/src/taskbar/mod.rs` | `cfc74d07dc2eba1b3820c32a9425b49e932520ee422f76ddb177a7e8b5f9b7c6` |

## Settings and saved state

The five pages are defined by `src/features/settings/SettingsView.tsx`. Within `src/features/taskbar`, use `model.ts` for normalization, `TaskbarSettings.tsx` for control dependencies, and `WidgetsPage.tsx` and `WidgetRows.tsx` for selection and previews.

- [x] **General.** Off on a fresh install. Auto-hide off, always hide off, slide selected with fade available. The foreground-screen-only option defaults off and appears with auto-hide and all screens enabled. All screens defaults on. Running apps default to their own monitor, with main-plus-own and all available. Clock on all bars off. App flashing on. Wheel volume off. Battery percentage on. Network, sound and battery icon styles are individually configurable and default to Apple, with Windows, Icons and Cells available. Empty-space double click defaults to none, with show desktop and Task Manager available. Genie animation and Windows taskbar keys default off. Surface conflicts and shortcut availability are reported here.
- [x] **Items.** Physical left, center and right zones. Fresh zones are empty, Start plus Apps, and Weather plus Tray plus Status plus Clock plus DeckIsland menu, respectively. Start and Apps are required. Add widgets, tools or Windows buttons, reorder within each zone, move across zones, and remove optional items. Preserve saved zones when Capsule displays them as one row. Preserve user removals when migrating older settings that predate default widgets, tray or Status.
- [x] **Widgets.** Provide previews, variants, setup hints, Add/Remove and per-widget options. Search or open has its own colored-glow option, on by default. Clock date on, seconds off. Main readings CPU, RAM and GPU on, network off. Now Playing lyrics and continuous scrolling off. Unread defaults to WhatsApp and accepts up to three apps. Markets default to BTC, AAPL and one day, with week, month and year ranges. Use the shared tool settings for connected services and location.
- [x] **Apps and windows.** Combine always by default, with when full and never available. All virtual desktops off. Use Windows pins as the initial source until a custom pin list exists. End task off. Middle click opens a new instance, with close and none available. Window count off. Fresh pin lists use the unset state and folders start empty.
- [x] **Appearance.** Floating by default, bottom edge, height 44 (32–64), icon size 24 (16–40), widget size 100% (75–125%). Docked, Floating, Capsule and Tiles. Keep room off for floating shapes. Dot marker by default, large dot and line available. Magnification on. Start variants Windows (default), Crest equivalent with DeckIsland branding, Dots, Rocket, Sparkle and Star. Closed island background by default with theme background available. Transparency 0% (0–100%). Glass off with standard Glass and Liquid Glass + modes. The advanced glass settings inherit theme defaults for refraction 80, frost 0, rim 100 and sampling 10 FPS. The option to apply advanced glass to the island toolbar defaults off. Crest and Material styles follow the shared theme selection.
- [x] **Configuration migration.** Keep the existing master switch and leave old `dock.json` available for optional pin and profile import. Start the new configuration from the baseline defaults and report settings that have no equivalent. Check application restart, reset and import with a legacy configuration that contains unknown entries.

## Shell, interaction and panels

| Check | Crest behavior and source | DeckIsland disposition |
| --- | --- | --- |
| [x] 2–5, 7–8 · Window, layout and appearance | `TaskbarWindow.tsx`, `decorModel.ts`, `fit.ts`, `ItemDrop.tsx`, `BarGlass.tsx`: preserve physical zones in right-to-left layouts, center until constrained, narrow apps and move eligible items to overflow. Floating gap 4 logical units. Hit targets reach corners in Docked. Tile spacing and Capsule width vary with content. Glass responds to transparency and contrast preferences. | Replace layout and rendering in `DockWindow` and `DockGeometry`. Assess the existing capture and blur path for standard glass. Prototype advanced glass independently. |
| [x] 9–11 · Explorer ownership and display routing | `explorer.rs`, `reserve.rs`, `screens.rs`, `front.rs`, `autoHide.ts`: one owner, restore the original state, reserve the edge when required, respect conflicting bars, foreground windows, fullscreen, monitor changes, shell flyouts and Start/Search. Windows Search can move the bar aside even with auto-hide off. Widgets and selected system items are primary-only, with clock exceptions. | Retain backup, recovery watchdog and emergency hotkey in `DockTaskbar` and `DockWindow`. Replace visibility and reservation rules. Verify failure rollback and mixed-DPI placement. |
| [x] 12 · Start and main menu | `StartMark.tsx`, `BarMenu.tsx`, `start.rs`: Start and Win+X, open island, Task Manager, settings, add widget, launch at login, auto-hide, quit. | Reuse Start and Show Desktop primitives from `DockShell`. Replace the menu and add the remaining actions. |
| [x] 13–14 · App identity, pins and folders | `tasks.rs`, `pins.rs`, `ownpins.rs`, `folderModel.ts`: group Win32 and Store apps by identity, merge Explorer windows, track Windows pins until customized, activate/minimize/cycle, create folders by hovering while dragging, keep running folder apps accessible. | Reuse compatible `DockAppWindows` and `DockApps` logic. Implement folders, three group modes, virtual desktop rules, flash state and monitor filtering. |
| [x] 15 · App menus and previews | `Preview.tsx`, `BarMenu.tsx`, `jumplist.rs`, `taskband.rs`, `badges.rs`: live thumbnails and list fallback, per-window select/close, app launch, pin/unpin, reveal, move into/out of folder, recent/pinned destinations, close one/all, opt-in End task, Shift+right-click window menu, progress, overlays and badges. Folder menus create, rename and dissolve. | Audit DWM previews and jump-list readers. Rebuild menus and implement missing badge and progress behavior. |
| [x] 16 · Search or open | `SearchPanel.tsx`, `search/`, `search.rs`: apps, settings, widgets, tools, files, recents and quick answers including calculations. Optional Ask resolves supported actions. Native Windows Search is a separate button. | Reuse `DockSearch` application lookup and compatible local commands. Add catalog search, file and recent results, answer display and opt-in Ask. |
| [x] 17 · Keyboard and window animation | Arrow keys move among items. Home/End reach the first/last item. Shift+F10 or Menu opens the context menu. Escape returns focus. Win+number toggles or opens apps, previews or folders, Shift launches another instance, Ctrl cycles windows, Ctrl+Shift launches elevated, Alt opens the menu. Win+T and Win+Shift+T move through apps, Win+B focuses the tray. Route to the foreground monitor. `keys.rs` and `genie/` cover shell ownership and GPU animation. | Audit `DockKeys`, which currently uses a keyboard hook and has different behavior. Restore Windows shortcut ownership when disabled. Validate Genie with ordinary windows and fallback with protected or unavailable captures. |
| [x] 18 · Shared panels | `panelModel.ts`, `BarPanel.tsx`, `panel.rs`: anchor to the item, clamp to monitor, open away from edge, default 8-unit gap, adapt to available space. Same anchor and content toggles, changes switch panels, Escape and outside click dismiss. Hold auto-hide while active. | Replace independent popup geometry with shared behavior. |
| [x] 19 · Tray | `Tray.tsx`, `TrayPanel.tsx`, `tray.rs`, `traywire.rs`: visible/hidden icons, overflow, reorder, native mouse actions, tooltips, live changes and reconnect after Explorer restart. Filter duplicate status icons. | Audit existing ManagedShell host in `App.DockTray` and click forwarding. Replace overflow-only presentation and persist visibility/order. |
| [x] 20 · Status and Quick Settings | `Status.tsx`, `QuickPanel.tsx`, `WifiPage.tsx`, `BluetoothPage.tsx`, `MixerPage.tsx`: network, sound and battery pill, Wi-Fi and Bluetooth pages, volume, outputs, per-app mixer, brightness, energy saver, airplane mode, microphone, cast, night light, Do Not Disturb, accessibility and More settings. Reflect state and available hardware. | Reuse compatible `QuickSystem` and mixer services. Add missing controls and pages, capability signals and external state updates. |
| [x] 21 · Clock panel | `BarClock.tsx`, `panelModel.ts`: Notices with Calendar and agenda, month navigation, date selection, refresh, meeting links, individual dismiss and Clear all. At 100% nominal 560 × 514 combined and 560 × 294 calendar only. Fall back to Calendar when vertical space is limited. Check Windows notification-center access on secondary bars. | Reuse calendar data and verify Windows Notices access under DeckIsland packaging. Replace popup layout. |
| [x] 22 · Weather panel | `WeatherFaces.tsx` and the Weather tool: current conditions, hourly and daily forecasts, temperature range, wind, humidity, precipitation and daylight. Verify location, units, refresh, unavailable data and adaptive placement. | Reuse weather data and rebuild widget faces and panel layout. |

### Windows buttons (step 23)

Add and remove each button through Items. Compare state, action and keyboard access. Primary-only buttons are marked **P**.

- [x] Search, Task View, Windows Widgets **P**, Show desktop.
- [x] Input language **P**, Privacy **P**, Recycle Bin **P**, Windows theme.
- [x] On-Screen Keyboard, Notification center, Do Not Disturb, Recent files.
- [x] Search box, Desktop icons, Eject USB drive **P**, Mobile hotspot **P**.

Reuse existing Start/Search, Show Desktop, Recycle Bin and Quick Settings system helpers where compatible. Check keyboard layout changes, privacy indications, contextual recycle/eject menus and unavailable features. Use disposable files for Recycle Bin tests.

## Widget coverage (steps 24–31)

Source IDs below come from `src/notch/row/parts.ts`. Variant order is from `model.ts` and the first listed variant is the default. `widgets.ts` and `window/Widget*.tsx` establish click, context and provider behavior. The default bar's Clock placement and secondary clock rules also apply.

| Check | ID | Variants or behavior | DeckIsland starting point |
| --- | --- | --- | --- |
| [x] | readings | dials, bars, line, net | Monitor data, new combined readings |
| [x] | disk | system, all, fullest, opens drives | Storage tile, new drive panel |
| [x] | processes | cpu, ram | Top CPU and RAM |
| [x] | battery | ring, cells, gauge, dots, classic | Battery data and gauge |
| [x] | temps | history (fans left out at your request) | Temperature readings, check fan support |
| [x] | bluetooth | lowest, devices, opens Bluetooth page | Radio controls, add device batteries |
| [x] | rings | AI quota rings | DeckIsland provider data and Agent Speed guidance |
| [x] | title | text, play, cover, disc, track | Now Playing, add faces and options |
| [ ] | equalizer | Left out at your request: animated media levels (its face is built, but it is not offered) | Media integration, add renderer |
| [x] | mic | mic, both, click to mute | Quick toggles, add face and state |
| [x] | clock | digital, analog, zones, flip, segment, weather | Existing clock faces, adapt options |
| [x] | timer | countdown, ring | Timers module |
| [x] | stopwatch | Start/pause, lap, reset, view laps | Timers module |
| [x] | progress | day, month, year | Existing progress faces |
| [x] | date | fulldate, sheet, week | Date faces, align variants |
| [x] | world | world, cities | World clocks |
| [x] | weather | temp, icon, condition, hours, details, forecast, sun | Weather provider and existing faces |
| [x] | calendar | Calendar and next-event entry | Calendar data and popup |
| [x] | todo | Next item, mark complete | Audit planner backend |
| [x] | note | Latest note, opens Notes | Audit scratchpad and note storage |
| [x] | keepawake | icon, left, click to toggle | System controls, add duration face |
| [x] | downloads | Shelf download state | Audit Shelf and transfer data |
| [x] | unread | badge, each, opens selected app | Add per-app selection and counts |
| [x] | screentime | total, apps, hourly | Existing Dock Screen Time |
| [x] | timeline | fullday, ahead | Existing Dock Day Timeline |
| [x] | wallpaper | thumb, keys, previous/next actions | Add wallpaper source and actions |
| [ ] | discord | Left out at your request: Discord entry and connection state | Validate integration and setup requirements |
| [x] | github | today, overview | Validate provider, add widget |
| [ ] | leetcode | Left out at your request: Activity opens LeetCode tool | Validate provider, add widget |
| [ ] | script | Left out at your request: Script output opens Notices | Audit notification bridge and script sources |
| [x] | currency | Exchange rates, opens currency converter | Converter, add face |
| [ ] | crypto | Left out at your request: coin, stock, portfolio, opens market detail | Add quotes and detail panel |
| [ ] | revenue | Left out at your request: today, month, mrr, opens dashboard | Add Stripe provider and dashboard link |
| [ ] | cloudflare | Left out at your request: visits, traffic, workers, opens selected zone dashboard | Add provider and zone selection |

- [x] Match gallery preview, variant, width, semantics, click action and contextual options for each widget. Check combined data such as readings and empty, loading, offline and unconfigured states. Connect polling to widget visibility and panel demand. Use the upstream Agent Speed design for affected widgets.
- [x] Verify keyboard labels and contrast, long translations and stable widths during value refresh. (2026-12-17: names and widths read from the live bar, Chinese drawn, contrast per theme checked by the user.) Use deterministic data for provider-dependent visual checks.

## Tool-button coverage (step 32)

The model yields 30 eligible buttons. Availability depends on tool enablement and the panel routing defined in `widgets.ts` and `panelModel.ts`. In particular, Clipboard and Ask respect the tool switch, and Find remains available as a special action. Reuse an equivalent DeckIsland service where one exists. Provide equivalent taskbar-facing behavior for gaps.

- [x] **Bar panel.** Mapped in Step 32: the 13 tools with an island page open it; the rest are left out (see Step 32). Crest's list: Overview, Media, To-dos, Notes, Clipboard, Shelf, Ask, Converter, Trading, Usage, System, Water, Scratchpad, Launcher, Notices, Recorder, Camera, Habits, Colour, Clocks, Agents, Calculator and Wallpapers.
- [x] **Island handoff or separate action.** Mapped in Step 32, as above. Crest's list: Vault, Terminal, Capture, Teleprompter, Translate, Files and Find.
- [x] Verified in Step 32 for the 13 mapped tools (no anchored panels: they open the island). Verify placement, availability, state retention, anchored opening or correct handoff, keyboard entry and closing. Weather, Calendar, Discord, GitHub, LeetCode and Screen Time enter from their widget paths in this baseline. The Timer widget opens the Timer tool.

## Reproduce the reference safely

1. Copy the local Crest sources into a temporary directory, excluding existing `node_modules`, Rust `target` and Git metadata. Compare the hashes above. Use a fresh browser context.
2. In that copy run `npm ci --ignore-scripts --no-audit --no-fund` and `npm run dev -- --host 127.0.0.1 --port 15444 --strictPort`. Open `http://127.0.0.1:15444/taskbar.html` for the actual Crest taskbar frontend and development fixtures. The fixture injects two example tray icons and has no real running applications.
3. For the settings pages, open `http://127.0.0.1:15444/settings.html`. In DevTools evaluate `(await import('/src/features/taskbar/store.ts')).demoBarOffered.set(true)`, then select Taskbar. This enables the browser's settings scope for the page lifetime. Use a fresh context and block non-local requests for fixture comparisons. Stop Vite when done.
4. For Windows integration comparisons, use an isolated Windows VM or separate test session with no other taskbar replacement active. Run the same Crest baseline using its native development build. Begin with the replacement disabled. Before making a native comparison, verify the enable/disable path and record Windows build, monitor layout, DPI, theme and hardware. Keep native findings separate from the browser fixture.

## Acceptance and verification

### Development preview

Run `dotnet run --project src/DeckIsland/DeckIsland.csproj -c Release -- --preview-dock` from the repository root. The WPF window shows a simulated display. It opens with the Dock settings saved in Settings → Dock (Crest's defaults when there are none); changes made in the preview are not saved, and restarting it picks up the latest saved settings. The controls switch shapes and edges and adjust bar, icon and widget sizes. Toggle the Weather sample to check how Capsule grows and shrinks. Drag an item along the bar to move it: a blue line shows where it lands. Drag it onto the trash over its place and rest there to remove it; Esc cancels. The apps do not drag. Items added in Settings show their icon until their own face is implemented. Use Sample apps and the window width to check fitting: apps go narrow, then the last ones go behind "…"; when even one app and "…" do not fit, widgets farthest from the centre hide behind a ⋯ button in the first one's place (never the clock), and come back only with 24 px to spare. Weather, apps, status and time are fixed examples. The preview exits when its window closes. Persistent replacement settings and optional legacy import are part of the settings checkpoint.

The appearance controls exercise Island and Theme surfaces, transparency, standard Glass, Liquid Glass +, app marks and Start icons. Use Light backdrop and High contrast to compare readability and the opaque fallback. The glass prototype samples a generated test scene in the preview. Integrating capture of the live Windows desktop and measuring its performance belong to the native taskbar checkpoints.

Open **Settings → Dock** in the left navigation for the replacement's five pages: General (which holds the Turn on the dock switch), Items, Widgets, Apps & windows and Appearance. (Step 35: the previous Dock and its settings are removed.) Current Dock settings remained available during the migration. The existing switch still controls the current Dock. Replacement settings save to `dock-replacement.json`. To test the same editor with separate files, run `dotnet run --project src/DeckIsland/DeckIsland.csproj -c Release -- --preview-dock-settings "<test directory>"`. The standalone editor loads `dock.json` only when you choose Import. Apply an imported layout from Items and use Appearance to check it. Window behavior settings are saved for later implementation checkpoints.

### Migration checklist

- [x] Read the Crest taskbar model, UI and Windows module inventory and compare with the current DeckIsland Dock source.
- [x] Run Crest's focused suite with `node --test "src/features/taskbar/**/*.test.ts"` in the isolated copy. **403 passed, 0 failed.**
- [x] Render Crest's bar and visit all five Taskbar settings pages in a browser with non-local requests blocked.
- [x] User approval of Step 1.
- [x] User approval of Step 2.
- [x] User approval of Step 3.
- [x] User approval of Step 4.
- [x] User approval of Step 5.
- [x] User approval of Step 6.
- [x] User approved Step 7 after testing all three gestures on the live Dock: moving the second left widget, moving Status, and removing an optional widget using the trash.
- [x] User approval of Step 8.
- [x] User approval of Steps 9–32 (Step 30: GitHub only; Step 31: Exchange rate only; Step 32: the 13 mapped tools).
- [x] At each implementation checkpoint, compare against this baseline using the same display and settings. Record the build, focused automated tests, visual comparison and any conditions requiring physical hardware. Wait for user acceptance before advancing.
- [ ] At steps 33–35, verify the full catalog, real Windows shell recovery, mixed DPI and display hotplug, power transitions, accessibility, idle resource usage, install/upgrade/uninstall and regression tests before removing the legacy implementation. Record and obtain approval for any platform-dependent parity gaps. (Open: Step 34, which holds power transitions, idle resource usage and install/upgrade/uninstall, was skipped at the user's request; a screen reader walking the bar is not done; the Windows (540) and media (91) suites passed on 2026-12-17.)

Native Crest shell takeover, physical multi-monitor behavior, live provider integrations and DeckIsland parity remain to be verified during their implementation checkpoints.

## Running the new Dock (Step 9)

(Until Step 35) Settings → Dock → General → **Use the new Dock (in development)** ran the replacement bar instead of the legacy Dock while **Turn on the dock** was on; since Step 35 **Turn on the dock** runs it alone. Only one of them holds the Windows taskbar at a time. The bar reserves its strip (maximized windows stop above it) when the shape is Docked or **Keep room for the bar** is on, never with Auto-hide. The Windows taskbar comes back when the Dock is turned off, when DeckIsland exits or is killed (watchdog), and with Ctrl+Alt+Shift+Q. Dragging an item on the bar saves it, and an open Settings → Dock → Items follows. Apps, tray, panels and auto-hide arrive in Steps 10–21; glass on the live bar samples a sample scene, not the real desktop, until live capture lands.

## Auto-hide (Step 10)

With Auto-hide on, the bar slides away (or fades, per Hide animation) 300 ms after the window in front of its screen comes to overlap it, and comes back at once when the pointer touches the screen's edge. The pointer on the bar, its own panels and menus, a drag, Start, Win+X, the calendar and other apps' tray menus hold it up; the app in front's own context menu does not. Always hide treats the screen itself as the window in front. Only on the active screen lets only the bar of the screen holding the app in front slide. A bar never slides where the pointer could not bring it back: another monitor beyond its edge, or another program's band at that edge. The bar reserves no room while Auto-hide is on.

## Several monitors (Step 11)

Show on all displays puts a bar on every screen, each with its own reserved strip and auto-hide; off, only the main screen has one. Screens connected, disconnected or changed (resolution, scaling, which is main) are followed at once. As in Crest, only the main screen's bar draws widgets and tool buttons; the others keep Start, the apps, the tray, status, the DeckIsland button and the Windows buttons, except the ones Windows keeps on its main taskbar (Windows widgets, input language, privacy, Recycle Bin, eject, mobile hotspot). Clock on every taskbar adds the clock to the others. Which apps each bar lists (Show apps on) comes with the apps in Step 13.

## Start, the DeckIsland menu and empty space (Step 12)

Start opens Windows' Start; right-clicked, Windows' Win+X menu. The DeckIsland button, a right click on any widget or on the bar beside the buttons opens DeckIsland's menu: Open DeckIsland, Task Manager, Settings…, Add widget…, Start with Windows, Auto-hide and Quit DeckIsland. A double click beside the buttons shows the desktop or opens Task Manager, per Double click on empty space. Each holds an auto-hiding bar up for a moment while Windows' surface comes to the front.

## Apps (Step 13)

The live bar lists the pinned apps (Settings → Dock → Apps & windows), then the running ones, with the legacy Dock's window enumeration, app identity (Store apps included) and icons. Each bar lists the windows Show apps on gives it: its own screen's, also every screen's on the main bar, or every screen's everywhere; a window on a screen without a bar shows on the main one. A click opens an app, brings its window forward (the next one, for several), or minimizes the window in front. The middle button opens a new instance or closes its windows, per the setting. The right button opens the app's menu: pin or unpin, open or new window, End task (with the setting on), close its windows. Dragging an app along the apps moves it among the pins, pinning a running one there. A window asking for attention flashes its button (Show flashing on apps) and holds an auto-hiding bar up. Grouping choices, window titles and counts, folders and virtual-desktop filtering come in Step 14; previews and jump lists in Step 15.

## Grouping and folders (Step 14)

Combine apps: Always gives each app one button. When full gives each window its own button, titled with its window's name, while the titled buttons fit (four to seven icons wide), and combines them again when they don't. Never keeps one button per window, without titles when the bar is too narrow. Show window count puts the number of an app's windows (9+ past nine) on its icon's corner. Folders group pinned apps: an app's menu has Move to folder (New folder, an existing folder, Take out of folder). A folder's button shows its first four icons two by two, and a click opens its apps in a panel over the bar. Its menu has Rename folder… and Ungroup, and dragging it moves its apps as one. A running app in a folder also gets its own button among the running apps. Folders are saved with the pins and repaired when pins change. Show windows from all desktops also lists windows on other virtual desktops, and clicking one switches to its desktop. Holding one app over another to make a folder waits for the drag animations in Step 17.

## Previews and menus (Step 15)

Resting the pointer on a running app for 400 ms opens its window previews over the button, on that button's screen. Each window gets a live DWM thumbnail (192 x 120, narrower when many windows share the screen width), with its icon, title and a close button; a click brings that window forward. With too many windows for the room, or when no thumbnail can be drawn, the card lists the windows' titles instead. An open card keeps an auto-hiding bar up. The app's right-click menu starts with its jump list (the app's tasks, frequent, recent and pinned items under their headings), then the app's name (a new instance), Move to folder, Pin or Unpin, Open file location, End task (when allowed) and Close window(s). Shift+right-click opens the window's own menu (Restore, Move, Size, Minimize, Maximize, Close, enabled as Windows enables them) or, for several windows, the group menu (Cascade, stacked, side by side, Restore all, Minimize all, Close all). Progress bars and overlay badges move to Step 19, since apps send them to the taskbar's tray window, which the bar takes over there. Reordering windows by dragging their previews is not done yet.

## Search (Step 16)

Windows' Search button opens Windows' own search (Win+S). The Search or open box is a 120 px pill with the sparkles, sized with the widgets; a click opens DeckIsland's search panel over it, the field at the bar's side. Rows come in Crest's groups and limits:
- a sum worked out (Enter copies it);
- apps from the Start menu, with "Switch to" for an open one;
- the bar's settings by name in Chinese or English ("height 50", "glass liquid", "auto-hide", "volume 30");
- widgets to add or remove;
- files and folders from Windows' search index (Ctrl+Enter opens the folder);
- a plain-words command ("dock to the top");
- a row that opens the Dock settings;
- currency and unit answers ("20 eur to ron", "72 f to c") and the time in a city ("time in tokyo");
- volume, mute and brightness in plain words ("set the volume to 30");
- "Ask AI", off by default, through the user's own OpenAI-compatible service; one command from a fixed list, and web search stays the default on Enter;
- a typed path, or a web search.

Enter runs the best sure row, never a guess. The arrows move and wrap, and Esc or a click elsewhere closes. With nothing typed, the panel lists the last five searches and a few to try. The search glow switch draws a coloured edge and glow. DeckIsland has no AI provider, so Crest's Ask is replaced by those commands. Money and unit conversions and city times are left out until DeckIsland has their engines, and tools join the search in Step 32.


## Step 17: animations and keyboard shortcuts

The rules come from Crest's code and use Crest's test values. They live in `DockReplacementMotion`.

Motion:

- **Magnification** (Settings → Dock): the icon under the pointer grows to 1.5×. One place away it is about 1.33×, and from two and a half places on it stays at 1×. Icons grow from the bar's edge.
- **Hover and press**: their highlight fades in and out.
- **Reordering**: when the bar is drawn again, apps slide from their old places to their new ones.
- **Folders by drag**: hold a pinned app over the middle half of another pinned app, or of a folder, for half a second. The target lights up, and dropping makes a folder or adds the app to it.
- **Window animation: Genie** (Settings → Dock → General): a minimize or restore from the bar plays on a copy of the window, cut into strips. The strips by the bar narrow first, and the copy slides into the button, or out of it for a restore.
  - The real window is made transparent while Windows minimizes or restores it, and is shown again when the copy lands, or after 2 s at the latest.
  - A window that cannot be captured, such as one run as administrator, minimizes and restores as it did before, with no animation.
- **Reduced motion**: with Windows' "Animation effects" off, none of these animations play.

Keyboard (Settings → Dock → "Windows keys on the bar"):

- Win+1 … Win+9 and Win+0 act on that app button, counting the ones hidden behind "…":
  - **Win+n**: clicks it.
  - **Shift**: starts a new instance.
  - **Ctrl+Shift**: starts a new instance as administrator.
  - **Ctrl**: switches to the app's next window.
  - **Alt**: opens the app's menu.
- **Win+T** and **Win+Shift+T**: move the keyboard round the app buttons.
- **Win+B**: moves the keyboard to the notification area.
- On the bar:
  - The arrows, Home and End move along the buttons without wrapping.
  - Enter or Space clicks the focused button.
  - Esc gives the keyboard back to the app that had it.
- The keys go to the bar on the screen of the app in front.
- DeckIsland takes these keys with a keyboard hook. Crest instead turns them off in Explorer and restarts Explorer; DeckIsland does neither.

Launch (Step 33): with Window animation on, a pin started from the bar, or a new window from a middle-click, grows out of its button. The first new window with a taskbar button that shows within 5 s is hidden, waits until it has drawn and holds its size (1 s at most), and its copy grows from the button onto it; a window that refuses transparency just appears.

## Step 18: shared floating panel

Each bar has one panel (`DockBarPanel`). Its placement and size rules come from Crest's `panelModel.ts` and `placeMenu`, with Crest's test values, and live in `DockReplacementPanels`.

- **Placement**: centred over the item that opened it, 8 DIP past the bar, and kept at least 8 DIP inside the screen's sides. It works with the bar at the top or the bottom.
- **Size**: each panel gets Crest's size for its content, then is lowered to fit the room beside the bar. Content that doesn't fit scrolls.
  - Folder: its name, then three to five icons per row.
  - Apps behind "…": the same grid without a name.
  - Hidden items: rows up to 480 DIP wide.
  - Tray, Quick Settings and the clock get their sizes with their panels in Steps 19–21.
- **Look**: a 16 DIP rounded surface with a border and a shadow, and plain system colours in high contrast.
- **Motion**: it grows and fades in from the bar's side and fades out when it closes. With Windows' animations off, it opens and closes at once.
- **Clicks**: a click on the item it is open over closes it. A click on another item swaps the content in place. A click anywhere else closes it.
- **Keyboard**: Esc closes it and gives the keyboard back to the app that had it. Opened with the keyboard, the panel takes keyboard focus.
- **Redraw**: when the bar is drawn again, its panel closes.

Window previews and the search panel keep their own windows, as in Crest.

## Step 19: system tray, progress and overlay icons

The tray uses ManagedShell (Apache-2.0), which the old Dock already used, and which Crest's own tray code is adapted from. While a new Dock bar shows the notification area, ManagedShell:

- holds the tray's `Shell_TrayWnd`, so it sees every icon apps add;
- passes every message on to Explorer, which keeps its icons;
- takes the icons back after Explorer restarts.

The rules for which icons stay on the bar come from Crest's `trayModel.ts` and `traywire.rs`, with Crest's test values. They live in `DockReplacementTray`.

- **On the bar**: the icons you keep, in your order, then the ^ button. The ^ button opens the other icons in the bar's shared panel, five to a row. Icons are two-thirds of the app icon size.
- **Remembered**: which icons stay on the bar, and the panel's order, are saved in `TrayShown` and `TrayHidden`. Each icon is saved by its GUID, or else by its program's path and number. Version folders in the path (for example `app-1.0.9175`) count as one, so an app update keeps your choice.
- **Clicks**: left, double, right and middle clicks reach the icon's app as from Windows' tray, with the box the icon is drawn in, so menus and flyouts open beside it. Resting on an icon for 400 ms tells its app, as Windows does. Enter on a focused icon is a left click.
- **Drag**:
  - Along the tray: the icon moves there.
  - Onto ^: it is hidden.
  - Into the panel: it goes to that cell.
  - From the panel onto the tray: it stays on the bar.
  - There is no insertion line yet.
- **Filtering**:
  - Repeated registrations of one icon are dropped.
  - Only one Windows Security icon is shown.
  - Windows' own volume, network and power icons are dropped, because the status item shows those.
- **Light bars**: a plain white glyph takes the bar's ink, so it stays readable on a light bar.
- **Updates**: changes reach the bars 250 ms after the last one, as Crest's `EMIT_MS`. They wait while you drag an icon or while the panel is open.

Progress and overlay icons follow Crest's `decorModel.ts`, in `DockReplacementDecor`. While the tray host runs, ManagedShell's task service is the taskbar's "taskband", so it receives the `ITaskbarList3` progress and overlay calls apps make.

- **Progress**: a button shows its first window's progress as a line as wide as the icon, in the running mark's place. A flashing app keeps its mark.
  - Green while running, yellow when paused, red after an error.
  - A third-wide segment moves to and fro when the app can't say how far it is. It stays still with Windows' animations off.
- **Overlay**: the overlay icon of the window in front, or else of the first window that has one, sits on the icon's corner.
- **Value only**: an app that sets a value without a state (Chrome's downloads) shows as running, as Windows does, until 5 seconds after its last report. ManagedShell's values run from 0 to 65535.
- **Explorer's copy, move and delete dialogs** (beyond Crest): they report only to Explorer's own taskbar from inside explorer.exe. While the bar runs, each dialog's progress bar is read through UI Automation once a second and shown on the Explorer button. A paused copy stays green.
- **Accessibility**: screen readers hear the progress and the overlay's text with the app's name.

Limits:

- Progress and overlays need the notification area on the bar, as in Crest.
- Explorer's own taskbar doesn't get them while DeckIsland's tray host runs.
- Crest also reads the badges Store apps send through Windows' notification database (`wpndatabase.db`). That isn't done.

## Step 20: status and Quick Settings

The rules come from Crest's `statusModel.ts` and `panelModel.ts`, with its test values, in `DockReplacementStatus`. The network, the volume and the battery are read every two seconds while a bar runs, and at once when Windows says the network changed (`App.DockStatus`).

- **Status item**: the network, the volume and the battery in one pill, 70 % of the bar's height, at the tray's icon size, 6 px apart (4 on Tiles, with no pill). A glyph with nothing to say is left out: no battery on a desktop PC, and none while the Battery widget is on the bar. Its name says all three for screen readers.
- **Glyphs**: Wi-Fi in four steps, off, on but unlinked, the cable, or offline; the speaker muted, low (under 34), mid (under 67) or high; the battery charging, full (90), high (60), medium (30), low, or red under 10 % away from the charger. A charging battery is green, Energy saver yellow.
- **Styles**: each glyph takes its own style from Settings → Dock: iPhone and Mac, Windows, Icons (Segoe Fluent) or Cells.
- **Quick Settings** (a click on the item), 400 wide (Crest's is 360; widened so the chips' names fit), in the bar's shared panel:
  - Wi-Fi and Bluetooth tiles, split as in Windows: the left part switches the radio, the chevron opens its page. A missing radio leaves its tile out.
  - The volume: the speaker mutes, the slider sets the level, the chevron lists the outputs to choose from, and the mixer button opens each app's volume.
  - The built-in screen's brightness, through WMI; left out where no screen answers.
  - Chips, three to a row: Energy saver, Airplane mode, Ethernet (only while a cable carries the internet), Microphone, Cast, Night light, Do not disturb, Accessibility, then Windows' own beyond Crest: Mobile hotspot, Live captions, Nearby sharing and Project.
  - A footer with what went wrong and More settings.
- **Pages**: Wi-Fi lists the networks in range, the connected one first; a click opens a row's Connect, or Disconnect for the one in use; a new secured network asks its password in the row, as Crest's. Refresh scans again. Bluetooth lists the paired devices, connected first; an audio device connects and disconnects from its row through its audio driver (KSPROPERTY_ONESHOT_RECONNECT / _DISCONNECT), as Windows' own; other devices open Bluetooth settings. Project and Accessibility (Magnifier, Narrator, Live captions, Sticky keys) are pages in the panel, beyond Crest. Buttons are pills, the accent for the action a row asks for, and the password field is a dark rounded box with the accent edge while typing. The mixer lists the output itself, then each app with a sound session, System sounds included. While the panel is open the status is read every 300 ms, so the volume follows the keys.

Limits:

- Night light and Nearby sharing switch through the per-user values Windows' Settings writes (night light's CloudStore blob, the CDP policy), which are undocumented and may change with Windows. Cast opens Windows' Cast page.
- Energy saver switches through powercfg's threshold; where Windows does not follow (it may not on the charger), its Settings page opens.
- The status is polled every two seconds rather than told by Windows' events.

## Step 21: clock, calendar and notices

- The clock writes the time over the date (weekday, day and month, short) in the system's culture, ticking at the minute or the second, in the width of the widest time and date of the year, as Crest's `BarClock`.
- A click opens Crest's clock panel, 560 wide: DeckIsland's notice history over the calendar, 514 tall. Where the screen leaves the notices less than 120, the calendar shows alone (`fitClock`).
- Notices: newest first, the app's icon (or its letter), name and short time ("Now", "5 min", the time, "Yesterday …", then the date), title and two lines of text. Hovering shows mute (the app's notices stay here only), hide (the app is no longer received) and delete; Clear all and the settings gear are in the header. Opening the panel marks them seen.
- Calendar: Crest's month (212 wide, a dot per calendar, today in the accent, the picked day shaded), from last month to two ahead, and the agenda of the picked day and the next six busy days, with Join for meeting links. Without a connected calendar, the month still shows, with Add calendar.
- DeckIsland differences: the calendars are DeckIsland's own (Settings → Connections), with its local events; 12-hour or 24-hour time follows Windows, not a setting of the bar. The newest 100 notices are drawn.

## Step 22: weather

- The bar's weather item is Crest's temperature face: the condition's icon and the temperature. Its other faces (icon, condition, hours, details, next days, sun) come with the Weather widget, Step 28.
- At the user's request the panel follows the island's expanded weather page instead of Crest's 640 × 284 one: 760 × 340, the island's animated sky and icon on the left card with feels like, humidity, wind and precipitation, the next eight hours at the top right and the island's day rows under them. Before that, as Crest's: now over a sky like it (the place, the icon and temperature, the condition, feels-like and today's range, wind with its arrow, humidity, today's rain, sunrise and sunset), the next eight hours, and seven days with each day's low to high on the week's scale, coloured from cold to heat, and the rain.
- DeckIsland differences: the readings, place and units are DeckIsland's own (Settings → Weather); the place opens those settings, as Crest's bar does. Crest's rain map is the notch's only and is left out.

## Step 23: Windows buttons

- All 16 of Crest's Windows buttons work. Search, Task view, Windows widgets, input language and the notification centre press Windows' own shortcuts (Win+S, Win+Tab, Win+W, Win+Space, Win+N), as Crest does. The On-Screen Keyboard starts osk.exe. Show desktop is Crest's narrow sliver.
- Buttons that show Windows' state read it when they appear and when the pointer comes over them, at most every 2 s, as Crest's do. The input language reads every second, privacy every 2 s and the Recycle Bin every 5 s while on the bar. The hotspot reads every minute while it is on.
- The Recycle Bin opens Crest's 340 × 272 confirmation. Recently opened and Eject open menus over the button. Eject never ejects at a single click, and it reports the result over the button.
- DeckIsland differences: Do Not Disturb switches itself where Crest opens its settings, matching the Quick Settings chip. Recently opened lists the Recent folder's shortcuts by name, without icons. The input language shows the input method only by language, without reading the IME's own name.

## Step 24: widget gallery

- Settings → Dock → Widgets is Crest's Widgets page. The search box comes first, with its glow switch. Every widget follows in Crest's order, with Add (choose left, centre or right) or Remove, and its versions as a radio group of cards. Windows' buttons come last. Picking saves at once; the arrow keys move and pick, and Home and End jump to the ends.
- DeckIsland differences: a search above the list filters by widget and version names. The cards show the widget's icon on the bar's surface; each version's real face replaces it when that widget is built (Steps 25-31). Two time zones joins the clock's versions with World time (Step 27).
- The clock's and the date's right-click menus offer Open Weather first, as Crest's WidgetMenu does. The other widgets with menu rows of their own get them with their widgets.

## Step 25: hardware and system widgets

- **Hardware:** dials (CPU, memory, GPU), bars, the CPU's last 30 s as a line, and the network's download and upload as a line. Values turn yellow from 70 % and red from 90 %, and the network from 10 and 50 MB/s.
- **Disk:** the system drive, all drives (internal first) or the fullest. Each shows its letter and free space over a usage bar, red under 10 % free.
- **Top apps:** three slots, each the app's icon and its CPU share or memory.
- **Battery:** ring, cells, gauge, dots or classic, with the percentage (classic only with Battery percentage on) and a bolt while charging. It turns red at 20 % or less and yellow in Energy saver.
- **Temperatures:** the CPU's and the GPU's last 10 minutes as a line (a point every 15 s, kept while the widget is on a bar), with each temperature now.
- **Device batteries:** the lowest device with its icon and percentage, or up to four as rings, red at 20 % or less.
- The readings are DeckIsland's own system sampler and device batteries, read only while one of these widgets is on a bar. With nothing to show, a widget draws its icon dimmed, as Crest's does.
- DeckIsland differences: Temperatures' Fans version shows its dimmed icon, because DeckIsland reads no fan speeds. Device batteries lists every device DeckIsland reads (Bluetooth, HID, controllers) except phones. The gallery's cards still show icons, not live faces.

## Step 26: AI and media widgets

- **AI usage:** a ring per app, the island's own quota rings (nested for several limits, the app's colour and letter), dimmed when the reading is from a previous run.
- **Song title:** the scrolling line (text), the play key over the title and artist (play), the cover with previous, play and next keys (cover), the disc's ring of what has played (disc), and the scrolling caption over its progress line with next (track). Each version keeps its width whatever the song, and a click lands on the key under the pointer.
- **Equalizer:** four bars moving with the song's sound, DeckIsland's own meter, at 30 frames a second while it plays; still with reduced motion.
- **Microphone:** the microphone alone, or with the sound beside it; a click mutes the one under the pointer.
- The song, the sound and the usage are read only while one of these widgets is on a bar. With nothing to show, a widget draws its icon dimmed.
- DeckIsland differences: a click on the text version or away from a key does nothing yet; the glyphs swap without Crest's spring; the gallery's cards still show icons.

## Step 27: time widgets

- **Clock:** besides the digital clock, Analog (a dial with four marks), Two time zones (the time here over the first world clock's difference and time; offered once Settings → Clock has a city), Flip (four cards with a seam), Segment (seven segments with their unlit ghosts) and Time and weather. A click on any version opens the clock panel.
- **Time progress:** the day, the month or the year by name and the percent gone, over a bar. It never rounds up to 100 % before the end.
- **Date:** the weekday over the date (full), a calendar sheet with the month in red over the day (sheet), or this week from the language's first day with today on a tile and the weather now (week).
- **World time:** the first city's time with its name and difference (world), or up to three cities each with a small dial (cities). The cities are Settings → Clock's world clocks; without one it shows its icon dimmed.
- **Timer and Stopwatch:** the island Timers module session (Pomodoro, Countdown, Stopwatch). The bar draws Crest-style faces (icon + time; stopwatch adds a flag and lap count; Timer ring empties counter-clockwise). A click on Stopwatch starts or pauses that session; a click on Timer opens the Timers page on Countdown. The stopwatch menu has Lap, Reset and Show laps. Paused sessions stay on the bar (dimmed) and as the island's paused chip.
- Every face is as wide as the widest it can write and ticks with the minute (the timer and stopwatch with the second) only while on a bar.
- DeckIsland differences: the flip cards change without Crest's turn; only one Timers mode runs at a time (Crest can run a timer and a stopwatch together); the gallery's cards still show icons.

## Step 28: productivity widgets

- **Weather:** besides the temperature, Icon, Condition (temperature over the words), the next three hours, High and low (beyond Crest, added in Step 33: the icon, the temperature now and today's high and low under it), Details (today's low to high, the wind and the chance of rain), Next days (now, then the next three days' highs) and Sunrise and sunset (the sun on its arc, the next of the two brighter). A version with nothing to draw yet shows the temperature. A click still opens the weather panel.
- **Next event:** the next timed event's time and title behind a dot in its calendar's colour, from DeckIsland's calendars and planner. A click opens the planner on today's events.
- **Next to-do:** the planner's next open task behind a green ring filled by today's share done, or "All done". A click opens the planner on it.
- **Note preview:** the first line of today's planner note (else the latest) behind a yellow pencil. A click opens the note.
- **Keep awake:** the cup while on, with the time left in its Time left version. A click turns it on until turned off, or off; its menu offers 30 min, 1 h, 2 h, Until turned off and Off.
- DeckIsland differences: to-dos have no projects, so the ring counts today's list (open tasks and those done today). Notes are the planner's day notes. A click on the to-do's ring opens it rather than checking it off. The gallery's cards still show icons.

## Step 29: activity widgets

- **Downloads:** while files are still coming into the Downloads folder (a browser's .crdownload, .part, .partial, .download or .opdownload names), a download icon with their size so far and speed, the count first for several; the names in its label. A click opens the Downloads folder.
- **Unread:** the picked apps' notices DeckIsland has not shown yet, as one icon with the total (Badge) or each app with its own pill (Each app), 99+ past 99. A click opens the app under the pointer, or the one with the most waiting; its menu opens each app or Windows' notification centre.
- **Screen Time:** today's total behind the hourglass, with the first three apps' icons (Apps) or the 24 hours as bars, the hour now full (Hourly). DeckIsland counts Screen Time while the widget is on a bar.
- **Day timeline:** the whole day or from 2 hours ago to 6 ahead: daylight at the Weather's place, Screen Time per hour, the calendar's timed events in their colours, and a red line at the time now.
- **Wallpaper:** the desktop's picture, or with previous and next keys that step Windows' slideshow; its menu has Next and Previous wallpaper. Without a slideshow, or a click on the picture, it opens Windows' Background settings.
- DeckIsland differences: Downloads reads the folder's partial files, not each browser's own list, so downloads saved elsewhere are not seen. Unread counts DeckIsland's own unviewed notices, not Windows' notification centre. The timeline shows no focus rounds (the Timers module keeps no log the bar can read). The gallery's cards still show icons.

## Step 30: GitHub (Discord, LeetCode and Script left out by request)

- **Today:** a square in today's shade of GitHub's green and the day's contribution count, from the login's public contributions page, read once an hour.
- **Overview:** the stars, open pull requests and open issues of the repository picked, or of all the login's own (the first 100), from GitHub's public API every 5 minutes.
- Settings → Dock → Widgets → GitHub holds the username and the overview's repository (a pasted github.com address works). Without a username the widget shows its icon dimmed and a click opens those settings; with one, a click opens the profile (or the repository).
- Its two version cards on the Widgets page show a sample face (7 today; 1.2k stars, 3 pull requests, 18 issues), and the Overview draws GitHub's own star, pull request and issue glyphs.
- DeckIsland differences: no token, so the page and the public API's hourly limit are all it uses. A page or API that can't be read leaves the icon dimmed, with the reason in its label. The page is parsed with DeckIsland's own code.

## Step 31: Exchange rate (Crypto, Revenue and Cloudflare left out by request)

- One unit's rate over its pair ("1.1835" over "GBP/EUR"), with five significant figures and as wide as its widest figures, so a new rate moves nothing.
- The pair is the island's Converter's (its two currencies, else the base currency and USD), and the rates are DeckIsland's own, read once a day and again when the base changes. A click opens the Converter, where the pair is chosen.
- Settings → Dock → Widgets shows its face with a sample under the widget, as Crest's page does.
- DeckIsland differences: the rates come from DeckIsland's existing source (daily), not Crest's. Without rates yet the widget shows its icon dimmed.

## Step 32: Tool buttons

- 13 of Crest's tools open an island page: Overview (Widgets), Now Playing (Music), To-dos (Calendar), Clipboard, Converter, AI Usage, Hardware (Monitor), Vault, Code scratchpad, Terminal, Notices, Capture and Colour.
- A button shows on the bar, and Settings → Dock → Items → Add tool and the bar's search offer it, only while its island page is switched on, as Crest needs the tool switched on in its notch. Switching a page off hides its button at once.
- A click opens the island on the tool's page. While the island is open on another page it switches to that page; while it shows that page, the click closes it.
- DeckIsland differences: the tool opens in the island, not in a panel anchored over the bar. The 17 Crest tools DeckIsland has no page for are not offered: Notes, Shelf, Ask, Portfolio, Water, Launcher, Recorder, Camera, Habits, Clocks, Prompter, Agents, Calc, Wallpapers, Translate, Files and Find on screen. A saved button for one of them stays hidden.

## Step 33: Parity review fixes

**Validation on 2026-12-17: two blockers found and fixed; signed off by the user the same day.** The standalone Dock preview crashed because the bar cast its WPF Application to DeckIsland.App; it now draws sample faces without it and stays up. Live glass sampled a generated scene; the live window now captures the real desktop behind the bar (monitor-local, at the glass frame rate, the bar itself excluded from capture) and falls back to no glass until a frame arrives. Checked: the four shapes render at Crest's geometry (Docked 1200 wide at the edge, Floating and Tiles 4 px in, Capsule centred), a layered window moved over a red then blue backdrop is sampled as red then blue, and all 456 Dock checks pass. Live glass is captured off the UI thread, never slower than 30 fps while the picture behind the bar changes (a deliberate step above Crest's 10 fps default, confirmed smooth and light by the user), and about 4 looks a second with no redraw while it is still. Compared with Crest's own bar (same default items, Floating, Docked, Capsule, Tiles): geometry, spacing, pill shapes, the tray chevron and the tile surfaces match; the differences are DeckIsland's "D" menu button (branding) and, in the standalone preview only, a pill drawn round sample widgets such as the clock (the live clock is plain, as Crest's). Widget faces compared with Crest's Widgets page, version by version (rendered from both): matching, apart from fixes made here (the CPU line no longer repeats its figure, the Network line carries the C, M and G readings, Temperatures marks each reading with its letter, the sample low-space drive is red) and known differences: Screen Time uses a stopwatch icon and "4 h 45 min" where Crest uses an hourglass and "3h 05m", Top apps uses a list icon where Crest uses a window icon, Bluetooth's lowest battery goes red under 20%, and coloured weather icons are DeckIsland's own. Panels compared with Crest's (the clock's Notices and Calendar, Weather, Quick Settings, opened on the live bar and in Crest's browser demo): same structure, sizes and placement; the panel now takes the bar's colour (black on the Island background, as Crest's) in place of a fixed grey. Known differences, left as they were validated in Steps 20-22: Quick Settings draws its volume and brightness as a track with a thumb where Crest draws filled pills with the value beside them; Crest's toggles say "On" or "Off" and DeckIsland's do not; DeckIsland offers more toggles (Mobile hotspot, Live captions, Nearby sharing, Project). Crest's demo had no weather place, calendar or notices to compare the panels' contents. Context menus compared with Crest (Step 33 item 1): the D / empty-space menu, Start (Win+X), app and folder menus, tray (native), Keep awake / Unread / Wallpaper, and clock/date → Open Weather already matched. Filled: Song title → Open Now Playing; Next to-do → Done; Recycle Bin → Open / Empty Recycle Bin; Mobile hotspot → Hotspot settings then the D menu; Stopwatch → Lap / Reset / Show laps (same Timers module session as the island). Checked by the user: Add widget… opens the Widgets page and a folder's menu says Rename, as Crest's. Move to folder shows on every pinned app, folders or not, as Crest's (its list ends with New folder); DeckIsland draws it as a submenu where Crest replaces the menu with a second one, kept at the user's request. Still open after menus: overflow, accessibility and localization.

- **Version cards:** every built widget's cards on Settings → Dock → Widgets draw the version's face with sample readings, as Crest's page does. Clock and date faces use the time now, Wallpaper your desktop picture, AI rings your cached quotas. Still icons: Temperatures → Fans (no fan readings), Timer and Stopwatch (the Timers module's own view).
- **Launch animation:** see Step 17.
- **Motion:** a flip-clock card turns down when its digit changes; the Now Playing play key springs as it swaps. Both stay still with Windows' animations off.
- Left out at the user's request: Discord, LeetCode today, Script parts, Crypto, Revenue and Cloudflare, and Temperatures' Fans version (Temperatures now has one look).
- Cards matched to Crest's Widgets page: Timer (orange 18:44, or its ring), Stopwatch (12:34 with two laps), Disk (C: 214 GB, D: 140 GB low in red, E: 31 GB, each as wide as "888 MB"), Keep awake (1:05 left) and the Search box.

### Settings sections compared (Step 33 item 2)

Read from both codes: Crest's `TaskbarSettings.tsx`, `WidgetsPage.tsx` and `WidgetRows.tsx`, and DeckIsland's `SettingsDock*.cs`. Checked side by side on screen on 2026-12-17 (Crest's settings demo against DeckIsland's pages): the rows, their order and their dependencies match on all five pages. Fixed then: nine version names now read as Crest's (Title line, Cover and controls, CPU line, Network line, Segment display, Icon and conditions, Needle, Each app on its own, Whole day). Different on screen: General has DeckIsland's descriptions under Show on all displays, Show apps on, Clock on every taskbar and Show flashing on apps, where Crest has none, and its Animate switching panels switch; Items draws an item's switches under its name where Crest draws them at the row's end, and Start's icon there is a plain mark where Crest's is the Windows logo; Widgets shows an icon before each widget's name and has no Equalizer (left out at your request); Search or open says "Apps, files, sums and settings" (no AI). Crest's demo hides the Glass row, as it does where live glass cannot run, so the glass rows were not compared on screen.

- **Same:** every setting of General, Items, Apps and windows and Appearance is there, in Crest's order and with its dependencies: Always hide, Hide and show and the active-screen switch only with Auto-hide; Show apps on and Clock on every taskbar only with all displays; Keep room only off Docked; the island tool bar switch only with Liquid Glass +; the Capsule note on Items.
- **DeckIsland extras (kept):** Restore defaults on General; Import from the previous Dock on Items; a Remove button on each Items row; a search over the Widgets page; Wallpaper's Pixabay key and collection, GitHub's username and repository.
- **Missing in DeckIsland:**
  - General: added, as Crest's, read as the page opens: a screen where the bar cannot slide away (auto-hide on), a bar that asked Windows for its strip and got none, and Windows keys the bar could not take. Crest's other key states (Explorer restarting, keys partly taken, held until sign-in) come from its way of taking the keys, which DeckIsland's keyboard hook does not share.
  - Items: added, as Crest's: each item's own switches beside its name (the clock's Seconds, System load's CPU, RAM, GPU and NET, Song title's Lyrics and Endless scrolling), the same switches as the Widgets page, and under it what the widget needs to show anything, or "Off in the island" for a tool whose page is off.
  - Widgets: added, as Crest's: the "needs" hint under a widget's name (GitHub without a username, World time without a city, Unread without an app; Crest's Calendar and AI usage hints are left out, since DeckIsland's next event also reads the planner and its AI rings hide themselves), and Downloads' two previews, during a download and with none. (Readings' four switches were added: CPU, RAM and GPU on and NET off by default, the last one on cannot be turned off; NET adds download and upload before the dials. They are the Dock's own, not shared with the island as Crest shares them with its notch, and the Bars version does not show NET.) (Song title's two switches were added: Lyrics, for the text version only, sings the island's current lyric line while a song plays, starting with the next song; Endless scrolling, off by default as Crest's, so the title scrolls three times and rests at its start. The line is read once a second.)
  - Appearance: Crest hides the Glass row where live glass cannot run; DeckIsland keeps it and draws plain Glass there. (The refraction, frost and rim light sliders now show with either glass, as Crest's: see Appearance modes below.)
- **Fixed:** General ends with Crest's line "Volume, network, battery and notifications are on Win+A and Win+N"; the clock's switch reads "Seconds" and shows only for the digital version, the one that draws them; Height and Icon size move by 2 px.
- **Small differences:** Icon size is not capped by the height on the page (the bar caps it when drawing); Transparency shows the slider's value (Crest: how much of the screen shows through); the Glass note says "up to 30 times a second" (Crest: the frame-rate setting); Import from Windows confirms in a dialog (Crest: a second click within 3 s).

### Appearance modes compared (Step 33 item 3)

Read from both codes: Crest's `look.ts`, `itemLook.ts`, `BarGlass.tsx` and `themes.ts`, and DeckIsland's `DockReplacementAppearance`, `DockReplacementBar` and `DockReplacementSurface`. Checked on screen on 2026-12-17, the live bar against Crest's taskbar demo: Crest's default look (Floating, Island, Dot, Windows), Capsule, Tiles on Theme (each item its own tile, the status glyphs in one), the marks measured on a 125 % screen (Dot 3 × 3, Large dot 6 × 6, Line 8 × 3), and the six Start icons (DeckIsland's D in Crest's mark's place). No difference found. Not checked on screen: Transparency, Glass and Liquid Glass + (the bar is left out of screen captures while glass is on, and Crest's demo has no glass), and the app-in-front mark.

- **Same:**
  - The corners: Docked square, Floating and Tiles 12, Capsule round. Under Liquid Glass +, Floating and Capsule are pills and tiles 0.45 of the height round.
  - The Island background is black with white ink; Theme takes the theme's surface and text. Liquid Glass + is always black and white.
  - Without glass, the surface is 1 - transparency. High contrast, or Windows' transparency off, keeps it opaque in system colours.
  - The open-app marks match Crest's three sizes: Dot 3 x 3 (16 x 3 in front), Large dot 6 x 6 (18 x 4), Line 8 x 3 (16 x 3).
  - The six Start icons, with DeckIsland's mark in Crest's place.
- **Different:**
  - **Fixed at the user's request:** plain Glass now reads Refraction, Frost and Rim light, as Crest's does: its edge bends (6 px at 100 %, where Liquid Glass + bends 14), Frost sets its blur and Rim light its edge. The sliders show with either glass. At the defaults (Frost 0) plain Glass is now clear in the middle, as Crest's; raise Frost for the old full blur.
  - **Frames per second does nothing:** the live bar runs at 30 fps whatever it says (the user's choice in Step 33), and about 4 a second while the picture is still.
  - **Glass veil:** DeckIsland's plain Glass goes from 0.80 to 0.52 opaque with the transparency; Crest's goes from the theme's veil (0.78 on dark themes) to a clearest veil the theme works out to keep its text readable.
  - Where Liquid Glass + cannot run, DeckIsland draws plain Glass; Crest hides the Glass row there.

### Animations compared (Step 33 item 4)

Read from both codes: Crest's `design/motion.ts`, `autoHide.ts`, `window/Item.tsx`, `window/BarPanel.tsx`, `window/TaskbarWindow.tsx` and `genie/motion.rs`, and DeckIsland's `DockReplacementMotion`, `DockReplacementBar.Motion`, `DockBarPanel` and `DockReplacementWindow.AutoHide`. Crest animates with springs; DeckIsland with timed WPF eases. Not timed side by side on screen (the browser pane runs Crest's demo at about 30 fps, too coarse for 0.24-0.42 s springs); closed on the user's checks on the live bar: the attention pulse, the press, the lift, magnification, the auto-hide slide and the panels' opening, closing and switching. Crest's demo panel was seen to grow about 2 % past its size and settle within a third of a second, as DeckIsland's spring does.

- **Same:** magnification's curve (1.5x under the pointer, about 1.33 one place away, 1 from two and a half places, grown from the bar's edge); the 300 ms wait before the bar slides away and its 2 px edge strip; the 400 ms rest before previews; the half-second hold that makes a folder; the genie's 420 ms; Windows' "Animation effects" off turns every animation off.
- **Different:**
  - **Fixed at the user's request, checked by the user on the live bar:** an app asking for attention pulses three times and then stays lit, as Crest's (DeckIsland still pulses a glow behind the icon where Crest pulses its mark); a pressed app icon shrinks to 94 % in 140 ms; with Magnification off, the icon under the pointer lifts 2 px off the edge.
  - **Magnification:** now as Crest's: each icon follows its size through a spring that keeps its speed (0.24 s, bounce 0.12), stepped on the screen's frames only while an icon moves, and springs back when the pointer leaves. Added at the user's request, beyond Crest: Magnify size (120–200 %, default 150 % as Crest's), Magnify reach (1–4 icons on each side, default 2) and Magnify feel (Snappy as Crest's, Smooth, Bouncy), under Appearance while Magnification is on.
  - **Auto-hide slide:** now as Crest's: a spring (0.24 s, bounce 0.12), kept from passing below hidden. Its bounce is about 0.3 % (0.1 px on a 45 px bar), unseen as in Crest; kept so at the user's choice.
  - **Panels:** now springs as Crest's: the growth from 96 % on opening (0.42 s, bounce 0.24), the close fading and shrinking back (0.32 s, bounce 0.04), and a switch between Quick Settings pages (0.36 s, bounce 0.14). Still different: the fade in on opening is 180 ms; a switch to another item's panel morphs as Crest's: the content fades out, the empty box slides and takes the new size (0.36 s, bounce 0.14), the new content fades in. The box moves in a still window of its own, handed over from and to the panels where they stand, since a moving WPF popup window shook. "Animate switching panels" under General turns it off; off, the open panel goes at once and the new one opens as from closed.
  - **Genie:** a restore now springs out of the button (bounce 0.12) within the same 420 ms, held at the window's own size rather than passing it; a minimize keeps its steady pull.
  - **Reorder:** now as Crest's: the apps spring to their places (0.24 s, bounce 0.12).

### Overflow and fitting compared (Step 33 item 5)

Read from both codes: Crest's `fit.ts` (`fitBar`, `splitApps`) and `model.ts`, and DeckIsland's `DockReplacementFit` and `DockReplacementBar.Fit`. Checked on screen by the user in Step 8.

- **Same, rule for rule:** titled buttons while they fit ("When full" and "Never"), then full size, then narrow (the icon at 5/6 plus 10), then the last apps behind "…"; the app in front and those asking for attention keep the last places shown; when even one app and "…" do not fit, the tray's kept icons go behind ^ first, then the side widgets with the least room to the bar's end, then the centre's last first, never the clock, with the ⋯ button in the first hidden one's place; nothing makes room enough, only as much hides as pays; coming back takes 24 px more than going (FIT_MARGIN), so nothing flickers. The room is the bar's width less its gaps and 8 px of padding, as Crest's.
- **No differences found.** Validated by the user in Step 8.

### Accessibility and localization compared (Step 33 item 6)

Read from DeckIsland's `DockReplacementBar*` against Crest's keyboard and menu rules. Not checked with a screen reader or in Chinese on screen.

- **Same:** the arrows, Home and End move along the bar without wrapping; Enter or Space clicks; Esc gives the keyboard back; Win+number, Win+T and Win+B (Step 17). Every bar button carries its name for screen readers, and progress and overlays are read with the app's name (Step 19). High contrast draws the bar opaque in system colours; Windows' "Animation effects" off stops every animation. The bar's words come in Chinese and English.
- **Fixed, checked by the user on the live bar:** Shift+F10 or the Menu key opens the focused item's menu, as Crest's (before, only a right click did); the bar's tooltip when glass is not available is now translated.
- **Checked on 2026-12-17:** every bar button's UI Automation name, in English and Chinese (the clock follows Windows' format); the bar drawn in Chinese, with no label cut or overlapping. Fixed: a change of language left the bars in the old one until DeckIsland restarted; they are now drawn again. The AI usage rows keep fixed label and percentage widths, and the clock, readings and media times use tabular figures.
- **Checked by the user on 2026-12-17:** Narrator walking the bar and its panels, contrast in several themes, and Transparency, Glass and Liquid Glass + by eye.

### Auto-hide and the bar's strip (fixed, checked by the user on the live bar)

- Windows sends "taskbar recreated" about 1.5 s after the Dock hides its taskbar. The bar took it for a lost registration, registering again failed, and it marked itself unregistered while its strip stayed: Auto-hide could not give the room back and Settings warned falsely. A failed registration now counts as still registered.
- After Auto-hide was turned off, the strip asked for again was never kept. The cause: the Tray widget's host (ManagedShell, as RetroBar's) puts a Shell_TrayWnd in DeckIsland's process, and the bars' AppBar requests reach that window rather than Explorer's once it exists. Turning Auto-hide off now opens the bars again with the tray host suspended (ManagedShell's TrayService Suspend and Resume), so Explorer's Shell_TrayWnd is the first one while the new bars register, and they get their strip; the bars flicker once.
- Settings' reserve warning reads the screen's work area rather than the bar's own record.

### Windows' search panel (added, not yet checked on the live bar)

As Crest's taskbar/search.rs: Windows' search panel (SearchHost's window) reaches into the bar's strip, so a bar it covers steps aside 80 ms after it shows, Auto-hide on or off and the pointer included, and comes back at once when it goes. Start, the same window on recent builds, is told apart by Windows' launcher state and keeps the bar up. Heard from window events (shown, uncloaked, hidden, cloaked), so nothing is polled while the panel is closed.

### A second screen's Windows taskbar keeping its strip (fixed, beyond Crest)

Explorer's taskbars on other screens read auto-hide only when they are made. With auto-hide off before the Dock turned it on, the hidden taskbar on a second screen kept its 48 px, so that screen lost the bar's strip and 48 px more. When the Dock turns auto-hide on and there is a second screen's taskbar, it now restarts Explorer once, before any bar opens: the taskbar and desktop blink, and open File Explorer windows close. Measured on the user's two screens: 92 px kept before, the bar's own strip after. Explorer is asked to exit (its tray's Exit Explorer command) rather than killed: it saves auto-hide only on a clean exit, so a killed Explorer came back with auto-hide off and both screens kept Windows' strip (seen on 2026-12-17; checked again after the change: 1142 and 1034 px, the bars' strips only). It is killed only if it has not exited after 5 s.

### File Explorer windows (fixed, checked by the user on the live bar)

Right-click → File Explorer, middle click and the other "new window" paths launched File Explorer's pinned shortcut, which opens no new window. File Explorer is now started as explorer.exe, which always opens one.

## Step 35: The previous Dock removed

- **Turn on the dock** now runs this Dock; the "Use the new Dock" switch and the "Current Dock settings" pages are gone.
- Removed: the previous Dock's window and its widgets, popups, widget picker, app switcher, search and keyboard hook, and its automations (meeting mode, AI and health alerts, sunset dark mode).
- Kept: the previous Dock's settings file, read only by Settings → Dock → Items → Import from the previous Dock; the screen time summary's quiet hours and sound, which it held; and what this Dock shared with it (the Start menu's apps, the weather picture, the tray's icon filter and clicks), moved to DockShared.
- Ctrl+Alt+Shift+Q, the taskbar watchdog and restoring the Windows taskbar on exit or crash are unchanged.
