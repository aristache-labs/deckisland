using DeckIsland.Core;

internal static class UsageHistoryTests
{
    internal static void Run(Action<string, bool> check)
    {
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
        check("Compact figures truncate", UsageHistory.Compact(999) == "999" && UsageHistory.Compact(1290) == "1.2k" && UsageHistory.Compact(12_900) == "12k" && UsageHistory.Compact(3_400_000) == "3.4M");
    }
}
