using DeckIsland.Core.Agenda;
using DeckIsland.Core.Notices;

namespace DeckIsland.Core;

// Showcase mode (`DeckIsland.exe --showcase`), for README and GitHub captures: its own data folder and single-instance names, so the
// user's settings are never read or written and the running DeckIsland is left alone, and invented content wherever a private value
// would show (calendar, notices, Wi-Fi, weather, music, quotas, GitHub, screen time...). Every use is guarded by On; off, nothing changes.
// The sample readings Settings → Dock → Widgets draws on its cards live here too, so the two never drift apart.
public static class Showcase
{
    public const string Switch = "--showcase";
    public const string FolderName = "DeckIsland-Showcase";

    // Set once, first thing in Main, before any data folder is chosen.
    public static bool On { get; set; }

    // %LOCALAPPDATA%\DeckIsland, or the showcase's own folder beside it.
    public static string DataFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), On ? FolderName : "DeckIsland");

    // Added to the single-instance names, so a showcase neither hands off to nor blocks the user's own DeckIsland.
    public static string InstanceTag => On ? "Showcase." : "";

    // ---- Network, sound, devices ----

    public const string Ssid = "Example Wi-Fi";
    public const string Address = "192.168.1.20";
    public const int Volume = 64, Brightness = 72;

    public static readonly IReadOnlyList<(string Ssid, bool Secured, int Bars)> WifiNetworks =
        [(Ssid, true, 4), ("Lorem Ipsum 5G", true, 3), ("Cafe Example", false, 3), ("Dolor Sit Amet", true, 2), ("Guest Network", false, 1)];

    public static readonly IReadOnlyList<(string Name, bool Connected, bool Audio, bool Phone)> Bluetooth =
        [("Studio Headphones", true, true, false), ("Example Phone", false, false, true), ("Desk Keyboard", true, false, false), ("Travel Mouse", false, false, false)];

    public static readonly IReadOnlyList<DeviceBattery> Devices =
    [
        new("mouse", "MX Master 3S", DeviceKind.Mouse, DeviceSource.Logitech, 64),
        new("phones", "WH-1000XM5", DeviceKind.Headphones, DeviceSource.Sony, 18),
        new("keys", "Keyboard", DeviceKind.Keyboard, DeviceSource.Bluetooth, 82),
    ];

    // A window's title becomes its program's name, so no document or page name shows.
    public static string WindowTitle(string exe) => Path.GetFileNameWithoutExtension(exe) is { Length: > 0 } name ? char.ToUpperInvariant(name[0]) + name[1..] : "Window";

    // ---- Weather ----

    public static readonly WeatherPoint Place = new("Lisbon", 38.72, -9.14);

    public static WeatherReading Weather(WeatherPoint place)
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        var days = Enumerable.Range(0, 5).Select(i => new WeatherDay(today.AddDays(i), new[] { 2, 1, 61, 3, 0 }[i], 21 + i % 3, 13 + i % 2, 20,
            Sunrise: today.AddDays(i).ToDateTime(new TimeOnly(6, 42)), Sunset: today.AddDays(i).ToDateTime(new TimeOnly(19, 18)))).ToList();
        var hour = DateTime.Today.AddHours(DateTime.Now.Hour);
        return new WeatherReading(place, 18, 2, true, days)
        {
            Hours = [.. Enumerable.Range(0, 6).Select(i => new WeatherHour(hour.AddHours(i), 18 + i % 3, new[] { 2, 1, 1, 3, 2, 2 }[i], true, 10))],
            WindSpeed = 12, WindDirection = 240, FeelsLike = 17, Humidity = 58,
        };
    }

    // ---- System readings ----

    private const ulong Gb = 1UL << 30;
    private static readonly StorageDrive SampleDrive = new(0, "NVMe", [new StorageVolume("C:\\", "Windows", 512 * Gb, 214 * Gb), new StorageVolume("D:\\", "Data", 2048 * Gb, 140 * Gb), new StorageVolume("E:\\", "Games", 128 * Gb, 31 * Gb)]);
    private static readonly ProcessList SampleProcesses = new(
        [new ProcessSample(1, "Code", 96, 1_600_000_000), new ProcessSample(2, "Chrome", 48, 2_100_000_000), new ProcessSample(3, "Spotify", 16, 420_000_000)],
        [new ProcessSample(2, "Chrome", 48, 2_100_000_000), new ProcessSample(1, "Code", 96, 1_600_000_000), new ProcessSample(4, "Teams", 8, 900_000_000)]);

    public static MonitorSnapshot SampleMonitor()
    {
        IReadOnlyList<double> Wave(double mid, double swing, double step) => [.. Enumerable.Range(0, 40).Select(i => Math.Max(0, mid + swing * Math.Sin(i * step)))];
        var cores = Enumerable.Range(0, 8).Select(i => new CoreSample(i, 0, default, i, 0.32, Reading<double>.Of(3200), 4800)).ToList();
        return new MonitorSnapshot(DateTimeOffset.Now, 8,
            Reading<CpuSample>.Of(new CpuSample(cores, Reading<double>.Of(3200)) { Temperature = 54 }),
            Reading<MemorySample>.Of(new MemorySample(16 * Gb, (ulong)(9.6 * Gb), 20 * Gb, 32 * Gb)),
            Reading<NetworkSample>.Of(new NetworkSample(2.4e6, 3.1e5)),
            Reading<GpuSample>.Of(new GpuSample(0.18, Reading<ulong>.Of(2 * Gb)) { Temperature = 47 }),
            Reading<ProcessList>.Of(SampleProcesses))
        {
            CpuHistory = Wave(0.32, 0.12, 0.5), DownHistory = Wave(2e6, 1.2e6, 0.7), UpHistory = Wave(3e5, 2e5, 0.9),
            Storage = [SampleDrive],
            Battery = Reading<BatterySample>.Of(new BatterySample(76, BatteryState.Discharging, 1)),
        };
    }

    // The live readings keep moving; only the program names and the drives' labels and sizes are invented.
    public static MonitorSnapshot Monitor(MonitorSnapshot real) =>
        !On ? real : real with { Processes = Reading<ProcessList>.Of(SampleProcesses), Storage = real.Storage.Count == 0 ? [] : [SampleDrive] };

    // ---- Music ----

    private static readonly TimeSpan SongLength = TimeSpan.FromSeconds(232);

    // An invented song that plays on a loop: the position starts again at each song length, so the record stays equal in between.
    public static MediaTrack Track(DateTimeOffset now)
    {
        var start = new DateTimeOffset(now.UtcTicks - now.UtcTicks % SongLength.Ticks, TimeSpan.Zero);
        return new MediaTrack
        {
            Id = "showcase:player", Source = "Showcase", Title = "Golden Hour Drive", Artist = "The Example Band", Album = "Lorem Ipsum",
            State = MediaState.Playing, CanToggle = true, CanPrevious = true, CanNext = true, CanSeek = true, CanShuffle = true, CanRepeat = true,
            Start = TimeSpan.Zero, End = SongLength, MaxSeek = SongLength, ReportedPosition = TimeSpan.Zero, PositionAt = start, Rate = 1,
        };
    }

    // ---- AI quotas ----

    public static List<ProviderSnapshot> Usage(DateTimeOffset now)
    {
        DateTimeOffset In(double days, double hours, double minutes) => now.AddDays(days).AddHours(hours).AddMinutes(minutes);
        ProviderSnapshot Snapshot(ProviderId id, string plan, int seed, string model, long tokens, decimal cost, params Quota[] quotas) => new(id)
        {
            Plan = plan, Quotas = [.. quotas], LiveQuota = true, QuotaTime = now, UsageAvailable = true, UsageStart = now.LocalDateTime.Date.AddDays(-29),
            StatusLabel = Loc.T("已连接", "Connected"), Status = Loc.T("已连接", "Connected"), Entries = Entries(now, seed, model, tokens, cost),
        };
        return
        [
            Snapshot(ProviderId.Claude, "max", 1, "claude-opus-5-5", 26_400_000, 17.84m, new Quota("5 小时额度", 34, In(0, 2, 13), 300), new Quota("每周额度", 58, In(3, 5, 0), 10080)),
            Snapshot(ProviderId.Codex, "plus", 2, "gpt-5.5-codex", 11_200_000, 6.37m, new Quota("5 小时额度", 22, In(0, 3, 41), 300), new Quota("每周额度", 41, In(4, 2, 0), 10080)),
            Snapshot(ProviderId.Cursor, "pro", 3, "auto", 3_900_000, 2.41m, new Quota("Cursor 模型", 76, In(12, 6, 0)), new Quota("其他模型", 18, In(12, 6, 0))),
        ];
    }

    // A week of records: today's add up to the given totals, the days before hold a little less.
    private static List<TokenEntry> Entries(DateTimeOffset now, int seed, string model, long todayTokens, decimal todayCost)
    {
        var random = new Random(seed);
        var today = now.LocalDateTime.Date;
        double hours = Math.Max(.5, (now.LocalDateTime - today).TotalHours - .1);
        var result = new List<TokenEntry>();
        for (int day = 0; day < 7; day++)
        {
            double factor = day == 0 ? 1 : .6 + random.NextDouble() * .5;
            for (int i = 0; i < 6; i++)
            {
                long total = (long)(todayTokens * factor / 6), output = total / 40, input = total / 12, write = total / 20;
                var time = day == 0 ? today.AddHours(hours * (i + .5) / 6) : today.AddDays(-day).AddHours(9 + i * 2);
                result.Add(new TokenEntry($"showcase:{seed}:{day}:{i}", new DateTimeOffset(time), model, input, total - output - input - write, write, 0, output,
                    Math.Round(todayCost * (decimal)factor / 6, 4)));
            }
        }
        return result;
    }

    // ---- Calendar, to-dos, notes ----

    public static AgendaData Agenda(DateTime now)
    {
        var day = now.Date;
        var today = DateOnly.FromDateTime(day);
        // Half-hour steps from now (from 19:00 late in the day), so the day's list shows what is still ahead and stays within today.
        var from = now < day.AddHours(19) ? now : day.AddHours(19);
        DateTime Soon(double hours) => day.AddMinutes(Math.Round((from.AddHours(hours) - day).TotalMinutes / 30) * 30);
        return new AgendaData
        {
            Events =
            [
                new() { Id = "showcase-standup", Title = "Team stand-up", Start = day.AddHours(9.5), End = day.AddHours(9.75), Repeat = AgendaRepeat.Weekdays, Created = day },
                new() { Id = "showcase-review", Title = "Design review", Start = Soon(1), End = Soon(2), Detail = "Lorem ipsum dolor sit amet", Created = day },
                new() { Id = "showcase-call", Title = "Call with Sam Rivera", Start = Soon(3), End = Soon(3.5), Detail = "meet.example.com/lorem", Created = day },
                new() { Id = "showcase-lunch", Title = "Lunch in Lisbon", Start = day.AddDays(1).AddHours(12.5), End = day.AddDays(1).AddHours(13.5), Created = day },
                new() { Id = "showcase-demo", Title = "Project demo", Start = day.AddDays(1).AddHours(15), End = day.AddDays(1).AddHours(16), Created = day },
            ],
            Todos =
            [
                new() { Id = "showcase-t1", Text = "Send the slides to Sam", Day = today, Created = day },
                new() { Id = "showcase-t2", Text = "Renew example.com", Day = today, Due = today.AddDays(2), Created = day },
                new() { Id = "showcase-t3", Text = "Lorem ipsum dolor sit", Day = today, Created = day },
                new() { Id = "showcase-t4", Text = "Water the plants", Day = today, Done = true, DoneAt = day.AddHours(8), Created = day },
            ],
            Notes = new() { [today] = "Lorem ipsum dolor sit amet.\nAsk Sam about the venue." },
            RemindedTo = now,
        };
    }

    // ---- Notices ----

    public static IReadOnlyList<NoticeInput> Notices(DateTimeOffset now)
    {
        NoticeInput Notice(string app, string name, string title, string body, double minutes, NoticeCategory category = NoticeCategory.Message, string context = "") => new()
        {
            Origin = NoticeOrigin.Cli, AppKey = "cli:showcase-" + app, AppName = name, InstanceKey = "showcase:" + app, Title = title, Body = body,
            CreatedAt = now.AddMinutes(-minutes), Category = category, Context = context, Level = NoticeLevel.Silent,
        };
        return
        [
            Notice("mail", "Mail", "Lunch on Friday?", "Sam Rivera: Lorem ipsum dolor sit amet, 12:30 works for me.", 95, context: "Inbox"),
            Notice("calendar", "Calendar", "Design review", "Tomorrow 10:00 – 11:00 · Room 3", 64, NoticeCategory.Info),
            Notice("ci", "Example CI", "Build passed", "main · release · 3m 12s", 23, NoticeCategory.Success),
            Notice("chat", "Chat", "Alex Example", "Consectetur adipiscing elit, see you there!", 8),
        ];
    }

    // ---- Widgets ----

    public const string GithubUser = "octo-demo";

    // A year of invented contributions ending today: busier on weekdays, quiet some weeks.
    public static IReadOnlyList<GithubDay> Contributions(DateOnly today)
    {
        var random = new Random(7);
        var first = today.AddDays(-7 * 52 - (int)today.DayOfWeek);
        return [.. Enumerable.Range(0, today.DayNumber - first.DayNumber + 1).Select(i =>
        {
            var date = first.AddDays(i);
            bool weekend = date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
            int count = random.NextDouble() < (weekend ? 0.25 : 0.8) ? random.Next(1, weekend ? 4 : 14) : 0;
            return new GithubDay(date, count, count == 0 ? 0 : count < 3 ? 1 : count < 6 ? 2 : count < 10 ? 3 : 4);
        })];
    }

    // The exchange source's own format (lei per unit), with invented rates.
    public static string RatesJson(DateOnly today) =>
        $$$"""{"date":"{{{today:yyyy-MM-dd}}}","quote":"RON","rates":{"EUR":4.9750,"USD":4.3120,"GBP":5.8040,"CHF":5.3310,"100JPY":2.9150}}""";

    // Seconds per app and per hour of today so far.
    public static Dictionary<string, int> ScreenTimeApps => new() { ["Visual Studio Code"] = 252 * 60, ["Chrome"] = 141 * 60, ["Figma"] = 76 * 60, ["Explorer"] = 34 * 60, ["Spotify"] = 22 * 60 };
    public static List<int> ScreenTimeHours(DateTime now) => [.. Enumerable.Range(0, 24).Select(hour => hour < 9 || hour > now.Hour ? 0 : hour is 12 or 13 ? 1500 : 2700 + hour % 3 * 300)];
}
