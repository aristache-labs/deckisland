using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DeckIsland.Core;

internal sealed class RomanianWarnings : IWeatherSource
{
    internal const string Sender = "Administrația Națională de Meteorologie (ANM)";
    private const string Feed = "https://opendata.geo.meteoromania.ro/data/warnings/current.geojson";
    public WeatherSourceInfo Info { get; } = new("anm", "Meteo România (ANM)", [WeatherDomain.Warning]);
    public bool CanServe(City city, WeatherSettings settings) => Covers(city);

    // Older saved cities and Windows location may have no country code. The bounds only select the feed.
    // Its polygons, or an explicit Bucharest mention, decide whether a warning applies.
    public static bool Covers(City city) => city.Latitude is >= 43.6 and <= 48.3 && city.Longitude is >= 20.2 and <= 29.8
        && (string.IsNullOrWhiteSpace(city.CountryCode) || city.CountryCode.Equals("RO", StringComparison.OrdinalIgnoreCase));

    public async Task<WeatherPart?> FetchAsync(City city, WeatherSettings settings, IReadOnlyCollection<WeatherDomain> need, CancellationToken token)
    {
        var body = await WeatherCache.GetAsync<string>(Info.Id, "warnings", TimeSpan.FromMinutes(4), async ct =>
        {
            var result = await WeatherHttp.GetAsync(Info.Id, Feed, ct);
            return Parse(result.Body, city, DateTimeOffset.UtcNow) is null ? null : result.Body;
        }, token, allowStale: false);
        return Parse(body, city, DateTimeOffset.UtcNow) is { } warnings ? new WeatherPart { Warnings = warnings } : null;
    }

    internal static List<WarningItem>? Parse(string? body, City city, DateTimeOffset now)
    {
        if (body is null) return null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (Json.Text(doc.RootElement, "type") != "FeatureCollection"
                || Json.Get(doc.RootElement, "features") is not { ValueKind: JsonValueKind.Array } features) return null;
            var warnings = new List<WarningItem>();
            var known = new HashSet<string>(StringComparer.Ordinal);
            // The GIS record names only some counties: the same warning's other records name the rest.
            var counties = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            foreach (var feature in features.EnumerateArray())
            {
                if (Json.Get(feature, "properties") is not { ValueKind: JsonValueKind.Object } any || Json.Text(any, "status") != "active") continue;
                if (!counties.TryGetValue(Same(any), out var names)) counties[Same(any)] = names = [];
                foreach (var name in Counties(Json.Text(any, "area_text") + " " + Json.Text(any, "message_text")))
                    if (!names.Contains(name)) names.Add(name);
            }
            foreach (var feature in features.EnumerateArray())
            {
                if (Json.Get(feature, "properties") is not { ValueKind: JsonValueKind.Object } props
                    || Json.Text(props, "status") != "active"
                    || Json.Text(props, "id") is not { Length: > 0 } id
                    || Date(props, "expires") is not { } expires || expires <= now) continue;

                string area = Json.Text(props, "area_text") ?? "";
                bool applies = Json.Get(feature, "geometry") is { ValueKind: JsonValueKind.Object } geometry
                    ? Contains(geometry, city)
                    : Json.Text(props, "feed") == "nowcasting" && (Names(area, city) || IsBucharest(city)
                        && Regex.IsMatch(area, @"(?<![\p{L}\p{N}-])Bucure[șşs]ti(?![\p{L}\p{N}-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant));
                if (!applies || !known.Add(id)) continue;

                // The GIS nowcasts leave phenomena and level empty; the bulletin's own fields still hold them.
                var raw = Json.Get(props, "extra") is { ValueKind: JsonValueKind.Object } extra
                    && Json.Get(extra, "raw_fields") is { ValueKind: JsonValueKind.Object } fields ? fields : props;
                string? phenomenon = new[] { Json.Text(props, "phenomena"), Json.Text(raw, "fenomenAvertizat") }
                    .FirstOrDefault(text => !string.IsNullOrWhiteSpace(text) && text != "conform textului")?.Trim();
                bool nowcast = Json.Text(props, "feed") is "nowcasting" or "nowcasting_gis";
                string title = phenomenon is null ? Json.Text(props, "type_name") ?? Loc.T("气象预警", "Weather warning")
                    : nowcast ? Headline(phenomenon) : phenomenon;
                // A nowcast's message is only a list of places, often without the city its polygon covers.
                string message = nowcast && phenomenon is not null ? phenomenon
                    : Json.Text(props, "message_text") ?? WebUtility.HtmlDecode(Regex.Replace(area, "<[^>]*>", " "));
                string level = Level(props, raw);
                // The same nowcast can come from both the text and the GIS feed, under different IDs.
                if (nowcast && phenomenon is not null && !known.Add($"{phenomenon}|{level}|{expires:O}")) continue;
                // ANM writes Romanian only. A nowcast's sentence is retold in English; a longer bulletin keeps its own words.
                string type = title;
                if (Loc.IsEnglish && English(phenomenon ?? title) is { } english)
                {
                    type = english.Title;
                    if (nowcast) message = english.Text;
                }
                var onset = Date(props, "onset");
                var issued = Date(props, "issued") ?? Date(props, "first_seen") ?? onset;
                warnings.Add(new WarningItem
                {
                    Id = id, Title = type, Type = type, Text = message.Trim(), Sender = Sender,
                    Level = level,
                    IssuedAt = issued, ExpireTime = expires,
                    // A nowcast runs from its issue; a bulletin can be issued days before it takes effect.
                    ValidFrom = nowcast ? issued : onset ?? issued,
                    Url = nowcast ? "https://www.meteoromania.ro/avertizari-nowcasting/" : "https://www.meteoromania.ro/avertizari/", Areas = string.Join(", ", counties[Same(props)])
                });
            }
            return warnings;
        }
        catch (JsonException) { return null; }
    }

    // One warning across ANM's feeds: the same sentence until the same time.
    private static string Same(JsonElement props)
    {
        var raw = Json.Get(props, "extra") is { ValueKind: JsonValueKind.Object } extra
            && Json.Get(extra, "raw_fields") is { ValueKind: JsonValueKind.Object } fields ? fields : props;
        string? text = Json.Text(props, "phenomena");
        if (string.IsNullOrWhiteSpace(text)) text = Json.Text(raw, "fenomenAvertizat");
        return string.IsNullOrWhiteSpace(text) ? Json.Text(props, "id") ?? "" : text.Trim() + "|" + Json.Text(props, "expires");
    }

    private static IEnumerable<string> Counties(string text) => Regex
        .Matches(text, @"(?i:jude[țţt]ul(?:ui)?|mun(?:\.|icipiul))\s+(\p{Lu}\p{Ll}+(?:[ -]\p{Lu}\p{Ll}+)?)", RegexOptions.CultureInvariant)
        .Select(match => match.Groups[1].Value.Replace('ş', 'ș').Replace('ţ', 'ț'));

    private static readonly (string Pattern, string Name)[] Hazards =
    [
        (@"\bceaț", "Fog"), (@"\bpolei", "Glaze ice"), (@"\bchiciur", "Freezing rime"), (@"\bvisco", "Blizzard"), (@"\b(ninso|ninge)", "Snow"),
        (@"\blapovi", "Sleet"), (@"\bgrindin", "Hail"), (@"\bvijeli", "Squalls"), (@"\b(vânt|rafale)", "Strong wind"),
        (@"\bdescărcări electrice", "Thunderstorms"), (@"\b(averse|torențial)", "Heavy showers"), (@"\bploi", "Rain"),
        (@"\binundații", "Flooding"), (@"\b(canicul|caniculă)", "Heat wave"), (@"\bger(ul)?\b", "Severe frost"), (@"\bbrum", "Frost")
    ];

    // The hazards a Romanian sentence names, in its order, with its visibility, wind and rainfall figures; null when it names none known.
    internal static (string Title, string Text)? English(string sentence)
    {
        string text = sentence.ToLowerInvariant().Replace('ş', 'ș').Replace('ţ', 'ț');
        var found = Hazards.Select(hazard => (hazard.Name, Match: Regex.Match(text, hazard.Pattern)))
            .Where(hazard => hazard.Match.Success).OrderBy(hazard => hazard.Match.Index).Select(hazard => hazard.Name).ToList();
        if (found.Count == 0) return null;
        var lines = new List<string> { string.Join(", ", found.Select((name, i) => i == 0 ? name : name.ToLowerInvariant())) + "." };
        var visibility = Regex.Matches(text, @"(?:(local|izolat)\s+)?sub\s+(\d+)\s*m\b")
            .Select(m => (m.Groups[1].Value switch { "local" => "locally ", "izolat" => "in isolated spots ", _ => "" }) + $"below {m.Groups[2].Value} m").ToList();
        if (visibility.Count > 0) lines.Add("Visibility " + string.Join(", ", visibility) + ".");
        var wind = Regex.Matches(text, @"(\d+(?:\.\.\.\d+)?)\s*km/h").Select(m => m.Groups[1].Value.Replace("...", "–") + " km/h").ToList();
        if (wind.Count > 0) lines.Add("Wind up to " + string.Join(", ", wind) + ".");
        var rain = Regex.Matches(text, @"(\d+(?:\.\.\.\d+)?)\s*l/mp").Select(m => m.Groups[1].Value.Replace("...", "–") + " l/m²").ToList();
        if (rain.Count > 0) lines.Add("Rainfall " + string.Join(", ", rain) + ".");
        return (found[0], string.Join(" ", lines));
    }

    private static string Level(JsonElement props, JsonElement raw) => Json.Integer(props, "level") switch
    {
        1 => "yellow", 2 => "orange", 3 => "red",
        _ => Json.Text(raw, "avertizareNivelDenumire")?.Trim().ToLowerInvariant() switch
        {
            "galben" => "yellow", "portocaliu" => "orange", "rosu" or "roșu" or "roşu" => "red", _ => ""
        }
    };

    // "Local, ceață ce determină vizibilitate redusă…" → "Ceață": the hazard alone; the whole sentence is the warning's text.
    internal static string Headline(string phenomenon)
    {
        string hazard = Regex.Replace(phenomenon, @"^(?:.*?\bse vor semnala\b[\s:,]*)?(?:(?:(?:local|izolat|temporar)\b|în\s[^,]*,)[\s,]*(?:[șş]i\s+)?)*", "", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        hazard = Regex.Split(hazard, @"\s+(?:ce|care)\s|[,;]|\.(?![.\d])")[0].Trim();
        return hazard.Length == 0 ? phenomenon : char.ToUpperInvariant(hazard[0]) + hazard[1..];
    }

    // Whether a text nowcast names the city's county as a whole ("Județul Ilfov ;"), or the city among that county's places.
    private static bool Names(string area, City city)
    {
        static string Plain(string text) => text.Replace('ş', 'ș').Replace('ţ', 'ț').ToLowerInvariant();
        var levels = City.SplitLevels(city.Name).Select(name => Regex.Escape(Plain(name))).ToList();
        if (levels.Count < 2) return false;
        const string end = @"(?![\p{L}\p{N} -]*[\p{L}\p{N}])";
        return Plain(area).Split("<br>").Any(part =>
        {
            var county = Regex.Match(part, $@"județul(?:ui)?\s+{levels[1]}{end}");
            if (!county.Success) return false;
            string places = part[(county.Index + county.Length)..].Trim(' ', ';', ':', ',');
            return places.Length == 0 || Regex.IsMatch(places, $@"(?:^|[,:])\s*{levels[0]}\s*(?:[,;]|$)");
        });
    }

    private static bool IsBucharest(City city) => City.SplitLevels(city.Name).Any(name =>
        name.ToLowerInvariant() is "bucharest" or "bucurești" or "bucureşti" or "bucuresti");

    private static DateTimeOffset? Date(JsonElement props, string key) =>
        DateTimeOffset.TryParse(Json.Text(props, key), CultureInfo.InvariantCulture, DateTimeStyles.None, out var value) ? value : null;

    private static bool Contains(JsonElement geometry, City city)
    {
        if (Json.Get(geometry, "coordinates") is not { ValueKind: JsonValueKind.Array } coords) return false;
        return Json.Text(geometry, "type") switch
        {
            "Polygon" => PolygonContains(coords, city),
            "MultiPolygon" => coords.EnumerateArray().Any(polygon => PolygonContains(polygon, city)),
            _ => false
        };
    }

    private static bool PolygonContains(JsonElement rings, City city)
    {
        if (rings.ValueKind != JsonValueKind.Array || rings.GetArrayLength() == 0 || !RingContains(rings[0], city)) return false;
        return !rings.EnumerateArray().Skip(1).Any(hole => RingContains(hole, city));
    }

    private static bool RingContains(JsonElement ring, City city)
    {
        if (ring.ValueKind != JsonValueKind.Array || ring.GetArrayLength() < 4) return false;
        bool inside = false;
        double x = city.Longitude, y = city.Latitude, previousX = 0, previousY = 0;
        bool first = true;
        foreach (var point in ring.EnumerateArray())
        {
            if (point.ValueKind != JsonValueKind.Array || point.GetArrayLength() < 2
                || point[0].ValueKind != JsonValueKind.Number || point[1].ValueKind != JsonValueKind.Number
                || !point[0].TryGetDouble(out double px) || !point[1].TryGetDouble(out double py)) return false;
            if (!first && (py > y) != (previousY > y) && x < (previousX - px) * (y - py) / (previousY - py) + px) inside = !inside;
            first = false; previousX = px; previousY = py;
        }
        return inside;
    }
}
