using AgentSpeed.Core;
using AgentSpeed.Core.Traffic;
using DeckIsland.Core;

internal static class UsageHistoryTests
{
    internal static void Run(Action<string, bool> check)
    {
        PortedView(check);
        var today = new DateTime(2026, 12, 5);
        check("Today and yesterday are single days", UsageHistory.Resolve(HistoryRange.Today, today, null) == (today, today)
            && UsageHistory.Resolve(HistoryRange.Yesterday, today, null).Start == today.AddDays(-1));
        check("30 days ends today and spans 30 dates", UsageHistory.Resolve(HistoryRange.Days30, today, null) is var r && r.End == today && (r.End - r.Start).Days == 29);
        check("This year starts on 1 January", UsageHistory.Resolve(HistoryRange.ThisYear, today, null).Start == new DateTime(2026, 1, 1));
        check("All starts at the first day with data", UsageHistory.Resolve(HistoryRange.All, today, new DateTime(2026, 3, 2)).Start == new DateTime(2026, 3, 2));
        check("A custom range is ordered and clamped to today", UsageHistory.Resolve(HistoryRange.Custom, today, null, (today.AddDays(-3), today.AddDays(9))) == (today.AddDays(-3), today)
            && UsageHistory.Resolve(HistoryRange.Custom, today, null, (today.AddDays(-1), today.AddDays(-4))).End == today.AddDays(-1));
        check("The previous period has the same length and ends the day before", UsageHistory.Previous(today.AddDays(-6), today) == (today.AddDays(-13), today.AddDays(-7)));

        TokenEntry Entry(DateTime day, string model, long input, long cached, long output) =>
            new("k" + day.Ticks + model + input, new DateTimeOffset(day.AddHours(12)), model, input, cached, 0, 0, output);
        var rows = UsageHistory.Days("codex", [Entry(today, "a", 10, 90, 100), Entry(today, "b", 0, 0, 300), Entry(today.AddDays(-1), "a", 5, 5, 1)], list => list.Count);
        check("Days groups by local day, oldest first", rows.Count == 2 && rows[0].Date == today.AddDays(-1) && rows[1].Requests == 2);
        check("Input includes cached input and the hit rate follows", rows[1].Input == 100 && rows[1].Output == 400 && rows[1].CacheHitPercent == 90);
        check("Models are listed by output, largest first", rows[1].Models.SequenceEqual(["b", "a"]));
        var merged = UsageHistory.Merge(rows.Concat(UsageHistory.Days("claude", [Entry(today, "c", 1, 0, 50)], list => 2.5m)), "all");
        check("Merge adds sources of one day together", merged.Count == 2 && merged[1].Output == 450 && merged[1].Cost == 4.5m && merged[1].Models.Count == 3);

        var csv = UsageHistory.Csv([rows[1] with { Source = "=cmd,x", Models = ["a\"b", "c"] }]);
        check("CSV has a header, CRLF ends and ISO dates", csv.StartsWith("date,source,requests") && csv.EndsWith("\r\n") && csv.Contains("2026-12-05,"));
        check("CSV guards formulas and quotes fields", csv.Contains("\"'=cmd,x\"") && csv.Contains("\"a\"\"b; c\""));
        var mode = new global::AgentSpeed.Core.ExecutionModeUsage("=m", global::AgentSpeed.Core.SourceKind.Codex, global::AgentSpeed.Core.ExecutionModeKind.Effort, "high", "recorded", null, 3, 500, 400, 8000);
        var modesCsv = UsageHistory.ModesCsv([("2026-12-05", "codex", mode)]);
        check("The mode CSV has its header, a row with its speed and guards formulas", modesCsv.StartsWith("date,source,model,kind,mode,evidence,provider,requests") && modesCsv.Contains("2026-12-05,codex,'=m,effort,high,recorded,,3,500,400,8000,50.0\r\n"));
        // Network columns: blank when unmeasured, 0 when measured as zero, and a day with traffic alone becomes a row.
        var traffic = new Dictionary<DateTime, (long Rx, long Tx)> { [today] = (0, 0), [today.AddDays(-3)] = (2048, 512) };
        var withTraffic = UsageHistory.WithTraffic(rows, traffic, "codex");
        check("Traffic-only days get a row, oldest first", withTraffic.Count == 3 && withTraffic[0].Date == today.AddDays(-3) && withTraffic[0].Requests == 0 && withTraffic[0].DownloadBytes == 2048);
        var trafficCsv = UsageHistory.Csv(withTraffic).Split("\r\n");
        check("CSV appends the network columns", trafficCsv[0].EndsWith(",cost_usd,network_download_bytes,network_upload_bytes"));
        check("CSV writes measured bytes, a measured zero as 0 and an unmeasured day blank",
            trafficCsv[1].EndsWith(",2048,512") && trafficCsv[2].EndsWith(",,") && trafficCsv[3].EndsWith(",0,0"));
        var mergedTraffic = UsageHistory.Merge([withTraffic[2], withTraffic[2] with { Source = "claude", DownloadBytes = null, UploadBytes = null }], "all");
        check("Merge sums measured bytes and keeps unmeasured ones out", mergedTraffic[0].DownloadBytes == 0 && UsageHistory.Merge([withTraffic[1]], "all")[0].DownloadBytes is null);

        // Sorting: by value, missing values last both ways, the newest date breaking ties.
        HistoryDay Row(int back, long output, double? peak) => new HistoryDay(today.AddDays(-back), "x", 1, 0, 0, 0, output, 0m, []) { Peak = peak };
        var table = new[] { Row(2, 10, 50), Row(1, 30, null), Row(0, 10, 70), Row(3, 20, 60) };
        check("Default order is newest first", UsageHistory.Sort(table, HistoryColumn.Date, false).Select(d => d.Date).SequenceEqual(table.Select(d => d.Date).OrderDescending()));
        check("Ties break on the newest date", UsageHistory.Sort(table, HistoryColumn.Output, true).Select(d => d.Date.Day).SequenceEqual([5, 3, 2, 4]));
        check("Missing values stay last ascending and descending", UsageHistory.Sort(table, HistoryColumn.Peak, true).Last().Peak is null
            && UsageHistory.Sort(table, HistoryColumn.Peak, false).Last().Peak is null && UsageHistory.Sort(table, HistoryColumn.Peak, false)[0].Peak == 70);
        check("Compact figures truncate", UsageHistory.Compact(999) == "999" && UsageHistory.Compact(1290) == "1.2k" && UsageHistory.Compact(12_900) == "12k" && UsageHistory.Compact(3_400_000) == "3.4M");
    }

    // The Usage History window is agent-speed's view; these are DeckIsland's additions to its ported logic.
    private static void PortedView(Action<string, bool> check)
    {
        DailyUsage Day(string day, global::AgentSpeed.Core.SourceKind source, double? peak, long? at) =>
            new(day, source, new TokenTotals(Requests: 1, Output: 10), 0, 0, 0, 1, peak, []) { PeakAtMs = at };
        var days = AgentSpeed.Presentation.History.HistoryAggregator.Daily(
            [Day("2026-12-05", global::AgentSpeed.Core.SourceKind.Codex, 120, 1000), Day("2026-12-05", global::AgentSpeed.Core.SourceKind.ClaudeCode, 300, 2000)], null);
        check("A day keeps the time of its highest peak", days is [{ Peak: 300, PeakAtMs: 2000 }]);
        var withTraffic = days[0] with
        {
            Traffic = new AgentSpeed.Presentation.History.DayTraffic(new TrafficBytes(100, 10), new TrafficBytes(5, 1),
                new Dictionary<global::AgentSpeed.Core.SourceKind, TrafficBytes>(), null, 1000, false, IncludeTools: true)
        };
        var lines = AgentSpeed.Presentation.History.HistoryCsv.Build([withTraffic], null, traffic: true).Split("\r\n");
        check("The history CSV ends its traffic columns with the shown download and upload bytes",
            lines[0].EndsWith(",network_download_bytes,network_upload_bytes") && lines[1].EndsWith(",105,11"));
    }
}
