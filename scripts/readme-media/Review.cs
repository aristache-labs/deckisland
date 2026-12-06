using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Windows;
using DeckIsland;
using DeckIsland.Core;
using DeckIsland.Core.Agenda;
using DeckIsland.Core.AgentSpeed;
using DeckIsland.Core.Notices;

namespace ReadmeMedia;

// The "review" scene: every page of the toolbar in the look of the running DeckIsland, for the staged README and portfolio media.
// Only the look is taken from the live settings file (a copy of it, read once): numbers, switches and the layout lists below. No
// text the user wrote, account, place, path or history comes across; every reading, notice, password and event is invented here.
internal sealed partial class Renderer
{
    // Switches and numbers that change what the renderer does rather than how the panel looks, or that point at the real machine.
    private static readonly HashSet<string> NotCopied =
    [
        "LaunchAtStartup", "ShowTrayIcon", "DockEnabled", "AlwaysOnTop", "ForceTopmost", "WindowCapture", "HideFromCapture",
        "ClipboardRecord", "WeTypeClipboardSync", "DoubaoClipboardSync", "LanClipboardSync", "PhoneClipboardSync",
        "Animations", "AnimationDuration", "OpenDelay", "CloseDelay", "Display", "ClickThrough", "ClickThroughPanel", "ClickThroughKeyboard",
        "Maximized", "Borderless", "Exclusive", "Occupied", "BackgroundWindows", "NoticeCommandAccess", "NoticeHistory", "ScreenTimeSites",
        "MusicTrackNotice", "CaptureMic", "CaptureSystemAudio", "WeatherSelected", "LastPage", "DefaultPage", "GamingMode",
        "ExpandAtPointer", "ClickToExpand", "MirrorNotifications", "SensorIndicator"
    ];

    // Look-only settings that are not plain numbers or switches.
    private static readonly string[] LookLists =
    [
        "PanelTheme", "ThemeChoices", "ClockCustomColor", "ClockGradient", "EqualizerCustomColor", "MusicLyricCustomColor", "WidgetSlots",
        "SpeedOrbs", "NotchOrder", "CapsuleOrder", "PageOrder", "MonitorCustomColors", "CompactReadings", "Apps", "NoticeStyles", "Modules",
        "ConverterBaseCurrency", "ConverterCurrencyFrom", "ConverterCurrencyTo"
    ];

    private void LiveLook()
    {
        var live = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DeckIsland", "settings.json");
        var copy = Path.Combine(Path.GetTempPath(), "DeckIsland.ReadmeLook." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(copy);
        try
        {
            File.Copy(live, Path.Combine(copy, "settings.json"));
            var saved = new SettingsStore(copy).Load();
            foreach (var property in typeof(DeckSettings).GetProperties())
            {
                if (!property.CanRead || !property.CanWrite || property.GetIndexParameters().Length > 0 || NotCopied.Contains(property.Name)) continue;
                var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
                bool plain = type == typeof(bool) || type == typeof(int) || type == typeof(double) || type.IsEnum;
                if (plain || LookLists.Contains(property.Name)) property.SetValue(_settings, property.GetValue(saved));
            }
        }
        finally { Directory.Delete(copy, true); }
        // The weather is invented below; notices are only listed; nothing is kept.
        _settings.NoticeHistory = false; _settings.MusicTrackNotice = false;
    }

    private async Task Review()
    {
        const double scale = 2;
        LiveLook();
        Program.SetProperty(app, "Exiting", true);
        _settings.Animations = false;
        var theme = Type.GetType("DeckIsland.PanelTheme, DeckIsland.UI")!;
        theme.GetMethod("Use", Program.Any)!.Invoke(null, [_settings, false, false]);
        SeedReview();
        _deck.ApplySettings();
        await Settle();

        var pages = Path.Combine(output, "pages");
        Directory.CreateDirectory(pages);
        async Task Page(DeckPage page, string name, Action? prepare = null)
        {
            SelectPage(DeckPage.Usage); SelectPage(page);
            prepare?.Invoke();
            await Settle();
            if (page == DeckPage.Monitor) FeedMonitor();
            await Save(Path.Combine("pages", name), scale);
        }

        _deck.SetExpanded(true, true);
        await Page(DeckPage.Widgets, "widgets", () => { SetReading(); Program.Call(_deck, "RenderWidgets", []); });
        await Page(DeckPage.Usage, "usage", () => SetSyncRing(.4));
        await Page(DeckPage.AgentSpeed, "agent-speed", StartSpeed);
        await Page(DeckPage.Music, "music");
        await Page(DeckPage.Monitor, "monitor");
        await Page(DeckPage.Clipboard, "clipboard");
        await Page(DeckPage.Devices, "devices");
        foreach (var (pane, name) in new[] { ("Hours", "weather-hourly"), ("Days", "weather-daily"), ("Details", "weather-details") })
            await Page(DeckPage.Weather, name, () => { PresentWeather(); WeatherPane(pane); });
        await Page(DeckPage.Notifications, "notices");
        foreach (var (view, name) in new[] { (AgendaView.Events, "calendar-events"), (AgendaView.Todos, "calendar-todos"), (AgendaView.Note, "calendar-note") })
        {
            await Page(DeckPage.Calendar, name, () => { });
            var agenda = Program.GetProperty(app, "Agenda")!;
            agenda.GetType().GetMethod("Reveal", Program.Any)!.Invoke(agenda, [DateOnly.FromDateTime(DateTime.Today), view, null, _deck]);
            await Save(Path.Combine("pages", name), scale);
        }
        await Page(DeckPage.Calls, "calls");
        await Page(DeckPage.ScreenTime, "screen-time");
        await Page(DeckPage.Scratchpad, "scratchpad");
        await Page(DeckPage.Converter, "converter");
        await Page(DeckPage.Terminal, "terminal");
        await Page(DeckPage.Colour, "colour");
        await SampleCaptures();
        await Page(DeckPage.Capture, "capture", () => { });
        ReplaceCaptures(); await Save(Path.Combine("pages", "capture"), scale);
        await Page(DeckPage.Vault, "vault-passwords");
        Program.SetField(_deck, "_vaultCodes", true); Program.Call(_deck, "BuildVault", []);
        await Save(Path.Combine("pages", "vault-2fa"), scale);
        Program.Call(_deck, "CloseTerminal", []);

        SelectPage(DeckPage.Widgets);
        _deck.SetExpanded(false, true);
        // As in screenshot 8: nothing playing, the file transfer empty and no wireless device reporting, so those parts stay hidden.
        _settings.NotchMusic = _settings.NotchEqualizer = _settings.NotchTransfer = _settings.NotchDevices = false;
        await ReadyCollapsed();
        await Save(Path.Combine("pages", "collapsed"), scale);

        if (!scenes.Contains("no-clips")) { await LoopClip(); await WalkthroughClip(); }
        _settings.Animations = false;

        // Last, as its toolbar button is not in the running DeckIsland's toolbar (the installed module is not approved there).
        Program.SetProperty(app, "Exiting", false);
        await LoadTimers();
        Program.SetProperty(app, "Exiting", true);
        _deck.SetExpanded(true, true);
        await Page(DeckPage.Modules, "timers");
        if (_vaultFolder is not null) Directory.Delete(_vaultFolder, true);
        Console.WriteLine("review done");
    }

    // ---------- Invented data for the review ----------

    private void SeedReview()
    {
        var day = DateTime.Today;
        // Hours from now, on the half hour, capped to today, so the day's list shows what is still ahead.
        DateTime Soon(double hours) => new DateTime(Math.Min(DateTime.Now.AddHours(hours).Ticks, day.AddHours(23.5).Ticks)).Date.AddMinutes(Math.Round(new DateTime(Math.Min(DateTime.Now.AddHours(hours).Ticks, day.AddHours(23.5).Ticks)).TimeOfDay.TotalMinutes / 30) * 30);
        var book = (AgendaBook)Program.GetProperty(Program.GetProperty(app, "Agenda")!, "Book")!;
        book.Load(new AgendaData
        {
            Events =
            [
                new() { Id = "standup", Title = "Team stand-up", Start = day.AddHours(9.5), End = day.AddHours(9.75), Repeat = AgendaRepeat.Weekly },
                new() { Id = "lunch", Title = "Lunch with Sam", Start = day.AddHours(12.5), End = day.AddHours(13.5), Detail = "The new place by the park" },
                new() { Id = "review", Title = "Design review", Start = Soon(1), End = Soon(2), Detail = "Widgets page polish" },
                new() { Id = "call", Title = "Call with the print shop", Start = Soon(3), End = Soon(3.5) },
                new() { Id = "release", Title = "Release 1.8 notes", Start = day.AddDays(2).AddHours(14), End = day.AddDays(2).AddHours(15) },
                new() { Id = "gym", Title = "Climbing", Start = day.AddDays(3).AddHours(18), End = day.AddDays(3).AddHours(20) },
                new() { Id = "demo", Title = "Project demo", Start = day.AddDays(4).AddHours(11), End = day.AddDays(4).AddHours(12) },
                new() { Id = "trip", Title = "Weekend trip", Start = day.AddDays(5), End = day.AddDays(6), AllDay = true }
            ],
            Todos =
            [
                new() { Id = "t1", Text = "Book the train tickets", Day = DateOnly.FromDateTime(day) },
                new() { Id = "t2", Text = "Renew the domain", Day = DateOnly.FromDateTime(day), Due = DateOnly.FromDateTime(day.AddDays(2)) },
                new() { Id = "t3", Text = "Send the slides to Alex", Day = DateOnly.FromDateTime(day) },
                new() { Id = "t4", Text = "Water the plants", Day = DateOnly.FromDateTime(day), Done = true, DoneAt = day.AddHours(8) }
            ],
            Notes = new() { [DateOnly.FromDateTime(day)] = "Ask about the venue for the meetup.\nTry the capsule clock face." }
        });
        _settings.TodoItems = [new(Guid.NewGuid(), "Book the train tickets", false), new(Guid.NewGuid(), "Renew the domain", false), new(Guid.NewGuid(), "Water the plants", true)];
        _settings.NoteText = "Ideas: a clock face for the capsule";
        _settings.ScreenTimeDate = ScreenTime.DayKey(DateTime.Now);
        Scratchpad.SetDraft(_settings, ScratchLanguage.TypeScript,
            "// Sum the even squares\nconst total: number = [1, 2, 3, 4]\n  .filter(n => n % 2 === 0)\n  .reduce((sum, n) => sum + n * n, 0);\nconsole.log(`total: ${total}`);");
        _settings.ScratchpadLanguage = ScratchLanguage.TypeScript;
        _settings.RecentColours = ["#9CB9FF", "#F0883E", "#3FB950", "#E879F9", "#FACC15", "#38BDF8"];
        // Seconds per app and per hour of the day so far.
        _settings.ScreenTimeApps = new Dictionary<string, int> { ["Visual Studio Code"] = 252 * 60, ["Chrome"] = 141 * 60, ["Figma"] = 76 * 60, ["Explorer"] = 34 * 60, ["Spotify"] = 22 * 60 };
        _settings.ScreenTimeHours = [.. Enumerable.Range(0, 24).Select(hour => hour < 9 || hour > DateTime.Now.Hour ? 0 : hour is 12 or 13 ? 1500 : 2700 + hour % 3 * 300)];
        // The monitor page's network row shows this adapter's address; a documentation address stands in for the real one.
        var monitorRows = Type.GetType("DeckIsland.MonitorRows, DeckIsland")!.GetField("_ip", Program.Any)!;
        monitorRows.SetValue(null, Activator.CreateInstance(Nullable.GetUnderlyingType(monitorRows.FieldType)!, "192.168.1.20", DateTime.MaxValue));

        // Two invented calendars, so the week strip of the Today widget carries their dots.
        var work = new CalendarSource { Name = "Work", Color = "#F0883E" };
        var home = new CalendarSource { Name = "Personal", Color = "#3FB950" };
        _settings.CalendarSources = [work, home];
        CalendarEvent Event(string id, CalendarSource source, string title, int days, double hour, double hours = 1) =>
            new(id, source.Id, title, day.AddDays(days).AddHours(hour), day.AddDays(days).AddHours(hour + hours), false, "", null);
        // A stand-up every weekday around today, and one personal appointment on a Tuesday.
        var events = new List<CalendarEvent>();
        for (int i = -7; i <= 7; i++)
        {
            var date = day.AddDays(i);
            if (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday) continue;
            events.Add(Event("standup" + i, work, "Team stand-up", i, 9.5, .25));
            if (date.DayOfWeek == DayOfWeek.Tuesday) events.Add(Event("dentist" + i, home, "Dentist", i, 17));
        }
        Program.Call(app, "SetCalendarEvents", [typeof(IEnumerable<CalendarEvent>)], events);
        Program.SetProperty(app, "CalendarFetched", (DateTime?)DateTime.Now);

        // Notices: listed only; the center never starts its Windows source, pipe or history.
        var notices = Activator.CreateInstance(Type.GetType("DeckIsland.NoticeCenter, DeckIsland")!, [app])!;
        Program.SetProperty(app, "Notices", notices);
        Program.SetField(notices, "_enabled", true);
        var post = notices.GetType().GetMethod("Receive", Program.Any, [typeof(NoticeInput)])!;
        NoticeInput Notice(string app, string name, string title, string body, double minutes, NoticeCategory category = NoticeCategory.Message, string context = "") => new()
        {
            Origin = NoticeOrigin.Cli, AppKey = "cli:" + app, AppName = name, InstanceKey = "demo:" + app + ":" + title, Title = title, Body = body,
            CreatedAt = _now.AddMinutes(-minutes), Category = category, Context = context, Level = NoticeLevel.Silent
        };
        foreach (var input in new[]
        {
            Notice("mail", "Mail", "Lunch on Friday?", "Sam: The new place by the park opens this week. 12:30 works for me.", 95, context: "Inbox"),
            Notice("calendar", "Calendar", "Design review", "Tomorrow 10:00 – 11:00 · Room 3", 64, NoticeCategory.Info),
            Notice("codex", "Codex", "Task finished", "Refactor the weather card hover states — 6 files changed, tests pass.", 41, NoticeCategory.Success, "deckisland"),
            Notice("ci", "GitHub Actions", "Build passed", "main · release.yml · 3m 12s", 23, NoticeCategory.Success),
            Notice("claude", "Claude Code", "Done", "Added the week view to the calendar widget and updated the screenshots.", 8, NoticeCategory.Success, "deckisland"),
        }) post.Invoke(notices, [input]);

        // The vault: a store in a folder of this run, without a PIN, holding invented logins and one-time codes.
        var folder = Path.Combine(Path.GetTempPath(), "DeckIsland.ReadmeVault." + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var vaultType = Type.GetType("DeckIsland.VaultStore, DeckIsland")!;
        var vault = Activator.CreateInstance(vaultType, Program.Any, null, [Path.Combine(folder, "vault.dat")], null)!;
        Program.SetField(app, "<Vault>k__BackingField", vault);
        _vaultFolder = folder;
        // A four-digit PIN only to create the store; neither list asks for it, so both show without unlocking.
        vaultType.GetMethod("Configure", Program.Any)!.Invoke(vault, [null, null, "2468", false, false]);
        var entryType = Type.GetType("DeckIsland.VaultEntry, DeckIsland")!;
        object Entry(string name, string account, string password, VaultOtp? otp = null) => Activator.CreateInstance(entryType, name, account, password, otp)!;
        void Fill(bool codes, params object[] entries)
        {
            var list = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(entryType))!;
            foreach (var entry in entries) list.Add(entry);
            var document = vaultType.GetMethod("Read", Program.Any)!.Invoke(vault, [])!;
            vaultType.GetMethod("Save", Program.Any)!.Invoke(vault, [document, codes, null, list]);
        }
        // Example logins and the RFC test secrets: nothing here opens anything real.
        Fill(false, Entry("GitHub", "sam.rivera@example.com", "correct-horse-battery-1"), Entry("Figma", "sam@example.com", "staple-orbit-lantern-7"),
            Entry("Notion", "sam.rivera", "maple-river-quartz-42"), Entry("Steam", "samrivera_dev", "copper-violet-tundra-9"));
        Fill(true, Entry("GitHub", "sam.rivera@example.com", "", new VaultOtp("JBSWY3DPEHPK3PXP")), Entry("Google", "sam.rivera@example.com", "", new VaultOtp("GEZDGNBVGY3TQOJQ")),
            Entry("Cloudflare", "sam@example.com", "", new VaultOtp("MFRGGZDFMZTWQ2LK")));
    }

    private string? _vaultFolder;

    // The Timers page belongs to a separately loaded module, which the renderer never discovers: the repository's own build of it is
    // registered as a built-in module, with its data in the folder of this run.
    private async Task LoadTimers()
    {
        var reader = Type.GetType("DeckIsland.Modules.ModuleManifestReader, DeckIsland.Modules")!;
        var manifestFile = Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "mods", "timers", "module.json");
        var manifest = (DeckIsland.Modules.ModuleManifest)reader.GetMethod("Read", Program.Any)!.Invoke(null, [Path.GetFullPath(manifestFile)])!;
        var host = (DeckIsland.Modules.ModuleHost)Program.GetProperty(app, "Modules")!;
        await host.ReconcileAsync([new DeckIsland.Modules.ModuleDefinition(manifest, "review", true, () => new DeckIsland.Timers.TimerModule(), BuiltIn: true)]);
        _settings.LastModulePage = DeckIsland.Timers.TimerModule.PageId;
        Program.Call(app, "InitializeModulePages", []);
        Program.Call(app, "QueueModuleStateRefresh", []);
        await Settle();
    }
    private readonly List<FileInfo> _captures = [];

    // Pictures of a few of the pages just drawn, as files of this run with invented times: the Capture page lists these in place of
    // the real Screenshots folder (ReplaceCaptures).
    private async Task SampleCaptures()
    {
        var folder = Path.Combine(_vaultFolder!, "captures");
        Directory.CreateDirectory(folder);
        var island = (FrameworkElement)_deck.FindName("Island")!;
        int minutes = 3;
        foreach (var page in new[] { DeckPage.Widgets, DeckPage.Usage, DeckPage.Monitor, DeckPage.Weather, DeckPage.Music, DeckPage.AgentSpeed, DeckPage.Devices, DeckPage.Clipboard, DeckPage.Calendar, DeckPage.Notifications })
        {
            SelectPage(DeckPage.Usage); SelectPage(page);
            if (page == DeckPage.Weather) PresentWeather();
            await Settle();
            if (page == DeckPage.Monitor) FeedMonitor();
            var whole = Capture(1);
            var at = island.TranslatePoint(new Point(0, 0), _stage);
            var crop = new System.Windows.Media.Imaging.CroppedBitmap(whole, new Int32Rect((int)at.X, (int)at.Y,
                (int)Math.Min(island.ActualWidth, whole.PixelWidth - at.X), (int)Math.Min(island.ActualHeight, whole.PixelHeight - at.Y)));
            var path = Path.Combine(folder, $"Screenshot {page}.png");
            Write(crop, path);
            File.SetLastWriteTime(path, DateTime.Now.AddMinutes(-minutes)); minutes += 7;
            _captures.Add(new FileInfo(path));
        }
    }

    private void ReplaceCaptures()
    {
        var content = (DependencyObject)_deck.FindName("CaptureContent")!;
        var cards = Descendants<System.Windows.Controls.Primitives.UniformGrid>(content).First();
        cards.Children.Clear();
        foreach (var file in _captures) cards.Children.Add((UIElement)Program.Call(_deck, "CaptureCard", [typeof(FileInfo), typeof(CaptureLayout)], file, _settings.CaptureLayout)!);
    }

    // Set after the page is shown: showing the weather resets the reading of a place that changed (App.PresentWeather).
    private void SetReading()
    {
        var place = new WeatherPoint(Loc.T("布加勒斯特", "Bucharest"), 44.43, 26.10);
        var today = DateOnly.FromDateTime(_now.DateTime);
        // Daytime icons whatever the hour, as in the reference screenshot.
        const bool daylight = true;
        Program.SetProperty(app, "CurrentWeather", new WeatherReading(place, -1, 2, daylight, [new(today, 2, 1, -3)])
        {
            Hours = [.. Enumerable.Range(0, 6).Select(i => _now.DateTime.AddHours(i)).Select((hour, i) =>
                new WeatherHour(hour, -1 - i / 2, i < 2 ? 2 : 71, i < 2, i * 5))],
            FeelsLike = -4
        });

    }

    private void StartSpeed()
    {
        Program.Call(_deck, "StartSpeedDemo", []);
        var now = Environment.TickCount64;
        Program.SetField(_deck, "_speedDemoStart", now - 9_000);
        // The dial's tier as it stands after nine seconds of the demo, as in Current().
        ((SpeedTierTracker)Program.Field(_deck, "_speedPageTiers")!).Update(SpeedDemo.Value(9, _settings.SpeedRedline), _settings.SpeedRedline, now - 1_000);
        Program.Call(_deck, "RefreshSpeedPage", []);
    }

    // The collapsed dock with its figures in: the orbs' figures ease in and their width rebuilds the row; then the first system
    // reading only builds it again (AdmitStrip) and the figures come with the next, easing in when animations are on.
    private async Task ReadyCollapsed()
    {
        SetReading(); Refresh();
        await Settle(); StartSpeed(); await Task.Delay(1500);
        await Settle(); FeedMonitor(); await Settle(); FeedMonitor();
        await Task.Delay(800);
    }

    private void FeedMonitor() => Program.Call(_deck, "MonitorUpdated", [typeof(MonitorSnapshot)], MonitorSample());

    private void PresentWeather()
    {
        var day = DateTime.Today;
        string Day(int offset) => day.AddDays(offset).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        int[] codes = [2, 2, 3, 71, 71, 73, 3, 2];
        var weather = new WeatherSnapshot
        {
            Name = Loc.T("布加勒斯特", "Bucharest"), Today = Day(0), FetchedAt = _now, UtcOffsetMinutes = (int)_now.Offset.TotalMinutes,
            Current = new() { Temperature = -1, FeelsLike = -4, Code = 2, IsDay = true, Humidity = 81, WindKmh = 6, WindDirDeg = 90,
                PressureHpa = 1021, VisibilityKm = 14, DewPointC = -4, Uv = 0, CloudPercent = 45 },
            Air = new() { Aqi = 42, AqiGlobal = 42, Pm25 = 11, Pm10 = 19, Standard = "us_aqi" },
            Summary = Loc.T("今晚起有雪，夜间最低 -3°C。", "Snow from this evening. Down to -3°C tonight."),
            Hours = [.. Enumerable.Range(0, 30).Select(i => new HourPoint
            {
                Time = day.AddHours(_now.Hour - 1 + i).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
                Temperature = i < 3 ? -1 : -2 - i % 3 / 2.0, Code = i < 3 ? 2 : i < 12 ? 71 : 3, RainProb = i < 3 ? 0 : i < 12 ? 10 + i * 2 % 15 : 5,
                Humidity = 80 + i % 6, WindKmh = 6 + i % 4
            })],
            Days = [.. Enumerable.Range(-1, 8).Select(i => new DayPoint
            {
                Date = Day(i), HighC = 1 + i % 3, LowC = -3 - i % 2, Code = codes[i + 1], RainProb = codes[i + 1] >= 71 ? 60 : 10,
                Sunrise = day.AddDays(i).AddHours(7.6).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
                Sunset = day.AddDays(i).AddHours(16.58).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture),
                UvMax = 1, WindMaxKmh = 14, Humidity = 78, MoonPhase = "Waning crescent"
            })]
        };
        Program.Call(Program.Field(_deck, "_weatherView")!, "Present", [typeof(WeatherSnapshot), typeof(bool), typeof(bool), typeof(string)], weather, false, false, null);
    }

    private void WeatherPane(string pane)
    {
        var view = Program.Field(_deck, "_weatherView")!;
        var method = view.GetType().GetMethod("SetPane", Program.Any)!;
        method.Invoke(view, [Enum.Parse(method.GetParameters()[0].ParameterType, pane)]);
    }
}
