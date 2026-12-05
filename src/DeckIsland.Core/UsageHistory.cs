using System.Globalization;
using System.Text;

namespace DeckIsland.Core;

public enum HistoryRange { Today, Yesterday, Days7, Days30, Days90, ThisYear, All, Custom }

// One local day of one source (or, after Merge, of several). Input counts fresh and cached input together, as agent-speed does.
public sealed record HistoryDay(DateTime Date, string Source, long Requests, long FreshInput, long CacheRead, long CacheWrite, long Output, decimal Cost, IReadOnlyList<string> Models)
{
    // Reasoning is part of Output. Measured output and time are the responses with a timed interval; Peak is only known for days seen live.
    public long Reasoning { get; init; }
    public long MeasuredOutput { get; init; }
    public long MeasuredMs { get; init; }
    public double? Peak { get; init; }
    public int Agents { get; init; }
    public long Unfinalized { get; init; }
    // Σ measured output ÷ Σ measured time, never an average of daily averages.
    public double? AverageSpeed => MeasuredMs > 0 ? MeasuredOutput / (MeasuredMs / 1000.0) : null;
    public long Input => FreshInput + CacheRead + CacheWrite;
    public double? CacheHitPercent => Input > 0 ? CacheRead * 100.0 / Input : null;
}

public static class UsageHistory
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    // The first and last day of a range; first is the oldest day with data, used by All. A custom range is clamped to today.
    public static (DateTime Start, DateTime End) Resolve(HistoryRange range, DateTime today, DateTime? first, (DateTime Start, DateTime End)? custom = null)
    {
        today = today.Date;
        return range switch
        {
            HistoryRange.Today => (today, today),
            HistoryRange.Yesterday => (today.AddDays(-1), today.AddDays(-1)),
            HistoryRange.Days7 => (today.AddDays(-6), today),
            HistoryRange.Days30 => (today.AddDays(-29), today),
            HistoryRange.Days90 => (today.AddDays(-89), today),
            HistoryRange.ThisYear => (new DateTime(today.Year, 1, 1), today),
            HistoryRange.All => ((first ?? today).Date, today),
            _ when custom is { } c => (Min(c.Start.Date, today), Min(c.End.Date < c.Start.Date ? c.Start.Date : c.End.Date, today)),
            _ => (today, today),
        };
    }

    private static DateTime Min(DateTime a, DateTime b) => a < b ? a : b;

    // The period of equal length that ends the day before the range starts.
    public static (DateTime Start, DateTime End) Previous(DateTime start, DateTime end)
    {
        var length = (end - start).Days + 1;
        return (start.AddDays(-length), start.AddDays(-1));
    }

    // One row per local day with data; cost prices the day's records of this source.
    public static List<HistoryDay> Days(string source, IEnumerable<TokenEntry> entries, Func<IReadOnlyList<TokenEntry>, decimal> cost) =>
        entries.GroupBy(e => e.Time.LocalDateTime.Date).OrderBy(g => g.Key).Select(g =>
        {
            var list = g.ToList();
            return new HistoryDay(g.Key, source, list.Count, list.Sum(e => e.Input), list.Sum(e => e.CacheRead), list.Sum(e => e.CacheWrite + e.CacheWriteHour), list.Sum(e => e.Output),
                cost(list), list.GroupBy(e => e.Model).OrderByDescending(m => m.Sum(e => e.Output)).Select(m => m.Key).ToArray());
        }).ToList();

    // Rows of several sources become one row per day, labelled source.
    public static List<HistoryDay> Merge(IEnumerable<HistoryDay> rows, string source) =>
        rows.GroupBy(r => r.Date).OrderBy(g => g.Key).Select(g => new HistoryDay(g.Key, source, g.Sum(r => r.Requests), g.Sum(r => r.FreshInput), g.Sum(r => r.CacheRead),
            g.Sum(r => r.CacheWrite), g.Sum(r => r.Output), g.Sum(r => r.Cost), g.SelectMany(r => r.Models).Distinct().ToArray())
        {
            Reasoning = g.Sum(r => r.Reasoning), MeasuredOutput = g.Sum(r => r.MeasuredOutput), MeasuredMs = g.Sum(r => r.MeasuredMs),
            Peak = g.Max(r => r.Peak), Agents = g.Sum(r => r.Agents), Unfinalized = g.Sum(r => r.Unfinalized)
        }).ToList();

    // RFC 4180 with CRLF, ISO dates and plain numbers. A field a spreadsheet could read as a formula gets a leading '.
    public static string Csv(IEnumerable<HistoryDay> rows)
    {
        var text = new StringBuilder("date,source,requests,input_tokens,cached_input_tokens,cache_write_input_tokens,output_tokens,reasoning_tokens,cache_hit_percent,"
            + "measured_output_tokens,measured_ms,avg_speed_tok_s,peak_tok_s,agents,unfinalized,models,cost_usd\r\n");
        foreach (var r in rows)
            text.Append(string.Join(',', Field(r.Date.ToString("yyyy-MM-dd", Invariant)), Field(r.Source), r.Requests, r.FreshInput, r.CacheRead, r.CacheWrite, r.Output, r.Reasoning,
                r.CacheHitPercent is { } p ? p.ToString("0.0", Invariant) : "", r.MeasuredOutput, r.MeasuredMs, r.AverageSpeed is { } a ? a.ToString("0.0", Invariant) : "",
                r.Peak is { } k ? k.ToString("0.0", Invariant) : "", r.Agents, r.Unfinalized, Field(string.Join("; ", r.Models)), r.Cost.ToString("0.0000", Invariant))).Append("\r\n");
        return text.ToString();
    }

    // The mode rows the Effort and speed section shows, one per day, source, model, kind and mode (EXECUTION-MODES, Local aggregates and history):
    // locale-independent like Csv, with the same formula guard.
    public static string ModesCsv(IEnumerable<(string Day, string Source, global::AgentSpeed.Core.ExecutionModeUsage Row)> rows)
    {
        var text = new StringBuilder("date,source,model,kind,mode,evidence,provider,requests,output_tokens,measured_output_tokens,measured_ms,avg_speed_tok_s\r\n");
        foreach (var (day, source, r) in rows)
            text.Append(string.Join(',', Field(day), Field(source), Field(r.Model), Field(r.Kind.ToString().ToLowerInvariant()), Field(r.Mode), Field(r.Evidence), Field(r.Provider ?? ""),
                r.Requests, r.Output, r.MeasuredOutput, r.MeasuredMs, r.AverageSpeed is { } a ? a.ToString("0.0", Invariant) : "")).Append("\r\n");
        return text.ToString();
    }

    private static string Field(string value)
    {
        if (value.Length > 0 && value[0] is '=' or '+' or '-' or '@' or '\t' or '\r') value = "'" + value;
        return value.IndexOfAny([',', '"', '\r', '\n']) >= 0 ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    // 999, 1.2k, 12k, 3.4M: truncated, so a figure never jumps up.
    public static string Compact(double value)
    {
        if (value < 999.5) return Math.Round(value).ToString("0", Invariant);
        var (scaled, suffix) = value >= 999_500_000 ? (value / 1_000_000_000, "B") : value >= 999_500 ? (value / 1_000_000, "M") : (value / 1000, "k");
        var shown = scaled < 10 ? Math.Floor(scaled * 10) / 10 : Math.Floor(scaled);
        return shown.ToString(scaled < 10 ? "0.#" : "0", Invariant) + suffix;
    }
}
