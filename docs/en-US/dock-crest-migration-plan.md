# DeckIsland Dock — Complete Crest Taskbar Migration

> **Status:** Steps 1–5 are completed and validated by you. Step 6 is validated; the widget gallery and widget-specific settings are tracked across Steps 24–31. Steps 7 and 8 are validated. Steps 9–32 are completed and validated by you (Step 30: GitHub only; Step 31: Exchange rate only). Step 33 (version card faces, launch animation, motion gaps) was reviewed and remains open after a Dock preview crash and a live glass discrepancy. Step 34 is skipped at your request. Step 35 is implemented and waiting for your validation.

## 1. Objective

Replace the existing DeckIsland Dock with a native C#/WPF implementation that matches the agreed visual and functional scope of the taskbar from [Crest](https://github.com/andrealo20/crest).

The local Crest project at `C:\Personal\crest` will be the primary reference throughout implementation.

| Area | Decision |
|---|---|
| Reference | Actual Crest taskbar implementation |
| Technology | Native C#, WPF, Win32 and Windows graphics APIs |
| Branding | DeckIsland |
| Design | Crest taskbar design |
| Default settings | Exact Crest defaults |
| Customization | Complete Crest customization capabilities |
| Widgets | Crest widgets and variants in the agreed scope for Steps 24–31 |
| Settings location | Settings → Dock → DeckIsland Dock |
| Existing configuration | Optional import of compatible pins and profiles |
| Existing implementation | Replaced after successful validation |
| Development workflow | One implementation step at a time |
| Visual validation | Direct comparison against Crest |
| Approval | Your explicit validation after every step |

The screenshots are illustrative examples only. They do not determine the default layout, dimensions, widget selection, colors, appearance or implementation priorities.

## 2. Reference and implementation rules

### Source of truth

For every feature, inspect the corresponding Crest implementation before developing its DeckIsland equivalent.

| Reference | Responsibility |
|---|---|
| [Taskbar frontend](C:/Personal/crest/src/features/taskbar) | Components, rendering and interactions |
| [Taskbar backend](C:/Personal/crest/src-tauri/src/taskbar) | Windows integration and native behavior |
| [Settings model](C:/Personal/crest/src/features/taskbar/model.ts) | Defaults, configuration and available options |
| [Settings interface](C:/Personal/crest/src/features/taskbar/TaskbarSettings.tsx) | Settings organization and interactions |
| [Widget definitions](C:/Personal/crest/src/features/taskbar/widgets.ts) | Widget availability and behavior |
| [Taskbar window](C:/Personal/crest/src/features/taskbar/window/TaskbarWindow.tsx) | Main taskbar composition |
| [Layout calculations](C:/Personal/crest/src/features/taskbar/fit.ts) | Responsive sizing and overflow |
| [Panel calculations](C:/Personal/crest/src/features/taskbar/panelModel.ts) | Panel sizing and positioning |
| [Feature documentation](C:/Personal/crest/docs/features.md) | Expected user-facing behavior |

Use the local Crest 1.4.4 implementation as the initial baseline. Record the baseline during the first implementation step so future upstream changes do not silently change the migration requirements.

### Implementation principles

- Independently implement the functionality in native C#/WPF.
- Preserve DeckIsland branding.
- Match Crest's design measurements, behavior, interactions and defaults.
- Reuse compatible DeckIsland services and native integrations.
- Preserve the existing island and its independent functionality.
- Avoid introducing React, Tauri or WebView2 for taskbar rendering.
- Keep existing Apache-2.0 licensing and avoid directly incorporating Crest's GPL-3.0-only code or bundled assets.
- Keep all features within the migration scope until implemented or explicitly accepted by you as a documented limitation.
- Do not introduce additional design changes without discussing them first.

## 3. Default taskbar configuration

The initial configuration will follow Crest's actual settings model.

| Setting | Default |
|---|---|
| Taskbar enabled | Off |
| Position | Bottom |
| Shape | Floating |
| Height | 44 |
| Icon size | 24 |
| Widget size | 100% |
| Auto-hide | Off |
| Always hide | Off |
| Auto-hide animation | Slide |
| Window animation | Off |
| Magnification | On |
| Background | Closed island background |
| Transparency | 0% |
| Glass | Off |
| Keep room for the bar | Off |
| Start icon | Windows |
| Running indicator | Dot |
| Application grouping | Always combine |
| Window count | Off |
| Application flashing | On |
| Middle-click | New instance |
| End task | Off |
| Battery percentage | On |
| Clock date | On |
| Clock seconds | Off |
| All monitors | On |
| Applications per monitor | Own monitor |
| Windows keyboard shortcuts | Off |
| All virtual desktops | Off |

### Default item placement

| Left | Center | Right |
|---|---|---|
| Empty | Start | Weather |
| | Applications | Notification area |
| | | Status |
| | | Clock |
| | | DeckIsland menu |

All other widgets and buttons can be added, removed, configured and repositioned through the settings, following Crest's rules.

There will be no additional screenshot preset.

---

# 4. Implementation roadmap

## Phase 1 — Discovery and foundation

### Step 1 — Complete Crest taskbar inventory

- [x] Inspect all Crest taskbar frontend and backend modules.
- [x] Inspect the actual settings pages.
- [x] Inventory every available setting and default value.
- [x] Inventory all widgets and their variants.
- [x] Inventory all Windows buttons.
- [x] Inventory all taskbar-accessible tools.
- [x] Document keyboard shortcuts, context menus and interaction rules.
- [x] Compare each feature against DeckIsland's current implementation.
- [x] Identify reusable, replaceable and missing components.
- [x] Establish a tracked parity checklist.
- [x] Establish a way to run and inspect Crest safely during development.

**Your validation**

Review the complete inventory and migration coverage before implementation begins.

### Step 2 — Create the new Dock foundation

- [x] Introduce the replacement taskbar architecture.
- [x] Separate window lifecycle, rendering, settings and Windows integration.
- [x] Create the versioned taskbar settings model.
- [x] Implement Crest's default configuration.
- [x] Preserve the existing configuration for optional import.
- [x] Create an isolated development preview.
- [x] Ensure only one implementation can control the Windows taskbar.
- [x] Preserve existing taskbar recovery mechanisms.

**Your validation**

Confirm the replacement preview launches independently and the current island and Windows taskbar remain unaffected.

### Step 3 — Implement the main taskbar layout

- [x] Reproduce Crest's taskbar window structure.
- [x] Implement physical left, center and right zones.
- [x] Implement precise measurements and padding.
- [x] Implement item spacing and alignment.
- [x] Implement centered application placement.
- [x] Implement default item composition.
- [x] Support monitor-relative positioning.
- [x] Support Windows DPI scaling.

**Your validation**

Compare DeckIsland against Crest using the same default configuration and display scaling.

### Step 4 — Implement all taskbar shapes

- [x] Docked.
- [x] Floating.
- [x] Capsule.
- [x] Tiles.
- [x] Top and bottom positioning.
- [x] Height adjustment.
- [x] Icon size adjustment.
- [x] Widget size adjustment.
- [x] Shape-specific spacing.
- [x] Shape-specific corner behavior.
- [x] Shape-specific hit testing.
- [x] Dynamic Capsule width.

**Your validation**

Compare each shape individually with its Crest equivalent.

### Step 5 — Implement appearance and glass

- [x] Background selection.
- [x] Transparency.
- [x] Theme integration.
- [x] Standard Glass.
- [x] Liquid Glass +.
- [x] Refraction and adaptive shading.
- [x] Border highlights.
- [x] Taskbar and widget surfaces.
- [x] Active, hover and pressed states.
- [x] Running-application markers.
- [x] Start icon variants.
- [x] Accessibility fallbacks.
- [x] Graphics capability detection.

**Your validation**

Compare each appearance mode against Crest on the same desktop background and application windows.

---

## Phase 2 — Settings and customization

### Step 6 — Rebuild Settings → Dock

Reproduce Crest's taskbar settings organization within the existing DeckIsland settings window.

```text
Settings
└── Dock
    ├── DeckIsland Dock
    ├── General
    ├── Items
    ├── Widgets
    ├── Apps and windows
    └── Appearance
```

- [x] Preserve the existing DeckIsland Dock master toggle.
- [x] Reproduce the settings hierarchy.
- [x] Reproduce control types and dependencies.
- [x] Implement contextual descriptions.
- [x] Implement immediate settings application.
- [x] Implement persistent configuration.
- [x] Implement reset to Crest defaults.
- [x] Provide optional previous-configuration import.

**Your validation**

Compare each settings section with Crest and confirm that all applicable controls are present.

### Step 7 — Implement item management

- [x] Edit the left, center and right zones.
- [x] Add widgets.
- [x] Add tools.
- [x] Add Windows buttons.
- [x] Remove optional items.
- [x] Reorder items.
- [x] Move items between zones.
- [x] Implement drag-and-drop.
- [x] Implement insertion indicators.
- [x] Implement item context menus. (Not applicable: Crest has none for bar items; they are removed by dragging onto the trash, which is done.)
- [x] Preserve required items.
- [x] Preserve zone configuration across shape changes.

**Your validation**

Recreate several configurations in both applications and confirm identical placement behavior.

### Step 8 — Implement responsive fitting and overflow

- [x] Reproduce Crest's available-width calculations.
- [x] Preserve centered applications whenever possible.
- [x] Adapt the center group when side zones grow.
- [x] Compact application buttons.
- [x] Adapt window labels. (Drawn with the window buttons in Step 14.)
- [x] Move eligible items into overflow.
- [x] Implement hidden-widget panels.
- [x] Implement application overflow.
- [x] Restore items when space becomes available.
- [x] Prevent layout oscillation.

**Your validation**

Compare behavior with progressively more widgets, applications and narrower available widths.

---

## Phase 3 — Windows shell integration

### Step 9 — Replace the Windows taskbar safely

- [x] Preserve the original Windows taskbar state.
- [x] Hide the native taskbar.
- [x] Register the replacement taskbar.
- [x] Implement AppBar work-area reservation.
- [x] Implement Keep room for the bar.
- [x] Handle conflicting taskbar replacements. (The legacy Dock and the new one never run together: "Use the new Dock" swaps them, stopping one before the other starts.)
- [x] Drag and drop on the live bar edits the saved zones, and an open Settings → Dock → Items follows at once (deferred from Step 7; works in the preview only until the bar replaces the taskbar).
- [x] Restore the Windows taskbar on disable.
- [x] Restore it on normal application exit.
- [x] Restore it after unexpected termination.
- [x] Preserve DeckIsland's recovery watchdog.
- [x] Preserve `Ctrl + Alt + Shift + Q` as an emergency recovery shortcut.
- [x] Recover after Explorer restarts.
- [x] Roll back failed activation. (DockTaskbar refuses to touch the taskbar if it cannot record its state, and falls back to auto-hide if Windows will not keep it hidden.)

**Your validation**

Enable and disable the replacement, maximize windows, exit DeckIsland and verify Windows taskbar restoration.

### Step 10 — Implement auto-hide

- [x] Hide when the foreground window touches the taskbar.
- [x] Always hide.
- [x] Edge reveal.
- [x] Hide and reveal animations.
- [x] Full-screen application behavior. (The bar drops behind a full-screen app; Start bringing it back over one waits for Step 12.)
- [x] Windows Start interaction. (Start in front holds the bar up.)
- [x] Windows Search interaction. (Added in Step 33, as Crest's: Auto-hide on or off, a bar the search panel covers steps aside after 80 ms and comes back at once when it goes; Start, the same window on recent builds, keeps the bar up.)
- [x] Native flyout interaction. (Win+X, the calendar and tray menus hold it up; an app's own context menu does not unless opened from the bar.)
- [x] Context-menu handling.
- [x] Drag-and-drop visibility.
- [x] Preview and panel visibility. (Its open panels hold it up; previews come in Step 15.)

**Your validation**

Compare Crest and DeckIsland under identical window and full-screen conditions.

### Step 11 — Implement multi-monitor support

- [x] Primary-monitor mode.
- [x] All-monitor mode.
- [x] Monitor-specific running applications. (Done with the apps in Step 13.)
- [x] Active-screen behavior.
- [x] Primary-only widgets.
- [x] Primary-only system buttons.
- [x] Clock visibility options.
- [x] Mixed-DPI scaling.
- [x] Monitor connection and disconnection.
- [x] Display-resolution changes.
- [x] Independent work-area reservation.

**Your validation**

Verify behavior on available physical monitors. Record simulated monitor tests separately.

---

## Phase 4 — Applications and navigation

### Step 12 — Start and DeckIsland menu

- [x] Windows Start button.
- [x] Alternative Start icons.
- [x] Native Start menu.
- [x] Windows power-user menu.
- [x] DeckIsland menu.
- [x] Task Manager.
- [x] Settings shortcuts. (Settings… opens Dock → General; Add widget… opens Dock → Items until the widget gallery, Step 24.)
- [x] Empty-space context menu.
- [x] Empty-space double-click actions.

### Step 13 — Pinned and running applications

- [x] Windows application enumeration.
- [x] Microsoft Store applications.
- [x] Windows taskbar pin import. (Settings → Dock → Apps & windows → Import from Windows.)
- [x] DeckIsland-specific pin management.
- [x] Application identity matching.
- [x] High-quality icon extraction.
- [x] Launch and activation.
- [x] Minimize and restore.
- [x] Pin and unpin.
- [x] Drag-to-reorder. (Dragging a running app among the pins pins it there.)
- [x] Running indicators.
- [x] Active indicators.
- [x] Attention flashing.
- [x] Middle-click behavior.

### Step 14 — Application grouping and folders

- [x] Always combine.
- [x] Combine when full.
- [x] Never combine.
- [x] Window labels.
- [x] Window counters.
- [x] Create application folders. (From an app's menu: Move to folder → New folder. Holding an app over another to make one comes with the drag animations, Step 17.)
- [x] Folder icon composition.
- [x] Folder popup.
- [x] Folder editing and removal. (Rename folder…, Ungroup, Move to folder, Take out of folder; dragging a folder moves it as one.)
- [x] Running applications from folders.
- [x] Virtual desktop filtering.

### Step 15 — Previews, menus and jump lists

- [x] Live window thumbnails.
- [x] Multiple-window previews.
- [x] Window close controls.
- [x] Preview list fallback.
- [x] Application context menus.
- [x] Windows jump lists.
- [x] Recent documents.
- [x] Pinned documents.
- [x] Native window menus. (Shift+right-click: the window's menu, or the group's with several windows.)
- [x] Optional End task.
- [x] Application progress indicators. (Done in Step 19: apps report progress to the taskbar through the tray window the bar takes over there.)
- [x] Overlay badges. (Done in Step 19, with progress.)

### Step 16 — Search or open

- [x] Compact search box.
- [x] Search button. (Opens Windows' own search, as Crest's.)
- [x] Search panel.
- [x] Application search.
- [x] Settings search. (The bar's size, look, switches and the volume change by name; other settings get a row that opens the Dock settings, since DeckIsland's Settings has no search of its own.)
- [x] Widget and tool search. (Widgets now; tools join with the tool integrations, Step 32.)
- [x] File search. (Windows' search index.)
- [x] Recent items.
- [x] Quick calculations. (Sums; Crest's money and unit conversions and city times need engines DeckIsland does not have yet.)
- [x] Supported Ask actions. (DeckIsland has no AI provider: its plain-words commands, such as "volume 30" and "dock to the top", take Ask's place.)
- [x] Keyboard navigation.
- [x] Search appearance options. (The search glow switch.)

### Step 17 — Animations and keyboard shortcuts

- [x] Application magnification.
- [x] Hover animations. (The hover and press layers fade in and out.)
- [x] Reordering animations. (Apps slide from their old places when the bar is drawn again; a pinned app held half a second over another and dropped makes a folder.)
- [x] Genie-style minimize animation.
- [x] Genie-style restore animation.
- [x] Supported application launch animations. (Done in Step 33: a pin started from the bar, or a middle-click new window, grows out of its button.)
- [x] Keyboard focus navigation. (Arrows, Home and End along the bar, Enter or Space click, Esc gives the keyboard back.)
- [x] Win+1 through Win+0. (With Shift, Ctrl, Ctrl+Shift and Alt, as Crest's.)
- [x] Win+T. (And Win+Shift+T.)
- [x] Win+B.
- [x] Reduced-motion support. (Windows' "Animation effects" off turns every animation off.)
- [x] Safe fallback for unsupported windows. (A window that cannot be captured or made transparent minimizes and restores as before; a watchdog shows it again after 2 s.)

**Your validation after each step**

Test the newly implemented functionality against the corresponding Crest behavior using the same applications and configuration.

---

## Phase 5 — Panels and system controls

### Step 18 — Shared floating-panel system

- [x] Reproduce Crest's panel geometry. (Folder, apps and hidden-items panels take Crest's sizes; tray, Quick Settings and the clock's sizes join with their panels.)
- [x] Rounded panel surfaces.
- [x] Borders and shadows.
- [x] Anchor-relative positioning.
- [x] Monitor-edge constraints.
- [x] Adaptive panel height. (Lowered to the room beside the bar; its content scrolls past that.)
- [x] Top and bottom taskbar support.
- [x] Opening and closing animations.
- [x] Outside-click dismissal.
- [x] Escape dismissal.
- [x] Keyboard focus management. (Opened from the keyboard, the panel takes it; Esc gives it back to the app in front.)
- [x] Direct switching between panels.

### Step 19 — System tray

- [x] Visible notification-area icons.
- [x] Hidden notification-area icons.
- [x] Overflow arrow.
- [x] Tray popup. (In the bar's shared panel, five icons to a row.)
- [x] Drag-and-drop. (Along the tray, onto ^ to hide, into the panel at a cell, and from the panel back onto the tray; no insertion line yet.)
- [x] Native application clicks. (Left, double, right and middle, with the icon's box; resting 400 ms tells the app, as Windows' tray does.)
- [x] Native application context menus.
- [x] Tooltips.
- [x] Dynamic icon updates.
- [x] Duplicate system-icon filtering. (Repeated registrations, and Windows' own volume, network and power icons.)
- [x] Explorer restart recovery. (ManagedShell's tray host takes the icons back when Explorer restarts.)
- [x] Persisted icon preferences. (Which icons stay on the bar and the panel's order, by an id that survives app updates.)
- [x] Application progress indicators. (From Step 15: a line in the running mark's place. Explorer's copy, move and delete dialogs, which report only to Explorer's own taskbar, are read through UI Automation, beyond Crest.)
- [x] Overlay badges. (From Step 15: the overlay icon an app sets, on its icon's corner. Badges that Store apps send through Windows' notification database are not read.)

### Step 20 — Status and Quick Settings

- [x] Network status.
- [x] Audio status.
- [x] Battery status.
- [x] Battery percentage.
- [x] Independent status-icon styles. (iPhone and Mac, Windows, Icons, Cells, one per glyph.)
- [x] Wi-Fi controls and network selection. (A known or open network joins at a click; a new secured one opens Settings for its password.)
- [x] Bluetooth controls and device selection. (A device's row opens Bluetooth settings to connect it.)
- [x] Volume control.
- [x] Audio output selection.
- [x] Per-application mixer.
- [x] Brightness control. (The built-in screen, through WMI; the row is left out where no screen answers.)
- [x] Energy saver.
- [x] Airplane mode.
- [x] Microphone.
- [x] Cast. (Opens Windows' Cast settings.)
- [x] Night light. (Opens its Settings page: Windows keeps its state in an undocumented blob, as Crest's fallback.)
- [x] Do Not Disturb.
- [x] Accessibility.
- [x] Remaining supported Quick Settings actions. (Ethernet while a cable carries the internet; More settings.)
- [x] Hardware-dependent visibility. (No Wi-Fi or Bluetooth radio, no battery, no built-in screen: their parts are left out.)
### Step 21 — Clock, Calendar and Notices

- [x] Clock formatting and variants. (The time over the date in the culture's format, seconds when set, in a fixed width; the other faces — analog, zones, flip, segment, weather — come with the Clock widget, Step 27.)
- [x] Notification history. (DeckIsland's own notice history, newest first, with each app's icon, the time, title and text.)
- [x] Notification management. (Per row: mute, which keeps the app's notices here only, and hide, which stops receiving them; a click opens the app.)
- [x] Individual dismissal.
- [x] Clear all.
- [x] Notification settings. (The gear opens Settings → Notices.)
- [x] Monthly calendar.
- [x] Month navigation. (From the last month to two ahead, the span the calendar is read for; the title goes back to today.)
- [x] Date selection.
- [x] Event indicators. (A dot per calendar with events that day, up to three.)
- [x] Upcoming agenda. (The picked day, then the next six days that have something on.)
- [x] Meeting actions. (Join on Meet, Zoom, Teams and Webex links.)
- [x] Calendar synchronization. (DeckIsland's connected calendars, read again on opening when older than 5 minutes; refresh and failing sources in the footer.)
- [x] Adaptive combined and calendar-only layouts.
### Step 22 — Weather

- [x] Current conditions. (The bar: the condition's icon and the temperature; the panel: the icon, temperature and words over a sky like them.)
- [x] Location selection. (The place opens Settings → Weather, DeckIsland's own place search and automatic location, as Crest's bar sends to its settings.)
- [x] Temperature units. (Settings → Weather's °C or °F, and its wind unit.)
- [x] Weather icons. (DeckIsland's coloured weather icons.)
- [x] Weather-dependent appearance. (The sky behind now: clear, cloud, rain, snow, storm or night.)
- [x] Feels-like temperature.
- [x] Daily temperature range.
- [x] Wind, humidity and precipitation. (Chips; the wind's arrow points where it blows.)
- [x] Sunrise and sunset. (Left out on polar night and midnight sun.)
- [x] Hourly forecast. (The next eight hours.)
- [x] Multi-day forecast. (Seven days.)
- [x] Temperature-range visualization. (Each day's low to high on the week's own scale, coloured from cold to heat.)
- [x] Refresh behavior. (DeckIsland's weather reads while the item is on a bar, as it does for the island.)
- [x] Offline and error states. (No place: Settings; loading; unavailable; a saved forecast says "Last available".)
### Step 23 — All Windows buttons

Implement every Windows button exposed by Crest.

- [x] Search. (Windows' own search, Win+S.)
- [x] Task View. (Win+Tab.)
- [x] Windows Widgets. (Win+W.)
- [x] Show desktop. (A narrow sliver with a line on its leading edge, as Windows' corner.)
- [x] Input language. (The language over the region, following the window in front; hidden with one layout unless Chinese, Japanese or Korean; a click opens Windows' switcher, Win+Space.)
- [x] Privacy indicators. (Microphone, camera and location while an app uses them; hidden otherwise; a click opens the first one's privacy page.)
- [x] Recycle Bin. (Its count in its name; a click opens Crest's confirmation: what emptying frees, the red Empty button, Open in File Explorer, Cancel.)
- [x] Windows theme. (Sun while light, moon while dark; a click switches Windows and its apps.)
- [x] On-Screen Keyboard.
- [x] Notification center. (Win+N.)
- [x] Do Not Disturb. (Dimmed while off; a click switches it, where Crest opens its settings page, as the Quick Settings chip does since Step 20.)
- [x] Recent files. (A menu of the 12 items Windows recorded last, or why there are none.)
- [x] Search box. (Step 16.)
- [x] Desktop icons. (Dimmed while hidden; a click shows or hides them.)
- [x] Eject USB drive. (Dimmed with no drive; a menu of drives, never ejecting at a click; says when it can be removed or is still in use.)
- [x] Mobile hotspot. (Full while on, dimmed while off, pulsing while switching; read every minute while on; unusable, a click opens its settings page.)
**Your validation after each step**

Compare the actual panels and controls in both applications, including their appearance, positioning, interactions, real system state and unavailable-feature behavior.

---

## Phase 6 — Complete widget migration

### Step 24 — Widget gallery and infrastructure

- [x] Create the centralized widget registry. (DockReplacementWidgetGallery: Crest's versions for every widget, which one the bar draws, what picking saves.)
- [x] Reproduce Crest's widget gallery. (Settings → Dock → Widgets: the search box first, every widget with Add to a zone or Remove, then Windows' buttons.)
- [x] Implement widget search and filtering. (A search over the names and the versions' names.)
- [x] Implement visual previews. (Each version's card draws its real face with sample readings, Step 33.)
- [x] Implement variant selection. (Click or the arrows; the saved version is ringed in the accent.)
- [x] Implement widget-specific configuration. (Each widget's options came with its step, 25-31; its switches also show on Items, Step 33.)
- [x] Implement widget context menus. (The clock's and the date's open Weather first; the rest bring their rows with their widgets.)
- [x] Connect widget data providers. (Per widget in Steps 25-31.)
- [x] Share existing island data sources. (The pattern Weather set in Step 22: the island's own readings.)
- [x] Suspend inactive data sources. (A widget asks for its readings only while it is on a bar, as Weather does.)
- [x] Persist widget preferences. (WidgetVariants and the clock's date in the Dock's settings.)

### Steps 25–31 — Implement the agreed widget scope

The inspected Crest implementation defines 34 widget categories.

| Step | Group | Widgets |
|---|---|---|
| **25** | Hardware and system | Readings, Disk, Processes, Battery, Temperatures, Bluetooth |
| **26** | AI and media | AI rings, Now Playing, Microphone (Equalizer left out at your request) |
| **27** | Time | Clock, Timer, Stopwatch, Time progress, Date, World time |
| **28** | Productivity | Weather, Calendar, To-do, Note preview, Keep awake |
| **29** | Activity | Downloads, Unread, Screen Time, Day timeline, Wallpaper |
| **30** | Developer and community | GitHub (Discord, LeetCode and Script left out at your request) |
| **31** | Markets and online services | Exchange rate (Crypto, Revenue and Cloudflare left out at your request) |

Each widget must include its corresponding Crest variants, displayed values, interaction behavior, configuration, supporting panels and availability rules.

Examples of variant coverage include:

| Widget | Variants |
|---|---|
| Weather | Temperature, icon, condition, hourly, details, forecast, sun |
| Clock | Digital, analog, zones, flip, segment, weather |
| Hardware readings | Dials, bars, line, network |
| Timer | Countdown, ring |
| Disk | System, all, fullest |
| Now Playing | Text, playback, cover, disc, track |
| Processes | CPU, RAM |
| Battery | Ring, cells, gauge, dots, classic |
| Time progress | Day, month, year |
| Date | Full date, sheet, week |
| World time | World, cities |
| Temperatures | History, fans |
| Bluetooth | Lowest battery, devices |
| Unread | Badge, per-application |
| Screen Time | Total, applications, hourly |
| Timeline | Full day, upcoming |
| Wallpaper | Thumbnail, controls |


The full variant inventory established in Step 1 determines completion.

Preserve DeckIsland's existing Agent Speed functionality and follow its upstream design specification for any relevant changes.

**Your validation**

Each widget implementation receives its own visual and functional review. A widget group is complete only after its individual widgets have been validated.

---

## Phase 7 — Tool integrations

### Step 32 — Integrate all eligible taskbar tools

- [x] Map every eligible Crest taskbar tool to DeckIsland. (13 of Crest's 30 have an island page; the 17 with nothing to open are not offered.)
- [x] Implement the Add tool experience. (Settings → Dock → Items → Add tool, and the bar's search.)
- [x] Reproduce tool-button appearance. (A widget-sized button with the tool's icon.)
- [x] Implement tool availability rules. (A button shows, and Add tool offers it, only while its island page is on.)
- [ ] Implement anchored tool panels. (Accepted as a limitation when you validated Step 32. Not done: a click opens the island on the tool's page, switches to it while the island is open, and closes it while it shows. Island pages are built into the island's window and cannot be hosted in the bar's panel without rebuilding each one.)
- [x] Preserve tool state. (The island keeps each page's state.)
- [x] Support disabling and removing tool buttons. (Removed through Items or by dragging onto the trash; a page switched off hides its button.)
- [ ] Implement missing taskbar-facing tool functionality. (Accepted as a limitation when you validated Step 32. Not done: Crest tools DeckIsland lacks are left out.)
- [x] Verify integration with the existing island.

The migration covers the 13 mapped DeckIsland tools and documents the differences in hosting and availability.

External integrations requiring credentials will use isolated fixtures during development. Live tests requiring paid usage or separate provider quota require your approval.

**Your validation**

Compare each taskbar tool with Crest and confirm it opens and operates correctly within DeckIsland.

---

## Phase 8 — Final parity and replacement

### Step 33 — Visual parity fixes and review

Version card faces, launch animation and motion fixes are implemented. Validation on 2026-12-17 found that the standalone Dock preview crashed on startup and live glass sampled a generated scene; both are fixed (the preview runs, live glass captures the desktop behind the bar). Signed off by you on 2026-12-17.

- [x] Compare every taskbar shape. (Floating, Docked, Capsule and Tiles match Crest's; see the parity doc.)
- [x] Compare every appearance mode. (Compared in code: corners, backgrounds, transparency, marks and Start icons match. Fixed: plain Glass now uses Refraction, Frost and Rim light, as Crest's. Different: Frames per second does nothing, the bar runs at 30 fps; the glass veil is fixed rather than worked out from the theme. See the parity doc.)
- [x] Compare every settings section. (Compared in code; every Crest setting is there. Fixed: the Win+A and Win+N line on General, the clock's "Seconds" switch only for the digital clock, Height and Icon size in 2 px steps. Since added: Crest's General warnings, System load's and Song title's switches, the "needs" hints, the Downloads previews and each item's switches on Items, checked by you — see the parity doc.)
- [x] Compare every widget variant. (Rendered from both apps; matching after the fixes in the parity doc.)
- [x] Compare every panel. (Clock, Weather and Quick Settings; the panel takes the bar's colour. Differences in the parity doc.)
- [x] Compare every context menu. (Gaps filled for title, to-do, Recycle Bin, hotspot and stopwatch Show laps; Add widget… and Rename checked by you; Move to folder stays a submenu at your request, where Crest opens a second menu — see the parity doc.)
- [x] Compare animations. (Compared in code: magnification's curve, the auto-hide and preview waits, the folder hold and the genie's length match. Fixed: attention pulses three times, then stays lit; a pressed icon shrinks; with magnification off the icon lifts. Different: timed eases where Crest springs, for magnification, the slide, panels, genie and reorder. See the parity doc.)
- [x] Compare item placement. (Zones, centring and the capsule row follow Crest; validated in Steps 3, 7 and 8.)
- [x] Compare overflow behavior. (Compared in code: DockReplacementFit follows the fit.ts of Crest rule for rule. No differences found.)
- [x] Correct remaining visual discrepancies. (Done one at a time and checked by you: the settings gaps above; the Now Playing panel that started over every second and the player volume at 0 for Apple Music; the bar's strip with Auto-hide; File Explorer windows from the bar. Springs as Crest's for panels (open, close, switch), the auto-hide slide, magnify, the genie's restore and reorder; magnify's size, reach and feel added at your request. Settings compared side by side on screen on 2026-12-17, nine version names fixed. Appearance modes compared on screen too, except Transparency and glass. Animations closed on your live checks and overflow on Step 8's; Transparency and glass checked by you on 2026-12-17.)
- [x] Verify accessibility and localization. (Checked in code: keyboard, names, high contrast, reduced motion and both languages. Fixed: Shift+F10 and the Menu key open an item menu; the glass tooltip is translated. Names read through UI Automation and the bar drawn in Chinese on 2026-12-17; a language change now redraws the bars. Narrator walking the bar, contrast per theme, and quitting with Windows' taskbar coming back checked by you on 2026-12-17.)

### Step 34 — Performance and reliability

Skipped earlier at the user’s request; now planned. How to carry it out, with methods, budgets and pass criteria for every box: [dock-step34-performance-plan.md](dock-step34-performance-plan.md).

- [ ] Measure idle CPU usage.
- [ ] Measure memory consumption.
- [ ] Measure GPU usage.
- [ ] Measure startup overhead.
- [ ] Measure advanced glass rendering.
- [ ] Verify multi-monitor performance.
- [ ] Verify inactive-widget resource usage.
- [ ] Verify native resource cleanup.
- [ ] Test repeated activation and deactivation.
- [ ] Test sleep and wake.
- [ ] Test lock and unlock.
- [ ] Test Explorer restart.
- [ ] Test crash recovery.
- [ ] Test installation, upgrade and uninstall restoration.

### Step 35 — Remove the previous Dock implementation

- [x] Make the replacement the sole DeckIsland Dock implementation.
- [x] Remove obsolete rendering components. (DockWindow and its 16 partials, DockSwitcher, DockWidgetPicker, DockSearch, DockKeys, App.DockAutomations.)
- [x] Remove obsolete layout calculations. (Done on 2026-12-17 at your request: the previous Dock's settings model, widget catalog, looks and Quick toggles are deleted, with the Import of its `dock.json`; the four enums the new Dock uses moved to `DockEnums.cs`.)
- [x] Remove superseded settings controls.
- [x] Remove obsolete popup implementations.
- [x] Remove the temporary development switch.
- [x] Preserve reusable services. (Moved to DockShared.)
- [x] Preserve configuration import. (Withdrawn on 2026-12-17 at your request: the Import of the old `dock.json` is removed; the file is left on disk and no longer read.)
- [x] Preserve recovery functionality.
- [x] Complete regression testing. (The full DeckIsland.Tests suite; the Windows suite, 540 checks, and the media suite, 91, passed on 2026-12-17.)
- [ ] Update documentation and release notes. (The parity doc is updated; there is no release notes file in the repository.)

**Your validation**

Perform a complete real-world walkthrough with DeckIsland operating as your primary Windows taskbar.

---

# 5. Mandatory validation workflow

Every implementation step will follow this workflow.

```text
Inspect corresponding Crest implementation
                  ↓
Implement the DeckIsland equivalent
                  ↓
Run relevant automated tests
                  ↓
Build and launch DeckIsland
                  ↓
Compare visually and functionally with Crest
                  ↓
Correct discovered discrepancies
                  ↓
Present results and manual testing instructions
                  ↓
Wait for your validation
                  ↓
Proceed to the next step
```

### Validation rules

- Implement one step at a time.
- Do not automatically proceed to the next implementation step.
- Compare against the actual Crest implementation using equivalent configurations.
- Provide visual evidence where the environment permits.
- Report what works, what remains incomplete and what requires manual testing.
- Address your feedback before closing the current step.
- Preserve unrelated changes throughout development.
- Do not perform commits, pushes or releases automatically.

### Testing

Use the repository's existing test projects.

```powershell
dotnet run --project tests/DeckIsland.Tests/DeckIsland.Tests.csproj -c Release
```

```powershell
dotnet run --project tests/DeckIsland.WindowsTests/DeckIsland.WindowsTests.csproj -c Release
```

```powershell
dotnet run --project tests/DeckIsland.MediaTests/DeckIsland.MediaTests.csproj -c Release
```

```powershell
dotnet build src/DeckIsland/DeckIsland.csproj -c Release
```

Run the smallest relevant checks during individual steps and the complete applicable suite before removing the legacy implementation.

# 6. Completion criteria

The migration is complete when:

- [x] DeckIsland reproduces Crest's default taskbar configuration.
- [x] All Crest taskbar settings are available.
- [x] All four taskbar shapes work correctly.
- [x] All appearance modes and supported effects are implemented.
- [x] All widget categories and variants within the agreed scope are implemented.
- [x] All 16 Windows button types are implemented.
- [x] The 13 mapped tool integrations are available.
- [x] Application management, folders, previews and menus are functional.
- [x] System tray integration is complete.
- [ ] Windows taskbar replacement and restoration are reliable. (Validated in Step 9; the sleep, lock, Explorer restart and install tests of Step 34 were skipped.)
- [x] Multi-monitor and DPI behavior are verified.
- [ ] Existing DeckIsland island functionality is preserved. (Confirmed by the Step 35 walkthrough.)
- [x] Previous configurations can be imported.
- [ ] Recovery checks pass at the applicable checkpoints. The separate performance checkpoint was skipped by request.
- [ ] Remaining platform limitations are explicitly documented and accepted.
- [ ] The previous Dock implementation is removed.
- [ ] You have approved the checkpoints that require validation. Steps 33 and 34 have the exceptions recorded above. (Step 33 signed off on 2026-12-17; Step 35 awaits its walkthrough.)

## Implementation summary

| Phase | Steps | Deliverable |
|---|---:|---|
| 1 | 1–5 | Discovery, foundation and appearance |
| 2 | 6–8 | Settings and customization |
| 3 | 9–11 | Windows taskbar replacement |
| 4 | 12–17 | Applications and navigation |
| 5 | 18–23 | Panels and system controls |
| 6 | 24–31 | Complete widget ecosystem |
| 7 | 32 | Tool integrations |
| 8 | 33–35 | Final parity, optimization and replacement |

**Pending validation** — Steps 33 and 35.
