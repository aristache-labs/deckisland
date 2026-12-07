using System.Globalization;
using System.Text.Json;
using DeckIsland.Core;

namespace DeckIsland.Core;

// Ported from BrimDeck. Single-source aggregation: each domain is asked only of the source that owns it (WeatherSources.Owner);
// one refresh merges the domains into as few requests as possible. Fields the source lacks stay empty.
public static class WeatherAggregator
{
    private static readonly TimeSpan SourceTimeout = TimeSpan.FromSeconds(15);
    // 时光机（昨天一天）单独计时，不与预警/指数共用 15 秒预算。
    private static readonly TimeSpan HistoryTimeout = TimeSpan.FromSeconds(25);
    private sealed record DailySupplement(List<DayPoint> Days, string Name);

    // Two passes: the current conditions, forecast, air and minutes first; history and warnings in the second.
    // progress is called once after the first pass so the view draws before the history arrives.
    public static async Task<WeatherSnapshot> FetchAsync(City city, WeatherSettings settings, string sourceId, CancellationToken token, Action<WeatherSnapshot>? progress = null)
    {
        string requested = sourceId;
        sourceId = WeatherSources.Find(sourceId)?.Info.Id ?? sourceId;
        var owners = Enum.GetValues<WeatherDomain>().ToDictionary(domain => domain, domain => WeatherSources.Owner(domain, city, settings, sourceId));
        var parts = new Dictionary<string, WeatherPart>(StringComparer.Ordinal);

        await FetchRoundAsync(city, settings, owners, parts, deferred: false, token: token);
        if (progress is not null && owners.Any(owner => owner.Value is { } source && IsDeferred(owner.Key, source)))
            progress(Merge(city, requested, sourceId, owners, parts));
        await FetchRoundAsync(city, settings, owners, parts, deferred: true, token: token);
        token.ThrowIfCancellationRequested();
        return Merge(city, requested, sourceId, owners, parts, null, recordHours: true, earlier: null);
    }

    private static bool IsDeferred(WeatherDomain domain, IWeatherSource owner)
        => domain is WeatherDomain.History or WeatherDomain.Warning or WeatherDomain.Indices;

    // The background reading: each domain asked of its owner, merged into one part. Sources names the domains that answered.
    public static async Task<(WeatherPart? Part, Dictionary<string, string> Sources)> FetchPartAsync(City city, WeatherSettings settings, string sourceId,
        IReadOnlyCollection<WeatherDomain> need, CancellationToken token)
    {
        sourceId = WeatherSources.Find(sourceId)?.Info.Id ?? sourceId;
        var groups = need.Distinct()
            .Select(domain => (Domain: domain, Owner: WeatherSources.Owner(domain, city, settings, sourceId)))
            .Where(pair => pair.Owner is not null)
            .GroupBy(pair => pair.Owner!, pair => pair.Domain).ToList();
        var results = await Task.WhenAll(groups.Select(async group => (Source: group.Key, Domains: group.ToList(), Part: await TryAsync(group.Key, city, settings, group.ToList(), token))));
        WeatherPart? merged = null;
        var sources = new Dictionary<string, string>();
        foreach (var (source, domains, part) in results)
        {
            if (part is null) continue;
            merged ??= new WeatherPart();
            string Name(WeatherDomain domain) => part.Credits?.GetValueOrDefault(domain) ?? source.Info.Name;
            if (domains.Contains(WeatherDomain.Current) && part.Current is not null) { merged.Current ??= part.Current; sources[nameof(WeatherDomain.Current)] = Name(WeatherDomain.Current); }
            if (domains.Contains(WeatherDomain.Hourly) && part.Hours is { Count: > 0 }) { merged.Hours ??= part.Hours; sources[nameof(WeatherDomain.Hourly)] = Name(WeatherDomain.Hourly); }
            if (domains.Contains(WeatherDomain.Minutely) && part.Minutes is { Count: > 0 })
            {
                merged.Minutes ??= part.Minutes; merged.MinuteSummary ??= part.MinuteSummary;
                sources[nameof(WeatherDomain.Minutely)] = Name(WeatherDomain.Minutely);
            }
            if (domains.Contains(WeatherDomain.Warning) && part.Warnings is not null) { merged.Warnings ??= part.Warnings; sources[nameof(WeatherDomain.Warning)] = Name(WeatherDomain.Warning); }
            merged.TimeZone ??= part.TimeZone;
        }
        return (merged, sources);
    }

    // 一段取数：把本段的域按负责来源归并，每个来源只发一次请求。
    // 两段都落到同一来源时，后一段结果用 Absorb 按字段补齐，避免把前一段的逐时/空气覆盖掉。
    private static async Task FetchRoundAsync(City city, WeatherSettings settings,
        IReadOnlyDictionary<WeatherDomain, IWeatherSource?> owners, Dictionary<string, WeatherPart> parts,
        bool deferred, CancellationToken token)
    {
        // 历史域单独成组（同来源可能出现两次）：各组各自起算超时预算，历史的分批请求不侵占预警/指数的 15 秒。
        var groups = new Dictionary<(IWeatherSource Source, bool History, bool Air), List<WeatherDomain>>();
        foreach (var (domain, owner) in owners)
        {
            if (owner is null || IsDeferred(domain, owner) != deferred) continue;
            if (domain == WeatherDomain.History && owner is OpenMeteoSource && parts.GetValueOrDefault(owner.Info.Id)?.Days is { Count: > 0 }) continue;
            var key = (owner, domain == WeatherDomain.History, domain == WeatherDomain.Air);
            if (!groups.TryGetValue(key, out var list)) groups[key] = list = [];
            list.Add(domain);
        }
        if (groups.Count == 0) return;
        var results = await Task.WhenAll(groups.Select(async pair =>
            (Id: pair.Key.Source.Info.Id, Part: await TryAsync(pair.Key.Source, city, settings, pair.Value, token, pair.Key.History))));
        foreach (var (id, part) in results)
        {
            if (part is null) continue;
            if (parts.TryGetValue(id, out var existing)) Absorb(existing, part);
            else parts[id] = part;
        }
    }

    // 同一来源分多次返回时把结果并进同一份：能空位补齐的就补，日级数据按日期合并而不是互相覆盖。
    private static void Absorb(WeatherPart target, WeatherPart extra)
    {
        target.TimeZone ??= extra.TimeZone;
        target.Current ??= extra.Current;
        target.Air ??= extra.Air;
        // Hours from two rounds (the forecast, then yesterday's from the history) are joined, the first round's kept.
        if (target.Hours is { Count: > 0 } first && extra.Hours is { Count: > 0 } more)
            target.Hours = [.. first.Concat(more.Where(hour => !first.Any(k => k.Time == hour.Time)))];
        else target.Hours ??= extra.Hours;
        target.Minutes ??= extra.Minutes;
        target.MinuteSummary ??= extra.MinuteSummary;
        target.Warnings ??= extra.Warnings;
        target.Indices ??= extra.Indices;
        if (extra.Days is not { Count: > 0 } incoming) return;
        if (target.Days is not { Count: > 0 }) { target.Days = incoming; return; }
        var known = target.Days.Select(day => day.Date).ToHashSet(StringComparer.Ordinal);
        var merged = new List<DayPoint>(target.Days);
        merged.AddRange(incoming.Where(day => known.Add(day.Date)));
        target.Days = merged;
    }

    private static async Task<WeatherPart?> TryAsync(IWeatherSource source, City city, WeatherSettings settings, IReadOnlyCollection<WeatherDomain> need, CancellationToken token, bool history = false)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(token);
        cts.CancelAfter(history ? HistoryTimeout : SourceTimeout);
        try { return await source.FetchAsync(city, settings, need, cts.Token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch { return null; }
    }

    // 合并：先建立日期轴（昨天 + 今天 + 未来 13 天），再按域把负责来源的数据叠上去。
    // requested：设置里的来源，快照的键用它；sourceId：这个地点实际使用的来源，逐小时历史按它记。
    private static WeatherSnapshot Merge(City city, string requested, string sourceId, IReadOnlyDictionary<WeatherDomain, IWeatherSource?> owners, Dictionary<string, WeatherPart> parts, DailySupplement? supplement = null, bool recordHours = false, List<HourPoint>? earlier = null)
    {
        // 以城市当地日期为中心：查询国外城市时，“今天”不能按用户所在时区算。
        string? zone = city.TimeZoneId ?? parts.Values.Select(part => part.TimeZone).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        var today = LocalToday(zone, city);
        var dates = Enumerable.Range(-1, 15).Select(offset => today.AddDays(offset)).ToArray();
        var dayMap = dates.ToDictionary(WeatherClock.DateKey, _ => new DayPoint());
        foreach (var (date, point) in dayMap) point.Date = date;
        var hours = new SortedDictionary<string, HourPoint>(StringComparer.Ordinal);
        var current = new CurrentPart();
        AirPart? air = null;
        var minutes = new List<MinutePoint>();
        var warnings = new List<WarningItem>();
        var indices = new List<IndexItem>();
        string? minuteSummary = null, summary = null;
        var used = new Dictionary<WeatherDomain, List<string>>();
        // 记下这个域的数据来自哪里：来源写明了实际的服务（Credits）时用它，否则用来源的名称。
        WeatherPart? reading = null;
        void Use(WeatherDomain domain, IWeatherSource source)
        {
            if (!used.TryGetValue(domain, out var list)) used[domain] = list = [];
            string name = reading?.Credits?.GetValueOrDefault(domain) ?? source.Info.Name;
            if (!list.Contains(name)) list.Add(name);
        }

        foreach (var domain in Enum.GetValues<WeatherDomain>())
        {
            if (owners[domain] is not { } source) continue;
            if (!parts.TryGetValue(source.Info.Id, out var part)) continue;
            reading = part;
            switch (domain)
            {
                case WeatherDomain.Current:
                    if (part.Current is { } c) { bool any = MergeCurrent(current, c); if (any) Use(domain, source); }
                    break;
                case WeatherDomain.Air:
                    // 空气质量按字段补齐：同一份返回里空位才填，单源聚合不做跨源补缺。
                    if (part.Air is { } a && a.HasData)
                    {
                        air ??= new AirPart();
                        bool any = false;
                        if (air.Aqi is null && a.Aqi is not null) { air.Aqi = a.Aqi; any = true; }
                        // 国际标准 AQI 独立合并：国内来源同给两套时各自落位，快照的 AqiGlobal 才有值。
                        if (air.AqiGlobal is null && a.AqiGlobal is not null) { air.AqiGlobal = a.AqiGlobal; any = true; }
                        if (air.Pm25 is null && a.Pm25 is not null) { air.Pm25 = a.Pm25; any = true; }
                        if (air.Pm10 is null && a.Pm10 is not null) { air.Pm10 = a.Pm10; any = true; }
                        if (air.Level is null && a.Level is not null) { air.Level = a.Level; any = true; }
                        if (air.Text is null && a.Text is not null) { air.Text = a.Text; any = true; }
                        if (air.Standard is null && a.Standard is not null) { air.Standard = a.Standard; any = true; }
                        if (air.Primary is null && a.Primary is not null) { air.Primary = a.Primary; any = true; }
                        if (air.PrimaryName is null && a.PrimaryName is not null) { air.PrimaryName = a.PrimaryName; any = true; }
                        if (air.HealthEffect is null && a.HealthEffect is not null) { air.HealthEffect = a.HealthEffect; any = true; }
                        if (air.HealthGeneral is null && a.HealthGeneral is not null) { air.HealthGeneral = a.HealthGeneral; any = true; }
                        if (air.HealthSensitive is null && a.HealthSensitive is not null) { air.HealthSensitive = a.HealthSensitive; any = true; }
                        // 污染物逐项补齐：排在前面的来源已经给出的项不再覆盖。
                        foreach (var (code, value) in a.Pollutants)
                        {
                            if (!air.Pollutants.TryAdd(code, value)) continue;
                            any = true;
                        }
                        // 空气质量逐时预报按整点键补齐；目前只有和风提供。
                        if (air.HourAqi.Count == 0 && a.HourAqi.Count > 0)
                        {
                            air.HourAqi = a.HourAqi;
                            any = true;
                        }
                        if (any) Use(domain, source);
                    }
                    break;
                case WeatherDomain.Hourly:
                    if (part.Hours is { Count: > 0 } hs) { bool any = false; foreach (var hour in hs) if (!hours.ContainsKey(hour.Time)) { hours[hour.Time] = hour; any = true; } if (any) Use(domain, source); }
                    summary ??= part.Summary;
                    break;
                case WeatherDomain.Minutely:
                    // 覆盖判定同时要求降水量有效：时间点齐全但全缺值（限流空壳）不算覆盖，让聚合器下探其它来源。
                    if (part.Minutes is { Count: > 0 } mins && mins.Any(m => m.Precip is not null)) { minutes.AddRange(mins.Where(m => !minutes.Any(x => x.Time == m.Time))); Use(domain, source); }
                    minuteSummary ??= part.MinuteSummary;
                    break;
                case WeatherDomain.Warning:
                    // 空列表也是一次有效回答（「当前无预警」），同样记来源。
                    if (part.Warnings is { } warns) { warnings.AddRange(warns); Use(domain, source); }
                    break;
                case WeatherDomain.Indices:
                    if (part.Indices is { Count: > 0 } idxs) { indices.AddRange(idxs); Use(domain, source); }
                    break;
                case WeatherDomain.Daily:
                case WeatherDomain.History:
                    if (part.Days is { Count: > 0 } ds)
                    {
                        bool any = false;
                        string todayKey = WeatherClock.DateKey(today);
                        foreach (var day in ds)
                        {
                            // 按日期归属：今天及以后算预报，之前算历史。
                            // 否则先遍历的 Daily 会把历史一起合并掉，History 域永远拿不到数据。
                            if ((string.CompareOrdinal(day.Date, todayKey) < 0) != (domain == WeatherDomain.History)) continue;
                            if (!dayMap.TryGetValue(day.Date, out var target)) continue;
                            if (MergeDay(target, day)) any = true;
                        }
                        if (any) Use(domain, source);
                    }
                    break;
            }
        }

        // 逐时窗口以「当前整点」为起点：当前 + 未来 23 小时，来源给到更远时最多 72 条；昨天 0 时以来已过去的小时另列在 Earlier。
        // Open-Meteo 的逐小时从昨天 0 时起（past_days=1）；和风昨天的小时来自时光机（一天请求一次）；和风要到下一整点才给，先用本地历史兜底（每次成功刷新都把当时的整点数据存进
        // weather/hour-history），本地也没有的今天的小时由 Open-Meteo 补上；都没有就留空（null），界面不画。
        if (supplement is not null)
        {
            bool contributed = false;
            foreach (var day in supplement.Days)
                if (dayMap.TryGetValue(day.Date, out var target))
                    contributed |= MergeDay(target, day);
            if (contributed)
            {
                if (!used.TryGetValue(WeatherDomain.Daily, out var names)) used[WeatherDomain.Daily] = names = [];
                names.Add(supplement.Name);
            }
        }
        var cityKey = WeatherKeys.CacheKey(city, requested);
        var historyKey = WeatherHourHistory.Key(city, sourceId);
        var local = WeatherHourHistory.Read(historyKey);
        if (local.Count == 0) local = WeatherHourHistory.Read(cityKey); // History saved by earlier versions.
        foreach (var (time, point) in local)
            if (!hours.TryGetValue(time, out var fresh) || !fresh.HasData()) hours[time] = point;
        // 今天已过去、本机也没有的小时：Open-Meteo 补上的（LoadEarlierHoursAsync）。
        bool filled = false;
        foreach (var point in earlier ?? [])
            if (!hours.TryGetValue(point.Time, out var fresh) || !fresh.HasData()) { hours[point.Time] = point; filled = true; }
        if (filled)
        {
            if (!used.TryGetValue(WeatherDomain.Hourly, out var names)) used[WeatherDomain.Hourly] = names = [];
            names.Add("Open-Meteo");
        }
        // 字典合并后顺序不保证有序（本地历史与预报源交错插入），先按整点键排好序再找锚点，窗口切片才可靠。
        var anchor = DateTimeOffset.UtcNow;
        string nowKey = HourKey(anchor.ToOffset(ClockOffset(zone, city, anchor)));
        // 当前小时：和风与小米的逐小时从下一整点开始，本机也没有记下这个小时的预报时，用同一来源一小时内的实况补上，
        // 不改用其他来源。实况与逐小时来自不同来源时不补。
        if ((!hours.TryGetValue(nowKey, out var thisHour) || !thisHour.HasData())
            && owners.GetValueOrDefault(WeatherDomain.Current) is { } currentOwner && owners.GetValueOrDefault(WeatherDomain.Hourly) is { } hourlyOwner
            && currentOwner.Info.Id == hourlyOwner.Info.Id && current.ObservedAt is { } observed && (anchor - observed).Duration() <= TimeSpan.FromHours(1)
            && FromCurrent(nowKey, current) is { } observedHour && observedHour.HasData())
            hours[nowKey] = observedHour;
        if (air is not null && air.HourAqi.Count > 0)
            foreach (var hour in hours.Values)
                if (air.HourAqi.TryGetValue(hour.Time, out var aqi)) hour.Aqi = aqi;
        if (recordHours && used.ContainsKey(WeatherDomain.Hourly))
            WeatherHourHistory.Record(historyKey, hours.Values, nowKey);
        // 至少 24 条（当前 + 23 小时）；来源给到更远时延长到 72 条，末尾没有数据的小时不留。
        var hourList = Enumerable.Range(0, 72).Select(offset =>
        {
            var instant = anchor.AddHours(offset);
            string time = HourKey(instant.ToOffset(ClockOffset(zone, city, instant)));
            return hours.GetValueOrDefault(time) ?? new HourPoint { Time = time };
        }).ToList();
        while (hourList.Count > 24 && !hourList[^1].HasData()) hourList.RemoveAt(hourList.Count - 1);
        // 已经过去的小时：当地昨天 0 时起、当前整点之前，有数据的才列出。
        var localStart = anchor.ToOffset(ClockOffset(zone, city, anchor));
        string midnight = new DateTimeOffset(localStart.Year, localStart.Month, localStart.Day, 0, 0, 0, localStart.Offset).AddDays(-1).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);
        var pastHours = hours.Values.Where(hour => string.CompareOrdinal(hour.Time, midnight) >= 0 && string.CompareOrdinal(hour.Time, hourList[0].Time) < 0 && hour.HasData())
            .OrderBy(hour => hour.Time, StringComparer.Ordinal).ToArray();
        // 没有夜间分段的来源（Open-Meteo 等）从逐时窗口当晚 18–23 点补一个夜间天气码，
        foreach (var (date, point) in dayMap)
        {
            if (point.NightCode is not null) continue;
            bool HasNightCode(HourPoint hour) => hour.Time.StartsWith(date, StringComparison.Ordinal)
                && hour.Code.HasValue && int.TryParse(hour.Time.Length >= 13 ? hour.Time.Substring(11, 2) : "", out int hourOfDay) && hourOfDay >= 18;
            var night = hourList.FirstOrDefault(HasNightCode) ?? hours.Values.FirstOrDefault(HasNightCode);
            if (night?.Code is { } code) point.NightCode = code;
        }
        var localNow = DateTimeOffset.UtcNow.ToOffset(ClockOffset(zone, city)).DateTime;
        bool daylight = current.IsDay ?? (localNow.Hour is >= 6 and < 18);
        if (dayMap.TryGetValue(WeatherClock.DateKey(localNow), out var localDay)
            && DateTime.TryParse(localDay.Sunrise, out var sunrise) && DateTime.TryParse(localDay.Sunset, out var sunset)
            && sunrise.Date == localNow.Date && sunset.Date == localNow.Date && sunrise < sunset)
            daylight = localNow >= sunrise && localNow < sunset;
        // 昼夜兜底：来源没给 IsDay 时按当地日出日落推算，写回结构化 Current（快照 IsDay 代理读它）。
        current.IsDay = daylight;
        var snapshot = new WeatherSnapshot
        {
            Name = city.Name,
            CityKey = cityKey,
            Today = WeatherClock.DateKey(today),
            FetchedAt = DateTimeOffset.Now,
            // 城市时钟：优先用 IANA 时区按当前时刻解析偏移，拿不到时区才按经度估算。
            TimeZoneId = zone ?? "",
            UtcOffsetMinutes = (int)ClockOffset(zone, city).TotalMinutes,
            // 结构化对象直接赋值：来源层的 nullable 契约原样带进快照，不再拍平成哨兵数组。
            Current = current,
            Air = air,
            Hours = [.. hourList],
            Earlier = pastHours,
            Days = dates.Select(date => dayMap[WeatherClock.DateKey(date)]).ToArray(),
            Minutes = minutes.OrderBy(m => m.Time, StringComparer.Ordinal).ToArray(),
            MinuteSummary = minuteSummary ?? "",
            Summary = summary ?? "",
            Warnings = [.. warnings],
            Indices = [.. indices],
            Sources = used.ToDictionary(pair => pair.Key.ToString(), pair => string.Join(" + ", pair.Value))
        };
        return snapshot;
    }

    // 空位才写入：来源链靠前的那份数据优先，后面的来源只补空缺。
    private static bool Set<T>(ref T? field, T? value) where T : struct
    {
        if (field is null && value is not null) { field = value; return true; }
        return false;
    }

    // 字符串字段的空位补写，与 Set 同一语义（null 才算空，空串算已填）。
    private static bool FillString(ref string? field, string? value)
    {
        if (field is not null || value is null) return false;
        field = value; return true;
    }

    // 空位才写入：来源链靠前的那份数据优先，后面的来源只补空缺；返回是否补入了任何字段。
    private static bool MergeCurrent(CurrentPart target, CurrentPart source)
    {
        bool any = false;
        target.ObservedAt ??= source.ObservedAt;
        any |= Set(ref target.Temperature, source.Temperature);
        any |= Set(ref target.FeelsLike, source.FeelsLike);
        any |= Set(ref target.Humidity, source.Humidity);
        any |= Set(ref target.WindKmh, source.WindKmh);
        any |= Set(ref target.WindGustKmh, source.WindGustKmh);
        any |= Set(ref target.WindDirDeg, source.WindDirDeg);
        any |= Set(ref target.PressureHpa, source.PressureHpa);
        any |= Set(ref target.VisibilityKm, source.VisibilityKm);
        any |= Set(ref target.DewPointC, source.DewPointC);
        any |= Set(ref target.Uv, source.Uv);
        any |= Set(ref target.CloudPercent, source.CloudPercent);
        any |= Set(ref target.PrecipMm, source.PrecipMm);
        any |= Set(ref target.Code, source.Code);
        any |= Set(ref target.IsDay, source.IsDay);
        any |= Set<int>(ref target.WindScale, source.WindScale);
        any |= Set(ref target.PrecipRateMmH, source.PrecipRateMmH);
        any |= FillString(ref target.WindDir, source.WindDir);
        any |= FillString(ref target.PrecipType, source.PrecipType);
        return any;
    }

    private static bool MergeDay(DayPoint target, DayPoint source)
    {
        bool any = false;
        // 每条 `Set`/`FillString` 都要执行，所以用非短路的 `|` 串联：换成 `||` 会在第一个成功字段处
        // 短路，导致该来源后续的字段（如 solarNoon）补不进来。
        any |= Set<int>(ref target.Code, source.Code) | FillString(ref target.Condition, source.Condition);
        any |= Set<double>(ref target.HighC, source.HighC) | Set<double>(ref target.FeelsHighC, source.FeelsHighC);
        any |= Set<double>(ref target.LowC, source.LowC) | Set<double>(ref target.FeelsLowC, source.FeelsLowC);
        any |= Set<int>(ref target.RainProb, source.RainProb) | Set<double>(ref target.PrecipMm, source.PrecipMm);
        any |= Set<double>(ref target.UvMax, source.UvMax);
        any |= Set<double>(ref target.WindMaxKmh, source.WindMaxKmh) | Set<double>(ref target.GustMaxKmh, source.GustMaxKmh)
            | Set<double>(ref target.WindDirDeg, source.WindDirDeg) | FillString(ref target.WindDir, source.WindDir);
        any |= Set<int>(ref target.Humidity, source.Humidity);
        any |= Set<double>(ref target.PressureHpa, source.PressureHpa);
        // 天文（日升日落、月升月落、月相）随每日预报一起返回，是 Daily 的普通字段。
        any |= FillString(ref target.Sunrise, source.Sunrise) | FillString(ref target.Sunset, source.Sunset);
        // 太阳正午、月过中天：和风 astro 独有的天文轨道峰值，同为 Daily 字段。
        any |= FillString(ref target.SolarNoon, source.SolarNoon);
        any |= FillString(ref target.MoonTransit, source.MoonTransit);
        any |= FillString(ref target.Moonrise, source.Moonrise) | FillString(ref target.Moonset, source.Moonset)
            | FillString(ref target.MoonPhase, source.MoonPhase);
        // 日均温与白天云量：和风独有（Open-Meteo daily 不返回这两项）。
        any |= Set<double>(ref target.AvgTempC, source.AvgTempC);
        any |= Set<int>(ref target.Aqi, source.Aqi);
        any |= Set<double>(ref target.CloudPercent, source.CloudPercent);
        // 夜间分段：夜间天气/湿度/风/降水/云量，缺哪项补哪项。
        any |= Set<int>(ref target.NightCode, source.NightCode) | FillString(ref target.NightCondition, source.NightCondition);
        any |= Set<int>(ref target.NightHumidity, source.NightHumidity);
        any |= Set<double>(ref target.NightWindMaxKmh, source.NightWindMaxKmh) | Set<double>(ref target.NightGustMaxKmh, source.NightGustMaxKmh)
            | Set<double>(ref target.NightWindDirDeg, source.NightWindDirDeg) | FillString(ref target.NightWindDir, source.NightWindDir);
        any |= Set<double>(ref target.NightPrecipMm, source.NightPrecipMm) | Set<int>(ref target.NightRainProb, source.NightRainProb);
        any |= Set<double>(ref target.NightCloudPercent, source.NightCloudPercent);
        return any;
    }

    // 「当地今天」：优先用来源给的 IANA 时区（能带夏令时）；和风不提供时区，退回按经度估算的固定偏移。
    // 否则查询跨日期的国外城市（例如洛杉矶清晨、北京已是次日）会把日期轴与时光机返回的日期错开一天。
    private static DateTime LocalToday(string? zone, City city)
    {
        if (!string.IsNullOrWhiteSpace(zone))
        {
            try { return TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(zone)).Date; }
            catch { }
        }
        return DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(Geo.UtcOffsetHours(city))).Date;
    }
    // 城市当地的「现在」：逐时窗口锚点按当地时钟算，查询国外城市时不能用用户本地时间。
    private static TimeSpan ClockOffset(string? zone, City city, DateTimeOffset? instant = null)
        => zone is not null && TimeZoneInfo.TryFindSystemTimeZoneById(zone, out var info)
            ? info.GetUtcOffset(instant ?? DateTimeOffset.UtcNow) : TimeSpan.FromHours(Geo.UtcOffsetHours(city, instant));
    // 实况换成当前小时的一项：只搬两边都有的字段。
    private static HourPoint FromCurrent(string time, CurrentPart current) => new()
    {
        Time = time,
        Temperature = current.Temperature,
        FeelsLike = current.FeelsLike,
        Humidity = current.Humidity,
        Code = current.Code,
        PrecipMm = current.PrecipMm,
        WindKmh = current.WindKmh,
        WindGustKmh = current.WindGustKmh,
        WindDirDeg = current.WindDirDeg,
        PressureHpa = current.PressureHpa,
        Uv = current.Uv,
        DewPointC = current.DewPointC,
        CloudPercent = current.CloudPercent,
        VisibilityKm = current.VisibilityKm,
    };
    // 整点键：与 HourPoint.Time 同一格式（yyyy-MM-ddTHH:mm，当地时钟），可直接做字符串比较。
    private static string HourKey(DateTimeOffset at)
        => new DateTimeOffset(at.Year, at.Month, at.Day, at.Hour, 0, 0, at.Offset).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);
}
