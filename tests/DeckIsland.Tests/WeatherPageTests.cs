using System.Globalization;
using DeckIsland.Core;

// The weather page's rules: the one-sentence summary, the next two hours' precipitation, how readings are written, the warnings'
// names and tones, and the conversion of the first weather page's settings.
// Ported from BrimDeck (BrimDeck-Example), adapted to DeckIsland.
static class WeatherPageTests
{
    public static void Run(Action<string, bool> check)
    {
        string language = Loc.Language;
        try
        {
            Loc.Use(Loc.Chinese);
            Summary(check);
            Rain(check);
            Text(check);
            Loc.Use(Loc.English);
            English(check);
        }
        finally { Loc.Use(language); }
        Settings(check);
        Alerted(check);
        RomanianAlerts(check);
    }

    private static void RomanianAlerts(Action<string, bool> check)
    {
        string language = Loc.Language;
        try { Loc.Use(Loc.Chinese); RomanianFeed(check); Loc.Use(Loc.English); RomanianEnglish(check); }
        finally { Loc.Use(language); }
    }

    private static void RomanianEnglish(Action<string, bool> check)
    {
        const string feed = """
            {"type":"FeatureCollection","features":[
              {"properties":{"id":"gis","status":"active","feed":"nowcasting_gis","level":0,"message_text":"Județul Ialomiţa: Urziceni;","onset":"2026-12-22T23:00:00+02:00","first_seen":"2026-12-22T22:54:00+02:00","expires":"2026-12-23T05:00:00+02:00",
                "extra":{"raw_fields":{"avertizareNivelDenumire":"Galben","fenomenAvertizat":"Ceață ce determină vizibilitate redusă, local sub 200 m și izolat sub 50 m."}}},
               "geometry":{"type":"Polygon","coordinates":[[[25,44],[27,44],[27,45],[25,45],[25,44]]]}},
              {"properties":{"id":"text","status":"active","feed":"nowcasting","level":1,"phenomena":"Ceață ce determină vizibilitate redusă, local sub 200 m și izolat sub 50 m.","area_text":"Mun. București ;<br>Județul Prahova: Mizil;","expires":"2026-12-23T05:00:00+02:00"},"geometry":null}
            ]}
            """;
        var now = new DateTimeOffset(2026, 12, 22, 23, 30, 0, TimeSpan.FromHours(2));
        var found = RomanianWarnings.Parse(feed, new City("Gruiu · Ilfov", 44.74, 26.18), now);
        check("An ANM nowcast reads in English, names its level, times and every county",
            found is [{ } fog]
            && WeatherText.WarningName(fog) == "Warning: Fog"
            && fog.Text == "Fog. Visibility locally below 200 m, in isolated spots below 50 m."
            && WeatherText.WarningFacts(fog, now.Offset) == ("Yellow Warning: Level 1", "From: Dec 22, 10:54 PM - Until: Dec 23, 5:00 AM", "Counties: Ialomița, București, Prahova"));
        const string bulletin = """
            {"type":"FeatureCollection","features":[
              {"properties":{"id":"snow","status":"active","feed":"general","level":3,"phenomena":"ninsori","message_text":"Text","issued":"2026-12-20T10:00:00+02:00","onset":"2026-12-22T20:00:00+02:00","expires":"2026-12-23T05:00:00+02:00"},
               "geometry":{"type":"Polygon","coordinates":[[[25,44],[27,44],[27,45],[25,45],[25,44]]]}}
            ]}
            """;
        check("An ANM bulletin issued days ahead runs from its start, not its issue",
            RomanianWarnings.Parse(bulletin, new City("Gruiu · Ilfov", 44.74, 26.18), now) is [{ } snow]
            && WeatherText.WarningFacts(snow, now.Offset) == ("Red Warning: Level 3", "From: Dec 22, 8:00 PM - Until: Dec 23, 5:00 AM", ""));
    }

    private static void RomanianFeed(Action<string, bool> check)
    {
        static int Count(string area, string name) => RomanianWarnings.Parse(
            $$"""{"type":"FeatureCollection","features":[{"properties":{"id":"a","status":"active","feed":"nowcasting","level":1,"area_text":"{{area}}","expires":"2026-12-23T05:00:00+02:00"},"geometry":null}]}""",
            new City(name, 44.74, 26.18), new DateTimeOffset(2026, 12, 22, 23, 0, 0, TimeSpan.FromHours(2)))!.Count;
        check("A text nowcast reaches a city through its whole county or its listed places, not through another town",
            Count("Județul Ilfov ;<br>", "Gruiu · Ilfov") == 1
            && Count("Județul Ilfov: Snagov, Gruiu;", "Gruiu · Ilfov") == 1
            && Count("Județul Ilfov: Snagov;", "Gruiu · Ilfov") == 0
            && Count("Județul Olt ;<br>Județul Prahova: Gruiu;", "Gruiu · Ilfov") == 0);
        var bucharest = new City("București · România", 44.43, 26.10) { CountryCode = "RO" };
        var cluj = new City("Cluj-Napoca · România", 46.77, 23.59);
        var now = new DateTimeOffset(2026, 12, 7, 14, 20, 0, TimeSpan.FromHours(2));
        const string feed = """
            {"type":"FeatureCollection","features":[
              {"properties":{"id":"ice","status":"active","level":2,"phenomena":"Polei","expires":"2026-12-07T17:00:00+02:00"},
               "geometry":{"type":"MultiPolygon","coordinates":[[[[25,44],[27,44],[27,45],[25,45],[25,44]]]]}},
              {"properties":{"id":"ice","status":"active","level":2,"expires":"2026-12-07T17:00:00+02:00"},
               "geometry":{"type":"Polygon","coordinates":[[[25,44],[27,44],[27,45],[25,45],[25,44]]]}},
              {"properties":{"id":"fog","status":"active","feed":"nowcasting","level":1,"phenomena":"Ceață","area_text":"Municipiul București<br>","expires":"2026-12-07T17:00:00+02:00"},"geometry":null},
              {"properties":{"id":"outside","status":"active","feed":"nowcasting","area_text":"Bucureștii Noi","expires":"2026-12-07T17:00:00+02:00"},"geometry":null},
              {"properties":{"id":"expired","status":"active","feed":"nowcasting","area_text":"București","expires":"2026-12-07T14:00:00+02:00"},"geometry":null}
            ]}
            """;
        var warnings = RomanianWarnings.Parse(feed, bucharest, now);
        check("ANM warnings select the right polygons or explicitly named Bucharest nowcasts, exclude expired items and deduplicate IDs",
            warnings is [{ Id: "ice", Level: "orange" }, { Id: "fog", Title: "Ceață", Text: "Ceață" }]
            && RomanianWarnings.Parse(feed, bucharest with { Name = "Sector 1 · București · România" }, now) is { Count: 2 }
            && RomanianWarnings.Parse(feed, cluj, now) is { Count: 0 }
            && RomanianWarnings.Parse("""{"type":"FeatureCollection","features":[]}""", bucharest, now) is { Count: 0 }
            && RomanianWarnings.Parse("{}", bucharest, now) is null);
        const string nowcasts = """
            {"type":"FeatureCollection","features":[
              {"properties":{"id":"gis","status":"active","feed":"nowcasting_gis","level":0,"phenomena":null,"message_text":"Județul Ialomița: Urziceni;","expires":"2026-12-07T17:00:00+02:00",
                "extra":{"raw_fields":{"avertizareNivelDenumire":"Galben","fenomenAvertizat":"Local, ceață ce determină vizibilitate redusă, izolat sub 50 m."}}},
               "geometry":{"type":"Polygon","coordinates":[[[25,44],[27,44],[27,45],[25,45],[25,44]]]}},
              {"properties":{"id":"text","status":"active","feed":"nowcasting","level":1,"phenomena":"Local, ceață ce determină vizibilitate redusă, izolat sub 50 m.","area_text":"Mun. București","expires":"2026-12-07T17:00:00+02:00"},"geometry":null}
            ]}
            """;
        check("An ANM GIS nowcast names its hazard and level instead of a list of places, once across both nowcast feeds",
            RomanianWarnings.Parse(nowcasts, bucharest, now) is
                [{ Id: "gis", Title: "Ceață", Level: "yellow", Text: "Local, ceață ce determină vizibilitate redusă, izolat sub 50 m." }]);
        check("An ANM nowcast's headline keeps wind ranges whole and drops lead-ins and where-clauses",
            RomanianWarnings.Headline("Vânt cu rafale de 70...80 km/h.") == "Vânt cu rafale de 70...80 km/h"
            && RomanianWarnings.Headline("Local şi izolat ceață.") == "Ceață"
            && RomanianWarnings.Headline("Izolat, în zona de munte, lapoviță ce depune polei.") == "Lapoviță"
            && RomanianWarnings.Headline("În intervalul menționat se vor semnala: averse torențiale, grindină.") == "Averse torențiale");
        check("Warning routing selects ANM for Romania while Open-Meteo remains the forecast provider",
            WeatherSources.Owner(WeatherDomain.Warning, bucharest, new(), WeatherSettings.AutoSource)?.Info.Id == "anm"
            && WeatherSources.Owner(WeatherDomain.Hourly, bucharest, new(), WeatherSettings.AutoSource)?.Info.Id == "openmeteo"
            && WeatherSources.Owner(WeatherDomain.Warning, new City("Berlin", 52.52, 13.40), new(), WeatherSettings.AutoSource) is null);

        var forecast = new WeatherSnapshot
        {
            TimeZoneId = "Europe/Bucharest",
            Hours =
            [
                new() { Time = "2026-12-07T14:00", PrecipMm = 1 },
                new() { Time = "2026-12-07T15:00", PrecipMm = 0 },
                new() { Time = "2026-12-07T16:00", PrecipMm = 1, Code = 71 },
                new() { Time = "2026-12-07T17:00", PrecipMm = 0 }
            ]
        };
        check("Hourly precipitation belongs to the preceding hour and snow within two hours can trigger an alert",
            WeatherSummary.HourlyAlertOutlook(forecast, now) is { StartsIn: 40, Snow: true, BarMinutes: 60 });
        forecast.Hours[1].PrecipMm = null;
        check("An unknown current hour does not establish a rain onset", WeatherSummary.HourlyAlertOutlook(forecast, now) is { Any: false });
    }

    // A snapshot of a city at UTC+8 at 14:20 on 2026-11-25, with 24 hours from 14:00.
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 14, 20, 0, TimeSpan.FromHours(8));

    private static WeatherSnapshot Snapshot(Func<int, HourPoint>? hour = null, int? code = 2, double? yesterdayHigh = 18, double todayHigh = 15)
    {
        var start = new DateTime(2026, 11, 25, 14, 0, 0);
        return new WeatherSnapshot
        {
            Name = "五常街道 · 余杭区 · 杭州市", Today = "2026-11-25", TimeZoneId = "", UtcOffsetMinutes = 480, FetchedAt = Now,
            Current = new CurrentPart { Temperature = 13, FeelsLike = 12, Code = code, IsDay = true },
            Hours = Enumerable.Range(0, 24).Select(i =>
            {
                var point = hour?.Invoke(i) ?? new HourPoint { Code = 2, Temperature = 13 - Math.Min(i, 12) * .5, RainProb = 0 };
                point.Time = start.AddHours(i).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);
                return point;
            }).ToArray(),
            Days =
            [
                new DayPoint { Date = "2026-11-24", HighC = yesterdayHigh, LowC = 9 },
                new DayPoint { Date = "2026-11-25", HighC = todayHigh, LowC = 7, Code = 2 },
                new DayPoint { Date = "2026-11-26", HighC = 12, LowC = 8, Code = 61 }
            ]
        };
    }

    private static MinutePoint[] Minutes(Func<int, double> precip, int span = 5)
        => Enumerable.Range(0, 120 / span).Select(i => new MinutePoint
        {
            Time = Now.AddMinutes(-Now.Minute % span + i * span).ToString("yyyy-MM-ddTHH:mmzzz", CultureInfo.InvariantCulture),
            Precip = precip(i), SpanMinutes = span
        }).ToArray();

    private static void Summary(Action<string, bool> check)
    {
        var plain = Snapshot();
        string sentence = WeatherSummary.Sentence(plain, Now, TemperatureUnit.Celsius);
        check("Weather summary: no precipitation, the night's low and a cooler day than yesterday",
            sentence == "24 小时内无降水。夜间降到 7°C，比昨天低 3°C。");
        var clearing = Snapshot(i => new HourPoint { Code = i >= 3 ? 0 : 2, Temperature = 13, RainProb = 0 }, yesterdayHigh: 15);
        check("Weather summary: the sky turning clear is said with its time of day",
            WeatherSummary.Sentence(clearing, Now, TemperatureUnit.Celsius).StartsWith("今天多云，傍晚起转晴。", StringComparison.Ordinal));
        var showers = Snapshot(i => new HourPoint { Code = i == 4 ? 61 : 2, Temperature = 12, RainProb = i == 4 ? 70 : 10 }, yesterdayHigh: 15);
        check("Weather summary: rain later today is said from its hour",
            WeatherSummary.Sentence(showers, Now, TemperatureUnit.Celsius).StartsWith("傍晚起有雨。", StringComparison.Ordinal));
        var small = Snapshot(yesterdayHigh: 17);
        check("Weather summary: a difference under 3 degrees from yesterday is not said",
            !WeatherSummary.Sentence(small, Now, TemperatureUnit.Celsius).Contains("昨天", StringComparison.Ordinal));
        var fahrenheit = WeatherSummary.Sentence(plain, Now, TemperatureUnit.Fahrenheit);
        check("Weather summary: Fahrenheit converts the low and the difference", fahrenheit.Contains("45°F", StringComparison.Ordinal) && fahrenheit.Contains("低 5°F", StringComparison.Ordinal));
        var own = Snapshot();
        own.Summary = "今天多云，最高 15 度";
        check("Weather summary: the source's own sentence stands for the rules, the difference from yesterday after it",
            WeatherSummary.Sentence(own, Now, TemperatureUnit.Celsius) == "今天多云，最高 15 度。比昨天低 3°C。");
        own.Minutes = Minutes(i => i >= 5 && i < 17 ? .2 : 0);
        check("Weather summary: rain within two hours still comes before the source's sentence",
            WeatherSummary.Sentence(own, Now, TemperatureUnit.Celsius) is var rainy && rainy.Contains("分钟后开始下雨", StringComparison.Ordinal) && rainy.Contains("夜间降到", StringComparison.Ordinal) && !rainy.Contains("最高 15 度", StringComparison.Ordinal));
    }

    private static void Rain(Action<string, bool> check)
    {
        var rain = Snapshot();
        rain.Minutes = Minutes(i => i >= 5 && i < 17 ? .2 : 0);
        var outlook = WeatherSummary.Outlook(rain, Now);
        check("Rain outlook: 24 five-minute bars, starting and stopping", outlook is { Bars.Length: 24, StartsIn: > 0, StopsIn: > 0, Raining: false });
        check("Rain alert words", outlook is { } o && WeatherSummary.RainAlert(o) == $"{o.StartsIn} 分钟后有雨");
        check("Weather summary: rain within two hours is said from the minutes",
            WeatherSummary.Sentence(rain, Now, TemperatureUnit.Celsius).Contains("分钟后开始下雨", StringComparison.Ordinal));
        rain.MinuteSummary = "未来两小时有小雨";
        check("Weather summary: QWeather's own words for its minutes are used as they are",
            WeatherSummary.Sentence(rain, Now, TemperatureUnit.Celsius).StartsWith("未来两小时有小雨。", StringComparison.Ordinal));
        var quarters = Snapshot();
        quarters.Minutes = Minutes(i => i >= 2 ? .5 : 0, 15);
        var fifteen = WeatherSummary.Outlook(quarters, Now);
        check("Rain outlook: Open-Meteo's fifteen-minute values make 8 bars, and the alert counts whole spans",
            fifteen is { Bars.Length: 8, StartsIn: 30, BarMinutes: 15 } && WeatherSummary.RainAlert(fifteen) == "30 分钟后有雨");
        check("Rain outlook: a bar holds the millimetres of its own span", fifteen is { } f && Math.Abs(f.Bars[2] - .5) < 1e-9 && f.Bars[0] == 0);
        // The AMS rates, a quarter for fifteen-minute bars.
        var abroad = RainLevels.For(15);
        check("Rain grades elsewhere: fifteen-minute bars, a grade above a quarter of the hourly rate",
            new[] { .1, .625, .63, 1.9, 1.91 }.Select(amount => RainLevels.Of(abroad, amount)).SequenceEqual([0, 0, 1, 1, 2]));
        var dry = Snapshot();
        dry.Minutes = Minutes(_ => 0, 15);
        check("Rain outlook: dry minutes give no precipitation", WeatherSummary.Outlook(dry, Now) is { Any: false });
        check("Rain outlook: no minutes give no outlook", WeatherSummary.Outlook(Snapshot(), Now) is null);
        var now = Snapshot();
        now.Minutes = Minutes(i => i < 3 ? 1 : 0);
        check("Rain outlook: rain under way stops within the window", WeatherSummary.Outlook(now, Now) is { Raining: true, StopsIn: 15 });
    }

    private static void Text(Action<string, bool> check)
    {
        check("Degrees round half away from zero, never show -0 and carry their unit", WeatherText.Degree(-0.4, TemperatureUnit.Celsius) == "0°C" && WeatherText.Degree(-17.5, TemperatureUnit.Celsius) == "-18°C");
        check("Fahrenheit", WeatherText.Degree(13, TemperatureUnit.Fahrenheit) == "55°F" && WeatherText.Figure(13, TemperatureUnit.Fahrenheit) == "55");
        check("A day's range has one unit", WeatherText.Range(7, 15, TemperatureUnit.Celsius) == "7～15°C" && WeatherText.Range(-12.4, -3, TemperatureUnit.Celsius) == "-12～-3°C"
            && WeatherText.Range(null, 15, TemperatureUnit.Celsius) == "15°C" && WeatherText.Range(null, null, TemperatureUnit.Celsius) is null);
        check("Wind on the Beaufort scale", WeatherText.Wind(15, null, 45, null, WindUnit.Scale) == "东北 3 级" && WeatherText.Wind(15, null, 45, 4, WindUnit.Scale, wind: true) == "东北风 4 级");
        check("Wind in a speed", WeatherText.Wind(19.3, "W", null, null, WindUnit.Mph) == "西 12 mph");
        check("Pressure and distance follow the temperature unit", WeatherText.Pressure(1019, TemperatureUnit.Fahrenheit) == "30.09 inHg" && WeatherText.Pressure(1021, TemperatureUnit.Celsius) == "1021 hPa"
            && WeatherText.Distance(16.1, TemperatureUnit.Fahrenheit) == "10 mi");
        check("UV levels", WeatherText.Uv(2) == "2 弱" && WeatherText.Uv(7.4) == "7 强");
        check("Air quality levels", WeatherText.AirLevel(45) == "优" && WeatherText.AirLevel(500) == "严重");
        check("A day turning to rain", WeatherText.DayCondition(new DayPoint { Code = 2, NightCode = 61 }) == "多云转小雨");
        var yellow = new WarningItem { Type = "大风", Level = "yellow", Title = "杭州市气象台发布大风黄色预警" };
        check("Warning names and tones", WeatherText.WarningName(yellow) == "大风黄色预警" && WeatherText.Tone(yellow) == WarningTone.Yellow
            && WeatherText.Tone(new WarningItem { Level = "severe" }) == WarningTone.Orange && WeatherText.Tone(new WarningItem { Level = "red" }) == WarningTone.Red);
        var past = new WarningItem { Type = "暴雪", Level = "red", ExpireTime = Now.AddHours(-1) };
        check("Expired warnings are left out, the most severe comes first",
            WeatherText.Active([yellow, past, new WarningItem { Type = "寒潮", Level = "orange" }], Now).Select(w => w.Type).SequenceEqual(["寒潮", "大风"]));
        check("Moon phase on a full moon", WeatherText.MoonPhase(new DateOnly(2026, 11, 24)) is "满月" or "盈凸月");
        var coastal = new WarningItem { Type = "Coastal Flood Warning", Level = "moderate" };
        check("Warnings in English: the event is its own name, its severity its tone, the others counted after it",
            WeatherText.WarningName(coastal) == "Coastal Flood Warning" && WeatherText.Tone(coastal) == WarningTone.Yellow
            && WeatherText.Tone(new WarningItem { Level = "minor" }) == WarningTone.Blue && WeatherText.Tone(new WarningItem { Level = "extreme" }) == WarningTone.Red
            && WeatherText.WarningCount(2) == " 等 2 条" && WeatherText.WarningCount(1) == "");
        check("Warning text: lines broken at a width are joined, an empty line starts a paragraph",
            WeatherText.Paragraphs("* WHAT...Coastal flooding\nexpected.\n\n* WHERE...Seattle.\r\n").SequenceEqual(["* WHAT...Coastal flooding expected.", "* WHERE...Seattle."]));
        check("NWS warnings keep the event's own words in the Chinese interface too, with no color added",
            WeatherText.WarningName(new WarningItem { Id = "urn:oid:2.49.0.1.840.0.abc.001.1", Type = "Small Craft Hazard", Level = "minor" }) == "Small Craft Hazard");
        var sources = new Dictionary<string, string> { ["Current"] = "中国天气网 + 小米天气", ["Hourly"] = "小米天气", ["Daily"] = "小米天气", ["Warning"] = "小米天气", ["Air"] = "小米天气" };
        check("Footer tooltip: each source text once with its parts, in the page's order",
            WeatherText.SourceList(sources) == "实况：中国天气网 + 小米天气\n逐小时、逐日、空气质量、预警：小米天气");
        check("Footer tooltip: none where one service gives everything",
            WeatherText.SourceList(new Dictionary<string, string> { ["Current"] = "Open-Meteo", ["Daily"] = "Open-Meteo" }) is null && WeatherText.SourceList(new Dictionary<string, string>()) is null);
        check("Haze code", WeatherText.Condition(5) == "霾");
    }

    // The record of alerted warnings, with the time given rather than read from the clock.
    private static void Alerted(Action<string, bool> check)
    {
        static WarningItem Nws(string id, DateTimeOffset? expires = null) => new() { Id = "urn:oid:2.49.0.1.840.0." + id, Type = "Wind Advisory", Sender = "NWS Seattle WA", Level = "minor", ExpireTime = expires };
        string first = WeatherAlerted.Key("id:1", Nws("a.001")), update = WeatherAlerted.Key("id:1", Nws("b.002"));
        check("Warning key: an NWS update under a new number is the same warning; another office's is not",
            first == update && first == "id:1|nws|Wind Advisory|NWS Seattle WA" && first != WeatherAlerted.Key("id:1", new WarningItem { Id = "urn:oid:2.49.0.1.840.0.c", Type = "Wind Advisory", Sender = "NWS Portland OR" }));
        check("Warning key: other sources by their number, else by kind, level and issue time",
            WeatherAlerted.Key("id:1", new WarningItem { Id = "10101-2026", Type = "大风" }) == "id:1|10101-2026"
            && WeatherAlerted.Key("id:1", new WarningItem { Type = "大风", Level = "yellow", IssuedAt = Now }) == "id:1|大风|yellow|" + Now.ToString("O", CultureInfo.InvariantCulture));
        var record = new Dictionary<string, DateTimeOffset>();
        var clock = Now;
        check("Alerted: a warning not in the record is new and is kept until it expires",
            WeatherAlerted.See(record, first, clock.AddHours(6), clock) == WarningSeen.New && record[first] == clock.AddHours(6));
        check("Alerted: while its record runs it is known", WeatherAlerted.See(record, first, clock.AddHours(6), clock.AddHours(2)) == WarningSeen.Known);
        check("Alerted: an update that runs longer extends the record and is not new",
            WeatherAlerted.See(record, first, clock.AddHours(9), clock.AddHours(3)) == WarningSeen.Extended && record[first] == clock.AddHours(9));
        check("Alerted: the same office issuing the same event again after its record ran out is new",
            WeatherAlerted.See(record, first, clock.AddDays(3).AddHours(6), clock.AddDays(3)) == WarningSeen.New && record[first] == clock.AddDays(3).AddHours(6));
    }

    private static void English(Action<string, bool> check)
    {
        check("English summary", WeatherSummary.Sentence(Snapshot(yesterdayHigh: 11), Now, TemperatureUnit.Celsius) == "No rain in the next 24 hours. Down to 7°C tonight, 4°C warmer than yesterday.");
        var chinese = Snapshot(yesterdayHigh: 11);
        chinese.Summary = "今天多云";
        check("English summary: the source's Chinese sentence is left out", WeatherSummary.Sentence(chinese, Now, TemperatureUnit.Celsius) == "No rain in the next 24 hours. Down to 7°C tonight, 4°C warmer than yesterday.");
        check("English range", WeatherText.Range(7.2, 16, TemperatureUnit.Fahrenheit) == "45–61°F");
        check("English hours and clock", WeatherText.Hour(17) == "5 PM" && WeatherText.Hour(0) == "12 AM" && WeatherText.Clock(new DateTime(2026, 1, 1, 7, 2, 0)) == "7:02 AM");
        check("English warning count", WeatherText.WarningCount(3) == " +2");
        check("English warning name", WeatherText.WarningName(new WarningItem { Type = "Gale", Level = "yellow" }) == "Yellow warning: Gale");
        var nws = new WarningItem { Id = "urn:oid:2.49.0.1.840.0.abc.001.1", Type = "Small Craft Hazard", Level = "minor" };
        check("English: NWS warnings keep the event's own words whatever they end in", WeatherText.WarningName(nws) == "Small Craft Hazard");
        check("English wind on the scale", WeatherText.Wind(15, null, 270, null, WindUnit.Scale) == "W force 3");
    }

    private static void Settings(Action<string, bool> check)
    {
        // DeckIsland before the port: one city, shown when ManualWeatherLocation was on, and the unit as a switch.
        var manual = SettingsMigrations.Read("""{"WeatherEnabled":true,"ManualWeatherLocation":true,"WeatherFahrenheit":true,"WeatherCity":{"Name":"Brașov","Region":"Brașov","Country":"Romania","Latitude":45.64,"Longitude":25.59}}""");
        check("Weather settings: the single city becomes the chosen saved city, Fahrenheit the unit",
            manual.WeatherCities is [{ Name: "Brașov · Romania", Latitude: 45.64, Longitude: 25.59 }] && manual.WeatherSelected == 0
            && manual.Weather.Temperature == TemperatureUnit.Fahrenheit && manual.WeatherFahrenheit && manual.ManualWeatherLocation
            && manual.WeatherCity is { Name: "Brașov", Latitude: 45.64 } && manual.Weather.UseLocation && manual.WeatherEnabled);
        var located = SettingsMigrations.Read("""{"WeatherEnabled":true,"ManualWeatherLocation":false,"WeatherFahrenheit":false,"WeatherCity":{"Name":"Cluj-Napoca","Region":"Cluj","Country":"Romania","Latitude":46.77,"Longitude":23.6}}""");
        check("Weather settings: following the location keeps the city saved and shows the current location",
            located.WeatherCities.Count == 1 && located.WeatherSelected == -1 && located.Weather.UseLocation && !located.WeatherFahrenheit && !located.ManualWeatherLocation);
        var none = SettingsMigrations.Read("""{"ManualWeatherLocation":false,"WeatherCity":null}""");
        check("Weather settings: without a city nothing is saved", none.WeatherCities.Count == 0 && none.WeatherSelected == -1);
        var json = System.Text.Json.JsonSerializer.Serialize(manual);
        check("Weather settings: the old members are no longer written, and a saved file reads back the same",
            !json.Contains("\"ManualWeatherLocation\"") && !json.Contains("\"WeatherFahrenheit\"") && !json.Contains("\"WeatherCity\"")
            && SettingsMigrations.Read(json) is { WeatherSelected: 0, WeatherFahrenheit: true, WeatherCities.Count: 1 });
        var chosen = new DeckSettings();
        chosen.WeatherCity = new WeatherCity("Sibiu", "Sibiu", "Romania", 45.79, 24.15);
        chosen.WeatherCity = new WeatherCity("Sibiu", "Sibiu", "Romania", 45.79, 24.15);
        check("Weather settings: a city chosen in the dock is added once and selected", chosen.WeatherCities.Count == 1 && chosen.WeatherSelected == 0);
        chosen.ManualWeatherLocation = false;
        check("Weather settings: turning the manual city off shows the current location and keeps the city", chosen.WeatherSelected == -1 && chosen.WeatherCities.Count == 1);
        var fresh = new WeatherSettings();
        check("Weather settings: automatic forecasts use Open-Meteo", fresh.SourceFor(null) == WeatherSettings.AutoSource
            && WeatherSources.Find(fresh.SourceFor(null)) is OpenMeteoSource);
        var noLocation = SettingsMigrations.Read("""{"Weather":{"UseLocation":false},"WeatherCities":[{"Name":"Sector 1 · București","Latitude":44.45,"Longitude":26.08}],"WeatherSelected":-1}""");
        check("Weather settings: without the current location the first saved city is shown", noLocation.WeatherSelected == 0);
        var many = new DeckSettings { WeatherCities = [.. Enumerable.Range(0, 14).Select(i => new City("c" + i, i, i))], WeatherSelected = 12 };
        many.Normalize();
        check("Weather settings: at most ten cities, a selection cut off falls back to the current location",
            many.WeatherCities.Count == DeckSettings.MaxWeatherCities && many.WeatherSelected == -1);
    }
}
