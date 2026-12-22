using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DeckIsland.Core;

internal sealed class RomanianWarnings : IWeatherSource
{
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
            foreach (var feature in features.EnumerateArray())
            {
                if (Json.Get(feature, "properties") is not { ValueKind: JsonValueKind.Object } props
                    || Json.Text(props, "status") != "active"
                    || Json.Text(props, "id") is not { Length: > 0 } id
                    || Date(props, "expires") is not { } expires || expires <= now) continue;

                string area = Json.Text(props, "area_text") ?? "";
                bool applies = Json.Get(feature, "geometry") is { ValueKind: JsonValueKind.Object } geometry
                    ? Contains(geometry, city)
                    : Json.Text(props, "feed") == "nowcasting" && IsBucharest(city)
                        && Regex.IsMatch(area, @"(?<![\p{L}\p{N}-])Bucure[șşs]ti(?![\p{L}\p{N}-])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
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
                warnings.Add(new WarningItem
                {
                    Id = id, Title = title, Type = title, Text = message.Trim(), Sender = "Administrația Națională de Meteorologie (ANM)",
                    Level = level,
                    IssuedAt = Date(props, "issued") ?? Date(props, "onset"), ExpireTime = expires
                });
            }
            return warnings;
        }
        catch (JsonException) { return null; }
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
