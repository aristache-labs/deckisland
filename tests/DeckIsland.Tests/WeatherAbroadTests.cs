using System.Globalization;
using DeckIsland.Core;

// Ported from BrimDeck (WeatherAbroadTests.cs), without its US National Weather Service part: Open-Meteo's 15-minute precipitation
// from regional models, on answers recorded on 2026-11-30 (Fixtures/openmeteo-minutely-*.json); nothing goes to the network.
static class WeatherAbroadTests
{
    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    public static async Task Run(Action<string, bool> check)
    {
        string originalRoot = WeatherFiles.Root;
        string root = Path.Combine(Path.GetTempPath(), "deckisland-weather-abroad-" + Guid.NewGuid().ToString("N"));
        WeatherFiles.UseRoot(root);
        var minuteGet = OpenMeteoMinutes.Get;
        var previousSource = WeatherSources.All[0];
        try
        {
            Minutes(check);
            await MinuteMemory(check);
        }
        finally
        {
            OpenMeteoMinutes.Get = minuteGet;
            WeatherSources.All[0] = previousSource;
            WeatherCache.ReleaseMemory();
            WeatherFiles.UseRoot(originalRoot);
            try { if (Directory.Exists(root)) Directory.Delete(root, true); }
            catch { }
        }

        // 试探请求的模型选择与 15 分钟数据的解析。
        static void Minutes(Action<string, bool> check)
        {
            check("Open-Meteo probe: Seattle's answer names ncep_rrfs_north_america, and best_match alone is not taken",
                OpenMeteoMinutes.PickModel(Fixture("openmeteo-minutely-seattle-probe.json")) == "ncep_rrfs_north_america");
            check("Open-Meteo probe: with two regional models (Berlin) the first in order, icon_d2, is taken",
                OpenMeteoMinutes.PickModel(Fixture("openmeteo-minutely-berlin-probe.json")) == "icon_d2");
            check("Open-Meteo probe: Tokyo, with only the unsuffixed best_match left, has no regional model",
                OpenMeteoMinutes.PickModel(Fixture("openmeteo-minutely-tokyo-probe.json")) == OpenMeteoMinutes.NoModel);
            check("Open-Meteo probe: an answer that is not JSON is not remembered", OpenMeteoMinutes.PickModel("<html>") is null);

            string seattle = Fixture("openmeteo-minutely-seattle.json");
            var now = DateTimeOffset.Parse("2026-11-30T07:33:00-08:00", CultureInfo.InvariantCulture);
            var points = OpenMeteoMinutes.Parse(seattle, "precipitation", now)!;
            check("15-minute precipitation: eight points of 15 minutes from the interval holding now, each starting 15 minutes before its stamp",
                points.Count == 8 && points.All(point => point.SpanMinutes == 15)
                && points[0].Time == "2026-11-30T07:30-08:00" && points[0].Precip == 0.20
                && points[7].Time == "2026-11-30T09:15-08:00" && points[7].Precip == 0.50);
            var city = new WeatherSnapshot { TimeZoneId = "America/Los_Angeles" };
            check("15-minute precipitation: the times carry their offset, so the city's clock reads them unchanged",
                WeatherClock.MinuteAt(city, points[0].Time) == DateTimeOffset.Parse("2026-11-30T15:30:00Z", CultureInfo.InvariantCulture));
            var later = OpenMeteoMinutes.Parse(seattle, "precipitation", now.AddMinutes(14))!;
            check("15-minute precipitation: a body kept 14 minutes in the cache still gives eight points from now",
                later.Count == 8 && later[0].Time == "2026-11-30T07:45-08:00");
            check("15-minute precipitation: a body without the field gives nothing",
                OpenMeteoMinutes.Parse(Fixture("openmeteo-minutely-tokyo-400.json"), "precipitation", now) is null);
        }

        // 模型按地点记住：跨重启（只留磁盘）与手动刷新都不重新试探；记住的模型返回 400 时才重新试探。
        static async Task MinuteMemory(Action<string, bool> check)
        {
            var now = DateTimeOffset.Parse("2026-11-30T07:33:00-08:00", CultureInfo.InvariantCulture);
            int probes = 0, bodies = 0;
            bool covered = true;
            OpenMeteoMinutes.Get = (url, _) =>
            {
                if (url.Contains("best_match", StringComparison.Ordinal))
                {
                    probes++;
                    return Task.FromResult(covered ? new HttpResult(Fixture("openmeteo-minutely-seattle-probe.json"), 200) : new HttpResult(Fixture("openmeteo-minutely-tokyo-probe.json"), 200));
                }
                bodies++;
                return Task.FromResult(covered && url.Contains("models=ncep_rrfs_north_america", StringComparison.Ordinal)
                    ? new HttpResult(Fixture("openmeteo-minutely-seattle.json"), 200) : new HttpResult(null, 400));
            };
            var seattle = new City("Seattle · Washington · United States", 47.61, -122.33) { CountryCode = "US", TimeZoneId = "America/Los_Angeles" };
            var first = await OpenMeteoMinutes.FetchAsync(seattle, () => now, CancellationToken.None);
            check("Seattle: one probe and one request for the model it named give eight 15-minute points",
                probes == 1 && bodies == 1 && first is { Count: 8 } && first[0].Precip == 0.20);
            await OpenMeteoMinutes.FetchAsync(seattle, () => now, CancellationToken.None);
            check("Seattle again within 15 minutes: both answers come from the cache", probes == 1 && bodies == 1);
            WeatherCache.ReleaseMemory();
            using (WeatherCache.Fresh())
                await OpenMeteoMinutes.FetchAsync(seattle, () => now, CancellationToken.None);
            check("After a restart, a manual refresh asks for the minutes again but not which model", probes == 1 && bodies == 2);

            var tokyo = new City("东京 · 东京都 · 日本", 35.68, 139.69) { CountryCode = "JP", TimeZoneId = "Asia/Tokyo" };
            OpenMeteoMinutes.Get = (url, _) => { probes++; return Task.FromResult(new HttpResult(null, 400)); };
            probes = 0;
            var none = await OpenMeteoMinutes.FetchAsync(tokyo, () => now, CancellationToken.None);
            WeatherCache.ReleaseMemory();
            using (WeatherCache.Fresh())
                await OpenMeteoMinutes.FetchAsync(tokyo, () => now, CancellationToken.None);
            check("Tokyo: a 400 to the probe is remembered as no model, so no minutes and no second request, even after a restart and a manual refresh",
                none is null && probes == 1);

            // 记住的模型不再覆盖这个地点：400 后重新试探，这次三个都没有。
            probes = 0; bodies = 0; covered = false;
            OpenMeteoMinutes.Get = (url, _) =>
            {
                if (url.Contains("best_match", StringComparison.Ordinal)) { probes++; return Task.FromResult(new HttpResult(Fixture("openmeteo-minutely-tokyo-probe.json"), 200)); }
                bodies++;
                return Task.FromResult(new HttpResult(null, 400));
            };
            using (WeatherCache.Fresh())
                first = await OpenMeteoMinutes.FetchAsync(seattle, () => now, CancellationToken.None);
            await OpenMeteoMinutes.FetchAsync(seattle, () => now.AddMinutes(20), CancellationToken.None);
            check("A remembered model that answers 400 is probed again once; no model now means no minutes and no more requests",
                first is null && probes == 1 && bodies == 1);
        }
    }
}
