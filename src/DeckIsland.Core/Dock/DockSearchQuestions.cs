using System.Globalization;
using System.Text.RegularExpressions;

namespace DeckIsland.Core;

// Questions the bar's search answers itself: "20 eur to ron", "72 f in c", "time in tokyo". A line that is not wholly such a question,
// with units, currencies or a city that are known, gives nothing, so an ordinary search is never taken for one.
public static partial class DockSearchQuestions
{
    private const double Largest = 1e12;
    [GeneratedRegex(@"^(?<sign>[$€£])?\s*(?<n>[+-]?\d[\d.,]{0,17})\s*(?<from>[^\d\s].*?)?\s+(?:to|in|into|as|la|în|=|换成|转|到)\s+(?<to>\S.{0,30})$", RegexOptions.IgnoreCase)]
    private static partial Regex Conversion();
    [GeneratedRegex(@"^(?:what(?:'s| is) the |what )?(?:current )?(?:time|ora|cât e ora|cat e ora|时间|几点)(?: is it)? (?:in|la|în|at) (?<city>\S.{1,40}?)\s*\??$", RegexOptions.IgnoreCase)]
    private static partial Regex CityTime();
    [GeneratedRegex(@"\s*\([^)]*\)")] private static partial Regex Bracketed();

    private static readonly Dictionary<UnitCategory, Dictionary<string, Unit>> Names = Enum.GetValues<UnitCategory>().ToDictionary(category => category, NamesOf);
    private static readonly Dictionary<string, string> Money = new(StringComparer.OrdinalIgnoreCase)
    {
        ["$"] = "USD", ["dollar"] = "USD", ["dollars"] = "USD", ["美元"] = "USD", ["€"] = "EUR", ["euro"] = "EUR", ["euros"] = "EUR", ["欧元"] = "EUR",
        ["£"] = "GBP", ["pound"] = "GBP", ["pounds"] = "GBP", ["英镑"] = "GBP", ["lei"] = "RON", ["leu"] = "RON", ["人民币"] = "CNY", ["yuan"] = "CNY", ["日元"] = "JPY", ["yen"] = "JPY"
    };

    // Each unit by its id, its symbol and its name, in the singular and plural and in both spellings.
    private static Dictionary<string, Unit> NamesOf(UnitCategory category)
    {
        var names = new Dictionary<string, Unit>(StringComparer.OrdinalIgnoreCase);
        foreach (var unit in UnitConversion.In(category))
        {
            var label = Bracketed().Replace(unit.Label, "").Split('·', StringSplitOptions.TrimEntries);
            string name = label[^1], american = name.Replace("metre", "meter").Replace("litre", "liter");
            foreach (string word in new[] { unit.Id, label[0], name, name + "s", american, american + "s" }) names.TryAdd(word, unit);
        }
        foreach (var (word, id) in new[] { ("feet", "ft"), ("inches", "in"), ("\"", "in"), ("lbs", "lb"), ("kph", "kmh"), ("kmph", "kmh"), ("degrees c", "c"), ("degrees f", "f"), ("公里", "km"), ("米", "m"), ("厘米", "cm"), ("英里", "mi"), ("公斤", "kg"), ("克", "g"), ("升", "l") })
            if (UnitConversion.In(category).FirstOrDefault(unit => unit.Id == id) is { } unit) names.TryAdd(word, unit);
        return names;
    }

    /// <summary>The answer to a line that asks to convert; null for any other. rate gives an amount in another currency, date the day its rate is from.</summary>
    public static DockSearchHit? Convert(string line, Func<decimal, string, string, decimal?> rate, Func<string, string, DateOnly?> date, Func<string, string, string> t)
    {
        if (Conversion().Match(line.Trim()) is not { Success: true } match || Number(match.Groups["n"].Value) is not { } amount || Math.Abs(amount) > Largest) return null;
        string from = match.Groups["from"].Success ? match.Groups["from"].Value.Trim() : match.Groups["sign"].Value, to = match.Groups["to"].Value.Trim();
        string asked = amount.ToString("#,0.######", CultureInfo.CurrentCulture);
        if (!match.Groups["sign"].Success)
            foreach (var names in Names.Values)
                if (names.TryGetValue(from, out var a) && names.TryGetValue(to, out var b))
                {
                    double value = UnitConversion.Convert(amount, a, b);
                    string shown = value.ToString(Math.Abs(value) is > 0 and < 0.01 ? "G4" : "#,0.####", CultureInfo.CurrentCulture);
                    return Answer("convert", $"{shown} {Symbol(b)}", $"{asked} {Symbol(a)}");
                }
        if (Currency(from) is not { } source || Currency(to) is not { } target || rate((decimal)amount, source, target) is not { } money) return null;
        string day = date(source, target) is { } from_ ? " · " + t($"{from_:d} 的汇率", $"rate of {from_:d}") : "";
        return Answer("convert", $"{money.ToString("#,0.00", CultureInfo.CurrentCulture)} {target}", $"{asked} {source}{day}");
    }

    /// <summary>Whether the line asks about two currencies, so rates are worth fetching.</summary>
    public static bool AsksRates(string line)
    {
        bool asked = false;
        Convert(line, (_, _, _) => { asked = true; return null; }, (_, _) => null, (_, en) => en);
        return asked;
    }

    private static string Symbol(Unit unit) => unit.Label.Split('·')[0].Trim();
    private static string? Currency(string name) => Money.TryGetValue(name, out var code) ? code : name.Length == 3 && name.All(char.IsAsciiLetter) ? name.ToUpperInvariant() : null;

    // "1.234,5" and "1,234.5" alike: with both marks the last is the decimal one. A single mark is decimal, unless it groups thousands
    // where the user lives.
    private static double? Number(string text)
    {
        int comma = text.LastIndexOf(','), dot = text.LastIndexOf('.');
        char mark = comma > dot ? ',' : '.';
        int at = Math.Max(comma, dot);
        bool grouped = at >= 0 && (text.IndexOf(mark) != at || comma < 0 != dot < 0 && text.Length - at == 4 && CultureInfo.CurrentCulture.NumberFormat.NumberGroupSeparator == mark.ToString());
        string plain = grouped || at < 0 ? text.Replace(",", "").Replace(".", "") : text[..at].Replace(",", "").Replace(".", "") + "." + text[(at + 1)..];
        return double.TryParse(plain, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double value) ? value : null;
    }

    /// <summary>The time in a city a line asks for; null for any other line or a city that is not known.</summary>
    public static DockSearchHit? Time(string line, DateTimeOffset now, Func<string, string, string> t)
    {
        if (CityTime().Match(line.Trim()) is not { Success: true } match) return null;
        if (WorldClocks.Search(match.Groups["city"].Value).Select(found => found.City).FirstOrDefault() is not { } city || WorldClocks.Zone(city) is not { } zone) return null;
        var there = TimeZoneInfo.ConvertTime(now, zone);
        var apart = there.Offset - now.Offset;
        string size = $"{(int)Math.Abs(apart.TotalHours)}{(apart.Minutes == 0 ? "" : ":" + Math.Abs(apart.Minutes).ToString("00", CultureInfo.InvariantCulture))}";
        string difference = apart == TimeSpan.Zero ? t("与这里相同", "same time as here") : apart > TimeSpan.Zero ? t($"比这里早 {size} 小时", $"{size} h ahead of here") : t($"比这里晚 {size} 小时", $"{size} h behind here");
        return Answer("city", there.ToString("t", CultureInfo.CurrentCulture), $"{city} · {there.ToString("dddd", CultureInfo.CurrentCulture)} · {difference}");
    }

    private static DockSearchHit Answer(string key, string shown, string about) => new(key, DockHitKind.Answer, shown, new(DockSearchDo.Copy, shown), about, "calc");
}
